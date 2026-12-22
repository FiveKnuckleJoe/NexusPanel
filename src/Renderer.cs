using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace NexusPanel
{
    public sealed class PanelRenderer : IDisposable
    {
        readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        public static readonly Color Cyan = Color.FromArgb(39, 220, 238);
        public static readonly Color Purple = Color.FromArgb(173, 133, 255);
        public static readonly Color Green = Color.FromArgb(99, 238, 176);
        public static readonly Color Ink = Color.FromArgb(5, 10, 18);
        readonly Color muted = Color.FromArgb(125, 153, 172);
        Font Font(float size, bool bold)
        {
            string key = size + ":" + bold;
            if (!fonts.ContainsKey(key)) fonts[key] = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            return fonts[key];
        }
        void Text(Graphics g, string text, float size, Color color, float x, float y, bool bold)
        { using (var brush = new SolidBrush(color)) g.DrawString(text, Font(size, bold), brush, x, y, StringFormat.GenericTypographic); }
        void Center(Graphics g, string text, float size, Color color, float x, float y, bool bold)
        {
            SizeF measure = g.MeasureString(text, Font(size, bold), 1000, StringFormat.GenericTypographic);
            Text(g, text, size, color, x - measure.Width / 2, y, bold);
        }
        static GraphicsPath Rounded(float x, float y, float w, float h, float radius)
        {
            var p = new GraphicsPath(); float d = radius * 2;
            p.AddArc(x, y, d, d, 180, 90); p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90); p.AddArc(x, y + h - d, d, d, 90, 90); p.CloseFigure(); return p;
        }
        public Bitmap Render(Settings settings, Snapshot data, double seconds, Bitmap media)
        {
            if (settings.Theme == "Dia de sol" && media == null) return Sunny(settings, data);
            var bitmap = new Bitmap(settings.Width, settings.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.Clear(Ink); g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.CompositingQuality = CompositingQuality.HighSpeed;
                bool hasMedia = media != null;
                if (hasMedia)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(media, new Rectangle(0, 0, bitmap.Width, bitmap.Height), new Rectangle(0, 0, media.Width, media.Height), GraphicsUnit.Pixel);
                    using (var shade = new SolidBrush(Color.FromArgb((int)(settings.MediaDim * 2.55), 0, 4, 10))) g.FillRectangle(shade, 0, 0, bitmap.Width, bitmap.Height);
                }
                else Background(g, bitmap.Width, bitmap.Height);
                if (!hasMedia || settings.ShowOverlay)
                {
                    int width = bitmap.Width;
                    Text(g, "NEXUS", 23, Color.FromArgb(235, 248, 255), 17, 10, true);
                    Text(g, "/ PANEL", 10, muted, 104, 21, true);
                    using (var b = new SolidBrush(Green)) g.FillEllipse(b, width - 72, 21, 5, 5);
                    Text(g, "LIVE", 10, Green, width - 61, 16, true);
                    using (var p = new Pen(Color.FromArgb(38, 75, 94))) g.DrawLine(p, 17, 44, width - 17, 44);
                    if (width > bitmap.Height) Landscape(g, settings, data, seconds, hasMedia);
                    else Portrait(g, settings, data, seconds, hasMedia);
                    using (var p = new Pen(Color.FromArgb(35, 62, 81))) g.DrawLine(p, 17, bitmap.Height - 30, width - 17, bitmap.Height - 30);
                    Text(g, "HARDWARE TELEMETRY", 8, muted, 18, bitmap.Height - 21, true);
                    string time = data.Time.ToString("HH:mm:ss");
                    Text(g, time, 10, Color.FromArgb(169, 195, 210), width - 67, bitmap.Height - 23, false);
                }
            }
            return bitmap;
        }
        Bitmap Sunny(Settings settings, Snapshot s)
        {
            Weather.Refresh();
            TechNews.Refresh();
            var b = new Bitmap(settings.Width, settings.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                bool landscape = settings.Width > settings.Height;
                int w = landscape ? 480 : 320, h = landscape ? 320 : 480;
                g.ScaleTransform((float)b.Width/w, (float)b.Height/h);
                using(var bg = new LinearGradientBrush(new Rectangle(0,0,w,h), Color.FromArgb(219,239,255), Color.White, 90f)) g.FillRectangle(bg,0,0,w,h);
                Color dark = Color.FromArgb(23,48,75), blue = Color.FromArgb(23,104,168);
                int cx = landscape ? 103 : 160;
                var now = DateTime.UtcNow.AddHours(-3);
                Center(g, "JOÃO PESSOA · PB", 12, blue, cx, landscape ? 15 : 8, true);
                Center(g, now.ToString("HH:mm"), landscape ? 49 : 38, dark, cx, landscape ? 34 : 23, true);
                Center(g, now.ToString("dddd", new System.Globalization.CultureInfo("pt-BR")), 14, dark, cx, landscape ? 93 : 67, false);
                Center(g, now.ToString("dd/MM/yyyy"), 14, dark, cx, landscape ? 113 : 83, true);
                int infoX = 12, infoY = landscape ? 136 : 106, infoW = landscape ? 182 : 296, infoH = landscape ? 82 : 76;
                SunnyInfoCard(g, infoX, infoY, infoW, infoH);
                Text(g, "CLIMA", 10, blue, infoX+10, infoY+6, true);
                using (var sun = new SolidBrush(Color.FromArgb(255,194,54))) g.FillEllipse(sun, infoX+11, infoY+25, 25, 25);
                Text(g, Weather.Temperature, 24, dark, infoX+45, infoY+20, true);
                FitText(g, Weather.Condition, 11, blue, new RectangleF(infoX+10,infoY+49,infoW-20,15), true, false);
                FitText(g, Weather.Status, 9, dark, new RectangleF(infoX+10,infoY+64,infoW-20,11), false, false);
                int ny = infoY + infoH + 6;
                SunnyInfoCard(g, infoX, ny, infoW, infoH);
                DrawHeadline(g, infoX, ny, infoW, infoH, dark, blue);
                int x = landscape ? 211 : 12, y = landscape ? 14 : 270, cw = landscape ? 257 : 296, ch = landscape ? 91 : 64;
                SunnyCard(g,x,y,cw,ch,"CPU",ShortCpu(s.CpuName),s.Cpu,Snapshot.Number(s.CpuGhz,"0.00"," GHz")+"  |  "+Snapshot.Number(s.CpuTemp,"0"," °C"),blue);
                SunnyCard(g,x,y+ch+6,cw,ch,"GPU",ShortGpu(s.GpuName),s.Gpu,Snapshot.Number(s.GpuMhz,"0"," MHz")+"  |  "+Snapshot.Number(s.GpuTemp,"0"," °C"),Color.FromArgb(114,77,166));
                SunnyCard(g,x,y+2*(ch+6),cw,ch,"RAM","Memória do sistema",s.Ram,Snapshot.Number(s.RamUsed,"0.0","")+" / "+Snapshot.Number(s.RamTotal,"0"," GB"),Color.FromArgb(20,128,95));
            }
            return b;
        }
        // News uses the entire card, with word wrapping and timed pagination.
        string headlineKey;
        int headlineWidth, headlineHeight, headlineLinesPerPage;
        float headlineLineHeight, headlineFontSize;
        List<string> headlineLines = new List<string>();
        DateTime headlinePageStart = DateTime.UtcNow;

        static bool LineFits(Graphics g, string s, Font font, StringFormat fmt, float width)
        {
            return g.MeasureString(s, font, new SizeF(10000, 10000), fmt).Width <= width;
        }
        static List<string> WrapHeadline(Graphics g, string text, Font font, StringFormat fmt, float width)
        {
            var lines = new List<string>();
            string line = "";
            foreach (string word in text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
            {
                string candidate = line.Length == 0 ? word : line + " " + word;
                if (LineFits(g,candidate,font,fmt,width)) { line = candidate; continue; }
                if (line.Length > 0) { lines.Add(line); line = ""; }
                if (LineFits(g,word,font,fmt,width)) { line = word; continue; }
                // Split unusually long tokens at Unicode text-element boundaries, without discarding characters.
                var elements = System.Globalization.StringInfo.GetTextElementEnumerator(word);
                while (elements.MoveNext())
                {
                    string element = elements.GetTextElement();
                    if (line.Length > 0 && !LineFits(g,line+element,font,fmt,width)) { lines.Add(line); line = ""; }
                    line += element;
                }
            }
            if (line.Length > 0) lines.Add(line);
            if (lines.Count == 0) lines.Add("");
            return lines;
        }
        void DrawHeadline(Graphics g, int x, int y, int w, int h, Color dark, Color blue)
        {
            var item = TechNews.Current;
            string title = item == null ? TechNews.Status : item.Title;
            string source = item == null ? "Atualiza a cada 30 min" : item.Source + " · " + item.PublishedUtc.AddHours(-3).ToString("dd/MM HH:mm");
            const int padding = 7;
            int textWidth = w - 2 * padding - 2, textHeight = h - 22;
            using (var fmt = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                fmt.FormatFlags |= StringFormatFlags.NoWrap;
                fmt.Trimming = StringTrimming.None;
                if (headlineKey != title || headlineWidth != textWidth || headlineHeight != textHeight)
                {
                    headlineKey = title;
                    headlineWidth = textWidth; headlineHeight = textHeight;
                    headlinePageStart = DateTime.UtcNow;
                    // Prefer comfortably readable sizes; use multiple pages before making text tiny.
                    for (int size = 13; size >= 11; size--)
                    {
                        Font f = Font(size, false);
                        float step = (float)Math.Ceiling(f.GetHeight(g)) + 1;
                        int count = Math.Max(1, (int)Math.Floor(textHeight / step));
                        var lines = WrapHeadline(g, title, f, fmt, textWidth);
                        headlineFontSize = size; headlineLineHeight = step;
                        headlineLinesPerPage = count; headlineLines = lines;
                        if (lines.Count <= count) break;
                    }
                }
                int pages = Math.Max(1, (headlineLines.Count + headlineLinesPerPage - 1) / headlineLinesPerPage);
                int page = (int)(Math.Max(0, (DateTime.UtcNow - headlinePageStart).TotalSeconds) / 15) % pages;
                int start = page * headlineLinesPerPage;
                int end = Math.Min(start + headlineLinesPerPage, headlineLines.Count);
                using (var brush = new SolidBrush(dark))
                    for (int i = start; i < end; i++)
                        g.DrawString(headlineLines[i], Font(headlineFontSize,false), brush,
                            new PointF(x+padding,y+5+(i-start)*headlineLineHeight),fmt);
                string pageNumber = pages > 1 ? (page+1).ToString() + "/" + pages.ToString() : "";
                int footerWidth = w - 2 * padding;
                if (pageNumber.Length != 0)
                {
                    int indicatorWidth = (int)Math.Ceiling(g.MeasureString(pageNumber, Font(9,true), 1000, StringFormat.GenericTypographic).Width)+5;
                    footerWidth -= indicatorWidth;
                    Text(g,pageNumber,9,blue,x+w-padding-indicatorWidth+2,y+h-14,true);
                }
                FitText(g,source,9,blue,new RectangleF(x+padding,y+h-14,footerWidth,12),false,false);
            }
        }
        void SunnyInfoCard(Graphics g, int x, int y, int w, int h)
        {
            using(var p = Rounded(x,y,w,h,10))
            using(var fill = new SolidBrush(Color.White))
            using(var border = new Pen(Color.FromArgb(190,215,232)))
            { g.FillPath(fill,p); g.DrawPath(border,p); }
        }
        void FitText(Graphics g, string text, float size, Color color, RectangleF area, bool bold, bool wrap)
        {
            using(var brush = new SolidBrush(color))
            using(var format = new StringFormat())
            {
                format.Trimming = StringTrimming.EllipsisWord;
                format.FormatFlags = StringFormatFlags.LineLimit;
                if (!wrap) format.FormatFlags |= StringFormatFlags.NoWrap;
                g.DrawString(text ?? "", Font(size,bold), brush, area, format);
            }
        }
        void SunnyCard(Graphics g,int x,int y,int w,int h,string label,string model,double value,string detail,Color accent)
        {
            using(var p=Rounded(x,y,w,h,10)) using(var fill=new SolidBrush(Color.White)) using(var border=new Pen(Color.FromArgb(190,215,232))) {g.FillPath(fill,p);g.DrawPath(border,p);}
            Text(g,label,13,accent,x+10,y+6,true);
            Text(g,model.Length>26?model.Substring(0,25)+"…":model,11,Color.FromArgb(52,76,98),x+53,y+8,false);
            Text(g,Snapshot.Number(value,"0","%"),27,Color.FromArgb(23,48,75),x+10,y+23,true);
            Text(g,detail,12,Color.FromArgb(23,48,75),x+91,y+31,true);
            using(var fill=new SolidBrush(Color.FromArgb(223,234,243))) g.FillRectangle(fill,x+10,y+h-9,w-20,4);
            if(!double.IsNaN(value)&&!double.IsInfinity(value)) using(var fill=new SolidBrush(accent)) g.FillRectangle(fill,x+10,y+h-9,(float)((w-20)*Math.Max(0,Math.Min(100,value))/100),4);
        }
        void Background(Graphics g, int width, int height)
        {
            using (var p = new Pen(Color.FromArgb(10, 29, 41)))
            {
                for (int x = 0; x < width; x += 24) g.DrawLine(p, x, 48, x, height - 30);
                for (int y = 48; y < height - 30; y += 24) g.DrawLine(p, 0, y, width, y);
            }
            using (var p = new Pen(Color.FromArgb(22, 62, 79)))
            {
                g.DrawLines(p, new[] { new Point(0, 98), new Point(16, 98), new Point(28, 110), new Point(28, 134), new Point(48, 154) });
                g.DrawLines(p, new[] { new Point(0, 242), new Point(35, 242), new Point(55, 222), new Point(68, 222) });
            }
        }
        static string ShortCpu(string name)
        {
            return name.Replace("AMD ", "").Replace("Intel(R) ", "").Replace(" with Radeon Graphics", "").Replace("CPU ", "").Trim();
        }
        static string ShortGpu(string name) { return name.Replace("NVIDIA GeForce ", "").Replace("AMD Radeon ", ""); }
        void Landscape(Graphics g, Settings settings, Snapshot s, double seconds, bool media)
        {
            if (!media) Hero(g, settings.Theme, 107, 158, seconds);
            if (!media)
            {
                Center(g, "SYSTEM ONLINE", 10, Cyan, 107, 250, true);
                Center(g, "NEXUS / STATION 01", 8, muted, 107, 269, false);
            }
            Card(g, 216, 55, 247, 70, "CPU", ShortCpu(s.CpuName), s.Cpu,
                Snapshot.Number(s.CpuGhz, "0.00", " GHz"), Snapshot.Number(s.CpuTemp, "0", " °C"), Cyan);
            Card(g, 216, 133, 247, 70, "GPU", ShortGpu(s.GpuName), s.Gpu,
                Snapshot.Number(s.GpuMhz, "0", " MHz"), Snapshot.Number(s.GpuTemp, "0", " °C"), Purple);
            Card(g, 216, 211, 247, 70, "RAM", "MEMÓRIA DO SISTEMA", s.Ram,
                Snapshot.Number(s.RamUsed, "0.0", "") + " / " + Snapshot.Number(s.RamTotal, "0", " GB"), "", Green);
            if (media)
            {
                Center(g, "LIVE SYSTEM", 11, Cyan, 107, 252, true);
                Center(g, "VÍDEO / LOOP", 9, muted, 107, 270, false);
            }
        }
        void Portrait(Graphics g, Settings settings, Snapshot s, double seconds, bool media)
        {
            if (!media) Hero(g, settings.Theme, 160, 138, seconds);
            Card(g, 17, 233, 286, 63, "CPU", ShortCpu(s.CpuName), s.Cpu, Snapshot.Number(s.CpuGhz, "0.00", " GHz"), Snapshot.Number(s.CpuTemp, "0", " °C"), Cyan);
            Card(g, 17, 304, 286, 63, "GPU", ShortGpu(s.GpuName), s.Gpu, Snapshot.Number(s.GpuMhz, "0", " MHz"), Snapshot.Number(s.GpuTemp, "0", " °C"), Purple);
            Card(g, 17, 375, 286, 63, "RAM", "MEMÓRIA DO SISTEMA", s.Ram, Snapshot.Number(s.RamUsed, "0.0", "") + " / " + Snapshot.Number(s.RamTotal, "0", " GB"), "", Green);
        }
        void Card(Graphics g, int x, int y, int w, int h, string label, string model, double value, string detail, string temp, Color accent)
        {
            using (var path = Rounded(x, y, w, h, 7))
            using (var fill = new SolidBrush(Color.FromArgb(227, 11, 20, 33)))
            using (var border = new Pen(Color.FromArgb(68, accent)))
            { g.FillPath(fill, path); g.DrawPath(border, path); }
            using (var pen = new Pen(accent, 2)) g.DrawLine(pen, x + 1, y + 14, x + 1, y + h - 14);
            Text(g, label, 11, accent, x + 12, y + 8, true);
            string shortModel = model.Length > 25 ? model.Substring(0, 24) + "…" : model;
            Text(g, shortModel, 9, muted, x + 47, y + 9, false);
            Text(g, Snapshot.Number(value, "0", ""), 30, Color.FromArgb(235, 246, 251), x + 10, y + 23, true);
            Text(g, "%", 12, accent, x + 68, y + 36, true);
            Text(g, detail, 11, Color.FromArgb(194, 210, 223), x + 103, y + 28, false);
            if (!string.IsNullOrEmpty(temp)) Text(g, temp, 11, Color.FromArgb(194, 210, 223), x + w - 54, y + 44, false);
            int barWidth = w - 28;
            using (var back = new SolidBrush(Color.FromArgb(25, 42, 56))) g.FillRectangle(back, x + 13, y + h - 9, barWidth, 3);
            if (!double.IsNaN(value)) using (var b = new SolidBrush(accent)) g.FillRectangle(b, x + 13, y + h - 9, (float)(barWidth * Math.Max(0, Math.Min(100, value)) / 100), 3);
        }
        void Hero(Graphics g, string theme, float cx, float cy, double time)
        {
            var state = g.Save();
            g.SetClip(new RectangleF(cx - 94, cy - 94, 188, 188));
            if (theme == "Matrix") Matrix(g, cx, cy, time);
            else if (theme == "Circuitos") Circuit(g, cx, cy, time);
            else Reactor(g, cx, cy, time);
            g.Restore(state);
        }
        void Reactor(Graphics g, float cx, float cy, double time)
        {
            for (int r = 74; r >= 35; r -= 4)
                using (var p = new Pen(Color.FromArgb(4, Cyan), 5)) g.DrawEllipse(p, cx - r, cy - r, r * 2, r * 2);
            for (int r = 83; r >= 49; r -= 17)
                using (var p = new Pen(Color.FromArgb(45, Cyan), 1)) g.DrawEllipse(p, cx - r, cy - r, r * 2, r * 2);
            for (int i = 0; i < 60; i++)
            {
                double a = i * Math.PI / 30;
                float r = i % 5 == 0 ? 78 : 81;
                using (var p = new Pen(Color.FromArgb(i % 5 == 0 ? 130 : 55, Cyan), 1))
                    g.DrawLine(p, cx + (float)Math.Cos(a) * r, cy + (float)Math.Sin(a) * r, cx + (float)Math.Cos(a) * 85, cy + (float)Math.Sin(a) * 85);
            }
            float phase = (float)((time * 45) % 360);
            using (var glow = new Pen(Color.FromArgb(30, Cyan), 8))
            using (var p = new Pen(Cyan, 3))
            {
                g.DrawArc(glow, cx - 67, cy - 67, 134, 134, phase, 90); g.DrawArc(p, cx - 67, cy - 67, 134, 134, phase, 90);
                g.DrawArc(p, cx - 67, cy - 67, 134, 134, phase + 180, 35);
            }
            using (var p = new Pen(Purple, 2)) g.DrawArc(p, cx - 53, cy - 53, 106, 106, -phase * 1.5f, 130);
            using (var fill = new SolidBrush(Color.FromArgb(12, 29, 43))) g.FillEllipse(fill, cx - 38, cy - 38, 76, 76);
            using (var p = new Pen(Color.FromArgb(100, Cyan))) g.DrawEllipse(p, cx - 38, cy - 38, 76, 76);
            Center(g, "N", 32, Color.FromArgb(222, 249, 255), cx, cy - 26, true);
            Center(g, "CORE", 9, Cyan, cx, cy + 13, true);
            for (int i = 0; i < 3; i++)
            {
                double a = time * (0.7 + i * 0.12) + i * 2.1;
                float r = 72 + i * 5;
                using (var b = new SolidBrush(i == 1 ? Purple : Cyan)) g.FillEllipse(b, cx + (float)Math.Cos(a) * r - 2, cy + (float)Math.Sin(a) * r - 2, 4, 4);
            }
        }
        void Matrix(Graphics g, float cx, float cy, double time)
        {
            for (int column = 0; column < 14; column++)
            {
                float x = cx - 88 + column * 13;
                double phase = (time * (23 + column % 4 * 9) + column * 31) % 300;
                for (int j = 0; j < 9; j++)
                {
                    float y = cy - 147 + (float)phase - j * 14;
                    int alpha = Math.Max(15, 220 - j * 25);
                    string c = ((int)(time * 4) + j * 13 + column * 7) % 3 == 0 ? "1" : "0";
                    Text(g, c, 11, Color.FromArgb(alpha, Green), x, y, false);
                }
            }
            using (var b = new SolidBrush(Color.FromArgb(225, Ink))) g.FillRectangle(b, cx - 66, cy - 24, 132, 49);
            Center(g, "NEXUS", 24, Color.FromArgb(225, 255, 236), cx, cy - 23, true);
            Center(g, "SYSTEM MATRIX", 9, Green, cx, cy + 11, true);
        }
        void Circuit(Graphics g, float cx, float cy, double time)
        {
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4;
                PointF p1 = new PointF(cx + (float)Math.Cos(a) * 38, cy + (float)Math.Sin(a) * 38);
                PointF p2 = new PointF(cx + (float)Math.Cos(a) * 68, cy + (float)Math.Sin(a) * 68);
                PointF p3 = new PointF(p2.X + (float)Math.Cos(a + Math.PI / 4) * 26, p2.Y + (float)Math.Sin(a + Math.PI / 4) * 26);
                using (var p = new Pen(Color.FromArgb(70, i % 2 == 0 ? Cyan : Purple), 2)) g.DrawLines(p, new[] { p1, p2, p3 });
                double t = (time * 0.65 + i * 0.12) % 1;
                PointF start = t < 0.6 ? p1 : p2, end = t < 0.6 ? p2 : p3;
                t = t < 0.6 ? t / 0.6 : (t - 0.6) / 0.4;
                using (var b = new SolidBrush(i % 2 == 0 ? Cyan : Purple)) g.FillEllipse(b, start.X + (float)((end.X - start.X) * t) - 3, start.Y + (float)((end.Y - start.Y) * t) - 3, 6, 6);
            }
            using (var path = Rounded(cx - 37, cy - 37, 74, 74, 8))
            using (var fill = new SolidBrush(Color.FromArgb(12, 29, 43)))
            using (var p = new Pen(Cyan, 2)) { g.FillPath(fill, path); g.DrawPath(p, path); }
            Center(g, "N", 30, Color.White, cx, cy - 25, true); Center(g, "LINK", 9, Cyan, cx, cy + 12, true);
        }
        public void Dispose() { foreach (Font f in fonts.Values) f.Dispose(); fonts.Clear(); }
    }
}
