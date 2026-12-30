"""Studio Display: the camera that follows you and zooms.

The screen's own camera refuses pan and zoom orders from Windows, so this program does the
cameraman's work itself: it reads the camera's whole picture, finds the face, cuts out the part
around it and puts that part into the frame store, from where our own camera, "Studio Display
(follows you)", hands it to whichever call program picked that camera.

The Studio Display app starts this program when a call program begins to show that camera and
ends it when the call program stops, so the real camera is on only then. Nothing is stored and
nothing leaves this computer.

Started by the Studio Display tray app:   pythonw follow.py --parent <pid>
For a try-out without the app or a call:  python  follow.py --force 12 --dump some_folder
"""
import argparse
import ctypes
import json
import math
import os
import queue
import sys
import threading
import time
from ctypes import POINTER, byref, c_long, c_ulong, c_void_p, c_wchar_p, wintypes

import cv2
import numpy as np

try:
    import backdrop                       # the blurred room behind the person
except Exception:                         # without it the camera still follows; only the blur is gone
    backdrop = None

HERE = os.path.dirname(os.path.abspath(__file__))
CONTROL_PATH = os.path.join(HERE, "control.json")
STATUS_PATH = os.path.join(HERE, "status.json")
LOG_PATH = os.path.join(HERE, "follow.log")
MODEL_PATH = os.path.join(HERE, "face_detection_yunet_2023mar.onnx")

CAMERA_NAME = "Studio Display Camera"
SOURCE_W, SOURCE_H = 1760, 1328          # the camera's whole picture
OUT_W, OUT_H = 1280, 720                 # what the virtual camera shows (calls send no more than this)
ASPECT = OUT_W / OUT_H
TOP_MARGIN = 60                          # the top rows are darkened by the screen's own edge
DETECT_SCALE = 0.5                       # faces are searched in a half-size copy ...
DETECT_SCALE_NEAR = 0.25                 # ... or a quarter-size one while the person is near
DETECT_RATE = 12                         # looks for faces this many times a second
FPS = 30

# One worker thread is enough, and it keeps the laptop cool: left alone, OpenCV keeps every
# processor core spinning while it waits for the next picture.
cv2.setNumThreads(1)

DEFAULTS = {
    "tightness": 0.32,      # far away: how much of the picture's height the face fills
    "near_fill": 0.55,      # at the desk: the same; between the two it changes evenly with the zoom
    "fill_limit": 0.68,     # very near: the face never fills more than this, the picture moves out
    "max_zoom": 4.0,        # never cut out less than 1/max_zoom of the picture
    "follow_zoom": 1.5,     # while following, stay this far in: it is the room to slide sideways in.
                            # NVIDIA Broadcast's following slides well for the same reason: its
                            # picture is always moved in. The panel's Wide/Close slider sets this.
    "edge_room": 0.0,       # OFF. The cut-out could reach this far (of its width) past the camera's
                            # side, the missing part made up as a soft blur. It was built and
                            # looked wrong: a made-up side is seen at once. Leave it off.
    "pan_seconds": 0.8,     # how long a move takes
    "zoom_seconds": 1.2,    # zoom is slower: a fast zoom is what people notice
    "deadband": 0.06,       # how far off centre you may sit before the picture moves
    "zoom_deadband": 0.10,  # how much nearer/farther before the zoom changes
    "dwell_seconds": 0.35,  # ... and for how long
    "lost_seconds": 6.0,    # without a face this long, go back to the wide picture
    "face_up": 0.10,        # the face sits this much above the middle
    "everyone": False,      # False: follow one person. True: keep everybody in the picture
    "blur": False,          # the room behind the person is blurred, the way a lens does it (backdrop.py)
    "blur_strength": 0.55,  # 0: only a little soft .. 1: the room is shapes and light
    "debug": False,
}


_log_lines = queue.SimpleQueue()
_log_writer = None


def log(message):
    """Notes a line for the log. The writing is done beside the pictures: a disk that is busy
    for a moment must not make the camera wait."""
    global _log_writer
    _log_lines.put("%s %s\n" % (time.strftime("%Y-%m-%d %H:%M:%S"), message))
    if _log_writer is None:
        _log_writer = threading.Thread(target=_write_log, daemon=True)
        _log_writer.start()


def _write_log():
    while True:
        line = _log_lines.get()
        if line is None:
            return
        try:
            if os.path.exists(LOG_PATH) and os.path.getsize(LOG_PATH) > 400_000:
                os.replace(LOG_PATH, LOG_PATH + ".old")
            with open(LOG_PATH, "a", encoding="utf-8") as f:
                f.write(line)
        except OSError:
            pass
        if sys.stdout:
            try:
                sys.stdout.write(line)
                sys.stdout.flush()
            except (OSError, ValueError):
                pass


def log_close():
    """Before the program ends: lets the last lines reach the file."""
    if _log_writer is not None:
        _log_lines.put(None)
        _log_writer.join(2.0)


# ---------------------------------------------------------------------------------------------
# Windows plumbing
# ---------------------------------------------------------------------------------------------

kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
ole32 = ctypes.OleDLL("ole32")
oleaut32 = ctypes.OleDLL("oleaut32")

kernel32.CreateFileMappingW.restype = wintypes.HANDLE
kernel32.CreateFileMappingW.argtypes = [wintypes.HANDLE, c_void_p, wintypes.DWORD, wintypes.DWORD,
                                        wintypes.DWORD, c_wchar_p]
kernel32.MapViewOfFile.restype = c_void_p
kernel32.MapViewOfFile.argtypes = [wintypes.HANDLE, wintypes.DWORD, wintypes.DWORD, wintypes.DWORD,
                                   ctypes.c_size_t]
kernel32.UnmapViewOfFile.argtypes = [c_void_p]
kernel32.CloseHandle.argtypes = [wintypes.HANDLE]
kernel32.OpenProcess.restype = wintypes.HANDLE
kernel32.OpenProcess.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.DWORD]
kernel32.WaitForSingleObject.argtypes = [wintypes.HANDLE, wintypes.DWORD]
kernel32.OpenFileMappingW.restype = wintypes.HANDLE
kernel32.OpenFileMappingW.argtypes = [wintypes.DWORD, wintypes.BOOL, c_wchar_p]
kernel32.OpenEventW.restype = wintypes.HANDLE
kernel32.OpenEventW.argtypes = [wintypes.DWORD, wintypes.BOOL, c_wchar_p]


class GUID(ctypes.Structure):
    _fields_ = [("a", wintypes.DWORD), ("b", wintypes.WORD), ("c", wintypes.WORD), ("d", ctypes.c_ubyte * 8)]

    def __init__(self, text):
        super().__init__()
        ole32.CLSIDFromString(c_wchar_p(text), byref(self))


def _com(obj, index, restype, argtypes, *args):
    vtable = ctypes.cast(obj, POINTER(POINTER(c_void_p))).contents
    return ctypes.WINFUNCTYPE(restype, c_void_p, *argtypes)(vtable[index])(obj, *args)


def _release(obj):
    if obj:
        _com(obj, 2, c_ulong, ())


def video_device_names():
    """Camera names in DirectShow's order, which is the order OpenCV's camera numbers follow."""
    names = []
    try:
        ole32.CoInitializeEx(None, 0)
    except OSError:
        pass
    dev_enum = c_void_p()
    ole32.CoCreateInstance(byref(GUID("{62BE5D10-60EB-11D0-BD3B-00A0C911CE86}")), None, 1,
                           byref(GUID("{29840822-5B84-11D0-BD3B-00A0C911CE86}")), byref(dev_enum))
    monikers = c_void_p()
    category = GUID("{860BB310-5D01-11D0-BD3B-00A0C911CE86}")
    hr = _com(dev_enum, 3, c_long, (POINTER(GUID), POINTER(c_void_p), wintypes.DWORD),
              byref(category), byref(monikers), 0)
    if hr != 0 or not monikers:
        _release(dev_enum)
        return names
    bag_iid = GUID("{55272A00-42CB-11CE-8135-00AA004BB851}")
    while True:
        moniker, fetched = c_void_p(), c_ulong()
        hr = _com(monikers, 3, c_long, (c_ulong, POINTER(c_void_p), POINTER(c_ulong)),
                  1, byref(moniker), byref(fetched))
        if hr != 0 or not moniker:
            break
        name = ""
        bag = c_void_p()
        hr = _com(moniker, 9, c_long, (c_void_p, c_void_p, POINTER(GUID), POINTER(c_void_p)),
                  None, None, byref(bag_iid), byref(bag))
        if hr == 0 and bag:
            variant = (ctypes.c_ubyte * 24)()
            hr = _com(bag, 3, c_long, (c_wchar_p, c_void_p, c_void_p), "FriendlyName", variant, None)
            if hr == 0 and ctypes.cast(variant, POINTER(wintypes.WORD))[0] == 8:  # VT_BSTR
                name = ctypes.wstring_at(ctypes.cast(variant, POINTER(c_void_p))[1])
            oleaut32.VariantClear(variant)
            _release(bag)
        names.append(name)
        _release(moniker)
    _release(monikers)
    _release(dev_enum)
    return names


def process_is_alive(pid):
    handle = kernel32.OpenProcess(0x00100000, False, pid)  # SYNCHRONIZE
    if not handle:
        return False
    try:
        return kernel32.WaitForSingleObject(handle, 0) == 0x102  # WAIT_TIMEOUT: still running
    finally:
        kernel32.CloseHandle(handle)


# ---------------------------------------------------------------------------------------------
# The frame store: where finished pictures are put for our own camera to hand on
# ---------------------------------------------------------------------------------------------

class FrameStore:
    """Three picture slots in shared memory, made by the Studio Display app.

    Layout (all numbers 32 bit): magic "SDCF", version, width, height, frame time, slots,
    slot size, first slot's offset, pictures written, newest slot, time of the newest picture.
    Pictures are NV12: the brightness plane, then the colour plane with U and V side by side.
    """

    FRAMES = "StudioDisplayCamera.Frames"
    RUN = "StudioDisplayCamera.Run"
    MAGIC = 0x46434453
    FIRST = 4096

    def __init__(self, width, height, create=False):
        self.width, self.height = width, height
        self.picture = width * height * 3 // 2
        self.slot_size = (self.picture + 4095) & ~4095
        self.size = self.FIRST + 3 * self.slot_size
        self.count = 0

        self.handle = kernel32.OpenFileMappingW(0x0006, False, self.FRAMES)
        made = False
        if not self.handle:
            if not create:
                raise OSError("the Studio Display app has not made the frame store")
            self.handle = kernel32.CreateFileMappingW(wintypes.HANDLE(-1), None, 0x04, 0, self.size, self.FRAMES)
            made = True
        if not self.handle:
            raise OSError("cannot open the frame store (error %d)" % ctypes.get_last_error())
        self.view = kernel32.MapViewOfFile(self.handle, 0x0006, 0, 0, 0)
        if not self.view:
            raise OSError("cannot map the frame store")
        self.memory = np.ctypeslib.as_array((ctypes.c_ubyte * self.size).from_address(self.view))
        self.header = self.memory[:64].view(np.uint32)
        if made:
            self.header[:] = 0
            self.header[0:8] = [self.MAGIC, 1, width, height, 10_000_000 // FPS, 3, self.slot_size, self.FIRST]
        elif (int(self.header[0]) != self.MAGIC or int(self.header[2]) != width or int(self.header[3]) != height
              or int(self.header[6]) != self.slot_size):
            raise OSError("the frame store is not the size this program writes")
        self.count = int(self.header[8])
        # Signalled by the app for as long as a call program is showing our camera.
        self.run_event = kernel32.OpenEventW(0x00100000, False, self.RUN)

    def wanted(self):
        """True while the app says pictures are wanted (always, when run without the app)."""
        if not self.run_event:
            return True
        return kernel32.WaitForSingleObject(self.run_event, 0) == 0

    def slot(self):
        """The (luma, chroma) arrays of the slot the next picture goes into."""
        index = (self.count + 1) % 3
        start = self.FIRST + index * self.slot_size
        luma_end = start + self.width * self.height
        luma = self.memory[start:luma_end].reshape(self.height, self.width)
        chroma = self.memory[luma_end:start + self.picture].reshape(self.height // 2, self.width)
        return luma, chroma

    def publish(self):
        """Tells our camera that the slot from slot() now holds the newest finished picture."""
        self.count += 1
        self.header[9] = self.count % 3
        self.header[10] = kernel32.GetTickCount() & 0xFFFFFFFF
        self.header[8] = self.count

    def close(self):
        if self.handle:
            self.memory = self.header = None
            kernel32.UnmapViewOfFile(self.view)
            kernel32.CloseHandle(self.handle)
            if self.run_event:
                kernel32.CloseHandle(self.run_event)
            self.handle = None


# ---------------------------------------------------------------------------------------------
# Finding faces, on its own thread so the picture never waits for it
# ---------------------------------------------------------------------------------------------

class FaceFinder(threading.Thread):
    def __init__(self):
        super().__init__(daemon=True)
        self.detector = cv2.FaceDetectorYN.create(MODEL_PATH, "", (320, 240), 0.6, 0.3, 50)
        self.lock = threading.Lock()
        self.wake = threading.Event()
        self.pending = None
        self.result = None      # (time, [faces as (cx, cy, w, h, score) in whole-picture pixels])
        self.running = True
        self.rate = 0.0
        self.near = False       # the person we follow is near: a small copy is enough to find them

    def offer(self, frame, stamp):
        with self.lock:
            self.pending = (frame, stamp)
        self.wake.set()

    def take(self):
        with self.lock:
            result, self.result = self.result, None
        return result

    def stop(self):
        self.running = False
        self.wake.set()

    def run(self):
        last = time.perf_counter()
        period = 1.0 / DETECT_RATE
        while self.running:
            self.wake.wait(0.5)
            self.wake.clear()
            with self.lock:
                job, self.pending = self.pending, None
            if job is None:
                continue
            frame, stamp = job
            scale = DETECT_SCALE_NEAR if self.near else DETECT_SCALE
            size = (int(frame.shape[1] * scale), int(frame.shape[0] * scale))
            try:
                small = cv2.resize(frame, size, interpolation=cv2.INTER_AREA)
                self.detector.setInputSize(size)
                _, found = self.detector.detect(small)
            except cv2.error as error:
                log("face finder: %s" % error)
                time.sleep(0.5)
                continue
            faces = []
            if found is not None:
                for row in found:
                    x, y, w, h = (float(v) / scale for v in row[:4])
                    if w < 24 or h < 24:
                        continue
                    faces.append((x + w / 2, y + h / 2, w, h, float(row[14])))
            with self.lock:
                self.result = (stamp, faces)
            spare = period - (time.perf_counter() - last)
            if spare > 0:
                time.sleep(spare)
            now = time.perf_counter()
            self.rate = 0.9 * self.rate + 0.1 * (1.0 / max(1e-3, now - last))
            last = now


# ---------------------------------------------------------------------------------------------
# The cameraman: which part of the picture to show
# ---------------------------------------------------------------------------------------------

def smooth_damp(value, speed, target, seconds, dt):
    """A critically damped spring: starts gently, arrives gently, never overshoots."""
    omega = 2.0 / max(1e-3, seconds)
    x = omega * dt
    decay = 1.0 / (1.0 + x + 0.48 * x * x + 0.235 * x * x * x)
    change = value - target
    temp = (speed + omega * change) * dt
    speed = (speed - omega * temp) * decay
    return target + (change + temp) * decay, speed


class Track:
    """One face followed from picture to picture."""

    __slots__ = ("cx", "cy", "h", "born", "seen", "anchor", "moved", "alive")

    def __init__(self, cx, cy, h, now):
        self.cx, self.cy, self.h = cx, cy, h
        self.born = self.seen = now
        self.anchor = None      # where it rested in its first half second
        self.moved = 0.0        # the farthest it has been from there
        self.alive = False      # a photo on the wall never moves; a person always does

    def update(self, cx, cy, h, now):
        keep = math.exp(-min(1.0, max(0.0, now - self.seen)) / 0.22)   # steadies the finder's trembling
        self.cx = keep * self.cx + (1 - keep) * cx
        self.cy = keep * self.cy + (1 - keep) * cy
        self.h = keep * self.h + (1 - keep) * h
        self.seen = now
        if self.anchor is None:
            if now - self.born >= 0.5:
                self.anchor = (self.cx, self.cy, self.h)
            return
        ax, ay, ah = self.anchor
        self.moved = max(self.moved, math.hypot(self.cx - ax, self.cy - ay))
        if self.moved > max(5.0, 0.03 * ah) or abs(math.log(self.h / ah)) > 0.15:
            self.alive = True


class Cameraman:
    """Holds the shot still while you sit, glides after you when you really move."""

    WIDE_H = SOURCE_W / ASPECT                      # tallest cut-out that still fits the width

    def __init__(self, options):
        self.options = options
        self.cx, self.cy, self.log_h = SOURCE_W / 2, SOURCE_H / 2, math.log(self.WIDE_H)
        self.vx = self.vy = self.vh = 0.0
        self.target = (self.cx, self.cy, self.log_h)
        self.tracks = []
        self.who = None                 # the track we follow
        self.subject = None             # (cx, cy, h) to frame
        self.subject_seen = 0.0
        self.rival_since = None
        self.following = False
        self.out_since = None
        self.settled_since = None
        self.first_shot = True
        self.state = "searching"
        self.wish = None                # the settings the current shot was framed with

    # -- who ---------------------------------------------------------------------------------

    def see(self, faces, now):
        """Takes the faces found in one picture: (cx, cy, w, h, score) each."""
        free = list(self.tracks)
        for cx, cy, _w, h, _score in sorted(faces, key=lambda f: -f[3]):
            best, best_d = None, 1e9
            for track in free:
                d = math.hypot(track.cx - cx, track.cy - cy)
                if d < 0.7 * max(track.h, h) and 0.55 < h / track.h < 1.8 and d < best_d:
                    best, best_d = track, d
            if best is None:
                self.tracks.append(Track(cx, cy, h, now))
            else:
                free.remove(best)
                best.update(cx, cy, h, now)
        self.tracks = [t for t in self.tracks if now - t.seen < 2.0]

        people = [t for t in self.tracks if t.alive]
        if self.who is not None and self.who not in self.tracks:
            self.who = None
        if not people:
            return
        if self.options["everyone"]:
            fresh = [t for t in people if now - t.seen < 0.6] or people
            left = min(t.cx - t.h * 0.4 for t in fresh)
            right = max(t.cx + t.h * 0.4 for t in fresh)
            top = min(t.cy - t.h / 2 for t in fresh)
            bottom = max(t.cy + t.h / 2 for t in fresh)
            tallest = max(t.h for t in fresh)
            # A group is framed by its spread; one face by its own size.
            height = max(tallest, (bottom - top) * 0.75, (right - left) / ASPECT * 0.55)
            self.subject = ((left + right) / 2, (top + bottom) / 2, height)
            self.subject_seen = max(t.seen for t in fresh)
            return

        biggest = max(people, key=lambda t: t.h)
        if self.who is None:
            self.who, self.rival_since = biggest, None
        elif biggest is not self.who and biggest.h > 1.6 * self.who.h:
            # Somebody clearly nearer the camera for a while takes over (they sat down at the desk).
            if self.rival_since is None:
                self.rival_since = now
            elif now - self.rival_since > 2.5:
                self.who, self.rival_since = biggest, None
        else:
            self.rival_since = None
        self.subject = (self.who.cx, self.who.cy, self.who.h)
        self.subject_seen = self.who.seen

    # -- where -------------------------------------------------------------------------------

    def _ideal(self):
        """The cut-out that frames the subject as wished: (cx, cy, log height)."""
        sx, sy, sh = self.subject
        o = self.options
        # How far in, from how big the face is (that is: how far away the person sits).
        #  - At the desk the cut-out stays follow_zoom in. A cut-out as wide as the camera's whole
        #    picture cannot slide at all; this is the room it slides sideways in.
        #  - Leaning or stepping back moves it in at once, so the face keeps its size; the farther
        #    away, the more of the person is shown (from near_fill down to tightness at max_zoom).
        #  - Coming very near moves it out again, so the face never fills more than fill_limit.
        #
        # follow_zoom is the panel's Wide/Close slider, and it is THE setting for how close the
        # picture is: the three face sizes below are written for 1.5 and grow or shrink with it,
        # so the slider moves the whole picture in or out, at the desk and far away alike.
        z0 = min(3.0, max(1.0, o["follow_zoom"]))
        z_max = max(z0, o["max_zoom"])
        closer = z0 / 1.5
        t_far = min(0.9, max(0.05, o["tightness"] * closer))
        t_near = min(0.92, max(t_far, o["near_fill"] * closer))
        t_most = min(0.95, max(t_near, o["fill_limit"] * closer))
        share = max(1e-3, sh / self.WIDE_H)             # the face's part of the whole picture's height
        k = (t_near - t_far) / max(1e-6, z_max - z0)
        stepping_back = (t_near + k * z0) / (share + k)
        at_least = min(z0, max(1.0, t_most / share))
        zoom = min(z_max, max(at_least, stepping_back))
        height = self.WIDE_H / zoom

        # How far in is decided by how far away the person is, and by nothing else. A rule that
        # also moved in when somebody neared the picture's side was tried and thrown out the same
        # evening ("it sees me but zooms extremely bad"): it pushed in on a
        # face that the camera itself was already cutting off. Sideways, the cut-out slides
        # gently as far as the camera's picture goes and then simply stays, like any camera.
        return self._fit(sx, sy + o["face_up"] * height, math.log(height))

    def _fit(self, cx, cy, log_h):
        height = math.exp(log_h)
        width = height * ASPECT
        # Sideways the cut-out may hang a little over the camera's own edge (see edge_room).
        over = width * min(0.45, max(0.0, self.options.get("edge_room", 0.0)))
        cx = min(SOURCE_W - width / 2 + over, max(width / 2 - over, cx))
        cy = min(SOURCE_H - height / 2, max(TOP_MARGIN + height / 2, cy))
        return cx, cy, log_h

    def step(self, now, dt):
        o = self.options
        age = now - self.subject_seen if self.subject is not None else 1e9

        if self.subject is None or age > o["lost_seconds"]:
            # Nobody: drift back to the wide picture so whoever comes is seen.
            self.state = "searching"
            self.following = False
            self.first_shot = True
            self.target = self._fit(SOURCE_W / 2, SOURCE_H / 2, math.log(self.WIDE_H))
            pan_t, zoom_t = 2.0, 2.5
        else:
            self.state = "following"
            ideal = self._ideal()
            wish = (o["follow_zoom"], o["tightness"], o["max_zoom"])
            if wish != self.wish:
                # The slider was moved: go to the new framing now, do not wait for the person to move.
                self.wish = wish
                if not self.first_shot:
                    self.following, self.settled_since = True, None
            if age > 0.6 and not self.following:
                pass                    # looked away or covered for a moment: keep the shot
            elif self.first_shot:
                self.target, self.following, self.first_shot = ideal, True, False
                self.settled_since = None
            else:
                height = math.exp(self.target[2])
                off_x = abs(ideal[0] - self.target[0]) / (height * ASPECT)
                off_y = abs(ideal[1] - self.target[1]) / height
                off_z = abs(ideal[2] - self.target[2])
                if self.following:
                    self.target = ideal
                    calm = (off_x < 0.02 and off_y < 0.02 and off_z < 0.04 and
                            abs(self.cx - ideal[0]) < 0.03 * height * ASPECT and
                            abs(self.cy - ideal[1]) < 0.03 * height and
                            abs(self.log_h - ideal[2]) < 0.05)
                    if not calm:
                        self.settled_since = None
                    elif self.settled_since is None:
                        self.settled_since = now
                    elif now - self.settled_since > 0.8:
                        self.following = False
                        self.out_since = None
                else:
                    outside = (off_x > o["deadband"] or off_y > o["deadband"] or
                               off_z > math.log(1 + o["zoom_deadband"]))
                    urgent = off_x > 0.3 or off_y > 0.3
                    if not outside:
                        self.out_since = None
                    elif self.out_since is None:
                        self.out_since = now
                    if outside and (urgent or now - self.out_since >= o["dwell_seconds"]):
                        self.following = True
                        self.settled_since = None
                        self.target = ideal
            pan_t, zoom_t = o["pan_seconds"], o["zoom_seconds"]

        self.cx, self.vx = smooth_damp(self.cx, self.vx, self.target[0], pan_t, dt)
        self.cy, self.vy = smooth_damp(self.cy, self.vy, self.target[1], pan_t, dt)
        self.log_h, self.vh = smooth_damp(self.log_h, self.vh, self.target[2], zoom_t, dt)
        self.cx, self.cy, self.log_h = self._fit(self.cx, self.cy, self.log_h)

    def crop(self):
        """(left, top, width, height) of the cut-out, in whole-picture pixels."""
        height = math.exp(self.log_h)
        width = height * ASPECT
        return self.cx - width / 2, self.cy - height / 2, width, height

    @property
    def zoom(self):
        return self.WIDE_H / math.exp(self.log_h)


# ---------------------------------------------------------------------------------------------
# The engine
# ---------------------------------------------------------------------------------------------

class Engine:
    def __init__(self, args):
        self.args = args
        self.options = dict(DEFAULTS)
        self.control_stamp = None
        self.quit = False
        self.status = {"state": "starting", "detail": ""}
        self.status_written = 0.0
        self.fps = 0.0
        self.store = None
        self.capture = None
        self.finder = None
        self.man = None
        self.has_nv12 = hasattr(cv2, "COLOR_BGR2YUV_NV12")
        self.matte = None           # the helper process that finds the person, while blur is on
        self.lens = None            # what blurs the room
        self.nobody = None          # an outline with nobody in it: everything is room
        self.matte_shown = None     # the number of the picture shown last with its outline
        self.matte_at = 0.0         # ... and when
        self.matte_tried = -1e9
        self.blur_state = "off"     # off, starting, on, unavailable
        self.pictures = 0           # counts every picture handed to the helper
        self.note = None            # (state, detail) for the status file; the office thread writes it
        self.office = None

    # -- settings and status -----------------------------------------------------------------

    def read_control(self):
        try:
            stamp = os.path.getmtime(CONTROL_PATH)
        except OSError:
            return
        if stamp == self.control_stamp:
            return
        self.control_stamp = stamp
        try:
            with open(CONTROL_PATH, "r", encoding="utf-8-sig") as f:
                data = json.load(f)
        except (OSError, ValueError) as error:
            log("control file unreadable: %s" % error)
            return
        if data.get("quit"):
            self.quit = True
        fresh = {}
        for key, default in DEFAULTS.items():
            if key in data:
                try:
                    fresh[key] = type(default)(data[key])
                except (TypeError, ValueError):
                    pass
        limits = {"tightness": (0.1, 0.8), "max_zoom": (1.0, 8.0), "follow_zoom": (1.0, 3.0), "blur_strength": (0.0, 1.0)}
        for key, (low, high) in limits.items():
            if key in fresh:
                fresh[key] = min(high, max(low, fresh[key]))
        self.options.update(fresh)          # in one go: the pictures' thread reads these meanwhile

    def write_status(self, state, detail="", force=False):
        now = time.time()
        changed = (state != self.status.get("state") or detail != self.status.get("detail")
                   or self.blur_state != self.status.get("blur"))
        if not (changed or force or now - self.status_written > 1.0):
            return
        if changed:
            log("state: %s %s%s" % (state, detail, "" if self.blur_state == "off" else ", blur " + self.blur_state))
        self.status = {
            "state": state, "detail": detail, "time": now, "pid": os.getpid(),
            "fps": round(self.fps, 1),
            "zoom": round(self.man.zoom, 2) if self.man else 1.0,
            "finder_rate": round(self.finder.rate, 1) if self.finder else 0.0,
            "blur": self.blur_state,
            "outline_ms": round(self.matte.cost, 1) if self.matte else 0.0,
        }
        self.status_written = now
        try:
            temp = STATUS_PATH + ".tmp"
            with open(temp, "w", encoding="utf-8") as f:
                json.dump(self.status, f)
            os.replace(temp, STATUS_PATH)
        except OSError:
            pass

    def office_work(self):
        """Reads the settings file and writes the status file, five times a second, beside the
        pictures. Both are small, but a disk busy for a moment made the camera wait for them
        (30 Dec 2026, the laptop's memory full: "reading the settings and writing the status
        took 0.68 s")."""
        while self.office is not None:
            self.read_control()
            note = self.note
            if note is not None:
                self.write_status(*note)
            time.sleep(0.2)

    def should_stop(self):
        if self.quit:
            return True
        if self.args.parent and not process_is_alive(self.args.parent):
            log("the tray app is gone: stopping too")
            return True
        return False

    # -- the real camera ---------------------------------------------------------------------

    def open_camera(self):
        names = video_device_names()
        index = next((i for i, n in enumerate(names) if CAMERA_NAME.lower() in n.lower()), None)
        if index is None:
            return "the screen's camera is not there"
        fourcc = cv2.VideoWriter_fourcc(*"MJPG")
        capture = cv2.VideoCapture(index, cv2.CAP_DSHOW, [
            cv2.CAP_PROP_FOURCC, fourcc,
            cv2.CAP_PROP_FRAME_WIDTH, SOURCE_W,
            cv2.CAP_PROP_FRAME_HEIGHT, SOURCE_H,
            cv2.CAP_PROP_FPS, FPS,
        ])
        if not capture.isOpened():
            capture.release()
            return "the screen's camera is busy in another program"
        width = int(capture.get(cv2.CAP_PROP_FRAME_WIDTH))
        height = int(capture.get(cv2.CAP_PROP_FRAME_HEIGHT))
        if (width, height) != (SOURCE_W, SOURCE_H):
            capture.set(cv2.CAP_PROP_FOURCC, fourcc)
            capture.set(cv2.CAP_PROP_FRAME_WIDTH, SOURCE_W)
            capture.set(cv2.CAP_PROP_FRAME_HEIGHT, SOURCE_H)
            width = int(capture.get(cv2.CAP_PROP_FRAME_WIDTH))
            height = int(capture.get(cv2.CAP_PROP_FRAME_HEIGHT))
        ok, frame = capture.read()
        if not ok or frame is None:
            capture.release()
            return "the screen's camera gives no picture"
        log("camera open: %dx%d (asked %dx%d), camera number %d of %s" %
            (frame.shape[1], frame.shape[0], SOURCE_W, SOURCE_H, index, names))
        # The camera itself sits at 160 of a zoom range 100..600, but only shows those numbers:
        # asked to change (in every way Windows has, also on this live connection, 29 Dec 2026)
        # it answers "not found", and its pan and tilt ranges are 0..0. So this picture is all
        # there is to follow in: no room to slide sideways until the cut-out is smaller than it.
        self.capture = capture
        return None

    def close_camera(self):
        if self.capture is not None:
            self.capture.release()
            self.capture = None
            log("camera closed")

    # -- one picture -------------------------------------------------------------------------

    def cut_out(self, frame):
        """The part of the camera's picture that the cameraman chose, at the size we send."""
        left, top, width, height = self.man.crop()
        scale_x = frame.shape[1] / SOURCE_W        # the camera may have given another size
        scale_y = frame.shape[0] / SOURCE_H
        sx, sy = width * scale_x / OUT_W, height * scale_y / OUT_H
        matrix = np.float32([[sx, 0, left * scale_x + (sx - 1) / 2],
                             [0, sy, top * scale_y + (sy - 1) / 2]])
        picture = cv2.warpAffine(frame, matrix, (OUT_W, OUT_H),
                                 flags=cv2.INTER_LINEAR | cv2.WARP_INVERSE_MAP,
                                 borderMode=cv2.BORDER_REFLECT_101)
        # Where the cut-out hangs over the camera's side there is no picture: what the line above
        # put there is a mirror image of the picture's edge. Blur it into a soft background.
        gap_left = int(round(max(0.0, -left) / width * OUT_W))
        gap_right = int(round(max(0.0, left + width - SOURCE_W) / width * OUT_W))
        if gap_left > 2:
            self.soften(picture, 0, min(OUT_W, gap_left), seam_on_right=True)
        if gap_right > 2:
            self.soften(picture, max(0, OUT_W - gap_right), OUT_W, seam_on_right=False)
        return picture

    def put(self, picture, luma, chroma):
        """Writes a finished picture into a slot of the frame store, in the form cameras use."""
        if self.has_nv12:
            packed = cv2.cvtColor(picture, cv2.COLOR_BGR2YUV_NV12)
            luma[:] = packed[:OUT_H]
            chroma[:] = packed[OUT_H:]
        else:
            planar = cv2.cvtColor(picture, cv2.COLOR_BGR2YUV_I420)
            luma[:] = planar[:OUT_H]
            quarter = OUT_H // 4
            chroma[:, 0::2] = planar[OUT_H:OUT_H + quarter].reshape(OUT_H // 2, OUT_W // 2)
            chroma[:, 1::2] = planar[OUT_H + quarter:].reshape(OUT_H // 2, OUT_W // 2)

    # -- the blurred room --------------------------------------------------------------------

    def want_matte(self, now):
        """The helper that finds the person: started if it is not running, again after 20 s if
        it fell over. None while there is none to ask."""
        matte = self.matte
        if matte is not None and not matte.is_alive():
            if self.blur_state != "unavailable":
                self.blur_state = "unavailable"
                log("blur: the cut-out stopped: %s" % (matte.failed or "no reason given"))
            if now - self.matte_tried < 20.0:
                return None
            matte.stop()
            matte = self.matte = None
        if matte is None:
            if now - self.matte_tried < 20.0:
                return None
            self.matte_tried = now
            try:
                matte = self.matte = backdrop.MatteWorker()
            except (OSError, ValueError) as error:
                if self.blur_state != "unavailable":
                    self.blur_state = "unavailable"
                    log("blur: the cut-out's helper cannot start: %s" % error)
                return None
            self.matte_shown = None
            self.matte_at = now
            self.blur_state = "starting"
            log("blur: starting the cut-out")
        return matte

    def blur_pair(self, picture, now):
        """A picture and the outline of the person in it, to be joined with the blurred room.

        (None, None): nothing new to show yet. (picture, nobody): the whole picture goes soft.
        The room is never shown sharp while blur is on: until the cut-out has started (a few
        seconds after the camera does), and if it cannot run at all, everything is soft.
        """
        if backdrop is None or self.lens is None:
            self.blur_state = "unavailable"
            return picture, None
        matte = self.want_matte(now)
        if matte is None:
            return picture, self.nobody
        if not matte.ready:
            if matte.is_alive():
                self.blur_state = "starting"
            return picture, self.nobody
        if self.blur_state != "on":
            self.blur_state = "on"
            self.matte_at = now
            log("blur: the cut-out runs on %s (%s)" % (
                "the graphics card" if matte.where == "Dml" else "the processor, which is slow", matte.note))

        self.pictures += 1
        matte.offer(self.pictures, picture)
        done = matte.newer(self.matte_shown, wait=0.012)
        if done is None:
            if self.matte_shown is None or now - self.matte_at > 0.5:
                return picture, self.nobody                 # no outline (yet, or any more)
            return None, None
        self.matte_shown, self.matte_at = done[0], now
        return done[2], done[1]

    def end_blur(self):
        if self.matte is not None:
            self.matte.stop()
            self.matte = None
            log("blur: off, the cut-out is put away")
        self.matte_tried = -1e9
        self.blur_state = "off"

    @staticmethod
    def soften(picture, x0, x1, seam_on_right):
        """Turns the made-up strip of columns x0..x1 into a soft, slightly darker blur.

        Right at the seam the strip stays as it is and so joins the real picture without a line;
        from there it melts into the blur over a short stretch. Done on a small copy, so it
        costs about a millisecond.
        """
        strip = picture[:, x0:x1]
        w = x1 - x0
        small_w = max(2, w // 12)
        small = cv2.resize(strip, (small_w, OUT_H // 12), interpolation=cv2.INTER_AREA)
        small = cv2.GaussianBlur(small, (0, 0), 2.5)
        # A little darker towards the outside, like the edge of a lamp's light.
        away = np.linspace(0.0, 1.0, small_w, dtype=np.float32)
        if seam_on_right:
            away = away[::-1]
        small = (small.astype(np.float32) * (1.0 - 0.22 * away)[None, :, None]).astype(np.uint8)
        blurred = cv2.resize(small, (w, OUT_H), interpolation=cv2.INTER_LINEAR)

        melt_w = min(40, w)
        if seam_on_right:
            keep = slice(w - melt_w, w)
            weight = np.linspace(1.0, 0.0, melt_w, dtype=np.float32)      # blur fades out towards the seam
        else:
            keep = slice(0, melt_w)
            weight = np.linspace(0.0, 1.0, melt_w, dtype=np.float32)
        weight = weight[None, :, None]
        seam = strip[:, keep].astype(np.float32) * (1.0 - weight) + blurred[:, keep].astype(np.float32) * weight
        strip[:] = blurred
        strip[:, keep] = seam.astype(np.uint8)

    def dump(self, frame, picture, faces, number):
        folder = self.args.dump
        os.makedirs(folder, exist_ok=True)
        marked = cv2.resize(frame, (880, 664))
        k = 880 / frame.shape[1]
        for (cx, cy, w, h, score) in faces or []:
            cv2.rectangle(marked, (int((cx - w / 2) * k), int((cy - h / 2) * k)),
                          (int((cx + w / 2) * k), int((cy + h / 2) * k)), (0, 255, 0), 2)
        left, top, width, height = self.man.crop()
        cv2.rectangle(marked, (int(left * k), int(top * k)),
                      (int((left + width) * k), int((top + height) * k)), (0, 200, 255), 2)
        small = cv2.resize(picture, (1180, 664))
        sheet = np.hstack([marked, small])
        cv2.putText(sheet, "%s zoom %.2f" % (self.man.state, self.man.zoom), (12, 28),
                    cv2.FONT_HERSHEY_SIMPLEX, 0.8, (255, 255, 255), 2)
        cv2.imwrite(os.path.join(folder, "shot%03d.jpg" % number), sheet, [cv2.IMWRITE_JPEG_QUALITY, 80])

    # -- the loop ----------------------------------------------------------------------------

    def run(self):
        self.read_control()
        forced = bool(self.args.force)
        try:
            self.store = FrameStore(OUT_W, OUT_H, create=forced)
        except OSError as error:
            self.write_status("error", str(error), force=True)
            log(str(error))
            return 3
        log("started (pid %d)" % os.getpid())
        if backdrop is not None:
            kept, first = backdrop.stay_in_memory(220)
            if not (kept and first):
                log("could not ask Windows to keep the camera part in memory (%s) or to run it first (%s)" % (kept, first))
            self.lens = backdrop.Backdrop(OUT_W, OUT_H)
            self.nobody = np.zeros((backdrop.LOOK_H, backdrop.LOOK_W), np.uint8)
            if self.options["blur"]:
                self.want_matte(time.perf_counter())     # it needs a few seconds: begin before the camera opens
        self.finder = FaceFinder()
        self.finder.start()
        self.office = threading.Thread(target=self.office_work, daemon=True)
        self.office.start()
        forced_until = time.time() + self.args.force if forced else 0
        retry_at = 0.0
        try:
            while not self.should_stop():
                if forced and time.time() >= forced_until:
                    break
                if not forced and not self.store.wanted():
                    break                               # the call program stopped showing the camera
                if time.time() < retry_at:
                    time.sleep(0.2)
                    continue
                problem = self.open_camera()
                if problem:
                    self.note = ("error", problem)
                    retry_at = time.time() + 3.0
                    continue
                self.man = Cameraman(self.options)
                self.stream(forced_until)
                self.close_camera()
        finally:
            self.close_camera()
            self.finder.stop()
            self.end_blur()
            office, self.office = self.office, None
            if office is not None:
                office.join(1.0)
            self.write_status("stopped", force=True)
            self.store.close()
        return 0

    def stream(self, forced_until):
        """Runs while pictures are wanted; returns when they are not, or the camera fails."""
        last = time.perf_counter()
        number = 0
        misses = 0
        faces_shown = []
        check_at = 0.0
        while True:
            asked = time.perf_counter()
            ok, frame = self.capture.read()
            now = time.perf_counter()
            if now - asked > 0.25:
                log("the camera gave %s for %.2f s" % ("no picture" if ok else "nothing, then failed", now - asked))
            if not ok or frame is None:
                misses += 1
                if misses > 30:
                    log("the camera stopped giving pictures")
                    return
                time.sleep(0.01)
                continue
            misses = 0
            dt = min(0.2, max(1e-3, now - last))
            last = now
            self.fps = 0.95 * self.fps + 0.05 / dt if self.fps else 1.0 / dt

            self.finder.offer(frame, now)
            found = self.finder.take()
            if found is not None:
                scale = SOURCE_W / frame.shape[1]
                faces_shown = [(cx * scale, cy * scale, w * scale, h * scale, s)
                               for (cx, cy, w, h, s) in found[1]]
                self.man.see(faces_shown, now)
                # Near faces are found in a quarter-size copy too, at a quarter of the work.
                self.finder.near = (self.man.who is not None and self.man.who.h > 220
                                    and now - self.man.who.seen < 1.0)
            self.man.step(now, dt)

            number += 1
            picture = self.cut_out(frame)
            outline = None
            if self.options["blur"]:
                picture, outline = self.blur_pair(picture, now)
            elif self.blur_state != "off":
                self.end_blur()
            if picture is not None:
                luma, chroma = self.store.slot()
                if outline is None:
                    self.put(picture, luma, chroma)
                else:
                    self.lens.into_store(picture, outline, self.options["blur_strength"], luma, chroma)
                self.store.publish()
                if self.args.dump and number % 10 == 0:
                    if outline is not None:
                        picture = self.lens.apply(picture, outline, self.options["blur_strength"])
                    self.dump(frame, picture, faces_shown, number // 10)
            drawn = time.perf_counter()
            if drawn - now > 0.25:
                log("one picture took %.2f s to make" % (drawn - now))

            if now >= check_at:
                check_at = now + 0.25
                self.note = (self.man.state, "zoom %.1f" % self.man.zoom)
                if self.should_stop():
                    return
                if self.args.force:
                    if time.time() >= forced_until:
                        self.quit = True
                        return
                elif not self.store.wanted():
                    return


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--parent", type=int, default=0, help="stop when this process ends")
    parser.add_argument("--force", type=float, default=0, help="run the camera this many seconds without a watcher")
    parser.add_argument("--dump", default="", help="folder for try-out pictures")
    parser.add_argument("--list", action="store_true", help="print the cameras and stop")
    args = parser.parse_args()
    if args.list:
        for i, name in enumerate(video_device_names()):
            print(i, name)
        return 0
    try:
        return Engine(args).run()
    except Exception as error:  # the tray app reads the log
        import traceback
        log("stopped by an error: %s\n%s" % (error, traceback.format_exc()))
        return 1
    finally:
        log_close()


if __name__ == "__main__":
    sys.exit(main())
