"""Try-out, READING ONLY: lists every control the Studio Display offers through its "HID" door
(the one its brightness is set through) and what each one holds right now.

    python hid_probe.py
"""
import ctypes
import struct
from ctypes import wintypes, byref

INSTANCES = [
    r"HID\VID_05AC&PID_1118&MI_05\9&28430D8D&0&0000",
    r"HID\VID_05AC&PID_1118&MI_06&COL01\9&1512F14F&0&0000",
    r"HID\VID_05AC&PID_1118&MI_06&COL02\9&1512F14F&0&0001",
    r"HID\VID_05AC&PID_1118&MI_06&COL03\9&1512F14F&0&0002",
    r"HID\VID_05AC&PID_1118&MI_06&COL04\9&1512F14F&0&0003",
    r"HID\VID_05AC&PID_1118&MI_07\9&1E2D511&0&0000",
    r"HID\VID_05AC&PID_1118&MI_08\9&114D472D&0&0000",
    r"HID\VID_05AC&PID_1118&MI_09\9&247D636B&0&0000",
]

k32 = ctypes.WinDLL("kernel32", use_last_error=True)
hid = ctypes.WinDLL("hid")
k32.CreateFileW.restype = wintypes.HANDLE
k32.CreateFileW.argtypes = [wintypes.LPCWSTR, wintypes.DWORD, wintypes.DWORD, ctypes.c_void_p, wintypes.DWORD, wintypes.DWORD, wintypes.HANDLE]
hid.HidD_GetPreparsedData.argtypes = [wintypes.HANDLE, ctypes.POINTER(ctypes.c_void_p)]
hid.HidD_GetFeature.argtypes = [wintypes.HANDLE, ctypes.c_void_p, wintypes.ULONG]
hid.HidD_GetFeature.restype = wintypes.BOOLEAN
hid.HidP_GetCaps.argtypes = [ctypes.c_void_p, ctypes.c_void_p]
hid.HidP_GetValueCaps.argtypes = [ctypes.c_int, ctypes.c_void_p, ctypes.POINTER(wintypes.USHORT), ctypes.c_void_p]
hid.HidP_GetButtonCaps.argtypes = [ctypes.c_int, ctypes.c_void_p, ctypes.POINTER(wintypes.USHORT), ctypes.c_void_p]
INVALID = wintypes.HANDLE(-1).value


def caps_list(kind, count, getter, pre):
    if not count:
        return []
    n = wintypes.USHORT(count)
    buf = (ctypes.c_ubyte * (72 * count))()
    getter(kind, buf, byref(n), pre)
    out = []
    for i in range(n.value):
        raw = bytes(buf[i * 72:(i + 1) * 72])
        page, report = struct.unpack_from("<HB", raw, 0)
        is_range = raw[12]
        usage_min, usage_max = struct.unpack_from("<HH", raw, 56)
        if not is_range:
            usage_max = usage_min
        out.append((page, report, usage_min, usage_max, raw))
    return out


for instance in INSTANCES:
    path = "\\\\?\\" + instance.replace("\\", "#") + "#{4d1e55b2-f16f-11cf-88cb-001111000030}"
    handle = k32.CreateFileW(path, 0xC0000000, 3, None, 3, 0, None)
    how = "read+write"
    if handle == INVALID:
        handle = k32.CreateFileW(path, 0, 3, None, 3, 0, None)
        how = "description only (Windows keeps it for itself)"
    short = instance.split("\\")[1].replace("VID_05AC&PID_1118&", "")
    if handle == INVALID:
        print("== %s: cannot open (error %d)" % (short, ctypes.get_last_error()))
        continue
    pre = ctypes.c_void_p()
    if not hid.HidD_GetPreparsedData(handle, byref(pre)):
        print("== %s: no description" % short)
        k32.CloseHandle(handle)
        continue
    caps = (ctypes.c_ubyte * 64)()
    hid.HidP_GetCaps(pre, caps)
    c = struct.unpack_from("<HHHHH", bytes(caps), 0)
    counts = struct.unpack_from("<10H", bytes(caps), 44)
    print("== %s: usage page 0x%04X usage 0x%02X, opened %s; report bytes in/out/feature %d/%d/%d" % (
        short, c[1], c[0], how, c[2], c[3], c[4]))
    for kind, name, nb, nv in ((0, "input", counts[1], counts[2]), (1, "output", counts[4], counts[5]), (2, "feature", counts[7], counts[8])):
        for page, report, umin, umax, raw in caps_list(kind, nv, hid.HidP_GetValueCaps, pre):
            bits, count = struct.unpack_from("<HH", raw, 18)
            exp, units, lmin, lmax, pmin, pmax = struct.unpack_from("<IIiiii", raw, 32)
            print("   %-7s value  report %3d  page 0x%04X usage 0x%04X%s  %d x %d bits  range %d..%d" % (
                name, report, page, umin, ("-0x%04X" % umax) if umax != umin else "", count, bits, lmin, lmax))
        for page, report, umin, umax, raw in caps_list(kind, nb, hid.HidP_GetButtonCaps, pre):
            print("   %-7s switch report %3d  page 0x%04X usage 0x%04X%s" % (
                name, report, page, umin, ("-0x%04X" % umax) if umax != umin else ""))
    # what each feature report holds right now
    if c[4] and how == "read+write":
        reports = sorted({r for _, r, _, _, _ in caps_list(2, counts[8], hid.HidP_GetValueCaps, pre)} |
                         {r for _, r, _, _, _ in caps_list(2, counts[7], hid.HidP_GetButtonCaps, pre)})
        for report in reports:
            buf = (ctypes.c_ubyte * c[4])()
            buf[0] = report
            if hid.HidD_GetFeature(handle, buf, c[4]):
                print("   feature report %3d now: %s" % (report, bytes(buf).hex(" ")))
            else:
                print("   feature report %3d: not readable (error %d)" % (report, ctypes.get_last_error()))
    hid.HidD_FreePreparsedData(pre)
    k32.CloseHandle(handle)
