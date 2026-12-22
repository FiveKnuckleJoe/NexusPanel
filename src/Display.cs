using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO.Ports;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace NexusPanel
{
    public static class Protocol
    {
        public static byte[] Command(byte op, int x, int y, int right, int bottom)
        {
            foreach (int n in new[] { x, y, right, bottom }) if (n < 0 || n > 1023) throw new ArgumentOutOfRangeException("coordinate");
            return new[] { (byte)(x >> 2), (byte)(((x & 3) << 6) | (y >> 4)), (byte)(((y & 15) << 4) | (right >> 6)), (byte)(((right & 63) << 2) | (bottom >> 8)), (byte)bottom, op };
        }
        public static byte[] Orientation(int orientation)
        {
            if (orientation < 0 || orientation > 3) throw new ArgumentOutOfRangeException("orientation");
            int w = orientation < 2 ? 320 : 480, h = orientation < 2 ? 480 : 320;
            var b = new byte[16]; b[5] = 121; b[6] = (byte)(100 + orientation);
            b[7] = (byte)(w >> 8); b[8] = (byte)w; b[9] = (byte)(h >> 8); b[10] = (byte)h; return b;
        }
        public static byte[] Rgb565(Bitmap bitmap)
        {
            var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
            var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var result = new byte[bitmap.Width * bitmap.Height * 2];
                var row = new byte[bitmap.Width * 4];
                int k = 0;
                for (int y = 0; y < bitmap.Height; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                    for (int x = 0; x < row.Length; x += 4)
                    { int value = ((row[x + 2] >> 3) << 11) | ((row[x + 1] >> 2) << 5) | (row[x] >> 3); result[k++] = (byte)value; result[k++] = (byte)(value >> 8); }
                }
                return result;
            }
            finally { bitmap.UnlockBits(data); }
        }
        public static List<Rectangle> DirtyRegions(byte[] frame, byte[] previous, int width, int height)
        {
            if (frame.Length != width * height * 2) throw new ArgumentException("Invalid frame size");
            if (previous == null || previous.Length != frame.Length) return new List<Rectangle> { new Rectangle(0, 0, width, height) };
            var regions = new List<Rectangle>();
            int changedPixels = 0;
            var lastRow = new Dictionary<string, int>();
            for (int y = 0; y < height; y += 16)
            {
                var thisRow = new Dictionary<string, int>();
                int start = -1, h = Math.Min(16, height - y);
                for (int x = 0; x < width; x += 16)
                {
                    int w = Math.Min(16, width - x); bool changed = false;
                    for (int row = y; row < y + h && !changed; row++)
                        for (int p = (row * width + x) * 2, end = p + w * 2; p < end; p++)
                            if (frame[p] != previous[p]) { changed = true; break; }
                    if (changed && start < 0) start = x;
                    if (start >= 0 && (!changed || x + w == width))
                    {
                        int endX = changed ? x + w : x;
                        string key = start + ":" + (endX - start); int earlier;
                        if (lastRow.TryGetValue(key, out earlier) && regions[earlier].Bottom == y)
                        { var rect = regions[earlier]; rect.Height += h; regions[earlier] = rect; thisRow[key] = earlier; }
                        else { thisRow[key] = regions.Count; regions.Add(new Rectangle(start, y, endX - start, h)); }
                        changedPixels += (endX - start) * h; start = -1;
                    }
                }
                lastRow = thisRow;
            }
            if (changedPixels > width * height * 0.85) return new List<Rectangle> { new Rectangle(0, 0, width, height) };
            return regions;
        }
        public static byte[] Crop(byte[] frame, int width, Rectangle rect)
        {
            var result = new byte[rect.Width * rect.Height * 2];
            for (int y = 0; y < rect.Height; y++) Buffer.BlockCopy(frame, ((rect.Y + y) * width + rect.X) * 2, result, y * rect.Width * 2, rect.Width * 2);
            return result;
        }
    }

    public static class Devices
    {
        public static string[] Find()
        {
            var found = new List<string>();
            var present = SerialPort.GetPortNames();
            try
            {
                using (var usb = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB\VID_1A86&PID_5722"))
                {
                    if (usb != null) foreach (string id in usb.GetSubKeyNames())
                        using (var parameters = usb.OpenSubKey(id + @"\Device Parameters"))
                        {
                            string port = parameters == null ? null : parameters.GetValue("PortName") as string;
                            if (port != null && present.Contains(port, StringComparer.OrdinalIgnoreCase) && !found.Contains(port)) found.Add(port);
                        }
                }
            }
            catch (Exception e) { Paths.WriteLog("Detecção: " + e.Message); }
            return found.ToArray();
        }
    }

    public sealed class DisplayService : IDisposable
    {
        sealed class Frame { public byte[] Data; public Settings Settings; }
        readonly object gate = new object();
        readonly AutoResetEvent ready = new AutoResetEvent(false);
        readonly Thread worker;
        Frame pending;
        SerialPort serial;
        volatile bool closing, enabled;
        string portName;
        int orientation = -1, brightness = -1;
        byte[] previous;
        public volatile string Status = "Prévia no computador";
        public volatile bool Connected;
        public long FramesSent, BytesSent;
        public double ActualFps;
        public string ActivePort { get { return portName ?? "--"; } }
        public bool Enabled { get { return enabled; } set { enabled = value; ready.Set(); } }
        public DisplayService() { worker = new Thread(Run) { IsBackground = true, Name = "Nexus USB" }; worker.Start(); }
        public void Submit(byte[] pixels, Settings settings)
        {
            lock (gate) pending = new Frame { Data = pixels, Settings = settings.Copy() };
            ready.Set();
        }
        void Write(byte[] bytes)
        {
            for (int at = 0; at < bytes.Length; at += 3840)
            { int count = Math.Min(3840, bytes.Length - at); serial.Write(bytes, at, count); Interlocked.Add(ref BytesSent, count); }
        }
        void ClosePort()
        {
            Connected = false; previous = null; orientation = -1; brightness = -1;
            if (serial != null) { try { serial.Dispose(); } catch { } serial = null; }
            portName = null;
        }
        public static string FriendlyError(Exception e)
        {
            if (e is UnauthorizedAccessException) return "Acesso à porta negado. Feche o UsbMonitor ou outro painel.";
            if (e is TimeoutException) return "A tela não respondeu a tempo; reconectando.";
            return "Falha USB: " + e.Message;
        }
        void Run()
        {
            DateTime retry = DateTime.MinValue, rateStart = DateTime.UtcNow; long rateFrames = 0;
            while (!closing)
            {
                ready.WaitOne(250);
                if (closing) break;
                if (!enabled) { ClosePort(); Status = "Prévia no computador"; continue; }
                Frame frame; lock (gate) { frame = pending; pending = null; }
                if (frame == null) continue;
                try
                {
                    string wanted = frame.Settings.Port;
                    if (wanted == "AUTO") wanted = Devices.Find().FirstOrDefault();
                    if (string.IsNullOrEmpty(wanted)) { ClosePort(); Status = "TURZX não encontrada. Aguardando conexão USB…"; continue; }
                    if (serial == null || !serial.IsOpen || portName != wanted)
                    {
                        if (DateTime.UtcNow < retry) continue;
                        ClosePort(); Status = "Conectando a " + wanted + "…";
                        serial = new SerialPort(wanted, 115200, Parity.None, 8, StopBits.One);
                        serial.Handshake = Handshake.RequestToSend;
                        serial.DtrEnable = false; serial.ReadTimeout = 350; serial.WriteTimeout = 1500;
                        serial.WriteBufferSize = 32768; serial.Open(); portName = wanted;
                        Thread.Sleep(150); serial.DiscardInBuffer();
                        Write(Protocol.Command(109, 0, 0, 0, 0));
                        Paths.WriteLog("USB conectada: " + wanted);
                        rateStart = DateTime.UtcNow; rateFrames = 0;
                    }
                    if (orientation != frame.Settings.Orientation)
                    { Write(Protocol.Orientation(frame.Settings.Orientation)); orientation = frame.Settings.Orientation; previous = null; Thread.Sleep(50); }
                    if (brightness != frame.Settings.Brightness)
                    { Write(Protocol.Command(110, (int)(255 - frame.Settings.Brightness * 2.55), 0, 0, 0)); brightness = frame.Settings.Brightness; }
                    // Compatibility mode: send complete frames, avoiding partial-window artifacts.
                    int width = frame.Settings.Width, height = frame.Settings.Height;
                    if (frame.Data.Length != width * height * 2) throw new ArgumentException("Invalid frame size");
                    if (previous == null || !frame.Data.SequenceEqual(previous))
                    {
                        Write(Protocol.Command(197, 0, 0, width - 1, height - 1));
                        int chunk = width * 8;
                        for (int at = 0; at < frame.Data.Length; at += chunk)
                        {
                            int count = Math.Min(chunk, frame.Data.Length - at);
                            serial.Write(frame.Data, at, count);
                            Interlocked.Add(ref BytesSent, count);
                        }
                    }
                    previous = frame.Data; Connected = true;
                    Interlocked.Increment(ref FramesSent); rateFrames++;
                    double elapsed = (DateTime.UtcNow - rateStart).TotalSeconds;
                    if (elapsed >= 2) { ActualFps = rateFrames / elapsed; rateFrames = 0; rateStart = DateTime.UtcNow; }
                    Status = "TURZX 3,5″ conectada · " + wanted;
                }
                catch (Exception e)
                { ClosePort(); Status = FriendlyError(e); Paths.WriteLog(Status); retry = DateTime.UtcNow.AddSeconds(3); }
            }
            ClosePort();
        }
        public void Dispose()
        {
            closing = true; ready.Set();
            worker.Join(2500);
        }
    }
}
