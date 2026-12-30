"""The blurred background: who is the person, and how the room behind is blurred.

Three parts, kept apart from the cameraman in follow.py:

PersonCutter  finds, for every pixel, how much of it is a person (1) and how much is room (0).
              The finding is done by a trained file, "Robust Video Matting" by Lin and others
              (rvm_mobilenetv3_fp32.onnx, licence GPL-3.0), run on the graphics card by
              Microsoft's ONNX Runtime. It remembers the pictures before, so the outline does
              not flicker from picture to picture.

MatteWorker   runs the PersonCutter in a helper process of its own (matte_worker.py) and passes
              pictures and outlines to and fro through a piece of shared memory. A process, not
              a thread: loading the trained file takes four seconds during which Python lets
              nothing else in the same process run, and the call would see a frozen, then black
              picture (measured 30 Dec 2026: "one picture took 3.95 s to make"). It also keeps
              the graphics card's software out of the camera part: if that falls over, the
              camera goes on.

Backdrop      is our own work: it blurs the room the way a lens does and joins person and room.
              What makes a blur look cheap, and what is done about each:
                - a glowing rim round the person: a plain blur smears the person's own colours
                  into the room around them. Here only the room is blurred; the person's pixels
                  are left out of the blur altogether.
                - a soft fog look: a lens does not fade a light evenly, it spreads it into a
                  flat disc. Here the blur is a disc, done in light's own measure, so lamps and
                  bright spots stay bright little discs instead of turning grey.
                - a plastic, too-clean room: blurring wipes out the camera's fine grain while
                  the person keeps theirs. A little of the same grain is put back on the room.
                - an edge that trails behind a moving head: every picture is joined with the
                  outline found in that very picture, never with an older one.

Everything heavy is done on small copies (the room is soft anyway) and with OpenCV's own
whole-picture operations, so one picture costs about a hundredth of a second.
"""
import ctypes
import itertools
import mmap
import os
import subprocess
import sys
import threading
import time
from ctypes import wintypes

import cv2
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
MODEL = os.path.join(HERE, "rvm_mobilenetv3_fp32.onnx")
STATIC = os.path.join(HERE, "rvm_static.onnx")      # the same file with one picture size written in (make_static.py)
WORKER = os.path.join(HERE, "matte_worker.py")

LOOK_W, LOOK_H = 640, 360           # the trained file is shown a half-size copy: plenty for a soft outline


def stay_in_memory(megabytes):
    """Asks Windows to keep this much of this program in real memory, and to let it run before
    ordinary work.

    A camera must not stop for a second. When the laptop's memory is full, Windows moves parts
    of quiet programs out to the disk, and fetching them back is exactly such a stop (seen
    30 Dec 2026, 1 GB of 15 free with a game and many helpers open: the picture stood still
    for one to two seconds about once a minute). Both wishes need no special rights.
    """
    try:
        kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
        kernel32.GetCurrentProcess.restype = wintypes.HANDLE
        kernel32.SetProcessWorkingSetSizeEx.argtypes = [wintypes.HANDLE, ctypes.c_size_t, ctypes.c_size_t, wintypes.DWORD]
        kernel32.SetPriorityClass.argtypes = [wintypes.HANDLE, wintypes.DWORD]
        me = kernel32.GetCurrentProcess()
        kept = kernel32.SetProcessWorkingSetSizeEx(me, megabytes << 20, max(1024, megabytes * 4) << 20, 0x1 | 0x8)
        first = kernel32.SetPriorityClass(me, 0x00008000)       # above normal
        return bool(kept), bool(first)
    except (OSError, AttributeError):
        return False, False


def to_outline(alpha):
    """What the trained file answers (0..1) as the outline we draw with: 0 room .. 255 person.

    Everything it is at least half sure of counts as the person, whole: the file is shy about
    things that are worn (headphones, a microphone arm, glasses' sides) and answers "a third
    person" for them, which showed as see-through headphones. Below a tenth it is room: that
    pulls the edge in a little, so no thin line of sharp room stays stuck to hair and shoulders.
    (Tried on close-ups, 30 Dec 2026: 0.08..0.93 left headphones half see-through.)
    """
    return cv2.addWeighted(alpha, 255.0 / 0.42, alpha, 0.0, -0.08 * 255.0 / 0.42, dtype=cv2.CV_8U)


class PersonCutter:
    """Answers, for one picture after another: where is the person?"""

    def __init__(self):
        import onnxruntime as ort

        options = ort.SessionOptions()
        options.log_severity_level = 3
        options.enable_mem_pattern = False                      # the graphics-card path needs these two
        options.execution_mode = ort.ExecutionMode.ORT_SEQUENTIAL
        options.intra_op_num_threads = 2                        # the card does the work; no crowd of
        options.inter_op_num_threads = 1                        # waiting threads on the processor
        # "The strong card": on this laptop that is the RTX (15 ms a picture), not the small
        # Radeon beside it (240 ms). Asked for by kind, not by number, so it holds on other machines.
        strong = ("DmlExecutionProvider", {"performance_preference": "high_performance", "device_filter": "gpu"})
        # First the file with the picture size written in: the card's software then prepares
        # everything once instead of walking through a few hundred steps for every picture
        # (measured 30 Dec 2026: 9.5 ms and a quarter of a processor core a picture, against
        # 15 ms and half a core). Without it, the file as it was downloaded.
        self.session = None
        for path in ([STATIC] if os.path.exists(STATIC) else []) + [MODEL]:
            for providers in ([strong, "CPUExecutionProvider"], ["DmlExecutionProvider", "CPUExecutionProvider"],
                              ["CPUExecutionProvider"]):
                try:
                    self.session = ort.InferenceSession(path, sess_options=options, providers=providers)
                    break
                except Exception:
                    continue
            if self.session is not None:
                break
        if self.session is None:
            raise OSError("the trained file could not be loaded")
        self.where = self.session.get_providers()[0].replace("ExecutionProvider", "")
        self.on_card = self.where == "Dml"
        inputs = {i.name: i.shape for i in self.session.get_inputs()}
        self.takes_ratio = "downsample_ratio" in inputs
        self.ratio = np.array([0.8], np.float32)                # it finds the person on 288 rows
        # What it remembers from picture to picture: four sheets. The fixed-size file says how
        # large they are; the other one takes a single zero for "nothing yet".
        self.blank = [tuple(n if isinstance(n, int) else 1 for n in inputs[name]) if not self.takes_ratio else (1, 1, 1, 1)
                      for name in ("r1i", "r2i", "r3i", "r4i")]
        self.reset()

    def reset(self):
        """Forgets the pictures before (after the camera was off, or the cut-out moved a lot)."""
        self.memory = [np.zeros(shape, np.float32) for shape in self.blank]

    def cut(self, picture):
        """picture: BGR, 8 bit, any size. Returns how much of each pixel is the person, 0..1, at LOOK size."""
        if picture.shape[1] != LOOK_W or picture.shape[0] != LOOK_H:
            picture = cv2.resize(picture, (LOOK_W, LOOK_H), interpolation=cv2.INTER_LINEAR)
        blob = cv2.dnn.blobFromImage(picture, 1.0 / 255.0, swapRB=True)
        feeds = {"src": blob, "r1i": self.memory[0], "r2i": self.memory[1], "r3i": self.memory[2], "r4i": self.memory[3]}
        if self.takes_ratio:
            feeds["downsample_ratio"] = self.ratio
        alpha, r1, r2, r3, r4 = self.session.run(["pha", "r1o", "r2o", "r3o", "r4o"], feeds)
        self.memory = [r1, r2, r3, r4]
        return alpha[0, 0]


class Backdrop:
    """Blurs the room behind the person like a lens would, and joins the two."""

    def __init__(self, width, height):
        self.width, self.height = width, height
        self.half = (width // 2, height // 2)
        # 8 bit to light's own measure and back (screens store light squashed, roughly a power of 2.2)
        self.to_light = (np.arange(256, dtype=np.float32) / 255.0) ** 2.2
        self.from_light = (np.clip(np.arange(4097, dtype=np.float32) / 4096.0, 0, 1) ** (1 / 2.2) * 255.0 + 0.5).astype(np.uint8)
        self.discs = {}
        # A few sheets of fine grain, used in turn, so the grain moves like a camera's does.
        # Kept as "a little brighter here" and "a little darker there", ready to add and take
        # away, at half size: a camera's grain is not single pixels either.
        rng = np.random.default_rng(7)
        self.grain = []
        for _ in range(4):
            noise = rng.normal(0.0, 2.3, (self.half[1], self.half[0]))
            up = np.clip(noise, 0, 255).astype(np.uint8)
            down = np.clip(-noise, 0, 255).astype(np.uint8)
            self.grain.append((cv2.merge([up, up, up]), cv2.merge([down, down, down])))
        self.turn = 0

    def _disc(self, radius):
        """A flat round blur shape with a slightly soft rim: what a lens makes of a point of light."""
        key = round(radius * 2) / 2
        if key not in self.discs:
            r = max(1.0, key)
            size = int(np.ceil(r)) * 2 + 1
            y, x = np.mgrid[:size, :size].astype(np.float32) - size // 2
            disc = np.clip(r + 0.5 - np.sqrt(x * x + y * y), 0.0, 1.0)
            self.discs[key] = disc / disc.sum()
        return self.discs[key]

    def _room(self, picture, outline, strength):
        """The room alone, blurred and with its grain, at half size."""
        # How far the blur reaches, in full-size pixels; the room is blurred on a copy small
        # enough that the round blur shape stays a handful of pixels wide.
        reach = 5.0 + 27.0 * strength
        shrink = 8 if reach > 14 else 4
        size = (self.width // shrink, self.height // shrink)
        small = cv2.resize(picture, size, interpolation=cv2.INTER_AREA)
        room = cv2.resize(outline, size, interpolation=cv2.INTER_AREA).astype(np.float32)
        room = np.clip(1.0 - room * (1.25 / 255.0), 0.0, 1.0)     # half-person pixels do not count as room

        # The room alone, in light's own measure; each pixel counts by how much room it is.
        light = self.to_light[small]
        light *= room[:, :, None]
        disc = self._disc(reach / shrink)
        spread = cv2.filter2D(light, -1, disc, borderType=cv2.BORDER_REFLECT_101)
        weight = cv2.filter2D(room, -1, disc, borderType=cv2.BORDER_REFLECT_101)
        # Behind the person there is no room to take colour from: let it flow in from around.
        wide = (15, 15) if shrink == 8 else (31, 31)
        spread += cv2.blur(spread, wide) * 1e-3
        weight += cv2.blur(weight, wide) * 1e-3
        spread /= (weight + 1e-6)[:, :, None]

        blurred = self.from_light[np.clip(spread * 4096.0, 0, 4096).astype(np.uint16)]
        if shrink == 8:                                           # gentle steps up, not one coarse one
            blurred = cv2.blur(cv2.resize(blurred, (self.width // 4, self.height // 4), interpolation=cv2.INTER_LINEAR), (3, 3))
        room = cv2.resize(blurred, self.half, interpolation=cv2.INTER_LINEAR)

        # The camera's own fine grain, put back on the room (a blur wipes it out).
        self.turn = (self.turn + 1) % len(self.grain)
        up, down = self.grain[self.turn]
        return cv2.subtract(cv2.add(room, up), down)

    def apply(self, picture, outline, strength=0.6):
        """The finished picture, for try-outs and test pictures. The camera itself uses into_store().

        picture: BGR 8 bit. outline: 0 room .. 255 person, any size. strength: 0 (none) .. 1 (strongest).
        """
        strength = float(min(1.0, max(0.0, strength)))
        if strength <= 0.01:
            return picture
        room = cv2.resize(self._room(picture, outline, strength), (self.width, self.height), interpolation=cv2.INTER_LINEAR)
        # Join: person where the outline says person, room elsewhere, a soft mix along the edge.
        person = cv2.resize(outline, (self.width, self.height), interpolation=cv2.INTER_LINEAR)
        person3 = cv2.merge([person, person, person])
        kept = cv2.multiply(picture, person3, scale=1.0 / 255.0)
        behind = cv2.multiply(room, cv2.bitwise_not(person3), scale=1.0 / 255.0)
        return cv2.add(kept, behind)

    # Blue, green, red to the form cameras use: brightness, then two colour values at half size
    # (BT.601, "video" range, as OpenCV's own conversion gives it; checked against it on
    # 30 Dec 2026: never more than 1 of 255 apart).
    TO_CAMERA_FORM = np.float32([[0.098, 0.504, 0.257, 16],
                                 [0.439, -0.291, -0.148, 128],
                                 [-0.071, -0.368, 0.439, 128]])

    def into_store(self, picture, outline, strength, luma, chroma):
        """The same picture as apply(), written straight into a slot of the camera's frame store.

        Person and room are joined in the form cameras use: brightness at full size, colour at
        half size. That is a third of the numbers of three full-size colours, and the outline
        already has the colour's size: 3 ms instead of 11.
        """
        w, h = self.width, self.height
        quarter = h // 4
        planar = cv2.cvtColor(picture, cv2.COLOR_BGR2YUV_I420)
        y = planar[:h]
        u = planar[h:h + quarter].reshape(h // 2, w // 2)
        v = planar[h + quarter:].reshape(h // 2, w // 2)
        strength = float(min(1.0, max(0.0, strength)))
        if strength <= 0.01:
            luma[:] = y
            chroma[:, 0::2] = u
            chroma[:, 1::2] = v
            return
        room_y, room_u, room_v = cv2.split(cv2.transform(self._room(picture, outline, strength), self.TO_CAMERA_FORM))
        if outline.shape[0] != h // 2 or outline.shape[1] != w // 2:
            outline = cv2.resize(outline, (w // 2, h // 2), interpolation=cv2.INTER_LINEAR)
        rest = cv2.bitwise_not(outline)
        person = cv2.resize(outline, (w, h), interpolation=cv2.INTER_LINEAR)
        room_y = cv2.resize(room_y, (w, h), interpolation=cv2.INTER_LINEAR)
        luma[:] = cv2.add(cv2.multiply(y, person, scale=1.0 / 255.0),
                          cv2.multiply(room_y, cv2.bitwise_not(person), scale=1.0 / 255.0))
        chroma[:, 0::2] = cv2.add(cv2.multiply(u, outline, scale=1.0 / 255.0), cv2.multiply(room_u, rest, scale=1.0 / 255.0))
        chroma[:, 1::2] = cv2.add(cv2.multiply(v, outline, scale=1.0 / 255.0), cv2.multiply(room_v, rest, scale=1.0 / 255.0))


# ---------------------------------------------------------------------------------------------
# The helper process that finds the person
# ---------------------------------------------------------------------------------------------

_k32 = ctypes.WinDLL("kernel32", use_last_error=True)
_k32.CreateEventW.restype = wintypes.HANDLE
_k32.CreateEventW.argtypes = [ctypes.c_void_p, wintypes.BOOL, wintypes.BOOL, wintypes.LPCWSTR]
_k32.OpenEventW.restype = wintypes.HANDLE
_k32.OpenEventW.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.LPCWSTR]
_k32.SetEvent.argtypes = [wintypes.HANDLE]
_k32.WaitForSingleObject.argtypes = [wintypes.HANDLE, wintypes.DWORD]
_k32.CloseHandle.argtypes = [wintypes.HANDLE]


class MatteLink:
    """The shared memory and the two signals between the camera part and its helper.

    Numbers (32 bit each): 0 magic, 1 state (0 loading, 1 ready, 2 failed), 2 number of the
    picture lying here, 3 number of the picture the outline lying here belongs to, 4 where it
    runs (1 graphics card, 2 processor), 5 cost of one outline in tenths of a millisecond,
    6 stop, 7 goes up by one before and after the picture is written (odd: being written),
    8 outlines made so far. Then a short text (why it failed), the picture, the outline.
    """

    MAGIC = 0x4D434453          # "SDCM"
    TEXT, TEXT_SIZE = 256, 1024
    PICTURE = 4096
    OUTLINE = PICTURE + ((LOOK_W * LOOK_H * 3 + 4095) & ~4095)
    SIZE = OUTLINE + ((LOOK_W * LOOK_H + 4095) & ~4095)

    def __init__(self, tag, create):
        self.map = mmap.mmap(-1, self.SIZE, tagname="StudioDisplayCamera.Matte." + tag)
        self.head = np.frombuffer(self.map, dtype=np.uint32, count=16)
        self.picture = np.frombuffer(self.map, dtype=np.uint8, count=LOOK_W * LOOK_H * 3,
                                     offset=self.PICTURE).reshape(LOOK_H, LOOK_W, 3)
        self.outline = np.frombuffer(self.map, dtype=np.uint8, count=LOOK_W * LOOK_H,
                                     offset=self.OUTLINE).reshape(LOOK_H, LOOK_W)
        names = ["StudioDisplayCamera.Matte.%s.%s" % (tag, kind) for kind in ("Go", "Done")]
        if create:
            self.head[:] = 0
            self.head[0] = self.MAGIC
            self.go, self.done = (_k32.CreateEventW(None, False, False, name) for name in names)
        else:
            if int(self.head[0]) != self.MAGIC:
                raise OSError("the camera part's shared memory is not there")
            self.go, self.done = (_k32.OpenEventW(0x00100002, False, name) for name in names)
        if not self.go or not self.done:
            raise OSError("cannot make the signals to the helper")

    def text(self):
        raw = bytes(self.map[self.TEXT:self.TEXT + self.TEXT_SIZE])
        return raw.split(b"\0", 1)[0].decode("utf-8", "replace")

    def set_text(self, text):
        raw = text.encode("utf-8")[:self.TEXT_SIZE - 1]
        self.map[self.TEXT:self.TEXT + len(raw) + 1] = raw + b"\0"

    def close(self):
        self.head = self.picture = self.outline = None
        for handle in (self.go, self.done):
            if handle:
                _k32.CloseHandle(handle)
        self.go = self.done = None
        try:
            self.map.close()
        except (BufferError, ValueError):
            pass


class MatteWorker:
    """The camera part's side of the helper process.

    Each picture is handed over with a number. It comes back, about two thirds of a picture's
    time later, together with its own outline: the stream shows that pair. Person and outline
    are always of the same moment, so the edge never trails behind a moving head; the price
    is that the call sees everything a thirtieth of a second later.
    """

    _count = itertools.count(1)

    def __init__(self):
        self.tag = "%d.%d" % (os.getpid(), next(self._count))
        self.link = MatteLink(self.tag, create=True)
        self.kept = {}              # the pictures handed over lately, by number
        self.process = None
        self.spawning = True
        self.spawn_error = ""
        # Starting a program takes a third of a second on a busy laptop: not in the picture's way.
        threading.Thread(target=self._spawn, daemon=True).start()

    def _spawn(self):
        try:
            self.process = subprocess.Popen(
                [sys.executable, WORKER, "--parent", str(os.getpid()), "--tag", self.tag],
                cwd=HERE, creationflags=0x08000000, close_fds=True)      # no console window
        except OSError as error:
            self.spawn_error = str(error)
        self.spawning = False

    # -- how it is doing ---------------------------------------------------------------------

    def is_alive(self):
        return self.spawning or (self.process is not None and self.process.poll() is None)

    @property
    def ready(self):
        return self.link is not None and int(self.link.head[1]) == 1 and self.is_alive()

    @property
    def failed(self):
        if self.spawn_error or self.link is None:
            return self.spawn_error
        return self.link.text() if int(self.link.head[1]) == 2 else ""

    @property
    def note(self):
        """How long the helper took to get ready, in its own words."""
        return self.link.text() if self.link is not None and int(self.link.head[1]) == 1 else ""

    @property
    def where(self):
        return {1: "Dml", 2: "CPU"}.get(int(self.link.head[4]), "") if self.link is not None else ""

    @property
    def cost(self):
        return int(self.link.head[5]) / 10.0 if self.link is not None else 0.0

    # -- pictures in, outlines out -----------------------------------------------------------

    def offer(self, number, picture):
        link = self.link
        link.head[7] += 1
        cv2.resize(picture, (LOOK_W, LOOK_H), dst=link.picture, interpolation=cv2.INTER_LINEAR)
        link.head[2] = number & 0xFFFFFFFF
        link.head[7] += 1
        self.kept[number & 0xFFFFFFFF] = picture
        if len(self.kept) > 4:
            for old in sorted(self.kept, key=lambda n: (number - n) & 0xFFFFFFFF, reverse=True)[:len(self.kept) - 4]:
                del self.kept[old]
        _k32.SetEvent(link.go)

    def newer(self, than, wait=0.0):
        """The newest finished (number, outline, picture) unless it is number `than`; waits a moment for one."""
        link = self.link
        for attempt in (0, 1):
            if int(link.head[8]):
                number = int(link.head[3])
                if number != than and number in self.kept:
                    outline = link.outline.copy()
                    if int(link.head[3]) == number:                      # not replaced while we copied
                        return number, outline, self.kept[number]
            if attempt == 0:
                if wait <= 0 or _k32.WaitForSingleObject(link.done, max(1, int(wait * 1000))) != 0:
                    return None
        return None

    def stop(self):
        """Tells the helper to end and returns at once; the tidying up is done beside the pictures."""
        link, self.link = self.link, None
        self.kept = {}
        if link is None:
            return
        link.head[6] = 1
        _k32.SetEvent(link.go)
        threading.Thread(target=self._put_away, args=(link,), daemon=True).start()

    def _put_away(self, link):
        while self.spawning:
            time.sleep(0.05)
        process = self.process
        if process is not None:
            try:
                process.wait(5)                 # letting go of the graphics card takes a second or two
            except subprocess.TimeoutExpired:
                process.kill()
        link.close()
