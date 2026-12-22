using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NexusPanel
{
    // MediaPlayer uses the Windows media codecs; no internet service or external player.
    public sealed class MediaSource : IDisposable
    {
        System.Drawing.Image image;
        MediaPlayer video;
        int[] delays;
        int frames;
        DateTime started;
        string path;
        public string Status = "Animação integrada";
        public bool VideoReady;
        public bool VideoFailed;
        int videoLoops;
        public int LoopsCompleted
        {
            get
            {
                if (image != null && frames > 1 && delays != null)
                { long duration = 0; foreach (int d in delays) duration += d; return (int)((DateTime.UtcNow - started).TotalMilliseconds / Math.Max(1, duration)); }
                return videoLoops;
            }
        }
        public string Path { get { return path ?? ""; } }
        public bool Open(string file)
        {
            Dispose(); VideoFailed = false; VideoReady = false; videoLoops = 0; path = file; started = DateTime.UtcNow;
            if (string.IsNullOrEmpty(file)) { Status = "Animação integrada"; return true; }
            if (!File.Exists(file)) { Status = "Arquivo não encontrado. Usando animação integrada."; return false; }
            try
            {
                string ext = System.IO.Path.GetExtension(file).ToLowerInvariant();
                if (ext == ".gif" || ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp")
                {
                    image = System.Drawing.Image.FromFile(file);
                    if ((long)image.Width * image.Height > 32000000) throw new InvalidDataException("Use uma imagem com até 32 megapixels.");
                    if (ext == ".jpg" || ext == ".jpeg")
                    {
                        try {
                            int exif = BitConverter.ToUInt16(image.GetPropertyItem(0x0112).Value, 0);
                            var rotations = new[] { RotateFlipType.RotateNoneFlipNone, RotateFlipType.RotateNoneFlipNone, RotateFlipType.RotateNoneFlipX, RotateFlipType.Rotate180FlipNone, RotateFlipType.Rotate180FlipX, RotateFlipType.Rotate90FlipX, RotateFlipType.Rotate90FlipNone, RotateFlipType.Rotate270FlipX, RotateFlipType.Rotate270FlipNone };
                            if (exif >= 1 && exif <= 8) image.RotateFlip(rotations[exif]);
                        } catch (ArgumentException) { }
                    }
                    frames = Array.IndexOf(image.FrameDimensionsList, FrameDimension.Time.Guid) >= 0 ? image.GetFrameCount(FrameDimension.Time) : 1;
                    delays = new int[frames];
                    byte[] metadata = null;
                    try { metadata = image.GetPropertyItem(0x5100).Value; } catch { }
                    for (int i = 0; i < frames; i++) delays[i] = metadata != null && metadata.Length >= (i + 1) * 4 ? Math.Max(20, BitConverter.ToInt32(metadata, i * 4) * 10) : 100;
                    Status = frames > 1 ? "GIF em loop" : "Imagem de fundo"; return true;
                }
                var player = new MediaPlayer(); video = player; player.Volume = 0; player.ScrubbingEnabled = true;
                player.MediaOpened += delegate { if (!ReferenceEquals(video, player)) return; VideoReady = true; Status = "Vídeo em loop · sem áudio"; player.Play(); };
                player.MediaEnded += delegate { if (ReferenceEquals(video, player)) { videoLoops++; player.Position = TimeSpan.Zero; player.Play(); } };
                player.MediaFailed += (sender, e) =>
                { if (!ReferenceEquals(video, player)) return; VideoFailed = true; Status = "Codec indisponível. Tente MP4 com H.264 ou um GIF."; Paths.WriteLog("Vídeo: " + e.ErrorException.Message); };
                player.Open(new Uri(file, UriKind.Absolute)); player.Play(); Status = "Abrindo vídeo…"; return true;
            }
            catch (Exception e) { Status = "Não foi possível abrir: " + e.Message; Dispose(); return false; }
        }
        public Bitmap Frame(int width, int height)
        {
            if (image != null)
            {
                if (frames > 1)
                {
                    long total = 0; foreach (int d in delays) total += d;
                    long pos = (long)(DateTime.UtcNow - started).TotalMilliseconds % Math.Max(1, total);
                    int index = 0; while (index < frames - 1 && pos >= delays[index]) { pos -= delays[index]; index++; }
                    image.SelectActiveFrame(FrameDimension.Time, index);
                }
                var bitmap = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.Clear(System.Drawing.Color.Black);
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    double scale = Math.Min((double)width / image.Width, (double)height / image.Height);
                    float w = (float)(image.Width * scale), h = (float)(image.Height * scale);
                    g.DrawImage(image, (width - w) / 2, (height - h) / 2, w, h);
                }
                return bitmap;
            }
            if (video != null && VideoReady && !VideoFailed)
            {
                var visual = new DrawingVisual();
                double vw = Math.Max(1, video.NaturalVideoWidth), vh = Math.Max(1, video.NaturalVideoHeight);
                double scale = Math.Min(width / vw, height / vh), w = vw * scale, h = vh * scale;
                using (var dc = visual.RenderOpen()) dc.DrawVideo(video, new System.Windows.Rect((width - w) / 2, (height - h) / 2, w, h));
                var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); target.Render(visual);
                var result = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                var data = result.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                try { target.CopyPixels(new System.Windows.Int32Rect(0, 0, width, height), data.Scan0, Math.Abs(data.Stride) * height, data.Stride); }
                finally { result.UnlockBits(data); }
                return result;
            }
            return null;
        }
        public void Dispose()
        {
            if (image != null) { image.Dispose(); image = null; }
            if (video != null) { var old = video; video = null; old.Close(); }
            frames = 0; delays = null;
        }
    }
}
