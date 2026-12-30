"""Draws the plugin's own sign for the Stream Deck program's lists: the little screen with its dot,
as on the app's tray icon.   python make_logo.py   (needs OpenCV; run once, the pictures are kept)"""
import os
import cv2
import numpy as np

HERE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "local.studio.display.sdPlugin", "imgs")
BLUE = (255, 212, 122)                      # blue, green, red: the app's light blue


def sign(size, tile):
    big = size * 4                           # drawn four times as large, then shrunk: smooth edges
    picture = np.zeros((big, big, 4), np.uint8)
    u = big / 100.0

    def box(x0, y0, x1, y1, radius, colour, thick):
        pts = [(x0 + radius, y0), (x1 - radius, y0), (x1, y0 + radius), (x1, y1 - radius),
               (x1 - radius, y1), (x0 + radius, y1), (x0, y1 - radius), (x0, y0 + radius)]
        p = [(int(x * u), int(y * u)) for x, y in pts]
        r = int(radius * u)
        if thick < 0:
            cv2.rectangle(picture, (int(x0 * u) + r, int(y0 * u)), (int(x1 * u) - r, int(y1 * u)), colour, -1)
            cv2.rectangle(picture, (int(x0 * u), int(y0 * u) + r), (int(x1 * u), int(y1 * u) - r), colour, -1)
            for cx, cy in ((x0 + radius, y0 + radius), (x1 - radius, y0 + radius), (x1 - radius, y1 - radius), (x0 + radius, y1 - radius)):
                cv2.circle(picture, (int(cx * u), int(cy * u)), r, colour, -1, cv2.LINE_AA)
            return
        t = int(thick * u)
        for a, b in ((0, 1), (2, 3), (4, 5), (6, 7)):
            cv2.line(picture, p[a], p[b], colour, t, cv2.LINE_AA)
        for (cx, cy), start in (((x1 - radius, y0 + radius), 270), ((x1 - radius, y1 - radius), 0),
                                ((x0 + radius, y1 - radius), 90), ((x0 + radius, y0 + radius), 180)):
            cv2.ellipse(picture, (int(cx * u), int(cy * u)), (r, r), 0, start, start + 90, colour, t, cv2.LINE_AA)

    if tile:
        box(4, 4, 96, 96, 18, (36, 28, 22, 255), -1)
    ink = BLUE + (255,)
    box(20, 24, 80, 64, 6, ink, 6)
    cv2.line(picture, (int(50 * u), int(66 * u)), (int(50 * u), int(76 * u)), ink, int(6 * u), cv2.LINE_AA)
    cv2.line(picture, (int(36 * u), int(78 * u)), (int(64 * u), int(78 * u)), ink, int(6 * u), cv2.LINE_AA)
    cv2.circle(picture, (int(50 * u), int(44 * u)), int(7 * u), ink, -1, cv2.LINE_AA)
    return cv2.resize(picture, (size, size), interpolation=cv2.INTER_AREA)


for name, size, tile in (("logo.png", 256, True), ("logo@2x.png", 512, True), ("category.png", 28, False), ("category@2x.png", 56, False)):
    cv2.imwrite(os.path.join(HERE, name), sign(size, tile))
    print("written", name)
