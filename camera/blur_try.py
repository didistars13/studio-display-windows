"""Try-out: takes live pictures from the app's frame store (the camera window must be open and
blur switched OFF, or the pictures arrive already blurred), cuts the person out, blurs the room
behind, and saves pictures to look at:

    python blur_try.py <folder> [strength]

sheet.jpg   the camera's picture, the outline, the result, the result at full strength
close.jpg   the head, twice as large and brightened: before, after, and the outline itself
Delete the folder afterwards: these are pictures of a person and their room.
"""
import ctypes
import os
import sys
import time
from ctypes import wintypes

import cv2
import numpy as np

import backdrop

W, H = 1280, 720
k32 = ctypes.WinDLL("kernel32", use_last_error=True)
k32.OpenFileMappingW.restype = wintypes.HANDLE
k32.OpenFileMappingW.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.LPCWSTR]
k32.MapViewOfFile.restype = ctypes.c_void_p
k32.MapViewOfFile.argtypes = [wintypes.HANDLE, wintypes.DWORD, wintypes.DWORD, wintypes.DWORD, ctypes.c_size_t]

mapping = k32.OpenFileMappingW(4, False, "StudioDisplayCamera.Frames")
if not mapping:
    raise SystemExit("the frame store is not there: is the app running?")
view = k32.MapViewOfFile(mapping, 4, 0, 0, 0)
slot_size = (W * H * 3 // 2 + 4095) & ~4095
memory = np.ctypeslib.as_array((ctypes.c_ubyte * (4096 + 3 * slot_size)).from_address(view))
header = memory[:64].view(np.uint32)


def grab(last):
    """Waits for the next picture and returns it as BGR."""
    until = time.time() + 8
    while int(header[8]) == last:
        if time.time() > until:
            raise SystemExit("no pictures are coming: open the camera window first")
        time.sleep(0.002)
    count = int(header[8])
    start = 4096 + int(header[9]) * slot_size
    nv12 = memory[start:start + W * H * 3 // 2].reshape(H * 3 // 2, W).copy()
    return count, cv2.cvtColor(nv12, cv2.COLOR_YUV2BGR_NV12)


def bright(picture):
    """For looking only: a dark room lifted so that edges can be judged."""
    return (np.clip((picture.astype(np.float32) / 255.0) ** 0.5 * 1.25, 0, 1) * 255).astype(np.uint8)


folder = sys.argv[1] if len(sys.argv) > 1 else "blur_try"
strength = float(sys.argv[2]) if len(sys.argv) > 2 else 0.55
os.makedirs(folder, exist_ok=True)
cv2.setNumThreads(1)
cutter = backdrop.PersonCutter()
lens = backdrop.Backdrop(W, H)
print("cut-out runs on:", cutter.where)

count = int(header[8])
times = {"cut": [], "blur": []}
frame = alpha = result = None
for n in range(45):
    count, frame = grab(count)
    t0 = time.perf_counter()
    alpha = cutter.cut(frame)
    t1 = time.perf_counter()
    result = lens.apply(frame, backdrop.to_outline(alpha), strength)
    t2 = time.perf_counter()
    if n >= 10:
        times["cut"].append((t1 - t0) * 1000)
        times["blur"].append((t2 - t1) * 1000)
print("cut-out %.1f ms, blur and joining %.1f ms a picture (after warm-up)" % (
    sum(times["cut"]) / len(times["cut"]), sum(times["blur"]) / len(times["blur"])))

np.save(os.path.join(folder, "alpha.npy"), alpha)
cv2.imwrite(os.path.join(folder, "frame.png"), frame)
full = cv2.resize(alpha, (W, H))
matte = cv2.cvtColor((full * 255).astype(np.uint8), cv2.COLOR_GRAY2BGR)
sheet = np.vstack([np.hstack([frame, matte]), np.hstack([result, lens.apply(frame, backdrop.to_outline(alpha), 1.0)])])
cv2.imwrite(os.path.join(folder, "sheet.jpg"), cv2.resize(sheet, (1920, 1080), interpolation=cv2.INTER_AREA),
            [cv2.IMWRITE_JPEG_QUALITY, 88])

# The head: the top of where the person is, a 480 x 400 window, shown twice as large.
ys, xs = np.where(full > 0.5)
if len(ys):
    top = max(0, int(ys.min()) - 30)
    rows = full[top + 30:top + 230] > 0.5
    cols = np.where(rows.any(axis=0))[0]
    middle = int((cols.min() + cols.max()) / 2) if len(cols) else W // 2
    left = min(W - 480, max(0, middle - 240))
    top = min(H - 400, top)
    pieces = [cv2.resize(p[top:top + 400, left:left + 480], (720, 600), interpolation=cv2.INTER_CUBIC)
              for p in (bright(frame), bright(result), matte)]
    cv2.imwrite(os.path.join(folder, "close.jpg"), np.hstack(pieces), [cv2.IMWRITE_JPEG_QUALITY, 92])
print("saved in", folder)
