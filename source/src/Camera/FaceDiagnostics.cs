using System;
using System.Text;

#if WINRT
using System.Threading.Tasks;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.MediaProperties;
using Windows.Storage.Streams;
#endif

namespace Gaffer.Camera
{
    /// <summary>
    /// Reports exactly why frame capture is or is not working.
    ///
    /// "No frames" has several quite different causes - the camera not found, the frame server
    /// refusing to share, frames arriving in a form we cannot read - and they need different fixes.
    /// Guessing between them wastes time, so this reports the anatomy of what actually arrives.
    /// </summary>
    public static class FaceDiagnostics
    {
#if WINRT
        public static string Describe(string cameraId)
        {
            try
            {
                return Task.Run(() => DescribeAsync(cameraId)).GetAwaiter().GetResult();
            }
            catch (Exception error)
            {
                return "diagnostics failed: " + error.Message;
            }
        }

        private static async Task<string> DescribeAsync(string cameraId)
        {
            var report = new StringBuilder();
            string hardwareId = WinRtFaceSource.ExtractHardwareId(cameraId);
            report.AppendLine("hardware id      : " + (hardwareId ?? "(none extracted)"));

            var groups = await MediaFrameSourceGroup.FindAllAsync();
            report.AppendLine("frame groups     : " + groups.Count);

            MediaFrameSourceGroup match = null;
            foreach (MediaFrameSourceGroup group in groups)
            {
                bool isMatch = hardwareId != null && group.Id != null &&
                               group.Id.ToLowerInvariant().Contains(hardwareId);
                report.AppendLine("  " + (isMatch ? "* " : "  ") + group.DisplayName);
                if (isMatch && match == null)
                    match = group;
            }

            if (match == null)
            {
                report.AppendLine("RESULT           : no frame source group matches this camera");
                return report.ToString();
            }

            foreach (MediaCaptureSharingMode mode in new[]
                     { MediaCaptureSharingMode.SharedReadOnly, MediaCaptureSharingMode.ExclusiveControl })
            {
                foreach (string requested in new[] { (string)null })
                {
                    report.AppendLine();
                    report.AppendLine("-- " + mode + " + reader " + (requested ?? "default") + " --");
                    await TryMode(match, mode, requested, report);
                }
            }

            return report.ToString();
        }

        private static async Task TryMode(MediaFrameSourceGroup group, MediaCaptureSharingMode mode, string requestedSubtype, StringBuilder report)
        {
            MediaCapture capture = null;
            MediaFrameReader reader = null;
            try
            {
                capture = new MediaCapture();
                await capture.InitializeAsync(new MediaCaptureInitializationSettings
                {
                    SourceGroup = group,
                    SharingMode = mode,
                    MemoryPreference = MediaCaptureMemoryPreference.Cpu,
                    StreamingCaptureMode = StreamingCaptureMode.Video
                });

                MediaFrameSource source = null;
                foreach (var pair in capture.FrameSources)
                {
                    if (pair.Value.Info.SourceKind == MediaFrameSourceKind.Color)
                    {
                        source = pair.Value;
                        break;
                    }
                }

                if (source == null)
                {
                    report.AppendLine("colour source    : none");
                    return;
                }

                if (source.CurrentFormat != null)
                    report.AppendLine("camera format    : " + source.CurrentFormat.Subtype);

                reader = requestedSubtype == null
                    ? await capture.CreateFrameReaderAsync(source)
                    : await capture.CreateFrameReaderAsync(source, requestedSubtype);
                MediaFrameReaderStartStatus status = await reader.StartAsync();
                report.AppendLine("reader start     : " + status);
                if (status != MediaFrameReaderStartStatus.Success)
                    return;

                int anyFrame = 0;
                int withVideo = 0;
                int withSoftwareBitmap = 0;
                int withSurface = 0;
                int withBuffer = 0;
                int bufferBytes = 0;
                string firstSubtype = null;
                string firstPixelFormat = null;

                for (int i = 0; i < 30; i++)
                {
                    await Task.Delay(100);
                    using (MediaFrameReference frame = reader.TryAcquireLatestFrame())
                    {
                        if (frame == null)
                            continue;
                        anyFrame++;
                        if (firstSubtype == null && frame.Format != null)
                            firstSubtype = frame.Format.Subtype;

                        if (frame.BufferMediaFrame != null && frame.BufferMediaFrame.Buffer != null)
                        {
                            withBuffer++;
                            if (bufferBytes == 0)
                                bufferBytes = (int)frame.BufferMediaFrame.Buffer.Length;
                        }

                        if (frame.VideoMediaFrame == null)
                            continue;
                        withVideo++;
                        if (frame.VideoMediaFrame.SoftwareBitmap != null)
                        {
                            withSoftwareBitmap++;
                            if (firstPixelFormat == null)
                                firstPixelFormat = frame.VideoMediaFrame.SoftwareBitmap.BitmapPixelFormat.ToString();
                        }
                        if (frame.VideoMediaFrame.Direct3DSurface != null)
                            withSurface++;
                    }
                }

                report.AppendLine("any frame at all : " + anyFrame + " of 30 attempts");
                report.AppendLine("  VideoMediaFrame     : " + withVideo);
                report.AppendLine("  SoftwareBitmap      : " + withSoftwareBitmap);
                report.AppendLine("  D3D surface         : " + withSurface);
                report.AppendLine("  BufferMediaFrame    : " + withBuffer + (bufferBytes > 0 ? "  (" + bufferBytes + " bytes)" : string.Empty));
                report.AppendLine("  frame subtype       : " + (firstSubtype ?? "-"));
                report.AppendLine("  pixel format        : " + (firstPixelFormat ?? "-"));

                if (withBuffer > 0)
                    await ProbeDecode(reader, report);
            }
            catch (Exception error)
            {
                report.AppendLine("FAILED           : 0x" + error.HResult.ToString("x8") + "  " + error.Message);
            }
            finally
            {
                if (reader != null)
                {
                    try { await reader.StopAsync(); } catch (Exception) { }
                    try { reader.Dispose(); } catch (Exception) { }
                }
                if (capture != null)
                {
                    try { capture.Dispose(); } catch (Exception) { }
                }
            }
        }

        /// <summary>Tries several decode routes on one compressed frame and reports what works.</summary>
        private static async Task ProbeDecode(MediaFrameReader reader, StringBuilder report)
        {
            IBuffer captured = null;
            for (int i = 0; i < 20 && captured == null; i++)
            {
                await Task.Delay(100);
                using (MediaFrameReference frame = reader.TryAcquireLatestFrame())
                {
                    if (frame != null && frame.BufferMediaFrame != null && frame.BufferMediaFrame.Buffer != null)
                        captured = frame.BufferMediaFrame.Buffer;
                }
            }

            if (captured == null)
            {
                report.AppendLine("  decode probe        : no buffer captured");
                return;
            }

            report.AppendLine("  decode probe        : " + captured.Length + " bytes");
            report.AppendLine("    first bytes       : " + FirstBytes(captured));

            await TryDecode(report, "auto decoder, native format", captured, false, false);
            await TryDecode(report, "auto decoder, Gray8", captured, true, false);
            await TryDecode(report, "jpeg decoder, Gray8", captured, true, true);
        }

        private static string FirstBytes(IBuffer buffer)
        {
            using (DataReader reader = DataReader.FromBuffer(buffer))
            {
                int count = (int)Math.Min(4, buffer.Length);
                var bytes = new byte[count];
                reader.ReadBytes(bytes);
                var text = new StringBuilder();
                foreach (byte value in bytes)
                    text.Append(value.ToString("x2") + " ");
                return text.ToString().Trim();
            }
        }

        private static async Task TryDecode(StringBuilder report, string label, IBuffer buffer, bool gray8, bool forceJpeg)
        {
            try
            {
                using (var stream = new InMemoryRandomAccessStream())
                {
                    using (var writer = new DataWriter(stream))
                    {
                        writer.WriteBuffer(buffer);
                        await writer.StoreAsync();
                        await writer.FlushAsync();
                        writer.DetachStream();
                    }

                    stream.Seek(0);
                    BitmapDecoder decoder = forceJpeg
                        ? await BitmapDecoder.CreateAsync(BitmapDecoder.JpegDecoderId, stream)
                        : await BitmapDecoder.CreateAsync(stream);

                    SoftwareBitmap bitmap = gray8
                        ? await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Gray8, BitmapAlphaMode.Ignore)
                        : await decoder.GetSoftwareBitmapAsync();

                    report.AppendLine("    " + label + " -> ok " +
                        bitmap.PixelWidth + "x" + bitmap.PixelHeight + " " + bitmap.BitmapPixelFormat);
                    bitmap.Dispose();
                }
            }
            catch (Exception error)
            {
                report.AppendLine("    " + label + " -> 0x" + error.HResult.ToString("x8") + " " + error.Message.Split('\r')[0]);
            }
        }

        private static string DescribeFormats(MediaFrameSource source)
        {
            var seen = new System.Collections.Generic.List<string>();
            foreach (MediaFrameFormat format in source.SupportedFormats)
            {
                if (format.Subtype == null)
                    continue;
                string subtype = format.Subtype.ToUpperInvariant();
                if (!seen.Contains(subtype))
                    seen.Add(subtype);
            }
            return seen.Count == 0 ? "(none)" : string.Join(", ", seen.ToArray());
        }
#else
        public static string Describe(string cameraId)
        {
            return "frame capture unavailable in this build";
        }
#endif
    }
}
