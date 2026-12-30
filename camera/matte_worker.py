"""Studio Display: the helper that finds the person in the camera's picture, for the blurred room.

Started by the camera part (follow.py) when blur is switched on, and ended by it. It loads the
trained file on the graphics card, then answers picture after picture with an outline. See
backdrop.py for why this is a process of its own.

    pythonw matte_worker.py --parent <pid of the camera part> --tag <name of the shared memory>
"""
import time

STARTED = time.perf_counter()

import argparse
import ctypes
import sys
from ctypes import wintypes

import cv2
import numpy as np

import backdrop

cv2.setNumThreads(1)
kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
kernel32.OpenProcess.restype = wintypes.HANDLE
kernel32.OpenProcess.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.DWORD]
kernel32.WaitForSingleObject.argtypes = [wintypes.HANDLE, wintypes.DWORD]
kernel32.SetEvent.argtypes = [wintypes.HANDLE]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--parent", type=int, required=True)
    parser.add_argument("--tag", required=True)
    args = parser.parse_args()

    backdrop.stay_in_memory(300)
    link = backdrop.MatteLink(args.tag, create=False)
    head = link.head
    parent = kernel32.OpenProcess(0x00100000, False, args.parent)

    def parent_gone():
        return not parent or kernel32.WaitForSingleObject(parent, 0) == 0

    try:
        loaded = time.perf_counter()
        cutter = backdrop.PersonCutter()
        made = time.perf_counter()
        cutter.cut(np.zeros((backdrop.LOOK_H, backdrop.LOOK_W, 3), np.uint8))   # the first one is slow
        cutter.reset()
        answered = time.perf_counter()
    except Exception as error:
        link.set_text(str(error) or error.__class__.__name__)
        head[1] = 2
        return 2
    link.set_text("ready in %.1f s: its libraries %.1f, the trained file %.1f, the first answer %.1f" % (
        answered - STARTED, loaded - STARTED, made - loaded, answered - made))
    head[4] = 1 if cutter.on_card else 2
    head[1] = 1

    last = None
    cost = 0.0
    idle_since = time.perf_counter()
    while not int(head[6]) and not parent_gone():
        kernel32.WaitForSingleObject(link.go, 500)
        if int(head[6]):
            break
        # Take the picture lying there, whole: it is not being written while we copy it.
        for _ in range(50):
            before = int(head[7])
            if before & 1:
                time.sleep(0.0005)
                continue
            number = int(head[2])
            picture = link.picture.copy()
            if int(head[7]) == before:
                break
        else:
            continue
        if number == last:
            if time.perf_counter() - idle_since > 2.0:
                cutter.reset()                      # the camera was off for a while: forget the old pictures
            continue
        last = number
        idle_since = time.perf_counter()
        started = time.perf_counter()
        try:
            outline = backdrop.to_outline(cutter.cut(picture))
        except Exception as error:
            link.set_text(str(error) or error.__class__.__name__)
            head[1] = 2
            return 3
        took = (time.perf_counter() - started) * 1000.0
        cost = took if not cost else 0.9 * cost + 0.1 * took
        link.outline[:] = outline
        head[3] = number
        head[5] = int(cost * 10)
        head[8] += 1
        kernel32.SetEvent(link.done)
    return 0


if __name__ == "__main__":
    sys.exit(main())
