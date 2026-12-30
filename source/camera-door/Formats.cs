using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace StudioDisplay.Camera
{
    /// <summary>One picture size and pixel layout the camera offers.</summary>
    internal sealed class VideoFormat
    {
        public const long FrameInterval = 333333;     // 30 pictures a second, in 100 ns units

        public readonly int Width;
        public readonly int Height;
        public readonly bool IsYuy2;                  // otherwise NV12

        public VideoFormat(int width, int height, bool yuy2)
        {
            Width = width;
            Height = height;
            IsYuy2 = yuy2;
        }

        public Guid SubType { get { return IsYuy2 ? Ids.SubTypeYuy2 : Ids.SubTypeNv12; } }
        public int FourCc { get { return IsYuy2 ? 0x32595559 : 0x3231564E; } }
        public short BitCount { get { return (short)(IsYuy2 ? 16 : 12); } }
        public int ImageSize { get { return IsYuy2 ? Width * Height * 2 : Width * Height * 3 / 2; } }

        public bool Same(VideoFormat other)
        {
            return other != null && other.Width == Width && other.Height == Height && other.IsYuy2 == IsYuy2;
        }

        /// <summary>
        /// Everything on offer. 1280x720 first: it is what the app makes, so nothing is rescaled.
        /// Both pixel layouts for each size, because call programs differ in which one they take.
        /// </summary>
        public static readonly VideoFormat[] All = Build();

        private static VideoFormat[] Build()
        {
            var list = new List<VideoFormat>();
            int[][] sizes = { new[] { 1280, 720 }, new[] { 1920, 1080 }, new[] { 960, 540 }, new[] { 640, 360 }, new[] { 640, 480 } };
            foreach (int[] size in sizes)
            {
                list.Add(new VideoFormat(size[0], size[1], false));
                list.Add(new VideoFormat(size[0], size[1], true));
            }
            return list.ToArray();
        }

        // ---- describing a format to a call program, and reading the one it asks for --------------

        /// <summary>A freshly allocated description the caller owns and frees.</summary>
        public IntPtr Allocate()
        {
            IntPtr pointer = Native.CoTaskMemAlloc((IntPtr)Marshal.SizeOf(typeof(AmMediaType)));
            WriteTo(pointer);
            return pointer;
        }

        /// <summary>Fills a description the caller already holds; the format block inside is new.</summary>
        public void WriteTo(IntPtr pointer)
        {
            var header = new VideoInfoHeader
            {
                AvgTimePerFrame = FrameInterval,
                BitRate = (int)(ImageSize * 8L * 30),
                Bitmap = new BitmapInfoHeader
                {
                    Size = Marshal.SizeOf(typeof(BitmapInfoHeader)),
                    Width = Width,
                    Height = Height,
                    Planes = 1,
                    BitCount = BitCount,
                    Compression = FourCc,
                    SizeImage = ImageSize
                }
            };
            int headerSize = Marshal.SizeOf(typeof(VideoInfoHeader));
            IntPtr block = Native.CoTaskMemAlloc((IntPtr)headerSize);
            Marshal.StructureToPtr(header, block, false);

            var type = new AmMediaType
            {
                MajorType = Ids.MediaTypeVideo,
                SubType = SubType,
                FixedSizeSamples = 1,
                TemporalCompression = 0,
                SampleSize = ImageSize,
                FormatType = Ids.FormatVideoInfo,
                Unknown = IntPtr.Zero,
                FormatSize = headerSize,
                Format = block
            };
            Marshal.StructureToPtr(type, pointer, false);
        }

        /// <summary>
        /// The offered format a program's description means, or null when it is none of ours.
        /// A description with blanks ("any video") is reported through <paramref name="partial"/>.
        /// </summary>
        public static VideoFormat Parse(IntPtr pointer, out bool partial)
        {
            partial = false;
            if (pointer == IntPtr.Zero)
            {
                partial = true;
                return null;
            }

            var type = (AmMediaType)Marshal.PtrToStructure(pointer, typeof(AmMediaType));
            if (type.MajorType != Guid.Empty && type.MajorType != Ids.MediaTypeVideo)
                return null;
            if (type.MajorType == Guid.Empty || type.SubType == Guid.Empty || type.FormatType == Guid.Empty
                || type.Format == IntPtr.Zero || type.FormatSize < Marshal.SizeOf(typeof(VideoInfoHeader)))
            {
                partial = type.SubType == Guid.Empty || type.SubType == Ids.SubTypeNv12 || type.SubType == Ids.SubTypeYuy2;
                return null;
            }
            if (type.FormatType != Ids.FormatVideoInfo)
                return null;

            var header = (VideoInfoHeader)Marshal.PtrToStructure(type.Format, typeof(VideoInfoHeader));
            foreach (VideoFormat format in All)
            {
                if (format.SubType == type.SubType && format.Width == header.Bitmap.Width
                    && format.Height == Math.Abs(header.Bitmap.Height))
                    return format;
            }
            return null;
        }

        public static void Free(IntPtr pointer)
        {
            if (pointer == IntPtr.Zero)
                return;
            var type = (AmMediaType)Marshal.PtrToStructure(pointer, typeof(AmMediaType));
            if (type.Format != IntPtr.Zero)
                Native.CoTaskMemFree(type.Format);
            if (type.Unknown != IntPtr.Zero)
                Marshal.Release(type.Unknown);
            Native.CoTaskMemFree(pointer);
        }
    }

    /// <summary>
    /// Turns the app's picture (always NV12 at one size) into the size and layout a program asked
    /// for. Cuts the sides off rather than squeezing when the shapes differ.
    /// </summary>
    internal sealed unsafe class FrameWriter
    {
        private readonly VideoFormat _format;
        private int _sourceWidth;
        private int _sourceHeight;
        private int[] _columns;
        private int[] _rows;

        public FrameWriter(VideoFormat format)
        {
            _format = format;
        }

        public void Black(byte* target)
        {
            int width = _format.Width, height = _format.Height;
            if (_format.IsYuy2)
            {
                uint* words = (uint*)target;
                int count = width * height / 2;
                for (int i = 0; i < count; i++)
                    words[i] = 0x80108010;               // Y 16, U 128, Y 16, V 128
            }
            else
            {
                int luma = width * height;
                for (int i = 0; i < luma; i++) target[i] = 16;
                for (int i = luma; i < luma * 3 / 2; i++) target[i] = 128;
            }
        }

        public void Write(byte* source, int sourceWidth, int sourceHeight, byte* target)
        {
            int width = _format.Width, height = _format.Height;
            if (!_format.IsYuy2 && width == sourceWidth && height == sourceHeight)
            {
                long bytes = (long)width * height * 3 / 2;
                Buffer.MemoryCopy(source, target, bytes, bytes);
                return;
            }

            Prepare(sourceWidth, sourceHeight);
            byte* sourceChroma = source + sourceWidth * sourceHeight;

            if (_format.IsYuy2)
            {
                for (int y = 0; y < height; y++)
                {
                    int sourceRow = _rows[y];
                    byte* luma = source + sourceRow * sourceWidth;
                    byte* chroma = sourceChroma + (sourceRow >> 1) * sourceWidth;
                    byte* line = target + y * width * 2;
                    for (int x = 0; x < width; x += 2)
                    {
                        int first = _columns[x];
                        int pair = first & ~1;
                        line[0] = luma[first];
                        line[1] = chroma[pair];
                        line[2] = luma[_columns[x + 1]];
                        line[3] = chroma[pair + 1];
                        line += 4;
                    }
                }
                return;
            }

            for (int y = 0; y < height; y++)
            {
                byte* luma = source + _rows[y] * sourceWidth;
                byte* line = target + y * width;
                for (int x = 0; x < width; x++)
                    line[x] = luma[_columns[x]];
            }
            byte* targetChroma = target + width * height;
            for (int y = 0; y < height / 2; y++)
            {
                byte* chroma = sourceChroma + (_rows[y * 2] >> 1) * sourceWidth;
                byte* line = targetChroma + y * width;
                for (int x = 0; x < width; x += 2)
                {
                    int pair = _columns[x] & ~1;
                    line[x] = chroma[pair];
                    line[x + 1] = chroma[pair + 1];
                }
            }
        }

        /// <summary>Which source column and row each target column and row is taken from.</summary>
        private void Prepare(int sourceWidth, int sourceHeight)
        {
            if (_columns != null && sourceWidth == _sourceWidth && sourceHeight == _sourceHeight)
                return;
            _sourceWidth = sourceWidth;
            _sourceHeight = sourceHeight;

            int width = _format.Width, height = _format.Height;
            // The largest part of the source with the target's shape, centred.
            double cutWidth = sourceWidth, cutHeight = sourceHeight;
            if ((double)width / height < (double)sourceWidth / sourceHeight)
                cutWidth = sourceHeight * (double)width / height;
            else
                cutHeight = sourceWidth * (double)height / width;
            double left = (sourceWidth - cutWidth) / 2, top = (sourceHeight - cutHeight) / 2;

            _columns = new int[width + 1];
            for (int x = 0; x <= width; x++)
                _columns[x] = Math.Min(sourceWidth - 1, (int)(left + (x + 0.5) * cutWidth / width));
            _rows = new int[height + 1];
            for (int y = 0; y <= height; y++)
                _rows[y] = Math.Min(sourceHeight - 1, (int)(top + (y + 0.5) * cutHeight / height));
        }
    }

    /// <summary>
    /// The place the Studio Display app puts its finished pictures, opened read-only.
    ///
    /// Holding it open is also the signal: the app counts who has it open, and switches the real
    /// camera on only while somebody does.
    /// </summary>
    internal sealed unsafe class FrameStore : IDisposable
    {
        public const string FramesName = "StudioDisplayCamera.Frames";
        public const string WatchName = "StudioDisplayCamera.Watch";
        private const uint Magic = 0x46434453;           // "SDCF"

        private IntPtr _mapping;
        private IntPtr _watch;
        private byte* _view;

        public bool IsOpen { get { return _view != null; } }

        public bool Open()
        {
            if (IsOpen)
                return true;

            _mapping = Native.OpenFileMappingW(4, false, FramesName);
            if (_mapping == IntPtr.Zero)
                return false;
            _view = (byte*)Native.MapViewOfFile(_mapping, 4, 0, 0, IntPtr.Zero);
            if (_view == null || *(uint*)_view != Magic)
            {
                Close();
                return false;
            }
            _watch = Native.OpenEventW(0x00100000, false, WatchName);
            return true;
        }

        /// <summary>The newest picture, or null when the app is not sending any right now.</summary>
        public byte* Latest(out int width, out int height)
        {
            width = height = 0;
            if (!IsOpen)
                return null;

            uint* header = (uint*)_view;
            width = (int)header[2];
            height = (int)header[3];
            uint slotSize = header[6], firstSlot = header[7], counter = header[8], slot = header[9], beat = header[10];
            if (counter == 0 || slot > 2 || width <= 0 || height <= 0)
                return null;
            if (unchecked((uint)Environment.TickCount - beat) > 1500)
                return null;                           // the last picture is old: show black, not a frozen face
            return _view + firstSlot + slot * slotSize;
        }

        public void Close()
        {
            if (_view != null) { Native.UnmapViewOfFile((IntPtr)_view); _view = null; }
            if (_mapping != IntPtr.Zero) { Native.CloseHandle(_mapping); _mapping = IntPtr.Zero; }
            if (_watch != IntPtr.Zero) { Native.CloseHandle(_watch); _watch = IntPtr.Zero; }
        }

        public void Dispose()
        {
            Close();
        }
    }
}
