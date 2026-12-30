"""Try-out: reads the Studio Display's own USB description and lists what its camera says it can do.

Reading only: this asks the USB hub for the description the screen handed over when it was
plugged in. Nothing is sent to the camera.

    python usb_descriptors.py
"""
import ctypes
from ctypes import wintypes

HUB_PATH = r"\\?\USB#VID_05AC&PID_8013#MSFT20H6GJ4JTH7T#{f18a0e88-c30c-11d0-8815-00a0c906bed8}"
PORT = 3

k32 = ctypes.WinDLL("kernel32", use_last_error=True)
k32.CreateFileW.restype = wintypes.HANDLE
k32.CreateFileW.argtypes = [wintypes.LPCWSTR, wintypes.DWORD, wintypes.DWORD, ctypes.c_void_p, wintypes.DWORD, wintypes.DWORD, wintypes.HANDLE]
k32.DeviceIoControl.argtypes = [wintypes.HANDLE, wintypes.DWORD, ctypes.c_void_p, wintypes.DWORD, ctypes.c_void_p, wintypes.DWORD, ctypes.POINTER(wintypes.DWORD), ctypes.c_void_p]

hub = k32.CreateFileW(HUB_PATH, 0x40000000, 0x3, None, 3, 0, None)
if hub == wintypes.HANDLE(-1).value or not hub:
    raise SystemExit("cannot open the hub: error %d" % ctypes.get_last_error())


def descriptor(kind, index, length=16384):
    size = 12 + length
    buf = (ctypes.c_ubyte * size)()
    ctypes.cast(buf, ctypes.POINTER(ctypes.c_uint32))[0] = PORT
    buf[4] = 0x80                      # device to host, standard, device
    buf[5] = 6                         # GET_DESCRIPTOR
    buf[6] = index
    buf[7] = kind
    buf[10] = length & 0xFF
    buf[11] = length >> 8
    got = wintypes.DWORD()
    ok = k32.DeviceIoControl(hub, 0x220410, buf, size, buf, size, ctypes.byref(got), None)
    if not ok:
        raise SystemExit("the hub refused: error %d" % ctypes.get_last_error())
    return bytes(buf[12:got.value])


config = descriptor(2, 0)
total = int.from_bytes(config[2:4], "little")
config = config[:total]
print("configuration: %d bytes" % len(config))


def guid(b):
    return "%08x-%04x-%04x-%s-%s" % (int.from_bytes(b[0:4], "little"), int.from_bytes(b[4:6], "little"),
                                     int.from_bytes(b[6:8], "little"), b[8:10].hex(), b[10:16].hex())


CAMERA_BITS = ["scanning mode", "auto-exposure mode", "auto-exposure priority", "exposure time (abs)", "exposure time (rel)",
               "focus (abs)", "focus (rel)", "iris (abs)", "iris (rel)", "zoom (abs)", "zoom (rel)", "pan/tilt (abs)",
               "pan/tilt (rel)", "roll (abs)", "roll (rel)", "?", "?", "focus auto", "privacy", "focus simple", "window",
               "region of interest"]
UNIT_BITS = ["brightness", "contrast", "hue", "saturation", "sharpness", "gamma", "white balance temp", "white balance comp",
             "backlight comp", "gain", "power line freq", "hue auto", "wb temp auto", "wb comp auto", "digital multiplier",
             "digital multiplier limit", "analog video standard", "analog lock", "contrast auto"]


def bits(value, names):
    return [names[i] if i < len(names) else "bit%d" % i for i in range(value.bit_length()) if value >> i & 1]


i = 0
iface = None
while i + 2 <= len(config):
    length, kind = config[i], config[i + 1]
    if length < 2:
        break
    d = config[i:i + length]
    if kind == 4:
        iface = (d[2], d[5], d[6])
        if d[5] == 0x0E:
            print("interface %d: video %s, alternate %d" % (d[2], "control" if d[6] == 1 else "streaming", d[3]))
    elif kind == 0x24 and iface and iface[1] == 0x0E and iface[2] == 1:
        sub = d[2]
        if sub == 1:
            print("  header: UVC version %x.%02x" % (d[4], d[3]))
        elif sub == 2:
            ttype = int.from_bytes(d[4:6], "little")
            line = "  input terminal %d type 0x%04x" % (d[3], ttype)
            if ttype == 0x0201 and length >= 18:
                size = d[14]
                controls = int.from_bytes(d[15:15 + size], "little")
                line += " (camera): focal length %d..%d, controls 0x%06x = %s" % (
                    int.from_bytes(d[8:10], "little"), int.from_bytes(d[10:12], "little"), controls, bits(controls, CAMERA_BITS))
            print(line)
        elif sub == 5:
            size = d[7]
            controls = int.from_bytes(d[8:8 + size], "little")
            print("  processing unit %d (source %d): max multiplier %d, controls 0x%06x = %s" % (
                d[3], d[4], int.from_bytes(d[5:7], "little"), controls, bits(controls, UNIT_BITS)))
        elif sub == 6:
            pins = d[21]
            size = d[22 + pins]
            controls = int.from_bytes(d[23 + pins:23 + pins + size], "little")
            print("  EXTENSION unit %d: guid {%s}, %d controls, sources %s, control bits 0x%x = selectors %s" % (
                d[3], guid(d[4:20]), d[20], list(d[22:22 + pins]), controls,
                [n + 1 for n in range(controls.bit_length()) if controls >> n & 1]))
        elif sub == 3:
            print("  output terminal %d type 0x%04x (source %d)" % (d[3], int.from_bytes(d[4:6], "little"), d[7]))
        elif sub == 4:
            print("  selector unit %d" % d[3])
        else:
            print("  class descriptor subtype %d: %s" % (sub, d.hex()))
    elif kind == 0x24 and iface and iface[1] == 0x0E and iface[2] == 2:
        sub = d[2]
        if sub == 4 or sub == 6 or sub == 16:
            pass
        elif sub in (5, 7, 17):
            w, h = int.from_bytes(d[5:7], "little"), int.from_bytes(d[7:9], "little")
            print("    frame %dx%d" % (w, h))
    i += length
k32.CloseHandle(hub)
