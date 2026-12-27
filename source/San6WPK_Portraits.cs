// San6WPK_Portraits.cs
// Officer portraits: reading the game's file, who uses which picture, and the changed or added ones that mods bring along.
// Used by the launcher (Portrait Editor, building) and the scenario editor. Koei's files are only read, never changed.
//
// A mod keeps its portraits in the folder Portraits\ as PNG files of 96 x 120 pixels:
//   0005 Yuan Shao.png      replaces portrait 5 (1-684); the text after the number is only a note
//   0685F Lady Zhen.png     a new portrait (685-984); M or F puts it with the men or women in Create Officer

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace San6Launcher
{
    /// One portrait file of a mod.
    sealed class PortraitPic { public int Number; public string File, Label = ""; public bool Female; public ModInfo Mod; }

    enum PortraitGroup { Officers, Tribes, Men, Women, Special, Unused, Added }

    static class Portraits
    {
        public const int W = 96, H = 120, Size = W * H, Stock = 685, MaxAdded = 300, Last = Stock + MaxAdded - 1;
        public const string SubFolder = "Portraits", OwnFolder = "MyPortraits";
        public static readonly Regex NameRx = new Regex(@"^(\d{1,4})([MF])?(?:[ _-]+([^\\/:*?""<>|]{0,60}))?\.png$", RegexOptions.IgnoreCase);

        // ---------- the game's files ----------

        static string dir; static byte[] kao, pal; static int[] officerOf;
        static readonly Dictionary<int, Bitmap> stock = new Dictionary<int, Bitmap>(), changed = new Dictionary<int, Bitmap>();
        static Dictionary<int, PortraitPic> active = new Dictionary<int, PortraitPic>();

        public static string Find(string gameDir, string name)
        {
            foreach (string f in Directory.GetFiles(gameDir)) if (string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase)) return f;
            throw new ModException(name + " was not found in the game folder.");
        }

        public static byte[] ReadStock(string gameDir)
        {
            byte[] k = File.ReadAllBytes(Find(gameDir, "Kaodata.s6"));
            if (k.Length != 4 + Stock * (16 + Size) || BitConverter.ToInt32(k, 0) != Stock) throw new ModException("Kaodata.s6 is not the original portrait file of the Steam version.");
            return k;
        }
        public static byte[] ReadPalette(string gameDir)
        {
            byte[] p = File.ReadAllBytes(Find(gameDir, "Palette.S6"));
            if (p.Length < 1028) throw new ModException("Palette.S6 has an unexpected size.");
            return p;
        }

        /// Reads the game's portraits and the ones of the mods that are switched on.
        /// The mod whose scenario is open in the editor: its portraits show even when it is not ticked.
        public static string OpenMod;

        public static void Load(string gameDir)
        {
            if (dir != gameDir || kao == null)
            {
                dir = gameDir; kao = null; officerOf = null; stock.Clear(); kao = ReadStock(gameDir); pal = ReadPalette(gameDir);
            }
            changed.Clear(); active = Active(gameDir);
            if (OpenMod != null && Directory.Exists(Path.Combine(OpenMod, SubFolder))) { ModInfo m = new ModInfo(); m.Dir = OpenMod; ReadFolder(m); foreach (PortraitPic p in m.Portraits) active[p.Number] = p; }
        }
        public static bool Ready { get { return kao != null; } }

        static Dictionary<int, PortraitPic> Active(string gameDir)
        {
            Dictionary<int, PortraitPic> d = new Dictionary<int, PortraitPic>();
            foreach (ModInfo m in EnabledMods(gameDir)) if (m.Errors.Count == 0) foreach (PortraitPic p in m.Portraits) d[p.Number] = p;
            return d;
        }

        /// The ticked mods in load order, as the launcher stores them.
        public static List<ModInfo> EnabledMods(string gameDir)
        {
            List<string> on = new List<string>(), order = new List<string>(); string ini = Path.Combine(gameDir, "San6WPK_EN_Launcher.ini");
            if (File.Exists(ini))
                foreach (string l in File.ReadAllLines(ini))
                {
                    int e = l.IndexOf('='); if (e < 0) continue; string k = l.Substring(0, e).Trim().ToLowerInvariant();
                    if (k == "modsenabled") on.AddRange(l.Substring(e + 1).Split('|')); else if (k == "modorder") order.AddRange(l.Substring(e + 1).Split('|'));
                }
            List<ModInfo> all = ModEngine.FindMods(gameDir); Predicate<ModInfo> ticked = m => on.Exists(x => string.Equals(x.Trim(), m.Folder, StringComparison.OrdinalIgnoreCase));
            List<ModInfo> outl = new List<ModInfo>();
            foreach (string s in order) { ModInfo m = all.Find(x => string.Equals(x.Folder, s.Trim(), StringComparison.OrdinalIgnoreCase)); if (m != null && ticked(m) && !outl.Contains(m)) outl.Add(m); }
            foreach (ModInfo m in all) if (ticked(m) && !outl.Contains(m)) outl.Add(m);
            return outl;
        }

        // ---------- pictures ----------

        static Bitmap Draw(byte[] ix, int at)
        {
            Bitmap b = new Bitmap(W, H, PixelFormat.Format24bppRgb);
            BitmapData d = b.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
            byte[] row = new byte[W * 3];
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++) { int p = 4 + 4 * ix[at + y * W + x]; row[3 * x] = pal[p + 2]; row[3 * x + 1] = pal[p + 1]; row[3 * x + 2] = pal[p]; }
                Marshal.Copy(row, 0, new IntPtr(d.Scan0.ToInt64() + y * d.Stride), row.Length);
            }
            b.UnlockBits(d); return b;
        }

        /// The game's own picture, null for added portraits.
        public static Bitmap Original(int n)
        {
            if (kao == null || n < 0 || n >= Stock) return null;
            Bitmap b; if (!stock.TryGetValue(n, out b)) stock[n] = b = Draw(kao, 4 + 16 * Stock + BitConverter.ToInt32(kao, 4 + 16 * n));
            return b;
        }
        /// The picture the game will show with the ticked mods.
        public static Bitmap Current(int n)
        {
            PortraitPic p; if (!active.TryGetValue(n, out p)) return Original(n);
            Bitmap b; if (changed.TryGetValue(n, out b)) return b;
            try { b = Draw(ReadPicture(p.File, pal), 0); } catch (Exception) { b = null; }
            changed[n] = b; return b;
        }
        public static PortraitPic Source(int n) { PortraitPic p; return active.TryGetValue(n, out p) ? p : null; }
        public static bool Exists(int n) { return n >= 0 && n < Stock || active.ContainsKey(n); }
        public static int Highest { get { int h = Stock - 1; foreach (int n in active.Keys) h = Math.Max(h, n); return h; } }

        // ---------- colours: every portrait shares the 234 colours 12-245 of the game's palette ----------

        const int FirstColour = 12, LastColour = 245;

        static int Nearest(byte[] p, int r, int g, int b)
        {
            int best = FirstColour, bd = int.MaxValue;
            for (int i = FirstColour; i <= LastColour; i++)
            {
                int dr = r - p[4 + 4 * i], dg = g - p[5 + 4 * i], db = b - p[6 + 4 * i], d = 3 * dr * dr + 6 * dg * dg + 2 * db * db;
                if (d < bd) { bd = d; best = i; if (d == 0) break; }
            }
            return best;
        }

        static int[] Pixels(Bitmap b)
        {
            int[] px = new int[W * H];
            using (Bitmap c = b.Clone(new Rectangle(0, 0, W, H), PixelFormat.Format32bppArgb))
            {
                BitmapData d = c.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                for (int y = 0; y < H; y++) Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + y * d.Stride), px, y * W, W);
                c.UnlockBits(d);
            }
            return px;
        }

        /// Colour numbers of a 96 x 120 picture. dither: mix neighbouring colours so that soft shades survive.
        static byte[] Convert(Bitmap b, byte[] p, bool dither)
        {
            int[] px = Pixels(b); byte[] o = new byte[Size]; Dictionary<int, byte> memo = new Dictionary<int, byte>();
            float[,] err = new float[W * H, 3];
            for (int y = 0; y < H; y++)
                for (int k = 0; k < W; k++)
                {
                    bool back = dither && (y & 1) == 1; int x = back ? W - 1 - k : k, i = y * W + x, r = px[i] >> 16 & 255, g = px[i] >> 8 & 255, l = px[i] & 255;
                    if (dither) { r = Clamp(r + err[i, 0]); g = Clamp(g + err[i, 1]); l = Clamp(l + err[i, 2]); }
                    int key = r << 16 | g << 8 | l; byte c;
                    if (!memo.TryGetValue(key, out c)) memo[key] = c = (byte)Nearest(p, r, g, l);
                    o[i] = c; if (!dither) continue;
                    float[] e = { r - p[4 + 4 * c], g - p[5 + 4 * c], l - p[6 + 4 * c] }; int s = back ? -1 : 1;
                    for (int q = 0; q < 3; q++)
                    {
                        float v = e[q] * 0.45f / 16;        // gentle: more looks grainy at this size
                        if (x + s >= 0 && x + s < W) err[i + s, q] += v * 7;
                        if (y + 1 == H) continue;
                        err[i + W, q] += v * 5;
                        if (x - s >= 0 && x - s < W) err[i + W - s, q] += v * 3;
                        if (x + s >= 0 && x + s < W) err[i + W + s, q] += v;
                    }
                }
            return o;
        }
        static int Clamp(float v) { return v < 0 ? 0 : v > 255 ? 255 : (int)(v + 0.5f); }

        // Average colour of the skin in the game's 650 faces by brightness, from 24 in steps of 16
        static readonly int[] skin = { 24,16,8, 46,36,20, 67,51,32, 89,70,38, 110,85,43, 130,98,59, 151,116,72, 169,129,80, 187,144,85, 203,158,105, 221,178,113, 235,196,125, 247,211,137, 247,231,156 };

        static float Ramp(float v) { return v < 0 ? 0 : v > 1 ? 1 : v; }

        /// Brings a 96 x 120 picture closer to the game's painting: full range of light and dark, ochre skin, crisp dark lines. k = 0..1
        public static Bitmap GameLook(Bitmap b, float k)
        {
            int[] px = Pixels(b); int len = px.Length; float[][] c = { new float[len], new float[len], new float[len] }; float[] y = new float[len];
            for (int i = 0; i < len; i++) { c[0][i] = px[i] >> 16 & 255; c[1][i] = px[i] >> 8 & 255; c[2][i] = px[i] & 255; y[i] = Light(c, i); }
            float[] s = (float[])y.Clone(); Array.Sort(s); float lo = s[len / 50], hi = Math.Max(lo + 20, s[len - 1 - len / 50]);
            for (int i = 0; i < len; i++)
            {
                float f = (y[i] + (18 + Ramp((y[i] - lo) / (hi - lo)) * 192 - y[i]) * k) / Math.Max(1, y[i]);
                for (int q = 0; q < 3; q++) c[q][i] = Math.Min(255, c[q][i] * f);
                float r = c[0][i], g = c[1][i], l = c[2][i], mx = Math.Max(r, Math.Max(g, l)), mn = Math.Min(r, Math.Min(g, l)), d = Math.Max(mx - mn, 0.001f), sat = d / Math.Max(mx, 1);
                float h = 60 * (mx == r ? (g - l) / d : mx == g ? (l - r) / d + 2 : (r - g) / d + 4); if (h < 0) h += 360;
                // orange to yellow tones, and pale pinks; strong reds (clothes) stay
                float w = Ramp((h - 8) / 8) * Ramp((55 - h) / 10) * (1 - Ramp((22 - h) / 5) * Ramp((sat - 0.52f) / 0.08f)); if (sat < 0.45f) w = Math.Max(w, h <= 12 ? 1 : Ramp((h - 345) / 10));
                w *= Ramp((sat - 0.12f) / 0.12f) * k * 0.75f; y[i] = Light(c, i);
                float t = Math.Max(0, Math.Min(12.999f, (y[i] - 24) / 16)); int a = (int)t; t -= a;
                for (int q = 0; q < 3; q++) { float to = skin[3 * a + q] * (1 - t) + skin[3 * a + 3 + q] * t; c[q][i] += (to - c[q][i]) * w; }
                y[i] = Light(c, i);
            }
            float[] m = Blur(Blur(y, 1, 0), 0, 1); Bitmap o = new Bitmap(W, H, PixelFormat.Format32bppArgb);
            BitmapData bd = o.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            for (int i = 0; i < len; i++)
            {
                float d = Math.Max(-28, Math.Min(22, y[i] - m[i])) * k * 0.9f;
                px[i] = 255 << 24 | Clamp(c[0][i] + d) << 16 | Clamp(c[1][i] + d) << 8 | Clamp(c[2][i] + d);
            }
            for (int r = 0; r < H; r++) Marshal.Copy(px, r * W, new IntPtr(bd.Scan0.ToInt64() + r * bd.Stride), W);
            o.UnlockBits(bd); return o;
        }
        static float Light(float[][] c, int i) { return 0.299f * c[0][i] + 0.587f * c[1][i] + 0.114f * c[2][i]; }
        static float[] Blur(float[] v, int dx, int dy)
        {
            float[] g = { 0.399f, 0.242f, 0.054f, 0.005f }, o = new float[v.Length];
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
                {
                    float t = 0; for (int j = -3; j <= 3; j++) t += g[Math.Abs(j)] * v[Math.Max(0, Math.Min(H - 1, y + j * dy)) * W + Math.Max(0, Math.Min(W - 1, x + j * dx))];
                    o[y * W + x] = t / 1.001f;
                }
            return o;
        }

        /// A picture as the game will show it.
        public static Bitmap InGameColours(Bitmap b, bool dither) { return Draw(Convert(b, pal, dither), 0); }

        /// Colour numbers of a portrait file.
        public static byte[] ReadPicture(string file, byte[] palette)
        {
            using (MemoryStream ms = new MemoryStream(File.ReadAllBytes(file))) using (Bitmap b = new Bitmap(ms))
            {
                if (b.Width != W || b.Height != H) throw new ModException(Path.GetFileName(file) + " is not " + W + " x " + H + " pixels.");
                return Convert(b, palette, false);
            }
        }

        // ---------- portraits of a mod ----------

        public static void ReadFolder(ModInfo m)
        {
            string d = Path.Combine(m.Dir, SubFolder); if (!Directory.Exists(d)) return;
            string[] files = Directory.GetFiles(d); Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (string f in files)
            {
                string name = Path.GetFileName(f); Match r = NameRx.Match(name); if (!name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) continue;
                int n = r.Success ? int.Parse(r.Groups[1].Value) : -1;
                if (n < 1 || n > Last) { m.Errors.Add("Portraits\\" + name + ": the name must start with a portrait number (1-" + Last + ")"); continue; }
                if (m.Portraits.Exists(p => p.Number == n)) { m.Errors.Add("Portraits\\" + name + ": portrait " + n + " is there twice"); continue; }
                byte[] h = new byte[24]; int got; using (FileStream s = File.OpenRead(f)) got = s.Read(h, 0, 24);
                if (got < 24 || h[1] != 'P' || h[2] != 'N' || h[3] != 'G') { m.Errors.Add("Portraits\\" + name + " is not a PNG picture"); continue; }
                if ((h[16] | h[17]) != 0 || (h[20] | h[21]) != 0 || (h[18] << 8 | h[19]) != W || (h[22] << 8 | h[23]) != H) { m.Errors.Add("Portraits\\" + name + " is not " + W + " x " + H + " pixels (the Portrait Editor can fit it)"); continue; }
                m.Portraits.Add(new PortraitPic { Number = n, File = f, Label = r.Groups[3].Value.Trim(), Female = r.Groups[2].Value.ToUpperInvariant() == "F", Mod = m });
            }
        }

        public static string FileName(int n, bool female, string label)
        {
            StringBuilder sb = new StringBuilder(); foreach (char c in label ?? "") if (c >= 32 && c < 127 && "\\/:*?\"<>|.".IndexOf(c) < 0) sb.Append(c);
            string l = sb.ToString().Trim(); if (l.Length > 40) l = l.Substring(0, 40).Trim();
            return n.ToString("0000") + (n >= Stock ? female ? "F" : "M" : "") + (l.Length > 0 ? " " + l : "") + ".png";
        }

        // ---------- the player's own portraits: Mods\MyPortraits ----------

        public static ModInfo Own(string gameDir) { string d = Path.Combine(Path.Combine(gameDir, "Mods"), OwnFolder); return File.Exists(Path.Combine(d, "mod.ini")) ? ModEngine.ReadMod(d) : null; }

        public static void SaveOwn(string gameDir, int n, bool female, string label, Bitmap b)
        {
            string d = Path.Combine(Path.Combine(gameDir, "Mods"), OwnFolder), sub = Path.Combine(d, SubFolder), ini = Path.Combine(d, "mod.ini");
            Directory.CreateDirectory(sub);
            if (!File.Exists(ini)) File.WriteAllText(ini, "[Mod]\r\nName=My Portraits\r\nAuthor=\r\nVersion=\r\nDescription=Portraits changed or added in the launcher's Portrait Editor.\r\n", new UTF8Encoding(false));
            string to = Path.Combine(sub, FileName(n, female, label)), tmp = to + ".tmp";
            b.Save(tmp, ImageFormat.Png);
            foreach (string f in OwnFiles(gameDir, n)) File.Delete(f);
            File.Move(tmp, to);
        }
        public static List<string> OwnFiles(string gameDir, int n)
        {
            List<string> l = new List<string>(); string sub = Path.Combine(Path.Combine(Path.Combine(gameDir, "Mods"), OwnFolder), SubFolder);
            if (Directory.Exists(sub)) foreach (string f in Directory.GetFiles(sub)) { Match r = NameRx.Match(Path.GetFileName(f)); if (r.Success && int.Parse(r.Groups[1].Value) == n) l.Add(f); }
            return l;
        }
        /// Removes the mod folder when no portrait is left in it.
        public static void TidyOwn(string gameDir) { ModInfo m = Own(gameDir); if (m != null && m.Portraits.Count == 0 && m.Errors.Count == 0) Directory.Delete(m.Dir, true); }
        /// First number no installed mod uses for a new portrait, ticked or not. -1 when all are taken.
        public static int FreeNumber(string gameDir)
        {
            List<int> used = new List<int>(); foreach (ModInfo m in ModEngine.FindMods(gameDir)) foreach (PortraitPic p in m.Portraits) used.Add(p.Number);
            for (int n = Stock; n <= Last; n++) if (!used.Contains(n)) return n;
            return -1;
        }

        // ---------- who uses a portrait ----------

        // Characters without an officer of their own. The game shows them in events, searches and duels, and offers them in
        // Create Officer after a double-click on an invisible button, just above "Age 50" in the box "Born".
        static readonly string[] special = { "Hua Tuo", "Sima Hui", "Xu Shao", "Yu Ji", "Zuo Ci", "Guan Lu", "Master Zixu", "Old Sage of Nanhua", "Emperor Xian", "Diaochan", "Commoner", "Soldier", "Child",
            "Emperor Ling", "Emperor Shao", "Woman", "Old man (Cao Song)", "Xu Shu's mother", "Court official, envoy", "Soldier", "General", "General", "Maid", "Lady Cai", "Envoy of Wa", "Envoy of Goguryeo", "Envoy of Dayuan",
            "Envoy of Kushan", "Envoy of Parthia", "Envoy of Rome", "Bandits, tiger hunt", "Pirates", "Yellow Turbans", "Woman (not seen in events)" };
        const int FirstMan = 551, FirstWoman = 621, FirstSpecial = 651;

        static int OfficerOf(int n)
        {
            if (officerOf == null)
            {
                officerOf = new int[Stock]; for (int i = 0; i < Stock; i++) officerOf[i] = -1;
                try
                {
                    byte[] b = ModEngine.ReadStock(dir, 1); FieldDef f = ModEngine.Field("Officer", "Portrait");
                    for (int o = 549; o >= 0; o--) { int p = ModEngine.GetField(b, f, o); if (p > 0 && p < Stock) officerOf[p] = o; }
                }
                catch (Exception) { }
            }
            return n >= 0 && n < Stock ? officerOf[n] : -1;
        }

        public static PortraitGroup Group(int n)
        {
            if (n >= Stock) return PortraitGroup.Added;
            if (n >= FirstSpecial) return PortraitGroup.Special;
            if (n >= FirstWoman) return PortraitGroup.Women;
            if (n >= FirstMan) return PortraitGroup.Men;
            return OfficerOf(n) < 0 ? PortraitGroup.Unused : n >= 539 ? PortraitGroup.Tribes : PortraitGroup.Officers;
        }

        public static string Name(int n)
        {
            PortraitPic p = Source(n);
            switch (Group(n))
            {
                case PortraitGroup.Added: return p != null && p.Label.Length > 0 ? p.Label : "New portrait";
                case PortraitGroup.Special: return special[n - FirstSpecial];
                case PortraitGroup.Men: return "Man " + (n - FirstMan + 1);
                case PortraitGroup.Women: return "Woman " + (n - FirstWoman + 1);
                case PortraitGroup.Unused: return n == 0 ? "Empty" : Name(CopyOf(n)) + " (copy)";
                default: int o = OfficerOf(n); return EditorData.Officers[o];
            }
        }

        static readonly int[] copies = { 541, 542, 545, 546, 547, 548, 543, 544, 549 };
        /// 521-538 hold the tribal portraits a second time.
        static int CopyOf(int n) { return n >= 530 ? 550 : copies[n - 521]; }

        public static string Usage(int n)
        {
            switch (Group(n))
            {
                case PortraitGroup.Added: PortraitPic p = Source(n); return "A new portrait for " + (p != null && p.Female ? "women" : "men") + ". It can be chosen in Create Officer and in the Scenario Editor.";
                case PortraitGroup.Special: return "A character of events, searches or envoys. Create Officer also offers it after a double-click on the empty spot in the top right corner of its \"Born\" box.";
                case PortraitGroup.Men: return "Can be chosen for men in Create Officer.";
                case PortraitGroup.Women: return "Can be chosen for women in Create Officer.";
                case PortraitGroup.Tribes: return "Used by the tribes. The common officers of a tribe share one portrait.";
                case PortraitGroup.Unused: return n == 0 ? "No portrait." : "A copy of portrait " + CopyOf(n) + ", " + Name(CopyOf(n)) + ". Nobody uses the copy in the original game; the Scenario Editor can give it to an officer.";
                default: return "The portrait of " + Name(n) + " in every scenario.";
            }
        }

        public static readonly string[] GroupNames = { "Officers of history", "Tribes", "Create Officer: men", "Create Officer: women", "Events and special", "Not used by the game", "New portraits" };

        public static List<int> All() { List<int> l = new List<int>(); for (int n = 1; n < Stock; n++) l.Add(n); for (int n = Stock; n <= Last; n++) if (active.ContainsKey(n)) l.Add(n); return l; }
        public static List<int> InGroup(PortraitGroup g)
        {
            List<int> l = All().FindAll(n => Group(n) == g);
            if (g == PortraitGroup.Officers) l.Sort((a, b) => string.Compare(Name(a), Name(b), StringComparison.OrdinalIgnoreCase));
            return l;
        }
    }

    /// Scrolling grid of portraits.
    sealed class PortraitGrid : Control
    {
        const int CW = 108, CH = 158;
        readonly VScrollBar bar = new VScrollBar(); List<int> items = new List<int>(); readonly List<int> chosen = new List<int>(); int anchor = -1; bool multi;
        public event EventHandler SelectionChanged, Activated;

        public PortraitGrid(bool multi)
        {
            this.multi = multi; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
            BackColor = SystemColors.Window; TabStop = true; bar.Dock = DockStyle.Right; bar.SmallChange = 40; bar.ValueChanged += delegate { Invalidate(); }; Controls.Add(bar);
        }

        public List<int> Items { get { return items; } set { items = value; chosen.RemoveAll(n => !items.Contains(n)); anchor = -1; Fit(); bar.Value = 0; Invalidate(); Changed(); } }
        public List<int> Selected { get { return items.FindAll(n => chosen.Contains(n)); } }
        public int Single { get { return chosen.Count == 1 ? chosen[0] : -1; } }
        public void Select(int n) { chosen.Clear(); if (items.Contains(n)) { chosen.Add(n); anchor = items.IndexOf(n); Show(anchor); } Invalidate(); Changed(); }
        void Changed() { if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty); }

        int Cols { get { return Math.Max(1, (Width - bar.Width) / CW); } }
        void Fit()
        {
            int total = (items.Count + Cols - 1) / Cols * CH + 6, top = Math.Max(0, total - Height);
            bar.Enabled = top > 0; bar.LargeChange = Math.Max(1, Height); bar.Maximum = Math.Max(0, total - 1); if (bar.Value > top) bar.Value = top;
        }
        void Scroll(int v) { bar.Value = Math.Max(0, Math.Min(v, Math.Max(0, bar.Maximum - bar.LargeChange + 1))); }
        void Show(int i) { int y = i / Cols * CH; if (y < bar.Value) Scroll(y); else if (y + CH > bar.Value + Height) Scroll(y + CH - Height); }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Fit(); }
        protected override void OnMouseWheel(MouseEventArgs e) { Scroll(bar.Value - e.Delta * CH / 120 / 2); base.OnMouseWheel(e); }

        int HitTest(Point p) { int c = (p.X - 4) / CW; if (p.X < 4 || c >= Cols) return -1; int i = (p.Y + bar.Value - 4) / CH * Cols + c; return p.Y + bar.Value >= 4 && i < items.Count ? i : -1; }

        void Pick(int i, bool add, bool range)
        {
            int n = items[i];
            if (multi && range && anchor >= 0) { if (!add) chosen.Clear(); for (int k = Math.Min(i, anchor); k <= Math.Max(i, anchor); k++) if (!chosen.Contains(items[k])) chosen.Add(items[k]); }
            else if (multi && add) { if (!chosen.Remove(n)) chosen.Add(n); anchor = i; }
            else { chosen.Clear(); chosen.Add(n); anchor = i; }
            last = i; Show(i); Invalidate(); Changed();
        }
        int last;
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus(); int i = HitTest(e.Location);
            if (i >= 0 && (e.Button == MouseButtons.Left || !chosen.Contains(items[i]))) Pick(i, (ModifierKeys & Keys.Control) != 0, (ModifierKeys & Keys.Shift) != 0);
            base.OnMouseDown(e);
        }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { base.OnMouseDoubleClick(e); if (HitTest(e.Location) >= 0 && Activated != null) Activated(this, e); }
        protected override bool IsInputKey(Keys k) { Keys c = k & Keys.KeyCode; return c == Keys.Up || c == Keys.Down || c == Keys.Left || c == Keys.Right || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e); if (items.Count == 0) return;
            if (multi && e.Control && e.KeyCode == Keys.A) { chosen.Clear(); chosen.AddRange(items); Invalidate(); Changed(); return; }
            int page = Math.Max(1, Height / CH) * Cols, d = e.KeyCode == Keys.Left ? -1 : e.KeyCode == Keys.Right ? 1 : e.KeyCode == Keys.Up ? -Cols : e.KeyCode == Keys.Down ? Cols : e.KeyCode == Keys.PageUp ? -page : e.KeyCode == Keys.PageDown ? page : 0;
            int to = e.KeyCode == Keys.Home ? 0 : e.KeyCode == Keys.End ? items.Count - 1 : d != 0 ? chosen.Count == 0 ? 0 : last + d : -1;
            if (d == 0 && e.KeyCode != Keys.Home && e.KeyCode != Keys.End) return;
            Pick(Math.Max(0, Math.Min(items.Count - 1, to)), false, e.Shift); e.Handled = true;
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(BackColor);
            for (int i = Math.Max(0, bar.Value / CH * Cols); i < items.Count; i++)
            {
                int x = 4 + i % Cols * CW, y = 4 + i / Cols * CH - bar.Value, n = items[i]; if (y > Height) break;
                bool on = chosen.Contains(n);
                if (on) using (SolidBrush b = new SolidBrush(Focused_ ? SystemColors.Highlight : SystemColors.InactiveCaption)) g.FillRectangle(b, x, y, CW - 2, CH - 2);
                Bitmap p = Portraits.Current(n); if (p != null) g.DrawImage(p, new Rectangle(x + 5, y + 4, Portraits.W, Portraits.H));
                if (Portraits.Source(n) != null)
                {
                    Point[] t = { new Point(x + 5 + Portraits.W - 22, y + 4), new Point(x + 5 + Portraits.W, y + 4), new Point(x + 5 + Portraits.W, y + 26) };
                    g.FillPolygon(Brushes.Gold, t); g.DrawPolygon(Pens.SaddleBrown, t);
                }
                TextRenderer.DrawText(g, n + "  " + Portraits.Name(n), Font, new Rectangle(x, y + 5 + Portraits.H, CW - 2, 28), on && Focused_ ? SystemColors.HighlightText : SystemColors.ControlText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            if (items.Count == 0) TextRenderer.DrawText(g, "Nothing here.", Font, new Rectangle(0, 20, Width - bar.Width, 24), SystemColors.GrayText, TextFormatFlags.HorizontalCenter);
            ControlPaint.DrawBorder(g, new Rectangle(0, 0, Width - bar.Width, Height), SystemColors.ControlDark, ButtonBorderStyle.Solid);
        }
        bool Focused_ { get { return ContainsFocus; } }
    }

    /// Groups on the left, search above, grid in the middle. Shared by the Portrait Editor and the chooser.
    sealed class PortraitBrowser : Panel
    {
        readonly ListBox groups = new ListBox(); readonly TextBox find = new TextBox(); public readonly PortraitGrid Grid; readonly bool changes;
        bool loading;
        public PortraitBrowser(bool multi, bool changes)
        {
            this.changes = changes; Grid = new PortraitGrid(multi);
            Label l = new Label(); l.Text = "Find"; l.SetBounds(0, 4, 34, 18); Controls.Add(l); find.SetBounds(36, 1, 144, 23); Controls.Add(find);
            groups.IntegralHeight = false; Controls.Add(groups); Controls.Add(Grid);
            find.TextChanged += delegate { Refill(); }; groups.SelectedIndexChanged += delegate { if (!loading) Refill(); };
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); groups.SetBounds(0, 32, 180, Math.Max(20, Height - 32)); Grid.SetBounds(188, 0, Math.Max(40, Width - 188), Height); }

        List<int> Rows(int i)
        {
            if (i == 0) return Portraits.All();
            if (i <= Portraits.GroupNames.Length) return Portraits.InGroup((PortraitGroup)(i - 1));
            return Portraits.All().FindAll(n => Portraits.Source(n) != null);
        }
        /// Reads the counts and the shown group again.
        public void Reload()
        {
            int keep = Math.Max(0, groups.SelectedIndex); List<int> sel = Grid.Selected; loading = true; groups.Items.Clear();
            for (int i = 0; i <= Portraits.GroupNames.Length + (changes ? 1 : 0); i++) groups.Items.Add((i == 0 ? "All portraits" : i <= Portraits.GroupNames.Length ? Portraits.GroupNames[i - 1] : "Changed or new") + " (" + Rows(i).Count + ")");
            groups.SelectedIndex = keep; loading = false; Refill(); if (sel.Count == 1) Grid.Select(sel[0]);
        }
        void Refill()
        {
            List<int> l = Rows(Math.Max(0, groups.SelectedIndex)); string q = find.Text.Trim(); int num;
            if (q.Length > 0) l = l.FindAll(n => int.TryParse(q, out num) ? n == num : Portraits.Name(n).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
            Grid.Items = l;
        }
        public void ShowGroup(int i) { groups.SelectedIndex = i; }
        public void ShowPortrait(int n) { find.Text = ""; groups.SelectedIndex = 1 + (int)Portraits.Group(n); Grid.Select(n); }
    }

    /// Choosing one portrait.
    sealed class PortraitChooser : Form
    {
        readonly PortraitBrowser b = new PortraitBrowser(false, false);
        public int Number { get { return b.Grid.Single; } }
        public PortraitChooser(int current)
        {
            Text = "Choose a Portrait"; Font = new Font("Segoe UI", 9f); StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = false; ClientSize = new Size(860, 560); MinimumSize = new Size(560, 360);
            Button ok = new Button(), no = new Button(); ok.Text = "OK"; no.Text = "Cancel"; ok.DialogResult = DialogResult.OK; no.DialogResult = DialogResult.Cancel;
            ok.SetBounds(ClientSize.Width - 184, ClientSize.Height - 36, 84, 26); no.SetBounds(ClientSize.Width - 94, ClientSize.Height - 36, 84, 26); ok.Anchor = no.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
            b.SetBounds(10, 10, ClientSize.Width - 20, ClientSize.Height - 56); b.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom;
            Controls.Add(b); Controls.Add(ok); Controls.Add(no); AcceptButton = ok; CancelButton = no;
            b.Grid.SelectionChanged += delegate { ok.Enabled = Number >= 0; }; b.Grid.Activated += delegate { DialogResult = DialogResult.OK; };
            b.Reload(); if (current > 0 && Portraits.Exists(current)) b.ShowPortrait(current);
            Shown += delegate { if (Number >= 0) b.Grid.Select(Number); b.Grid.Focus(); };
        }
    }
}
