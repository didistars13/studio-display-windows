"""Makes the trained file fit one picture size only: rvm_mobilenetv3_fp32.onnx -> rvm_static.onnx.

As downloaded, the file takes pictures of any size and is told at every picture how much to
shrink them. The graphics card's software can then prepare nothing in advance: it walks through
the file's few hundred steps one at a time for every picture, which keeps a processor core busy.
With the sizes written into the file it melts the steps into one piece once, at the start.

Nothing of what the file has learned is touched: only the sizes of its five inputs are written
in, and the "shrink by" number (0.8) is turned from an input into a fixed value.

The file is in the ONNX format, which is Google's "protocol buffers". Only the outermost layers
are opened here, by hand, so that no further library is needed:
    model.graph (7) . input (11) . name (1) / type (2) . tensor_type (1) . elem_type (1) / shape (2) . dim (1) . dim_value (1)
    model.graph (7) . initializer (5): dims (1), data_type (2), name (8), raw_data (9)

    python make_static.py            makes rvm_static.onnx and checks it against the original
"""
import os
import struct
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
SOURCE = os.path.join(HERE, "rvm_mobilenetv3_fp32.onnx")
TARGET = os.path.join(HERE, "rvm_static.onnx")
LOOK_W, LOOK_H, RATIO = 640, 360, 0.8


# ---- protocol buffers, as much as is needed ----------------------------------------------------

def read_varint(data, at):
    value = shift = 0
    while True:
        byte = data[at]
        at += 1
        value |= (byte & 0x7F) << shift
        if not byte & 0x80:
            return value, at
        shift += 7


def varint(value):
    out = bytearray()
    while True:
        byte = value & 0x7F
        value >>= 7
        if value:
            out.append(byte | 0x80)
        else:
            out.append(byte)
            return bytes(out)


def parse(data):
    """A message as a list of (field number, wire type, value)."""
    fields, at = [], 0
    while at < len(data):
        key, at = read_varint(data, at)
        number, kind = key >> 3, key & 7
        if kind == 0:
            value, at = read_varint(data, at)
        elif kind == 2:
            size, at = read_varint(data, at)
            value = data[at:at + size]
            at += size
        elif kind == 1:
            value = data[at:at + 8]
            at += 8
        elif kind == 5:
            value = data[at:at + 4]
            at += 4
        else:
            raise ValueError("a kind of field this small reader does not know: %d" % kind)
        fields.append((number, kind, value))
    return fields


def build(fields):
    out = []
    for number, kind, value in fields:
        out.append(varint(number << 3 | kind))
        if kind == 0:
            out.append(varint(value))
        elif kind == 2:
            out.append(varint(len(value)))
            out.append(bytes(value))
        else:
            out.append(bytes(value))
    return b"".join(out)


def text(fields, number):
    return next((bytes(v).decode("utf-8") for n, k, v in fields if n == number and k == 2), "")


def float_input(name, shape):
    dims = b"".join(build([(1, 2, build([(1, 0, size)]))]) for size in shape)
    tensor = build([(1, 0, 1), (2, 2, dims)])                    # elem_type 1 = float, shape
    return build([(1, 2, name.encode()), (2, 2, build([(1, 2, tensor)]))])


def make(shapes):
    with open(SOURCE, "rb") as f:
        model = parse(memoryview(f.read()))
    out_model = []
    for number, kind, value in model:
        if number != 7:
            out_model.append((number, kind, value))
            continue
        graph, seen = [], []
        for n, k, v in parse(value):
            if n == 11:
                name = text(parse(v), 1)
                seen.append(name)
                if name == "downsample_ratio":
                    continue                                     # no longer an input ...
                if name in shapes:
                    v = float_input(name, shapes[name])
            graph.append((n, k, v))
        missing = [name for name in list(shapes) + ["downsample_ratio"] if name not in seen]
        if missing:
            raise ValueError("the file has no input called %s: it is not the file this was written for" % missing)
        # ... but a fixed value inside the file
        graph.append((5, 2, build([(1, 0, 1), (2, 0, 1), (8, 2, b"downsample_ratio"), (9, 2, struct.pack("<f", RATIO))])))
        out_model.append((7, 2, build(graph)))
    with open(TARGET, "wb") as f:
        f.write(build(out_model))


def main():
    import time
    import cv2
    import onnxruntime as ort

    options = ort.SessionOptions()
    options.log_severity_level = 3
    cpu = ["CPUExecutionProvider"]
    names = ["pha", "r1o", "r2o", "r3o", "r4o"]

    # The sizes of the four things the file remembers from picture to picture: asked of the file itself.
    old = ort.InferenceSession(SOURCE, sess_options=options, providers=cpu)
    rng = np.random.default_rng(5)
    pictures = [cv2.GaussianBlur(rng.random((LOOK_H, LOOK_W, 3)).astype(np.float32), (0, 0), 9) for _ in range(3)]
    for p in pictures:
        cv2.circle(p, (320, 200), 110, (0.8, 0.5, 0.4), -1)
    blobs = [np.ascontiguousarray(p.transpose(2, 0, 1)[None]) for p in pictures]
    ratio = np.array([RATIO], np.float32)
    one = np.zeros((1, 1, 1, 1), np.float32)
    memory, old_answers = [one] * 4, []
    for blob in blobs:
        out = old.run(names, {"src": blob, "downsample_ratio": ratio, "r1i": memory[0], "r2i": memory[1], "r3i": memory[2], "r4i": memory[3]})
        old_answers.append(out[0])
        memory = out[1:]
    shapes = {"src": (1, 3, LOOK_H, LOOK_W)}
    for name, value in zip(("r1i", "r2i", "r3i", "r4i"), memory):
        shapes[name] = tuple(int(n) for n in value.shape)
    print("sizes written into the file:", shapes)

    make(shapes)
    new = ort.InferenceSession(TARGET, sess_options=options, providers=cpu)
    print("inputs now:", [(i.name, i.shape) for i in new.get_inputs()])
    memory, worst = [np.zeros(shapes[n], np.float32) for n in ("r1i", "r2i", "r3i", "r4i")], 0.0
    for blob, want in zip(blobs, old_answers):
        out = new.run(names, {"src": blob, "r1i": memory[0], "r2i": memory[1], "r3i": memory[2], "r4i": memory[3]})
        worst = max(worst, float(np.abs(out[0] - want).max()))
        memory = out[1:]
    print("its answers against the original's, over three pictures in a row: at most %.5f apart (of 1)" % worst)
    if worst > 0.01:
        os.remove(TARGET)
        print("that is too far apart: the new file is thrown away")
        return 1
    print("made", TARGET)
    return 0


if __name__ == "__main__":
    sys.exit(main())
