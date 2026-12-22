using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace NexusPanel
{
    public static class CpuSensorSetup
    {
        public const string LibraryUrl = "https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/download/v0.9.6/LibreHardwareMonitor.zip";
        public const string DriverUrl = "https://github.com/namazso/PawnIO.Setup/releases/latest/download/PawnIO_setup.exe";
        sealed class DownloadClient : WebClient
        {
            protected override WebRequest GetWebRequest(Uri address)
            { var request = base.GetWebRequest(address); request.Timeout = 45000; var http = request as HttpWebRequest; if (http != null) http.ReadWriteTimeout = 45000; return request; }
        }
        public static bool DriverInstalled
        {
            get { try { using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO")) return key != null; } catch { return false; } }
        }
        static void Download(string url, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".partial";
            using (var client = new DownloadClient())
            {
                client.Headers[HttpRequestHeader.UserAgent] = "NexusPanel/1.0.8";
                client.DownloadFile(url, temporary);
            }
            if (!File.Exists(temporary) || new FileInfo(temporary).Length == 0) throw new IOException("O download não foi concluído.");
            if (File.Exists(path)) File.Delete(path);
            File.Move(temporary, path);
        }
        public static void ExtractPackage(string archive, string destination)
        {
            string root = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            Directory.CreateDirectory(root);
            using (var zip = ZipFile.OpenRead(archive))
            {
                if (zip.Entries.Count > 4096 || zip.Entries.Sum(e => e.Length) > 268435456) throw new InvalidDataException("Pacote de sensores maior que o esperado.");
                foreach (var entry in zip.Entries)
                {
                    string target = Path.GetFullPath(Path.Combine(root, entry.FullName));
                    if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Caminho inválido no pacote de sensores.");
                    if (string.IsNullOrEmpty(entry.Name)) { Directory.CreateDirectory(target); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    entry.ExtractToFile(target, false);
                }
            }
        }
        public static void Prepare(Action<string> progress)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "sensores");
            string downloads = Path.Combine(root, "downloads"); Directory.CreateDirectory(downloads);
            if (CpuTemperatureReader.FindLibrary() == null)
            {
                progress("Baixando o componente oficial de leitura da CPU…");
                string archive = Path.Combine(downloads, "LibreHardwareMonitor-0.9.6.zip"); Download(LibraryUrl, archive);
                string stage = Path.Combine(root, "preparacao-" + Guid.NewGuid().ToString("N"));
                progress("Preparando a leitura direta da CPU…"); ExtractPackage(archive, stage);
                string library = Directory.GetFiles(stage, "LibreHardwareMonitorLib.dll", SearchOption.AllDirectories).Where(p => !CpuTemperatureReader.IsModernDotNetPath(p)).OrderByDescending(p => p.IndexOf("net48", StringComparison.OrdinalIgnoreCase) >= 0 || p.IndexOf("net472", StringComparison.OrdinalIgnoreCase) >= 0).FirstOrDefault();
                if (library == null || AssemblyName.GetAssemblyName(library).Version < new Version(0, 9, 6, 0)) throw new InvalidDataException("O pacote não contém a biblioteca oficial na versão esperada.");
                string target = Path.Combine(root, "lhm-0.9.6");
                if (Directory.Exists(target)) throw new IOException("Já existe uma pasta de sensores incompleta. Renomeie sensores/lhm-0.9.6 e tente novamente.");
                Directory.Move(stage, target);
            }
            if (!DriverInstalled)
            {
                progress("Baixando o instalador oficial do driver PawnIO…");
                string installer = Path.Combine(downloads, "PawnIO_setup.exe"); Download(DriverUrl, installer);
                if (!SignatureValid(installer)) throw new InvalidDataException("A assinatura digital do instalador não pôde ser validada. A instalação foi interrompida.");
                progress("Conclua o instalador PawnIO e a autorização do Windows.");
                using (var process = Process.Start(new ProcessStartInfo(installer) { UseShellExecute = true, Verb = "runas" }))
                { if (process == null) throw new IOException("Não foi possível iniciar o instalador."); process.WaitForExit(); if (process.ExitCode != 0 && process.ExitCode != 3010) throw new IOException("O instalador não foi concluído. Código " + process.ExitCode + "."); }
                if (!DriverInstalled) throw new IOException("O driver não está instalado. Conclua a instalação do PawnIO e tente novamente.");
            }
            progress("Componentes prontos. Reiniciando a leitura da CPU…");
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct TrustFile
        { public uint Size; [MarshalAs(UnmanagedType.LPWStr)] public string Path; public IntPtr File, Subject; }
        [StructLayout(LayoutKind.Sequential)] struct TrustData
        { public uint Size; public IntPtr Policy, Sip; public uint Ui, Revocation, Union; public IntPtr File; public uint State; public IntPtr StateData, Url; public uint Flags, Context; }
        [DllImport("wintrust.dll", ExactSpelling = true, CharSet = CharSet.Unicode)] static extern uint WinVerifyTrust(IntPtr window, [In] ref Guid action, [In, Out] ref TrustData data);
        public static bool SignatureValid(string path)
        {
            var file = new TrustFile { Size = (uint)Marshal.SizeOf(typeof(TrustFile)), Path = Path.GetFullPath(path) };
            IntPtr pointer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(TrustFile))); Marshal.StructureToPtr(file, pointer, false);
            var data = new TrustData { Size = (uint)Marshal.SizeOf(typeof(TrustData)), Ui = 2, Revocation = 1, Union = 1, File = pointer, State = 1, Flags = 0x80 };
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            try { return WinVerifyTrust(new IntPtr(-1), ref action, ref data) == 0; }
            finally { data.State = 2; WinVerifyTrust(new IntPtr(-1), ref action, ref data); Marshal.DestroyStructure(pointer, typeof(TrustFile)); Marshal.FreeHGlobal(pointer); }
        }
    }
}
