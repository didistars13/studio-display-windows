using System;
using System.Runtime.InteropServices;

[assembly: ComVisible(false)]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyTitle("Studio Display camera door")]

namespace StudioDisplay.Camera
{
    /// <summary>
    /// The DirectShow interfaces a camera has to offer, written out by hand.
    ///
    /// Pointers are plain IntPtr on purpose. Call programs hand over pointers that may be null,
    /// and they call from any thread; a typed parameter lets the runtime's own marshalling loose
    /// on them, which is where home-made cameras usually crash. Here every pointer is checked
    /// and read by our own code.
    /// </summary>
    internal static class Hr
    {
        public const int Ok = 0;
        public const int False = 1;
        public const int NotImplemented = unchecked((int)0x80004001);
        public const int NoInterface = unchecked((int)0x80004002);
        public const int Pointer = unchecked((int)0x80004003);
        public const int Fail = unchecked((int)0x80004005);
        public const int Unexpected = unchecked((int)0x8000FFFF);
        public const int InvalidArgument = unchecked((int)0x80070057);
        public const int AlreadyConnected = unchecked((int)0x80040204);
        public const int NoAcceptableTypes = unchecked((int)0x80040207);
        public const int NotConnected = unchecked((int)0x80040209);
        public const int NoAllocator = unchecked((int)0x8004020A);
        public const int NotFound = unchecked((int)0x80040216);
        public const int NotStopped = unchecked((int)0x80040224);
        public const int TypeNotAccepted = unchecked((int)0x8004022A);
        public const int PropertySetUnsupported = unchecked((int)0x80070492);
        public const int PropertyIdUnsupported = unchecked((int)0x80070490);
    }

    [ComVisible(true), Guid("0000010c-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPersist
    {
        [PreserveSig] int GetClassID(IntPtr classId);
    }

    [ComVisible(true), Guid("56a86899-0ad4-11ce-b03a-0020af0ba770"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMediaFilter
    {
        [PreserveSig] int GetClassID(IntPtr classId);
        [PreserveSig] int Stop();
        [PreserveSig] int Pause();
        [PreserveSig] int Run(long start);
        [PreserveSig] int GetState(int milliseconds, IntPtr state);
        [PreserveSig] int SetSyncSource(IntPtr clock);
        [PreserveSig] int GetSyncSource(IntPtr clock);
    }

    [ComVisible(true), Guid("56a86895-0ad4-11ce-b03a-0020af0ba770"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IBaseFilter
    {
        [PreserveSig] int GetClassID(IntPtr classId);
        [PreserveSig] int Stop();
        [PreserveSig] int Pause();
        [PreserveSig] int Run(long start);
        [PreserveSig] int GetState(int milliseconds, IntPtr state);
        [PreserveSig] int SetSyncSource(IntPtr clock);
        [PreserveSig] int GetSyncSource(IntPtr clock);
        [PreserveSig] int EnumPins(IntPtr enumerator);
        [PreserveSig] int FindPin(IntPtr id, IntPtr pin);
        [PreserveSig] int QueryFilterInfo(IntPtr info);
        [PreserveSig] int JoinFilterGraph(IntPtr graph, IntPtr name);
        [PreserveSig] int QueryVendorInfo(IntPtr vendorInfo);
    }

    [ComVisible(true), Guid("56a86891-0ad4-11ce-b03a-0020af0ba770"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPin
    {
        [PreserveSig] int Connect(IntPtr receivePin, IntPtr mediaType);
        [PreserveSig] int ReceiveConnection(IntPtr connector, IntPtr mediaType);
        [PreserveSig] int Disconnect();
        [PreserveSig] int ConnectedTo(IntPtr pin);
        [PreserveSig] int ConnectionMediaType(IntPtr mediaType);
        [PreserveSig] int QueryPinInfo(IntPtr info);
        [PreserveSig] int QueryDirection(IntPtr direction);
        [PreserveSig] int QueryId(IntPtr id);
        [PreserveSig] int QueryAccept(IntPtr mediaType);
        [PreserveSig] int EnumMediaTypes(IntPtr enumerator);
        [PreserveSig] int QueryInternalConnections(IntPtr pins, IntPtr count);
        [PreserveSig] int EndOfStream();
        [PreserveSig] int BeginFlush();
        [PreserveSig] int EndFlush();
        [PreserveSig] int NewSegment(long start, long stop, double rate);
    }

    [ComVisible(true), Guid("56a86892-0ad4-11ce-b03a-0020af0ba770"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IEnumPins
    {
        [PreserveSig] int Next(int count, IntPtr pins, IntPtr fetched);
        [PreserveSig] int Skip(int count);
        [PreserveSig] int Reset();
        [PreserveSig] int Clone(IntPtr enumerator);
    }

    [ComVisible(true), Guid("89c31040-846b-11ce-97d3-00aa0055595a"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IEnumMediaTypes
    {
        [PreserveSig] int Next(int count, IntPtr mediaTypes, IntPtr fetched);
        [PreserveSig] int Skip(int count);
        [PreserveSig] int Reset();
        [PreserveSig] int Clone(IntPtr enumerator);
    }

    [ComVisible(true), Guid("C6E13340-30AC-11d0-A18C-00A0C9118956"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAMStreamConfig
    {
        [PreserveSig] int SetFormat(IntPtr mediaType);
        [PreserveSig] int GetFormat(IntPtr mediaType);
        [PreserveSig] int GetNumberOfCapabilities(IntPtr count, IntPtr size);
        [PreserveSig] int GetStreamCaps(int index, IntPtr mediaType, IntPtr caps);
    }

    [ComVisible(true), Guid("31EFAC30-515C-11d0-A9AA-00AA0061BE93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IKsPropertySet
    {
        [PreserveSig] int Set(IntPtr propertySet, int id, IntPtr instance, int instanceLength, IntPtr data, int dataLength);
        [PreserveSig] int Get(IntPtr propertySet, int id, IntPtr instance, int instanceLength, IntPtr data, int dataLength, IntPtr returned);
        [PreserveSig] int QuerySupported(IntPtr propertySet, int id, IntPtr support);
    }

    [ComVisible(true), Guid("2dd74950-a890-11d1-abe8-00a0c905f375"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAMFilterMiscFlags
    {
        [PreserveSig] int GetMiscFlags();
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AmMediaType
    {
        public Guid MajorType;
        public Guid SubType;
        public int FixedSizeSamples;
        public int TemporalCompression;
        public int SampleSize;
        public Guid FormatType;
        public IntPtr Unknown;
        public int FormatSize;
        public IntPtr Format;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct BitmapInfoHeader
    {
        public int Size;
        public int Width;
        public int Height;
        public short Planes;
        public short BitCount;
        public int Compression;
        public int SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public int ClrUsed;
        public int ClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct VideoInfoHeader
    {
        public int SourceLeft, SourceTop, SourceRight, SourceBottom;
        public int TargetLeft, TargetTop, TargetRight, TargetBottom;
        public int BitRate;
        public int BitErrorRate;
        public long AvgTimePerFrame;
        public BitmapInfoHeader Bitmap;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AllocatorProperties
    {
        public int Buffers;
        public int BufferSize;
        public int Align;
        public int Prefix;
    }

    /// <summary>What is described to a program that asks which picture sizes the camera can give.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct VideoStreamConfigCaps
    {
        public Guid FormatType;
        public int VideoStandard;
        public int InputWidth, InputHeight;
        public int MinCroppingWidth, MinCroppingHeight;
        public int MaxCroppingWidth, MaxCroppingHeight;
        public int CropGranularityX, CropGranularityY, CropAlignX, CropAlignY;
        public int MinOutputWidth, MinOutputHeight;
        public int MaxOutputWidth, MaxOutputHeight;
        public int OutputGranularityX, OutputGranularityY;
        public int StretchTapsX, StretchTapsY, ShrinkTapsX, ShrinkTapsY;
        public long MinFrameInterval;
        public long MaxFrameInterval;
        public int MinBitsPerSecond;
        public int MaxBitsPerSecond;
    }

    internal static class Ids
    {
        public static readonly Guid Filter = new Guid("B1DC591C-5174-4FD7-B032-2E4A573C2062");
        public static readonly Guid MediaTypeVideo = new Guid("73646976-0000-0010-8000-00AA00389B71");
        public static readonly Guid FormatVideoInfo = new Guid("05589f80-c356-11ce-bf01-00aa0055595a");
        public static readonly Guid SubTypeNv12 = new Guid("3231564E-0000-0010-8000-00AA00389B71");
        public static readonly Guid SubTypeYuy2 = new Guid("32595559-0000-0010-8000-00AA00389B71");
        public static readonly Guid PropertySetPin = new Guid("9B00F101-1567-11d1-B3F1-00AA003761C5");
        public static readonly Guid PinCategoryCapture = new Guid("fb6c4281-0353-11d1-905f-0000c0cc16ba");
        public static readonly Guid MemInputPin = new Guid("56a8689d-0ad4-11ce-b03a-0020af0ba770");
        public static readonly Guid MemAllocator = new Guid("56a8689c-0ad4-11ce-b03a-0020af0ba770");
        public static readonly Guid MemoryAllocatorClass = new Guid("1e651cc0-b199-11d0-8212-00c04fc32c45");
    }

    /// <summary>
    /// Calls into the call program's own objects, straight through their function tables.
    ///
    /// Not through runtime wrappers: those remember the thread they were made on and try to carry
    /// each call back to it, which DirectShow objects cannot do, and the picture thread would get
    /// "no such interface" for an object that plainly has it.
    /// </summary>
    internal static class Native
    {
        [DllImport("ole32.dll")] public static extern IntPtr CoTaskMemAlloc(IntPtr size);
        [DllImport("ole32.dll")] public static extern void CoTaskMemFree(IntPtr memory);
        [DllImport("ole32.dll")] public static extern int CoCreateInstance(ref Guid classId, IntPtr outer, int context, ref Guid interfaceId, out IntPtr instance);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr OpenFileMappingW(int access, bool inherit, string name);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr MapViewOfFile(IntPtr mapping, int access, int offsetHigh, int offsetLow, IntPtr bytes);
        [DllImport("kernel32.dll")] public static extern bool UnmapViewOfFile(IntPtr view);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr OpenEventW(int access, bool inherit, string name);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr handle);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int PinReceiveConnection(IntPtr self, IntPtr connector, IntPtr mediaType);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int OutPointer(IntPtr self, out IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int NotifyAllocatorCall(IntPtr self, IntPtr allocator, int readOnly);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int PointerCall(IntPtr self, IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetPropertiesCall(IntPtr self, ref AllocatorProperties request, out AllocatorProperties actual);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int NoArguments(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetBufferCall(IntPtr self, out IntPtr sample, IntPtr start, IntPtr end, int flags);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetTimeCall(IntPtr self, ref long start, ref long end);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int IntCall(IntPtr self, int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetTimeCall(IntPtr self, out long time);

        private static T Slot<T>(IntPtr instance, int index) where T : class
        {
            IntPtr table = Marshal.ReadIntPtr(instance);
            IntPtr function = Marshal.ReadIntPtr(table, index * IntPtr.Size);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(function, typeof(T));
        }

        // IPin
        public static int ReceiveConnection(IntPtr pin, IntPtr connector, IntPtr mediaType) { return Slot<PinReceiveConnection>(pin, 4)(pin, connector, mediaType); }
        public static int Disconnect(IntPtr pin) { return Slot<NoArguments>(pin, 5)(pin); }

        // IMemInputPin
        public static int GetAllocator(IntPtr input, out IntPtr allocator) { return Slot<OutPointer>(input, 3)(input, out allocator); }
        public static int NotifyAllocator(IntPtr input, IntPtr allocator, bool readOnly) { return Slot<NotifyAllocatorCall>(input, 4)(input, allocator, readOnly ? 1 : 0); }
        public static int Receive(IntPtr input, IntPtr sample) { return Slot<PointerCall>(input, 6)(input, sample); }

        // IMemAllocator
        public static int SetProperties(IntPtr allocator, ref AllocatorProperties request, out AllocatorProperties actual) { return Slot<SetPropertiesCall>(allocator, 3)(allocator, ref request, out actual); }
        public static int Commit(IntPtr allocator) { return Slot<NoArguments>(allocator, 5)(allocator); }
        public static int Decommit(IntPtr allocator) { return Slot<NoArguments>(allocator, 6)(allocator); }
        public static int GetBuffer(IntPtr allocator, out IntPtr sample) { return Slot<GetBufferCall>(allocator, 7)(allocator, out sample, IntPtr.Zero, IntPtr.Zero, 0); }

        // IMediaSample
        public static int GetPointer(IntPtr sample, out IntPtr buffer) { return Slot<OutPointer>(sample, 3)(sample, out buffer); }
        public static int GetSize(IntPtr sample) { return Slot<NoArguments>(sample, 4)(sample); }
        public static int SetTime(IntPtr sample, ref long start, ref long end) { return Slot<SetTimeCall>(sample, 6)(sample, ref start, ref end); }
        public static int SetSyncPoint(IntPtr sample, bool value) { return Slot<IntCall>(sample, 8)(sample, value ? 1 : 0); }
        public static int SetActualDataLength(IntPtr sample, int length) { return Slot<IntCall>(sample, 12)(sample, length); }
        public static int GetMediaType(IntPtr sample, out IntPtr mediaType) { return Slot<OutPointer>(sample, 13)(sample, out mediaType); }
        public static int SetDiscontinuity(IntPtr sample, bool value) { return Slot<IntCall>(sample, 16)(sample, value ? 1 : 0); }

        // IReferenceClock
        public static int GetTime(IntPtr clock, out long time) { return Slot<GetTimeCall>(clock, 3)(clock, out time); }
    }
}
