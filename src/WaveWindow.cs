// WaveTextureTool - window: sunny beach (light) / moonlit beach (dark)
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
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace WaveTextureTool
{
    // ------------------------------------------------------------------ theme
    static class Theme
    {
        public static string Override;      // "dark"/"light" from command line (screenshots)
        public static bool Dark;
        public static float S = 1;           // display scale (DPI / 96)
        public static float D;               // animated 0 (day) .. 1 (night)

        static string SettingsFile { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WaveTextureTool", "theme.txt"); } }

        public static void Load()
        {
            if (Override != null) { Dark = Override == "dark"; D = Dark ? 1 : 0; return; }
            try
            {
                if (File.Exists(SettingsFile)) Dark = File.ReadAllText(SettingsFile).Trim() == "dark";
                else
                {
                    // follow Windows' app theme the first time
                    var v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
                    Dark = v is int && (int)v == 0;
                }
            }
            catch { }
            D = Dark ? 1 : 0;
        }

        public static void Save()
        {
            try { Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)); File.WriteAllText(SettingsFile, Dark ? "dark" : "light"); } catch { }
        }

        public static Color Mix(Color a, Color b, float t)
        {
            t = t < 0 ? 0 : t > 1 ? 1 : t;
            return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }
        public static Color L(Color day, Color night) { return Mix(day, night, D); }
        public static Color L(int r1, int g1, int b1, int r2, int g2, int b2) { return Mix(Color.FromArgb(r1, g1, b1), Color.FromArgb(r2, g2, b2), D); }
        public static Color A(Color c, float a) { a = a < 0 ? 0 : a > 1 ? 1 : a; return Color.FromArgb((int)(a * c.A), c.R, c.G, c.B); }

        public static Color Ink { get { return L(14, 42, 66, 232, 240, 252); } }
        public static Color InkSoft { get { return L(78, 108, 132, 140, 158, 188); } }
        public static Color Panel { get { return L(Color.FromArgb(236, 255, 255, 255), Color.FromArgb(225, 13, 19, 33)); } }
        public static Color PanelSolid { get { return L(252, 253, 255, 17, 23, 37); } }
        public static Color Line { get { return L(Color.FromArgb(255, 210, 228, 240), Color.FromArgb(40, 255, 255, 255)); } }
        public static Color Accent { get { return L(16, 132, 214, 92, 206, 255); } }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        public static void ApplyTitleBar(Form f)
        {
            try { int v = Dark ? 1 : 0; DwmSetWindowAttribute(f.Handle, 20, ref v, 4); } catch { }
        }
    }

    class Card
    {
        public string Title, Desc, Glyph;
        public Color Accent;
        public Action Run;
        public float Hover;
        public RectangleF Rect;
        public Card(string glyph, string title, string desc, Color accent, Action run) { Glyph = glyph; Title = title; Desc = desc; Accent = accent; Run = run; }
    }

    class Ripple { public PointF At; public float Start; public Color Color; public Card Card; }

    // ------------------------------------------------------------------ main window
    class MainForm : Form
    {
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly Stopwatch clock = Stopwatch.StartNew();
        float T, lastT;
        readonly List<Card> cards = new List<Card>();
        readonly List<Ripple> ripples = new List<Ripple>();
        readonly Random rng = new Random();
        Card hot, pressed;
        bool linkHot, toggleHot;
        RectangleF linkRect, toggleRect;

        string toastTitle; Log toastLog; float toastAnim, toastScroll;
        RectangleF toastRect, toastClose, toastOpen;
        bool toastShown, closeHot, openHot;

        volatile bool busy; string busyText = ""; float busyAnim;
        bool dragOver; float dragAnim;

        // night sky
        readonly PointF[] stars;
        readonly float[] starPhase;
        float shootStart = -10; PointF shootFrom;

        class Drop { public PointF P, V; public float Born; public Color C; }
        readonly List<Drop> drops = new List<Drop>();

        readonly Font fTitle = new Font("Segoe UI Semibold", 26f, FontStyle.Regular, GraphicsUnit.Pixel);
        readonly Font fSub = new Font("Segoe UI", 14f, FontStyle.Regular, GraphicsUnit.Pixel);
        readonly Font fLabel = new Font("Segoe UI Semibold", 11.5f, FontStyle.Regular, GraphicsUnit.Pixel);
        readonly Font fCard = new Font("Segoe UI Semibold", 15f, FontStyle.Regular, GraphicsUnit.Pixel);
        readonly Font fDesc = new Font("Segoe UI", 12.5f, FontStyle.Regular, GraphicsUnit.Pixel);
        readonly Font fGlyph = new Font("Segoe UI Emoji", 17f, FontStyle.Regular, GraphicsUnit.Pixel);
        readonly Font fFoot = new Font("Segoe UI", 13f, FontStyle.Regular, GraphicsUnit.Pixel);
        readonly Font fFootB = new Font("Segoe UI Semibold", 13f, FontStyle.Regular, GraphicsUnit.Pixel);
        readonly Font fLog = new Font("Segoe UI", 13f, FontStyle.Regular, GraphicsUnit.Pixel);
        readonly Font fLogB = new Font("Segoe UI Semibold", 13.5f, FontStyle.Regular, GraphicsUnit.Pixel);
        readonly Font fToastTitle = new Font("Segoe UI Semibold", 16f, FontStyle.Regular, GraphicsUnit.Pixel);
        readonly Font fBig = new Font("Segoe UI Semibold", 30f, FontStyle.Regular, GraphicsUnit.Pixel);

        public MainForm(List<string> startFiles, string shot)
        {
            Theme.Load();
            Text = "WaveTextureTool";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            using (var gg = CreateGraphics()) Theme.S = gg.DpiX / 96f;
            ClientSize = new Size((int)(1080 * Theme.S), (int)(800 * Theme.S));
            MinimumSize = new Size((int)(860 * Theme.S), (int)(760 * Theme.S));
            // never open bigger than the screen
            var wa = Screen.PrimaryScreen.WorkingArea;
            MinimumSize = new Size(Math.Min(MinimumSize.Width, wa.Width), Math.Min(MinimumSize.Height, wa.Height));
            if (Width > wa.Width || Height > wa.Height) Size = new Size(Math.Min(Width, wa.Width), Math.Min(Height, wa.Height));
            StartPosition = FormStartPosition.CenterScreen;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            AllowDrop = true;
            KeyPreview = true;
            BackColor = Color.FromArgb(10, 20, 40);

            var r = new Random(7);
            stars = new PointF[90]; starPhase = new float[90];
            for (int i = 0; i < stars.Length; i++) { stars[i] = new PointF((float)r.NextDouble(), (float)Math.Pow(r.NextDouble(), 1.3)); starPhase[i] = (float)(r.NextDouble() * 10); }

            cards.Add(new Card("✨", "Auto-Fix Everything", "One click: unwraps folders and repairs pack.mcmeta, file names, models and textures.", Color.FromArgb(255, 160, 40), () => RunEach("Auto-Fix", "_fixed", Tools.AutoFix)));
            cards.Add(new Card("\U0001F4E6", "Unwrap Extra Folder", "Zip has a folder inside it? Moves everything up so Minecraft can find the pack.", Color.FromArgb(40, 170, 235), () => RunEach("Unwrap", "_fixed", (p, l) => Tools.Unwrap(p, l, false))));
            cards.Add(new Card("\U0001F34E", "Fix Eating & Items", "Stretched or purple item icons, broken eating particles and animated food.", Color.FromArgb(240, 84, 84), () => RunEach("Eating & Items", "_fixed", (p, l) => { Tools.Unwrap(p, l, true); Tools.FixModelRefs(p, l, Tools.GetFormat(p) >= 4, true, false); Tools.FixTextures(p, l, true, false); })));
            cards.Add(new Card("\U0001F9F1", "Fix Texture Glitches", "Squished animations, fake PNGs, odd color formats, broken .mcmeta files.", Color.FromArgb(160, 120, 240), () => RunEach("Texture Glitches", "_fixed", (p, l) => { Tools.Unwrap(p, l, true); Tools.FixTextures(p, l, false, false); })));
            cards.Add(new Card("\U0001F500", "Combine Packs", "Merge several packs into one. You choose the order; language and sound files merge.", Color.FromArgb(30, 200, 165), DoCombine));
            cards.Add(new Card("\U0001F522", "Change Version", "Set the Minecraft version a pack is for and get rid of the 'incompatible' warning.", Color.FromArgb(80, 140, 250), DoVersion));
            cards.Add(new Card("✏", "Edit Description", "Change the text under the pack name. Supports &a style color codes.", Color.FromArgb(240, 110, 180), DoDescription));
            cards.Add(new Card("\U0001F5BC", "Set Pack Icon", "Use any image as pack.png, scaled to 128x128 with pixel art kept crisp.", Color.FromArgb(250, 190, 40), DoIcon));
            cards.Add(new Card("\U0001FA7A", "Health Check", "Scan a pack and list every problem found, without changing anything.", Color.FromArgb(40, 205, 115), () => RunEach("Health Check", null, Tools.HealthCheck)));
            cards.Add(new Card("\U0001F9F9", "Clean Up Files", "Remove Mac/Windows junk files and fix capitals and spaces in file names.", Color.FromArgb(130, 165, 190), () => RunEach("Clean Up", "_clean", (p, l) => { Tools.Unwrap(p, l, true); Tools.CleanJunk(p, l, false); Tools.FixNames(p, l, false); })));
            cards.Add(new Card("\U0001F50D", "Resize Textures", "Upscale 2x or 4x, or downscale, with crisp pixel-perfect scaling.", Color.FromArgb(0, 175, 215), DoResize));
            cards.Add(new Card("\U0001F4C1", "Folder to Pack", "Turn an unzipped pack folder into a ready-to-use, auto-fixed .zip.", Color.FromArgb(255, 130, 90), DoFolder));

            timer.Interval = 15;
            timer.Tick += (s, e) => Invalidate();
            timer.Start();

            if (startFiles.Count > 0) Shown += (s, e) => RunPaths("Auto-Fix", "_fixed", startFiles, Tools.AutoFix);
            if (shot != null)
            {
                var t2 = new System.Windows.Forms.Timer { Interval = 2600 };
                t2.Tick += (s, e) =>
                {
                    t2.Stop();
                    shootStart = T - 0.35f; shootFrom = new PointF(ClientSize.Width * 0.35f, 30);
                    Refresh();
                    // render the scene straight into an image at 1080x800 (works even if the window is hidden)
                    float keepS = Theme.S; Theme.S = 1;
                    using (var b = new Bitmap(1080, 800))
                    {
                        using (var bg = Graphics.FromImage(b)) Render(bg, 1080, 800);
                        b.Save(shot, ImageFormat.Png);
                    }
                    Theme.S = keepS;
                    Close();
                };
                t2.Start();
            }
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.ApplyTitleBar(this); }

        void ToggleTheme()
        {
            Theme.Dark = !Theme.Dark;
            Theme.Save();
            Theme.ApplyTitleBar(this);
            // nudge the frame so Windows repaints the title bar color right away
            Width += 1; Width -= 1;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Control && e.KeyCode == Keys.T) ToggleTheme();
            if (e.KeyCode == Keys.Escape) toastShown = false;
        }

        // ---------------------------------------------------------- tool runners
        static string[] PickZips(bool multi, string title)
        {
            using (var d = new OpenFileDialog { Title = title, Filter = "Texture packs (*.zip)|*.zip|All files (*.*)|*.*", Multiselect = multi })
                return d.ShowDialog() == DialogResult.OK ? d.FileNames : null;
        }

        void RunEach(string title, string suffix, Action<Pack, Log> op)
        {
            var files = PickZips(true, title + ": pick texture pack zip(s)");
            if (files != null) RunPaths(title, suffix, files.ToList(), op);
        }

        void RunPaths(string title, string suffix, List<string> files, Action<Pack, Log> op)
        {
            RunBusy(title, log =>
            {
                foreach (var f in files)
                {
                    log.Head(Path.GetFileName(f.TrimEnd('\\', '/')));
                    try
                    {
                        var p = Pack.Load(f);
                        op(p, log);
                        if (suffix != null)
                        {
                            string o = Tools.OutPath(f, suffix);
                            p.Save(o);
                            log.Ok("Saved as " + Path.GetFileName(o) + ". The original was not changed.");
                            log.OutputPath = o;
                        }
                    }
                    catch (Exception ex) { log.Warn("Couldn't process this file: " + ex.Message); }
                }
            });
        }

        void RunBusy(string title, Action<Log> work)
        {
            if (busy) return;
            busy = true; busyText = title;
            var log = new Log();
            var th = new Thread(() =>
            {
                try { work(log); } catch (Exception ex) { log.Warn("Something went wrong: " + ex.Message); }
                BeginInvoke((Action)(() => { busy = false; ShowToast(title, log); }));
            });
            th.IsBackground = true;
            th.SetApartmentState(ApartmentState.STA);
            th.Start();
        }

        void DoCombine()
        {
            var files = PickZips(true, "Combine: pick 2 or more texture packs (hold Ctrl)");
            if (files == null) return;
            if (files.Length < 2) { MessageBox.Show(this, "Pick at least 2 packs to combine (hold Ctrl to select several).", "WaveTextureTool"); return; }
            var order = Ask.Order(this, "Combine Packs", "When two packs change the same texture, the one higher in this list wins.", files.ToList());
            if (order == null) return;
            RunBusy("Combine Packs", log =>
            {
                var p = Tools.Combine(order, log);
                string o = Tools.OutPath(order[0], "_combined");
                p.Save(o);
                log.Ok("Saved as " + Path.GetFileName(o) + ".");
                log.OutputPath = o;
            });
        }

        void DoVersion()
        {
            var files = PickZips(true, "Change Version: pick texture pack zip(s)");
            if (files == null) return;
            var labels = Tools.Versions.Select(v => "Minecraft " + v.Label + "   (format " + Tools.Fmt(v.Format) + ")").ToList();
            bool wide;
            int i = Ask.Choice(this, "Change Version", "Which Minecraft version is this pack for?", labels, 0, "Also allow it on other versions without a warning", out wide);
            if (i < 0) return;
            double f = Tools.Versions[i].Format;
            RunPaths("Change Version", "_v" + Tools.Versions[i].Label.Split(' ')[0], files.ToList(), (p, l) => { Tools.Unwrap(p, l, true); Tools.ChangeVersion(p, l, f, wide); });
        }

        void DoDescription()
        {
            var files = PickZips(true, "Edit Description: pick texture pack zip(s)");
            if (files == null) return;
            string cur = "";
            try
            {
                var p0 = Pack.Load(files[0]); Tools.Unwrap(p0, new Log(), true);
                byte[] b;
                if (p0.Files.TryGetValue("pack.mcmeta", out b))
                {
                    var o = Json.Obj(Json.Parse(b));
                    var pk = o != null && o.ContainsKey("pack") ? Json.Obj(o["pack"]) : null;
                    if (pk != null && pk.ContainsKey("description") && pk["description"] is string) cur = ((string)pk["description"]).Replace('§', '&').Replace("\n", "\\n");
                }
            }
            catch { }
            string text = Ask.Text(this, "Edit Description", "New description. Use &a, &b, &6 ... for colors and \\n for a new line.", cur);
            if (text == null) return;
            RunPaths("Edit Description", "_edited", files.ToList(), (p, l) => { Tools.Unwrap(p, l, true); Tools.SetDescription(p, l, text); });
        }

        void DoIcon()
        {
            var files = PickZips(true, "Set Pack Icon: pick texture pack zip(s)");
            if (files == null) return;
            string img;
            using (var d = new OpenFileDialog { Title = "Pick the image to use as the pack icon", Filter = "Images|*.png;*.jpg;*.jpeg;*.gif;*.bmp|All files|*.*" })
            { if (d.ShowDialog(this) != DialogResult.OK) return; img = d.FileName; }
            RunPaths("Set Pack Icon", "_icon", files.ToList(), (p, l) => { Tools.Unwrap(p, l, true); Tools.SetIcon(p, l, img); });
        }

        void DoResize()
        {
            var files = PickZips(true, "Resize Textures: pick texture pack zip(s)");
            if (files == null) return;
            bool unused;
            var opts = new List<string> { "Upscale 2x   (16x to 32x)", "Upscale 4x   (16x to 64x)", "Downscale 1/2   (32x to 16x)", "Downscale 1/4   (64x to 16x)" };
            int i = Ask.Choice(this, "Resize Textures", "How should the textures be resized?", opts, 0, null, out unused);
            if (i < 0) return;
            double[] f = { 2, 4, 0.5, 0.25 };
            string[] suf = { "_2x", "_4x", "_half", "_quarter" };
            double factor = f[i];
            RunPaths("Resize Textures", suf[i], files.ToList(), (p, l) => { Tools.Unwrap(p, l, true); Tools.ResizeTextures(p, l, factor); });
        }

        void DoFolder()
        {
            using (var d = new FolderBrowserDialog { Description = "Pick the unzipped texture pack folder" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                RunPaths("Folder to Pack", "", new List<string> { d.SelectedPath }, Tools.AutoFix);
            }
        }

        void ShowToast(string title, Log log)
        {
            toastTitle = title + (log.Fixes > 0 ? "  ·  " + log.Fixes + " fix" + (log.Fixes == 1 ? "" : "es") + " applied" : log.Warnings > 0 ? "  ·  " + log.Warnings + " warning" + (log.Warnings == 1 ? "" : "s") : "  ·  all good");
            toastLog = log; toastScroll = 0; toastShown = true;
            if (log.Fixes > 0 || log.Warnings == 0) Splash();
        }

        void Splash()
        {
            float cx = ClientSize.Width / Theme.S / 2f, cy = ClientSize.Height / Theme.S - 70;
            for (int i = 0; i < 40; i++)
            {
                double a = -Math.PI / 2 + (rng.NextDouble() - 0.5) * 1.8;
                float sp = 240 + (float)rng.NextDouble() * 360;
                Color c = Theme.Dark ? Color.FromArgb(120 + rng.Next(80), 220, 255) : (rng.Next(3) == 0 ? Color.FromArgb(255, 214, 90) : Color.White);
                drops.Add(new Drop { P = new PointF(cx + (float)(rng.NextDouble() - 0.5) * 300, cy), V = new PointF((float)Math.Cos(a) * sp, (float)Math.Sin(a) * sp), Born = T, C = c });
            }
        }

        // ---------------------------------------------------------- input
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var m = new PointF(e.X / Theme.S, e.Y / Theme.S);
            hot = null; closeHot = openHot = linkHot = toggleHot = false;
            if (toastShown && toastRect.Contains(m))
            {
                closeHot = toastClose.Contains(m);
                openHot = toastOpen.Width > 0 && toastOpen.Contains(m);
            }
            else if (!busy)
            {
                foreach (var c in cards) if (c.Rect.Contains(m)) hot = c;
                linkHot = linkRect.Contains(m);
                toggleHot = toggleRect.Contains(m);
            }
            Cursor = (hot != null || closeHot || openHot || linkHot || toggleHot) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = null; linkHot = toggleHot = false; }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            var m = new PointF(e.X / Theme.S, e.Y / Theme.S);
            if (busy || e.Button != MouseButtons.Left) return;
            if (toastShown && toastRect.Contains(m)) return;
            pressed = hot;
            if (hot != null) ripples.Add(new Ripple { At = m, Start = T, Color = hot.Accent, Card = hot });
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            var m = new PointF(e.X / Theme.S, e.Y / Theme.S);
            if (busy || e.Button != MouseButtons.Left) return;
            if (toastShown && toastRect.Contains(m))
            {
                if (toastClose.Contains(m)) toastShown = false;
                else if (toastOpen.Width > 0 && toastOpen.Contains(m) && toastLog != null && toastLog.OutputPath != null)
                    try { Process.Start("explorer.exe", "/select,\"" + toastLog.OutputPath + "\""); } catch { }
                return;
            }
            if (toastShown) { toastShown = false; pressed = null; return; }
            if (toggleRect.Contains(m)) { ToggleTheme(); return; }
            if (linkRect.Contains(m)) { try { Process.Start(Program.AuthorUrl); } catch { } return; }
            var c = pressed; pressed = null;
            if (c != null && c.Rect.Contains(m))
            {
                var t = new System.Windows.Forms.Timer { Interval = 130 };
                t.Tick += (s, ev) => { t.Stop(); t.Dispose(); c.Run(); };
                t.Start();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); if (toastShown) toastScroll = Math.Max(0, toastScroll - e.Delta / 3f); }

        protected override void OnDragEnter(DragEventArgs e)
        {
            base.OnDragEnter(e);
            if (!busy && e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effect = DragDropEffects.Copy; dragOver = true; }
        }
        protected override void OnDragLeave(EventArgs e) { base.OnDragLeave(e); dragOver = false; }
        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            dragOver = false;
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files != null && files.Length > 0) RunPaths("Auto-Fix", "_fixed", files.ToList(), Tools.AutoFix);
        }

        // ---------------------------------------------------------- painting helpers
        static float C01(float v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
        static float EaseOut(float t) { return 1 - (float)Math.Pow(1 - C01(t), 3); }
        static float EaseInOut(float t) { t = C01(t); return t < 0.5f ? 4 * t * t * t : 1 - (float)Math.Pow(-2 * t + 2, 3) / 2; }
        static Color A(Color c, float a) { return Theme.A(c, a); }
        static Color L(Color a, Color b) { return Theme.L(a, b); }
        static Color L(int r1, int g1, int b1, int r2, int g2, int b2) { return Theme.L(r1, g1, b1, r2, g2, b2); }

        float horizon, sandTop;
        PointF orb; // sun/moon position

        protected override void OnPaint(PaintEventArgs e) { Render(e.Graphics, ClientSize.Width, ClientSize.Height); }

        void Render(Graphics g, int pixelW, int pixelH)
        {
            T = (float)clock.Elapsed.TotalSeconds;
            float dt = Math.Min(0.05f, T - lastT); lastT = T;
            // animated day/night blend
            float target = Theme.Dark ? 1 : 0;
            float step = dt / 0.9f;
            Theme.D = Math.Abs(target - Theme.D) <= step ? target : Theme.D + Math.Sign(target - Theme.D) * step;
            float raw = Theme.D;
            Theme.D = EaseInOut(raw);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.ScaleTransform(Theme.S, Theme.S);
            int W = (int)(pixelW / Theme.S), H = (int)(pixelH / Theme.S);
            if (W < 10 || H < 10) { Theme.D = raw; return; }

            horizon = 142;
            int cols = W >= 1000 ? 4 : 3;
            float margin = 32, gap = 14, cardH = 128;
            float cardW = (W - margin * 2 - gap * (cols - 1)) / cols;
            int rows = (cards.Count + cols - 1) / cols;
            float gridTop = horizon + 46;
            float gridBottom = gridTop + rows * cardH + (rows - 1) * gap;
            sandTop = H - 58;
            float waveTop = Math.Max(gridBottom + 12, sandTop - 96);
            orb = new PointF(W - 250, 74);

            DrawSky(g, W);
            DrawSea(g, W, H);
            DrawWaves(g, W, H, waveTop);
            DrawBeach(g, W, H);
            DrawHeader(g, W);

            using (var b = new SolidBrush(A(Color.White, 0.72f)))
                g.DrawString("T O O L S", fLabel, b, margin + 2, horizon + 18);

            for (int i = 0; i < cards.Count; i++)
            {
                var c = cards[i];
                int r = i / cols, col = i % cols;
                c.Rect = new RectangleF(margin + col * (cardW + gap), gridTop + r * (cardH + gap), cardW, cardH);
                float tgt = (c == hot && !busy) ? 1 : 0;
                c.Hover += (tgt - c.Hover) * Math.Min(1, dt * 14);
                DrawCard(g, c, C01((T - 0.2f - i * 0.045f) / 0.45f));
            }
            ripples.RemoveAll(x => T - x.Start > 0.55f);

            DrawFooter(g, W, H);
            DrawDrops(g, dt);

            toastAnim += ((toastShown ? 1 : 0) - toastAnim) * Math.Min(1, dt * 11);
            if (toastAnim > 0.01f && toastLog != null) DrawToast(g, W, H);
            else { toastRect = RectangleF.Empty; toastOpen = RectangleF.Empty; }

            busyAnim += ((busy ? 1 : 0) - busyAnim) * Math.Min(1, dt * 10);
            if (busyAnim > 0.01f) DrawBusy(g, W, H);

            dragAnim += ((dragOver ? 1 : 0) - dragAnim) * Math.Min(1, dt * 12);
            if (dragAnim > 0.01f) DrawDrag(g, W, H);

            Theme.D = raw;
        }

        // ---------------------------------------------------------- sky
        void DrawSky(Graphics g, int W)
        {
            float D = Theme.D;
            var sky = new RectangleF(0, 0, W, horizon + 1);
            using (var b = new LinearGradientBrush(sky, L(52, 150, 240, 5, 8, 22), L(178, 228, 255, 28, 38, 78), 90f)) g.FillRectangle(b, sky);

            // stars + shooting star (night)
            if (D > 0.01f)
            {
                for (int i = 0; i < stars.Length; i++)
                {
                    float tw = 0.45f + 0.55f * (float)Math.Abs(Math.Sin(T * (0.6 + (i % 5) * 0.3) + starPhase[i]));
                    float x = stars[i].X * W, y = stars[i].Y * (horizon - 10);
                    float s = i % 9 == 0 ? 2.4f : i % 3 == 0 ? 1.6f : 1.1f;
                    using (var b = new SolidBrush(Color.FromArgb((int)(220 * tw * D * (0.4f + 0.6f * (1 - y / horizon))), 235, 240, 255))) g.FillEllipse(b, x - s / 2, y - s / 2, s, s);
                }
                if (T - shootStart > 7 + rng.NextDouble() * 6) { shootStart = T; shootFrom = new PointF((float)(rng.NextDouble() * W * 0.6), 10 + (float)rng.NextDouble() * 30); }
                float st = (T - shootStart) / 0.9f;
                if (st >= 0 && st < 1)
                {
                    var head = new PointF(shootFrom.X + st * 260, shootFrom.Y + st * 70);
                    var tail = new PointF(head.X - 90, head.Y - 24);
                    using (var b = new LinearGradientBrush(tail, head, Color.FromArgb(0, 255, 255, 255), Color.FromArgb((int)(230 * D * (1 - st)), 255, 255, 255)))
                    using (var pen = new Pen(b, 1.8f)) g.DrawLine(pen, tail, head);
                }
            }

            // sun (day) fading into moon (night)
            float rad = 34;
            if (D < 0.99f)
            {
                float a = 1 - D;
                float pulse = 1 + 0.05f * (float)Math.Sin(T * 2);
                for (int i = 4; i >= 1; i--)
                {
                    float rr = rad * pulse + i * 20;
                    using (var b = new SolidBrush(Color.FromArgb((int)(26 * a), 255, 240, 170))) g.FillEllipse(b, orb.X - rr, orb.Y - rr, rr * 2, rr * 2);
                }
                var s = g.Save();
                g.TranslateTransform(orb.X, orb.Y);
                g.RotateTransform(T * 10);
                using (var b = new SolidBrush(Color.FromArgb((int)(60 * a), 255, 236, 150)))
                    for (int i = 0; i < 12; i++)
                    {
                        g.RotateTransform(30);
                        g.FillPolygon(b, new[] { new PointF(-5, -44), new PointF(5, -44), new PointF(0, -72 - 7 * (float)Math.Sin(T * 3 + i)) });
                    }
                g.Restore(s);
                using (var b = new LinearGradientBrush(new RectangleF(orb.X - rad, orb.Y - rad, rad * 2, rad * 2), Color.FromArgb((int)(255 * a), 255, 244, 160), Color.FromArgb((int)(255 * a), 255, 196, 50), 60f))
                    g.FillEllipse(b, orb.X - rad * pulse, orb.Y - rad * pulse, rad * 2 * pulse, rad * 2 * pulse);
            }
            if (D > 0.01f)
            {
                for (int i = 4; i >= 1; i--)
                {
                    float rr = rad + i * 16;
                    using (var b = new SolidBrush(Color.FromArgb((int)(16 * D), 190, 215, 255))) g.FillEllipse(b, orb.X - rr, orb.Y - rr, rr * 2, rr * 2);
                }
                var mr = new RectangleF(orb.X - rad, orb.Y - rad, rad * 2, rad * 2);
                using (var b = new LinearGradientBrush(mr, Color.FromArgb((int)(255 * D), 246, 248, 255), Color.FromArgb((int)(255 * D), 196, 206, 230), 45f)) g.FillEllipse(b, mr);
                using (var b = new SolidBrush(Color.FromArgb((int)(40 * D), 120, 130, 160)))
                {
                    g.FillEllipse(b, orb.X - 14, orb.Y - 12, 12, 11);
                    g.FillEllipse(b, orb.X + 6, orb.Y + 4, 15, 13);
                    g.FillEllipse(b, orb.X - 6, orb.Y + 14, 8, 7);
                    g.FillEllipse(b, orb.X + 10, orb.Y - 18, 7, 6);
                }
            }

            // clouds
            float[] cy = { 36, 86, 60 }, cs = { 1.0f, 0.72f, 0.55f }, sp = { 12, 19, 8 }, off = { 0, 420, 820 };
            Color cc = L(Color.FromArgb(210, 255, 255, 255), Color.FromArgb(70, 120, 135, 175));
            for (int i = 0; i < 3; i++)
            {
                float x = ((T * sp[i] + off[i]) % (W + 300)) - 160;
                using (var b = new SolidBrush(cc))
                {
                    float s = cs[i];
                    g.FillEllipse(b, x, cy[i], 70 * s, 30 * s);
                    g.FillEllipse(b, x + 24 * s, cy[i] - 16 * s, 54 * s, 42 * s);
                    g.FillEllipse(b, x + 56 * s, cy[i] - 3 * s, 62 * s, 32 * s);
                }
            }
            // gulls by day
            if (D < 0.9f)
                for (int i = 0; i < 2; i++)
                {
                    float x = ((T * (28 + i * 9) + 300 + i * 90) % (W + 200)) - 60;
                    float y = 48 + i * 18 + (float)Math.Sin(T * 1.3 + i) * 6;
                    float flap = (float)Math.Sin(T * 6 + i * 2) * 4;
                    using (var pen = new Pen(Color.FromArgb((int)(140 * (1 - D)), 30, 70, 110), 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        g.DrawBezier(pen, x - 10, y - flap, x - 6, y - 6 - flap, x - 2, y - 4, x, y);
                        g.DrawBezier(pen, x, y, x + 2, y - 4, x + 6, y - 6 - flap, x + 10, y - flap);
                    }
                }
        }

        // ---------------------------------------------------------- sea
        void DrawSea(Graphics g, int W, int H)
        {
            var sea = new RectangleF(0, horizon, W, H - horizon);
            using (var b = new LinearGradientBrush(sea, Color.Black, Color.Black, 90f))
            {
                b.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { L(70, 205, 232, 22, 44, 86), L(26, 150, 214, 10, 24, 54), L(10, 88, 164, 4, 10, 28) },
                    Positions = new[] { 0f, 0.45f, 1f }
                };
                g.FillRectangle(b, sea);
            }
            using (var pen = new Pen(L(Color.FromArgb(150, 255, 255, 255), Color.FromArgb(70, 180, 205, 255)), 1.5f)) g.DrawLine(pen, 0, horizon, W, horizon);

            // light path on the water under the sun/moon
            Color glint = L(Color.FromArgb(255, 250, 210), Color.FromArgb(215, 228, 255));
            for (int i = 0; i < 30; i++)
            {
                float y = horizon + 5 + i * 9;
                if (y > H) break;
                float a = 0.5f + 0.5f * (float)Math.Sin(T * 3.1 + i * 1.7);
                float w = (66 - i * 1.6f) * (0.6f + 0.4f * a);
                if (w < 4) continue;
                using (var b = new SolidBrush(Color.FromArgb((int)((40 + 120 * a) * (1 - i / 32f)), glint)))
                    g.FillEllipse(b, orb.X - w / 2 + (float)Math.Sin(T * 1.5 + i) * 7, y, w, 2.6f);
            }
            for (int i = 0; i < 18; i++)
            {
                float px = (i * 197.3f + 40) % W, py = horizon + 20 + (i * 73.7f) % Math.Max(40, H - horizon - 100);
                float a = (float)Math.Max(0, Math.Sin(T * 2 + i * 2.3));
                if (a < 0.25f) continue;
                using (var pen = new Pen(Color.FromArgb((int)(120 * a), 255, 255, 255), 1.2f))
                {
                    float r = 2 + 2.5f * a;
                    g.DrawLine(pen, px - r, py, px + r, py);
                    g.DrawLine(pen, px, py - r, px, py + r);
                }
            }
        }

        PointF[] WaveLine(int W, float baseY, float amp, float len, float speed, float phase)
        {
            var pts = new List<PointF>();
            for (float x = -10; x <= W + 10; x += 6)
                pts.Add(new PointF(x, baseY + amp * (float)Math.Sin(x / len * Math.PI * 2 + T * speed + phase)
                                        + amp * 0.35f * (float)Math.Sin(x / (len * 0.47f) * Math.PI * 2 - T * speed * 1.4f + phase * 2)));
            return pts.ToArray();
        }

        void WaveLayer(Graphics g, int W, int H, float baseY, float amp, float len, float speed, float phase, Color top, Color bottom)
        {
            var crest = WaveLine(W, baseY, amp, len, speed, phase);
            var pts = crest.ToList();
            pts.Add(new PointF(W + 10, H + 2)); pts.Add(new PointF(-10, H + 2));
            using (var b = new LinearGradientBrush(new RectangleF(0, baseY - amp * 1.5f, W, H - baseY + amp * 1.5f + 2), top, bottom, 90f)) g.FillPolygon(b, pts.ToArray());
            // foam by day, glowing bioluminescence by night
            if (Theme.D > 0.01f)
                using (var glow = new Pen(Color.FromArgb((int)(50 * Theme.D), 90, 230, 255), 7f) { LineJoin = LineJoin.Round }) g.DrawCurve(glow, crest, 0.3f);
            using (var pen = new Pen(L(Color.FromArgb(170, 255, 255, 255), Color.FromArgb(190, 120, 235, 255)), 2f) { LineJoin = LineJoin.Round }) g.DrawCurve(pen, crest, 0.3f);
        }

        void DrawWaves(Graphics g, int W, int H, float top)
        {
            WaveLayer(g, W, H, top + 6, 8, 360, 1.0f, 0.0f, L(Color.FromArgb(185, 120, 222, 245), Color.FromArgb(190, 26, 60, 108)), L(Color.FromArgb(200, 40, 160, 215), Color.FromArgb(210, 12, 34, 70)));
            WaveLayer(g, W, H, top + 36, 9, 300, -1.4f, 1.3f, L(Color.FromArgb(215, 40, 170, 225), Color.FromArgb(220, 18, 46, 92)), L(Color.FromArgb(230, 14, 112, 186), Color.FromArgb(235, 8, 24, 54)));
            WaveLayer(g, W, H, top + 66, 7, 250, 1.8f, 2.6f, L(Color.FromArgb(240, 18, 128, 200), Color.FromArgb(240, 12, 36, 76)), L(Color.FromArgb(250, 10, 90, 160), Color.FromArgb(250, 6, 18, 42)));
        }

        // ---------------------------------------------------------- beach
        void DrawBeach(Graphics g, int W, int H)
        {
            // sand with a gentle curved top
            var sand = new List<PointF>();
            for (float x = -10; x <= W + 10; x += 10) sand.Add(new PointF(x, sandTop + 4 * (float)Math.Sin(x / 210f + 0.8f) + 3 * (float)Math.Sin(x / 77f)));
            var top = sand.ToArray();
            sand.Add(new PointF(W + 10, H + 2)); sand.Add(new PointF(-10, H + 2));
            using (var b = new LinearGradientBrush(new RectangleF(0, sandTop - 8, W, H - sandTop + 10), L(246, 222, 172, 64, 62, 84), L(226, 190, 134, 32, 31, 46), 90f)) g.FillPolygon(b, sand.ToArray());
            // sand speckles
            var rr = new Random(3);
            using (var b = new SolidBrush(L(Color.FromArgb(70, 180, 140, 80), Color.FromArgb(50, 150, 160, 200))))
                for (int i = 0; i < 140; i++) { float x = (float)rr.NextDouble() * W, y = sandTop + 8 + (float)rr.NextDouble() * (H - sandTop - 8); g.FillEllipse(b, x, y, 1.6f, 1.6f); }

            // the shore wash: thin sheet of water sliding up and back over the sand
            float wash = 0.5f + 0.5f * (float)Math.Sin(T * 0.85);
            var edge = new List<PointF>();
            foreach (var p in top) edge.Add(new PointF(p.X, p.Y + 4 + wash * 16 + 3 * (float)Math.Sin(p.X / 45f + T * 1.6f)));
            var sheet = top.ToList();
            for (int i = edge.Count - 1; i >= 0; i--) sheet.Add(edge[i]);
            using (var b = new SolidBrush(L(Color.FromArgb(110, 140, 225, 245), Color.FromArgb(90, 60, 140, 200)))) g.FillPolygon(b, sheet.ToArray());
            using (var pen = new Pen(L(Color.FromArgb(200, 255, 255, 255), Color.FromArgb(170, 140, 230, 255)), 2f) { LineJoin = LineJoin.Round }) g.DrawCurve(pen, edge.ToArray(), 0.4f);
            using (var pen = new Pen(L(Color.FromArgb(60, 120, 90, 40), Color.FromArgb(40, 0, 0, 0)), 3f)) g.DrawCurve(pen, edge.Select(p => new PointF(p.X, p.Y + 3)).ToArray(), 0.4f);

            DrawPalm(g, 58, H + 6);
            DrawPalm(g, W - 46, H + 10, true);
        }

        void DrawPalm(Graphics g, float bx, float by, bool flip = false)
        {
            Color trunk = L(124, 88, 56, 14, 16, 26), leaf = L(34, 132, 76, 10, 13, 22), leaf2 = L(52, 160, 92, 16, 20, 32);
            float sway = (float)Math.Sin(T * 0.9 + bx) * 3;
            float dir = flip ? -1 : 1;
            var topP = new PointF(bx + dir * 34 + sway, by - 150);
            using (var pen = new Pen(trunk, 9f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawBezier(pen, new PointF(bx, by), new PointF(bx + dir * 4, by - 60), new PointF(bx + dir * 26, by - 110), topP);
            using (var pen = new Pen(L(Color.FromArgb(80, 70, 45, 25), Color.FromArgb(60, 0, 0, 0)), 2f))
                for (int i = 1; i < 8; i++)
                {
                    float t = i / 8f, it = 1 - t;
                    float x = it * it * it * bx + 3 * it * it * t * (bx + dir * 4) + 3 * it * t * t * (bx + dir * 26) + t * t * t * topP.X;
                    float y = it * it * it * by + 3 * it * it * t * (by - 60) + 3 * it * t * t * (by - 110) + t * t * t * topP.Y;
                    g.DrawLine(pen, x - 4, y, x + 4, y - 2);
                }
            float[] ang = { -170, -135, -100, -60, -25, 10 };
            for (int i = 0; i < ang.Length; i++)
            {
                float a = (ang[i] + (float)Math.Sin(T * 1.1 + i) * 4) * (float)Math.PI / 180f;
                float len = 62 + (i % 2) * 10;
                var tip = new PointF(topP.X + (float)Math.Cos(a) * len, topP.Y + (float)Math.Sin(a) * len * 0.75f + 24);
                var mid = new PointF((topP.X + tip.X) / 2, Math.Min(topP.Y, tip.Y) - 14);
                using (var p = new GraphicsPath())
                {
                    p.AddBezier(topP, new PointF(mid.X, mid.Y - 6), new PointF(tip.X, tip.Y - 8), tip);
                    p.AddBezier(tip, new PointF(tip.X - (tip.X - topP.X) * 0.3f, tip.Y + 2), new PointF(mid.X, mid.Y + 12), topP);
                    using (var b = new SolidBrush(i % 2 == 0 ? leaf : leaf2)) g.FillPath(b, p);
                }
            }
            using (var b = new SolidBrush(L(110, 72, 40, 12, 12, 20)))
            { g.FillEllipse(b, topP.X - 7, topP.Y - 2, 9, 9); g.FillEllipse(b, topP.X, topP.Y + 1, 9, 9); }
        }

        // ---------------------------------------------------------- header
        void DrawHeader(Graphics g, int W)
        {
            float ap = EaseOut(T / 0.6f);
            float y0 = 34 - (1 - ap) * 14;
            Art.DrawWaveIcon(g, new RectangleF(32, y0, 54, 54));
            using (var sh = new SolidBrush(A(L(Color.FromArgb(60, 0, 50, 100), Color.FromArgb(120, 0, 0, 0)), ap))) g.DrawString("WaveTextureTool", fTitle, sh, 101, y0 + 3);
            using (var b = new SolidBrush(A(Color.White, ap))) g.DrawString("WaveTextureTool", fTitle, b, 100, y0 + 1);
            using (var b = new SolidBrush(A(L(Color.FromArgb(220, 14, 56, 96), Color.FromArgb(220, 170, 188, 222)), ap)))
                g.DrawString("Fix, combine and polish Minecraft texture packs. Drop a .zip anywhere to auto-fix it.", fSub, b, 102, y0 + 36);

            // day/night switch
            toggleRect = new RectangleF(W - 32 - 68, 30, 68, 32);
            float k = Theme.D;
            using (var p = Art.RoundRect(toggleRect, 16))
            {
                using (var b = new SolidBrush(L(Color.FromArgb(toggleHot ? 120 : 80, 255, 255, 255), Color.FromArgb(toggleHot ? 60 : 36, 255, 255, 255)))) g.FillPath(b, p);
                using (var pen = new Pen(L(Color.FromArgb(160, 255, 255, 255), Color.FromArgb(70, 255, 255, 255)), 1f)) g.DrawPath(pen, p);
            }
            float kx = toggleRect.X + 4 + k * (toggleRect.Width - 32), ky = toggleRect.Y + 4;
            var knob = new RectangleF(kx, ky, 24, 24);
            using (var b = new SolidBrush(L(255, 206, 60, 236, 240, 255))) g.FillEllipse(b, knob);
            if (k > 0.02f) using (var b = new SolidBrush(Color.FromArgb((int)(255 * k), L(255, 255, 255, 60, 72, 110)))) g.FillEllipse(b, kx + 8, ky - 3, 20, 20); // crescent bite
            if (k < 0.98f)
                using (var pen = new Pen(Color.FromArgb((int)(200 * (1 - k)), 255, 255, 255), 1.6f))
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * Math.PI / 4 + T * 0.8;
                        float cx = kx + 12, cy = ky + 12;
                        g.DrawLine(pen, cx + (float)Math.Cos(a) * 7, cy + (float)Math.Sin(a) * 7, cx + (float)Math.Cos(a) * 9.5f, cy + (float)Math.Sin(a) * 9.5f);
                    }
            using (var b = new SolidBrush(A(Color.White, 0.75f)))
            using (var sf = new StringFormat { Alignment = StringAlignment.Far })
                g.DrawString(Theme.Dark ? "Night" : "Day", fLabel, b, new RectangleF(toggleRect.X - 70, toggleRect.Y + 8, 62, 18), sf);
        }

        // ---------------------------------------------------------- cards
        void DrawCard(Graphics g, Card c, float appear)
        {
            if (appear <= 0) return;
            float e = EaseOut(appear);
            var r = c.Rect;
            r.Offset(0, (1 - e) * 18 - c.Hover * 2);

            // shadow (subtle)
            var sr = r; sr.Offset(0, 4 + c.Hover * 3); sr.Inflate(1, 1);
            using (var p = Art.RoundRect(sr, 10))
            using (var b = new SolidBrush(Color.FromArgb((int)((18 + 22 * c.Hover + 30 * Theme.D) * e), 0, 10, 30))) g.FillPath(b, p);

            using (var p = Art.RoundRect(r, 10))
            {
                using (var b = new SolidBrush(A(Theme.Panel, e))) g.FillPath(b, p);
                var saved = g.Save();
                g.SetClip(p, CombineMode.Intersect);
                // accent glow along top on hover
                if (c.Hover > 0.01f)
                    using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y, r.Width, 60), A(c.Accent, 0.16f * c.Hover), A(c.Accent, 0), 90f))
                        g.FillRectangle(b, r.X, r.Y, r.Width, 60);
                foreach (var rp in ripples.Where(x => x.Card == c))
                {
                    float age = T - rp.Start, rr = age * 560;
                    using (var b = new SolidBrush(A(rp.Color, 0.22f * (1 - C01(age / 0.55f))))) g.FillEllipse(b, rp.At.X - rr, rp.At.Y - rr, rr * 2, rr * 2);
                }
                // accent bar on the left, grows on hover
                float bh = r.Height * (0.0f + 0.6f * c.Hover);
                if (bh > 1) using (var b = new SolidBrush(c.Accent)) g.FillRectangle(b, r.X, r.Y + (r.Height - bh) / 2, 3, bh);
                g.Restore(saved);
                using (var pen = new Pen(A(Theme.Mix(Theme.Line, c.Accent, c.Hover * 0.85f), e), 1f)) g.DrawPath(pen, p);
            }

            // icon tile
            var tile = new RectangleF(r.X + 16, r.Y + 16, 38, 38);
            using (var p = Art.RoundRect(tile, 9))
            using (var b = new SolidBrush(A(c.Accent, (0.16f + 0.08f * Theme.D + 0.10f * c.Hover) * e))) g.FillPath(b, p);
            var gs = g.MeasureString(c.Glyph, fGlyph);
            using (var b = new SolidBrush(A(Theme.Mix(c.Accent, Color.White, 0.15f * Theme.D), e)))
                g.DrawString(c.Glyph, fGlyph, b, tile.X + (tile.Width - gs.Width) / 2 + 1, tile.Y + (tile.Height - gs.Height) / 2 + 1);

            using (var b = new SolidBrush(A(Theme.Ink, e)))
            using (var sf = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter, LineAlignment = StringAlignment.Center })
                g.DrawString(c.Title, fCard, b, new RectangleF(tile.Right + 12, tile.Y, r.Right - tile.Right - 24, tile.Height), sf);
            using (var b = new SolidBrush(A(Theme.InkSoft, e)))
            using (var sf = new StringFormat(StringFormatFlags.LineLimit) { Trimming = StringTrimming.EllipsisWord })
                g.DrawString(c.Desc, fDesc, b, new RectangleF(r.X + 16, r.Y + 64, r.Width - 30, r.Height - 70), sf);
        }

        // ---------------------------------------------------------- footer
        void DrawFooter(Graphics g, int W, int H)
        {
            string pre = "Made by ", name = "fadedkairo";
            using (var sf = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                var s1 = g.MeasureString(pre, fFoot, 1000, sf);
                var s2 = g.MeasureString(name, fFootB, 1000, sf);
                float x = (W - s1.Width - s2.Width) / 2, y = H - 27;
                using (var b = new SolidBrush(L(Color.FromArgb(150, 104, 60), Color.FromArgb(170, 182, 210)))) g.DrawString(pre, fFoot, b, x, y, sf);
                linkRect = new RectangleF(x + s1.Width - 2, y - 2, s2.Width + 4, s2.Height + 4);
                Color lc = linkHot ? L(204, 92, 20, 150, 235, 255) : L(176, 98, 30, 110, 210, 255);
                using (var b = new SolidBrush(lc)) g.DrawString(name, fFootB, b, x + s1.Width, y, sf);
                if (linkHot) using (var pen = new Pen(lc, 1.4f)) g.DrawLine(pen, x + s1.Width, y + s2.Height + 1, x + s1.Width + s2.Width, y + s2.Height + 1);
            }
        }

        void DrawDrops(Graphics g, float dt)
        {
            foreach (var d in drops)
            {
                d.V = new PointF(d.V.X * 0.99f, d.V.Y + 900 * dt);
                d.P = new PointF(d.P.X + d.V.X * dt, d.P.Y + d.V.Y * dt);
                float a = 1 - C01((T - d.Born) / 1.5f);
                using (var b = new SolidBrush(A(d.C, a))) g.FillEllipse(b, d.P.X - 3.5f, d.P.Y - 3.5f, 7, 7);
            }
            drops.RemoveAll(d => T - d.Born > 1.5f);
        }

        // ---------------------------------------------------------- toast (results)
        void DrawToast(Graphics g, int W, int H)
        {
            float e = EaseOut(toastAnim);
            float tw = Math.Min(W - 80, 760), lineW = tw - 80;
            var heights = new List<float>();
            float content = 0;
            foreach (var l in toastLog.Lines)
            {
                float h = g.MeasureString(l.Text, l.Kind == LogKind.Head ? fLogB : fLog, (int)lineW).Height + (l.Kind == LogKind.Head ? 12 : 6);
                heights.Add(h); content += h;
            }
            float th = Math.Min(H * 0.64f, content + 128);
            float x = (W - tw) / 2, y = H - (th + 24) * e;
            toastRect = new RectangleF(x, y, tw, th);

            using (var dim = new SolidBrush(Color.FromArgb((int)(90 * toastAnim), 0, 8, 20))) g.FillRectangle(dim, 0, 0, W, H);
            var sr = toastRect; sr.Offset(0, 8); sr.Inflate(2, 2);
            using (var p = Art.RoundRect(sr, 12)) using (var b = new SolidBrush(Color.FromArgb(50, 0, 10, 30))) g.FillPath(b, p);
            using (var p = Art.RoundRect(toastRect, 12))
            {
                using (var b = new SolidBrush(Theme.PanelSolid)) g.FillPath(b, p);
                var saved = g.Save();
                g.SetClip(p, CombineMode.Intersect);
                // animated accent line across the top
                using (var b = new LinearGradientBrush(new RectangleF(x, y, tw, 3), Color.FromArgb(40, 200, 255), Color.FromArgb(120, 90, 255), 0f))
                    g.FillRectangle(b, x, y, tw * e, 3);
                using (var b = new SolidBrush(Theme.Ink)) g.DrawString(toastTitle, fToastTitle, b, x + 24, y + 20);
                using (var pen = new Pen(Theme.Line, 1f)) g.DrawLine(pen, x + 24, y + 58, x + tw - 24, y + 58);

                toastClose = new RectangleF(x + tw - 50, y + 14, 34, 34);
                if (closeHot) using (var p2 = Art.RoundRect(toastClose, 8)) using (var b = new SolidBrush(A(Theme.Ink, 0.08f))) g.FillPath(b, p2);
                using (var pen = new Pen(Theme.InkSoft, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(pen, toastClose.X + 12, toastClose.Y + 12, toastClose.Right - 12, toastClose.Bottom - 12);
                    g.DrawLine(pen, toastClose.Right - 12, toastClose.Y + 12, toastClose.X + 12, toastClose.Bottom - 12);
                }

                float areaTop = y + 70, areaBottom = y + th - 62;
                toastScroll = Math.Min(toastScroll, Math.Max(0, content - (areaBottom - areaTop)));
                g.SetClip(new RectangleF(x, areaTop, tw, areaBottom - areaTop), CombineMode.Intersect);
                float ly = areaTop - toastScroll;
                for (int i = 0; i < toastLog.Lines.Count; i++)
                {
                    var l = toastLog.Lines[i];
                    float la = C01(toastAnim * 2.2f - 1 - i * 0.03f + 0.4f);
                    float slide = (1 - EaseOut(la)) * 14;
                    Color dot; string mark;
                    switch (l.Kind)
                    {
                        case LogKind.Fix: dot = Color.FromArgb(34, 190, 104); mark = "✓"; break;
                        case LogKind.Warn: dot = Color.FromArgb(240, 150, 30); mark = "!"; break;
                        case LogKind.Ok: dot = Theme.Accent; mark = "★"; break;
                        case LogKind.Info: dot = Theme.InkSoft; mark = "i"; break;
                        default: dot = Theme.Ink; mark = ""; break;
                    }
                    if (l.Kind == LogKind.Head)
                        using (var b = new SolidBrush(A(Theme.Ink, la))) g.DrawString(l.Text, fLogB, b, new RectangleF(x + 24 + slide, ly + 4, lineW + 30, heights[i]));
                    else
                    {
                        using (var b = new SolidBrush(A(dot, la * 0.18f))) g.FillEllipse(b, x + 28 + slide, ly + 1, 18, 18);
                        using (var b = new SolidBrush(A(dot, la)))
                        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                            g.DrawString(mark, fLabel, b, new RectangleF(x + 28 + slide, ly + 1, 18, 18), sf);
                        using (var b = new SolidBrush(A(Theme.Mix(Theme.Ink, Theme.InkSoft, 0.35f), la))) g.DrawString(l.Text, fLog, b, new RectangleF(x + 56 + slide, ly, lineW, heights[i]));
                    }
                    ly += heights[i];
                }
                g.Restore(saved);

                if (toastLog.OutputPath != null)
                {
                    toastOpen = new RectangleF(x + tw - 184, y + th - 50, 160, 34);
                    using (var bp = Art.RoundRect(toastOpen, 8))
                    using (var b = new SolidBrush(openHot ? Theme.Mix(Theme.Accent, Color.White, 0.15f) : Theme.Accent))
                    {
                        g.FillPath(b, bp);
                        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        using (var tb = new SolidBrush(Theme.Dark ? Color.FromArgb(6, 20, 40) : Color.White)) g.DrawString("Show in folder", fLogB, tb, toastOpen, sf);
                    }
                }
                else toastOpen = RectangleF.Empty;
                if (content > areaBottom - areaTop)
                    using (var b = new SolidBrush(Theme.InkSoft)) g.DrawString("Scroll for more", fDesc, b, x + 24, y + th - 42);
            }
        }

        // ---------------------------------------------------------- busy + drag overlays
        void DrawBusy(Graphics g, int W, int H)
        {
            float ba = busyAnim;
            using (var b = new SolidBrush(Color.FromArgb((int)(110 * ba), 0, 8, 20))) g.FillRectangle(b, 0, 0, W, H);
            float pw = 320, ph = 118;
            var r = new RectangleF((W - pw) / 2, (H - ph) / 2 + (1 - ba) * 20, pw, ph);
            using (var p = Art.RoundRect(r, 12)) using (var b = new SolidBrush(A(Theme.PanelSolid, ba))) g.FillPath(b, p);
            var wpts = new List<PointF>();
            for (float x = r.X + 24; x <= r.Right - 24; x += 4) wpts.Add(new PointF(x, r.Y + 80 + 4 * (float)Math.Sin((x - r.X) / 22 - T * 4)));
            using (var pen = new Pen(A(Theme.Accent, ba), 2.5f) { LineJoin = LineJoin.Round }) g.DrawCurve(pen, wpts.ToArray());
            float bx = r.X + 30 + ((T * 70) % (pw - 72));
            float ph2 = (bx + 14 - r.X) / 22 - T * 4;
            var st = g.Save();
            g.TranslateTransform(bx + 14, r.Y + 78 + 4 * (float)Math.Sin(ph2));
            g.RotateTransform((float)Math.Cos(ph2) * 10);
            using (var b = new SolidBrush(A(Color.FromArgb(240, 120, 60), ba))) g.FillPolygon(b, new[] { new PointF(-13, -6), new PointF(13, -6), new PointF(8, 2), new PointF(-8, 2) });
            using (var b = new SolidBrush(A(Theme.L(255, 205, 70, 225, 232, 255), ba))) g.FillPolygon(b, new[] { new PointF(0, -24), new PointF(0, -8), new PointF(11, -8) });
            using (var pen = new Pen(A(Theme.Ink, ba), 1.4f)) g.DrawLine(pen, 0, -24, 0, -6);
            g.Restore(st);
            using (var b = new SolidBrush(A(Theme.Ink, ba)))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center })
                g.DrawString("Working on it: " + busyText, fCard, b, new RectangleF(r.X, r.Y + 22, pw, 26), sf);
        }

        void DrawDrag(Graphics g, int W, int H)
        {
            float da = dragAnim;
            using (var b = new SolidBrush(Color.FromArgb((int)(170 * da), Theme.L(8, 90, 160, 4, 10, 26)))) g.FillRectangle(b, 0, 0, W, H);
            var r = new RectangleF(28, 28, W - 56, H - 56);
            using (var p = Art.RoundRect(r, 14))
            using (var pen = new Pen(A(Theme.L(255, 255, 255, 120, 220, 255), da), 2) { DashStyle = DashStyle.Dash, DashOffset = T * 6 }) g.DrawPath(pen, p);
            float bob = (float)Math.Sin(T * 4) * 6;
            Art.DrawWaveIcon(g, new RectangleF(W / 2f - 44, H / 2f - 104 + bob, 88, 88));
            using (var b = new SolidBrush(A(Color.White, da)))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center })
            {
                g.DrawString("Drop to Auto-Fix", fBig, b, new RectangleF(0, H / 2f + 6, W, 44), sf);
                g.DrawString("Each pack is fixed and saved as a new _fixed.zip next to the original.", fSub, b, new RectangleF(0, H / 2f + 50, W, 26), sf);
            }
        }
    }

    // ------------------------------------------------------------------ themed dialogs
    static class Ask
    {
        static Color Bg { get { return Theme.Dark ? Color.FromArgb(17, 23, 37) : Color.FromArgb(246, 250, 253); } }
        static Color Fg { get { return Theme.Dark ? Color.FromArgb(232, 240, 252) : Color.FromArgb(14, 42, 66); } }
        static Color Field { get { return Theme.Dark ? Color.FromArgb(28, 36, 54) : Color.White; } }
        static Color Acc { get { return Theme.Dark ? Color.FromArgb(92, 206, 255) : Color.FromArgb(16, 132, 214); } }

        static Form MakeForm(string title, int w, int h)
        {
            var f = new Form
            {
                Text = title, ClientSize = new Size(w, h), FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterParent,
                BackColor = Bg, ForeColor = Fg, Font = new Font("Segoe UI", 10f), ShowInTaskbar = false
            };
            try { f.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            f.HandleCreated += (s, e) => Theme.ApplyTitleBar(f);
            return f;
        }

        static Button MakeButton(string text, bool primary)
        {
            var b = new Button { Text = text, FlatStyle = FlatStyle.Flat, Height = 34, Width = 110, Cursor = Cursors.Hand };
            b.FlatAppearance.BorderSize = primary ? 0 : 1;
            b.FlatAppearance.BorderColor = Theme.Dark ? Color.FromArgb(60, 72, 96) : Color.FromArgb(200, 215, 228);
            b.BackColor = primary ? Acc : Field;
            b.ForeColor = primary ? (Theme.Dark ? Color.FromArgb(6, 20, 40) : Color.White) : Fg;
            return b;
        }

        static void AddOkCancel(Form f, int y)
        {
            var ok = MakeButton("OK", true); ok.DialogResult = DialogResult.OK; ok.Location = new Point(f.ClientSize.Width - 240, y);
            var cancel = MakeButton("Cancel", false); cancel.DialogResult = DialogResult.Cancel; cancel.Location = new Point(f.ClientSize.Width - 122, y);
            f.Controls.Add(ok); f.Controls.Add(cancel);
            f.AcceptButton = ok; f.CancelButton = cancel;
        }

        // layout is written at 96 DPI; scale it to the real display before showing
        static DialogResult Show(Form f, IWin32Window owner)
        {
            if (Math.Abs(Theme.S - 1) > 0.01f) f.Scale(new SizeF(Theme.S, Theme.S));
            return f.ShowDialog(owner);
        }

        public static string Text(IWin32Window owner, string title, string prompt, string initial)
        {
            using (var f = MakeForm(title, 520, 172))
            {
                f.Controls.Add(new Label { Text = prompt, Location = new Point(16, 14), Size = new Size(490, 40), ForeColor = Fg });
                var tb = new TextBox { Text = initial, Location = new Point(16, 62), Width = 488, BackColor = Field, ForeColor = Fg, BorderStyle = BorderStyle.FixedSingle };
                f.Controls.Add(tb);
                AddOkCancel(f, 120);
                return Show(f, owner) == DialogResult.OK ? tb.Text : null;
            }
        }

        public static int Choice(IWin32Window owner, string title, string prompt, List<string> options, int def, string checkText, out bool check)
        {
            check = false;
            using (var f = MakeForm(title, 520, checkText != null ? 204 : 168))
            {
                f.Controls.Add(new Label { Text = prompt, Location = new Point(16, 14), Size = new Size(490, 24), ForeColor = Fg });
                var cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Location = new Point(16, 46), Width = 488, MaxDropDownItems = 16, BackColor = Field, ForeColor = Fg };
                cb.Items.AddRange(options.ToArray());
                cb.SelectedIndex = def;
                f.Controls.Add(cb);
                CheckBox chk = null;
                if (checkText != null)
                {
                    chk = new CheckBox { Text = checkText, Location = new Point(16, 88), AutoSize = true, ForeColor = Fg, FlatStyle = FlatStyle.Flat };
                    f.Controls.Add(chk);
                }
                AddOkCancel(f, f.ClientSize.Height - 50);
                if (Show(f, owner) != DialogResult.OK) return -1;
                check = chk != null && chk.Checked;
                return cb.SelectedIndex;
            }
        }

        public static List<string> Order(IWin32Window owner, string title, string prompt, List<string> items)
        {
            using (var f = MakeForm(title, 560, 364))
            {
                f.Controls.Add(new Label { Text = prompt, Location = new Point(16, 12), Size = new Size(530, 40), ForeColor = Fg });
                var lb = new ListBox { Location = new Point(16, 58), Size = new Size(410, 234), IntegralHeight = false, BackColor = Field, ForeColor = Fg, BorderStyle = BorderStyle.FixedSingle };
                foreach (var i in items) lb.Items.Add(new Item(i));
                lb.SelectedIndex = 0;
                f.Controls.Add(lb);
                var up = MakeButton("Move up", false); up.Location = new Point(436, 58);
                var down = MakeButton("Move down", false); down.Location = new Point(436, 98);
                up.Click += (s, e) => Move(lb, -1);
                down.Click += (s, e) => Move(lb, 1);
                f.Controls.Add(up); f.Controls.Add(down);
                f.Controls.Add(new Label { Text = "Top = highest priority", Location = new Point(436, 144), Size = new Size(118, 40), ForeColor = Theme.Dark ? Color.FromArgb(140, 158, 188) : Color.FromArgb(78, 108, 132) });
                AddOkCancel(f, 310);
                if (Show(f, owner) != DialogResult.OK) return null;
                return lb.Items.Cast<Item>().Select(x => x.Path).ToList();
            }
        }

        static void Move(ListBox lb, int d)
        {
            int i = lb.SelectedIndex, j = i + d;
            if (i < 0 || j < 0 || j >= lb.Items.Count) return;
            var it = lb.Items[i];
            lb.Items.RemoveAt(i);
            lb.Items.Insert(j, it);
            lb.SelectedIndex = j;
        }

        class Item { public string Path; public Item(string p) { Path = p; } public override string ToString() { return System.IO.Path.GetFileName(Path); } }
    }
}
