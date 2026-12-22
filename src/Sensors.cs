using System;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace NexusPanel
{
    public sealed class SensorService : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct MemoryStatus
        { public uint Length, Load; public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirtual, AvailVirtual, AvailExtended; }
        [StructLayout(LayoutKind.Sequential)] struct PowerInfo
        { public uint Number, MaxMhz, CurrentMhz, MhzLimit, MaxIdle, CurrentIdle; }
        [StructLayout(LayoutKind.Sequential)] struct Utilization { public uint Gpu, Memory; }
        [StructLayout(LayoutKind.Sequential)] struct GpuMemory { public ulong Total, Free, Used; }
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)] static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
        [DllImport("powrprof.dll")] static extern uint CallNtPowerInformation(int level, IntPtr input, uint inputSize, [Out] PowerInfo[] output, uint outputSize);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlInit_v2();
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlShutdown();
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out Utilization utilization);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetTemperature(IntPtr device, uint sensor, out uint value);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetClockInfo(IntPtr device, uint clock, out uint value);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out GpuMemory memory);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryEx(string file, IntPtr reserved, uint flags);
        readonly object gate = new object();
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        Snapshot current = new Snapshot();
        Thread worker, temperatureWorker;
        long previousIdle, previousKernel, previousUser;
        IntPtr gpu;
        bool nvmlReady;
        double cpuTemperature = double.NaN;
        volatile bool temperatureReloadRequested;
        public volatile string TemperatureStatus = "Preparando leitura da temperatura da CPU…";
        public void ReloadTemperature() { temperatureReloadRequested = true; }
        public Snapshot Read() { lock (gate) return current.Copy(); }
        public SensorService()
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                    current.CpuName = Convert.ToString(k.GetValue("ProcessorNameString", "Processador")).Trim();
            } catch { }
            GetSystemTimes(out previousIdle, out previousKernel, out previousUser);
            try
            {
                // Load only the NVIDIA driver copy from the system directory.
                LoadLibraryEx(System.IO.Path.Combine(Environment.SystemDirectory, "nvml.dll"), IntPtr.Zero, 0x800);
                nvmlReady = nvmlInit_v2() == 0;
                if (nvmlReady && nvmlDeviceGetHandleByIndex_v2(0, out gpu) == 0)
                {
                    var name = new StringBuilder(128);
                    if (nvmlDeviceGetName(gpu, name, 128) == 0) current.GpuName = name.ToString();
                }
                else gpu = IntPtr.Zero;
            }
            catch (Exception e) { Paths.WriteLog("NVML: " + e.Message); }
            worker = new Thread(Poll) { IsBackground = true, Name = "Nexus sensores" }; worker.Start();
            temperatureWorker = new Thread(PollTemperature) { IsBackground = true, Name = "Nexus temperatura" }; temperatureWorker.Start();
        }
        void Poll()
        {
            while (!stop.WaitOne(0))
            {
                try
                {
                    var s = Read();
                    long idle, kernel, user;
                    if (GetSystemTimes(out idle, out kernel, out user))
                    {
                        long total = (kernel - previousKernel) + (user - previousUser);
                        if (total > 0) s.Cpu = Math.Max(0, Math.Min(100, 100.0 * (total - (idle - previousIdle)) / total));
                        previousIdle = idle; previousKernel = kernel; previousUser = user;
                    }
                    var mem = new MemoryStatus { Length = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };
                    if (GlobalMemoryStatusEx(ref mem))
                    {
                        s.RamTotal = mem.TotalPhys / 1073741824.0; s.RamUsed = (mem.TotalPhys - mem.AvailPhys) / 1073741824.0;
                        s.Ram = 100.0 * s.RamUsed / s.RamTotal;
                    }
                    var powers = new PowerInfo[Environment.ProcessorCount];
                    if (CallNtPowerInformation(11, IntPtr.Zero, 0, powers, (uint)(powers.Length * Marshal.SizeOf(typeof(PowerInfo)))) == 0)
                        s.CpuGhz = powers.Average(p => (double)p.CurrentMhz) / 1000.0;
                    lock (gate) s.CpuTemp = cpuTemperature;
                    if (gpu != IntPtr.Zero)
                    {
                        Utilization util; uint v; GpuMemory gm;
                        s.Gpu = nvmlDeviceGetUtilizationRates(gpu, out util) == 0 ? util.Gpu : double.NaN;
                        s.GpuTemp = nvmlDeviceGetTemperature(gpu, 0, out v) == 0 ? v : double.NaN;
                        s.GpuMhz = nvmlDeviceGetClockInfo(gpu, 0, out v) == 0 ? v : double.NaN;
                        if (nvmlDeviceGetMemoryInfo(gpu, out gm) == 0) { s.VramUsed = gm.Used / 1073741824.0; s.VramTotal = gm.Total / 1073741824.0; }
                    }
                    s.Time = DateTime.Now;
                    lock (gate) current = s;
                }
                catch (Exception e) { Paths.WriteLog("Sensores: " + e.Message); }
                if (stop.WaitOne(1000)) break;
            }
        }
        void PollTemperature()
        {
            var reader = new CpuTemperatureReader();
            DateTime nextWmi = DateTime.MinValue;
            double wmiValue = double.NaN;
            string lastStatus = null;
            try
            {
                while (!stop.WaitOne(0))
                {
                    if (temperatureReloadRequested) { temperatureReloadRequested = false; reader.Dispose(); reader = new CpuTemperatureReader(); nextWmi = DateTime.MinValue; wmiValue = double.NaN; }
                    double found = reader.Read();
                    string source = reader.Status;
                    if (double.IsNaN(found) && DateTime.UtcNow >= nextWmi)
                    {
                        wmiValue = ReadWmiTemperature(); nextWmi = DateTime.UtcNow.AddSeconds(10);
                    }
                    if (double.IsNaN(found) && !double.IsNaN(wmiValue)) { found = wmiValue; source = "CPU via WMI do monitor de hardware."; }
                    lock (gate) cpuTemperature = found;
                    TemperatureStatus = source;
                    if (source != lastStatus) { Paths.WriteLog("Temperatura CPU: " + source); lastStatus = source; }
                    if (stop.WaitOne(1000)) break;
                }
            }
            finally { reader.Dispose(); }
        }
        static double ReadWmiTemperature()
        {
            foreach (string scope in new[] { @"root\LibreHardwareMonitor", @"root\OpenHardwareMonitor" })
                try
                {
                    var readings = new System.Collections.Generic.List<TemperatureReading>();
                    var options = new EnumerationOptions { Timeout = TimeSpan.FromSeconds(2), ReturnImmediately = false };
                    using (var search = new ManagementObjectSearcher(new ManagementScope(scope), new ObjectQuery("SELECT Name,Value,Identifier FROM Sensor WHERE SensorType='Temperature'"), options))
                    using (var rows = search.Get())
                        foreach (ManagementObject row in rows)
                            using (row)
                            {
                                string id = Convert.ToString(row["Identifier"]), name = Convert.ToString(row["Name"]);
                                bool cpu = id.IndexOf("cpu", StringComparison.OrdinalIgnoreCase) >= 0 || id.IndexOf("ryzen", StringComparison.OrdinalIgnoreCase) >= 0;
                                if (row["Value"] != null) readings.Add(new TemperatureReading { CpuHardware = cpu, Identifier = id, Name = name, Value = Convert.ToDouble(row["Value"]) });
                            }
                    var found = TemperatureSelector.Select(readings); if (found != null) return found.Value;
                }
                catch { }
            return double.NaN;
        }
        public void Dispose()
        {
            stop.Set();
            if (worker != null) worker.Join(2000);
            if (temperatureWorker != null) temperatureWorker.Join(500);
            if (nvmlReady) { try { nvmlShutdown(); } catch { } }
        }
    }
}
