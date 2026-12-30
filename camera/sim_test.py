"""Try-out without a camera: a made-up person sits, fidgets, walks away and comes back.

Prints what the cameraman does, and checks the things that must hold:
still while he sits, zooming in when he is far, out when he is near, no jumps, no overshoot.
"""
import math
import random

from follow import ASPECT, DEFAULTS, SOURCE_H, SOURCE_W, Cameraman

random.seed(4)
man = Cameraman(dict(DEFAULTS))
dt = 1 / 30


def person(t):
    """Where the face is at time t: (cx, cy, height) in whole-picture pixels."""
    if t < 8:                      # sits at the desk, fidgets a little
        return 900 + 14 * math.sin(t * 1.7), 760 + 8 * math.sin(t * 2.3), 300
    if t < 12:                     # walks back and to the left
        k = (t - 8) / 4
        return 900 - 420 * k, 760 - 180 * k, 300 - 190 * k
    if t < 20:                     # stands far away, shifting his weight
        return 480 + 10 * math.sin(t * 1.3), 580 + 5 * math.sin(t * 2.1), 110
    if t < 23:                     # comes back, close to the screen
        k = (t - 20) / 3
        return 480 + 420 * k, 580 + 200 * k, 110 + 390 * k
    if t < 30:                     # sits close
        return 900 + 10 * math.sin(t * 1.9), 780 + 6 * math.sin(t * 2.7), 500
    if t < 34:                     # still close, slides his chair to the left
        k = (t - 30) / 4
        return 900 - 520 * k, 780, 500
    if t < 40:                     # stays there
        return 380 + 8 * math.sin(t * 1.9), 780, 500
    if t < 44:                     # leans back (smaller) and moves to the right side
        k = (t - 40) / 4
        return 380 + 900 * k, 780 - 80 * k, 500 - 250 * k
    if t < 50:
        return 1280 + 8 * math.sin(t * 1.7), 700, 250
    return None                    # leaves the room


rows = []
t = 0.0
worst_step = 0.0
previous = None
moved_while_sitting = 0.0
sit_reference = None
while t < 58:
    p = person(t)
    faces = []
    if p:
        cx, cy, h = p
        # the finder trembles a little, and there is a photo on the wall that never moves
        faces.append((cx + random.gauss(0, 1.5), cy + random.gauss(0, 1.5), h * 0.8, h * (1 + random.gauss(0, 0.012)), 0.9))
    faces.append((1180 + random.gauss(0, 0.6), 300 + random.gauss(0, 0.6), 40, 50, 0.8))
    man.see(faces, t)
    man.step(t, dt)
    left, top, width, height = man.crop()
    shot = (left + width / 2, top + height / 2, height)
    if previous:
        step = max(abs(shot[0] - previous[0]) / width, abs(shot[1] - previous[1]) / height,
                   abs(math.log(shot[2] / previous[2])))
        worst_step = max(worst_step, step)
    previous = shot
    if 4.0 < t < 8.0:              # settled at the desk: the shot must not move
        sit_reference = sit_reference or shot
        moved_while_sitting = max(moved_while_sitting, abs(shot[0] - sit_reference[0]) / width,
                                  abs(shot[1] - sit_reference[1]) / height)
    if abs(t * 2 - round(t * 2)) < dt / 2 + 1e-9:
        face_in_shot = (p[2] / height) if p else float("nan")
        where = ((p[0] - left) / width, (p[1] - top) / height) if p else (float("nan"), float("nan"))
        rows.append("t=%5.1f  %-9s zoom %.2f  face fills %.2f of height, sits at x %.2f y %.2f  %s" % (
            t, man.state, man.zoom, face_in_shot, where[0], where[1], "moving" if man.following else "still"))
    t += dt

print("\n".join(rows))
print()
print("biggest change between two pictures: %.4f of the picture (a jump would be > 0.02)" % worst_step)
print("shot moved while he sat and fidgeted: %.4f of the picture (should be 0)" % moved_while_sitting)
