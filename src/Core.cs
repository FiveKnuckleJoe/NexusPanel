using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace NexusPanel
{
    public sealed class Settings
    {
        public int Version = 1;
        public string Port = "AUTO";
        public int Orientation = 2;
        public int Brightness = 65;
        public int Fps = 8;
        public string Theme = "Dia de sol";
        public string MediaPath = "";
        public bool ShowOverlay = true;
        public bool AutoConnect = true;
        public int MediaDim = 35;
        public int Width { get { return Orientation < 2 ? 320 : 480; } }
        public int Height { get { return Orientation < 2 ? 480 : 320; } }
        public Settings Copy() { return (Settings)MemberwiseClone(); }
        public void Validate()
        {
            Orientation = Math.Max(0, Math.Min(3, Orientation));
            Brightness = Math.Max(0, Math.Min(100, Brightness));
            Fps = Math.Max(2, Math.Min(15, Fps));
            MediaDim = Math.Max(0, Math.Min(85, MediaDim));
            if (Port == null) Port = "AUTO";
            if (Theme != "Dia de sol" && Theme != "Reator" && Theme != "Matrix" && Theme != "Circuitos") Theme = "Reator";
            if (MediaPath == null) MediaPath = "";
        }
        public static Settings Load(string path)
        {
            try { var s = new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(path)); s.Validate(); return s; }
            catch { return new Settings(); }
        }
        public void Save(string path)
        {
            Validate();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, path + ".bak"); else File.Move(tmp, path);
        }
    }

    public static class Paths
    {
        public static readonly string Home = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dados");
        public static readonly string Config = Path.Combine(Home, "config.json");
        public static readonly string Log = Path.Combine(Home, "nexus.log");
        static readonly object Gate = new object();
        public static void WriteLog(string message)
        {
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(Home);
                    if (File.Exists(Log) && new FileInfo(Log).Length > 1500000)
                    { if (File.Exists(Log + ".1")) File.Delete(Log + ".1"); File.Move(Log, Log + ".1"); }
                    File.AppendAllText(Log, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + message + Environment.NewLine);
                }
            }
            catch { }
        }
    }

    public sealed class Snapshot
    {
        public string CpuName = "Processador";
        public string GpuName = "GPU indisponível";
        public double Cpu = double.NaN, CpuGhz = double.NaN, CpuTemp = double.NaN;
        public double Gpu = double.NaN, GpuTemp = double.NaN, GpuMhz = double.NaN;
        public double VramUsed = double.NaN, VramTotal = double.NaN;
        public double Ram = double.NaN, RamUsed = double.NaN, RamTotal = double.NaN;
        public DateTime Time = DateTime.Now;
        public Snapshot Copy() { return (Snapshot)MemberwiseClone(); }
        public static string Number(double v, string format, string suffix)
        { return double.IsNaN(v) || double.IsInfinity(v) ? "--" : v.ToString(format, System.Globalization.CultureInfo.InvariantCulture) + suffix; }
    }
}
