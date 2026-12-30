using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace StudioDisplay.Camera
{
    /// <summary>
    /// Our own camera, as call programs see it: "Studio Display (follows you)".
    ///
    /// Windows loads this small library into whichever program picks that camera. It makes no
    /// picture itself: it takes the newest picture the Studio Display app has put into the shared
    /// frame store and hands it on, thirty times a second, in the size and layout the program
    /// asked for. While nobody has picked the camera, none of this exists or runs.
    /// </summary>
    [ComVisible(true), Guid("B1DC591C-5174-4FD7-B032-2E4A573C2062"), ClassInterface(ClassInterfaceType.None)]
    public sealed class FollowCameraFilter : IBaseFilter, IMediaFilter, IPersist, IAMFilterMiscFlags
    {
        public const string CameraName = "Studio Display (follows you)";

        internal const int Stopped = 0, Paused = 1, Running = 2;

        internal readonly object Gate = new object();
        private readonly object _clockGate = new object();
        private readonly FollowCameraPin _pin;

        private volatile int _state = Stopped;
        private long _startTime;
        private IntPtr _clock;
        private IntPtr _graph;              // not counted: the graph owns us, not the other way round
        private string _name = CameraName;

        public FollowCameraFilter()
        {
            _pin = new FollowCameraPin(this);
        }

        internal int State { get { return _state; } }

        /// <summary>Time since the program pressed "run", by its own clock, or -1 without one.</summary>
        internal long StreamTime()
        {
            lock (_clockGate)
            {
                if (_clock == IntPtr.Zero || _state != Running)
                    return -1;
                long now;
                if (Native.GetTime(_clock, out now) < 0)
                    return -1;
                return Math.Max(0, now - Interlocked.Read(ref _startTime));
            }
        }

        public int GetClassID(IntPtr classId)
        {
            if (classId == IntPtr.Zero) return Hr.Pointer;
            Marshal.StructureToPtr(Ids.Filter, classId, false);
            return Hr.Ok;
        }

        public int Stop()
        {
            lock (Gate)
            {
                if (_state != Stopped)
                {
                    _state = Stopped;
                    _pin.StopStreaming();
                }
                return Hr.Ok;
            }
        }

        public int Pause()
        {
            lock (Gate)
            {
                bool start = _state == Stopped;
                _state = Paused;
                if (start)
                    _pin.StartStreaming();
                return Hr.Ok;
            }
        }

        public int Run(long start)
        {
            lock (Gate)
            {
                bool wasStopped = _state == Stopped;
                Interlocked.Exchange(ref _startTime, start);
                _state = Running;
                if (wasStopped)
                    _pin.StartStreaming();
                return Hr.Ok;
            }
        }

        public int GetState(int milliseconds, IntPtr state)
        {
            if (state == IntPtr.Zero) return Hr.Pointer;
            Marshal.WriteInt32(state, _state);
            return Hr.Ok;
        }

        public int SetSyncSource(IntPtr clock)
        {
            lock (_clockGate)
            {
                if (clock != IntPtr.Zero) Marshal.AddRef(clock);
                if (_clock != IntPtr.Zero) Marshal.Release(_clock);
                _clock = clock;
            }
            return Hr.Ok;
        }

        public int GetSyncSource(IntPtr clock)
        {
            if (clock == IntPtr.Zero) return Hr.Pointer;
            lock (_clockGate)
            {
                if (_clock != IntPtr.Zero) Marshal.AddRef(_clock);
                Marshal.WriteIntPtr(clock, _clock);
            }
            return Hr.Ok;
        }

        public int EnumPins(IntPtr enumerator)
        {
            if (enumerator == IntPtr.Zero) return Hr.Pointer;
            Marshal.WriteIntPtr(enumerator,
                Marshal.GetComInterfaceForObject(new PinEnumerator(_pin, 0), typeof(IEnumPins)));
            return Hr.Ok;
        }

        public int FindPin(IntPtr id, IntPtr pin)
        {
            if (pin == IntPtr.Zero) return Hr.Pointer;
            string wanted = id == IntPtr.Zero ? null : Marshal.PtrToStringUni(id);
            if (wanted != FollowCameraPin.PinId)
            {
                Marshal.WriteIntPtr(pin, IntPtr.Zero);
                return Hr.NotFound;
            }
            Marshal.WriteIntPtr(pin, Marshal.GetComInterfaceForObject(_pin, typeof(IPin)));
            return Hr.Ok;
        }

        public int QueryFilterInfo(IntPtr info)
        {
            if (info == IntPtr.Zero) return Hr.Pointer;
            WriteName(info, _name);
            if (_graph != IntPtr.Zero) Marshal.AddRef(_graph);
            Marshal.WriteIntPtr(info, 256, _graph);
            return Hr.Ok;
        }

        public int JoinFilterGraph(IntPtr graph, IntPtr name)
        {
            _graph = graph;
            if (name != IntPtr.Zero)
                _name = Marshal.PtrToStringUni(name);
            return Hr.Ok;
        }

        public int QueryVendorInfo(IntPtr vendorInfo)
        {
            return Hr.NotImplemented;
        }

        /// <summary>"I am a source": a live camera, not something in the middle of a chain.</summary>
        public int GetMiscFlags()
        {
            return 2;
        }

        /// <summary>Writes a name into a fixed block of 128 characters, always ending in a zero.</summary>
        internal static void WriteName(IntPtr target, string name)
        {
            name = name ?? string.Empty;
            int length = Math.Min(name.Length, 127);
            for (int i = 0; i < length; i++)
                Marshal.WriteInt16(target, i * 2, (short)name[i]);
            Marshal.WriteInt16(target, length * 2, 0);
        }
    }

    /// <summary>The camera's one outlet: the place a call program plugs into to get pictures.</summary>
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class FollowCameraPin : IPin, IAMStreamConfig, IKsPropertySet
    {
        internal const string PinId = "Video";

        private readonly FollowCameraFilter _filter;

        private VideoFormat _preferred = VideoFormat.All[0];
        private VideoFormat _connected;
        private IntPtr _peer;           // the program's inlet
        private IntPtr _input;          // the same, as the thing pictures are delivered to
        private IntPtr _allocator;      // where empty picture buffers come from

        private Thread _thread;
        private volatile bool _stop;

        internal FollowCameraPin(FollowCameraFilter filter)
        {
            _filter = filter;
        }

        // ---- plugging in and out ---------------------------------------------------------------

        public int Connect(IntPtr receivePin, IntPtr mediaType)
        {
            if (receivePin == IntPtr.Zero) return Hr.Pointer;
            lock (_filter.Gate)
            {
                if (_peer != IntPtr.Zero) return Hr.AlreadyConnected;
                if (_filter.State != FollowCameraFilter.Stopped) return Hr.NotStopped;

                bool partial;
                VideoFormat asked = VideoFormat.Parse(mediaType, out partial);
                if (asked == null && !partial)
                    return Hr.TypeNotAccepted;

                VideoFormat[] candidates = asked != null ? new[] { asked } : Ordered();
                IntPtr self = Marshal.GetComInterfaceForObject(this, typeof(IPin));
                try
                {
                    foreach (VideoFormat candidate in candidates)
                    {
                        IntPtr description = candidate.Allocate();
                        int result;
                        try { result = Native.ReceiveConnection(receivePin, self, description); }
                        finally { VideoFormat.Free(description); }
                        if (result < 0)
                            continue;

                        if (CompleteConnection(receivePin, candidate))
                            return Hr.Ok;
                        Native.Disconnect(receivePin);
                    }
                }
                finally
                {
                    Marshal.Release(self);
                }
                return Hr.NoAcceptableTypes;
            }
        }

        private bool CompleteConnection(IntPtr receivePin, VideoFormat format)
        {
            IntPtr input = IntPtr.Zero, allocator = IntPtr.Zero;
            try
            {
                Guid inputId = Ids.MemInputPin;
                if (Marshal.QueryInterface(receivePin, ref inputId, out input) < 0 || input == IntPtr.Zero)
                    return false;

                // The program's own buffers if it has some, otherwise Windows' standard ones.
                if (Native.GetAllocator(input, out allocator) < 0 || allocator == IntPtr.Zero)
                {
                    Guid classId = Ids.MemoryAllocatorClass, allocatorId = Ids.MemAllocator;
                    if (Native.CoCreateInstance(ref classId, IntPtr.Zero, 1, ref allocatorId, out allocator) < 0
                        || allocator == IntPtr.Zero)
                        return false;
                }

                var request = new AllocatorProperties { Buffers = 2, BufferSize = format.ImageSize, Align = 1, Prefix = 0 };
                AllocatorProperties actual;
                if (Native.SetProperties(allocator, ref request, out actual) < 0 || actual.BufferSize < format.ImageSize)
                    return false;
                if (Native.NotifyAllocator(input, allocator, false) < 0)
                    return false;

                Marshal.AddRef(receivePin);
                _peer = receivePin;
                _input = input;
                _allocator = allocator;
                _connected = format;
                input = allocator = IntPtr.Zero;        // kept
                return true;
            }
            finally
            {
                if (input != IntPtr.Zero) Marshal.Release(input);
                if (allocator != IntPtr.Zero) Marshal.Release(allocator);
            }
        }

        public int ReceiveConnection(IntPtr connector, IntPtr mediaType)
        {
            return Hr.Unexpected;                       // pictures go out here, never in
        }

        public int Disconnect()
        {
            lock (_filter.Gate)
            {
                if (_filter.State != FollowCameraFilter.Stopped) return Hr.NotStopped;
                if (_peer == IntPtr.Zero) return Hr.False;

                Marshal.Release(_peer);
                if (_input != IntPtr.Zero) Marshal.Release(_input);
                if (_allocator != IntPtr.Zero) Marshal.Release(_allocator);
                _peer = _input = _allocator = IntPtr.Zero;
                _connected = null;
                return Hr.Ok;
            }
        }

        public int ConnectedTo(IntPtr pin)
        {
            if (pin == IntPtr.Zero) return Hr.Pointer;
            lock (_filter.Gate)
            {
                if (_peer == IntPtr.Zero)
                {
                    Marshal.WriteIntPtr(pin, IntPtr.Zero);
                    return Hr.NotConnected;
                }
                Marshal.AddRef(_peer);
                Marshal.WriteIntPtr(pin, _peer);
                return Hr.Ok;
            }
        }

        public int ConnectionMediaType(IntPtr mediaType)
        {
            if (mediaType == IntPtr.Zero) return Hr.Pointer;
            lock (_filter.Gate)
            {
                if (_connected == null) return Hr.NotConnected;
                _connected.WriteTo(mediaType);
                return Hr.Ok;
            }
        }

        public int QueryPinInfo(IntPtr info)
        {
            if (info == IntPtr.Zero) return Hr.Pointer;
            Marshal.WriteIntPtr(info, Marshal.GetComInterfaceForObject(_filter, typeof(IBaseFilter)));
            Marshal.WriteInt32(info, IntPtr.Size, 1);                           // pictures go out
            FollowCameraFilter.WriteName(IntPtr.Add(info, IntPtr.Size + 4), PinId);
            return Hr.Ok;
        }

        public int QueryDirection(IntPtr direction)
        {
            if (direction == IntPtr.Zero) return Hr.Pointer;
            Marshal.WriteInt32(direction, 1);
            return Hr.Ok;
        }

        public int QueryId(IntPtr id)
        {
            if (id == IntPtr.Zero) return Hr.Pointer;
            Marshal.WriteIntPtr(id, Marshal.StringToCoTaskMemUni(PinId));
            return Hr.Ok;
        }

        public int QueryAccept(IntPtr mediaType)
        {
            bool partial;
            return VideoFormat.Parse(mediaType, out partial) != null ? Hr.Ok : Hr.False;
        }

        public int EnumMediaTypes(IntPtr enumerator)
        {
            if (enumerator == IntPtr.Zero) return Hr.Pointer;
            Marshal.WriteIntPtr(enumerator,
                Marshal.GetComInterfaceForObject(new MediaTypeEnumerator(Ordered(), 0), typeof(IEnumMediaTypes)));
            return Hr.Ok;
        }

        public int QueryInternalConnections(IntPtr pins, IntPtr count) { return Hr.NotImplemented; }
        public int EndOfStream() { return Hr.Ok; }
        public int BeginFlush() { return Hr.Ok; }
        public int EndFlush() { return Hr.Ok; }
        public int NewSegment(long start, long stop, double rate) { return Hr.Ok; }

        /// <summary>The format the program chose comes first, the others after it.</summary>
        private VideoFormat[] Ordered()
        {
            VideoFormat[] all = VideoFormat.All;
            var ordered = new VideoFormat[all.Length];
            int next = 0;
            ordered[next++] = _preferred;
            foreach (VideoFormat format in all)
            {
                if (!format.Same(_preferred))
                    ordered[next++] = format;
            }
            return ordered;
        }

        // ---- the program asks what sizes there are, and picks one -----------------------------

        public int SetFormat(IntPtr mediaType)
        {
            lock (_filter.Gate)
            {
                if (mediaType == IntPtr.Zero)
                {
                    _preferred = VideoFormat.All[0];
                    return Hr.Ok;
                }
                bool partial;
                VideoFormat asked = VideoFormat.Parse(mediaType, out partial);
                if (asked == null)
                    return Hr.TypeNotAccepted;
                if (_filter.State != FollowCameraFilter.Stopped && !asked.Same(_connected))
                    return Hr.NotStopped;
                _preferred = asked;
                return Hr.Ok;
            }
        }

        public int GetFormat(IntPtr mediaType)
        {
            if (mediaType == IntPtr.Zero) return Hr.Pointer;
            lock (_filter.Gate)
                Marshal.WriteIntPtr(mediaType, (_connected ?? _preferred).Allocate());
            return Hr.Ok;
        }

        public int GetNumberOfCapabilities(IntPtr count, IntPtr size)
        {
            if (count == IntPtr.Zero || size == IntPtr.Zero) return Hr.Pointer;
            Marshal.WriteInt32(count, VideoFormat.All.Length);
            Marshal.WriteInt32(size, Marshal.SizeOf(typeof(VideoStreamConfigCaps)));
            return Hr.Ok;
        }

        public int GetStreamCaps(int index, IntPtr mediaType, IntPtr caps)
        {
            if (mediaType == IntPtr.Zero) return Hr.Pointer;
            if (index < 0) return Hr.InvalidArgument;
            if (index >= VideoFormat.All.Length) return Hr.False;

            VideoFormat format = VideoFormat.All[index];
            Marshal.WriteIntPtr(mediaType, format.Allocate());
            if (caps != IntPtr.Zero)
            {
                int bits = (int)(format.ImageSize * 8L * 30);
                var description = new VideoStreamConfigCaps
                {
                    FormatType = Ids.FormatVideoInfo,
                    InputWidth = format.Width, InputHeight = format.Height,
                    MinCroppingWidth = format.Width, MinCroppingHeight = format.Height,
                    MaxCroppingWidth = format.Width, MaxCroppingHeight = format.Height,
                    CropGranularityX = 1, CropGranularityY = 1, CropAlignX = 1, CropAlignY = 1,
                    MinOutputWidth = format.Width, MinOutputHeight = format.Height,
                    MaxOutputWidth = format.Width, MaxOutputHeight = format.Height,
                    OutputGranularityX = 1, OutputGranularityY = 1,
                    MinFrameInterval = VideoFormat.FrameInterval,
                    MaxFrameInterval = VideoFormat.FrameInterval,
                    MinBitsPerSecond = bits, MaxBitsPerSecond = bits
                };
                Marshal.StructureToPtr(description, caps, false);
            }
            return Hr.Ok;
        }

        // ---- "what kind of outlet are you?": a camera's capture outlet -------------------------

        public int Set(IntPtr propertySet, int id, IntPtr instance, int instanceLength, IntPtr data, int dataLength)
        {
            return Hr.NotImplemented;
        }

        public int Get(IntPtr propertySet, int id, IntPtr instance, int instanceLength, IntPtr data, int dataLength, IntPtr returned)
        {
            if (propertySet == IntPtr.Zero) return Hr.Pointer;
            if ((Guid)Marshal.PtrToStructure(propertySet, typeof(Guid)) != Ids.PropertySetPin) return Hr.PropertySetUnsupported;
            if (id != 0) return Hr.PropertyIdUnsupported;
            if (data == IntPtr.Zero && returned == IntPtr.Zero) return Hr.Pointer;

            if (returned != IntPtr.Zero) Marshal.WriteInt32(returned, 16);
            if (data == IntPtr.Zero) return Hr.Ok;
            if (dataLength < 16) return Hr.Unexpected;
            Marshal.StructureToPtr(Ids.PinCategoryCapture, data, false);
            return Hr.Ok;
        }

        public int QuerySupported(IntPtr propertySet, int id, IntPtr support)
        {
            if (propertySet == IntPtr.Zero) return Hr.Pointer;
            if ((Guid)Marshal.PtrToStructure(propertySet, typeof(Guid)) != Ids.PropertySetPin) return Hr.PropertySetUnsupported;
            if (id != 0) return Hr.PropertyIdUnsupported;
            if (support != IntPtr.Zero) Marshal.WriteInt32(support, 1);         // can be read
            return Hr.Ok;
        }

        // ---- handing pictures over -------------------------------------------------------------

        /// <summary>Called with the filter's gate held, on the way out of "stopped".</summary>
        internal void StartStreaming()
        {
            if (_peer == IntPtr.Zero || _allocator == IntPtr.Zero || _thread != null)
                return;

            Native.Commit(_allocator);
            _stop = false;
            _thread = new Thread(Deliver) { IsBackground = true, Name = "Studio Display camera" };
            _thread.Start();
        }

        /// <summary>Called with the filter's gate held, on the way into "stopped".</summary>
        internal void StopStreaming()
        {
            Thread thread = _thread;
            if (thread == null)
                return;

            _stop = true;
            if (_allocator != IntPtr.Zero)
                Native.Decommit(_allocator);           // wakes the thread if it waits for a buffer
            thread.Join(3000);
            _thread = null;
        }

        private unsafe void Deliver()
        {
            var store = new FrameStore();
            try
            {
                VideoFormat format = _connected;
                IntPtr allocator = _allocator, input = _input;
                if (format == null || allocator == IntPtr.Zero || input == IntPtr.Zero)
                    return;

                var writer = new FrameWriter(format);
                Stopwatch clock = Stopwatch.StartNew();
                long frame = 0, nextOpen = 0;
                bool first = true;

                while (!_stop)
                {
                    // Thirty pictures a second; after a long hold-up, start counting afresh.
                    long due = frame * 1000 / 30;
                    long wait = due - clock.ElapsedMilliseconds;
                    if (wait > 0) Thread.Sleep((int)Math.Min(wait, 100));
                    else if (wait < -250) frame = clock.ElapsedMilliseconds * 30 / 1000;
                    if (_stop) break;

                    IntPtr sample;
                    if (Native.GetBuffer(allocator, out sample) < 0 || sample == IntPtr.Zero)
                    {
                        if (_stop) break;
                        Thread.Sleep(10);
                        continue;
                    }

                    int result = Hr.Fail;
                    try
                    {
                        IntPtr buffer;
                        if (Native.GetPointer(sample, out buffer) >= 0 && buffer != IntPtr.Zero
                            && Native.GetSize(sample) >= format.ImageSize)
                        {
                            if (!store.IsOpen && clock.ElapsedMilliseconds >= nextOpen)
                            {
                                store.Open();
                                nextOpen = clock.ElapsedMilliseconds + 500;
                            }

                            int width, height;
                            byte* picture = store.Latest(out width, out height);
                            if (picture != null) writer.Write(picture, width, height, (byte*)buffer);
                            else writer.Black((byte*)buffer);

                            long start = _filter.StreamTime();
                            if (start < 0) start = frame * VideoFormat.FrameInterval;
                            long end = start + VideoFormat.FrameInterval;
                            Native.SetActualDataLength(sample, format.ImageSize);
                            Native.SetTime(sample, ref start, ref end);
                            Native.SetSyncPoint(sample, true);
                            Native.SetDiscontinuity(sample, first);
                            first = false;

                            result = Native.Receive(input, sample);
                        }
                    }
                    finally
                    {
                        Marshal.Release(sample);
                    }

                    if (result != Hr.Ok && !_stop)
                        Thread.Sleep(20);              // the program is not taking pictures just now
                    frame++;
                }
            }
            catch (Exception)
            {
                // Never take a call program down with us: no pictures is the worst that may happen.
            }
            finally
            {
                store.Close();
            }
        }
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class PinEnumerator : IEnumPins
    {
        private readonly FollowCameraPin _pin;
        private int _index;

        internal PinEnumerator(FollowCameraPin pin, int index)
        {
            _pin = pin;
            _index = index;
        }

        public int Next(int count, IntPtr pins, IntPtr fetched)
        {
            if (pins == IntPtr.Zero) return Hr.Pointer;
            int given = 0;
            while (given < count && _index < 1)
            {
                Marshal.WriteIntPtr(pins, given * IntPtr.Size, Marshal.GetComInterfaceForObject(_pin, typeof(IPin)));
                _index++;
                given++;
            }
            if (fetched != IntPtr.Zero) Marshal.WriteInt32(fetched, given);
            return given == count ? Hr.Ok : Hr.False;
        }

        public int Skip(int count)
        {
            _index += count;
            return _index <= 1 ? Hr.Ok : Hr.False;
        }

        public int Reset()
        {
            _index = 0;
            return Hr.Ok;
        }

        public int Clone(IntPtr enumerator)
        {
            if (enumerator == IntPtr.Zero) return Hr.Pointer;
            Marshal.WriteIntPtr(enumerator,
                Marshal.GetComInterfaceForObject(new PinEnumerator(_pin, _index), typeof(IEnumPins)));
            return Hr.Ok;
        }
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class MediaTypeEnumerator : IEnumMediaTypes
    {
        private readonly VideoFormat[] _formats;
        private int _index;

        internal MediaTypeEnumerator(VideoFormat[] formats, int index)
        {
            _formats = formats;
            _index = index;
        }

        public int Next(int count, IntPtr mediaTypes, IntPtr fetched)
        {
            if (mediaTypes == IntPtr.Zero) return Hr.Pointer;
            int given = 0;
            while (given < count && _index < _formats.Length)
            {
                Marshal.WriteIntPtr(mediaTypes, given * IntPtr.Size, _formats[_index].Allocate());
                _index++;
                given++;
            }
            if (fetched != IntPtr.Zero) Marshal.WriteInt32(fetched, given);
            return given == count ? Hr.Ok : Hr.False;
        }

        public int Skip(int count)
        {
            _index += count;
            return _index <= _formats.Length ? Hr.Ok : Hr.False;
        }

        public int Reset()
        {
            _index = 0;
            return Hr.Ok;
        }

        public int Clone(IntPtr enumerator)
        {
            if (enumerator == IntPtr.Zero) return Hr.Pointer;
            Marshal.WriteIntPtr(enumerator,
                Marshal.GetComInterfaceForObject(new MediaTypeEnumerator(_formats, _index), typeof(IEnumMediaTypes)));
            return Hr.Ok;
        }
    }
}
