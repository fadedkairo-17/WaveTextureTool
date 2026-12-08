// WaveTextureTool - small layer for things that differ between Windows and Linux (Mono)
// Made by fadedkairo - https://github.com/fadedkairo-17
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace WaveTextureTool
{
    static class Platform
    {
        public static bool IsUnix
        {
            get { var p = Environment.OSVersion.Platform; return p == PlatformID.Unix || p == PlatformID.MacOSX || (int)p == 128; }
        }

        // ---------- fonts
        static string sans, semi;
        static bool hasSegoe;

        static void PickFonts()
        {
            if (sans != null) return;
            var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try { using (var fc = new InstalledFontCollection()) foreach (var f in fc.Families) installed.Add(f.Name); } catch { }
            hasSegoe = installed.Contains("Segoe UI");
            if (hasSegoe) { sans = "Segoe UI"; semi = installed.Contains("Segoe UI Semibold") ? "Segoe UI Semibold" : "Segoe UI"; return; }
            foreach (var n in new[] { "Inter", "Noto Sans", "Cantarell", "Ubuntu", "Fira Sans", "DejaVu Sans", "Liberation Sans" })
                if (installed.Contains(n)) { sans = semi = n; return; }
            sans = semi = FontFamily.GenericSansSerif.Name;
        }

        // px = size in pixels, bold = the "semibold" weight used for titles
        public static Font UI(float px, bool bold)
        {
            PickFonts();
            if (hasSegoe) return new Font(bold ? semi : sans, px, FontStyle.Regular, GraphicsUnit.Pixel);
            return new Font(bold ? semi : sans, px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        }

        public static Font Glyphs(float px)
        {
            // Windows draws emoji outlines from Segoe UI Emoji; Linux uses plain symbol glyphs (see Glyph()).
            if (!IsUnix) return new Font("Segoe UI Emoji", px, FontStyle.Regular, GraphicsUnit.Pixel);
            return new Font("DejaVu Sans", px, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        // dialog font in points, so it scales with the display like normal Windows text
        public static Font DialogFont()
        {
            PickFonts();
            return new Font(sans, 10f, FontStyle.Regular, GraphicsUnit.Point);
        }

        // Linux fonts rarely render emoji through libgdiplus, so cards get plain symbols there.
        static readonly Dictionary<string, string> linuxGlyphs = new Dictionary<string, string>
        {
            { "Auto-Fix Everything", "✦" }, { "Unwrap Extra Folder", "⇧" }, { "Fix Eating & Items", "♥" },
            { "Fix Texture Glitches", "▦" }, { "Combine Packs", "⇄" }, { "Change Version", "#" },
            { "Edit Description", "✎" }, { "Set Pack Icon", "▣" }, { "Health Check", "⚕" },
            { "Clean Up Files", "♻" }, { "Resize Textures", "⤢" }, { "Folder to Pack", "▶" }
        };

        public static string Glyph(string windows, string title)
        {
            string g;
            return IsUnix && linuxGlyphs.TryGetValue(title, out g) ? g : windows;
        }

        // ---------- app icon
        public static Icon AppIcon()
        {
            try
            {
                if (!IsUnix) return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                string ico = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "WaveTextureTool.ico");
                if (File.Exists(ico)) return new Icon(ico);
            }
            catch { }
            return null;
        }

        // ---------- open things
        public static void OpenUrl(string url)
        {
            try
            {
                if (IsUnix) Process.Start(new ProcessStartInfo("xdg-open", "\"" + url + "\"") { UseShellExecute = false });
                else Process.Start(url);
            }
            catch { }
        }

        public static void ShowInFolder(string file)
        {
            try
            {
                if (IsUnix)
                {
                    // try to highlight the file in the file manager, otherwise just open its folder
                    if (!Run("dbus-send", "--session --dest=org.freedesktop.FileManager1 --type=method_call /org/freedesktop/FileManager1 org.freedesktop.FileManager1.ShowItems array:string:\"file://" + file + "\" string:\"\""))
                        Process.Start(new ProcessStartInfo("xdg-open", "\"" + Path.GetDirectoryName(file) + "\"") { UseShellExecute = false });
                }
                else Process.Start("explorer.exe", "/select,\"" + file + "\"");
            }
            catch { }
        }

        static bool Run(string exe, string args)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true }))
                {
                    p.WaitForExit(4000);
                    return p.HasExited && p.ExitCode == 0;
                }
            }
            catch { return false; }
        }

        static string Capture(string exe, string args, out int code)
        {
            code = -1;
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true }))
                {
                    string o = p.StandardOutput.ReadToEnd();
                    p.WaitForExit();
                    code = p.ExitCode;
                    return o;
                }
            }
            catch { return null; }
        }

        // ---------- dark mode detection for Linux desktops
        public static bool? LinuxPrefersDark()
        {
            if (!IsUnix) return null;
            int code;
            string s = Capture("gsettings", "get org.gnome.desktop.interface color-scheme", out code);
            if (code == 0 && s != null && s.Contains("dark")) return true;
            string gtk = Environment.GetEnvironmentVariable("GTK_THEME");
            if (gtk != null && gtk.ToLowerInvariant().Contains("dark")) return true;
            s = Capture("gsettings", "get org.gnome.desktop.interface gtk-theme", out code);
            if (code == 0 && s != null && s.ToLowerInvariant().Contains("dark")) return true;
            try
            {
                string kde = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "kdeglobals");
                if (File.Exists(kde) && File.ReadAllText(kde).ToLowerInvariant().Contains("colorscheme=breezedark")) return true;
            }
            catch { }
            return code == 0 ? (bool?)false : null;
        }

        // ---------- native file pickers on Linux (zenity / kdialog), WinForms dialogs otherwise
        static string Has(string exe)
        {
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':'))
                try { if (dir.Length > 0 && File.Exists(Path.Combine(dir, exe))) return exe; } catch { }
            return null;
        }

        public static string[] PickFiles(IWin32Window owner, string title, bool multi, bool images)
        {
            if (IsUnix)
            {
                int code; string o = null;
                if (Has("zenity") != null)
                {
                    string filter = images ? "--file-filter=\"Images | *.png *.jpg *.jpeg *.gif *.bmp\"" : "--file-filter=\"Texture packs (zip) | *.zip *.ZIP\"";
                    o = Capture("zenity", "--file-selection --title=\"" + title.Replace("\"", "'") + "\" " + (multi ? "--multiple --separator=\"\n\" " : "") + filter + " --file-filter=\"All files | *\"", out code);
                    if (code != 0) return null;
                }
                else if (Has("kdialog") != null)
                {
                    o = Capture("kdialog", "--title \"" + title.Replace("\"", "'") + "\" --getopenfilename . \"" + (images ? "*.png *.jpg *.jpeg *.gif *.bmp" : "*.zip") + "\" " + (multi ? "--multiple --separate-output" : ""), out code);
                    if (code != 0) return null;
                }
                if (o != null)
                {
                    var files = o.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
                    return files.Length > 0 ? files : null;
                }
            }
            using (var d = new OpenFileDialog { Title = title, Multiselect = multi,
                Filter = images ? "Images|*.png;*.jpg;*.jpeg;*.gif;*.bmp|All files|*.*" : "Texture packs (*.zip)|*.zip|All files (*.*)|*.*" })
                return d.ShowDialog(owner) == DialogResult.OK ? d.FileNames : null;
        }

        public static string PickFolder(IWin32Window owner, string title)
        {
            if (IsUnix)
            {
                int code;
                if (Has("zenity") != null)
                {
                    string o = Capture("zenity", "--file-selection --directory --title=\"" + title.Replace("\"", "'") + "\"", out code);
                    return code == 0 && o != null && o.Trim().Length > 0 ? o.Trim() : null;
                }
                if (Has("kdialog") != null)
                {
                    string o = Capture("kdialog", "--title \"" + title.Replace("\"", "'") + "\" --getexistingdirectory .", out code);
                    return code == 0 && o != null && o.Trim().Length > 0 ? o.Trim() : null;
                }
            }
            using (var d = new FolderBrowserDialog { Description = title })
                return d.ShowDialog(owner) == DialogResult.OK ? d.SelectedPath : null;
        }

        // Drag-and-drop on Linux can hand over file:// URIs instead of paths
        public static string[] DroppedPaths(IDataObject data)
        {
            var list = new List<string>();
            var arr = data.GetData(DataFormats.FileDrop) as string[];
            if (arr != null) list.AddRange(arr);
            else
            {
                var text = data.GetData(DataFormats.Text) as string;
                if (text != null) list.AddRange(text.Split('\n'));
            }
            return list.Select(s => s.Trim().TrimEnd('\r'))
                       .Where(s => s.Length > 0)
                       .Select(s => s.StartsWith("file://") ? Uri.UnescapeDataString(new Uri(s).LocalPath) : s)
                       .ToArray();
        }
    }
}
