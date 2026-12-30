using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace Gaffer.App
{
    /// <summary>
    /// Writes a multi-resolution .ico. System.Drawing can read icons but not author them, and a
    /// shortcut needs a real icon file, so the container is assembled by hand. Frames are stored as
    /// PNG, which Windows has accepted inside .ico since Vista.
    /// </summary>
    public static class IconFile
    {
        private static readonly int[] DefaultSizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };

        public static void WriteAppIcon(string path)
        {
            var frames = new List<Bitmap>();
            try
            {
                foreach (int size in DefaultSizes)
                    frames.Add(AppIconRenderer.RenderTile(size));

                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                Write(path, frames);
            }
            finally
            {
                foreach (Bitmap frame in frames)
                    frame.Dispose();
            }
        }

        private static void Write(string path, IList<Bitmap> frames)
        {
            var payloads = new List<byte[]>(frames.Count);
            foreach (Bitmap frame in frames)
            {
                using (var buffer = new MemoryStream())
                {
                    frame.Save(buffer, ImageFormat.Png);
                    payloads.Add(buffer.ToArray());
                }
            }

            using (FileStream file = File.Create(path))
            using (var writer = new BinaryWriter(file))
            {
                const int directorySize = 6;
                const int entrySize = 16;

                writer.Write((ushort)0);              // reserved
                writer.Write((ushort)1);              // type: icon
                writer.Write((ushort)frames.Count);

                int offset = directorySize + entrySize * frames.Count;
                for (int i = 0; i < frames.Count; i++)
                {
                    int dimension = frames[i].Width;
                    writer.Write((byte)(dimension >= 256 ? 0 : dimension));
                    writer.Write((byte)(dimension >= 256 ? 0 : dimension));
                    writer.Write((byte)0);            // palette entries
                    writer.Write((byte)0);            // reserved
                    writer.Write((ushort)1);          // colour planes
                    writer.Write((ushort)32);         // bits per pixel
                    writer.Write(payloads[i].Length);
                    writer.Write(offset);
                    offset += payloads[i].Length;
                }

                foreach (byte[] payload in payloads)
                    writer.Write(payload);
            }
        }
    }
}
