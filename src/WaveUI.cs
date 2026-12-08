// WaveTextureTool - sunny ocean UI
// Made by fadedkairo - https://github.com/fadedkairo-17
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace WaveTextureTool
{
    static class Program
    {
        public const string AuthorUrl = "https://github.com/fadedkairo-17";

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length >= 2 && args[0] == "--make-icon") { Art.SaveIco(args[1]); return; }
            if (args.Length >= 3 && args[0] == "--cli") { Cli(args); return; }
            if (!Platform.IsUnix) try { SetProcessDPIAware(); } catch { }   // crisp text on scaled displays
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string shot = null;
            var files = new List<string>();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--screenshot" && i + 1 < args.Length) shot = args[++i];
                else if (args[i] == "--theme" && i + 1 < args.Length) Theme.Override = args[++i];
                else files.Add(args[i]);
            }
            Application.Run(new MainForm(files, shot));
        }

        // headless mode used for testing: --cli <tool> <logfile> <inputs...> [--arg value]
        static void Cli(string[] a)
        {
            var log = new Log();
            string tool = a[1], logFile = a[2];
            var inputs = new List<string>(); string arg = null;
            for (int i = 3; i < a.Length; i++) { if (a[i] == "--arg") arg = a[++i]; else inputs.Add(a[i]); }
            try
            {
                if (tool == "combine")
                {
                    var p = Tools.Combine(inputs, log);
                    string o = Tools.OutPath(inputs[0], "_combined"); p.Save(o); log.Ok("Saved " + o);
                }
                else foreach (var f in inputs)
                {
                    log.Head(Path.GetFileName(f));
                    var p = Pack.Load(f);
                    bool write = true;
                    switch (tool)
                    {
                        case "auto": Tools.AutoFix(p, log); break;
                        case "unwrap": Tools.Unwrap(p, log, false); break;
                        case "eat": Tools.Unwrap(p, log, true); Tools.FixModelRefs(p, log, Tools.GetFormat(p) >= 4, true, false); Tools.FixTextures(p, log, true, false); break;
                        case "tex": Tools.Unwrap(p, log, true); Tools.FixTextures(p, log, false, false); break;
                        case "health": Tools.HealthCheck(p, log); write = false; break;
                        case "clean": Tools.Unwrap(p, log, true); Tools.CleanJunk(p, log, false); Tools.FixNames(p, log, false); break;
                        case "version": Tools.Unwrap(p, log, true); Tools.ChangeVersion(p, log, double.Parse(arg, System.Globalization.CultureInfo.InvariantCulture), false); break;
                        case "desc": Tools.Unwrap(p, log, true); Tools.SetDescription(p, log, arg); break;
                        case "icon": Tools.Unwrap(p, log, true); Tools.SetIcon(p, log, arg); break;
                        case "resize": Tools.Unwrap(p, log, true); Tools.ResizeTextures(p, log, double.Parse(arg, System.Globalization.CultureInfo.InvariantCulture)); break;
                    }
                    if (write) { string o = Tools.OutPath(f, "_" + tool); p.Save(o); log.Ok("Saved " + o); }
                }
            }
            catch (Exception ex) { log.Warn("ERROR " + ex); }
            File.WriteAllText(logFile, log.ToString());
        }
    }

    // ------------------------------------------------------------------ shared drawing (UI + icon)
    static class Art
    {
        public static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static void WaveBand(Graphics g, RectangleF r, float yFrac, float amp, float cycles, float phase, Color c)
        {
            var pts = new List<PointF>();
            const int n = 48;
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n;
                pts.Add(new PointF(r.X + r.Width * t, r.Y + r.Height * yFrac + r.Height * amp * (float)Math.Sin(t * cycles * Math.PI * 2 + phase)));
            }
            pts.Add(new PointF(r.Right + 1, r.Bottom + 1));
            pts.Add(new PointF(r.X - 1, r.Bottom + 1));
            using (var b = new SolidBrush(c)) g.FillPolygon(b, pts.ToArray());
        }

        // The app's wave icon: rounded tile, sun, curling waves
        public static void DrawWaveIcon(Graphics g, RectangleF r)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = r.Width;
            using (var path = RoundRect(r, s * 0.24f))
            {
                using (var bg = new LinearGradientBrush(r, Color.FromArgb(125, 216, 255), Color.FromArgb(20, 128, 222), 90f)) g.FillPath(bg, path);
                var saved = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                float sr = s * 0.15f;
                var sc = new PointF(r.X + s * 0.70f, r.Y + s * 0.28f);
                using (var glow = new SolidBrush(Color.FromArgb(110, 255, 240, 160))) g.FillEllipse(glow, sc.X - sr * 1.7f, sc.Y - sr * 1.7f, sr * 3.4f, sr * 3.4f);
                using (var sun = new SolidBrush(Color.FromArgb(255, 210, 60))) g.FillEllipse(sun, sc.X - sr, sc.Y - sr, sr * 2, sr * 2);
                WaveBand(g, r, 0.56f, 0.06f, 1.0f, 0.4f, Color.FromArgb(160, 232, 255));
                WaveBand(g, r, 0.68f, 0.075f, 1.0f, 2.1f, Color.FromArgb(255, 255, 255));
                WaveBand(g, r, 0.76f, 0.065f, 1.0f, 2.6f, Color.FromArgb(14, 104, 186));
                g.Restore(saved);
                if (s >= 32) using (var pen = new Pen(Color.FromArgb(90, 255, 255, 255), Math.Max(1f, s / 64f))) g.DrawPath(pen, path);
            }
        }

        public static void SaveIco(string path)
        {
            int[] sizes = { 256, 64, 48, 32, 24, 16 };
            var images = new List<byte[]>();
            foreach (int sz in sizes)
                using (var b = new Bitmap(sz, sz, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(b)) { g.Clear(Color.Transparent); DrawWaveIcon(g, new RectangleF(0, 0, sz, sz)); }
                    using (var ms = new MemoryStream()) { b.Save(ms, ImageFormat.Png); images.Add(ms.ToArray()); }
                }
            using (var fs = File.Create(path))
            using (var w = new BinaryWriter(fs))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
                    w.Write(images[i].Length); w.Write(offset);
                    offset += images[i].Length;
                }
                foreach (var img in images) w.Write(img);
            }
        }
    }

}
