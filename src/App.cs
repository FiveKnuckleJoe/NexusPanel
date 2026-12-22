using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("NexusPanel")]
[assembly: System.Reflection.AssemblyDescription("Painel animado de hardware para TURZX 3,5 polegadas")]
[assembly: System.Reflection.AssemblyCompany("FiveKnuckleJoe")]
[assembly: System.Reflection.AssemblyProduct("NexusPanel")]
[assembly: System.Reflection.AssemblyVersion("1.0.8.0")]

namespace NexusPanel
{
    public sealed class PreviewControl : Control
    {
        Bitmap frame;
        public PreviewControl() { DoubleBuffered = true; BackColor = Color.FromArgb(5, 11, 20); }
        public void SetFrame(Bitmap value) { var old = frame; frame = value; if (old != null) old.Dispose(); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (frame == null) return;
            float scale = Math.Min((Width - 52f) / frame.Width, (Height - 70f) / frame.Height);
            int w = (int)(frame.Width * scale), h = (int)(frame.Height * scale), x = (Width - w) / 2, y = (Height - h) / 2 - 8;
            using (var shadow = new SolidBrush(Color.FromArgb(1, 4, 8))) e.Graphics.FillRectangle(shadow, x - 9, y - 9, w + 18, h + 18);
            using (var border = new Pen(Color.FromArgb(37, 77, 94))) e.Graphics.DrawRectangle(border, x - 2, y - 2, w + 3, h + 3);
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.DrawImage(frame, x, y, w, h);
        }
        protected override void Dispose(bool disposing) { if (disposing && frame != null) frame.Dispose(); base.Dispose(disposing); }
    }
    public sealed class MainForm : Form
    {
        readonly Settings settings;
        readonly SensorService sensors;
        readonly DisplayService display;
        readonly PanelRenderer renderer = new PanelRenderer();
        readonly MediaSource media = new MediaSource();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly System.Windows.Forms.Timer renderTimer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer saveTimer = new System.Windows.Forms.Timer();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly Icon smallIcon, largeIcon;
        readonly PreviewControl preview = new PreviewControl();
        ComboBox themeBox, orientationBox, portBox;
        TrackBar brightness, dim;
        NumericUpDown fps;
        CheckBox overlay, startWindows;
        Label status, rate, mediaLabel, sensorLabel, brightValue;
        Button connect, activateCpu;
        Label cpuStatus;
        bool settingUpCpu;
        volatile string cpuSetupProgress;
        bool initializing = true, exiting;
        readonly Color foreground = Color.FromArgb(227, 238, 247);
        readonly Color muted = Color.FromArgb(136, 158, 179);
        readonly Color surface = Color.FromArgb(12, 22, 36);
        public MainForm(bool hidden)
        {
            settings = Settings.Load(Paths.Config); sensors = new SensorService(); display = new DisplayService();
            Text = "Nexus Panel"; ClientSize = new Size(1170, 790); MinimumSize = new Size(1030, 750);
            BackColor = Color.FromArgb(5, 11, 20); ForeColor = foreground;
            Font = new Font("Segoe UI", 10); AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            smallIcon = AppIdentity.LoadIcon(16); largeIcon = AppIdentity.LoadIcon(48); Icon = largeIcon;
            ShowIcon = true; ShowInTaskbar = true;
            BuildUi();
            var menu = new ContextMenuStrip(); menu.Items.Add("Abrir Nexus Panel", null, delegate { Restore(); });
            menu.Items.Add("Conectar / pausar tela", null, delegate { ToggleConnection(); });
            menu.Items.Add("Sair", null, delegate { exiting = true; Close(); });
            tray.Icon = smallIcon; tray.Text = "Nexus Panel"; tray.ContextMenuStrip = menu; tray.Visible = true;
            tray.DoubleClick += delegate { Restore(); };
            renderTimer.Interval = Math.Max(66, 1000 / settings.Fps); renderTimer.Tick += Tick;
            saveTimer.Interval = 750; saveTimer.Tick += delegate { saveTimer.Stop(); SaveSettings(); };
            initializing = false;
            display.Enabled = settings.AutoConnect;
            media.Open(settings.MediaPath);
            renderTimer.Start();
            Shown += delegate { if (hidden) { Hide(); } };
            Resize += delegate { if (WindowState == FormWindowState.Minimized) Hide(); };
            Microsoft.Win32.SystemEvents.PowerModeChanged += OnPower;
            FormClosed += delegate { smallIcon.Dispose(); largeIcon.Dispose(); };
        }
        protected override void OnHandleCreated(EventArgs e)
        { base.OnHandleCreated(e); if (smallIcon != null && largeIcon != null) AppIdentity.SetWindowIcons(Handle, smallIcon, largeIcon); }
        Label LabelAt(Control parent, string text, int x, int y, int w, float size, Color color, bool bold)
        {
            var l = new Label { Text = text, Location = new Point(x, y), Size = new Size(w, (int)(size * 2 + 8)), ForeColor = color, BackColor = Color.Transparent, Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular), AutoEllipsis = true };
            parent.Controls.Add(l); return l;
        }
        Button ButtonAt(Control parent, string text, int x, int y, int w, int h, bool primary)
        {
            var b = new Button { Text = text, Location = new Point(x, y), Size = new Size(w, h), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
                BackColor = primary ? Color.FromArgb(32, 209, 224) : Color.FromArgb(23, 40, 59), ForeColor = primary ? Color.FromArgb(4, 24, 32) : foreground,
                Font = new Font("Segoe UI", 10, FontStyle.Bold), UseVisualStyleBackColor = false };
            b.FlatAppearance.BorderSize = 0; parent.Controls.Add(b); return b;
        }
        ComboBox ComboAt(Control parent, int x, int y, int w, string[] items)
        {
            var c = new ComboBox { Location = new Point(x, y), Width = w, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(23, 40, 59), ForeColor = foreground };
            c.Items.AddRange(items); parent.Controls.Add(c); return c;
        }
        void BuildUi()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(26, 22, 26, 16), ColumnCount = 2, RowCount = 3, BackColor = BackColor };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 328));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 74)); root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 39)); Controls.Add(root);
            var header = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            root.Controls.Add(header, 0, 0); root.SetColumnSpan(header, 2);
            LabelAt(header, "NEXUS PANEL", 0, 0, 430, 23, foreground, true);
            LabelAt(header, "PAINEL DE HARDWARE  /  TURZX 3,5″", 2, 42, 500, 8, muted, true);
            var version = LabelAt(header, "v1.0.8  ·  LOCAL", 865, 13, 210, 9, PanelRenderer.Cyan, true); version.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            var left = new Panel { Dock = DockStyle.Fill, BackColor = surface, Margin = new Padding(0, 0, 18, 0), Padding = new Padding(1) };
            root.Controls.Add(left, 0, 1);
            var top = new Panel { Dock = DockStyle.Top, Height = 55, BackColor = surface };
            LabelAt(top, "PRÉVIA AO VIVO", 20, 18, 220, 9, PanelRenderer.Cyan, true);
            var native = LabelAt(top, "480 × 320", 410, 18, 200, 9, muted, false); native.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 78, BackColor = surface };
            status = LabelAt(bottom, "Identificando tela…", 20, 12, 570, 10, foreground, true); status.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            rate = LabelAt(bottom, "", 20, 41, 570, 9, muted, false); rate.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            preview.Dock = DockStyle.Fill;
            left.Controls.Add(preview); left.Controls.Add(top); left.Controls.Add(bottom);
            var right = new Panel { Dock = DockStyle.Fill, BackColor = surface, Margin = Padding.Empty, AutoScroll = true };
            root.Controls.Add(right, 1, 1);
            LabelAt(right, "PERSONALIZAR", 20, 16, 285, 10, foreground, true);
            LabelAt(right, "Tema integrado", 20, 49, 285, 9, muted, false);
            themeBox = ComboAt(right, 20, 73, 285, new[] { "Dia de sol", "Reator", "Matrix", "Circuitos" }); themeBox.SelectedItem = settings.Theme;
            themeBox.SelectedIndexChanged += delegate { settings.Theme = Convert.ToString(themeBox.SelectedItem); Changed(); };
            LabelAt(right, "Orientação", 20, 112, 285, 9, muted, false);
            orientationBox = ComboAt(right, 20, 136, 285, new[] { "Horizontal", "Horizontal invertida", "Vertical", "Vertical invertida" });
            orientationBox.SelectedIndex = settings.Orientation == 2 ? 0 : settings.Orientation == 3 ? 1 : settings.Orientation == 0 ? 2 : 3;
            orientationBox.SelectedIndexChanged += delegate { settings.Orientation = new[] { 2, 3, 0, 1 }[orientationBox.SelectedIndex]; native.Text = settings.Width + " × " + settings.Height; Changed(); };
            LabelAt(right, "Tela USB", 20, 175, 285, 9, muted, false);
            portBox = ComboAt(right, 20, 199, 223, new[] { "Automática (TURZX)" });
            Button refresh = ButtonAt(right, "↻", 252, 198, 53, 29, false); refresh.AccessibleName = "Atualizar portas USB";
            refresh.Click += delegate { RefreshPorts(); }; RefreshPorts();
            portBox.SelectedIndexChanged += delegate { settings.Port = portBox.SelectedIndex == 0 ? "AUTO" : Convert.ToString(portBox.SelectedItem); Changed(); };
            LabelAt(right, "Brilho da tela", 20, 241, 200, 9, muted, false);
            brightValue = LabelAt(right, settings.Brightness + "%", 253, 241, 53, 9, PanelRenderer.Cyan, true);
            brightness = new TrackBar { Minimum = 0, Maximum = 100, Value = settings.Brightness, TickStyle = TickStyle.None, Location = new Point(12, 266), Size = new Size(300, 32), SmallChange = 5, LargeChange = 10 };
            right.Controls.Add(brightness); brightness.ValueChanged += delegate { settings.Brightness = brightness.Value; brightValue.Text = settings.Brightness + "%"; Changed(); };
            LabelAt(right, "Fluidez desejada", 20, 308, 190, 9, muted, false);
            fps = new NumericUpDown { Minimum = 2, Maximum = 15, Value = settings.Fps, Location = new Point(225, 305), Size = new Size(80, 28), BackColor = Color.FromArgb(23, 40, 59), ForeColor = foreground, BorderStyle = BorderStyle.FixedSingle };
            right.Controls.Add(fps); fps.ValueChanged += delegate { settings.Fps = (int)fps.Value; renderTimer.Interval = 1000 / settings.Fps; Changed(); };
            var mediaButton = ButtonAt(right, "Escolher vídeo ou GIF…", 20, 350, 225, 36, false);
            mediaButton.Click += ChooseMedia;
            var clear = ButtonAt(right, "×", 254, 350, 51, 36, false); clear.AccessibleName = "Remover fundo personalizado";
            clear.Click += delegate { settings.MediaPath = ""; media.Open(""); Changed(); };
            mediaLabel = LabelAt(right, "Animação integrada", 20, 392, 285, 8, muted, false);
            overlay = new CheckBox { Text = "Mostrar CPU, GPU e RAM sobre o fundo", Checked = settings.ShowOverlay, Location = new Point(20, 423), Size = new Size(290, 28), ForeColor = foreground, Font = new Font("Segoe UI", 9) };
            right.Controls.Add(overlay); overlay.CheckedChanged += delegate { settings.ShowOverlay = overlay.Checked; Changed(); };
            LabelAt(right, "Escurecer fundo para facilitar a leitura", 20, 457, 285, 8, muted, false);
            dim = new TrackBar { Minimum = 0, Maximum = 85, Value = settings.MediaDim, TickStyle = TickStyle.None, Location = new Point(12, 480), Size = new Size(300, 30) };
            right.Controls.Add(dim); dim.ValueChanged += delegate { settings.MediaDim = dim.Value; Changed(); };
            startWindows = new CheckBox { Text = "Iniciar com o Windows", Checked = IsStartup(), Location = new Point(20, 520), Size = new Size(285, 26), ForeColor = foreground, Font = new Font("Segoe UI", 9) };
            right.Controls.Add(startWindows); startWindows.CheckedChanged += delegate { if (!initializing) SetStartup(startWindows.Checked); };
            activateCpu = ButtonAt(right, "Ativar temperatura da CPU", 20, 556, 285, 36, false); activateCpu.Click += ActivateCpu;
            cpuStatus = LabelAt(right, "Verificando sensor da CPU…", 20, 600, 285, 8, muted, false); cpuStatus.Height = 45;
            connect = ButtonAt(right, "Conectar à tela", 20, 653, 285, 42, true); connect.Click += delegate { ToggleConnection(); };
            var hide = ButtonAt(right, "Ocultar na bandeja", 20, 704, 285, 34, false); hide.Click += delegate { Hide(); };
            right.Controls.Add(new Panel { Location = new Point(0, 746), Size = new Size(1, 7) });
            sensorLabel = new Label { Dock = DockStyle.Fill, ForeColor = muted, Font = new Font("Segoe UI", 8), TextAlign = ContentAlignment.BottomLeft, AutoEllipsis = true };
            root.Controls.Add(sensorLabel, 0, 2); root.SetColumnSpan(sensorLabel, 2);
            var tip = new ToolTip { AutoPopDelay = 12000 };
            tip.SetToolTip(fps, "A velocidade efetiva depende do USB e da área animada. Os sensores são lidos uma vez por segundo.");
            tip.SetToolTip(startWindows, "Opcional. Cria uma entrada para este executável na inicialização do seu usuário.");
            tip.SetToolTip(mediaButton, "GIF, imagens e vídeos suportados pelos codecs do Windows. MP4 com H.264 é o formato recomendado.");
        }
        void RefreshPorts()
        {
            if (portBox == null) return;
            string selected = settings.Port;
            portBox.Items.Clear(); portBox.Items.Add("Automática (TURZX)");
            foreach (string p in Devices.Find()) portBox.Items.Add(p);
            portBox.SelectedIndex = selected == "AUTO" || !portBox.Items.Contains(selected) ? 0 : portBox.Items.IndexOf(selected);
        }
        void Changed() { if (initializing) return; saveTimer.Stop(); saveTimer.Start(); }
        void SaveSettings() { try { settings.Save(Paths.Config); } catch (Exception e) { Paths.WriteLog("Configuração: " + e.Message); } }
        void ToggleConnection() { display.Enabled = !display.Enabled; settings.AutoConnect = display.Enabled; Changed(); }
        void ChooseMedia(object sender, EventArgs e)
        {
            using (var dialog = new OpenFileDialog { Title = "Selecionar fundo em loop", Filter = "Vídeos e imagens|*.mp4;*.m4v;*.mov;*.wmv;*.avi;*.gif;*.png;*.jpg;*.jpeg;*.bmp|Todos os arquivos|*.*", CheckFileExists = true })
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    settings.MediaPath = dialog.FileName;
                    if (!media.Open(settings.MediaPath)) MessageBox.Show(this, media.Status, "Fundo personalizado", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    Changed();
                }
        }
        void Tick(object sender, EventArgs e)
        {
            try
            {
                var s = sensors.Read();
                using (var background = media.Frame(settings.Width, settings.Height))
                {
                    var frame = renderer.Render(settings, s, clock.Elapsed.TotalSeconds, background);
                    if (display.Enabled) display.Submit(Protocol.Rgb565(frame), settings);
                    preview.SetFrame(frame);
                }
                status.Text = display.Status; status.ForeColor = display.Connected ? PanelRenderer.Green : foreground;
                connect.Text = display.Enabled ? "Pausar envio à tela" : "Conectar à tela";
                rate.Text = display.Enabled ? string.Format("{0:0.0} FPS no USB  ·  {1} quadros  ·  {2:0.0} MB enviados", display.ActualFps, Interlocked.Read(ref display.FramesSent), Interlocked.Read(ref display.BytesSent) / 1048576.0) : "Prévia ativa  ·  Escolha um tema e conecte à tela";
                mediaLabel.Text = media.Status;
                cpuStatus.Text = settingUpCpu ? cpuSetupProgress : sensors.TemperatureStatus;
                sensorLabel.Text = s.CpuName + "  /  " + s.GpuName + "  /  " + Snapshot.Number(s.RamTotal, "0", " GB RAM");
            }
            catch (Exception ex) { Paths.WriteLog("Renderização: " + ex.Message); mediaLabel.Text = "Falha ao ler o fundo. Remova-o para usar a animação integrada."; }
        }
        void Restore() { Show(); WindowState = FormWindowState.Normal; Activate(); }
        async void ActivateCpu(object sender, EventArgs e)
        {
            if (settingUpCpu) return;
            if (MessageBox.Show(this, "Para ler a temperatura do Ryzen diretamente, o Nexus prepara a biblioteca LibreHardwareMonitor e, se necessário, abre o instalador oficial do driver PawnIO. O Windows pode pedir sua autorização e reiniciar o Nexus como administrador. Continuar?", "Ativar temperatura da CPU", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes) return;
            settingUpCpu = true; activateCpu.Enabled = false; cpuSetupProgress = "Preparando sensores…";
            try
            {
                await System.Threading.Tasks.Task.Run(() => CpuSensorSetup.Prepare(message => cpuSetupProgress = message));
                sensors.ReloadTemperature();
                if (!CpuTemperatureReader.IsAdministrator)
                {
                    SaveSettings();
                    var start = new ProcessStartInfo(Application.ExecutablePath, "--restart-after " + Process.GetCurrentProcess().Id) { UseShellExecute = true, Verb = "runas" };
                    Process.Start(start); exiting = true; Close();
                }
                else MessageBox.Show(this, "Componentes prontos. A temperatura aparecerá assim que o sensor responder.", "Temperatura da CPU", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                Paths.WriteLog("Preparação da CPU: " + ex.Message);
                MessageBox.Show(this, "A ativação não foi concluída: " + ex.Message + "\n\nVocê pode continuar usando o painel e tentar novamente.", "Temperatura da CPU", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            finally { settingUpCpu = false; if (!IsDisposed && !Disposing) activateCpu.Enabled = true; }
        }
        bool IsStartup()
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) return k != null && k.GetValue("NexusPanel") != null; } catch { return false; }
        }
        void SetStartup(bool enabled)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                { if (enabled) k.SetValue("NexusPanel", "\"" + Application.ExecutablePath + "\" --tray"); else k.DeleteValue("NexusPanel", false); }
            }
            catch (Exception e) { MessageBox.Show(this, "Não foi possível alterar a inicialização: " + e.Message); }
        }
        void OnPower(object sender, PowerModeChangedEventArgs e)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke((Action)delegate { if (e.Mode == PowerModes.Suspend) display.Enabled = false; else if (e.Mode == PowerModes.Resume) display.Enabled = settings.AutoConnect; }); } catch { }
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (exiting) { }
            renderTimer.Stop(); saveTimer.Stop(); SaveSettings();
            Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPower;
            tray.Visible = false; tray.Dispose(); media.Dispose(); display.Dispose(); sensors.Dispose(); renderer.Dispose();
            base.OnFormClosing(e);
        }
    }
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            AppIdentity.Initialize();
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length > 0 && args[0] == "--diagnose") return Diagnostics.Run(args);
            int restartArg = Array.IndexOf(args, "--restart-after"), previousPid;
            if (restartArg >= 0 && args.Length > restartArg + 1 && int.TryParse(args[restartArg + 1], out previousPid))
                try { using (var previous = Process.GetProcessById(previousPid)) if (!previous.WaitForExit(20000)) return 1; } catch (ArgumentException) { }
            bool created;
            using (var mutex = new Mutex(true, @"Local\NexusPanel.Desktop.v1", out created))
            {
                if (!created) { MessageBox.Show("O Nexus Panel já está aberto. Procure o ícone na bandeja do Windows.", "Nexus Panel"); return 0; }
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e) { Paths.WriteLog(e.Exception.ToString()); };
                Application.Run(new MainForm(args.Contains("--tray")));
                mutex.ReleaseMutex();
            }
            return 0;
        }
    }
}
