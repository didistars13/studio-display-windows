"""Try-out: reads the screen camera's controls through Windows' driver, the standard ones and
Apple's own hidden ones (its "extension unit"). READING ONLY unless --set is given.

    python xu_probe.py                       read everything
    python xu_probe.py --set 4 01            write the bytes 01 to hidden control 4, then read all again
    python xu_probe.py --zoom 100            ask for the camera's own zoom 100, then read all again
"""
import ctypes
import sys
from ctypes import POINTER, byref, c_long, c_ulong, c_void_p, c_wchar_p, wintypes

from follow import GUID, _com, _release, ole32, oleaut32

XU_GUID = "{e93a4108-46af-db45-3750-94e9e0608a81}"
XU_SELECTORS = [1, 2, 3, 4, 5, 8]
CAMERA_SET = "{C6E13370-30AC-11d0-A18C-00A0C9118956}"
CAMERA_NAMES = {0: "pan", 1: "tilt", 2: "roll", 3: "zoom", 4: "exposure", 9: "pan+tilt", 19: "auto-exposure priority"}

GET, SET, BASIC, TOPOLOGY = 1, 2, 0x200, 0x10000000


def bind(name):
    try:
        ole32.CoInitializeEx(None, 0)
    except OSError:
        pass
    dev_enum = c_void_p()
    ole32.CoCreateInstance(byref(GUID("{62BE5D10-60EB-11D0-BD3B-00A0C911CE86}")), None, 1,
                           byref(GUID("{29840822-5B84-11D0-BD3B-00A0C911CE86}")), byref(dev_enum))
    monikers = c_void_p()
    _com(dev_enum, 3, c_long, (POINTER(GUID), POINTER(c_void_p), wintypes.DWORD),
         byref(GUID("{860BB310-5D01-11D0-BD3B-00A0C911CE86}")), byref(monikers), 0)
    while True:
        moniker, fetched = c_void_p(), c_ulong()
        if _com(monikers, 3, c_long, (c_ulong, POINTER(c_void_p), POINTER(c_ulong)), 1, byref(moniker), byref(fetched)) != 0:
            return None
        bag = c_void_p()
        _com(moniker, 9, c_long, (c_void_p, c_void_p, POINTER(GUID), POINTER(c_void_p)), None, None,
             byref(GUID("{55272A00-42CB-11CE-8135-00AA004BB851}")), byref(bag))
        variant = (ctypes.c_ubyte * 24)()
        _com(bag, 3, c_long, (c_wchar_p, c_void_p, c_void_p), "FriendlyName", variant, None)
        found = ctypes.wstring_at(ctypes.cast(variant, POINTER(c_void_p))[1])
        oleaut32.VariantClear(variant)
        _release(bag)
        if found == name:
            flt = c_void_p()
            _com(moniker, 8, c_long, (c_void_p, c_void_p, POINTER(GUID), POINTER(c_void_p)), None, None,
                 byref(GUID("{56a86895-0ad4-11ce-b03a-0020af0ba770}")), byref(flt))
            _release(moniker)
            return flt
        _release(moniker)


class KSP_NODE(ctypes.Structure):
    _fields_ = [("Set", GUID), ("Id", c_ulong), ("Flags", c_ulong), ("NodeId", c_ulong), ("Reserved", c_ulong)]


def ks(control, set_guid, prop, flags, node, data, length):
    request = KSP_NODE.__new__(KSP_NODE)
    ctypes.memset(byref(request), 0, ctypes.sizeof(request))
    ole32.CLSIDFromString(c_wchar_p(set_guid), byref(request.Set))
    request.Id, request.Flags, request.NodeId = prop, flags, node
    size = 32 if flags & TOPOLOGY else 24
    returned = c_ulong()
    hr = _com(control, 3, c_long, (c_void_p, c_ulong, c_void_p, c_ulong, POINTER(c_ulong)),
              byref(request), size, data, length, byref(returned))
    return hr & 0xFFFFFFFF, returned.value


def read_all(control, node):
    print("--- Apple's hidden controls (extension unit, node %d):" % node)
    for selector in XU_SELECTORS:
        access = c_ulong()
        hr_a, _ = ks(control, XU_GUID, selector, BASIC | TOPOLOGY, node, byref(access), 4)
        hr_l, need = ks(control, XU_GUID, selector, GET | TOPOLOGY, node, None, 0)
        value = ""
        if need:
            buf = (ctypes.c_ubyte * need)()
            hr_v, got = ks(control, XU_GUID, selector, GET | TOPOLOGY, node, buf, need)
            value = bytes(buf[:got]).hex(" ") if hr_v == 0 else "read failed 0x%08X" % hr_v
        can = ("read" if access.value & GET else "") + ("+write" if access.value & SET else "")
        print("  control %d: %s, %d bytes, now [%s]%s" % (
            selector, can or ("access? 0x%08X" % hr_a), need, value, "" if need else "  (length query 0x%08X)" % hr_l))

    print("--- standard camera controls:")
    for prop, label in CAMERA_NAMES.items():
        access = c_ulong()
        hr_a, _ = ks(control, CAMERA_SET, prop, BASIC, 0, byref(access), 4)
        # KSPROPERTY_CAMERACONTROL_S: property header (24) + Value, Flags, Capabilities
        buf = (ctypes.c_ubyte * 40)()
        request_like = ctypes.cast(buf, POINTER(c_long))
        hr_v, got = ks_camera(control, prop, buf)
        can = ("read" if access.value & GET else "") + ("+write" if access.value & SET else "")
        print("  %-22s %-10s value %s" % (label, can or "0x%08X" % hr_a,
                                          ("%d (flags 0x%X, can 0x%X)" % (request_like[6], request_like[7], request_like[8]))
                                          if hr_v == 0 else "0x%08X" % hr_v))


def ks_camera(control, prop, buf, flags=GET):
    """Standard camera controls take the whole request as both the question and the answer."""
    request = ctypes.cast(buf, POINTER(KSP_NODE)).contents
    ole32.CLSIDFromString(c_wchar_p(CAMERA_SET), byref(request.Set))
    request.Id, request.Flags = prop, flags
    returned = c_ulong()
    hr = _com(control, 3, c_long, (c_void_p, c_ulong, c_void_p, c_ulong, POINTER(c_ulong)),
              buf, 24, buf, 36, byref(returned))
    return hr & 0xFFFFFFFF, returned.value


flt = bind("Studio Display Camera")
if not flt:
    raise SystemExit("the screen's camera is not there")
control, topo = c_void_p(), c_void_p()
hr = _com(flt, 0, c_long, (POINTER(GUID), POINTER(c_void_p)), byref(GUID("{28F54685-06FD-11D2-B27A-00A0C9223196}")), byref(control))
hr2 = _com(flt, 0, c_long, (POINTER(GUID), POINTER(c_void_p)), byref(GUID("{720D4AC0-7533-11D0-A5D6-28DB04C10000}")), byref(topo))
print("driver control: 0x%08X, topology: 0x%08X" % (hr & 0xFFFFFFFF, hr2 & 0xFFFFFFFF))

nodes = c_ulong()
_com(topo, 8, c_long, (POINTER(c_ulong),), byref(nodes))
xu_node = None
for n in range(nodes.value):
    kind = GUID("{00000000-0000-0000-0000-000000000000}")
    _com(topo, 9, c_long, (c_ulong, POINTER(GUID)), n, byref(kind))
    text = "%08X-%04X-%04X" % (kind.a, kind.b, kind.c)
    label = {"941C7AC0-C559-11D0": "extension unit", "DFF229E1-F70F-11D0": "camera terminal",
             "DFF229E5-F70F-11D0": "processing unit"}.get(text, text)
    print("node %d: %s" % (n, label))
    if text == "941C7AC0-C559-11D0":
        xu_node = n

if xu_node is None:
    raise SystemExit("no extension unit node")

args = sys.argv[1:]
read_all(control, xu_node)
if args and args[0] == "--set":
    selector = int(args[1])
    data = bytes.fromhex("".join(args[2:]))
    buf = (ctypes.c_ubyte * len(data))(*data)
    hr, _ = ks(control, XU_GUID, selector, SET | TOPOLOGY, xu_node, buf, len(data))
    print("=== wrote [%s] to hidden control %d: result 0x%08X" % (data.hex(" "), selector, hr))
    read_all(control, xu_node)
elif args and args[0] == "--zoom":
    buf = (ctypes.c_ubyte * 40)()
    words = ctypes.cast(buf, POINTER(c_long))
    words[6], words[7] = int(args[1]), 2
    hr, _ = ks_camera(control, 3, buf, SET)
    print("=== asked for zoom %s: result 0x%08X" % (args[1], hr))
    read_all(control, xu_node)
