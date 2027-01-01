using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Cache;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace NillyHub
{
    internal static class Native
    {
        public const int SW_RESTORE = 9;
        private const int EM_SETCUEBANNER = 0x1501;

        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int sz);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(IntPtr hWnd, string app, string id);
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] private static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr minSize, IntPtr maxSize);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        public static void SetDarkScrollbars(Control c, bool dark)
        {
            if (c == null || !c.IsHandleCreated) return;
            try { SetWindowTheme(c.Handle, dark ? "DarkMode_Explorer" : "Explorer", null); } catch { }
        }

        public static void SetDarkTitlebar(IntPtr hwnd, bool dark)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int v = dark ? 1 : 0;
                if (DwmSetWindowAttribute(hwnd, 20, ref v, 4) != 0)
                    DwmSetWindowAttribute(hwnd, 19, ref v, 4);
            }
            catch { }
        }

        public static void SetCueBanner(TextBox tb, string text)
        {
            if (tb == null || !tb.IsHandleCreated) return;
            try { SendMessage(tb.Handle, EM_SETCUEBANNER, (IntPtr)1, text); } catch { }
        }

        public static void TrimWorkingSet()
        {
            try
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, false);
                SetProcessWorkingSetSize(GetCurrentProcess(), (IntPtr)(-1), (IntPtr)(-1));
            }
            catch { }
        }
    }

    // ========================================================================
    // TINY STRICT RFC-8259 PURE-C# JSON PARSER (Zero System.Web.Extensions!)
    // ========================================================================
    internal static class MiniJson
    {
        public static object Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            int idx = 0;
            object val = ParseValue(json, ref idx, 0);
            SkipWs(json, ref idx);
            if (idx != json.Length) throw new InvalidDataException("Unexpected trailing JSON data.");
            return val;
        }

        private static object ParseValue(string s, ref int i, int depth)
        {
            if (depth > 24) throw new InvalidDataException("JSON nesting too deep.");
            SkipWs(s, ref i);
            if (i >= s.Length) throw new InvalidDataException("Unexpected end of JSON.");
            char c = s[i];
            if (c == '{') return ParseObject(s, ref i, depth + 1);
            if (c == '[') return ParseArray(s, ref i, depth + 1);
            if (c == '"') return ParseString(s, ref i);
            if (c == 't' && MatchLit(s, ref i, "true")) return true;
            if (c == 'f' && MatchLit(s, ref i, "false")) return false;
            if (c == 'n' && MatchLit(s, ref i, "null")) return null;
            if (c == '-' || (c >= '0' && c <= '9')) return ParseNumber(s, ref i);
            throw new InvalidDataException("Invalid JSON token.");
        }

        private static Dictionary<string, object> ParseObject(string s, ref int i, int depth)
        {
            Dictionary<string, object> obj = new Dictionary<string, object>(StringComparer.Ordinal);
            i++; // '{'
            SkipWs(s, ref i);
            if (i < s.Length && s[i] == '}') { i++; return obj; }
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length || s[i] != '"') throw new InvalidDataException("Expected JSON key.");
                string key = ParseString(s, ref i);
                SkipWs(s, ref i);
                if (i >= s.Length || s[i] != ':') throw new InvalidDataException("Expected ':' in JSON object.");
                i++;
                obj[key] = ParseValue(s, ref i, depth);
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == '}') { i++; return obj; }
                throw new InvalidDataException("Expected ',' or '}' in JSON object.");
            }
        }

        private static List<object> ParseArray(string s, ref int i, int depth)
        {
            List<object> arr = new List<object>();
            i++; // '['
            SkipWs(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return arr; }
            while (true)
            {
                arr.Add(ParseValue(s, ref i, depth));
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == ']') { i++; return arr; }
                throw new InvalidDataException("Expected ',' or ']' in JSON array.");
            }
        }

        private static string ParseString(string s, ref int i)
        {
            i++; // '"'
            StringBuilder sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c == '\\')
                {
                    if (i >= s.Length) throw new InvalidDataException("Incomplete JSON escape.");
                    char e = s[i++];
                    if (e == '"' || e == '\\' || e == '/') sb.Append(e);
                    else if (e == 'b') sb.Append('\b');
                    else if (e == 'f') sb.Append('\f');
                    else if (e == 'n') sb.Append('\n');
                    else if (e == 'r') sb.Append('\r');
                    else if (e == 't') sb.Append('\t');
                    else if (e == 'u' && i + 4 <= s.Length)
                    {
                        int code;
                        if (!int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                            throw new InvalidDataException("Invalid JSON unicode escape.");
                        sb.Append((char)code);
                        i += 4;
                    }
                    else throw new InvalidDataException("Invalid JSON escape.");
                }
                else
                {
                    sb.Append(c);
                }
            }
            throw new InvalidDataException("Unterminated JSON string.");
        }

        private static object ParseNumber(string s, ref int i)
        {
            int start = i;
            if (s[i] == '-') i++;
            while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
            bool isFloat = false;
            if (i < s.Length && s[i] == '.') { isFloat = true; i++; while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++; }
            if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
            {
                isFloat = true; i++;
                if (i < s.Length && (s[i] == '+' || s[i] == '-')) i++;
                while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
            }
            string raw = s.Substring(start, i - start);
            if (!isFloat)
            {
                long lv;
                if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out lv)) return lv;
            }
            double dv;
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out dv)) return dv;
            throw new InvalidDataException("Invalid JSON number.");
        }

        private static bool MatchLit(string s, ref int i, string lit)
        {
            if (i + lit.Length > s.Length) return false;
            for (int k = 0; k < lit.Length; k++) if (s[i + k] != lit[k]) return false;
            i += lit.Length;
            return true;
        }

        private static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n')) i++;
        }

        public static string SerializeStringMap(Dictionary<string, string> map)
        {
            StringBuilder sb = new StringBuilder(128);
            sb.Append('{');
            bool first = true;
            if (map != null)
            {
                foreach (KeyValuePair<string, string> kv in map)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    AppendJsonString(sb, kv.Key ?? "");
                    sb.Append(':');
                    AppendJsonString(sb, kv.Value ?? "");
                }
            }
            sb.Append('}');
            return sb.ToString();
        }

        private static void AppendJsonString(StringBuilder sb, string s)
        {
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"') sb.Append("\\\"");
                else if (c == '\\') sb.Append("\\\\");
                else if (c == '\b') sb.Append("\\b");
                else if (c == '\f') sb.Append("\\f");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else sb.Append(c);
            }
            sb.Append('"');
        }
    }

    // ========================================================================
    // CRISP PNG-FRAME ICO DECODER + CUSTOM VECTOR GLYPHS (Zero Noise, Low RAM)
    // ========================================================================
    internal static class IconLoader
    {
        public static Bitmap LoadCrispIcon(string icoPath, int targetPx)
        {
            if (string.IsNullOrEmpty(icoPath) || !File.Exists(icoPath)) return null;
            try { return LoadCrispIconFromBytes(File.ReadAllBytes(icoPath), targetPx); }
            catch { return null; }
        }

        public static Bitmap LoadEmbeddedResourceIcon(string resourceName, int targetPx)
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
                {
                    if (s == null) return null;
                    using (MemoryStream ms = new MemoryStream())
                    {
                        s.CopyTo(ms);
                        return LoadCrispIconFromBytes(ms.ToArray(), targetPx);
                    }
                }
            }
            catch { return null; }
        }

        public static Icon LoadEmbeddedWindowIcon(string resourceName)
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
                {
                    if (s == null) return null;
                    using (MemoryStream ms = new MemoryStream())
                    {
                        s.CopyTo(ms);
                        ms.Position = 0;
                        return new Icon(ms);
                    }
                }
            }
            catch { return null; }
        }

        public static Bitmap LoadCrispIconFromBytes(byte[] data, int targetPx)
        {
            if (data == null || data.Length < 22) return null;
            try
            {
                int count = BitConverter.ToUInt16(data, 4);
                int bestOff = -1, bestLen = 0, bestDim = -1;
                for (int i = 0; i < count; i++)
                {
                    int e = 6 + i * 16;
                    if (e + 16 > data.Length) break;
                    int w = data[e] == 0 ? 256 : data[e];
                    int len = BitConverter.ToInt32(data, e + 8);
                    int off = BitConverter.ToInt32(data, e + 12);
                    if (off < 0 || len <= 8 || off + len > data.Length) continue;
                    bool isPng = (data[off] == 0x89 && data[off + 1] == 0x50 && data[off + 2] == 0x4E && data[off + 3] == 0x47);
                    if (isPng && w > bestDim)
                    {
                        bestDim = w; bestOff = off; bestLen = len;
                    }
                }
                if (bestOff >= 0)
                {
                    using (MemoryStream ms = new MemoryStream(data, bestOff, bestLen, false))
                    using (Image src = Image.FromStream(ms))
                    {
                        Bitmap dst = new Bitmap(targetPx, targetPx, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                        using (Graphics g = Graphics.FromImage(dst))
                        {
                            g.SmoothingMode = SmoothingMode.HighQuality;
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(src, 0, 0, targetPx, targetPx);
                        }
                        return dst;
                    }
                }
            }
            catch { }
            return null;
        }

        public static Bitmap DrawPlaceholderIcon(string appId, string title, Color accent, int sz)
        {
            Bitmap bmp = new Bitmap(sz, sz, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                float stroke = Math.Max(1.8f, sz * 0.045f);
                float pad = sz * 0.045f + stroke / 2f;
                float w = sz - 2f * pad;
                using (GraphicsPath gp = RoundRectF(pad, pad, w, w, w * 0.22f))
                using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(pad, pad, w, w),
                    Color.FromArgb(42, 45, 52), Color.FromArgb(24, 26, 31), 135f))
                using (Pen bp = new Pen(Color.FromArgb(200, accent.R, accent.G, accent.B), stroke))
                {
                    g.FillPath(bg, gp);
                    g.DrawPath(bp, gp);
                }

                float cx = sz * 0.5f, cy = sz * 0.5f, u = sz * 0.22f;
                using (Pen p = new Pen(accent, Math.Max(1.8f, sz * 0.044f)))
                using (SolidBrush br = new SolidBrush(accent))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                    if (appId == "nillyview")
                    {
                        g.DrawRectangle(p, cx - u, cy - u * 0.78f, u * 2f, u * 1.56f);
                        g.FillEllipse(br, cx - u * 0.52f, cy - u * 0.42f, u * 0.36f, u * 0.36f);
                        g.DrawLines(p, new PointF[] {
                            new PointF(cx - u * 0.8f, cy + u * 0.55f),
                            new PointF(cx - u * 0.15f, cy - u * 0.08f),
                            new PointF(cx + u * 0.22f, cy + u * 0.28f),
                            new PointF(cx + u * 0.55f, cy - u * 0.02f),
                            new PointF(cx + u * 0.85f, cy + u * 0.55f)
                        });
                    }
                    else if (appId == "nillydoc")
                    {
                        g.DrawRectangle(p, cx - u * 0.72f, cy - u * 0.92f, u * 1.44f, u * 1.84f);
                        using (Font f = new Font("Segoe UI", sz * 0.20f, FontStyle.Bold, GraphicsUnit.Pixel))
                        {
                            SizeF m = g.MeasureString("PDF", f);
                            g.DrawString("PDF", f, br, cx - m.Width / 2f, cy - m.Height / 2f + 1f);
                        }
                    }
                    else if (appId == "nillynote")
                    {
                        g.DrawRectangle(p, cx - u * 0.78f, cy - u * 0.88f, u * 1.56f, u * 1.76f);
                        g.DrawLine(p, cx - u * 0.44f, cy - u * 0.36f, cx + u * 0.44f, cy - u * 0.36f);
                        g.DrawLine(p, cx - u * 0.44f, cy + u * 0.02f, cx + u * 0.44f, cy + u * 0.02f);
                        g.DrawLine(p, cx - u * 0.44f, cy + u * 0.40f, cx + u * 0.16f, cy + u * 0.40f);
                    }
                    else if (appId == "nillycode")
                    {
                        g.DrawLines(p, new PointF[] { new PointF(cx - u * 0.42f, cy - u * 0.52f), new PointF(cx - u * 0.92f, cy), new PointF(cx - u * 0.42f, cy + u * 0.52f) });
                        g.DrawLines(p, new PointF[] { new PointF(cx + u * 0.42f, cy - u * 0.52f), new PointF(cx + u * 0.92f, cy), new PointF(cx + u * 0.42f, cy + u * 0.52f) });
                        g.DrawLine(p, cx + u * 0.14f, cy - u * 0.62f, cx - u * 0.14f, cy + u * 0.62f);
                    }
                    else if (appId == "nillycalc")
                    {
                        g.DrawRectangle(p, cx - u * 0.78f, cy - u * 0.88f, u * 1.56f, u * 1.76f);
                        g.DrawLine(p, cx - u * 0.46f, cy - u * 0.42f, cx + u * 0.46f, cy - u * 0.42f);
                        float d = u * 0.24f;
                        g.FillEllipse(br, cx - u * 0.48f, cy - u * 0.04f, d, d);
                        g.FillEllipse(br, cx - d * 0.5f, cy - u * 0.04f, d, d);
                        g.FillEllipse(br, cx + u * 0.24f, cy - u * 0.04f, d, d);
                        g.FillEllipse(br, cx - u * 0.48f, cy + u * 0.36f, d, d);
                        g.FillEllipse(br, cx - d * 0.5f, cy + u * 0.36f, d, d);
                        g.FillEllipse(br, cx + u * 0.24f, cy + u * 0.36f, d, d);
                    }
                    else if (appId == "nillybatch")
                    {
                        g.DrawRectangle(p, cx - u * 0.82f, cy - u * 0.78f, u * 1.24f, u * 1.18f);
                        g.DrawRectangle(p, cx - u * 0.42f, cy - u * 0.38f, u * 1.24f, u * 1.18f);
                    }
                    else if (appId == "nillymedia")
                    {
                        PointF[] tri = new PointF[] { new PointF(cx - u * 0.55f, cy - u * 0.78f), new PointF(cx + u * 0.78f, cy), new PointF(cx - u * 0.55f, cy + u * 0.78f) };
                        g.FillPolygon(br, tri);
                    }
                    else if (appId == "nillyquicksnap")
                    {
                        float k = u * 0.84f, arm = u * 0.46f;
                        g.DrawLines(p, new PointF[] { new PointF(cx - k, cy - k + arm), new PointF(cx - k, cy - k), new PointF(cx - k + arm, cy - k) });
                        g.DrawLines(p, new PointF[] { new PointF(cx + k - arm, cy - k), new PointF(cx + k, cy - k), new PointF(cx + k, cy - k + arm) });
                        g.DrawLines(p, new PointF[] { new PointF(cx - k, cy + k - arm), new PointF(cx - k, cy + k), new PointF(cx - k + arm, cy + k) });
                        g.DrawLines(p, new PointF[] { new PointF(cx + k - arm, cy + k), new PointF(cx + k, cy + k), new PointF(cx + k, cy + k - arm) });
                        g.FillEllipse(br, cx - u * 0.22f, cy - u * 0.22f, u * 0.44f, u * 0.44f);
                    }
                    else if (appId == "nillydisk")
                    {
                        g.DrawEllipse(p, cx - u * 0.85f, cy - u * 0.85f, u * 1.7f, u * 1.7f);
                        g.DrawLine(p, cx, cy, cx, cy - u * 0.85f);
                        g.DrawLine(p, cx, cy, cx + u * 0.72f, cy + u * 0.42f);
                    }
                    else if (appId == "pcmanager")
                    {
                        PointF[] sh = new PointF[] {
                            new PointF(cx, cy - u * 0.95f),
                            new PointF(cx + u * 0.82f, cy - u * 0.56f),
                            new PointF(cx + u * 0.72f, cy + u * 0.28f),
                            new PointF(cx, cy + u * 0.95f),
                            new PointF(cx - u * 0.72f, cy + u * 0.28f),
                            new PointF(cx - u * 0.82f, cy - u * 0.56f)
                        };
                        g.DrawPolygon(p, sh);
                        g.DrawLines(p, new PointF[] { new PointF(cx - u * 0.34f, cy + u * 0.04f), new PointF(cx - u * 0.06f, cy + u * 0.32f), new PointF(cx + u * 0.38f, cy - u * 0.24f) });
                    }
                    else if (appId == "nillyclip")
                    {
                        g.DrawRectangle(p, cx - u * 0.74f, cy - u * 0.72f, u * 1.48f, u * 1.62f);
                        g.DrawRectangle(p, cx - u * 0.38f, cy - u * 0.96f, u * 0.76f, u * 0.42f);
                        g.DrawLine(p, cx - u * 0.38f, cy + u * 0.06f, cx + u * 0.38f, cy + u * 0.06f);
                        g.DrawLine(p, cx - u * 0.38f, cy + u * 0.44f, cx + u * 0.22f, cy + u * 0.44f);
                    }
                    else if (appId == "nillyzip")
                    {
                        g.DrawRectangle(p, cx - u * 0.72f, cy - u * 0.88f, u * 1.44f, u * 1.76f);
                        float tw = u * 0.30f, th = u * 0.14f;
                        for (int z = 0; z < 4; z++)
                        {
                            float zy = cy - u * 0.62f + z * u * 0.25f;
                            float zx = (z % 2 == 0) ? (cx - tw - 1f) : (cx + 1f);
                            g.FillRectangle(br, zx, zy, tw, th);
                        }
                        g.DrawRectangle(p, cx - u * 0.22f, cy + u * 0.36f, u * 0.44f, u * 0.44f);
                    }
                    else if (appId == "nillysearch")
                    {
                        float r = u * 0.56f;
                        g.DrawEllipse(p, cx - u * 0.72f, cy - u * 0.72f, r * 2f, r * 2f);
                        g.DrawLine(p, cx + u * 0.20f, cy + u * 0.20f, cx + u * 0.76f, cy + u * 0.76f);
                    }
                    else if (appId == "hub")
                    {
                        // Always-crisp 4-square NillyHub emblem (even when NillyHub.exe runs solo without .ico!)
                        float gap = sz * 0.06f;
                        float cell = (w - sz * 0.30f - gap) / 2f;
                        float x0 = (sz - (cell * 2f + gap)) / 2f;
                        float y0 = x0;
                        float cr = Math.Max(2f, cell * 0.28f);
                        Color[] cols = new Color[]
                        {
                            Color.FromArgb(252, 150, 31),
                            Color.FromArgb(102, 217, 239),
                            Color.FromArgb(249, 38, 114),
                            Color.FromArgb(166, 226, 46)
                        };
                        for (int q = 0; q < 4; q++)
                        {
                            float qx = x0 + (q % 2) * (cell + gap);
                            float qy = y0 + (q / 2) * (cell + gap);
                            using (GraphicsPath qp = RoundRectF(qx, qy, cell, cell, cr))
                            using (SolidBrush qb = new SolidBrush(cols[q]))
                                g.FillPath(qb, qp);
                        }
                    }
                    else
                    {
                        string mono = title.StartsWith("Nilly") && title.Length > 5 ? title.Substring(5, 1).ToUpper() : title.Substring(0, 1).ToUpper();
                        using (Font f = new Font("Segoe UI", sz * 0.36f, FontStyle.Bold, GraphicsUnit.Pixel))
                        {
                            SizeF m = g.MeasureString(mono, f);
                            g.DrawString(mono, f, br, (sz - m.Width) / 2f, (sz - m.Height) / 2f + 1f);
                        }
                    }
                }
            }
            return bmp;
        }

        public static GraphicsPath RoundRectF(float x, float y, float w, float h, float r)
        {
            GraphicsPath p = new GraphicsPath();
            float d = r * 2f;
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    // The session stays in the native process. The web view receives only a
    // random revision and enumerated UI preferences, never a user ID or key.
    internal static class SuiteAccount
    {
        private static readonly object Gate=new object();
        private static string owner="", revision=Guid.NewGuid().ToString("N");
        private static int signingIn;
        private static void SetOwner(string scope)
        {
            if(owner==scope) return;
            owner=scope;
            revision=Guid.NewGuid().ToString("N");
        }
        private static string ReadOption(string root,string file,string allowed)
        {
            string path=Path.Combine(root,file);
            string value=File.Exists(path) && new FileInfo(path).Length<=16 ? File.ReadAllText(path,Encoding.ASCII).Trim() : "";
            string[] options=allowed.Split('|');
            return Array.IndexOf(options,value)>=0 ? value : options[0];
        }
        private static string Guest() { SetOwner(""); return "guest|dark|"+revision+"|mm|single|1"; }
        private static readonly string[] keys={"theme","unit","mode","cover"};
        private static readonly string[] files={"suite.theme","doc.unit","doc.mode","doc.cover"};
        private static readonly string[] choices={"dark|light","mm|cm|pt|in","single|spread","1|0"};
        internal static string State(Dictionary<string,string> request,bool write,bool doc)
        {
            lock(Gate)
            {
                try {
                    string root=Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NillyHub")).FullName;
                    using(var guard=new FileStream(Path.Combine(root,"shell.lock"),FileMode.OpenOrCreate,FileAccess.Read,FileShare.Read))
                    {
                        guard.Lock(Process.GetCurrentProcess().Id,1);
                        string scope,version;
                        if(HubIdentity.Load(out scope)=="" || scope=="") return Guest();
                        SetOwner(scope);
                        string dir=Path.Combine(root,"profiles",scope);
                        bool allow=write && request.TryGetValue("revision",out version) && revision==version;
                        string[] values={"dark","mm","single","1"};
                        for(int i=0;i<(doc?4:1);i++) {
                            string value;
                            if(allow && request.TryGetValue(keys[i],out value) && Array.IndexOf(choices[i].Split('|'),value)>=0) {
                                Directory.CreateDirectory(dir);
                                string path=Path.Combine(dir,files[i]);
                                string tmp=path+"."+Guid.NewGuid().ToString("N");
                                try {
                                    File.WriteAllText(tmp,value,Encoding.ASCII);
                                    if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
                                } finally { if(File.Exists(tmp))File.Delete(tmp); }
                            }
                            values[i]=ReadOption(dir,files[i],choices[i]);
                        }
                        return "member|"+values[0]+"|"+revision+"|"+values[1]+"|"+values[2]+"|"+values[3];
                    }
                } catch(IOException) { return Guest(); }
                  catch(UnauthorizedAccessException) { return Guest(); }
            }
        }
        internal static bool Open(bool dark)
        {
            if(Interlocked.CompareExchange(ref signingIn,1,0)!=0)return false;
            try {
                bool ok=false;
                var sta=new Thread(delegate() {
                    try {
                        var dir=Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NillyHub"));
                        using(var lease=new FileStream(Path.Combine(dir.FullName,"shell.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
                        using(var dialog=new AccountDialog(dark,1f,HubIdentity.Load(),delegate(string value,string scope){
                            if(value=="")HubIdentity.Forget();else HubIdentity.Remember(value,scope);
                        },HubIdentity.Post)) {
                            dialog.ShowDialog();
                            ok=true;
                        }
                    } catch(Exception) { ok=false; }
                });
                sta.SetApartmentState(ApartmentState.STA);sta.Start();sta.Join();
                return ok;
            } finally {Interlocked.Exchange(ref signingIn,0);}
        }
    }

    internal static class HubIdentity
    {
        private static string SessionFile
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NillyHub","account.dpapi"); }
        }
        public static bool Remembered { get { return File.Exists(SessionFile); } }
        public static void Forget()
        {
            if (!Remembered) return;
            try
            {
                long len = new FileInfo(SessionFile).Length;
                if (len > 0 && len <= 4096)
                {
                    using (var fs = new FileStream(SessionFile, FileMode.Open, FileAccess.Write, FileShare.None))
                    {
                        byte[] zeros = new byte[len];
                        fs.Write(zeros, 0, zeros.Length);
                        fs.Flush();
                    }
                }
            }
            catch { }
            try { if (File.Exists(SessionFile)) File.Delete(SessionFile); } catch { }
        }
        public static void Remember(string token,string scope)
        {
            if (!Regex.IsMatch(token,@"\A[a-f0-9]{64}\z") || !Regex.IsMatch(scope,@"\A[a-f0-9]{64}\z")) throw new InvalidDataException();
            byte[] plain=Encoding.ASCII.GetBytes(token+"|"+scope+"|"+DateTime.UtcNow.AddDays(14).AddMinutes(-1).Ticks);
            byte[] data;
            try { data=ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser); }
            finally { Array.Clear(plain,0,plain.Length); }
            Directory.CreateDirectory(Path.GetDirectoryName(SessionFile));
            var temp=SessionFile+"."+Guid.NewGuid().ToString("N");
            try { File.WriteAllBytes(temp,data); if(Remembered) File.Replace(temp,SessionFile,null); else File.Move(temp,SessionFile); }
            finally { Array.Clear(data,0,data.Length); if(File.Exists(temp)) File.Delete(temp); }
        }
        public static string Load() { string scope; return Load(out scope); }
        public static string Load(out string scope)
        {
            scope="";
            if (!Remembered) return "";
            try
            {
                if (new FileInfo(SessionFile).Length>4096) return "";
                byte[] cipher=File.ReadAllBytes(SessionFile);
                byte[] plain=ProtectedData.Unprotect(cipher,null,DataProtectionScope.CurrentUser);
                string[] parts;
                try { parts=Encoding.ASCII.GetString(plain).Split('|'); }
                finally { Array.Clear(plain,0,plain.Length); }
                long ticks;
                if (parts.Length==3 && Regex.IsMatch(parts[0],@"\A[a-f0-9]{64}\z") &&
                    Regex.IsMatch(parts[1],@"\A[a-f0-9]{64}\z") && long.TryParse(parts[2],out ticks) &&
                    ticks>DateTime.UtcNow.Ticks && ticks<=DateTime.MaxValue.Ticks) { scope=parts[1]; return parts[0]; }
            }
            catch (CryptographicException) { }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return "";
        }

        private static void ConfigureTls()
        {
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)12288 | SecurityProtocolType.Tls12; }
            catch { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12; }
        }

        public static Dictionary<string, object> Post(string action, Dictionary<string,string> data)
        {
            ConfigureTls();
            var req=(HttpWebRequest)WebRequest.Create("https://nillygraphics.com/wp-json/nillyhub/v1/"+action);
            req.Method="POST"; req.AllowAutoRedirect=false; req.UseDefaultCredentials=false;
            req.Timeout=req.ReadWriteTimeout=15000;
            req.ContentType="application/json; charset=utf-8";
            req.UserAgent=Assembly.GetExecutingAssembly().GetName().Name+"/"+Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
            req.CachePolicy=new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
            byte[] payload=Encoding.UTF8.GetBytes(MiniJson.SerializeStringMap(data));
            req.ContentLength=payload.Length;
            try
            {
                using (var stream=req.GetRequestStream()) stream.Write(payload,0,payload.Length);
            }
            finally { Array.Clear(payload,0,payload.Length); }
            HttpWebResponse response;
            try { response=(HttpWebResponse)req.GetResponse(); }
            catch(WebException ex)
            {
                response=ex.Response as HttpWebResponse;
                if (response==null) throw;
            }
            using(response)
            using(var reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8))
            {
                if (!response.ContentType.StartsWith("application/json",StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
                var chars=new char[4097];
                int n=reader.ReadBlock(chars,0,chars.Length);
                if (n==chars.Length) throw new InvalidDataException();
                var row=MiniJson.Parse(new string(chars,0,n)) as Dictionary<string,object>;
                if(row==null || !row.ContainsKey("status") || (response.StatusCode!=HttpStatusCode.OK && (string)row["status"]=="signed_in"))
                    throw new InvalidDataException();
                return row;
            }
        }
    }

    internal sealed class ConsentBox : CheckBox
    {
        public Color Ink;
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            int s=(int)(Font.Size*1.22f), y=(Height-s)/2;
            Color orange=Color.FromArgb(252,150,31);
            using(var path=IconLoader.RoundRectF(1,y,s,s,s*.25f))
            using(var pen=new Pen(Checked || Focused?orange:Ink,Focused?2:1))
            using(var brush=new SolidBrush(orange))
            {
                if(Checked) g.FillPath(brush,path);
                g.DrawPath(pen,path);
                if(Checked) AkDraw.DrawIcon(g,AkIcon.Check,s*.5f+1,Height*.5f,s*.70f,Color.Black);
            }
            TextRenderer.DrawText(g,Text,Font,new Rectangle(s+9,0,Width-s-9,Height),ForeColor,
                TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
        }
    }

    internal sealed class AccountDialog : Form
    {
        private readonly TextBox input;
        private readonly Label heading,notice,status,caption;
        private readonly AkButton submit,change,loginTab,signupTab,close,google;
        private string browserProof="";
        private bool googleReady;
        private readonly ConsentBox accept;
        private readonly LinkLabel terms;
        private readonly Action<string,string> save;
        private readonly Func<string,Dictionary<string,string>,Dictionary<string,object>> post;
        private string token,email="",challenge="",role="";
        private bool signup,pending,googleChecked;
        private string registration="";
        private readonly float scale;
        private readonly bool dark;
        private readonly Color ink,muted,edge,well,accent;
        private readonly Font strong,regular,large,small;
        private readonly Bitmap logo;
        private Rectangle field,rail;
        private int Px(int units){return (int)Math.Round(units*scale);}
        private Label LabelFor(Font font,Color color)
        {
            var label=new Label{Font=font,ForeColor=color,BackColor=BackColor,UseMnemonic=false,
                TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
            Controls.Add(label);return label;
        }
        private AkButton ButtonFor(string text, AkKind kind, AkIcon icon)
        {
            var b=new AkButton {Text=text,Kind=kind,Dark=dark,Font=strong,Radius=Px(10),Icon=icon,
                BackColor=BackColor,VisualScale=scale};
            Controls.Add(b);return b;
        }
        public AccountDialog(bool dark,float requestedScale,string stored,Action<string,string> saveSession,
            Func<string,Dictionary<string,string>,Dictionary<string,object>> transport)
        {
            var area=Screen.FromPoint(Cursor.Position).WorkingArea;
            scale=Math.Min(requestedScale,Math.Min((area.Height-24)/646f,(area.Width-24)/458f));
            this.dark=dark;token=stored;save=saveSession;post=transport;
            AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.CenterParent;ShowInTaskbar=false;
            Text="Nilly Graphics · Λογαριασμός";
            DoubleBuffered=true;
            BackColor=dark?Color.FromArgb(26,28,33):Color.White;
            ink=dark?Color.FromArgb(247,248,251):Color.FromArgb(21,24,31);
            muted=dark?Color.FromArgb(178,184,197):Color.FromArgb(82,90,105);
            edge=dark?Color.FromArgb(63,68,79):Color.FromArgb(203,209,221);
            well=dark?Color.FromArgb(16,18,22):Color.FromArgb(244,246,250);
            accent=dark?Color.FromArgb(255,168,62):Color.FromArgb(153,76,0);
            strong=new Font("Segoe UI",Px(14),FontStyle.Bold,GraphicsUnit.Pixel);
            regular=new Font("Segoe UI",Px(15),FontStyle.Regular,GraphicsUnit.Pixel);
            small=new Font("Segoe UI",Px(13),FontStyle.Regular,GraphicsUnit.Pixel);
            large=new Font("Segoe UI",Px(25),FontStyle.Bold,GraphicsUnit.Pixel);
            logo=IconLoader.LoadEmbeddedResourceIcon(Assembly.GetExecutingAssembly().GetName().Name+".ico",Px(32));
            ClientSize=new Size(Px(458),Px(540));
            int x=Px(30),w=ClientSize.Width-2*x;
            close=ButtonFor("",AkKind.Ghost,AkIcon.Close);
            close.AccessibleName="Κλείσιμο";close.DialogResult=DialogResult.Cancel;
            close.SetBounds(ClientSize.Width-Px(58),Px(18),Px(36),Px(36));
            close.TabIndex=9;
            CancelButton=close;
            loginTab=ButtonFor("Σύνδεση",AkKind.Ghost,AkIcon.None);
            signupTab=ButtonFor("Εγγραφή",AkKind.Ghost,AkIcon.None);
            rail=new Rectangle(x,Px(79),w,Px(48));
            int half=(w-Px(10))/2;
            loginTab.SetBounds(x+Px(4),rail.Y+Px(4),half,Px(40));
            signupTab.SetBounds(rail.Right-Px(4)-half,rail.Y+Px(4),half,Px(40));
            loginTab.TabIndex=0; signupTab.TabIndex=1;
            loginTab.BackColor=signupTab.BackColor=well;
            loginTab.Click+=delegate{SwitchMode(false);};
            signupTab.Click+=delegate{SwitchMode(true);};
            heading=LabelFor(large,ink);
            notice=LabelFor(regular,muted);
            caption=LabelFor(strong,ink);
            status=LabelFor(small,muted);
            input=new TextBox {Font=regular,BorderStyle=BorderStyle.None,ForeColor=ink,BackColor=well,TabIndex=2};
            input.Enter+=delegate {Invalidate(field);};
            input.Leave+=delegate {Invalidate(field);};
            input.TextChanged+=delegate{if(!pending) ClearWarning();};
            accept=new ConsentBox {Text="Αποδέχομαι τους όρους χρήσης",Ink=muted,BackColor=BackColor,
                ForeColor=ink,Font=regular,TabIndex=3,Cursor=Cursors.Hand};
            accept.CheckedChanged+=delegate{ClearWarning();accept.Invalidate();};
            terms=new LinkLabel {Text="Όροι χρήσης και απόρρητο ↗",Font=small,TabIndex=6,
                LinkColor=muted,ActiveLinkColor=accent,TextAlign=ContentAlignment.MiddleCenter,LinkBehavior=LinkBehavior.HoverUnderline};
            terms.LinkClicked+=delegate {try {Process.Start("https://nillygraphics.com/terms-and-conditions/el/#free-software");}catch{}};
            Controls.AddRange(new Control[]{input,accept,terms});
            submit=ButtonFor("",AkKind.Primary,AkIcon.None);submit.TabIndex=4;
            change=ButtonFor("",AkKind.Ghost,AkIcon.ChevLeft);change.TabIndex=5;
            google=ButtonFor("Συνέχεια με Google",AkKind.Secondary,AkIcon.Google);
            google.AccessibleName="Συνέχεια με Google στο πρόγραμμα περιήγησης";
            google.TabIndex=2;
            google.Click+=delegate {
                if(signup&&!accept.Checked){Warning("Για εγγραφή χρειάζεται αποδοχή των όρων.");return;}
                email=input.Text.Trim(); Request("google-start");
            };
            submit.Click+=delegate { Submit(); };
            change.Click+=delegate {
                if(pending)return;
                if(token.Length>0){ Request("session");return; }
                challenge=browserProof="";Render("");
            };
            AcceptButton=submit;
            Shown+=delegate {
                if(token.Length>0) Request("session");
                else { input.Focus(); ProbeGoogle(); }
            };
            Render("");
        }
        private void ProbeGoogle()
        {
            if(googleChecked) return;
            googleChecked=true;
            ThreadPool.QueueUserWorkItem(delegate {
                try {
                    var result=post("google-status",new Dictionary<string,string>());
                    if((string)result["status"]=="ready")BeginInvoke(new Action(delegate {
                        if(IsDisposed||Disposing)return;
                        googleReady=true;
                        if(!pending && token=="" && challenge=="" && registration==""){email=input.Text;Render("");input.SelectionStart=input.TextLength;}
                    }));
                } catch { }
            });
        }
        private void SwitchMode(bool create)
        {
            if(pending || signup==create) return;
            email=input.Text.Trim(); signup=create; accept.Checked=false; Render("");
        }
        private void ClearWarning()
        {
            if(status.ForeColor==accent){ status.Text=registration!=""?"Η επιβεβαίωση ισχύει για 3 λεπτά.":signup&&challenge==""?googleReady?"Για την εγγραφή χρειάζεται επιβεβαίωση.":"Θα λάβεις έναν κωδικό επιβεβαίωσης στο email σου.":""; status.ForeColor=muted; }
        }
        private void Warning(string text) { status.Text=text; status.ForeColor=accent; }
        private void Render(string message)
        {
            bool member=token!="", verify=challenge!="";
            bool consent=registration!="";
            bool tabs=!member&&!verify&&!consent;
            input.Visible=caption.Visible=!consent;
            bool browser=browserProof!="";
            int x=Px(30),w=ClientSize.Width-2*x;
            loginTab.Visible=signupTab.Visible=tabs;
            loginTab.Active=!signup;signupTab.Active=signup;
            loginTab.Invalidate();signupTab.Invalidate();
            heading.Text=consent?"Ολοκλήρωση εγγραφής":member?"Ο λογαριασμός μου":browser?"Σύνδεση με Google":verify?"Έλεγξε το email σου":signup?"Δημιουργία λογαριασμού":"Καλώς ήρθες";
            int top=tabs?151:86;
            heading.SetBounds(x,Px(top),w,Px(38));
            notice.Text=consent?"Η ταυτότητά σου επιβεβαιώθηκε. Αποδέξου τους όρους για να δημιουργήσεις λογαριασμό και να συνδεθείς.":member?("Nilly Graphics  /  "+Application.ProductName+(role=="admin"?"  ·  Διαχειριστής":"")):browser?"Ολοκλήρωσε τη σύνδεση στον browser και γράψε εδώ τον κωδικό που εμφανίζεται στο nillygraphics.com.":verify?"Στείλαμε έναν κωδικό στο "+email:
                googleReady?(signup?"Δημιούργησε δωρεάν λογαριασμό με το email σου ή με Google.":"Συνδέσου με κωδικό μίας χρήσης στο email σου ή με τον λογαριασμό σου Google."):
                signup?"Με το email σου δημιουργείς δωρεάν λογαριασμό Nilly Graphics.":"Συνδέσου με τον λογαριασμό Nilly Graphics μέσω email, χωρίς κωδικό πρόσβασης.";
            int noticeHeight=consent?68:verify?68:member?32:50;
            notice.SetBounds(x,Px(top+42),w,Px(noticeHeight));
            int labelTop=top+noticeHeight+58;
            caption.Text=member?"Email λογαριασμού":verify?"Κωδικός επιβεβαίωσης":"Διεύθυνση email";
            caption.SetBounds(x,Px(labelTop),w,Px(22));
            field=new Rectangle(x,Px(labelTop+30),w,Px(50));
            input.SetBounds(x+Px(44),field.Y+(field.Height-input.PreferredHeight)/2,w-Px(60),input.PreferredHeight);
            input.ReadOnly=member;
            input.MaxLength=verify?8:100;
            input.Text=verify?"":email;
            input.AccessibleName=caption.Text;
            if(!member) Native.SetCueBanner(input,verify?"8 ψηφία":"name@example.com");
            if(consent) field=Rectangle.Empty;
            int y=consent?labelTop:labelTop+90;
            accept.Visible=consent||(tabs&&signup);
            if(consent||(tabs&&signup)){accept.SetBounds(x,Px(y),w,Px(28));y+=36;}
            submit.Text=consent?"Εγγραφή και σύνδεση":member?"Αποσύνδεση":verify?"Επιβεβαίωση κωδικού":"Συνέχεια με email";
            submit.Icon=member?AkIcon.Unlock:AkIcon.None;
            submit.Kind=member?AkKind.Secondary:AkKind.Primary;
            submit.SetBounds(x,Px(y+9),w,Px(48));
            y+=65;
            google.Visible=tabs&&googleReady;
            if(tabs&&googleReady){google.SetBounds(x,Px(y+25),w,Px(48));y+=80;}
            status.TextAlign=ContentAlignment.MiddleCenter;
            status.ForeColor=muted;
            status.Text=message.Length>0?message:member?"":verify?"Ο κωδικός ισχύει για 10 λεπτά.":signup?googleReady?"Για την εγγραφή χρειάζεται επιβεβαίωση.":"Θα λάβεις έναν κωδικό επιβεβαίωσης στο email σου.":"Οι δωρεάν λήψεις είναι διαθέσιμες και χωρίς σύνδεση.";
            int statusH=Math.Max(Px(46),TextRenderer.MeasureText(status.Text.Length>0?status.Text:" ",small,new Size(Math.Max(1,w),int.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height+Px(12));
            status.SetBounds(x,Px(y),w,statusH);
            int belowStatus=Px(y)+statusH+Px(8);
            terms.Visible=tabs||consent;
            terms.SetBounds(x,belowStatus,w,Px(26));
            change.Visible=!tabs&&!consent;
            change.Text=member?"Ανανέωση στοιχείων":browser?"Επιστροφή":"Αλλαγή email";
            change.Icon=member?AkIcon.Refresh:AkIcon.ChevLeft;
            change.SetBounds(x,belowStatus,w,Px(36));
            int old=Height;
            Height=belowStatus+(change.Visible?Px(36):Px(26))+Px(20);
            if(Visible && Owner!=null) { var area=Screen.FromControl(Owner).WorkingArea; Top=Math.Max(area.Top,Math.Min(area.Bottom-Height,Top+(old-Height)/2)); }
            using(var path=IconLoader.RoundRectF(0,0,Width,Height,Px(20))) { var prev=Region; Region=new Region(path); if(prev!=null) prev.Dispose(); }
            if(!member && !consent && IsHandleCreated){input.Focus();input.SelectAll();}
            Invalidate(true);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if(field.Contains(e.Location))input.Focus();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var outer=IconLoader.RoundRectF(1,1,Width-2,Height-2,Px(20)))
            using(var p=new Pen(edge)){g.DrawPath(p,outer);g.DrawLine(p,Px(24),Px(66),Width-Px(24),Px(66));}
            if(google.Visible) {
                int cy=google.Top-Px(16), cx=ClientSize.Width/2;
                using(var divider=new Pen(edge)) {
                    g.DrawLine(divider,google.Left,cy,cx-Px(20),cy);
                    g.DrawLine(divider,cx+Px(20),cy,google.Right,cy);
                }
                TextRenderer.DrawText(g,"ή",small,new Rectangle(cx-Px(16),cy-Px(12),Px(32),Px(24)),muted,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
            }
            if(logo!=null)g.DrawImage(logo,Px(29),Px(21),Px(32),Px(32));
            TextRenderer.DrawText(g,"Nilly Graphics",strong,new Rectangle(Px(68),Px(18),Px(175),Px(36)),ink,TextFormatFlags.VerticalCenter|TextFormatFlags.Left);
            if(registration!="")return;
            using(var bg=new SolidBrush(well))
            using(var line=new Pen(input.Focused&&!input.ReadOnly?accent:edge,Math.Max(1f,scale)))
            using(var outline=IconLoader.RoundRectF(field.X,field.Y,field.Width-1,field.Height-1,Px(11)))
            {
                if(loginTab.Visible)using(var track=IconLoader.RoundRectF(rail.X,rail.Y,rail.Width,rail.Height,Px(12)))g.FillPath(bg,track);
                g.FillPath(bg,outline);g.DrawPath(line,outline);
                if(challenge.Length>0)AkDraw.DrawIcon(g,AkIcon.Lock,field.Left+Px(23),field.Top+Px(25),Px(16),muted);
                else using(var p=new Pen(muted,1.35f*scale))
                {
                    int x=field.Left+Px(15),y=field.Top+Px(19);
                    using(var rect=IconLoader.RoundRectF(x,y,Px(17),Px(12),Px(2)))g.DrawPath(p,rect);
                    g.DrawLines(p,new[]{new Point(x,y+1),new Point(x+Px(8),y+Px(7)),new Point(x+Px(17),y+1)});
                }
            }
        }
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if(disposing && strong!=null){strong.Dispose();regular.Dispose();large.Dispose();small.Dispose();if(logo!=null)logo.Dispose();}
        }

        private void Submit()
        {
            if (pending) return;
            if (token.Length!=0) { Request("logout"); return; }
            if (registration!="") {
                if(!accept.Checked) { Warning("Για εγγραφή χρειάζεται αποδοχή των όρων."); return; }
                Request("complete-signup"); return;
            }
            if (challenge.Length>0)
            {
                if (!Regex.IsMatch(input.Text,@"\A[0-9]{8}\z")) { Warning("Χρειάζονται 8 ψηφία."); return; }
                Request(browserProof==""?"verify":"google-exchange"); return;
            }
            email=input.Text.Trim();
            if (!Regex.IsMatch(email,@"\A[^\s@]+@[^\s@]+\.[^\s@]+\z")) { Warning("Συμπλήρωσε έγκυρο email."); return; }
            if (signup&&!accept.Checked) { Warning("Για εγγραφή χρειάζεται αποδοχή των όρων."); return; }
            Request("request");
        }

        private void Request(string action)
        {
            if(pending) return;
            pending=true;
            google.Enabled=loginTab.Enabled=signupTab.Enabled=submit.Enabled=change.Enabled=input.Enabled=accept.Enabled=false;
            status.ForeColor=muted; status.Text="Σύνδεση με nillygraphics.com…";
            {
                var fields=new Dictionary<string,string>();
                if(action=="logout" || action=="session") fields["token"]=token;
                else if (action=="complete-signup") {
                    fields["ticket"]=registration;
                    fields["terms"]="accepted";
                }
                else
                {
                    if(action=="google-exchange"){fields["proof"]=browserProof;fields["challenge"]=challenge;fields["code"]=input.Text;}
                    if(!action.StartsWith("google-"))fields["email"]=email;
                    fields["mode"]=signup?"signup":"login";
                    if(signup && accept.Checked) fields["terms"]="accepted";
                    if(action=="verify") { fields["challenge"]=challenge; fields["code"]=input.Text; }
                }
                ThreadPool.QueueUserWorkItem(delegate {
                    Dictionary<string,object> reply=null;
                    try { reply=post(action,fields); } catch { }
                    try { BeginInvoke(new Action(delegate { Complete(action,reply); })); }
                    catch(InvalidOperationException) { }
                });
            }
        }
        private void Complete(string action,Dictionary<string,object> answer)
        {
            try
            {
                if(answer==null)throw new IOException();
                if(IsDisposed || Disposing) return;
                switch((string)answer["status"])
                {
                    case "disabled": googleReady=false; Render("Η σύνδεση Google δεν είναι διαθέσιμη. Χρησιμοποίησε email.");break;
                    case "use_email": browserProof=challenge="";Render("Συνδέσου με τον κωδικό email σου.");break;
                    case "browser":
                        string id=(string)answer["challenge"];
                        if(!Regex.IsMatch(id,@"\A[a-f0-9]{48}\z")) throw new IOException();
                        Process.Start(new ProcessStartInfo("https://nillygraphics.com/nillyhub-google/?challenge="+id) { UseShellExecute=true });
                        challenge=id; browserProof=(string)answer["proof"]; Render("Ο κωδικός ισχύει για 3 λεπτά.");break;
                    case "sent":
                        challenge=(string)answer["challenge"];
                        Render("Ισχύει για 10 λεπτά. Για νέο κωδικό επίλεξε Αλλαγή email μετά από ένα λεπτό."); break;
                    case "signed_in":
                        if(action=="verify" || action=="google-exchange" || action=="complete-signup") { browserProof=registration="";string session=(string)answer["token"]; save(session,(string)answer["scope"]); token=session; }
                        email=(string)answer["email"];
                        object roleObj;
                        role=(answer.TryGetValue("role",out roleObj) && (roleObj as string)=="admin")?"admin":"";
                        challenge=""; signup=false;
                        if(action!="session"){ DialogResult=DialogResult.OK; return; }
                        Render("Η σύνδεση αποθηκεύτηκε σε αυτόν τον λογαριασμό Windows για έως 14 ημέρες."); break;
                    case "expired":
                    case "signed_out":
                        save("",""); token=email=challenge=role=""; signup=accept.Checked=false;
                        ProbeGoogle();
                        Render("Η σύνδεση έκλεισε."); break;
                    case "signup_needed":
                        string ticket=(string)answer["ticket"];
                        if(!Regex.IsMatch(ticket,@"\A[a-f0-9]{64}\z")) throw new IOException();
                        challenge=browserProof=""; signup=true; accept.Checked=false;
                        registration=ticket; Render("Η επιβεβαίωση ισχύει για 3 λεπτά."); break;
                    case "registration_expired":
                        registration=""; accept.Checked=false;
                        Render("Η επιβεβαίωση έληξε. Ζήτησε νέο κωδικό για εγγραφή."); break;
                    case "invalid_code":
                        Render("Ο κωδικός είναι λάθος ή έχει λήξει. Δοκίμασε ξανά."); break;
                    case "limited": status.Text="Έγιναν πολλές προσπάθειες. Δοκίμασε αργότερα."; break;
                    case "invalid": status.Text="Έλεγξε το email και τα στοιχεία που συμπλήρωσες."; break;
                    default: status.Text="Η υπηρεσία δεν είναι διαθέσιμη. Δοκίμασε αργότερα."; break;
                }
            }
            catch(Exception)
            {
                if(IsDisposed || Disposing) return;
                if(action=="logout")
                {
                    try { save("",""); token=email=challenge=""; Render("Έγινε τοπική αποσύνδεση. Ο διακομιστής δεν απάντησε."); }
                    catch { status.Text="Δεν ήταν δυνατή η διαγραφή της τοπικής σύνδεσης."; }
                }
                else status.Text="Αποτυχία σύνδεσης ή αποθήκευσης. Δοκίμασε ξανά.";
            }
            finally
            {
                if(!IsDisposed && !Disposing)
                {
                    google.Enabled=loginTab.Enabled=signupTab.Enabled=submit.Enabled=change.Enabled=input.Enabled=accept.Enabled=true;
                    if(registration!="") accept.Focus();
                    else if(token.Length==0) input.Focus();
                }
                pending=false;
            }
        }
    }

    internal enum AkKind { Primary, Secondary, Ghost, Tab, AccentOutline, Danger }

    internal sealed class HubMenuColors : ProfessionalColorTable
    {
        private readonly bool _dark;
        private HubMenuColors(bool dark) { _dark = dark; UseSystemColors = false; }

        public override Color ToolStripDropDownBackground { get { return _dark ? Color.FromArgb(30, 32, 39) : Color.White; } }
        public override Color MenuItemSelected { get { return _dark ? Color.FromArgb(56, 41, 23) : Color.FromArgb(255, 243, 228); } }
        public override Color MenuItemSelectedGradientBegin { get { return MenuItemSelected; } }
        public override Color MenuItemSelectedGradientEnd { get { return MenuItemSelected; } }
        public override Color MenuBorder { get { return _dark ? Color.FromArgb(68, 74, 91) : Color.FromArgb(210, 216, 224); } }
        public override Color MenuItemBorder { get { return _dark ? Color.FromArgb(252, 150, 31) : Color.FromArgb(224, 118, 12); } }
        public override Color SeparatorDark { get { return MenuBorder; } }
        public override Color SeparatorLight { get { return MenuBorder; } }

        public static ContextMenuStrip CreateMenu(bool dark, Font font)
        {
            return new ContextMenuStrip
            {
                Font = font, ShowImageMargin = false,
                ForeColor = dark ? Color.FromArgb(242, 244, 247) : Color.FromArgb(26, 29, 33),
                Renderer = new ToolStripProfessionalRenderer(new HubMenuColors(dark)) { RoundedEdges = false }
            };
        }

        public static void ReleaseAfterClose(ContextMenuStrip menu, Control owner, Action onClosed)
        {
            // Native popup teardown still uses the handle after the Closed event.
            if (!owner.IsHandleCreated || owner.IsDisposed || owner.Disposing) return;
            try
            {
                owner.BeginInvoke((Action)delegate
                {
                    menu.Dispose();
                    if (onClosed != null) onClosed();
                });
            }
            catch (InvalidOperationException) { }
        }
    }

    internal enum AkIcon
    {
        None, Refresh, Sun, Moon, Search, Pin, Info, Play, Pause, Stop,
        Plus, Minus, Close, Up, Down, Folder, Copy, Trash, Check, Swap,
        Download, Link, Split, Pipette, Bolt, List, Filter, Shield, Lock, Unlock,
        Edit, Save, External, Bold, Italic, Undo, ChevLeft, ChevRight, Star, Google, Person
    }

    internal static class AkDraw
    {
        public static System.Drawing.Drawing2D.GraphicsPath RoundRect(float x, float y, float w, float h, float r)
        {
            System.Drawing.Drawing2D.GraphicsPath p = new System.Drawing.Drawing2D.GraphicsPath();
            float d = System.Math.Min(r * 2f, System.Math.Min(w, h));
            if (d <= 0.5f) { p.AddRectangle(new System.Drawing.RectangleF(x, y, w, h)); return p; }
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void DrawIcon(System.Drawing.Graphics g, AkIcon icon, float cx, float cy, float sz, System.Drawing.Color color)
        {
            if (icon == AkIcon.None) return;
            System.Drawing.Drawing2D.SmoothingMode oldSm = g.SmoothingMode;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float r = sz * 0.5f;
            using (System.Drawing.Pen pen = new System.Drawing.Pen(color, 1.5f))
            using (System.Drawing.SolidBrush br = new System.Drawing.SolidBrush(color))
            {
                pen.StartCap = System.Drawing.Drawing2D.LineCap.Round;
                pen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                pen.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
                switch (icon)
                {
                    case AkIcon.Refresh:
                        g.DrawArc(pen, cx - r * 0.82f, cy - r * 0.82f, r * 1.64f, r * 1.64f, -55, 295);
                        g.DrawLine(pen, cx + r * 0.28f, cy - r * 0.85f, cx + r * 0.62f, cy - r * 0.52f);
                        g.DrawLine(pen, cx + r * 0.62f, cy - r * 0.52f, cx + r * 0.20f, cy - r * 0.42f);
                        break;
                    case AkIcon.Sun:
                        g.DrawEllipse(pen, cx - r * 0.42f, cy - r * 0.42f, r * 0.84f, r * 0.84f);
                        for (int i = 0; i < 8; i++)
                        {
                            double a = i * System.Math.PI / 4.0;
                            float x1 = cx + (float)(System.Math.Cos(a) * r * 0.68f);
                            float y1 = cy + (float)(System.Math.Sin(a) * r * 0.68f);
                            float x2 = cx + (float)(System.Math.Cos(a) * r * 0.94f);
                            float y2 = cy + (float)(System.Math.Sin(a) * r * 0.94f);
                            g.DrawLine(pen, x1, y1, x2, y2);
                        }
                        break;
                    case AkIcon.Moon:
                        g.DrawArc(pen, cx - r * 0.78f, cy - r * 0.78f, r * 1.56f, r * 1.56f, 40, 235);
                        g.DrawArc(pen, cx - r * 0.30f, cy - r * 0.92f, r * 1.32f, r * 1.32f, 115, 130);
                        break;
                    case AkIcon.Search:
                        g.DrawEllipse(pen, cx - r * 0.82f, cy - r * 0.82f, r * 1.24f, r * 1.24f);
                        g.DrawLine(pen, cx + r * 0.25f, cy + r * 0.25f, cx + r * 0.82f, cy + r * 0.82f);
                        break;
                    case AkIcon.Pin:
                        g.DrawLine(pen, cx - r * 0.48f, cy - r * 0.72f, cx + r * 0.48f, cy - r * 0.72f);
                        g.DrawLine(pen, cx - r * 0.34f, cy - r * 0.72f, cx - r * 0.56f, cy + r * 0.14f);
                        g.DrawLine(pen, cx + r * 0.34f, cy - r * 0.72f, cx + r * 0.56f, cy + r * 0.14f);
                        g.DrawLine(pen, cx - r * 0.66f, cy + r * 0.14f, cx + r * 0.66f, cy + r * 0.14f);
                        g.DrawLine(pen, cx, cy + r * 0.14f, cx, cy + r * 0.86f);
                        break;
                    case AkIcon.Info:
                        g.DrawEllipse(pen, cx - r * 0.85f, cy - r * 0.85f, r * 1.70f, r * 1.70f);
                        g.DrawLine(pen, cx, cy - r * 0.08f, cx, cy + r * 0.48f);
                        g.FillEllipse(br, cx - 1.1f, cy - r * 0.52f, 2.2f, 2.2f);
                        break;
                    case AkIcon.Play:
                        g.FillPolygon(br, new System.Drawing.PointF[] {
                            new System.Drawing.PointF(cx - r * 0.45f, cy - r * 0.68f),
                            new System.Drawing.PointF(cx + r * 0.68f, cy),
                            new System.Drawing.PointF(cx - r * 0.45f, cy + r * 0.68f)
                        });
                        break;
                    case AkIcon.Pause:
                        g.DrawLine(pen, cx - r * 0.36f, cy - r * 0.62f, cx - r * 0.36f, cy + r * 0.62f);
                        g.DrawLine(pen, cx + r * 0.36f, cy - r * 0.62f, cx + r * 0.36f, cy + r * 0.62f);
                        break;
                    case AkIcon.Stop:
                        g.FillRectangle(br, cx - r * 0.56f, cy - r * 0.56f, r * 1.12f, r * 1.12f);
                        break;
                    case AkIcon.Plus:
                        g.DrawLine(pen, cx - r * 0.68f, cy, cx + r * 0.68f, cy);
                        g.DrawLine(pen, cx, cy - r * 0.68f, cx, cy + r * 0.68f);
                        break;
                    case AkIcon.Minus:
                        g.DrawLine(pen, cx - r * 0.68f, cy, cx + r * 0.68f, cy);
                        break;
                    case AkIcon.Close:
                        g.DrawLine(pen, cx - r * 0.58f, cy - r * 0.58f, cx + r * 0.58f, cy + r * 0.58f);
                        g.DrawLine(pen, cx + r * 0.58f, cy - r * 0.58f, cx - r * 0.58f, cy + r * 0.58f);
                        break;
                    case AkIcon.Up:
                        g.DrawLine(pen, cx, cy + r * 0.68f, cx, cy - r * 0.64f);
                        g.DrawLine(pen, cx - r * 0.52f, cy - r * 0.14f, cx, cy - r * 0.66f);
                        g.DrawLine(pen, cx + r * 0.52f, cy - r * 0.14f, cx, cy - r * 0.66f);
                        break;
                    case AkIcon.Down:
                        g.DrawLine(pen, cx, cy - r * 0.68f, cx, cy + r * 0.64f);
                        g.DrawLine(pen, cx - r * 0.52f, cy + r * 0.14f, cx, cy + r * 0.66f);
                        g.DrawLine(pen, cx + r * 0.52f, cy + r * 0.14f, cx, cy + r * 0.66f);
                        break;
                    case AkIcon.Folder:
                        g.DrawPolygon(pen, new System.Drawing.PointF[] {
                            new System.Drawing.PointF(cx - r * 0.85f, cy - r * 0.56f),
                            new System.Drawing.PointF(cx - r * 0.22f, cy - r * 0.56f),
                            new System.Drawing.PointF(cx - r * 0.04f, cy - r * 0.34f),
                            new System.Drawing.PointF(cx + r * 0.85f, cy - r * 0.34f),
                            new System.Drawing.PointF(cx + r * 0.85f, cy + r * 0.64f),
                            new System.Drawing.PointF(cx - r * 0.85f, cy + r * 0.64f)
                        });
                        break;
                    case AkIcon.Copy:
                        g.DrawRectangle(pen, cx - r * 0.26f, cy - r * 0.26f, r * 1.02f, r * 1.02f);
                        g.DrawLine(pen, cx - r * 0.68f, cy + r * 0.30f, cx - r * 0.68f, cy - r * 0.68f);
                        g.DrawLine(pen, cx - r * 0.68f, cy - r * 0.68f, cx + r * 0.30f, cy - r * 0.68f);
                        break;
                    case AkIcon.Trash:
                        g.DrawLine(pen, cx - r * 0.76f, cy - r * 0.44f, cx + r * 0.76f, cy - r * 0.44f);
                        g.DrawLine(pen, cx - r * 0.28f, cy - r * 0.74f, cx + r * 0.28f, cy - r * 0.74f);
                        g.DrawRectangle(pen, cx - r * 0.54f, cy - r * 0.42f, r * 1.08f, r * 1.16f);
                        break;
                    case AkIcon.Check:
                        g.DrawLine(pen, cx - r * 0.68f, cy + r * 0.04f, cx - r * 0.14f, cy + r * 0.58f);
                        g.DrawLine(pen, cx - r * 0.14f, cy + r * 0.58f, cx + r * 0.74f, cy - r * 0.52f);
                        break;
                    case AkIcon.Swap:
                        g.DrawLine(pen, cx - r * 0.70f, cy - r * 0.32f, cx + r * 0.70f, cy - r * 0.32f);
                        g.DrawLine(pen, cx + r * 0.32f, cy - r * 0.68f, cx + r * 0.72f, cy - r * 0.32f);
                        g.DrawLine(pen, cx + r * 0.70f, cy + r * 0.34f, cx - r * 0.70f, cy + r * 0.34f);
                        g.DrawLine(pen, cx - r * 0.32f, cy + r * 0.70f, cx - r * 0.72f, cy + r * 0.34f);
                        break;
                    case AkIcon.Download:
                        g.DrawLine(pen, cx, cy - r * 0.72f, cx, cy + r * 0.28f);
                        g.DrawLine(pen, cx - r * 0.44f, cy - r * 0.12f, cx, cy + r * 0.32f);
                        g.DrawLine(pen, cx + r * 0.44f, cy - r * 0.12f, cx, cy + r * 0.32f);
                        g.DrawLine(pen, cx - r * 0.74f, cy + r * 0.72f, cx + r * 0.74f, cy + r * 0.72f);
                        break;
                    case AkIcon.Link:
                    case AkIcon.External:
                        g.DrawLine(pen, cx - r * 0.58f, cy + r * 0.58f, cx + r * 0.62f, cy - r * 0.62f);
                        g.DrawLine(pen, cx - r * 0.06f, cy - r * 0.64f, cx + r * 0.64f, cy - r * 0.64f);
                        g.DrawLine(pen, cx + r * 0.64f, cy - r * 0.64f, cx + r * 0.64f, cy + r * 0.06f);
                        break;
                    case AkIcon.Split:
                        g.DrawRectangle(pen, cx - r * 0.82f, cy - r * 0.64f, r * 1.64f, r * 1.28f);
                        g.DrawLine(pen, cx, cy - r * 0.64f, cx, cy + r * 0.64f);
                        break;
                    case AkIcon.Pipette:
                        g.DrawLine(pen, cx - r * 0.66f, cy + r * 0.66f, cx + r * 0.40f, cy - r * 0.40f);
                        g.DrawLine(pen, cx + r * 0.12f, cy - r * 0.68f, cx + r * 0.68f, cy - r * 0.12f);
                        break;
                    case AkIcon.Bolt:
                        g.DrawPolygon(pen, new System.Drawing.PointF[] {
                            new System.Drawing.PointF(cx + r * 0.14f, cy - r * 0.82f),
                            new System.Drawing.PointF(cx - r * 0.62f, cy + r * 0.08f),
                            new System.Drawing.PointF(cx - r * 0.04f, cy + r * 0.08f),
                            new System.Drawing.PointF(cx - r * 0.18f, cy + r * 0.82f),
                            new System.Drawing.PointF(cx + r * 0.62f, cy - r * 0.10f),
                            new System.Drawing.PointF(cx + r * 0.04f, cy - r * 0.10f)
                        });
                        break;
                    case AkIcon.List:
                        g.DrawLine(pen, cx - r * 0.72f, cy - r * 0.46f, cx + r * 0.72f, cy - r * 0.46f);
                        g.DrawLine(pen, cx - r * 0.72f, cy, cx + r * 0.72f, cy);
                        g.DrawLine(pen, cx - r * 0.72f, cy + r * 0.46f, cx + r * 0.72f, cy + r * 0.46f);
                        break;
                    case AkIcon.Filter:
                        g.DrawPolygon(pen, new System.Drawing.PointF[] {
                            new System.Drawing.PointF(cx - r * 0.78f, cy - r * 0.60f),
                            new System.Drawing.PointF(cx + r * 0.78f, cy - r * 0.60f),
                            new System.Drawing.PointF(cx + r * 0.16f, cy + r * 0.08f),
                            new System.Drawing.PointF(cx + r * 0.16f, cy + r * 0.68f),
                            new System.Drawing.PointF(cx - r * 0.16f, cy + r * 0.52f),
                            new System.Drawing.PointF(cx - r * 0.16f, cy + r * 0.08f)
                        });
                        break;
                    case AkIcon.Shield:
                        g.DrawPolygon(pen, new System.Drawing.PointF[] {
                            new System.Drawing.PointF(cx, cy - r * 0.82f),
                            new System.Drawing.PointF(cx + r * 0.72f, cy - r * 0.44f),
                            new System.Drawing.PointF(cx + r * 0.58f, cy + r * 0.34f),
                            new System.Drawing.PointF(cx, cy + r * 0.82f),
                            new System.Drawing.PointF(cx - r * 0.58f, cy + r * 0.34f),
                            new System.Drawing.PointF(cx - r * 0.72f, cy - r * 0.44f)
                        });
                        break;
                    case AkIcon.Person:
                        g.DrawEllipse(pen,cx-r*.36f,cy-r*.87f,r*.72f,r*.72f);
                        g.DrawArc(pen,cx-r*.8f,cy+r*.12f,r*1.6f,r*1.4f,180,180);
                        break;
                    case AkIcon.Lock:
                        g.DrawRectangle(pen, cx - r * 0.58f, cy - r * 0.08f, r * 1.16f, r * 0.84f);
                        g.DrawArc(pen, cx - r * 0.38f, cy - r * 0.76f, r * 0.76f, r * 0.84f, 180, 180);
                        break;
                    case AkIcon.Unlock:
                        g.DrawRectangle(pen, cx - r * 0.58f, cy - r * 0.08f, r * 1.16f, r * 0.84f);
                        g.DrawArc(pen, cx - r * 0.38f, cy - r * 0.76f, r * 0.76f, r * 0.84f, 180, 130);
                        break;
                    case AkIcon.Save:
                        g.DrawRectangle(pen, cx - r * 0.72f, cy - r * 0.72f, r * 1.44f, r * 1.44f);
                        g.DrawRectangle(pen, cx - r * 0.42f, cy - r * 0.72f, r * 0.72f, r * 0.48f);
                        g.DrawRectangle(pen, cx - r * 0.44f, cy + r * 0.14f, r * 0.88f, r * 0.58f);
                        break;
                    case AkIcon.Edit:
                        g.DrawLine(pen, cx - r * 0.62f, cy + r * 0.62f, cx + r * 0.56f, cy - r * 0.56f);
                        g.DrawLine(pen, cx + r * 0.24f, cy - r * 0.74f, cx + r * 0.74f, cy - r * 0.24f);
                        g.DrawLine(pen, cx - r * 0.72f, cy + r * 0.72f, cx - r * 0.34f, cy + r * 0.62f);
                        break;
                    case AkIcon.Undo:
                        g.DrawArc(pen, cx - r * 0.52f, cy - r * 0.34f, r * 1.24f, r * 1.04f, -135, 225);
                        g.DrawLine(pen, cx - r * 0.72f, cy - r * 0.22f, cx - r * 0.28f, cy - r * 0.62f);
                        g.DrawLine(pen, cx - r * 0.72f, cy - r * 0.22f, cx - r * 0.24f, cy + r * 0.10f);
                        break;
                    case AkIcon.ChevLeft:
                        g.DrawLine(pen, cx + r * 0.28f, cy - r * 0.58f, cx - r * 0.34f, cy);
                        g.DrawLine(pen, cx - r * 0.34f, cy, cx + r * 0.28f, cy + r * 0.58f);
                        break;
                    case AkIcon.ChevRight:
                        g.DrawLine(pen, cx - r * 0.28f, cy - r * 0.58f, cx + r * 0.34f, cy);
                        g.DrawLine(pen, cx + r * 0.34f, cy, cx - r * 0.28f, cy + r * 0.58f);
                        break;
                    case AkIcon.Star:
                        System.Drawing.PointF[] sp = new System.Drawing.PointF[10];
                        for (int k = 0; k < 10; k++)
                        {
                            double ang = -System.Math.PI / 2.0 + k * System.Math.PI / 5.0;
                            float rad = (k % 2 == 0) ? r * 0.85f : r * 0.38f;
                            sp[k] = new System.Drawing.PointF(cx + (float)(System.Math.Cos(ang) * rad), cy + (float)(System.Math.Sin(ang) * rad));
                        }
                        g.DrawPolygon(pen, sp);
                        break;
                }
            }
            g.SmoothingMode = oldSm;
        }
    }

    internal sealed class AkButton : System.Windows.Forms.Button
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<System.Windows.Forms.Form, ButtonHint> Hints =
            new System.Runtime.CompilerServices.ConditionalWeakTable<System.Windows.Forms.Form, ButtonHint>();
        public AkKind Kind = AkKind.Secondary;
        public AkIcon Icon = AkIcon.None;
        public bool Active = false;
        public bool Dark = true;
        public int Radius = 6;
        public float VisualScale = 1f;

        // Official Google G, loaded only when the sign-in option is available.
        // https://www.gstatic.com/images/branding/product/2x/googleg_48dp.png
        private static readonly Lazy<Bitmap> googleMark = new Lazy<Bitmap>(delegate {
            using(var stream=new MemoryStream(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAGAAAABgCAYAAADimHc4AAAJH0lEQVR42u1cDWxT1xW+kJgkK2vROnUtbFQabdciaMDvPSewguPnpEWKYH12wjYYgrYDbWvXDW0T0sbmjdgJaVqQtv5Fpe1oGttJ2KDlpyRxxFR1aLQw2qpbKVsXjbLWfyTgnxQn4LtzSCdnGzTP9rX9nrmf9ClWiN/P99177jnnXkE4ODg4ODi0BtrYWBKWTXODsviNgFV0BizCi35Z+oPfIpwMWsSA3ypEgGN+i3QxaJHO+63iEPx8P2CVjgRlaRd859GgVbw/LAumk8tuKSMckyMoG40BWdoEoh8EMWNBq0RZMGCREuPGiC0hq1CD5hKOccAoXQgitQWtwiCKlSeGYIY8E5RNS8jViEGzuRxG+joclShIIem3SicCsvBQwDx3Oil2nKquroAw8EOI5R/iy2uKFiEMPzcXpRGUkCkw3R+AMPMRvqymiQu8LH2HOshUUgzALMQvC2/gy+mJkFUdDVmqBKJXYOoHC2wrpI0X8IX0SExzA7K4hZrNpURPwPwdws07DETQyvpw+EPLwpuJHoCFE4scXouLdEg2WTS+0Iot2hKOfUjC6ppoDRgjQfyd+JDFTmx9+OWqOzXUs5k7LWAR914V4lulZLBWWq+tkW8Vd3PxCxTzIUXr5OIXCCB+Exe/QAhZpdVc/AIhXFt1R+HyfMEPLYJX4fML0EndDnRhpRqUpUegvbwD1qNe6P3/s2jFxzYyiP92/lI+4RyI7IEZt2qoVphNVOK0VboecvavwXefxuZaUYiPwG2+fAgPo/h1SG3XYPuaRabml033wjUP6Vr8UK0k5ryxJgvHA7XSPSRHgNm7FDuzuhMf91BRnByKH4XZ9b189ODxHlC1/wDWkxFdiI/A/keuxMdtyYDFOIfkGR/VifPwhIXmxcc4DAva6RwZ8Fwhj4wMmytn4FEXzYqPGHn+up+E7fPj7Ee+6NRKRU+0CnqIlCd8hsDoK2X07MO3MlxsRQfhmBwg/rfHfAb6H8ZaZ9Lg3WKW4ktPEA51GPOVHEfhJ/LjnTNoWFmQkfgYb/mpNPWj34iCX46JvRV06IHb0x35QdjI+ALhUIexfsN2FPuK7J9GI5tn02CtWgNMjYRDHSglU0b7Sk+j0JNx5MnraajeOFl5f4BwqAeIL6K4apnouYaeWTXvSg21C3hMhXCkYUB/6WYUNh1eSlU3zrlcpesmHOkh0W8YQFEzYfzRG2loQqoaqJMWEI60iq9SyIBiKGamPN9xHQ3bK2mwfsEg4Ug7/bwTRcyWo/sqaPyXs5oIR3q4MGBYgwKyYLKvYibJMWRXjGqdFldUfd8LhGtmY0DJ2wTADbjEXeozIF+pl9EMeJIb8AmdkTfVz4A+wx9ZGJDoM6znBnzCpthQOg2491kYALXEXdyAFM0OWq62BhhiYQDtL5/NDUixtjU+U20ammBiwMvkM9yAiYyoa8dA7E6yMAAbetyAFM3OuMgNKCCtzSOLeAgq7AyozusinBwov5kbMIHOmFFlHVDydxYGQEG3hBugehFmX4iN9hs2cAPUp6HsWxH9hqe4ASlWP5asULsZ72JiQF/JO9yAcdY0xc6qb0f7DN9i1o72VcziBmA7Oqa6M4x1wHwW4g/3VZx3/E56mBsAdEZfImpBu0lJtluSb75yA63vrqeix3aU5BjQ5CrNFWEjZSOjDZmt6W5L+jIVv2vfbXSRV6Gi136JRq9iJDqFxRnrYWJAc2wNSQOYCf0sXeGjvnK6eXcViv5fFDxKF9EhhHZqAPGGmaSgWyJ3ZHQuVC0He2fQlT13o+CXoXLR2NUwn+gMsjO+nFkGROmU9I8m+kpPqRHft/9L1Ny1AsX+NPbpz4DIfiYGuKIvk0wA4j72qVuOvml0+0uVKK4qGj22VbqJ/S2xSrkpkmRigDOaWSaY6DUsuJL4gb7pdP0uMwqr3gC3cmahe8VMnYz+XmY1QNPZOdkcUT/6v+IfPXgjXdZdj6KmT7f9NaF9g4FoGJAyrmRYAb9FskFiwHDfRPE79t5Oq7w2FDNzemzPEI2iduvI7BpX7AzDIuynJBskD5CyWG/Z8Ln+Crpp9yIUkAkFr81FNIa6tuQ1Na7IMVbiw7UumrfGv0iyxZ69X26z99yTEpCZCfZHiEaAR0ZScZ8Vo/vYPNzza8uNXvspFI01BbftRbx+YcUfngHNskPMO6CuqJWwguSxrWNuQGphPiZ57r2tIOK7ovNgoXyPvfiRY4QpHI6pKFQOTYgLbvtG86H8/BfBeB+p876fL912JJGb7md8OWENEGmh0W0fSwmXi5Ck/EV0KytIjo604HUlt6LAvf46npGtpHc93sN48yV6mOQKosfeig+eeypvQbq6YfGeFZ8lDFDd1fA5GEAPosGXu1/1jhYqt4SzFh+rZ2tzXCK5wi0HlpVBS+F4fkxAKjHIln4vdtnvr+q03UpUYm534zTJbRcxrMGgOQjXGZ3sXqaOB2lN23vZZj7tJNfABRPCRBQfOv+0DYGYfzK6bR6oJR7HGSl47M3w+22QUT1n9NoOwN+9mxI8PUqeVXTJr32ZLrynlznC15J8AMLD12FKJ/Ghi5GL258CUc+lVXRZmqIyySPQhF8UqwHIqt9uopbWD9SGni2kEBDdtp3FbILUuY4u3fb6pP1+h4NOJYVAY3djCcTf7uI1AdlIv/qEF0f5/7eanZE/L24NpZupsS9qMFMpZhOQ1c+6qKUlNPGsz8k6R/QGwgCMZoJ9R7GbYOr4LjW3vYsGnIBqdxbRGmAm/KrYTZA6155Y4gzeRLQKWBPs0LKIFKkB+6DIm060DrGr4SvYTige4ZWLMLC2YFOS6AXYDsCdL9iMv6Bn8WEv5AOosC1Er8CeDBRtR/QmPFb6sKa1mzpWX0v0DmwDG7vsa+HF/qUH8QWP7TCEHYkUG3D7EV7uIZzWGh31xyDWLydFjFS72NuwGs8JFVr08TXKtkfy2K3kagQe3L3UUnYrf8tvfFfegMX1R7BZM4twjMPkVSqhx/9j4H7WtQQsqIMQ+l7AzR1jh3IT4Zj8IABu/ghupQFzcBQPhByAkHECPvuNXuUc7lFjjg6fP8bNGvi3f+DIxpACf/sb+Px9+H6d0PnNzxMODg4ODg6N4d82uz3F/TzOlwAAAABJRU5ErkJggg==")))
            using(var original=new Bitmap(stream)) return new Bitmap(original);
        });
        public string Hint;
        private bool _hov = false;
        private bool _down = false;

        public AkButton()
        {
            SetStyle(System.Windows.Forms.ControlStyles.AllPaintingInWmPaint |
                     System.Windows.Forms.ControlStyles.OptimizedDoubleBuffer |
                     System.Windows.Forms.ControlStyles.UserPaint |
                     System.Windows.Forms.ControlStyles.ResizeRedraw, true);
            FlatStyle = System.Windows.Forms.FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = System.Windows.Forms.Cursors.Hand;
            UseMnemonic = false;
        }

        public static void SetHint(System.Windows.Forms.ToolTip fallback, System.Windows.Forms.Control control, string text)
        {
            AkButton button = control as AkButton;
            if (button != null) button.Hint = text;
            else fallback.SetToolTip(control, text);
        }

        private string IconLabel()
        {
            switch (Icon)
            {
                case AkIcon.Refresh: return "Ανανέωση";
                case AkIcon.Sun:
                case AkIcon.Moon: return "Εναλλαγή θέματος";
                case AkIcon.Pin: return "Πάντα στην κορυφή";
                case AkIcon.Search: return "Αναζήτηση";
                case AkIcon.Info: return "Πληροφορίες";
                case AkIcon.Play: return "Έναρξη";
                case AkIcon.Pause: return "Παύση";
                case AkIcon.Stop: return "Διακοπή";
                case AkIcon.Plus: return "Προσθήκη";
                case AkIcon.Minus: return "Αφαίρεση";
                case AkIcon.Close: return "Κλείσιμο";
                case AkIcon.Folder: return "Άνοιγμα φακέλου";
                case AkIcon.Copy: return "Αντιγραφή";
                case AkIcon.Trash: return "Διαγραφή";
                case AkIcon.Swap: return "Εναλλαγή";
                case AkIcon.Download: return "Λήψη";
                case AkIcon.Pipette: return "Επιλογή χρώματος";
                case AkIcon.Filter: return "Φίλτρα";
                case AkIcon.Edit: return "Επεξεργασία";
                case AkIcon.Save: return "Αποθήκευση";
                case AkIcon.External: return "Άνοιγμα σε νέο παράθυρο";
                case AkIcon.ChevLeft: return "Προηγούμενο";
                case AkIcon.ChevRight: return "Επόμενο";
                case AkIcon.None: return "";
                default: return Icon.ToString();
            }
        }

        protected override void OnHandleCreated(System.EventArgs e)
        {
            base.OnHandleCreated(e);
            if (System.String.IsNullOrEmpty(Text) && System.String.IsNullOrEmpty(AccessibleName))
                AccessibleName = System.String.IsNullOrEmpty(Hint) ? IconLabel() : Hint;
        }

        internal string HintText()
        {
            if (!System.String.IsNullOrEmpty(Hint)) return Hint;
            if (System.String.IsNullOrEmpty(Text))
                return System.String.IsNullOrEmpty(AccessibleName) ? IconLabel() : AccessibleName;
            int space = Width - (int)System.Math.Round((Icon == AkIcon.None ? 12 : 31) * VisualScale);
            int natural = System.Windows.Forms.TextRenderer.MeasureText(Text, Font, System.Drawing.Size.Empty,
                System.Windows.Forms.TextFormatFlags.NoPadding | System.Windows.Forms.TextFormatFlags.NoPrefix |
                System.Windows.Forms.TextFormatFlags.SingleLine).Width;
            return natural > space ? Text : "";
        }

        private void ShowHint()
        {
            if (!Enabled || !Visible) return;
            System.Windows.Forms.Form form = FindForm();
            string text = HintText();
            if (form == null || System.String.IsNullOrEmpty(text)) return;
            Hints.GetValue(form, delegate(System.Windows.Forms.Form owner) { return new ButtonHint(owner); }).Show(this, text);
        }

        private bool HideHint()
        {
            System.Windows.Forms.Form form = FindForm();
            ButtonHint hint;
            return form != null && Hints.TryGetValue(form, out hint) && hint.Hide(this);
        }

        private sealed class ButtonHint
        {
            private readonly System.Windows.Forms.ToolTip _tip = new System.Windows.Forms.ToolTip();
            private AkButton _anchor;
            private int _shownAt;

            public ButtonHint(System.Windows.Forms.Form owner)
            {
                _tip.OwnerDraw = true;
                _tip.Draw += delegate(object sender, System.Windows.Forms.DrawToolTipEventArgs e)
                { e.DrawBackground(); e.DrawBorder(); e.DrawText(System.Windows.Forms.TextFormatFlags.NoPrefix | System.Windows.Forms.TextFormatFlags.VerticalCenter | System.Windows.Forms.TextFormatFlags.HorizontalCenter); };
                owner.Disposed += delegate { _tip.Dispose(); _anchor = null; };
                owner.Deactivate += delegate { if (_anchor != null) Hide(_anchor); };
            }

            public void Show(AkButton anchor, string text)
            {
                if (_anchor != null) Hide(_anchor);
                _tip.BackColor = anchor.Dark ? System.Drawing.Color.FromArgb(30, 32, 39) : System.Drawing.Color.White;
                _tip.ForeColor = anchor.Dark ? System.Drawing.Color.FromArgb(242, 244, 247) : System.Drawing.Color.FromArgb(26, 29, 33);
                _anchor = anchor;
                _shownAt = System.Environment.TickCount;
                _tip.Show(text, anchor, anchor.Width / 2, anchor.Height + 4, 5000);
            }

            public bool Hide(AkButton anchor)
            {
                if (_anchor != anchor) return false;
                _anchor = null;
                if (!anchor.IsDisposed && anchor.IsHandleCreated) _tip.Hide(anchor);
                return unchecked((uint)(System.Environment.TickCount - _shownAt)) < 5000;
            }
        }

        protected override void OnMouseEnter(System.EventArgs e) { _hov = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseHover(System.EventArgs e) { base.OnMouseHover(e); ShowHint(); }
        protected override void OnMouseLeave(System.EventArgs e) { _hov = false; _down = false; HideHint(); Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(System.Windows.Forms.MouseEventArgs e) { HideHint(); if (Enabled && e.Button == System.Windows.Forms.MouseButtons.Left) { _down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(System.Windows.Forms.MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(System.EventArgs e) { base.OnGotFocus(e); if (ShowFocusCues && System.Windows.Forms.Control.MouseButtons == System.Windows.Forms.MouseButtons.None) ShowHint(); Invalidate(); }
        protected override void OnLostFocus(System.EventArgs e) { _down = false; HideHint(); base.OnLostFocus(e); Invalidate(); }
        protected override void OnEnabledChanged(System.EventArgs e)
        {
            if (!Enabled) { _down = false; HideHint(); }
            Cursor = Enabled ? System.Windows.Forms.Cursors.Hand : System.Windows.Forms.Cursors.Default;
            base.OnEnabledChanged(e);
            Invalidate();
        }
        protected override void OnKeyDown(System.Windows.Forms.KeyEventArgs e) { if (e.KeyCode == System.Windows.Forms.Keys.Space) { _down = true; Invalidate(); } base.OnKeyDown(e); }
        protected override void OnKeyUp(System.Windows.Forms.KeyEventArgs e) { if (e.KeyCode == System.Windows.Forms.Keys.Space) { _down = false; Invalidate(); } base.OnKeyUp(e); }
        protected override bool ProcessCmdKey(ref System.Windows.Forms.Message msg, System.Windows.Forms.Keys keyData)
        {
            if (keyData == System.Windows.Forms.Keys.Escape && HideHint()) return true;
            if (keyData == System.Windows.Forms.Keys.Enter) { HideHint(); PerformClick(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnPaint(System.Windows.Forms.PaintEventArgs e)
        {
            System.Drawing.Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            System.Drawing.Color parentBg = Parent != null ? Parent.BackColor : (Dark ? System.Drawing.Color.FromArgb(20, 21, 25) : System.Drawing.Color.FromArgb(248, 249, 250));
            g.Clear(parentBg);

            System.Drawing.Color accent = Dark ? System.Drawing.Color.FromArgb(252, 150, 31) : System.Drawing.Color.FromArgb(224, 118, 12);
            System.Drawing.Color accentHov = Dark ? System.Drawing.Color.FromArgb(255, 169, 64) : System.Drawing.Color.FromArgb(204, 102, 8);
            System.Drawing.Color surf = Dark ? System.Drawing.Color.FromArgb(37, 40, 49) : System.Drawing.Color.White;
            System.Drawing.Color surfHov = Dark ? System.Drawing.Color.FromArgb(48, 52, 65) : System.Drawing.Color.FromArgb(236, 239, 243);
            System.Drawing.Color border = Dark ? System.Drawing.Color.FromArgb(68, 74, 91) : System.Drawing.Color.FromArgb(210, 216, 224);
            System.Drawing.Color borderHov = Dark ? System.Drawing.Color.FromArgb(84, 89, 95) : System.Drawing.Color.FromArgb(176, 184, 196);
            System.Drawing.Color fgMain = Dark ? System.Drawing.Color.FromArgb(242, 244, 247) : System.Drawing.Color.FromArgb(26, 29, 33);
            System.Drawing.Color fgMuted = Dark ? System.Drawing.Color.FromArgb(160, 171, 192) : System.Drawing.Color.FromArgb(95, 104, 116);
            System.Drawing.Color fgDis = Dark ? System.Drawing.Color.FromArgb(92, 97, 104) : System.Drawing.Color.FromArgb(170, 178, 188);

            bool en = Enabled;
            System.Drawing.Color bg = parentBg;
            System.Drawing.Color bd = System.Drawing.Color.Transparent;
            System.Drawing.Color fg = en ? fgMain : fgDis;
            bool drawFill = false;

            if (Kind == AkKind.Primary)
            {
                drawFill = true;
                bg = en ? (_hov ? accentHov : accent) : (Dark ? System.Drawing.Color.FromArgb(56, 48, 38) : System.Drawing.Color.FromArgb(228, 224, 218));
                fg = en ? (Dark ? System.Drawing.Color.FromArgb(20, 21, 23) : System.Drawing.Color.White) : fgDis;
            }
            else if (Kind == AkKind.AccentOutline)
            {
                drawFill = true;
                bg = en ? (_hov ? (Dark ? System.Drawing.Color.FromArgb(56, 41, 23) : System.Drawing.Color.FromArgb(255, 243, 228)) : surf) : (Dark ? System.Drawing.Color.FromArgb(32, 34, 36) : System.Drawing.Color.FromArgb(244, 246, 248));
                bd = en ? accent : border;
                fg = en ? accent : fgDis;
            }
            else if (Kind == AkKind.Danger)
            {
                drawFill = true;
                System.Drawing.Color red = Dark ? System.Drawing.Color.FromArgb(240, 104, 118) : System.Drawing.Color.FromArgb(196, 40, 56);
                bg = en ? (_hov ? (Dark ? System.Drawing.Color.FromArgb(62, 30, 36) : System.Drawing.Color.FromArgb(254, 228, 231)) : (Dark ? System.Drawing.Color.FromArgb(46, 28, 32) : System.Drawing.Color.FromArgb(255, 240, 242))) : surf;
                bd = en ? (Dark ? System.Drawing.Color.FromArgb(116, 48, 58) : System.Drawing.Color.FromArgb(236, 154, 164)) : border;
                fg = en ? red : fgDis;
            }
            else if (Kind == AkKind.Tab)
            {
                drawFill = (Active || _hov) && en;
                bg = surfHov;
                if(Active){bg=Dark ? Color.FromArgb(56,41,23) : Color.FromArgb(255,243,228); bd=accent;}
                fg = en ? (Active ? accent : (_hov ? fgMain : fgMuted)) : fgDis;
            }
            else if (Kind == AkKind.Ghost)
            {
                drawFill = (Active || _hov) && en;
                bg = Active ? (Dark ? System.Drawing.Color.FromArgb(56, 41, 23) : System.Drawing.Color.FromArgb(255, 243, 228)) : surfHov;
                bd = Active ? accent : System.Drawing.Color.Transparent;
                fg = en ? (Active ? accent : (_hov ? fgMain : fgMuted)) : fgDis;
            }
            else // Secondary (Ariakit tactile elevated pill)
            {
                drawFill = true;
                bg = en ? (Active ? (Dark ? System.Drawing.Color.FromArgb(56, 41, 23) : System.Drawing.Color.FromArgb(255, 243, 228)) : (_hov ? surfHov : surf)) : (Dark ? System.Drawing.Color.FromArgb(32, 34, 36) : System.Drawing.Color.FromArgb(245, 247, 249));
                bd = en ? (Active ? accent : (_hov ? borderHov : border)) : (Dark ? System.Drawing.Color.FromArgb(44, 47, 50) : System.Drawing.Color.FromArgb(224, 228, 234));
                fg = en ? (Active ? accent : fgMain) : fgDis;
            }

            if (_down && en)
                bg = Kind == AkKind.Primary ? System.Drawing.Color.FromArgb(229, 132, 20) :
                    (Dark ? System.Drawing.Color.FromArgb(32, 34, 37) : System.Drawing.Color.FromArgb(219, 224, 232));
            if (Icon==AkIcon.Google && en) {
                bg=_down?Color.FromArgb(220,227,239):_hov?Color.FromArgb(241,245,251):Color.White;
                fg=Color.FromArgb(31,31,31);
                bd=Color.FromArgb(116,119,117);
            }
            float ox = 0.5f, oy = (_down && en) ? 1.5f : 0.5f;
            float rw = Width - 1.5f, rh = Height - 1.5f - ((_down && en) ? 1f : 0f);
            if (drawFill || bd.A > 0)
            {
                using (System.Drawing.Drawing2D.GraphicsPath gp = AkDraw.RoundRect(ox, oy, rw, rh, Radius))
                {
                    if (drawFill) using (System.Drawing.SolidBrush br = new System.Drawing.SolidBrush(bg)) g.FillPath(br, gp);
                    if (bd.A > 0) using (System.Drawing.Pen p = new System.Drawing.Pen(bd, 1f)) g.DrawPath(p, gp);
                }
            }
            
            if (Focused && ShowFocusCues && Width > 8 && Height > 8)
            {
                using (System.Drawing.Drawing2D.GraphicsPath gp = AkDraw.RoundRect(2, 2, Width - 5, Height - 5, Radius))
                using (System.Drawing.Pen p = new System.Drawing.Pen(Kind == AkKind.Primary ? fg : accent, 2f))
                    g.DrawPath(p, gp);
            }

            string txt = Text ?? "";
            int inset = (int)System.Math.Round(6 * VisualScale);
            System.Windows.Forms.TextFormatFlags flags = System.Windows.Forms.TextFormatFlags.SingleLine |
                System.Windows.Forms.TextFormatFlags.VerticalCenter | System.Windows.Forms.TextFormatFlags.NoPrefix |
                System.Windows.Forms.TextFormatFlags.NoPadding | System.Windows.Forms.TextFormatFlags.EndEllipsis;
            float yShift = (_down && en) ? 1f : 0f;
            if (Icon != AkIcon.None && txt.Length == 0)
            {
                AkDraw.DrawIcon(g, Icon, Width * 0.5f, Height * 0.5f + yShift, 13.5f * VisualScale, fg);
            }
            else if (Icon != AkIcon.None)
            {
                System.Drawing.Size ts = System.Windows.Forms.TextRenderer.MeasureText(g, txt, Font, new System.Drawing.Size(int.MaxValue, int.MaxValue), flags);
                int iconW = (int)System.Math.Round((Icon==AkIcon.Google ? 21 : 13) * VisualScale);
                int startX = System.Math.Max(inset, (Width - iconW - inset - ts.Width) / 2);
                if(Icon==AkIcon.Google)
                {
                    var saved=g.Save();
                    g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(googleMark.Value,startX,(Height-iconW)/2+(int)yShift,iconW,iconW);
                    g.Restore(saved);
                }
                else AkDraw.DrawIcon(g, Icon, startX + iconW * 0.5f, Height * 0.5f + yShift, 12.5f * VisualScale, fg);
                int textLeft = startX + iconW + inset;
                if (textLeft < Width - inset)
                    System.Windows.Forms.TextRenderer.DrawText(g, txt, Font, new System.Drawing.Rectangle(textLeft, (int)yShift, Width - textLeft - inset, Height), fg, flags);
            }
            else
            {
                System.Drawing.Rectangle tr = new System.Drawing.Rectangle(inset, (int)yShift, System.Math.Max(1, Width - inset * 2), Height);
                System.Windows.Forms.TextRenderer.DrawText(g, txt, Font, tr, fg, flags | System.Windows.Forms.TextFormatFlags.HorizontalCenter);
            }
        }
    }

}
