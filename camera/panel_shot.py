"""Try-out: finds the Studio Display app's visible windows and photographs only them.

    python panel_shot.py <pid of the app> <picture file>

Nothing else of the screen is captured: the picture is cut to the window's own rectangle.
"""
import ctypes
import sys
from ctypes import wintypes

import cv2
import numpy as np

user32 = ctypes.WinDLL("user32")
gdi32 = ctypes.WinDLL("gdi32")
ctypes.WinDLL("shcore").SetProcessDpiAwareness(2)

pid = int(sys.argv[1])
out = sys.argv[2]
found = []


@ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
def each(hwnd, _):
    owner = wintypes.DWORD()
    user32.GetWindowThreadProcessId(hwnd, ctypes.byref(owner))
    if owner.value == pid and user32.IsWindowVisible(hwnd):
        rect = wintypes.RECT()
        user32.GetWindowRect(hwnd, ctypes.byref(rect))
        title = ctypes.create_unicode_buffer(200)
        user32.GetWindowTextW(hwnd, title, 200)
        if rect.right - rect.left > 60 and rect.bottom - rect.top > 60:
            found.append((hwnd, rect.left, rect.top, rect.right, rect.bottom, title.value))
    return True


user32.EnumWindows(each, 0)
print("visible windows of the app: %d" % len(found))
for hwnd, l, t, r, b, title in found:
    print("  '%s' at %d,%d size %dx%d" % (title, l, t, r - l, b - t))

if found:
    hwnd, l, t, r, b, _ = max(found, key=lambda f: (f[3] - f[1]) * (f[4] - f[2]))
    w, h = r - l, b - t
    screen = user32.GetDC(0)
    memory = gdi32.CreateCompatibleDC(screen)
    bitmap = gdi32.CreateCompatibleBitmap(screen, w, h)
    gdi32.SelectObject(memory, bitmap)
    # Asks the window to draw itself into our picture. Copying that part of the screen instead
    # would photograph whatever lies on top of it, which is none of our business.
    user32.PrintWindow(hwnd, memory, 2)

    class BITMAPINFOHEADER(ctypes.Structure):
        _fields_ = [("biSize", wintypes.DWORD), ("biWidth", ctypes.c_long), ("biHeight", ctypes.c_long),
                    ("biPlanes", wintypes.WORD), ("biBitCount", wintypes.WORD), ("biCompression", wintypes.DWORD),
                    ("biSizeImage", wintypes.DWORD), ("biXPelsPerMeter", ctypes.c_long),
                    ("biYPelsPerMeter", ctypes.c_long), ("biClrUsed", wintypes.DWORD), ("biClrImportant", wintypes.DWORD)]

    header = BITMAPINFOHEADER(ctypes.sizeof(BITMAPINFOHEADER), w, -h, 1, 32, 0, 0, 0, 0, 0, 0)
    pixels = np.zeros((h, w, 4), np.uint8)
    gdi32.GetDIBits(memory, bitmap, 0, h, pixels.ctypes.data_as(ctypes.c_void_p), ctypes.byref(header), 0)
    cv2.imwrite(out, pixels[:, :, :3])
    gdi32.DeleteObject(bitmap)
    gdi32.DeleteDC(memory)
    user32.ReleaseDC(0, screen)
    print("saved", out)
