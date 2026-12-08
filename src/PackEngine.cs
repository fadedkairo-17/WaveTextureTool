// WaveTextureTool - pack engine (all the actual fixing logic)
// Made by fadedkairo - https://github.com/fadedkairo-17
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace WaveTextureTool
{
    public enum LogKind { Head, Fix, Warn, Info, Ok }

    public class LogLine { public LogKind Kind; public string Text; public LogLine(LogKind k, string t) { Kind = k; Text = t; } }

    public class Log
    {
        public List<LogLine> Lines = new List<LogLine>();
        public string OutputPath;
        public int Fixes, Warnings;
        public void Head(string t) { Lines.Add(new LogLine(LogKind.Head, t)); }
        public void Fix(string t) { Fixes++; Lines.Add(new LogLine(LogKind.Fix, t)); }
        public void Warn(string t) { Warnings++; Lines.Add(new LogLine(LogKind.Warn, t)); }
        public void Info(string t) { Lines.Add(new LogLine(LogKind.Info, t)); }
        public void Ok(string t) { Lines.Add(new LogLine(LogKind.Ok, t)); }
        public override string ToString()
        {
            var sb = new StringBuilder();
            foreach (var l in Lines) sb.AppendLine((l.Kind == LogKind.Head ? "== " : "  [" + l.Kind + "] ") + l.Text);
            return sb.ToString();
        }
    }

    // ------------------------------------------------------------------ Pack
    public class Pack
    {
        public Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        public string Source;

        public static Pack Load(string path)
        {
            var p = new Pack();
            p.Source = path;
            if (Directory.Exists(path))
            {
                string root = Path.GetFullPath(path).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                    p.Files[f.Substring(root.Length).Replace('\\', '/')] = File.ReadAllBytes(f);
            }
            else
            {
                using (var z = ZipFile.OpenRead(path))
                    foreach (var e in z.Entries)
                    {
                        string n = e.FullName.Replace('\\', '/').TrimStart('/');
                        if (n.Length == 0 || n.EndsWith("/") || n.StartsWith("../") || n.Contains("/../")) continue;
                        using (var s = e.Open())
                        using (var ms = new MemoryStream()) { s.CopyTo(ms); p.Files[n] = ms.ToArray(); }
                    }
            }
            return p;
        }

        public void Save(string outPath)
        {
            if (File.Exists(outPath)) File.Delete(outPath);
            using (var z = ZipFile.Open(outPath, ZipArchiveMode.Create))
                foreach (var k in Files.Keys.OrderBy(k => k == "pack.mcmeta" ? 0 : k == "pack.png" ? 1 : 2).ThenBy(k => k, StringComparer.Ordinal))
                {
                    var e = z.CreateEntry(k, CompressionLevel.Optimal);
                    using (var s = e.Open()) s.Write(Files[k], 0, Files[k].Length);
                }
        }

        public bool Rename(string a, string b)
        {
            if (a == b) return true;
            if (Files.ContainsKey(b)) return false;
            Files[b] = Files[a];
            Files.Remove(a);
            return true;
        }
    }

    // ------------------------------------------------------------------ JSON helpers
    public static class Json
    {
        public static JavaScriptSerializer JS = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 512 };

        public static string Decode(byte[] d) { return new UTF8Encoding(false).GetString(d).TrimStart('﻿'); }

        public static string Loosen(string s)
        {
            s = s.Replace('“', '"').Replace('”', '"');
            s = Regex.Replace(s, @"(?m)^\s*//.*$", "");
            s = Regex.Replace(s, @"/\*.*?\*/", "", RegexOptions.Singleline);
            s = Regex.Replace(s, @",(\s*[}\]])", "$1");
            return s;
        }

        // returns null if unparseable; repaired = needed loosening
        public static object Parse(byte[] data, out bool repaired)
        {
            repaired = false;
            string s = Decode(data);
            if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF) repaired = true;
            try { return JS.DeserializeObject(s); } catch { }
            try { var o = JS.DeserializeObject(Loosen(s)); repaired = true; return o; } catch { }
            return null;
        }

        public static object Parse(byte[] data) { bool r; return Parse(data, out r); }

        public static byte[] Bytes(object o) { return new UTF8Encoding(false).GetBytes(Pretty(o, 0) + "\n"); }

        public static string Pretty(object o, int ind)
        {
            string pad = new string(' ', ind * 2), pad2 = new string(' ', (ind + 1) * 2);
            var d = o as IDictionary<string, object>;
            if (d != null)
            {
                if (d.Count == 0) return "{}";
                return "{\n" + string.Join(",\n", d.Select(kv => pad2 + JS.Serialize(kv.Key) + ": " + Pretty(kv.Value, ind + 1))) + "\n" + pad + "}";
            }
            if (o == null) return "null";
            if (o is string) return JS.Serialize((string)o);
            if (o is bool) return (bool)o ? "true" : "false";
            var arr = o as System.Collections.IEnumerable;
            if (arr != null)
            {
                var items = arr.Cast<object>().ToList();
                if (items.Count == 0) return "[]";
                if (items.All(x => x == null || x is bool || x is int || x is long || x is decimal || x is double))
                    return "[" + string.Join(", ", items.Select(x => Pretty(x, 0))) + "]";
                return "[\n" + string.Join(",\n", items.Select(x => pad2 + Pretty(x, ind + 1))) + "\n" + pad + "]";
            }
            return Convert.ToString(o, CultureInfo.InvariantCulture);
        }

        public static Dictionary<string, object> Obj(object o) { return o as Dictionary<string, object>; }
    }

    // ------------------------------------------------------------------ Tools
    public static class Tools
    {
        public class Version { public string Label; public double Format; public Version(string l, double f) { Label = l; Format = f; } }

        // Source: minecraft.wiki/w/Pack_format (resource pack formats, releases)
        public static readonly Version[] Versions = {
            new Version("26.3", 97.1), new Version("26.2", 88.0), new Version("26.1 - 26.1.2", 84.0),
            new Version("1.21.11", 75.0), new Version("1.21.9 - 1.21.10", 69.0),
            new Version("1.21.7 - 1.21.8", 64), new Version("1.21.6", 63), new Version("1.21.5", 55),
            new Version("1.21.4", 46), new Version("1.21.2 - 1.21.3", 42), new Version("1.21 - 1.21.1", 34),
            new Version("1.20.5 - 1.20.6", 32), new Version("1.20.3 - 1.20.4", 22), new Version("1.20.2", 18),
            new Version("1.20 - 1.20.1", 15), new Version("1.19.4", 13), new Version("1.19.3", 12),
            new Version("1.19 - 1.19.2", 9), new Version("1.18 - 1.18.2", 8), new Version("1.17 - 1.17.1", 7),
            new Version("1.16.2 - 1.16.5", 6), new Version("1.15 - 1.16.1", 5), new Version("1.13 - 1.14.4", 4),
            new Version("1.11 - 1.12.2", 3), new Version("1.9 - 1.10.2", 2), new Version("1.6.1 - 1.8.9", 1)
        };

        public static string VersionName(double f)
        {
            foreach (var v in Versions) if (Math.Abs(v.Format - f) < 0.001 || (Math.Floor(v.Format) == Math.Floor(f) && f >= 69)) return v.Label;
            return "unknown version";
        }

        static string Leaf(string k) { return k.Substring(k.LastIndexOf('/') + 1); }
        static int Depth(string k) { return k.Count(c => c == '/'); }

        public static bool IsJunk(string k)
        {
            string leaf = Leaf(k);
            return k.StartsWith("__MACOSX/") || leaf == ".DS_Store" || leaf.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase)
                || leaf.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) || leaf.StartsWith("._")
                || k.StartsWith(".git/") || k.Contains("/.git/") || k.StartsWith(".idea/") || k.StartsWith(".vscode/");
        }

        // ---------- pack.mcmeta reading
        public static double GetFormat(Pack p)
        {
            byte[] b;
            if (!p.Files.TryGetValue("pack.mcmeta", out b)) return -1;
            var root = Json.Obj(Json.Parse(b));
            if (root == null || !root.ContainsKey("pack")) return -1;
            var pk = Json.Obj(root["pack"]);
            if (pk == null) return -1;
            object f;
            if (pk.TryGetValue("pack_format", out f)) { double d; if (TryNum(f, out d)) return d; }
            if (pk.TryGetValue("min_format", out f)) { double d; if (TryNum(f, out d)) return d; }
            return -1;
        }

        static bool TryNum(object f, out double d)
        {
            d = -1;
            var arr = f as object[];
            if (arr != null && arr.Length > 0) f = arr[0];
            try { d = Convert.ToDouble(f, CultureInfo.InvariantCulture); return true; } catch { return false; }
        }

        // ---------- 1. Unwrap extra folder
        public static string FindRoot(Pack p)
        {
            string best = null; int bd = int.MaxValue;
            foreach (var k in p.Files.Keys)
            {
                if (IsJunk(k)) continue;
                string leaf = Leaf(k);
                if (leaf.Equals("pack.mcmeta", StringComparison.OrdinalIgnoreCase) && Depth(k) < bd) { bd = Depth(k); best = k.Substring(0, k.Length - leaf.Length); }
            }
            if (best != null) return best;
            foreach (var k in p.Files.Keys)
            {
                if (IsJunk(k)) continue;
                int i = k.StartsWith("assets/") ? 0 : k.IndexOf("/assets/", StringComparison.Ordinal) + 1;
                if (i < 0 || (i == 0 && !k.StartsWith("assets/"))) continue;
                string pre = k.Substring(0, i);
                if (Depth(pre) < bd) { bd = Depth(pre); best = pre; }
            }
            return best;
        }

        public static void Unwrap(Pack p, Log log, bool quiet)
        {
            string prefix = FindRoot(p);
            if (prefix == null) { if (!quiet) log.Warn("Couldn't find a pack.mcmeta or an assets folder, so the layout was left alone."); return; }
            if (prefix == "") { if (!quiet) log.Ok("Folder layout is already correct (pack.mcmeta is at the top)."); return; }
            var nf = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            int dropped = 0;
            foreach (var kv in p.Files)
            {
                if (kv.Key.StartsWith(prefix, StringComparison.Ordinal)) { string r = kv.Key.Substring(prefix.Length); if (r.Length > 0) nf[r] = kv.Value; }
                else if (!IsJunk(kv.Key)) dropped++;
            }
            p.Files = nf;
            log.Fix("Removed the extra wrapper folder \"" + prefix.TrimEnd('/') + "\"" + (dropped > 0 ? " (dropped " + dropped + " stray files outside it)" : "") + ".");
        }

        // ---------- 2. Junk files
        public static void CleanJunk(Pack p, Log log, bool quiet)
        {
            var junk = p.Files.Keys.Where(IsJunk).ToList();
            foreach (var k in junk) p.Files.Remove(k);
            if (junk.Count > 0) log.Fix("Removed " + junk.Count + " junk files (__MACOSX, .DS_Store, Thumbs.db, etc).");
            else if (!quiet) log.Ok("No junk files found.");
        }

        static void FixCaseOf(Pack p, string name, Log log)
        {
            if (p.Files.ContainsKey(name)) return;
            var k = p.Files.Keys.FirstOrDefault(x => x.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (k != null && p.Rename(k, name)) log.Fix("Renamed \"" + k + "\" to \"" + name + "\" (Minecraft needs lowercase).");
        }

        // ---------- 3. pack.mcmeta repair
        public static Dictionary<string, object> RepairMcmeta(Pack p, Log log, double defaultFormat)
        {
            FixCaseOf(p, "pack.mcmeta", log);
            FixCaseOf(p, "pack.png", log);
            Dictionary<string, object> root = null;
            byte[] b;
            if (p.Files.TryGetValue("pack.mcmeta", out b))
            {
                bool repaired;
                root = Json.Obj(Json.Parse(b, out repaired));
                if (root == null) log.Fix("pack.mcmeta was broken beyond repair, so I wrote a fresh one.");
                else if (repaired) log.Fix("Repaired broken JSON in pack.mcmeta (hidden BOM, stray commas, comments or curly quotes).");
            }
            else log.Fix("pack.mcmeta was missing, so I created one.");

            if (root == null) root = new Dictionary<string, object>();
            var pk = root.ContainsKey("pack") ? Json.Obj(root["pack"]) : null;
            if (pk == null)
            {
                var alt = root.Keys.FirstOrDefault(x => x.Equals("pack", StringComparison.OrdinalIgnoreCase));
                pk = alt != null ? Json.Obj(root[alt]) : null;
                if (alt != null) root.Remove(alt);
                if (pk == null) pk = new Dictionary<string, object>();
                root["pack"] = pk;
            }
            object pf;
            if (pk.TryGetValue("pack_format", out pf) && pf is string)
            {
                double n;
                if (double.TryParse((string)pf, NumberStyles.Float, CultureInfo.InvariantCulture, out n)) { pk["pack_format"] = (int)n; log.Fix("pack_format was written as text, so I turned it into a number."); }
                else pk.Remove("pack_format");
            }
            if (!pk.ContainsKey("pack_format") && !pk.ContainsKey("min_format"))
            {
                double guess = defaultFormat;
                if (p.Files.Keys.Any(k => Regex.IsMatch(k, @"^assets/[^/]+/textures/(blocks|items)/"))) guess = 3;
                SetFormat(pk, guess, false);
                log.Fix("Added a missing pack_format (" + Fmt(guess) + ", Minecraft " + VersionName(guess) + ").");
            }
            if (!pk.ContainsKey("description")) { pk["description"] = "Fixed with WaveTextureTool"; log.Fix("Added a missing description."); }
            p.Files["pack.mcmeta"] = Json.Bytes(root);
            return root;
        }

        public static string Fmt(double f) { return f == Math.Floor(f) && f < 69 ? ((int)f).ToString() : f.ToString("0.0", CultureInfo.InvariantCulture); }

        static object FmtValue(double f)
        {
            int major = (int)Math.Floor(f);
            int minor = (int)Math.Round((f - major) * 10);
            if (minor == 0) return major;
            return new object[] { major, minor };
        }

        public static void SetFormat(Dictionary<string, object> pk, double f, bool wide)
        {
            pk.Remove("supported_formats"); pk.Remove("min_format"); pk.Remove("max_format");
            int major = (int)Math.Floor(f);
            pk["pack_format"] = major;
            if (f >= 69)
            {
                pk["min_format"] = FmtValue(f);
                pk["max_format"] = FmtValue(f);
            }
            if (wide)
            {
                // Lets 1.20.2+ accept the pack without the "made for a different version" warning.
                pk["supported_formats"] = new Dictionary<string, object> { { "min_inclusive", Math.Min(major, 18) }, { "max_inclusive", 999 } };
                if (f >= 69) pk["max_format"] = 999;
            }
        }

        // ---------- 4. names: lowercase + legal characters
        public static void FixNames(Pack p, Log log, bool quiet)
        {
            int n = 0, clash = 0;
            foreach (var k in p.Files.Keys.ToList())
            {
                if (!k.StartsWith("assets/")) continue;
                string nk = Regex.Replace(k.ToLowerInvariant(), "[^a-z0-9_./-]", "_");
                if (nk == k) continue;
                if (p.Rename(k, nk)) n++; else clash++;
            }
            if (n > 0) log.Fix("Renamed " + n + " files with capital letters, spaces or symbols (newer Minecraft ignores those files).");
            if (clash > 0) log.Warn(clash + " files couldn't be renamed because a lowercase copy already exists.");
            if (n == 0 && clash == 0 && !quiet) log.Ok("All file names are already valid.");
        }

        // ---------- 5. 1.12 -> 1.13+ folder names
        public static void ModernizeFolders(Pack p, Log log, bool quiet)
        {
            int n = 0;
            var rx = new Regex(@"^(assets/[^/]+/(?:textures|models)/)(blocks|items)/");
            foreach (var k in p.Files.Keys.ToList())
            {
                var m = rx.Match(k);
                if (!m.Success) continue;
                string nk = m.Groups[1].Value + (m.Groups[2].Value == "blocks" ? "block/" : "item/") + k.Substring(m.Length);
                if (p.Rename(k, nk)) n++;
            }
            if (n > 0) log.Fix("Moved " + n + " files from old 'blocks/'/'items/' folders to 'block/'/'item/' (1.13+ names).");
            else if (!quiet) log.Ok("Folder names are already in the 1.13+ style.");
        }

        // ---------- 6. model JSON references (purple/black eating particles etc)
        public static void FixModelRefs(Pack p, Log log, bool modern, bool itemsOnly, bool quiet)
        {
            int changed = 0, broken = 0;
            var plural = new Regex(@"^((?:[a-z0-9_.-]+:)?)(blocks|items)/");
            foreach (var k in p.Files.Keys.ToList())
            {
                if (!Regex.IsMatch(k, @"^assets/[^/]+/models/.+\.json$")) continue;
                if (itemsOnly && !Regex.IsMatch(k, @"/models/items?/")) continue;
                bool repaired;
                var root = Json.Obj(Json.Parse(p.Files[k], out repaired));
                if (root == null) { broken++; log.Warn("Model has broken JSON and couldn't be read: " + k); continue; }
                bool dirty = repaired;
                Func<string, string> fixRef = v =>
                {
                    if (v.StartsWith("#")) return v;
                    string nv = v.ToLowerInvariant().Replace('\\', '/');
                    if (modern) nv = plural.Replace(nv, mm => mm.Groups[1].Value + (mm.Groups[2].Value == "blocks" ? "block/" : "item/"));
                    return nv;
                };
                var tex = Json.Obj(root.ContainsKey("textures") ? root["textures"] : null);
                if (tex != null)
                    foreach (var key in tex.Keys.ToList())
                    {
                        var s = tex[key] as string;
                        if (s == null) continue;
                        string ns = fixRef(s);
                        if (ns != s) { tex[key] = ns; dirty = true; }
                    }
                var parent = root.ContainsKey("parent") ? root["parent"] as string : null;
                if (parent != null && !parent.StartsWith("builtin/"))
                {
                    string np = fixRef(parent);
                    if (np != parent) { root["parent"] = np; dirty = true; }
                }
                if (dirty) { p.Files[k] = Json.Bytes(root); changed++; }
            }
            if (changed > 0) log.Fix("Fixed texture paths in " + changed + " model files (wrong paths show as purple/black, including eating particles).");
            else if (!quiet && broken == 0) log.Ok("Model files all point at valid-looking texture paths.");
        }

        // ---------- 7. image fixes
        static bool IsPng(byte[] d) { return d.Length > 8 && d[0] == 0x89 && d[1] == 0x50 && d[2] == 0x4E && d[3] == 0x47; }

        static Bitmap Decode(byte[] data, out PixelFormat original)
        {
            using (var ms = new MemoryStream(data))
            using (var img = Image.FromStream(ms))
            {
                original = img.PixelFormat;
                var bmp = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(img, new Rectangle(0, 0, img.Width, img.Height), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel);
                }
                return bmp;
            }
        }

        static byte[] EncodePng(Bitmap b) { using (var ms = new MemoryStream()) { b.Save(ms, ImageFormat.Png); return ms.ToArray(); } }

        static Bitmap Canvas(Bitmap src, int w, int h, int ox, int oy)
        {
            var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(src, new Rectangle(ox, oy, src.Width, src.Height), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel);
            }
            return b;
        }

        static Bitmap Scale(Bitmap src, int w, int h)
        {
            var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel);
            }
            return b;
        }

        static bool Pow2(int n) { return n > 0 && (n & (n - 1)) == 0; }

        static byte[] AnimMeta() { return Json.Bytes(new Dictionary<string, object> { { "animation", new Dictionary<string, object> { { "frametime", 2 } } } }); }

        public static void FixTextures(Pack p, Log log, bool itemsOnly, bool quiet)
        {
            int reencoded = 0, notPng = 0, squared = 0, metaAdded = 0, metaFixed = 0, metaRemoved = 0, corrupt = 0, padded = 0, total = 0;
            var texRx = new Regex(@"^assets/[^/]+/textures/");
            foreach (var k in p.Files.Keys.ToList())
            {
                if (!k.EndsWith(".png") || !texRx.IsMatch(k)) continue;
                bool isItem = Regex.IsMatch(k, @"/textures/items?/");
                bool isBlock = Regex.IsMatch(k, @"/textures/blocks?/");
                if (itemsOnly && !isItem) continue;
                total++;
                byte[] data = p.Files[k];
                Bitmap bmp;
                PixelFormat orig;
                try { bmp = Decode(data, out orig); }
                catch
                {
                    corrupt++;
                    p.Files.Remove(k);
                    log.Warn("Removed unreadable/corrupt image " + k + " (the game falls back to the normal texture instead of purple/black).");
                    continue;
                }
                bool changed = false;
                if (!IsPng(data)) { notPng++; changed = true; }
                else if ((orig & PixelFormat.Indexed) != 0 || orig == PixelFormat.Format16bppGrayScale || orig == PixelFormat.Format48bppRgb || orig == PixelFormat.Format64bppArgb || orig == PixelFormat.Format64bppPArgb)
                { reencoded++; changed = true; }

                string meta = k + ".mcmeta";
                bool hasMeta = p.Files.ContainsKey(meta);
                int w = bmp.Width, h = bmp.Height;

                if ((isItem || isBlock) && w != h)
                {
                    if (h > w && h % w == 0)
                    {
                        if (!hasMeta) { p.Files[meta] = AnimMeta(); hasMeta = true; metaAdded++; }
                    }
                    else if (h > w && hasMeta)
                    {
                        int nh = ((h + w - 1) / w) * w;
                        var nb = Canvas(bmp, w, nh, 0, 0); bmp.Dispose(); bmp = nb; changed = true; padded++;
                    }
                    else
                    {
                        int big = Math.Max(w, h), small = Math.Min(w, h);
                        Bitmap nb = (big - small <= Math.Max(1, small / 8))
                            ? Canvas(bmp, small, small, 0, 0)                         // nearly square: trim the extra row/column
                            : Canvas(bmp, big, big, (big - w) / 2, (big - h) / 2);    // pad to a square, centered
                        bmp.Dispose(); bmp = nb; changed = true; squared++;
                    }
                }

                if (hasMeta)
                {
                    bool rep;
                    var mo = Json.Parse(p.Files[meta], out rep);
                    if (mo == null)
                    {
                        if (bmp.Height > bmp.Width && bmp.Height % bmp.Width == 0) { p.Files[meta] = AnimMeta(); metaFixed++; }
                        else { p.Files.Remove(meta); metaRemoved++; }
                    }
                    else if (rep) { p.Files[meta] = Json.Bytes(mo); metaFixed++; }
                }

                if (changed) p.Files[k] = EncodePng(bmp);
                bmp.Dispose();
            }

            // .mcmeta files whose texture doesn't exist
            foreach (var k in p.Files.Keys.ToList())
                if (k.EndsWith(".png.mcmeta") && texRx.IsMatch(k) && !p.Files.ContainsKey(k.Substring(0, k.Length - 7)) && (!itemsOnly || Regex.IsMatch(k, @"/textures/items?/")))
                { p.Files.Remove(k); metaRemoved++; }

            if (notPng > 0) log.Fix(notPng + " textures weren't real PNGs (e.g. renamed JPGs), so I converted them to PNG.");
            if (reencoded > 0) log.Fix("Re-saved " + reencoded + " textures that used odd color formats (indexed/grayscale/16-bit) as normal 32-bit PNGs.");
            if (metaAdded > 0) log.Fix("Added animation info to " + metaAdded + " tall animation strips that had none (they showed up squished or as missing textures).");
            if (squared > 0) log.Fix("Made " + squared + " non-square " + (itemsOnly ? "item" : "block/item") + " textures square (fixes stretched icons and eating particles).");
            if (padded > 0) log.Fix("Padded " + padded + " broken animation strips to a whole number of frames.");
            if (metaFixed > 0) log.Fix("Repaired " + metaFixed + " broken .mcmeta animation files.");
            if (metaRemoved > 0) log.Fix("Removed " + metaRemoved + " leftover/broken .mcmeta files.");
            if (corrupt == 0 && notPng + reencoded + metaAdded + squared + padded + metaFixed + metaRemoved == 0 && !quiet)
                log.Ok("Checked " + total + " " + (itemsOnly ? "item " : "") + "textures, and none had glitches.");
            else if (!quiet) log.Info("Checked " + total + " " + (itemsOnly ? "item " : "") + "textures.");
        }

        // ---------- 8. resize
        public static void ResizeTextures(Pack p, Log log, double factor)
        {
            int n = 0, skipped = 0;
            foreach (var k in p.Files.Keys.ToList())
            {
                if (!k.EndsWith(".png") || !k.StartsWith("assets/") || !k.Contains("/textures/")) continue;
                Bitmap bmp; PixelFormat o;
                try { bmp = Decode(p.Files[k], out o); } catch { skipped++; continue; }
                int nw = (int)(bmp.Width * factor), nh = (int)(bmp.Height * factor);
                if (nw < 1 || nh < 1 || (factor < 1 && (bmp.Width * factor != nw || bmp.Height * factor != nh)) || nw > 8192 || nh > 8192) { skipped++; bmp.Dispose(); continue; }
                using (var nb = Scale(bmp, nw, nh)) p.Files[k] = EncodePng(nb);
                bmp.Dispose();
                n++;
            }
            log.Fix("Resized " + n + " textures to " + (factor >= 1 ? factor + "x" : "1/" + (int)(1 / factor)) + " size (crisp pixel scaling)." + (skipped > 0 ? " Skipped " + skipped + " that couldn't be scaled evenly." : ""));
        }

        // ---------- 9. icon
        public static void SetIcon(Pack p, Log log, string imagePath)
        {
            using (var img = Image.FromFile(imagePath))
            using (var b = new Bitmap(128, 128, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(b))
            {
                g.Clear(Color.Transparent);
                bool pixel = Math.Max(img.Width, img.Height) <= 64;
                g.InterpolationMode = pixel ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = pixel ? PixelOffsetMode.Half : PixelOffsetMode.HighQuality;
                float s = Math.Min(128f / img.Width, 128f / img.Height);
                float w = img.Width * s, h = img.Height * s;
                g.DrawImage(img, (128 - w) / 2, (128 - h) / 2, w, h);
                p.Files["pack.png"] = EncodePng(b);
            }
            log.Fix("Set pack.png to " + Path.GetFileName(imagePath) + " (scaled to 128x128).");
        }

        // ---------- 10. description
        public static void SetDescription(Pack p, Log log, string text)
        {
            var root = RepairMcmeta(p, new Log(), 34);
            var pk = Json.Obj(root["pack"]);
            text = Regex.Replace(text, "&([0-9a-fk-orA-FK-OR])", "§$1").Replace("\\n", "\n");
            pk["description"] = text;
            p.Files["pack.mcmeta"] = Json.Bytes(root);
            log.Fix("Description set to: " + Regex.Replace(text, "§.", ""));
        }

        // ---------- 11. version
        public static void ChangeVersion(Pack p, Log log, double fmt, bool wide)
        {
            var root = RepairMcmeta(p, log, fmt);
            var pk = Json.Obj(root["pack"]);
            double old = GetFormat(p);
            SetFormat(pk, fmt, wide);
            p.Files["pack.mcmeta"] = Json.Bytes(root);
            log.Fix("Pack version changed " + (old > 0 ? "from " + Fmt(old) + " " : "") + "to " + Fmt(fmt) + " (Minecraft " + VersionName(fmt) + ")" + (wide ? ", with a multi-version range." : "."));
            bool legacy = p.Files.Keys.Any(k => Regex.IsMatch(k, @"^assets/[^/]+/textures/(blocks|items)/"));
            if (fmt >= 4 && legacy) log.Warn("This pack still uses old 1.12 folder names. Run 'Auto-Fix Everything' to update them too.");
        }

        // ---------- 12. combine
        static bool Mergeable(string k)
        {
            return Regex.IsMatch(k, @"^assets/[^/]+/lang/[^/]+\.(json|lang)$") || Regex.IsMatch(k, @"^assets/[^/]+/sounds\.json$")
                || Regex.IsMatch(k, @"^assets/[^/]+/atlases/[^/]+\.json$") || Regex.IsMatch(k, @"^assets/[^/]+/font/[^/]+\.json$");
        }

        static byte[] Merge(string k, byte[] lower, byte[] upper)
        {
            if (k.EndsWith(".lang"))
            {
                var map = new Dictionary<string, string>();
                var order = new List<string>();
                foreach (var src in new[] { lower, upper })
                    foreach (var line in Json.Decode(src).Split('\n'))
                    {
                        string l = line.TrimEnd('\r');
                        int i = l.IndexOf('=');
                        string key = i > 0 && !l.StartsWith("#") ? l.Substring(0, i) : "\u0001" + order.Count;
                        if (!map.ContainsKey(key)) order.Add(key);
                        map[key] = l;
                    }
                return new UTF8Encoding(false).GetBytes(string.Join("\n", order.Select(x => map[x])));
            }
            var a = Json.Obj(Json.Parse(lower));
            var b = Json.Obj(Json.Parse(upper));
            if (a == null || b == null) return null;
            if (k.Contains("/atlases/") || k.Contains("/font/"))
            {
                string field = k.Contains("/atlases/") ? "sources" : "providers";
                var la = a.ContainsKey(field) ? a[field] as object[] : null;
                var ub = b.ContainsKey(field) ? b[field] as object[] : null;
                if (la == null || ub == null) return null;
                b[field] = ub.Concat(la).ToArray(); // higher pack first so it wins
                return Json.Bytes(b);
            }
            foreach (var kv in b) a[kv.Key] = kv.Value; // lang/sounds: upper keys win
            return Json.Bytes(a);
        }

        public static Pack Combine(List<string> paths, Log log)
        {
            var result = new Pack();
            int overridden = 0, merged = 0;
            var names = new List<string>();
            for (int i = paths.Count - 1; i >= 0; i--)
            {
                var pk = Pack.Load(paths[i]);
                var quiet = new Log();
                Unwrap(pk, quiet, true);
                CleanJunk(pk, quiet, true);
                names.Insert(0, Path.GetFileNameWithoutExtension(paths[i]));
                foreach (var kv in pk.Files)
                {
                    byte[] existing;
                    if (result.Files.TryGetValue(kv.Key, out existing))
                    {
                        if (Mergeable(kv.Key))
                        {
                            byte[] m = null;
                            try { m = Merge(kv.Key, existing, kv.Value); } catch { }
                            if (m != null) { result.Files[kv.Key] = m; merged++; continue; }
                        }
                        if (kv.Key != "pack.mcmeta" && kv.Key != "pack.png") overridden++;
                    }
                    result.Files[kv.Key] = kv.Value;
                }
                log.Info("Added " + Path.GetFileName(paths[i]) + " (" + pk.Files.Count + " files).");
            }
            var root = RepairMcmeta(result, new Log(), 34);
            Json.Obj(root["pack"])["description"] = "Combined: " + string.Join(" + ", names);
            result.Files["pack.mcmeta"] = Json.Bytes(root);
            log.Fix("Combined " + paths.Count + " packs into one. " + paths.Count + " -> 1, with \"" + names[0] + "\" winning conflicts.");
            if (overridden > 0) log.Info(overridden + " textures/files overlapped; the higher pack's version was kept.");
            if (merged > 0) log.Fix("Smart-merged " + merged + " language/sound/atlas/font files so nothing from either pack is lost.");
            return result;
        }

        // ---------- 13. health check (read only)
        public static void HealthCheck(Pack p, Log log)
        {
            string root = FindRoot(p);
            if (root == null) log.Warn("No pack.mcmeta or assets folder found. This may not be a resource pack.");
            else if (root != "") log.Warn("Pack is inside an extra folder \"" + root.TrimEnd('/') + "\". Minecraft won't see it. (Unwrap or Auto-Fix fixes this.)");
            if (root != null && root != "")
            {
                var copy = new Pack { Files = new Dictionary<string, byte[]>(p.Files, StringComparer.Ordinal) };
                Unwrap(copy, new Log(), true);
                p = copy;
            }

            byte[] mb;
            if (!p.Files.TryGetValue("pack.mcmeta", out mb)) log.Warn("pack.mcmeta is missing.");
            else
            {
                bool rep;
                var o = Json.Obj(Json.Parse(mb, out rep));
                if (o == null) log.Warn("pack.mcmeta is broken JSON. Minecraft will refuse the pack.");
                else if (rep) log.Warn("pack.mcmeta has small JSON mistakes (BOM/commas/comments).");
                double f = GetFormat(p);
                if (f > 0) log.Info("Pack format " + Fmt(f) + ", made for Minecraft " + VersionName(f) + ".");
                else if (o != null) log.Warn("pack.mcmeta has no pack_format.");
                var pk = o != null && o.ContainsKey("pack") ? Json.Obj(o["pack"]) : null;
                if (pk != null && pk.ContainsKey("description") && pk["description"] is string) log.Info("Description: " + Regex.Replace((string)pk["description"], "§.", ""));
            }
            if (!p.Files.ContainsKey("pack.png")) log.Info("No pack.png icon (optional, but it looks nicer in the menu).");

            int junk = p.Files.Keys.Count(IsJunk);
            if (junk > 0) log.Warn(junk + " junk files (__MACOSX / .DS_Store / Thumbs.db).");
            int bad = p.Files.Keys.Count(k => k.StartsWith("assets/") && Regex.IsMatch(k, "[^a-z0-9_./-]"));
            if (bad > 0) log.Warn(bad + " files have capitals/spaces in their names. Newer versions ignore them.");
            double fmt = GetFormat(p);
            int legacy = p.Files.Keys.Count(k => k.EndsWith(".png") && Regex.IsMatch(k, @"^assets/[^/]+/textures/(blocks|items)/"));
            if (legacy > 0 && fmt >= 4) log.Warn(legacy + " textures are in old 1.12 'blocks/'/'items/' folders but the pack says it's for 1.13+.");

            var sizes = new Dictionary<int, int>();
            int textures = 0, unread = 0, stripsNoMeta = 0, nonSquare = 0, notPow2 = 0, odd = 0;
            foreach (var k in p.Files.Keys.Where(k => k.EndsWith(".png") && Regex.IsMatch(k, @"^assets/[^/]+/textures/")))
            {
                textures++;
                bool squareish = Regex.IsMatch(k, @"/textures/(blocks?|items?)/");
                try
                {
                    PixelFormat of;
                    using (var b = Decode(p.Files[k], out of))
                    {
                        if (!IsPng(p.Files[k]) || (of & PixelFormat.Indexed) != 0 || of == PixelFormat.Format16bppGrayScale) odd++;
                        if (!squareish) continue;
                        if (!sizes.ContainsKey(b.Width)) sizes[b.Width] = 0;
                        sizes[b.Width]++;
                        if (b.Height > b.Width && b.Height % b.Width == 0) { if (!p.Files.ContainsKey(k + ".mcmeta")) stripsNoMeta++; }
                        else if (b.Width != b.Height) nonSquare++;
                        if (!Pow2(b.Width)) notPow2++;
                    }
                }
                catch { unread++; }
            }
            log.Info(textures + " textures, " + p.Files.Count + " files total.");
            if (sizes.Count > 0)
            {
                var top = sizes.OrderByDescending(x => x.Value).First().Key;
                log.Info("Resolution: mostly " + top + "x (" + string.Join(", ", sizes.OrderBy(x => x.Key).Select(x => x.Key + "px: " + x.Value)) + ").");
            }
            if (unread > 0) log.Warn(unread + " textures are corrupt/unreadable (show as purple/black).");
            if (odd > 0) log.Warn(odd + " textures use odd formats (fake PNGs, indexed or grayscale colors).");
            if (stripsNoMeta > 0) log.Warn(stripsNoMeta + " animation strips are missing their .mcmeta (squished or missing textures).");
            if (nonSquare > 0) log.Warn(nonSquare + " block/item textures aren't square (stretched icons/eating particles).");
            if (notPow2 > 0) log.Warn(notPow2 + " block/item textures aren't power-of-two sizes (16, 32, 64...). They can look blurry or flicker at a distance.");

            int badModels = 0, pluralRefs = 0;
            foreach (var k in p.Files.Keys.Where(k => Regex.IsMatch(k, @"^assets/[^/]+/models/.+\.json$")))
            {
                var o = Json.Obj(Json.Parse(p.Files[k]));
                if (o == null) { badModels++; continue; }
                var tex = Json.Obj(o.ContainsKey("textures") ? o["textures"] : null);
                if (tex != null && fmt >= 4 && tex.Values.OfType<string>().Any(v => Regex.IsMatch(v, @"^(?:[a-z0-9_.-]+:)?(blocks|items)/"))) pluralRefs++;
            }
            if (badModels > 0) log.Warn(badModels + " model files have broken JSON.");
            if (pluralRefs > 0) log.Warn(pluralRefs + " models point to old 'blocks/'/'items/' paths (purple/black textures and eating particles).");

            if (log.Warnings == 0) log.Ok("Looks healthy! No problems found.");
            else log.Info("Tip: 'Auto-Fix Everything' fixes most of these in one click.");
        }

        // ---------- AUTO FIX
        public static void AutoFix(Pack p, Log log)
        {
            Unwrap(p, log, true);
            CleanJunk(p, log, true);
            RepairMcmeta(p, log, 34);
            double fmt = GetFormat(p);
            if (fmt >= 3) FixNames(p, log, true);
            if (fmt >= 4) ModernizeFolders(p, log, true);
            FixModelRefs(p, log, fmt >= 4, false, true);
            FixTextures(p, log, false, true);
            if (log.Fixes == 0) log.Ok("Nothing needed fixing. This pack was already in great shape!");
        }

        public static string OutPath(string src, string suffix)
        {
            string full = Path.GetFullPath(src).TrimEnd('\\', '/');
            string dir = Path.GetDirectoryName(full);
            string name = Directory.Exists(full) ? Path.GetFileName(full) : Path.GetFileNameWithoutExtension(full);
            string p = Path.Combine(dir, name + suffix + ".zip");
            for (int i = 2; File.Exists(p); i++) p = Path.Combine(dir, name + suffix + " (" + i + ").zip");
            return p;
        }
    }
}
