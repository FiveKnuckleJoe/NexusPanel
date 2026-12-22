using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace NexusPanel
{
    public static class Diagnostics
    {
        public static int Run(string[] args)
        {
            string output = args.Length > 1 ? args[1] : Path.Combine(Paths.Home, "diagnostico.json");
            bool hardware = args.Contains("--usb");
            var result = new Dictionary<string, object>();
            var failures = new List<string>();
            Action<bool, string> check = delegate(bool ok, string message) { if (!ok) failures.Add(message); };
            try
            {
                using (var small = AppIdentity.LoadIcon(16))
                using (var large = AppIdentity.LoadIcon(48))
                using (var bitmap = large.ToBitmap())
                {
                    check(small.Width == 16 && large.Width == 48, "Ícones próprios em 16 e 48 pixels");
                    int cyanPixels = 0;
                    for (int y = 0; y < bitmap.Height; y++) for (int x = 0; x < bitmap.Width; x++)
                    { Color color = bitmap.GetPixel(x, y); if (color.G > color.R + 40 && color.B > color.R + 40) cyanPixels++; }
                    check(cyanPixels > 10, "Ícone Nexus carregado do recurso embutido");
                    result["embedded_icon_valid"] = cyanPixels > 10;
                }
                var temperatures = new List<TemperatureReading> {
                    new TemperatureReading { CpuHardware = false, Name = "GPU", Value = 99 },
                    new TemperatureReading { CpuHardware = true, Name = "CPU Package", Value = 67 },
                    new TemperatureReading { CpuHardware = true, Name = "CPU (Tctl/Tdie)", Value = 58.25 },
                    new TemperatureReading { CpuHardware = true, Name = "Core #1", Value = 72 },
                    new TemperatureReading { CpuHardware = true, Name = "CPU (Tctl/Tdie)", Value = double.NaN },
                    new TemperatureReading { CpuHardware = true, Name = "CPU (Tctl/Tdie)", Value = 255 } };
                check(TemperatureSelector.Select(temperatures).Value == 58.25, "Prioriza Tctl/Tdie do Ryzen e descarta GPU e leituras inválidas");
                check(TemperatureSelector.Select(new[] { new TemperatureReading { CpuHardware = false, Value = 45 }, new TemperatureReading { CpuHardware = true, Value = -1 } }) == null, "Sensor inválido não vira temperatura fictícia");
                check(TemperatureSelector.Select(new[] { new TemperatureReading { CpuHardware = true, Name = "Core #1", Value = 52 }, new TemperatureReading { CpuHardware = true, Name = "Core #2", Value = 64 } }).Value == 64, "Fallback usa o núcleo mais quente");
                result["cpu_temperature_selection_valid"] = true;
                using (var nativeIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
                using (var nativeBitmap = nativeIcon.ToBitmap())
                {
                    int nativeCyan = 0;
                    for (int y = 0; y < nativeBitmap.Height; y++) for (int x = 0; x < nativeBitmap.Width; x++)
                    { Color color = nativeBitmap.GetPixel(x, y); if (color.G > color.R + 40 && color.B > color.R + 40) nativeCyan++; }
                    result["windows_executable_icon_valid"] = nativeCyan > 5;
                    check(nativeCyan > 5, "Ícone nativo do executável reconhecido pelo Windows");
                }
                result["cpu_sensor_component_present"] = CpuTemperatureReader.FindLibrary() != null;
                result["pawnio_installed"] = CpuSensorSetup.DriverInstalled;
                result["running_as_administrator"] = CpuTemperatureReader.IsAdministrator;
                using (var b = new Bitmap(3, 1, PixelFormat.Format32bppArgb))
                {
                    b.SetPixel(0, 0, Color.Red); b.SetPixel(1, 0, Color.Lime); b.SetPixel(2, 0, Color.Blue);
                    check(Protocol.Rgb565(b).SequenceEqual(new byte[] { 0, 248, 224, 7, 31, 0 }), "RGB565 primárias");
                }
                check(Protocol.Command(197, 0, 0, 479, 319).SequenceEqual(new byte[] { 0, 0, 7, 125, 63, 197 }), "Comando do quadro 480x320");
                var orientation = Protocol.Orientation(2);
                check(orientation.Length == 16 && orientation[5] == 121 && orientation[6] == 102 && orientation[7] == 1 && orientation[8] == 224 && orientation[9] == 1 && orientation[10] == 64, "Orientação horizontal");
                var random = new Random(41); int width = 480, height = 320;
                var oldFrame = new byte[width * height * 2]; var changed = (byte[])oldFrame.Clone();
                for (int i = 0; i < 35; i++) changed[random.Next(changed.Length)] = (byte)random.Next(1, 256);
                var reconstructed = (byte[])oldFrame.Clone();
                var regions = Protocol.DirtyRegions(changed, oldFrame, width, height);
                foreach (var rect in regions)
                {
                    var data = Protocol.Crop(changed, width, rect);
                    for (int y = 0; y < rect.Height; y++) Buffer.BlockCopy(data, y * rect.Width * 2, reconstructed, ((rect.Y + y) * width + rect.X) * 2, rect.Width * 2);
                }
                check(changed.SequenceEqual(reconstructed), "Reconstrução sem perda das regiões alteradas");
                check(Protocol.DirtyRegions(changed, changed, width, height).Count == 0, "Quadro inalterado não gera tráfego");
                var allChanged = Enumerable.Repeat((byte)255, changed.Length).ToArray();
                check(Protocol.DirtyRegions(allChanged, oldFrame, width, height).Count == 1, "Quadro completo para vídeo");
                check(new Settings().Width == 480 && new Settings().Height == 320, "Resolução horizontal padrão");
                for (int example = 0; example < 40; example++)
                {
                    int w = example % 2 == 0 ? 320 : 480, h = example % 2 == 0 ? 480 : 320;
                    var before = new byte[w * h * 2]; random.NextBytes(before); var after = (byte[])before.Clone();
                    int rx = random.Next(w), ry = random.Next(h), rw = random.Next(1, w - rx + 1), rh = random.Next(1, h - ry + 1);
                    for (int y = ry; y < ry + rh; y++) for (int x = rx * 2; x < (rx + rw) * 2; x++) after[y * w * 2 + x] ^= 255;
                    var rebuilt = (byte[])before.Clone();
                    foreach (var rect in Protocol.DirtyRegions(after, before, w, h))
                    {
                        var cropped = Protocol.Crop(after, w, rect);
                        for (int y = 0; y < rect.Height; y++) Buffer.BlockCopy(cropped, y * rect.Width * 2, rebuilt, ((rect.Y + y) * w + rect.X) * 2, rect.Width * 2);
                    }
                    check(after.SequenceEqual(rebuilt), "Região aleatória " + example);
                }
                string configTest = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)), "settings-test.json");
                var custom = new Settings { Brightness = 72, Orientation = 3, Theme = "Circuitos", MediaPath = @"C:\vídeos\teste.mp4", Fps = 12 };
                custom.Save(configTest); var loaded = Settings.Load(configTest);
                check(loaded.Brightness == 72 && loaded.Orientation == 3 && loaded.Theme == "Circuitos" && loaded.MediaPath == custom.MediaPath && loaded.Fps == 12, "Persistência das preferências");
                custom.Brightness = 73; custom.Save(configTest);
                check(Settings.Load(configTest).Brightness == 73, "Substituição atômica das preferências");
                File.Delete(configTest); File.Delete(configTest + ".bak");
                using (var sensors = new SensorService())
                using (var renderer = new PanelRenderer())
                using (var display = new DisplayService())
                {
                    Thread.Sleep(1300); var snapshot = sensors.Read();
                    check(!double.IsNaN(snapshot.Cpu) && snapshot.Cpu >= 0 && snapshot.Cpu <= 100, "CPU real");
                    check(snapshot.RamTotal > 0 && snapshot.RamUsed > 0 && snapshot.Ram <= 100, "RAM real");
                    result["sensors"] = snapshot; result["devices"] = Devices.Find();
                    result["cpu_temperature_status"] = sensors.TemperatureStatus;
                    var settings = new Settings();
                    string previewPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)), "NexusPanel-preview.png");
                    using (var frame = renderer.Render(settings, snapshot, 3.7, null))
                    { check(frame.Width == 480 && frame.Height == 320, "Render horizontal"); frame.Save(previewPath, ImageFormat.Png); }
                    foreach (string theme in new[] { "Reator", "Matrix", "Circuitos" })
                    {
                        settings.Theme = theme;
                        using (var first = renderer.Render(settings, snapshot, 0, null))
                        using (var second = renderer.Render(settings, snapshot, 1.3, null))
                            check(!Protocol.Rgb565(first).SequenceEqual(Protocol.Rgb565(second)), "Animação " + theme);
                    }
                    settings.Theme = "Reator"; settings.Orientation = 0;
                    using (var portrait = renderer.Render(settings, snapshot, 1, null)) check(portrait.Width == 320 && portrait.Height == 480, "Render vertical");
                    settings.Orientation = 2;
                    long optimizedBytes = 0, baselineBytes = 0; byte[] previousMotion = null;
                    var renderTime = Stopwatch.StartNew();
                    for (int frameIndex = 0; frameIndex < 64; frameIndex++)
                    {
                        using (var frame = renderer.Render(settings, snapshot, frameIndex / 8.0, null))
                        {
                            var pixels = Protocol.Rgb565(frame);
                            if (previousMotion != null)
                            {
                                var motionRegions = Protocol.DirtyRegions(pixels, previousMotion, 480, 320);
                                optimizedBytes += motionRegions.Sum(r => (long)r.Width * r.Height * 2 + 6);
                                baselineBytes += pixels.Length + 6;
                            }
                            previousMotion = pixels;
                        }
                    }
                    result["render_ms_per_frame"] = renderTime.Elapsed.TotalMilliseconds / 64;
                    result["reactor_average_update_bytes"] = optimizedBytes / 63;
                    result["reactor_saving_vs_full_frame_percent"] = 100.0 * (1 - (double)optimizedBytes / baselineBytes);
                    check(optimizedBytes < baselineBytes * 0.4, "Atualização do reator reduz tráfego em mais de 60%");
                    string gif = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)), "validation.gif");
                    File.WriteAllBytes(gif, Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7"));
                    using (var media = new MediaSource())
                    {
                        check(media.Open(gif), "Abrir GIF");
                        using (var mf = media.Frame(480, 320)) check(mf != null && mf.Width == 480, "Decodificar GIF");
                        check(!media.Open(gif + ".missing"), "Arquivo ausente tem retorno explícito");
                    }
                    File.Delete(gif);
                    int mediaArg = Array.IndexOf(args, "--media");
                    if (mediaArg >= 0 && args.Length > mediaArg + 1)
                    {
                        using (var video = new MediaSource())
                        {
                            check(video.Open(Path.GetFullPath(args[mediaArg + 1])), "Abrir MP4");
                            var start = Stopwatch.StartNew(); byte[] firstVideo = null; bool moved = false, nonBlack = false; int decoded = 0;
                            while (start.Elapsed.TotalSeconds < 7)
                            {
                                Application.DoEvents(); Thread.Sleep(100);
                                using (var frame = video.Frame(480, 320))
                                {
                                    if (frame == null) continue;
                                    var pixels = Protocol.Rgb565(frame); decoded++;
                                    if (pixels.Any(p => p > 32)) nonBlack = true;
                                    if (firstVideo == null) firstVideo = pixels; else if (!pixels.SequenceEqual(firstVideo)) moved = true;
                                    if (decoded == 15) frame.Save(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)), "video-frame.png"), ImageFormat.Png);
                                }
                            }
                            result["video_status"] = video.Status; result["video_frames"] = decoded; result["video_animated"] = moved; result["media_loops_completed"] = video.LoopsCompleted;
                            check(decoded > 10 && nonBlack && moved, "MP4 decodificado, com cor e movimento");
                            check(video.LoopsCompleted >= 1, "Repetição automática da mídia");
                        }
                    }
                    if (hardware)
                    {
                        display.Enabled = true; var sw = Stopwatch.StartNew();
                        while (sw.Elapsed.TotalSeconds < 9)
                        {
                            using (var frame = renderer.Render(settings, sensors.Read(), sw.Elapsed.TotalSeconds, null)) display.Submit(Protocol.Rgb565(frame), settings);
                            Application.DoEvents(); Thread.Sleep(125);
                        }
                        result["usb_status"] = display.Status; result["usb_frames"] = display.FramesSent; result["usb_bytes"] = display.BytesSent; result["usb_fps"] = display.ActualFps;
                        check(display.Connected && display.FramesSent >= 10, "Transmissão USB de pelo menos 10 quadros");
                    }
                    result["preview"] = previewPath;
                }
            }
            catch (Exception e) { failures.Add(e.ToString()); }
            result["passed"] = failures.Count == 0; result["failures"] = failures; result["timestamp"] = DateTime.Now.ToString("o");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            File.WriteAllText(output, new JavaScriptSerializer().Serialize(result).Replace(":NaN", ":null").Replace(":Infinity", ":null").Replace(":-Infinity", ":null"));
            return failures.Count == 0 ? 0 : 1;
        }
    }
}
