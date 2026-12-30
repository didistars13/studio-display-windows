using System;
using System.Text.RegularExpressions;
using System.Threading;

#if WINRT
using System.Threading.Tasks;
using Windows.Devices.Enumeration;
using Windows.Graphics.Imaging;
using Windows.Media;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.FaceAnalysis;
using Windows.Storage.Streams;
#endif

namespace Gaffer.Camera
{
    /// <summary>
    /// Finds a face in the camera's video using the face detector built into Windows.
    ///
    /// Opened in SharedReadOnly mode, which is the mode Windows provides precisely so a second
    /// application can read frames from a camera that something else - a video call - is already
    /// streaming. It also means settings cannot be changed through this path, which is fine:
    /// framing is driven separately over DirectShow.
    ///
    /// Runs its own background loop and publishes only the latest sighting. Frames are examined in
    /// memory and discarded immediately; nothing is stored, and the loop stops the moment
    /// auto-framing is switched off, releasing the camera.
    /// </summary>
    public sealed class WinRtFaceSource : IFaceSource
    {
        /// <summary>Detection cadence. Faces do not move fast enough to justify more.</summary>
        private const int IntervalMilliseconds = 250;

        /// <summary>Width the detector works at. Plenty for finding a face, and far cheaper.</summary>
        private const uint DetectionWidth = 640;

        private readonly object _gate = new object();
        private FaceObservation _latest = FaceObservation.None;
        private string _status = "idle";
        private int _framesProcessed;
        private int _framesSeen;
        private int _framesUndecodable;
        private int _running;

#if WINRT
        private CancellationTokenSource _cancellation;
        private readonly SubjectSelector _subject = new SubjectSelector();
        private DateTime _lastFrameAt = DateTime.MinValue;

        public bool IsRunning { get { return Volatile.Read(ref _running) != 0; } }

        public FaceObservation Latest { get { lock (_gate) { return _latest; } } }

        public string Status { get { lock (_gate) { return _status; } } }

        public int FramesProcessed { get { return Volatile.Read(ref _framesProcessed); } }

        public void Start(string cameraId)
        {
            if (IsRunning)
                return;

            Volatile.Write(ref _running, 1);
            Volatile.Write(ref _framesProcessed, 0);
            Volatile.Write(ref _framesSeen, 0);
            Volatile.Write(ref _framesUndecodable, 0);
            SetStatus("starting");

            _cancellation = new CancellationTokenSource();
            CancellationToken token = _cancellation.Token;
            Task.Factory.StartNew(() => RunLoop(cameraId, token), token,
                TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }

        public void Stop()
        {
            _subject.Forget();
            _lastFrameAt = DateTime.MinValue;

            if (_cancellation != null)
            {
                _cancellation.Cancel();
                _cancellation = null;
            }
            Volatile.Write(ref _running, 0);
            lock (_gate) { _latest = FaceObservation.None; }
            SetStatus("idle");
        }

        private async Task RunLoop(string cameraId, CancellationToken token)
        {
            MediaCapture capture = null;
            MediaFrameReader reader = null;

            try
            {
                MediaFrameSourceGroup group = await FindGroup(cameraId);
                if (group == null)
                {
                    SetStatus("camera not found for frame capture");
                    Volatile.Write(ref _running, 0);
                    return;
                }

                capture = new MediaCapture();
                var settings = new MediaCaptureInitializationSettings
                {
                    SourceGroup = group,
                    // Read-only so we coexist with whatever already has the camera open.
                    SharingMode = MediaCaptureSharingMode.SharedReadOnly,
                    MemoryPreference = MediaCaptureMemoryPreference.Cpu,
                    StreamingCaptureMode = StreamingCaptureMode.Video
                };
                await capture.InitializeAsync(settings).AsTask(token);

                MediaFrameSource source = FindColourSource(capture);
                if (source == null)
                {
                    SetStatus("no colour video stream available");
                    Volatile.Write(ref _running, 0);
                    return;
                }

                reader = await capture.CreateFrameReaderAsync(source).AsTask(token);
                MediaFrameReaderStartStatus startStatus = await reader.StartAsync().AsTask(token);
                if (startStatus != MediaFrameReaderStartStatus.Success)
                {
                    SetStatus("frame reader refused to start: " + startStatus);
                    Volatile.Write(ref _running, 0);
                    return;
                }

                FaceDetector detector = await FaceDetector.CreateAsync().AsTask(token);
                SetStatus("watching");

                int emptyFrames = 0;
                while (!token.IsCancellationRequested)
                {
                    bool gotFrame = await ExamineOneFrame(reader, detector, token);
                    if (gotFrame)
                    {
                        emptyFrames = 0;
                    }
                    else if (++emptyFrames == 20)
                    {
                        // Be specific: these two look identical from outside but need different
                        // fixes.
                        SetStatus(Volatile.Read(ref _framesSeen) > 0
                            ? "frames arrive but cannot be decoded on this camera's format"
                            : "the camera is not sharing frames with this app");
                    }

                    await Task.Delay(IntervalMilliseconds, token);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception error)
            {
                SetStatus("capture failed: " + error.Message);
            }
            finally
            {
                await SafeStop(reader);
                if (capture != null)
                {
                    try { capture.Dispose(); } catch (Exception) { }
                }
                Volatile.Write(ref _running, 0);
            }
        }

        private async Task<bool> ExamineOneFrame(MediaFrameReader reader, FaceDetector detector, CancellationToken token)
        {
            MediaFrameReference frame = null;
            try
            {
                frame = reader.TryAcquireLatestFrame();
                if (frame == null)
                    return false;

                Interlocked.Increment(ref _framesSeen);

                SoftwareBitmap bitmap = await ToDetectableBitmap(frame, token);
                if (bitmap == null)
                {
                    Interlocked.Increment(ref _framesUndecodable);
                    return false;
                }

                try
                {
                    var faces = await detector.DetectFacesAsync(bitmap).AsTask(token);
                    Interlocked.Increment(ref _framesProcessed);
                    Publish(faces, bitmap.PixelWidth, bitmap.PixelHeight);
                    return true;
                }
                finally
                {
                    bitmap.Dispose();
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                return false;
            }
            finally
            {
                if (frame != null)
                    frame.Dispose();
            }
        }

        /// <summary>
        /// Turns whatever the frame server delivered into something the face detector accepts.
        ///
        /// Three shapes have to be handled. An uncompressed frame arrives as a SoftwareBitmap and
        /// needs nothing. A GPU-backed frame arrives as a Direct3D surface and must be copied to
        /// system memory. And when another application has negotiated MJPG - which Teams does - the
        /// frame arrives compressed, as a buffer holding a complete JPEG, with no video frame at
        /// all; that has to be decoded. Missing this last case is what made face-following look
        /// like an exclusivity problem when frames were in fact arriving perfectly.
        /// </summary>
        private static async Task<SoftwareBitmap> ToDetectableBitmap(MediaFrameReference frame, CancellationToken token)
        {
            VideoMediaFrame video = frame.VideoMediaFrame;

            if (video != null && video.SoftwareBitmap != null)
                return Copy(video.SoftwareBitmap);

            if (video != null && video.Direct3DSurface != null)
            {
                using (SoftwareBitmap fromSurface =
                    await SoftwareBitmap.CreateCopyFromSurfaceAsync(video.Direct3DSurface).AsTask(token))
                {
                    return Copy(fromSurface);
                }
            }

            if (frame.BufferMediaFrame != null && frame.BufferMediaFrame.Buffer != null)
                return await DecodeCompressed(frame.BufferMediaFrame.Buffer, token);

            return null;
        }

        private static SoftwareBitmap Copy(SoftwareBitmap bitmap)
        {
            return FaceDetector.IsBitmapPixelFormatSupported(bitmap.BitmapPixelFormat)
                ? SoftwareBitmap.Copy(bitmap)
                : SoftwareBitmap.Convert(bitmap, BitmapPixelFormat.Gray8);
        }

        /// <summary>
        /// Decodes a compressed frame, scaling down on the way. Face detection does not need
        /// 1920x1080, and a smaller image keeps this cheap enough to run beside a video call.
        ///
        /// Bgra8 rather than greyscale: the decoder rejects Gray8 as an output format outright, and
        /// the face detector accepts Bgra8 directly, so this is both valid and conversion-free.
        /// </summary>
        private static async Task<SoftwareBitmap> DecodeCompressed(IBuffer buffer, CancellationToken token)
        {
            using (var stream = new InMemoryRandomAccessStream())
            {
                using (var writer = new DataWriter(stream))
                {
                    writer.WriteBuffer(buffer);
                    await writer.StoreAsync().AsTask(token);
                    await writer.FlushAsync().AsTask(token);
                    writer.DetachStream();
                }

                stream.Seek(0);
                BitmapDecoder decoder = await BitmapDecoder.CreateAsync(stream).AsTask(token);

                try
                {
                    return await decoder.GetSoftwareBitmapAsync(
                        BitmapPixelFormat.Bgra8,
                        BitmapAlphaMode.Ignore,
                        BuildTransform(decoder),
                        ExifOrientationMode.IgnoreExifOrientation,
                        ColorManagementMode.DoNotColorManage).AsTask(token);
                }
                catch (Exception)
                {
                    // Any decoder that refuses an explicit format still offers its native one.
                    using (SoftwareBitmap native = await decoder.GetSoftwareBitmapAsync().AsTask(token))
                        return Copy(native);
                }
            }
        }

        private static BitmapTransform BuildTransform(BitmapDecoder decoder)
        {
            var transform = new BitmapTransform();
            uint width = decoder.PixelWidth;
            uint height = decoder.PixelHeight;

            if (width > DetectionWidth && width > 0)
            {
                transform.ScaledWidth = DetectionWidth;
                transform.ScaledHeight = (uint)Math.Max(1, height * DetectionWidth / width);
                transform.InterpolationMode = BitmapInterpolationMode.Linear;
            }
            return transform;
        }

        private void Publish(System.Collections.Generic.IList<DetectedFace> faces, int width, int height)
        {
            var candidates = new System.Collections.Generic.List<FaceObservation>();
            if (faces != null)
            {
                foreach (DetectedFace face in faces)
                {
                    BitmapBounds box = face.FaceBox;
                    candidates.Add(FaceObservation.FromPixels(
                        box.X, box.Y, box.Width, box.Height, width, height, DateTime.UtcNow));
                }
            }

            // Which of these is the person being followed is a decision with memory, so it lives in
            // SubjectSelector where it can be tested. Taking the largest box each frame independently
            // is what sends the shot after a colleague crossing the room behind you.
            double elapsed = ElapsedSincePreviousFrame();
            FaceObservation chosen = _subject.Select(candidates, elapsed);

            lock (_gate) { _latest = chosen; }
        }

        private double ElapsedSincePreviousFrame()
        {
            DateTime now = DateTime.UtcNow;
            double elapsed = _lastFrameAt == DateTime.MinValue
                ? 0
                : (now - _lastFrameAt).TotalSeconds;
            _lastFrameAt = now;
            return elapsed > 0 && elapsed < 5 ? elapsed : 0;
        }

        private static async Task SafeStop(MediaFrameReader reader)
        {
            if (reader == null)
                return;
            try
            {
                await reader.StopAsync();
            }
            catch (Exception)
            {
            }
            try
            {
                reader.Dispose();
            }
            catch (Exception)
            {
            }
        }

        private static async Task<MediaFrameSourceGroup> FindGroup(string cameraId)
        {
            string hardwareId = ExtractHardwareId(cameraId);
            var groups = await MediaFrameSourceGroup.FindAllAsync();

            foreach (MediaFrameSourceGroup group in groups)
            {
                if (hardwareId == null)
                    continue;
                if (group.Id != null && group.Id.ToLowerInvariant().Contains(hardwareId))
                    return group;
            }

            // Without a match, fall back to any group that offers colour video.
            foreach (MediaFrameSourceGroup group in groups)
            {
                foreach (MediaFrameSourceInfo info in group.SourceInfos)
                {
                    if (info.SourceKind == MediaFrameSourceKind.Color)
                        return group;
                }
            }
            return null;
        }

        private static MediaFrameSource FindColourSource(MediaCapture capture)
        {
            foreach (var pair in capture.FrameSources)
            {
                if (pair.Value.Info.SourceKind == MediaFrameSourceKind.Color)
                    return pair.Value;
            }
            return null;
        }

        /// <summary>
        /// Pulls "vid_05ac&amp;pid_1114" out of a device path. DirectShow and Media Foundation name
        /// the same camera differently, but both embed the USB hardware id.
        /// </summary>
        internal static string ExtractHardwareId(string devicePath)
        {
            if (string.IsNullOrEmpty(devicePath))
                return null;
            Match match = Regex.Match(devicePath, @"vid_[0-9a-f]{4}&pid_[0-9a-f]{4}(&mi_[0-9a-f]{2})?",
                RegexOptions.IgnoreCase);
            return match.Success ? match.Value.ToLowerInvariant() : null;
        }

        private void SetStatus(string status)
        {
            lock (_gate) { _status = status; }
        }
#else
        public bool IsRunning { get { return false; } }
        public FaceObservation Latest { get { return FaceObservation.None; } }
        public string Status { get { return "face detection unavailable in this build"; } }
        public int FramesProcessed { get { return 0; } }
        public void Start(string cameraId) { }
        public void Stop() { }

        internal static string ExtractHardwareId(string devicePath)
        {
            if (string.IsNullOrEmpty(devicePath))
                return null;
            Match match = Regex.Match(devicePath, @"vid_[0-9a-f]{4}&pid_[0-9a-f]{4}(&mi_[0-9a-f]{2})?",
                RegexOptions.IgnoreCase);
            return match.Success ? match.Value.ToLowerInvariant() : null;
        }
#endif
    }
}
