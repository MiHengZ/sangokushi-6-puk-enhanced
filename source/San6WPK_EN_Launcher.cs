// San6WPK_EN_Launcher.cs
// Bilingual launcher for Sangokushi VI with Power Up Kit (Steam).
// It contains none of Koei Tecmo's artwork: the background and button
// bitmaps are read at runtime from the installed San6WPK_Launcher.exe.
//
// Build (done by build_launcher.bat):
//   csc /target:winexe /out:San6WPK_EN_Launcher.exe San6WPK_EN_Launcher.cs San6WPK_ModEngine.cs San6WPK_GameRules.cs San6WPK_Factions51.cs San6WPK_ModPackage.cs San6WPK_SaveManager.cs San6WPK_Portraits.cs San6WPK_PortraitManager.cs San6WPK_EditorData.cs
//
// Settings are stored in San6WPK_EN_Launcher.ini next to the EXE:
//   [Launcher]
//   Language=en            (en or ja)
//   GameJP=San6WPK.exe
//   GameEN=San6WPK_EN.exe
//   ReadmeEN=README_EN.txt (optional; Readme.txt is used if missing)
//   ModOrder=A|B|C         (load order of the folders in Mods\, managed by the Mods window)
//   ModsEnabled=A|C        (enabled mods; applied to the English version only)
//   Factions51=1           (room for 51 factions, with saves of its own)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace San6Launcher
{
    static class Native
    {
        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        public const uint LOAD_LIBRARY_AS_DATAFILE = 0x00000002;
        public const uint LOAD_LIBRARY_AS_IMAGE_RESOURCE = 0x00000020;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr LoadLibraryEx(string lpFileName, IntPtr hFile, uint dwFlags);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool FreeLibrary(IntPtr hModule);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr FindResource(IntPtr hModule, string lpName, IntPtr lpType);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "FindResourceW")]
        public static extern IntPtr FindResourceById(IntPtr hModule, IntPtr lpName, IntPtr lpType);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr LoadResource(IntPtr hModule, IntPtr hResInfo);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr LockResource(IntPtr hResData);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern uint SizeofResource(IntPtr hModule, IntPtr hResInfo);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern uint GetPrivateProfileString(string section, string key, string def,
            StringBuilder retVal, uint size, string filePath);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern bool WritePrivateProfileString(string section, string key, string val, string filePath);
    }

    // Reads RT_BITMAP resources out of another EXE without running it.
    sealed class ResourceSource : IDisposable
    {
        IntPtr module = IntPtr.Zero;

        public ResourceSource(string path)
        {
            if (File.Exists(path))
                module = Native.LoadLibraryEx(path, IntPtr.Zero,
                    Native.LOAD_LIBRARY_AS_DATAFILE | Native.LOAD_LIBRARY_AS_IMAGE_RESOURCE);
        }

        public bool Ok { get { return module != IntPtr.Zero; } }

        public Bitmap GetBitmap(string name)
        {
            if (!Ok) return null;
            return FromResource(Native.FindResource(module, name, (IntPtr)2));
        }

        public Bitmap GetBitmap(int id)
        {
            if (!Ok) return null;
            return FromResource(Native.FindResourceById(module, (IntPtr)id, (IntPtr)2));
        }

        Bitmap FromResource(IntPtr hRes)
        {
            if (hRes == IntPtr.Zero) return null;
            IntPtr hData = Native.LoadResource(module, hRes);
            if (hData == IntPtr.Zero) return null;
            IntPtr p = Native.LockResource(hData);
            int size = (int)Native.SizeofResource(module, hRes);
            if (p == IntPtr.Zero || size < 40) return null;
            byte[] dib = new byte[size];
            Marshal.Copy(p, dib, 0, size);

            // Rebuild a .bmp file: BITMAPFILEHEADER + the DIB from the resource.
            int headerSize = BitConverter.ToInt32(dib, 0);
            int bitCount = BitConverter.ToInt16(dib, 14);
            int compression = headerSize >= 20 ? BitConverter.ToInt32(dib, 16) : 0;
            int clrUsed = headerSize >= 36 ? BitConverter.ToInt32(dib, 32) : 0;
            int palette = clrUsed != 0 ? clrUsed : (bitCount <= 8 ? (1 << bitCount) : 0);
            int masks = (compression == 3 && headerSize == 40) ? 12 : 0;
            int offBits = 14 + headerSize + masks + palette * 4;

            byte[] file = new byte[14 + size];
            file[0] = (byte)'B'; file[1] = (byte)'M';
            BitConverter.GetBytes(file.Length).CopyTo(file, 2);
            BitConverter.GetBytes(offBits).CopyTo(file, 10);
            Buffer.BlockCopy(dib, 0, file, 14, size);
            try
            {
                using (MemoryStream ms = new MemoryStream(file))
                using (Bitmap tmp = new Bitmap(ms))
                {
                    Bitmap copy = new Bitmap(tmp.Width, tmp.Height, PixelFormat.Format32bppArgb);
                    using (Graphics g = Graphics.FromImage(copy)) g.DrawImage(tmp, 0, 0, tmp.Width, tmp.Height);
                    return copy;
                }
            }
            catch { return null; }
        }

        public void Dispose()
        {
            if (module != IntPtr.Zero) { Native.FreeLibrary(module); module = IntPtr.Zero; }
        }
    }

    enum Lang { Japanese, English }

    // A button that draws one of four state images: Up, Hover (Focus), Down, Disabled.
    sealed class ImageButton : Control
    {
        public Bitmap ImgUp, ImgHover, ImgDown, ImgDisabled;
        bool hover, pressed;

        public ImageButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            // Clicks are raised by OnMouseUp/OnKeyDown below, not by the standard handling.
            SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public void SetImages(Bitmap up, Bitmap hov, Bitmap down, Bitmap dis)
        {
            ImgUp = up; ImgHover = hov; ImgDown = down; ImgDisabled = dis;
            if (up != null) Size = up.Size;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { pressed = true; Focus(); Invalidate(); }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool fire = pressed && ClientRectangle.Contains(e.Location);
            pressed = false; Invalidate();
            base.OnMouseUp(e);
            if (fire) OnClick(EventArgs.Empty);
        }

        protected override void OnClick(EventArgs e)
        {
            // Clicks are raised from OnMouseUp / keyboard only.
            if (Enabled) base.OnClick(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Enter || keyData == Keys.Space || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; OnClick(EventArgs.Empty); }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Bitmap img = ImgUp;
            if (!Enabled) img = ImgDisabled ?? ImgUp;
            else if (pressed) img = ImgDown ?? ImgUp;
            else if (hover || Focused) img = ImgHover ?? ImgUp;
            if (img != null) e.Graphics.DrawImageUnscaled(img, 0, 0);
            else e.Graphics.Clear(Color.DimGray);
        }
    }

    sealed class LauncherForm : Form
    {
        const string LINK_REGISTER = "http://www.gamecity.ne.jp/member/steam/index.htm";
        const string LINK_SUPPORT = "http://www.gamecity.ne.jp/support/";
        const string LINK_SURVEY = "http://www.gamecity.ne.jp/member/steam/enquete.htm";
        const string LINK_MYGC = "https://my.gamecity.ne.jp/appmygc/MyGCLogin";
        const string LINK_GITHUB = "https://github.com/MiHengZ";

        // Japanese title: 三國志Ⅵ with パワーアップキット
        const string TITLE_JA = "三國志Ⅵ with パワーアップキット";
        const string TITLE_EN = "Romance of the Three Kingdoms VI with Power Up Kit";
        const string LANG_JA = "日本語"; // 日本語

        class ButtonDef
        {
            public string Res; public int Y; public int YEn = -1; public bool JapaneseOnly, EnglishOnly;
            public string English; public EventHandler Action;
            public ImageButton Control;
            public Bitmap[] Ja; public Bitmap[] En; public Bitmap[] JaBase;
        }

        readonly string baseDir;
        readonly string iniPath;
        readonly List<ButtonDef> buttons = new List<ButtonDef>();
        readonly ComboBox langBox;
        Lang lang;
        Process game;
        ButtonDef modsButton, rulesButton;

        public LauncherForm()
        {
            baseDir = AppDomain.CurrentDomain.BaseDirectory;
            iniPath = Path.Combine(baseDir, "San6WPK_EN_Launcher.ini");

            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(620, 400);
            BackColor = Color.FromArgb(23, 14, 11);
            KeyPreview = true;

            string koeiLauncher = Path.Combine(baseDir, "San6WPK_Launcher.exe");
            try { Icon = Icon.ExtractAssociatedIcon(koeiLauncher); } catch { }

            buttons.Add(new ButtonDef { Res = "GAME", Y = 34, English = "Start Game", Action = StartGame });
            // Japanese keeps the original launcher layout and buttons. English adds Mods, Scenario Editor, Portrait Editor and Save Files and replaces Koei's
            // registration, manual (Japanese only), survey and My GAMECITY links; its Support button links to the patch's GitHub page.
            modsButton = new ButtonDef { Res = "README", Y = 94, YEn = 92, EnglishOnly = true, English = "Mods", Action = OpenMods };
            buttons.Add(modsButton);
            rulesButton = new ButtonDef { Res = "README", Y = 128, YEn = 124, EnglishOnly = true, English = "Game Rules", Action = delegate { using (RulesForm f = new RulesForm(baseDir)) f.ShowDialog(this); UpdateModsButton(); ApplyLanguage(); } };
            buttons.Add(rulesButton);
            buttons.Add(new ButtonDef { Res = "README", Y = 162, YEn = 156, EnglishOnly = true, English = "Scenario Editor", Action = OpenEditor });
            buttons.Add(new ButtonDef { Res = "README", Y = 196, YEn = 188, EnglishOnly = true, English = "Portrait Editor", Action = delegate { using (PortraitsForm f = OpenPortraits()) if (f != null) f.ShowDialog(this); UpdateModsButton(); ApplyLanguage(); } });
            buttons.Add(new ButtonDef { Res = "README", Y = 230, YEn = 220, EnglishOnly = true, English = "Save Files", Action = delegate { using (SavesForm f = new SavesForm(baseDir, SaveStore.FindFolder())) { f.ShowMode(ReadIni(Factions51.Setting, "") == "1"); f.ShowDialog(this); } } });
            buttons.Add(new ButtonDef { Res = "README", Y = 94, YEn = 252, English = "Read Me First", Action = OpenReadme });
            buttons.Add(new ButtonDef { Res = "LINK", Y = 128, JapaneseOnly = true, English = "Online Registration", Action = delegate { OpenUrl(LINK_REGISTER); } });
            buttons.Add(new ButtonDef { Res = "MANUAL", Y = 162, JapaneseOnly = true, English = "Manual", Action = delegate { OpenFile("San6WPK.pdf"); } });
            buttons.Add(new ButtonDef { Res = "QUERY", Y = 196, YEn = 284, English = "GitHub", Action = delegate { OpenUrl(lang == Lang.English ? LINK_GITHUB : LINK_SUPPORT); } });
            buttons.Add(new ButtonDef { Res = "LINKEN", Y = 230, JapaneseOnly = true, English = "Survey", Action = delegate { OpenUrl(LINK_SURVEY); } });
            buttons.Add(new ButtonDef { Res = "LINKMG", Y = 264, JapaneseOnly = true, English = "My GAMECITY", Action = delegate { OpenUrl(LINK_MYGC); } });
            buttons.Add(new ButtonDef { Res = "EXIT", Y = 304, YEn = 324, English = "Exit", Action = delegate { Close(); } });

            using (ResourceSource src = new ResourceSource(koeiLauncher))
            {
                Bitmap bg = src.GetBitmap(200);
                if (bg != null) { BackgroundImage = bg; BackgroundImageLayout = ImageLayout.None; }

                foreach (ButtonDef b in buttons)
                {
                    b.Ja = new Bitmap[4];
                    string[] suffix = { "U", "F", "D", "X" };
                    for (int i = 0; i < 4; i++) b.Ja[i] = src.GetBitmap(b.Res + suffix[i]);
                    if (b.Ja[0] == null)
                    {
                        // Koei launcher not found: draw plain fallback buttons.
                        int h = b.Res == "GAME" ? 46 : 26;
                        for (int i = 0; i < 4; i++) b.Ja[i] = PlainButton(222, h, i);
                    }
                    for (int i = 0; i < 4; i++) if (b.Ja[i] == null) b.Ja[i] = b.Ja[0];
                    b.JaBase = b.Ja;
                    b.En = new Bitmap[4];
                    for (int i = 0; i < 4; i++) b.En[i] = RelabelButton(b.Ja[i], b.English, i == 3);

                    ImageButton c = new ImageButton();
                    c.Location = new Point(376, b.Y);
                    c.Size = b.Ja[0].Size;
                    c.Click += b.Action;
                    b.Control = c;
                    Controls.Add(c);
                }
            }

            langBox = new ComboBox();
            langBox.DropDownStyle = ComboBoxStyle.DropDownList;
            langBox.Items.Add(LANG_JA);
            langBox.Items.Add("English");
            langBox.Location = new Point(376, 6);
            langBox.Width = 222;
            langBox.TabIndex = 0;
            Controls.Add(langBox);
            for (int i = 0; i < buttons.Count; i++) buttons[i].Control.TabIndex = i + 1;

            lang = LoadLanguage();
            langBox.SelectedIndex = lang == Lang.English ? 1 : 0;
            langBox.SelectedIndexChanged += delegate
            {
                lang = langBox.SelectedIndex == 1 ? Lang.English : Lang.Japanese;
                WriteIni("Language", lang == Lang.English ? "en" : "ja");
                ApplyLanguage();
            };
            UpdateModsButton();
            ApplyLanguage();

            Shown += delegate { buttons[0].Control.Focus(); };
            Activated += delegate { UpdateModsButton(); ApplyLanguage(); };      // the editor can turn mods on

            ModEngine.NameOf = delegate(string table, int i)
            {
                string[] a = table == "Officer" ? EditorData.Officers : table == "City" ? EditorData.Cities : table == "Item" ? EditorData.Items : null;
                return a != null && i >= 0 && i < a.Length ? a[i] : null;
            };
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); }
            base.OnKeyDown(e);
        }

        void ApplyLanguage()
        {
            Text = lang == Lang.English ? TITLE_EN : TITLE_JA;
            bool en = lang == Lang.English;
            foreach (ButtonDef b in buttons)
            {
                Bitmap[] s = en ? b.En : b.Ja;
                b.Control.SetImages(s[0], s[1], s[2], s[3]);
                b.Control.Visible = en ? !b.JapaneseOnly : !b.EnglishOnly;
                b.Control.Top = en && b.YEn >= 0 ? b.YEn : b.Y;
            }
        }

        // ---------- images ----------

        // Erases the Japanese caption by blending each row between the left and
        // right edges of the button face, then draws the English caption.
        static Bitmap RelabelButton(Bitmap src, string text, bool disabled)
        {
            int w = src.Width, h = src.Height;
            Bitmap dst = new Bitmap(src);
            int left = h > 30 ? 9 : 6; // first column of the button face (inside the gold frame)
            int right = w - 1 - left;
            for (int y = 0; y < h; y++)
            {
                Color a = src.GetPixel(left, y), b = src.GetPixel(right, y);
                for (int x = left + 1; x < right; x++)
                {
                    float t = (float)(x - left) / (right - left);
                    dst.SetPixel(x, y, Color.FromArgb(
                        (int)Math.Round(a.R + (b.R - a.R) * t),
                        (int)Math.Round(a.G + (b.G - a.G) * t),
                        (int)Math.Round(a.B + (b.B - a.B) * t)));
                }
            }
            using (Graphics g = Graphics.FromImage(dst))
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float size = h > 30 ? 24f : 15f;
                Font font = MakeFont(size);
                // Shrink if a caption would not fit.
                while (g.MeasureString(text, font).Width > w - 2 * left - 8 && size > 8f)
                {
                    font.Dispose(); size -= 1f; font = MakeFont(size);
                }
                using (font)
                using (StringFormat sf = new StringFormat())
                using (SolidBrush br = new SolidBrush(disabled ? Color.FromArgb(90, 88, 84) : Color.FromArgb(32, 20, 10)))
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    RectangleF r = new RectangleF(0, h > 30 ? 0 : -1, w, h - (h > 30 ? 0 : 1));
                    g.DrawString(text, font, br, r, sf);
                }
            }
            return dst;
        }

        static Font MakeFont(float px)
        {
            string[] families = { "Times New Roman", "Georgia", "Segoe UI" };
            foreach (string f in families)
            {
                try
                {
                    Font font = new Font(f, px, FontStyle.Bold, GraphicsUnit.Pixel);
                    if (font.Name == f) return font;
                    font.Dispose();
                }
                catch { }
            }
            return new Font(FontFamily.GenericSerif, px, FontStyle.Bold, GraphicsUnit.Pixel);
        }

        static Bitmap PlainButton(int w, int h, int state)
        {
            Color top, bottom;
            switch (state)
            {
                case 1: top = Color.FromArgb(255, 220, 90); bottom = Color.FromArgb(240, 180, 20); break;
                case 2: top = Color.FromArgb(255, 180, 40); bottom = Color.FromArgb(250, 150, 0); break;
                case 3: top = Color.FromArgb(150, 148, 144); bottom = Color.FromArgb(120, 118, 114); break;
                default: top = Color.FromArgb(240, 238, 222); bottom = Color.FromArgb(224, 220, 175); break;
            }
            Bitmap bmp = new Bitmap(w, h);
            using (Graphics g = Graphics.FromImage(bmp))
            using (LinearGradientBrush br = new LinearGradientBrush(new Rectangle(0, 0, w, h), top, bottom, 90f))
            using (Pen pen = new Pen(Color.FromArgb(190, 130, 20), 2f))
            {
                g.FillRectangle(br, 0, 0, w, h);
                g.DrawRectangle(pen, 1, 1, w - 2, h - 2);
            }
            return bmp;
        }

        // ---------- settings ----------

        string ReadIni(string key, string def)
        {
            StringBuilder sb = new StringBuilder(16384);
            Native.GetPrivateProfileString("Launcher", key, def, sb, (uint)sb.Capacity, iniPath);
            return sb.ToString().Trim();
        }

        void WriteIni(string key, string value)
        {
            try { Native.WritePrivateProfileString("Launcher", key, value, iniPath); } catch { }
        }

        Lang LoadLanguage()
        {
            string v = ReadIni("Language", "").ToLowerInvariant();
            if (v == "ja" || v == "jp" || v == "japanese") return Lang.Japanese;
            if (v == "en" || v == "english") return Lang.English;
            return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ja" ? Lang.Japanese : Lang.English;
        }

        // ---------- actions ----------

        void StartGame(object sender, EventArgs e)
        {
            string exe = lang == Lang.English ? ReadIni("GameEN", "San6WPK_EN.exe") : ReadIni("GameJP", "San6WPK.exe");
            if (lang == Lang.English)
            {
                List<ModInfo> mods = EnabledMods(); Dictionary<string, int> rules = GameRules.Load(baseDir);
                bool wide = ReadIni(Factions51.Setting, "") == "1";
                if (mods.Count > 0 || wide || GameRules.Changed(rules) > 0)
                {
                    try
                    {
                        List<string> warnings = ModEngine.Build(baseDir, exe, mods, baseDir, rules, wide);
                        if (warnings.Count > 0 && MessageBox.Show(this, "Mod warnings:\n\n" + string.Join("\n", warnings.ToArray()) + "\n\nStart the game anyway?",
                            Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
                        exe = ModEngine.ModExe;
                    }
                    catch (Exception ex)
                    {
                        if (MessageBox.Show(this, "The mods could not be applied:\n\n" + ex.Message + "\n\nStart the game without mods and with the original rules?",
                            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                    }
                }
            }
            string path = Path.IsPathRooted(exe) ? exe : Path.Combine(baseDir, exe);
            if (!File.Exists(path))
            {
                Message(lang == Lang.English
                    ? "The game program was not found:\n" + path
                    : "ゲーム本体が見つかりません。\n" + path);
                return;
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(path);
                psi.WorkingDirectory = Path.GetDirectoryName(path);
                psi.UseShellExecute = false;
                game = Process.Start(psi);
            }
            catch (Exception ex)
            {
                Message(ex.Message);
                return;
            }
            // Stay alive (hidden) until the game closes, so Steam keeps counting play time.
            Hide();
            Thread t = new Thread(WaitForGame);
            t.IsBackground = true;
            t.Start();
        }

        void WaitForGame()
        {
            try { if (game != null) game.WaitForExit(); } catch { }
            try { BeginInvoke((MethodInvoker)delegate { Close(); }); } catch { }
        }

        // ---------- mods ----------

        static List<string> SplitList(string s)
        {
            List<string> l = new List<string>();
            foreach (string p in s.Split('|')) if (p.Trim().Length > 0) l.Add(p.Trim());
            return l;
        }

        List<ModInfo> EnabledMods()
        {
            List<string> en = SplitList(ReadIni("ModsEnabled", ""));
            List<ModInfo> all = ModEngine.FindMods(baseDir), outl = new List<ModInfo>();
            foreach (string name in OrderedFolders(all))
                if (en.Exists(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase)))
                    outl.Add(all.Find(m => string.Equals(m.Folder, name, StringComparison.OrdinalIgnoreCase)));
            return outl;
        }

        List<string> OrderedFolders(List<ModInfo> all)
        {
            List<string> order = new List<string>();
            foreach (string s in SplitList(ReadIni("ModOrder", "")))
                if (all.Exists(m => string.Equals(m.Folder, s, StringComparison.OrdinalIgnoreCase)) && !order.Contains(s)) order.Add(s);
            foreach (ModInfo m in all) if (!order.Exists(x => string.Equals(x, m.Folder, StringComparison.OrdinalIgnoreCase))) order.Add(m.Folder);
            return order;
        }

        void OpenMods(object sender, EventArgs e)
        {
            List<ModInfo> all = ModEngine.FindMods(baseDir);
            List<string> order = OrderedFolders(all);
            List<string> enabled = SplitList(ReadIni("ModsEnabled", ""));
            using (ModsForm f = new ModsForm(baseDir, all, order, enabled, ReadIni(Factions51.Setting, "") == "1"))
            {
                if (f.ShowDialog(this) == DialogResult.OK)
                {
                    // keep mods the scenario editor saved while this window was open
                    List<string> on = f.EnabledFolders, o = f.Order;
                    foreach (string s in SplitList(ReadIni("ModsEnabled", "")))
                        if (!f.Seen.Exists(x => string.Equals(x, s, StringComparison.OrdinalIgnoreCase)) && Directory.Exists(Path.Combine(Path.Combine(baseDir, "Mods"), s))) { on.Add(s); o.Add(s); }
                    WriteIni("ModOrder", string.Join("|", o.ToArray()));
                    WriteIni("ModsEnabled", string.Join("|", on.ToArray())); WriteIni(Factions51.Setting, f.Wide ? "1" : "0");
                }
            }
            UpdateModsButton();
            ApplyLanguage();
        }

        PortraitsForm OpenPortraits()
        {
            try { return new PortraitsForm(baseDir, TickMod); } catch (Exception ex) { Message(ex.Message); return null; }
        }

        /// Turns a mod on, after the others in the load order.
        void TickMod(string folder)
        {
            foreach (string key in new string[] { "ModOrder", "ModsEnabled" })
            {
                List<string> l = SplitList(ReadIni(key, "")); if (l.Exists(x => string.Equals(x, folder, StringComparison.OrdinalIgnoreCase))) continue;
                if (key == "ModOrder") l = OrderedFolders(ModEngine.FindMods(baseDir)).FindAll(x => !string.Equals(x, folder, StringComparison.OrdinalIgnoreCase));
                l.Add(folder); WriteIni(key, string.Join("|", l.ToArray()));
            }
        }

        Process editor;

        void OpenEditor(object sender, EventArgs e)
        {
            try
            {
                if (editor != null && !editor.HasExited) { Native.SetForegroundWindow(editor.MainWindowHandle); return; }
                string f = Path.Combine(baseDir, "San6WPK_ScenarioEditor.exe");
                if (!File.Exists(f)) { Message("San6WPK_ScenarioEditor.exe was not found in the game folder."); return; }
                ProcessStartInfo i = new ProcessStartInfo(f); i.WorkingDirectory = baseDir; i.UseShellExecute = false;
                editor = Process.Start(i);
            }
            catch (Exception ex) { Message(ex.Message); }
        }

        void UpdateModsButton()
        {
            int n = 0;
            try { n = EnabledMods().Count; } catch { }
            bool wide = ReadIni(Factions51.Setting, "") == "1"; string en = n > 0 ? "Mods (" + n + " on" + (wide ? ", 51)" : ")") : wide ? "Mods (51 factions)" : "Mods"; int c = 0;
            try { c = GameRules.Changed(GameRules.Load(baseDir)); } catch { }
            string rl = c > 0 ? "Game Rules (" + c + " changed)" : "Game Rules";
            for (int i = 0; i < 4; i++)
            {
                modsButton.En[i] = RelabelButton(modsButton.JaBase[i], en, i == 3);
                rulesButton.En[i] = RelabelButton(rulesButton.JaBase[i], rl, i == 3);
            }
        }

        void OpenReadme(object sender, EventArgs e)
        {
            if (lang == Lang.English)
            {
                string en = ReadIni("ReadmeEN", "README_EN.txt");
                if (File.Exists(Path.Combine(baseDir, en))) { OpenFile(en); return; }
            }
            OpenFile("Readme.txt");
        }

        void OpenFile(string name)
        {
            string path = Path.Combine(baseDir, name);
            if (!File.Exists(path))
            {
                Message(lang == Lang.English
                    ? "File not found:\n" + path
                    : "ファイルが見つかりません。\n" + path);
                return;
            }
            Shell(path);
        }

        void OpenUrl(string url) { Shell(url); }

        void Shell(string target)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(target);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex) { Message(ex.Message); }
        }

        void Message(string text)
        {
            MessageBox.Show(this, text, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    sealed class ModsForm : Form
    {
        readonly CheckedListBox list = new CheckedListBox();
        readonly TextBox details = new TextBox(), conflicts = new TextBox();
        public List<string> Order { get { List<string> l = new List<string>(); foreach (ModInfo m in list.Items) l.Add(m.Folder); return l; } }
        public List<string> EnabledFolders
        {
            get
            {
                List<string> l = new List<string>();
                for (int i = 0; i < list.Items.Count; i++) if (list.GetItemChecked(i)) l.Add(((ModInfo)list.Items[i]).Folder);
                return l;
            }
        }

        /// Every mod folder this window has shown, including deleted ones.
        public readonly List<string> Seen = new List<string>();
        readonly string gameDir; bool key, setting; readonly CheckBox wide = new CheckBox();
        /// Room for 51 factions.
        public bool Wide { get { return wide.Checked; } }

        void Tick(int i, bool on) { setting = true; list.SetItemChecked(i, on); setting = false; }

        public ModsForm(string gameDir, List<ModInfo> all, List<string> order, List<string> enabled, bool room)
        {
            this.gameDir = gameDir;
            Text = "Mods";
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
            ClientSize = new Size(640, 512);
            Font = new Font("Segoe UI", 9f);

            Label head = new Label();
            head.Text = "Mods apply to the English version. Ticked mods are applied in this order (later mods win).";
            head.SetBounds(12, 10, 616, 20);
            Controls.Add(head);

            list.SetBounds(12, 34, 300, 260);
            list.CheckOnClick = true;
            foreach (string f in order)
            {
                ModInfo m = all.Find(x => string.Equals(x.Folder, f, StringComparison.OrdinalIgnoreCase));
                if (m == null) continue;
                int i = list.Items.Add(m); Seen.Add(m.Folder);
                if (m.Errors.Count == 0 && enabled.Exists(x => string.Equals(x, f, StringComparison.OrdinalIgnoreCase))) list.SetItemChecked(i, true);
            }
            list.SelectedIndexChanged += delegate { ShowDetails(); };
            list.KeyDown += delegate { key = true; }; list.KeyUp += delegate { key = false; };
            list.ItemCheck += delegate(object s, ItemCheckEventArgs e)
            {
                // a click on the name only selects the mod; a click on the box (or the space bar) ticks it
                if (!setting && !key && list.PointToClient(Control.MousePosition).X > 18) { e.NewValue = e.CurrentValue; return; }
                ModInfo m = (ModInfo)list.Items[e.Index];
                if (e.NewValue == CheckState.Checked && m.Errors.Count > 0)
                {
                    e.NewValue = CheckState.Unchecked;
                    MessageBox.Show(this, m.Name + " cannot be used:\n\n" + string.Join("\n", m.Errors.ToArray()), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                BeginInvoke((MethodInvoker)UpdateConflicts);
            };
            Controls.Add(list);

            details.SetBounds(324, 34, 304, 260);
            details.Multiline = true; details.ReadOnly = true; details.ScrollBars = ScrollBars.Vertical;
            details.BackColor = SystemColors.Window;
            Controls.Add(details);

            Button up = MakeButton("Move Up", 12, 300, 76), down = MakeButton("Move Down", 92, 300, 84),
                   import = MakeButton("Import...", 324, 300, 76), export = MakeButton("Export...", 404, 300, 76), delete = MakeButton("Delete", 484, 300, 68),
                   folder = MakeButton("Folder", 560, 300, 68);
            import.Click += delegate { ImportMods(); };
            export.Click += delegate { if (Current != null) ModPackage.ExportWithDialog(this, Current); };
            delete.Click += delegate { DeleteMod(); };
            up.Click += delegate { MoveItem(-1); };
            down.Click += delegate { MoveItem(1); };
            folder.Click += delegate
            {
                string dir = Path.Combine(gameDir, "Mods");
                try { Directory.CreateDirectory(dir); Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true }); } catch (Exception ex) { MessageBox.Show(this, ex.Message); }
            };

            Label cl = new Label(); cl.Text = "Conflicts between ticked mods:"; cl.SetBounds(12, 334, 400, 18); Controls.Add(cl);
            conflicts.SetBounds(12, 354, 616, 46);
            conflicts.Multiline = true; conflicts.ReadOnly = true; conflicts.ScrollBars = ScrollBars.Vertical;
            Controls.Add(conflicts);

            Button ok = MakeButton("OK", 452, 476, 84), cancel = MakeButton("Cancel", 544, 476, 84);
            ok.DialogResult = DialogResult.OK; cancel.DialogResult = DialogResult.Cancel;
            AcceptButton = ok; CancelButton = cancel;

            wide.Text = "51 factions: room for a ruler in every city, and for more uprisings"; wide.SetBounds(14, 408, 600, 22); wide.Checked = room; Controls.Add(wide);
            Label wl = new Label(); wl.Text = "Needed for scenarios marked [51]. Games played with it have their own save files, which Steam Cloud does not sync."; wl.ForeColor = SystemColors.GrayText; wl.SetBounds(31, 430, 597, 34); Controls.Add(wl);
            wide.CheckedChanged += delegate { UpdateConflicts(); };
            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (DialogResult != DialogResult.OK || wide.Checked) return; List<string> n = Unroomed(); if (n.Count == 0) return;
                DialogResult r = MessageBox.Show(this, string.Join("\n", n.ToArray()) + "\n\nneeds the setting \"51 factions\". Turn it on?", Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (r == DialogResult.Cancel) e.Cancel = true; else if (r == DialogResult.Yes) wide.Checked = true;
            };

            if (list.Items.Count > 0) list.SelectedIndex = 0;
            ShowDetails();
            UpdateConflicts();
        }

        Button MakeButton(string text, int x, int y, int w)
        {
            Button b = new Button(); b.Text = text; b.SetBounds(x, y, w, 26); Controls.Add(b); return b;
        }

        ModInfo Current { get { return list.SelectedItem as ModInfo; } }

        void ImportMods()
        {
            foreach (string folder in ModPackage.ImportWithDialog(this, gameDir)) AddMod(folder);
        }

        public void AddMod(string folder)
        {
            ModInfo m = ModEngine.ReadMod(Path.Combine(Path.Combine(gameDir, "Mods"), folder));
            int i = -1; for (int k = 0; k < list.Items.Count; k++) if (string.Equals(((ModInfo)list.Items[k]).Folder, folder, StringComparison.OrdinalIgnoreCase)) i = k;
            if (i < 0) { i = list.Items.Add(m); Seen.Add(folder); } else list.Items[i] = m;
            Tick(i, true); list.SelectedIndex = i; ShowDetails(); UpdateConflicts();
        }

        void DeleteMod()
        {
            ModInfo m = Current; if (m == null) return;
            if (MessageBox.Show(this, "Delete \"" + m.Name + "\"?\n\nIts folder goes to the Recycle Bin.", Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            try { ModPackage.Recycle(m.Dir); } catch (Exception ex) { MessageBox.Show(this, "It could not be deleted:\n\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            if (Directory.Exists(m.Dir)) return;
            int i = list.SelectedIndex; list.Items.RemoveAt(i);
            if (list.Items.Count > 0) list.SelectedIndex = Math.Min(i, list.Items.Count - 1);
            ShowDetails(); UpdateConflicts();
        }

        void MoveItem(int d)
        {
            int i = list.SelectedIndex, j = i + d;
            if (i < 0 || j < 0 || j >= list.Items.Count) return;
            object item = list.Items[i]; bool c = list.GetItemChecked(i);
            list.Items.RemoveAt(i); list.Items.Insert(j, item); Tick(j, c);
            list.SelectedIndex = j;
            UpdateConflicts();
        }

        void ShowDetails()
        {
            ModInfo m = list.SelectedItem as ModInfo;
            if (m == null) { details.Text = "No mods yet.\r\n\r\nCreate one with the Scenario Editor, or use Import to add one from another player."; return; }
            StringBuilder sb = new StringBuilder();
            sb.Append(m.Name).Append("\r\n");
            if (m.Version.Length > 0) sb.Append("Version ").Append(m.Version).Append("\r\n");
            if (m.Author.Length > 0) sb.Append("By ").Append(m.Author).Append("\r\n");
            sb.Append("Folder: Mods\\").Append(m.Folder).Append("\r\n\r\n");
            if (m.Description.Length > 0) sb.Append(m.Description.Replace("\n", "\r\n")).Append("\r\n\r\n");
            sb.Append(ModEngine.Summary(m));
            if (m.Errors.Count > 0) sb.Append("\r\nProblems:\r\n").Append(string.Join("\r\n", m.Errors.ToArray()));
            details.Text = sb.ToString();
        }

        /// Ticked mods with a scenario that needs 51 factions.
        List<string> Unroomed() { List<string> l = new List<string>(); for (int i = 0; i < list.Items.Count; i++) if (list.GetItemChecked(i) && ((ModInfo)list.Items[i]).NeedsWide) l.Add(((ModInfo)list.Items[i]).Name); return l; }

        void UpdateConflicts()
        {
            List<ModInfo> on = new List<ModInfo>();
            for (int i = 0; i < list.Items.Count; i++) if (list.GetItemChecked(i)) on.Add((ModInfo)list.Items[i]);
            List<string> c = ModEngine.FindConflicts(on);
            if (!wide.Checked) foreach (string s in Unroomed()) c.Insert(0, s + " needs \"51 factions\" (below).");
            conflicts.Text = c.Count == 0 ? "None. Only mods that change the same original scenario or the same portrait can conflict; added scenarios are separate from each other." : string.Join("\r\n", c.ToArray());
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            // Steam passes the original command (%command%) as arguments; they are ignored.
            bool created;
            using (Mutex m = new Mutex(true, "San6WPK_EN_Launcher_SingleInstance", out created))
            {
                if (!created) return;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new LauncherForm());
            }
        }
    }
}
