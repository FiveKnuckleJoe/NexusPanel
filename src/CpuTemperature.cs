using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;

namespace NexusPanel
{
    public sealed class TemperatureReading
    {
        public string Name, Identifier;
        public double Value;
        public bool CpuHardware;
    }
    public static class TemperatureSelector
    {
        public static TemperatureReading Select(IEnumerable<TemperatureReading> readings)
        {
            return readings.Where(r => r != null && r.CpuHardware && !double.IsNaN(r.Value) && !double.IsInfinity(r.Value) && r.Value > 0 && r.Value <= 140)
                .OrderByDescending(r => Rank(r.Name)).ThenByDescending(r => r.Value).FirstOrDefault();
        }
        static int Rank(string name)
        {
            name = (name ?? "").ToLowerInvariant();
            if (name.Contains("tctl/tdie") || name.Contains("tctl") || name.Contains("tdie")) return 100;
            if (name.Contains("package")) return 90;
            if (name.Contains("die") && name.Contains("average")) return 80;
            if (name.Contains("core max")) return 70;
            if (name.Contains("core")) return 50;
            return 10;
        }
    }
    public sealed class CpuTemperatureReader : IDisposable
    {
        object computer;
        Type computerType;
        string assemblyFolder;
        ResolveEventHandler resolver;
        public string Status = "Clique em Ativar temperatura da CPU para preparar a leitura direta.";
        public string LibraryPath { get; private set; }
        public static bool IsAdministrator
        {
            get
            {
                try { using (var identity = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator); }
                catch { return false; }
            }
        }
        public static string FindLibrary()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] roots = { Path.Combine(baseDir, "sensores", "lhm-0.9.6"), Path.Combine(baseDir, "sensores"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "LibreHardwareMonitor"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "FanControl") };
            foreach (string root in roots)
            {
                if (!Directory.Exists(root)) continue;
                try
                {
                    foreach (string path in Directory.GetFiles(root, "LibreHardwareMonitorLib.dll", SearchOption.AllDirectories).OrderByDescending(p => p.IndexOf("net48", StringComparison.OrdinalIgnoreCase) >= 0 || p.IndexOf("net472", StringComparison.OrdinalIgnoreCase) >= 0).ThenBy(p => p.Length))
                        try { if (AssemblyName.GetAssemblyName(path).Version >= new Version(0, 9, 6, 0) && !IsModernDotNetPath(path)) return path; } catch { }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return null;
        }
        internal static bool IsModernDotNetPath(string path)
        {
            return path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(part => System.Text.RegularExpressions.Regex.IsMatch(part, @"^net(?:coreapp|[5-9]\.|1[0-9]\.)", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
        }
        DateTime nextOpenAttempt = DateTime.MinValue;
        public bool Open()
        {
            if (computer != null) return true;
            if (DateTime.UtcNow < nextOpenAttempt) return false;
            nextOpenAttempt = DateTime.UtcNow.AddSeconds(10);
            LibraryPath = FindLibrary();
            if (LibraryPath == null) { Status = "Clique em Ativar temperatura da CPU para preparar os sensores."; return false; }
            try
            {
                assemblyFolder = Path.GetDirectoryName(LibraryPath);
                resolver = delegate(object sender, ResolveEventArgs e)
                {
                    string file = new AssemblyName(e.Name).Name + ".dll";
                    string candidate = Path.Combine(assemblyFolder, file);
                    return File.Exists(candidate) ? Assembly.LoadFrom(candidate) : null;
                };
                AppDomain.CurrentDomain.AssemblyResolve += resolver;
                Assembly assembly = Assembly.LoadFrom(LibraryPath);
                computerType = assembly.GetType("LibreHardwareMonitor.Hardware.Computer", true);
                computer = Activator.CreateInstance(computerType);
                computerType.GetProperty("IsCpuEnabled").SetValue(computer, true, null);
                foreach (string property in new[] { "IsGpuEnabled", "IsMemoryEnabled", "IsMotherboardEnabled", "IsControllerEnabled", "IsNetworkEnabled", "IsStorageEnabled", "IsPowerMonitorEnabled", "IsBatteryEnabled" })
                { var info = computerType.GetProperty(property); if (info != null && info.CanWrite) info.SetValue(computer, false, null); }
                computerType.GetMethod("Open", Type.EmptyTypes).Invoke(computer, null);
                Status = "Leitura direta da CPU inicializada."; return true;
            }
            catch (Exception e) { Status = "Não foi possível abrir os sensores: " + RootMessage(e); Paths.WriteLog(Status + " | " + LibraryPath); Dispose(); return false; }
        }
        static string RootMessage(Exception e) { while (e.InnerException != null) e = e.InnerException; return e.Message; }
        static object Property(object value, string name)
        { var p = value.GetType().GetProperty(name); return p == null ? null : p.GetValue(value, null); }
        static void Gather(object hardware, bool parentCpu, List<TemperatureReading> readings, int depth)
        {
            if (hardware == null || depth > 8) return;
            bool cpu = parentCpu || string.Equals(Convert.ToString(Property(hardware, "HardwareType")), "Cpu", StringComparison.OrdinalIgnoreCase);
            var update = hardware.GetType().GetMethod("Update", Type.EmptyTypes); if (update != null) update.Invoke(hardware, null);
            var sensors = Property(hardware, "Sensors") as IEnumerable;
            if (sensors != null) foreach (object sensor in sensors)
            {
                if (!string.Equals(Convert.ToString(Property(sensor, "SensorType")), "Temperature", StringComparison.OrdinalIgnoreCase)) continue;
                object value = Property(sensor, "Value"); if (value == null) continue;
                readings.Add(new TemperatureReading { CpuHardware = cpu, Name = Convert.ToString(Property(sensor, "Name")), Identifier = Convert.ToString(Property(sensor, "Identifier")), Value = Convert.ToDouble(value) });
            }
            var children = Property(hardware, "SubHardware") as IEnumerable;
            if (children != null) foreach (object child in children) Gather(child, cpu, readings, depth + 1);
        }
        public double Read()
        {
            if (!Open()) return double.NaN;
            try
            {
                var readings = new List<TemperatureReading>();
                foreach (object hardware in (IEnumerable)computerType.GetProperty("Hardware").GetValue(computer, null)) Gather(hardware, false, readings, 0);
                var found = TemperatureSelector.Select(readings);
                if (found != null) { Status = "CPU: " + found.Name + " · leitura direta"; return found.Value; }
                Status = IsAdministrator ? "Sensor da CPU indisponível. Use Ativar temperatura da CPU para conferir o driver PawnIO." : "Sensor restrito. Use Ativar temperatura da CPU para reabrir com permissão de administrador.";
            }
            catch (Exception e) { Status = "Falha na leitura da CPU: " + RootMessage(e); }
            return double.NaN;
        }
        public void Dispose()
        {
            if (computer != null) { try { computerType.GetMethod("Close", Type.EmptyTypes).Invoke(computer, null); } catch { } computer = null; }
            if (resolver != null) { AppDomain.CurrentDomain.AssemblyResolve -= resolver; resolver = null; }
        }
    }
}
