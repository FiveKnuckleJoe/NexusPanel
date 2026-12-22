using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;

namespace NexusPanel
{
    public static class AppIdentity
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SetCurrentProcessExplicitAppUserModelID(string id);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, uint msg, IntPtr wparam, IntPtr lparam);
        public static void Initialize()
        { try { SetCurrentProcessExplicitAppUserModelID("NexusPanel.Desktop"); } catch { } }
        public static Icon LoadIcon(int size)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("NexusPanel.Icon"))
            {
                if (stream == null) throw new InvalidOperationException("O ícone do Nexus não foi incluído no executável.");
                using (var icon = new Icon(stream, new Size(size, size))) return (Icon)icon.Clone();
            }
        }
        public static void SetWindowIcons(IntPtr window, Icon small, Icon large)
        {
            SendMessage(window, 0x80, IntPtr.Zero, small.Handle);
            SendMessage(window, 0x80, new IntPtr(1), large.Handle);
        }
    }
}
