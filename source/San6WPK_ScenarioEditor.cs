// San6WPK_ScenarioEditor.cs
// Scenario editor for the RTK VI PUK English patch. Creates added scenarios (mod format v1.1, NEW_*.txt).
// The map picture and the portraits are read from the player's own game files at run time; nothing of Koei's is shipped.
//
// Build (done by build_launcher.bat):
//   csc /target:winexe /out:San6WPK_ScenarioEditor.exe San6WPK_ScenarioEditor.cs San6WPK_EditorModel.cs
//       San6WPK_EditorData.cs San6WPK_ModEngine.cs San6WPK_ModPackage.cs

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace San6Launcher
{
    // ------------------------------------------------------------------ pictures from the game files
    static class GameArt
    {
        public static string Dir;
        static string Find(string name)
        {
            foreach (string f in Directory.GetFiles(Dir)) if (string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase)) return f;
            return null;
        }

        public static Bitmap Map()
        {
            try
            {
                string f = Find("MAINSPR.EN") ?? Find("mainspr.S6");
                if (f == null) return null;
                using (MemoryStream ms = new MemoryStream(File.ReadAllBytes(f)))
                using (Bitmap b = new Bitmap(ms)) return new Bitmap(b);
            }
            catch { return null; }
        }

        /// The portrait as the ticked mods show it. null when there is none.
        public static Bitmap Portrait(int n)
        {
            try { if (!Portraits.Ready) Portraits.Load(Dir); return Portraits.Current(n); } catch { return null; }
        }

        /// Lets the player choose a portrait. Returns the old number when the window is cancelled.
        public static int Choose(IWin32Window owner, int n)
        {
            try { Portraits.Load(Dir); using (PortraitChooser d = new PortraitChooser(n)) return d.ShowDialog(owner) == DialogResult.OK ? d.Number : n; }
            catch (Exception ex) { Ui.Warn(owner, ex.Message); return n; }
        }

        static readonly int[] colors = {
            0x2F6FDE, 0x2EA043, 0xD93025, 0xE8B800, 0x8E44AD, 0xE67E22, 0x16A5A5, 0xD6589F, 0x7A8B2A, 0x795548, 0x5DADE2, 0xA3D977,
            0xFF8A80, 0xB39DDB, 0x00695C, 0x9E1F4F, 0x3F51B5, 0xC0A060, 0x607D8B, 0xF06292, 0x4E342E, 0xBFA98A, 0xA68F6E, 0x8D7B5E, 0xC9B79C, 0x9A8866, 0xB5A27F };
        public static Color FactionColor(int f) { return f < 0 ? Color.FromArgb(235, 235, 235) : f >= Factions51.Stock ? Color.FromArgb(255, Factions51.Flags[f - Factions51.Stock].A) : Color.FromArgb(unchecked((int)0xFF000000) | colors[f]); }
        /// A square in the colour of the faction. The additional ones look like their flags in the game, some have two colours.
        public static void Fill(Graphics g, int f, RectangleF r)
        {
            using (SolidBrush b = new SolidBrush(FactionColor(f))) g.FillRectangle(b, r); if (f < Factions51.Stock) return;
            Factions51.Flag x = Factions51.Flags[f - Factions51.Stock]; if (x.Kind == ' ') return;
            RectangleF q = x.Kind == 'h' ? new RectangleF(r.X, r.Y + r.Height / 2, r.Width, r.Height / 2) : x.Kind == 'f' ? new RectangleF(r.X + r.Width / 2, r.Y, r.Width / 2, r.Height) : new RectangleF(r.X, r.Y + r.Height / 3, r.Width, r.Height / 3);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(255, x.B))) g.FillRectangle(b, q);
        }
        public static Bitmap Swatch(int f)
        {
            Bitmap b = new Bitmap(16, 16);
            using (Graphics g = Graphics.FromImage(b))
            { Fill(g, f, new RectangleF(2, 2, 12, 12)); g.DrawRectangle(Pens.DimGray, 2, 2, 11, 11); }
            return b;
        }
    }

    // ------------------------------------------------------------------ small helpers
    sealed class Choice
    {
        public readonly int Value; public readonly string Text;
        public Choice(int v, string t) { Value = v; Text = t; }
        public override string ToString() { return Text; }
    }

    static class Ui
    {
        public static Label Label(Control p, string text, int x, int y, int w)
        {
            Label l = new Label(); l.Text = text; l.SetBounds(x, y + 3, w, 18); l.AutoEllipsis = true; p.Controls.Add(l); return l;
        }
        public static Button Button(Control p, string text, int x, int y, int w, EventHandler click)
        {
            Button b = new Button(); b.Text = text; b.SetBounds(x, y, w, 26); b.UseVisualStyleBackColor = true;
            if (click != null) b.Click += click;
            p.Controls.Add(b); return b;
        }
        public static NumericUpDown Number(Control p, int x, int y, int w, int min, int max)
        {
            NumericUpDown n = new NumericUpDown(); n.Minimum = min; n.Maximum = max; n.SetBounds(x, y, w, 23); p.Controls.Add(n); return n;
        }
        public static ComboBox Combo(Control p, int x, int y, int w)
        {
            ComboBox c = new ComboBox(); c.DropDownStyle = ComboBoxStyle.DropDownList; c.SetBounds(x, y, w, 23); c.MaxDropDownItems = 20; p.Controls.Add(c); return c;
        }
        public static void Fill(ComboBox c, IEnumerable<Choice> items, int value)
        {
            c.BeginUpdate(); c.Items.Clear();
            int sel = -1;
            foreach (Choice i in items) { int k = c.Items.Add(i); if (i.Value == value) sel = k; }
            c.SelectedIndex = sel; c.EndUpdate();
        }
        public static IEnumerable<Choice> Names(string[] a, string none)
        {
            if (none != null) yield return new Choice(-1, none);
            for (int i = 0; i < a.Length; i++) yield return new Choice(i, a[i]);
        }
        public static int Value(ComboBox c) { Choice x = c.SelectedItem as Choice; return x == null ? -1 : x.Value; }
        public static void Set(NumericUpDown n, int v) { n.Value = Math.Max(n.Minimum, Math.Min(n.Maximum, v)); }
        public static ListView List(Control p, bool multi, params object[] cols)
        {
            ListView l = new ListView(); l.View = View.Details; l.FullRowSelect = true; l.HideSelection = false; l.MultiSelect = multi;
            for (int i = 0; i + 1 < cols.Length; i += 2)
                l.Columns.Add((string)cols[i], (int)cols[i + 1], i == 0 ? HorizontalAlignment.Left : (int)cols[i + 1] <= 50 || (string)cols[i] == "Officers" || (string)cols[i] == "Gold" || (string)cols[i] == "Food" ? HorizontalAlignment.Right : HorizontalAlignment.Left);
            p.Controls.Add(l); return l;
        }
        public static bool Ask(IWin32Window o, string s) { return MessageBox.Show(o, s, "Scenario Editor", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK; }
        public static void Say(IWin32Window o, string s) { MessageBox.Show(o, s, "Scenario Editor", MessageBoxButtons.OK, MessageBoxIcon.Information); }
        public static void Warn(IWin32Window o, string s) { MessageBox.Show(o, s, "Scenario Editor", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    class DialogBase : Form
    {
        protected readonly Button ok = new Button(), cancel = new Button();
        protected DialogBase(string title, int w, int h)
        {
            Text = title; Font = new Font("Segoe UI", 9f); ClientSize = new Size(w, h);
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ok.Text = "OK"; ok.SetBounds(w - 184, h - 36, 84, 26); cancel.Text = "Cancel"; cancel.SetBounds(w - 94, h - 36, 84, 26);
            ok.Click += delegate { string e = Accept(); if (e != null) { Ui.Warn(this, e); return; } DialogResult = DialogResult.OK; };
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(ok); Controls.Add(cancel); AcceptButton = ok; CancelButton = cancel;
        }
        protected virtual string Accept() { return null; }
    }

    // ------------------------------------------------------------------ dialogs
    sealed class NewDialog : DialogBase
    {
        readonly ComboBox basis; readonly TextBox title; readonly List<object[]> own = new List<object[]>(); string suggested = "My Scenario";
        public string ScenarioTitle { get { return title.Text.Trim(); } }
        public EditorScenario Create(string gameDir)
        {
            int v = Ui.Value(basis); if (v < 1000) return EditorScenario.New(gameDir, v, ScenarioTitle);
            EditorScenario s = EditorScenario.Open(gameDir, (ModInfo)own[v - 1000][0], (NewScenario)own[v - 1000][1]);
            s.Original = false; s.Title = ScenarioTitle; s.ModFolder = s.FileName = null; s.ModName = ""; s.Version = "1.0"; s.Normalize(); return s;
        }
        public NewDialog(string gameDir) : base("New Scenario", 460, 170)
        {
            Ui.Label(this, "Start from", 14, 14, 90); basis = Ui.Combo(this, 110, 14, 336);
            List<Choice> l = new List<Choice>();
            for (int i = 0; i < 10; i++)
                l.Add(new Choice(ModEngine.CampaignFiles[i], (i + 1) + "  " + EditorData.Scenarios[i]));
            foreach (ModInfo m in ModEngine.FindMods(gameDir)) if (m.Errors.Count == 0) foreach (NewScenario s in EditorScenario.Editable(m)) { l.Add(new Choice(1000 + own.Count, EditorScenario.IsOriginal(m, s) ? s.Title + " as changed by " + m.Name : "Your scenario: " + s.Title)); own.Add(new object[] { m, s }); }
            Ui.Fill(basis, l, 1);
            Ui.Label(this, "Title", 14, 48, 90); title = new TextBox(); title.MaxLength = ModEngine.MaxTitle; title.SetBounds(110, 48, 336, 23); Controls.Add(title);
            Label n = Ui.Label(this, "The new scenario begins as a copy of this one and also uses its historical events (you can turn them off). The one you start from is not changed.", 14, 80, 432); n.Height = 36;
            basis.SelectedIndexChanged += delegate
            {
                int v = Ui.Value(basis); bool keep = title.Text != suggested; string t = v < 1000 ? "My Scenario" : ((NewScenario)own[v - 1000][1]).Title;
                suggested = v < 1000 ? t : (t.Length > ModEngine.MaxTitle - 2 ? t.Substring(0, ModEngine.MaxTitle - 2) : t) + " 2"; if (!keep) title.Text = suggested;
            };
            title.Text = suggested; title.SelectAll(); ActiveControl = title;
        }
        protected override string Accept() { return ModEngine.CheckTitle(ScenarioTitle); }
    }

    sealed class OpenDialog : DialogBase
    {
        readonly ListView list; public ModInfo Mod; public NewScenario Scenario; public int Original;      // Original = file number of an unchanged original scenario
        public OpenDialog(List<ModInfo> mods, string caption, bool originals) : base(caption, 560, 440)
        {
            list = Ui.List(this, false, "Title", 235, "Mod", 140, "Based on", 138); list.SetBounds(12, 12, 536, 356); list.ShowGroups = true;
            ListViewGroup own = new ListViewGroup("Your scenarios"), changed = new ListViewGroup("Original scenarios changed by a mod"), stock = new ListViewGroup("Original scenarios");
            list.Groups.AddRange(new ListViewGroup[] { own, changed, stock });
            foreach (ModInfo m in mods) foreach (NewScenario s in EditorScenario.Editable(m))
                {
                    int k = Array.IndexOf(ModEngine.CampaignFiles, s.Base); bool o = EditorScenario.IsOriginal(m, s);
                    ListViewItem i = new ListViewItem(new string[] { (o ? (k + 1) + "  " + s.Title : s.Title) + (ModEngine.NeedsWide(s.Changes) ? "  [51]" : ""), m.Name, k < 0 ? "?" : o ? "" : EditorData.Scenarios[k] }, o ? changed : own);
                    i.Tag = new object[] { m, s }; if (m.Errors.Count > 0) i.ForeColor = Color.Firebrick; list.Items.Add(i);
                }
            if (originals) for (int k = 0; k < 10; k++) { ListViewItem i = new ListViewItem(new string[] { (k + 1) + "  " + EditorData.Scenarios[k], "", "" }, stock); i.Tag = ModEngine.CampaignFiles[k]; list.Items.Add(i); }
            if (list.Items.Count > 0) list.Items[0].Selected = true;
            Label n = Ui.Label(this, originals ? "Changes to an original scenario are saved as a mod. The game's own files stay as they are." : "", 12, 374, 536); n.ForeColor = SystemColors.GrayText;
            list.DoubleClick += delegate { ok.PerformClick(); };
        }
        protected override string Accept()
        {
            if (list.SelectedItems.Count == 0) return "Select a scenario first.";
            if (list.SelectedItems[0].Tag is int) { Original = (int)list.SelectedItems[0].Tag; return null; }
            object[] t = (object[])list.SelectedItems[0].Tag; Mod = (ModInfo)t[0]; Scenario = (NewScenario)t[1];
            return Mod.Errors.Count > 0 ? "This mod has errors and cannot be opened:\n\n" + string.Join("\n", Mod.Errors.ToArray()) : null;
        }
    }

    /// Name, author and description of the mod a scenario is stored in. Shown at the first save, and later by "Details...".
    sealed class SaveDialog : DialogBase
    {
        readonly TextBox name = new TextBox(), author = new TextBox(), desc = new TextBox(); readonly CheckBox enable = new CheckBox();
        readonly EditorScenario s; readonly bool first; public bool Enable { get { return first && enable.Checked; } }
        public SaveDialog(EditorScenario s) : base(s.ModFolder == null ? "Save Scenario" : "Details", 460, 230)
        {
            this.s = s; first = s.ModFolder == null;
            Ui.Label(this, "Name", 14, 14, 90); name.SetBounds(110, 14, 336, 23); name.Text = s.ModName.Length > 0 ? s.ModName : s.Original ? s.Title + " (changed)" : s.Title;
            Ui.Label(this, "Author", 14, 44, 90); author.SetBounds(110, 44, 336, 23); author.Text = s.Author;
            Ui.Label(this, "Description", 14, 74, 90); desc.SetBounds(110, 74, 336, 66); desc.Multiline = true; desc.AcceptsReturn = true; desc.Text = s.Description.Replace("\r", "").Replace("\n", "\r\n");
            enable.Text = s.Original ? "Turn these changes on in the launcher" : "Turn this scenario on in the launcher"; enable.Checked = true; enable.SetBounds(110, 148, 330, 22); enable.Visible = first;
            Controls.AddRange(new Control[] { name, author, desc, enable }); name.TabIndex = 0; ActiveControl = name;
        }
        protected override string Accept()
        {
            string n = name.Text.Trim(); if (n.Length == 0) return "Enter a name.";
            if (first)
            {
                string folder = EditorScenario.SafeName(n), root = Path.Combine(s.GameDir, "Mods");
                if (ModEngine.FindMods(s.GameDir).Exists(m => string.Equals(m.Name, n, StringComparison.OrdinalIgnoreCase))) return "You already have a mod called \"" + n + "\". Choose another name.\n\nTo change that one, use Open instead.";
                string f = folder; for (int i = 2; Directory.Exists(Path.Combine(root, f)); i++) f = folder + i;
                s.ModFolder = f; s.FileName = s.Original ? string.Format("SNDATA{0:D2}.txt", s.BaseFile) : "NEW_" + EditorScenario.SafeName(s.Title) + ".txt";
            }
            s.ModName = n; s.Author = author.Text.Trim(); s.Description = desc.Text.Trim().Replace("\r", ""); s.Dirty = true;
            return null;
        }
    }

    sealed class OfficerPicker : DialogBase
    {
        readonly EditorScenario s; readonly TextBox find = new TextBox(); readonly ComboBox filter; readonly ListView list; readonly Predicate<int> allowed;
        public readonly List<int> Picked = new List<int>();
        public OfficerPicker(EditorScenario s, string title, bool multi, Predicate<int> allowed) : base(title, 620, 480)
        {
            this.s = s; this.allowed = allowed;
            Ui.Label(this, "Search", 12, 12, 50); find.SetBounds(64, 12, 200, 23); Controls.Add(find);
            filter = Ui.Combo(this, 276, 12, 200);
            Ui.Fill(filter, new Choice[] { new Choice(-1, "All officers"), new Choice(EditorScenario.Serving, "Serving"), new Choice(EditorScenario.Free, "Free"),
                new Choice(EditorScenario.Undiscovered, "Undiscovered"), new Choice(EditorScenario.NotYet, "Not yet appeared"), new Choice(EditorScenario.Dead, "Dead") }, -1);
            list = Ui.List(this, multi, "Name", 130, "LDR", 42, "STR", 42, "INT", 42, "POL", 42, "CHR", 42, "Status", 110, "Faction", 120); list.SetBounds(12, 44, 596, 390);
            find.TextChanged += delegate { Reload(); }; filter.SelectedIndexChanged += delegate { Reload(); };
            list.DoubleClick += delegate { ok.PerformClick(); };
            if (multi) Ui.Label(this, "Hold Ctrl or Shift to select several.", 12, 446, 300);
            ActiveControl = find; Reload();
        }
        void Reload()
        {
            list.BeginUpdate(); list.Items.Clear();
            string q = find.Text.Trim().ToLowerInvariant(); int st = Ui.Value(filter);
            List<ListViewItem> l = new List<ListViewItem>();
            for (int o = 0; o < EditorScenario.NamedOfficers; o++)
            {
                if (!allowed(o) || st >= 0 && s.Status(o) != st) continue;
                string n = EditorScenario.OfficerName(o); if (q.Length > 0 && n.ToLowerInvariant().IndexOf(q) < 0) continue;
                ListViewItem i = new ListViewItem(new string[] { n, s.Off(o, "LDR").ToString(), s.Off(o, "STR").ToString(), s.Off(o, "INT").ToString(), s.Off(o, "POL").ToString(),
                    s.Off(o, "CHR").ToString(), EditorData.Status[s.Status(o)], s.FactionName(s.ForceOf(o)) });
                i.Tag = o; l.Add(i);
            }
            l.Sort((a, b) => string.CompareOrdinal(a.Text, b.Text));
            list.Items.AddRange(l.ToArray()); list.EndUpdate();
        }
        protected override string Accept()
        {
            Picked.Clear(); foreach (ListViewItem i in list.SelectedItems) Picked.Add((int)i.Tag);
            return Picked.Count == 0 ? "Select an officer first." : null;
        }
    }

    sealed class OfficerDialog : DialogBase
    {
        readonly EditorScenario s; readonly int o; readonly PictureBox pic = new PictureBox();
        readonly NumericUpDown face, born, debut, loy, svc; readonly ComboBox status, city, rank, dream, growth, health, devoted, disliked, dcity, dlord;
        readonly Label where; readonly CheckedListBox abil = new CheckedListBox(), duel = new CheckedListBox();
        static readonly string[] stats = { "LDR", "STR", "INT", "POL", "CHR" }, statText = { "Leadership", "Strength", "Intelligence", "Politics", "Charisma" };
        static readonly string[] minds = { "Duty", "Ambition", "Composure", "Bravery", "Hawkishness", "Lifespan", "Compat." };
        static readonly int[] mindMax = { 15, 15, 7, 7, 7, 7, 149 };
        readonly NumericUpDown[] stat = new NumericUpDown[5], mind = new NumericUpDown[7];

        public OfficerDialog(EditorScenario s, int o) : base(EditorScenario.OfficerName(o), 720, 540)
        {
            this.s = s; this.o = o;
            pic.SetBounds(14, 14, 96, 120); pic.BorderStyle = BorderStyle.FixedSingle; Controls.Add(pic);
            face = Ui.Number(this, 64, 138, 48, 0, Portraits.Last); EventHandler choose = delegate { face.Value = GameArt.Choose(this, (int)face.Value); };
            Ui.Button(this, "Pick...", 13, 137, 50, choose); pic.Click += choose; pic.Cursor = Cursors.Hand;
            face.ValueChanged += delegate { pic.Image = GameArt.Portrait((int)face.Value); }; Ui.Set(face, s.Off(o, "Portrait")); pic.Image = GameArt.Portrait((int)face.Value);

            GroupBox g = Group("Abilities (full potential)", 124, 8, 180, 168);
            for (int i = 0; i < 5; i++) { Ui.Label(g, statText[i], 10, 22 + 27 * i, 90); stat[i] = Ui.Number(g, 104, 22 + 27 * i, 62, 1, 110); Ui.Set(stat[i], s.Off(o, stats[i])); }

            g = Group("Situation", 316, 8, 392, 168);
            Ui.Label(g, "Status", 10, 22, 70); status = Ui.Combo(g, 84, 22, 130); Ui.Fill(status, Ui.Names(EditorData.Status, null), s.Status(o));
            Ui.Label(g, "City", 10, 50, 70); city = Ui.Combo(g, 84, 50, 130); Ui.Fill(city, Ui.Names(EditorData.Cities, null), s.CityOf(o));
            where = Ui.Label(g, "", 222, 50, 164);
            Ui.Label(g, "Rank", 10, 78, 70); rank = Ui.Combo(g, 84, 78, 230); Ui.Fill(rank, RankNames(), s.Off(o, "Rank"));
            Ui.Label(g, "Loyalty", 10, 106, 70); loy = Ui.Number(g, 84, 106, 62, 0, 100); Ui.Set(loy, s.Off(o, "LOY"));
            Ui.Label(g, "Serving since", 160, 106, 84); svc = Ui.Number(g, 246, 106, 68, 0, 400); Ui.Set(svc, s.Off(o, "Svc since"));
            Label note = Ui.Label(g, "A serving officer joins the faction that owns the city.", 10, 136, 372); note.ForeColor = SystemColors.GrayText;
            status.SelectedIndexChanged += delegate { Sync(); }; city.SelectedIndexChanged += delegate { Sync(); };

            g = Group("Life", 14, 184, 290, 140);
            Ui.Label(g, "Born", 10, 22, 80); born = Ui.Number(g, 94, 22, 68, 100, 300); Ui.Set(born, s.Off(o, "Born"));
            Ui.Label(g, "Appears in", 10, 50, 80); debut = Ui.Number(g, 94, 50, 68, 100, 400); Ui.Set(debut, s.Off(o, "Debut"));
            Ui.Label(g, "Appears at", 10, 78, 80); dcity = Ui.Combo(g, 94, 78, 180); Ui.Fill(dcity, Ui.Names(EditorData.Cities, "-"), s.Off(o, "Debut City"));
            Ui.Label(g, "Joins", 10, 106, 80); dlord = Ui.Combo(g, 94, 106, 180); Ui.Fill(dlord, OfficerNames(), s.Off(o, "Debut Lord"));

            g = Group("Character", 316, 184, 392, 140);
            for (int i = 0; i < 7; i++)
            {
                int x = 10 + 128 * (i / 4), y = 22 + 28 * (i % 4);
                Ui.Label(g, minds[i] == "Hawkishness" ? "Hawkish" : minds[i], x, y, 74); mind[i] = Ui.Number(g, x + 74, y, 44, 0, mindMax[i]); Ui.Set(mind[i], s.Off(o, minds[i]));
            }
            Ui.Label(g, "Dream", 266, 14, 50); dream = Ui.Combo(g, 266, 36, 116); Ui.Fill(dream, Ui.Names(EditorData.Dreams, null), s.Off(o, "Dream"));
            Ui.Label(g, "Growth", 266, 62, 50); growth = Ui.Combo(g, 266, 84, 116); Ui.Fill(growth, Ui.Names(EditorData.Growth, null), s.Off(o, "Growth"));
            Ui.Label(g, "Health", 138, 106, 44); health = Ui.Combo(g, 182, 106, 78); Ui.Fill(health, Ui.Names(EditorData.Health, null), s.Off(o, "Health"));

            g = Group("Skills", 14, 332, 150, 160); Fill(g, abil, EditorData.Abilities, s.Off(o, "Abilities"), 0);
            g = Group("Duel tactics", 172, 332, 276, 160); Fill(g, duel, EditorData.DuelTactics, s.Off(o, "Duel Tactics"), 126);
            g = Group("Relations", 456, 332, 252, 160);
            Ui.Label(g, "Devoted to", 10, 22, 220); devoted = Ui.Combo(g, 10, 42, 232); Ui.Fill(devoted, OfficerNames(), s.Off(o, "Devoted to"));
            Ui.Label(g, "Dislikes", 10, 72, 220); disliked = Ui.Combo(g, 10, 92, 232); Ui.Fill(disliked, OfficerNames(), s.Off(o, "Disliked"));
            if (s.IsRuler(o)) { status.Enabled = false; rank.Enabled = false; loy.Enabled = false; note.Text = "Rulers move by changing the capital of their faction."; city.Enabled = false; }
            Sync();
        }

        GroupBox Group(string t, int x, int y, int w, int h) { GroupBox g = new GroupBox(); g.Text = t; g.SetBounds(x, y, w, h); Controls.Add(g); return g; }
        static void Fill(GroupBox g, CheckedListBox l, string[] names, int mask, int col)
        {
            l.SetBounds(8, 20, g.Width - 16, g.Height - 28); l.CheckOnClick = true; l.BorderStyle = BorderStyle.None; l.BackColor = SystemColors.Control;
            if (col > 0) { l.MultiColumn = true; l.ColumnWidth = col; }
            for (int i = 0; i < names.Length; i++) l.Items.Add(names[i], (mask >> i & 1) != 0);
            g.Controls.Add(l);
        }
        static int Mask(CheckedListBox l) { int m = 0; foreach (int i in l.CheckedIndices) m |= 1 << i; return m; }
        public static List<Choice> OfficerNames()
        {
            List<Choice> l = new List<Choice>();
            for (int i = 0; i < EditorScenario.NamedOfficers; i++) l.Add(new Choice(i, EditorData.Officers[i]));
            l.Sort((a, b) => string.CompareOrdinal(a.Text, b.Text)); l.Insert(0, new Choice(-1, "-")); return l;
        }
        static List<Choice> RankNames()
        {
            List<Choice> l = new List<Choice>(); l.Add(new Choice(-1, "-"));
            for (int i = 0; i < EditorData.Ranks.Length; i++) l.Add(new Choice(i, EditorData.Ranks[i] + (i >= 48 ? " (" + (i - (i < 52 ? 47 : 51)) + ")" : "")));
            return l;
        }
        void Sync()
        {
            int st = Ui.Value(status), c = Ui.Value(city), f = s.Owner(c); bool serve = st == EditorScenario.Serving;
            where.Text = serve ? (f >= 0 ? "serves " + s.FactionName(f) : "city has no owner!") : "";
            where.ForeColor = serve && f < 0 ? Color.Firebrick : SystemColors.ControlText;
            if (!s.IsRuler(o)) { rank.Enabled = loy.Enabled = serve; }
            svc.Enabled = serve; debut.Enabled = true;
        }
        protected override string Accept()
        {
            int st = Ui.Value(status), c = Ui.Value(city);
            if (!s.IsRuler(o))
            {
                string e = null;
                if (st == EditorScenario.Serving) { if (s.Owner(c) < 0) return EditorScenario.CityName(c) + " has no owner. Choose a city that belongs to a faction."; e = s.Serve(o, s.Owner(c), c); }
                else if (st != s.Status(o) || c != s.CityOf(o)) e = s.Release(o, st, c);
                if (e != null) return e;
            }
            for (int i = 0; i < 5; i++) s.SetOff(o, stats[i], (int)stat[i].Value);
            for (int i = 0; i < 7; i++) if (mind[i].Value != Math.Max(mind[i].Minimum, Math.Min(mind[i].Maximum, s.Off(o, minds[i])))) s.SetOff(o, minds[i], (int)mind[i].Value);
            s.SetOff(o, "Portrait", (int)face.Value); s.SetOff(o, "Born", (int)born.Value); s.SetOff(o, "Debut", (int)debut.Value);
            s.SetOff(o, "Debut City", Ui.Value(dcity)); s.SetOff(o, "Debut Lord", Ui.Value(dlord));
            if (Ui.Value(dream) >= 0) s.SetOff(o, "Dream", Ui.Value(dream));
            if (Ui.Value(growth) >= 0) s.SetOff(o, "Growth", Ui.Value(growth));
            if (Ui.Value(health) >= 0) s.SetOff(o, "Health", Ui.Value(health));
            s.SetOff(o, "Abilities", Mask(abil)); s.SetOff(o, "Duel Tactics", Mask(duel));
            s.SetOff(o, "Devoted to", Ui.Value(devoted)); s.SetOff(o, "Disliked", Ui.Value(disliked));
            if (s.Status(o) == EditorScenario.Serving && !s.IsRuler(o))
            {
                s.SetOff(o, "LOY", (int)loy.Value); s.SetOff(o, "Svc since", (int)svc.Value);
                int lost = s.SetRank(o, Ui.Value(rank));
                if (lost >= 0) Ui.Say(this, "Only one officer per faction can hold this rank, so " + EditorScenario.OfficerName(lost) + " gave it up.");
            }
            return null;
        }
    }

    sealed class FactionDialog : DialogBase
    {
        readonly EditorScenario s; readonly int f; readonly ComboBox ruler, capital, title, heir, state; readonly NumericUpDown gold, food, virtue; readonly DataGridView rel = new DataGridView();
        public FactionDialog(EditorScenario s, int f) : base("Faction of " + s.FactionName(f), 560, 420)
        {
            this.s = s; this.f = f;
            Ui.Label(this, "Ruler", 14, 14, 70); ruler = Ui.Combo(this, 88, 14, 160);
            List<Choice> men = new List<Choice>(); foreach (int o in s.OfficersOf(f)) men.Add(new Choice(o, EditorScenario.OfficerName(o)));
            men.Sort((a, b) => string.CompareOrdinal(a.Text, b.Text)); Ui.Fill(ruler, men, s.Ruler(f));
            Ui.Label(this, "Capital", 14, 44, 70); capital = Ui.Combo(this, 88, 44, 160);
            List<Choice> cs = new List<Choice>(); foreach (int c in s.CitiesOf(f)) cs.Add(new Choice(c, EditorScenario.CityName(c))); Ui.Fill(capital, cs, s.Capital(f));
            Ui.Label(this, "Title", 14, 74, 70); title = Ui.Combo(this, 88, 74, 160); Ui.Fill(title, Ui.Names(EditorData.Titles, null), s.Fac(f, "Title"));
            Ui.Label(this, "State", 14, 104, 70); state = Ui.Combo(this, 88, 104, 160); Ui.Fill(state, StateNames(s.State(f)), StateIndex(s.State(f)));
            Ui.Label(this, "Heir", 14, 134, 70); heir = Ui.Combo(this, 88, 134, 160);
            men.Insert(0, new Choice(-1, "-")); int h = s.Fac(f, "Heir?"); if (h >= 0 && !men.Exists(x => x.Value == h)) men.Add(new Choice(h, EditorScenario.OfficerName(h))); Ui.Fill(heir, men, h);
            Ui.Label(this, "Gold", 14, 174, 70); gold = Ui.Number(this, 88, 174, 100, 0, 3000000); Ui.Set(gold, s.Fac(f, "Gold"));
            Ui.Label(this, "Food", 14, 204, 70); food = Ui.Number(this, 88, 204, 100, 0, 3000000); Ui.Set(food, s.Fac(f, "Food"));
            Ui.Label(this, "Virtue", 14, 234, 70); virtue = Ui.Number(this, 88, 234, 62, 0, 100); Ui.Set(virtue, s.Fac(f, "Virtue"));
            Label n = Ui.Label(this, "To choose another ruler, first let that officer join the faction.", 14, 274, 234); n.Height = 36; n.ForeColor = SystemColors.GrayText;
            Ui.Label(this, "Relations with the other factions (0-100)", 270, 10, 280);
            rel.SetBounds(270, 34, 276, 336); rel.AllowUserToAddRows = rel.AllowUserToDeleteRows = rel.AllowUserToResizeRows = false; rel.RowHeadersVisible = false; rel.BackgroundColor = SystemColors.Window;
            rel.Columns.Add("n", "Faction"); rel.Columns.Add("a", "Their view"); rel.Columns.Add("b", "Our view");
            rel.Columns[0].ReadOnly = true; rel.Columns[0].Width = 118; rel.Columns[1].Width = rel.Columns[2].Width = 68;
            foreach (int g in s.FactionList()) if (g != f) { int r = rel.Rows.Add(s.FactionName(g), s.Fac(g, "Rel " + f), s.Fac(f, "Rel " + g)); rel.Rows[r].Tag = g; }
            Controls.Add(rel);
        }
        const int UnknownState = 1000;
        static int StateIndex(string hex) { if (hex.Length == 0) return -1; for (int i = 0; i < EditorData.States.GetLength(0); i++) if (EditorData.States[i, 1] == hex) return i; return UnknownState; }
        static List<Choice> StateNames(string hex)
        {
            List<Choice> l = new List<Choice>(); l.Add(new Choice(-1, "-")); for (int i = 0; i < EditorData.States.GetLength(0); i++) l.Add(new Choice(i, EditorData.States[i, 0]));
            if (StateIndex(hex) == UnknownState) l.Add(new Choice(UnknownState, "(own name)")); return l;
        }
        static bool Num(object v, out int n) { return int.TryParse(Convert.ToString(v), out n) && n >= 0 && n <= 100; }
        protected override string Accept()
        {
            rel.EndEdit(); int a, b;
            foreach (DataGridViewRow r in rel.Rows) if (!Num(r.Cells[1].Value, out a) || !Num(r.Cells[2].Value, out b)) return "Relations must be numbers from 0 to 100 (" + r.Cells[0].Value + ").";
            string e = s.SetCapital(f, Ui.Value(capital)); if (e != null) return e;
            e = s.SetRuler(f, Ui.Value(ruler)); if (e != null) return e;
            if (Ui.Value(title) >= 0) s.SetFac(f, "Title", Ui.Value(title));
            int st = Ui.Value(state); if (st != UnknownState) s.SetState(f, st < 0 ? "" : EditorData.States[st, 1]);
            s.SetFac(f, "Heir?", Ui.Value(heir) == s.Ruler(f) ? -1 : Ui.Value(heir));
            s.SetFac(f, "Gold", (int)gold.Value); s.SetFac(f, "Food", (int)food.Value); s.SetFac(f, "Virtue", (int)virtue.Value);
            foreach (DataGridViewRow r in rel.Rows) { int g = (int)r.Tag; Num(r.Cells[1].Value, out a); Num(r.Cells[2].Value, out b); s.SetFac(g, "Rel " + f, a); s.SetFac(f, "Rel " + g, b); }
            return null;
        }
    }

    /// One step to a scenario outside of history: everybody is there, nobody is too young, too old or dead.
    sealed class AllErasDialog : DialogBase
    {
        readonly EditorScenario s; readonly RadioButton[] where = new RadioButton[3], ages = new RadioButton[3]; readonly NumericUpDown age; readonly CheckBox events = new CheckBox(), intro = new CheckBox();
        public int Count;
        public AllErasDialog(EditorScenario s) : base("Officers of All Eras", 500, 408)
        {
            this.s = s; int dead = 0, later = 0; foreach (int o in s.Absent()) if (s.Status(o) == EditorScenario.Dead) dead++; else later++;
            Label t = Ui.Label(this, later + " officers have not appeared yet and " + dead + " are dead at the start of this scenario. They will all be brought in. Officers who already serve someone stay where they are.", 14, 10, 472); t.Height = 36;
            GroupBox g = Box("Where they go", 54, 104);
            Radio(g, where, 0, "Join the lord or family they had in history, if one of them rules a faction here", 20); Radio(g, where, 1, "Free officers in their home city", 46); Radio(g, where, 2, "Undiscovered in their home city (must be found by searching)", 72);
            g = Box("Ages", 166, 104);
            Radio(g, ages, 0, "Nobody ages: everyone is at full ability and no one dies of old age", 20); Radio(g, ages, 1, "Everyone starts at the age of", 46); Radio(g, ages, 2, "Keep the years of birth", 72);
            ages[1].Width = 190; age = Ui.Number(g, 206, 46, 48, 16, 60); Ui.Set(age, 25); Ui.Label(g, "and ages normally", 260, 45, 150); age.Enabled = false; ages[1].CheckedChanged += delegate { age.Enabled = ages[1].Checked; };
            g = Box("History", 278, 76);
            events.Text = "Turn historical events off"; events.SetBounds(12, 20, 440, 22); intro.Text = "Turn the faction intro off"; intro.SetBounds(12, 46, 440, 22); events.Checked = intro.Checked = true; g.Controls.Add(events); g.Controls.Add(intro);
            where[0].Checked = ages[0].Checked = true; ok.Text = "Bring In";
        }
        GroupBox Box(string t, int y, int h) { GroupBox g = new GroupBox(); g.Text = t; g.SetBounds(14, y, 472, h); Controls.Add(g); return g; }
        static void Radio(GroupBox g, RadioButton[] a, int i, string t, int y) { a[i] = new RadioButton(); a[i].Text = t; a[i].SetBounds(12, y, 450, 22); g.Controls.Add(a[i]); }
        protected override string Accept()
        {
            Count = s.BringEveryone(where[2].Checked ? EditorScenario.Undiscovered : EditorScenario.Free, where[0].Checked, ages[0].Checked ? EditorScenario.NobodyAges : ages[1].Checked ? EditorScenario.SameAge : EditorScenario.KeepBirth, (int)age.Value);
            if (events.Checked) s.Flags |= ModEngine.NoEvents; if (intro.Checked) s.Flags |= ModEngine.NoIntro;
            return null;
        }
    }

    // ------------------------------------------------------------------ map
    sealed class MapView : Control
    {
        public EditorScenario S; public int Selected = -1; int hover = -1; readonly Bitmap map; Bitmap scaled;
        public event EventHandler SelectedChanged, CityActivated;
        const int MW = 1008, MH = 720;
        public MapView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            map = GameArt.Map(); BackColor = Color.FromArgb(70, 80, 60);
        }
        float Zoom { get { return Math.Max(0.1f, Math.Min((float)Width / MW, (float)Height / MH)); } }
        PointF At(int c) { float z = Zoom; return new PointF((Width - MW * z) / 2 + (EditorData.CityX[c] + 9) * z, (Height - MH * z) / 2 + (EditorData.CityY[c] + 9) * z); }
        int Hit(Point p)
        {
            int best = -1; double d = 16 * 16;
            for (int c = 0; c < EditorScenario.Cities; c++) { PointF a = At(c); double q = (a.X - p.X) * (a.X - p.X) + (a.Y - p.Y) * (a.Y - p.Y); if (q < d) { d = q; best = c; } }
            return best;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; float z = Zoom; int w = (int)(MW * z), h = (int)(MH * z), ox = (Width - w) / 2, oy = (Height - h) / 2;
            if (map != null && w > 0 && h > 0)
            {
                if (scaled == null || scaled.Width != w || scaled.Height != h)
                {
                    if (scaled != null) scaled.Dispose(); scaled = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                    using (Graphics q = Graphics.FromImage(scaled)) { q.InterpolationMode = InterpolationMode.HighQualityBicubic; q.DrawImage(map, new Rectangle(0, 0, w, h), 0, 0, map.Width, map.Height, GraphicsUnit.Pixel); }
                }
                g.DrawImageUnscaled(scaled, ox, oy);
            }
            if (S == null) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Font f = new Font("Segoe UI", 8f, FontStyle.Bold)) using (SolidBrush shade = new SolidBrush(Color.FromArgb(190, 0, 0, 0)))
                for (int c = 0; c < EditorScenario.Cities; c++)
                {
                    PointF p = At(c); int o = S.Owner(c); float r = c == Selected ? 9 : 7; bool cap = o >= 0 && S.Exists(o) && S.Capital(o) == c;
                    RectangleF box = new RectangleF(p.X - r, p.Y - r, 2 * r, 2 * r);
                    GameArt.Fill(g, o, box);
                    using (Pen pen = new Pen(c == Selected ? Color.White : Color.Black, c == Selected ? 3 : 1.4f)) g.DrawRectangle(pen, box.X, box.Y, box.Width, box.Height);
                    if (S.EmperorCity == c && S.EmperorKind != EditorScenario.NoEmperor) { PointF[] q = { new PointF(p.X - 8, p.Y - r - 3), new PointF(p.X - 9, p.Y - r - 12), new PointF(p.X - 4, p.Y - r - 8), new PointF(p.X, p.Y - r - 14), new PointF(p.X + 4, p.Y - r - 8), new PointF(p.X + 9, p.Y - r - 12), new PointF(p.X + 8, p.Y - r - 3) }; g.FillPolygon(Brushes.Gold, q); g.DrawPolygon(Pens.Black, q); }
                    if (cap) using (SolidBrush w2 = new SolidBrush(Color.White)) g.FillEllipse(w2, p.X - 3, p.Y - 3, 6, 6);
                    if (map == null || c == Selected || c == hover)
                    {
                        string t = EditorData.Cities[c] + (o >= 0 ? "  " + S.FactionName(o) : ""); SizeF m = g.MeasureString(t, f);
                        float tx = Math.Min(p.X + 12, Width - m.Width - 6), ty = p.Y - m.Height - 8; if (ty < 0) ty = p.Y + 12;
                        g.FillRectangle(shade, tx, ty, m.Width + 4, m.Height + 2); g.DrawString(t, f, Brushes.White, tx + 2, ty + 1);
                    }
                }
        }
        protected override void OnMouseMove(MouseEventArgs e) { int h = Hit(e.Location); if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();      // finishes a number that is still being typed, before another city is selected
            int h = Hit(e.Location); if (h >= 0) { Selected = h; Invalidate(); if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty); if (e.Button == MouseButtons.Right && CityActivated != null) CityActivated(this, EventArgs.Empty); }
            base.OnMouseDown(e);
        }
    }

    // ------------------------------------------------------------------ main window
    sealed class EditorForm : Form
    {
        readonly string gameDir; EditorScenario s; bool loading;
        readonly MapView map; readonly TabControl tabs = new TabControl();
        readonly TextBox title = new TextBox(); readonly NumericUpDown year, month; readonly Label based, state;
        // city tab
        readonly Label cityName; readonly ComboBox owner, prefect; readonly NumericUpDown[] cn; readonly ListView men;
        static readonly string[] cityFields = { "Population", "Farming", "Commerce", "Order", "Infantry", "Cavalry", "Mountain", "Navy", "Tribal", "Armored Cav.", "Shanyue" };
        static readonly int[] cityMax = { 30000, 200, 200, 100, 3000, 3000, 3000, 3000, 3000, 3000, 3000 };
        // other tabs
        readonly ListView officers, factions, items, problems; readonly TextBox find = new TextBox(); readonly ComboBox fStatus, fForce, itemOwner; int sortCol; bool sortDesc;
        // scenario tab
        const int CityTab = 1, CheckTab = 5;
        readonly CheckBox events = new CheckBox(), intro = new CheckBox(), ageless = new CheckBox(); readonly ComboBox emperor, emCity; readonly TextBox emName = new TextBox();
        readonly NumericUpDown emFace, emVirtue; readonly PictureBox emPic = new PictureBox(); readonly Button emFaceL; readonly Label emHolder, emNameL, emVirtueL, emCityL, emHolderL, eras;
        readonly ImageList swatches = new ImageList();
        readonly Panel top = new Panel(), start = new Panel(); Button startExport;      // start = the first screen, until a scenario is open

        public EditorForm(string dir)
        {
            gameDir = dir;
            Text = "Scenario Editor"; Font = new Font("Segoe UI", 9f); ClientSize = new Size(1180, 720); MinimumSize = new Size(1000, 640); StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Path.Combine(dir, "San6WPK_EN.exe")); } catch { }
            swatches.ColorDepth = ColorDepth.Depth32Bit; for (int f = 0; f < EditorScenario.Factions; f++) swatches.Images.Add(GameArt.Swatch(f));

            top.Dock = DockStyle.Top; top.Height = 78;
            Ui.Button(top, "New...", 10, 8, 66, delegate { NewScenario(); }); Ui.Button(top, "Open...", 80, 8, 66, delegate { OpenScenario(); });
            Ui.Button(top, "Save", 150, 8, 66, delegate { Save(); });
            Ui.Button(top, "Import...", 232, 8, 72, delegate { ImportScenario(); }); Ui.Button(top, "Export...", 308, 8, 72, delegate { ExportScenario(); });
            Button test = Ui.Button(top, "Test in Game", 396, 8, 104, delegate { TestInGame(); }); test.Font = new Font(Font, FontStyle.Bold);
            Ui.Label(top, "Title", 12, 44, 36); title.SetBounds(50, 44, 212, 23); title.MaxLength = ModEngine.MaxTitle; top.Controls.Add(title);
            Ui.Button(top, "Details...", 266, 42, 72, delegate { Details(); });
            Ui.Label(top, "Starts in", 356, 44, 52); year = Ui.Number(top, 410, 44, 60, 150, 300); Ui.Label(top, "month", 476, 44, 44); month = Ui.Number(top, 520, 44, 46, 1, 12);
            based = Ui.Label(top, "", 582, 44, 330); state = Ui.Label(top, "", 514, 10, 600); state.ForeColor = SystemColors.GrayText;
            title.TextChanged += delegate { if (!loading && s != null) { s.Title = title.Text.Trim(); s.Dirty = true; UpdateState(); } };
            year.ValueChanged += delegate { if (!loading && s != null) { s.Year = (int)year.Value; RefreshProblems(); } };
            month.ValueChanged += delegate { if (!loading && s != null) s.Month = (int)month.Value; };

            map = new MapView(); map.Dock = DockStyle.Fill; map.SelectedChanged += delegate { tabs.SelectedIndex = CityTab; ShowCity(); };
            tabs.Dock = DockStyle.Right; tabs.Width = 500;
            Controls.Add(map); Controls.Add(tabs); Controls.Add(top); BuildStart();

            // ---- scenario
            TabPage p = Page("Scenario");
            GroupBox g = Box(p, "History", 8, 128);
            Option(g, events, ModEngine.NoEvents, "Historical events happen", 20, "Dong Zhuo's rise, Chibi, the founding of Wei and all the others."); Option(g, intro, ModEngine.NoIntro, "Show the faction intro", 54, "The opening story of the ruler you play, before the first turn.");
            Option(g, ageless, ModEngine.Ageless, "Nobody ages", 88, "Everyone counts as 30, is at full ability and never dies of old age.");
            g = Box(p, "The Han Emperor", 144, 188);
            emPic.SetBounds(12, 24, 96, 120); emPic.BorderStyle = BorderStyle.FixedSingle; g.Controls.Add(emPic);
            Ui.Label(g, "Emperor", 122, 24, 70); emperor = Ui.Combo(g, 196, 24, 180);
            Ui.Fill(emperor, new Choice[] { new Choice(0, EditorData.Emperors[0, 0]), new Choice(1, EditorData.Emperors[1, 0]), new Choice(2, EditorData.Emperors[2, 0]), new Choice(EditorScenario.OtherEmperor, "Someone else"), new Choice(EditorScenario.NoEmperor, "None (the Han has ended)") }, 2);
            emNameL = Ui.Label(g, "Name", 122, 54, 70); emName.MaxLength = ModEngine.MaxEmperorName; emName.SetBounds(196, 54, 90, 23); g.Controls.Add(emName); emFace = Ui.Number(g, 356, 54, 56, 0, Portraits.Last); emFaceL = Ui.Button(g, "Pick...", 300, 53, 54, delegate { emFace.Value = GameArt.Choose(this, (int)emFace.Value); });
            emCityL = Ui.Label(g, "Lives in", 122, 84, 70); emCity = Ui.Combo(g, 196, 84, 180);
            emHolderL = Ui.Label(g, "Held by", 122, 114, 70); emHolder = Ui.Label(g, "", 196, 114, 260);
            emVirtueL = Ui.Label(g, "Virtue", 122, 144, 70); emVirtue = Ui.Number(g, 196, 144, 56, 0, 100); Label note = Ui.Label(g, "100 in 184, 60 in 200, 20 in 219", 258, 144, 206); note.ForeColor = SystemColors.GrayText;
            List<Choice> hc = new List<Choice>(); for (int i = 0; i < EditorScenario.RealCities; i++) hc.Add(new Choice(i, EditorScenario.CityName(i))); hc.Sort((a, b) => string.CompareOrdinal(a.Text, b.Text)); Ui.Fill(emCity, hc, -1);
            emperor.SelectionChangeCommitted += delegate { SetEmperor(); };
            emName.TextChanged += delegate { if (!loading && emName.Text.Trim().Length > 0) SetEmperor(); }; emName.Leave += delegate { if (emName.Text.Trim().Length == 0) { Ui.Warn(this, "The emperor needs a name. The last one is back."); emName.Text = s.EmperorName; } }; emFace.ValueChanged += delegate { if (!loading) SetEmperor(); };
            emCity.SelectionChangeCommitted += delegate { s.SetEmperorCity(Ui.Value(emCity)); RefreshAll(); }; emVirtue.ValueChanged += delegate { if (!loading) { s.EmperorVirtue = (int)emVirtue.Value; UpdateState(); } };
            g = Box(p, "Officers of all eras", 340, 118);
            eras = Ui.Label(g, "", 12, 20, 446); eras.Height = 52;
            Ui.Button(g, "Bring Everyone In...", 12, 80, 150, delegate { AllEras(); });

            // ---- city
            p = Page("City");
            cityName = Ui.Label(p, "", 10, 8, 300); cityName.Font = new Font("Segoe UI", 13f, FontStyle.Bold); cityName.Height = 26;
            Ui.Label(p, "Owner", 12, 42, 56); owner = Ui.Combo(p, 70, 42, 160); Ui.Label(p, "Prefect", 244, 42, 52); prefect = Ui.Combo(p, 298, 42, 168);
            cn = new NumericUpDown[cityFields.Length];
            for (int i = 0; i < cn.Length; i++)
            {
                int x = 12 + 158 * (i / 4), y = 78 + 28 * (i % 4), k = i;
                Ui.Label(p, cityFields[i] == "Armored Cav." ? "Armored" : cityFields[i], x, y, 76); cn[i] = Ui.Number(p, x + 78, y, 66, 0, cityMax[i]);
                cn[i].ValueChanged += delegate { if (!loading && map.Selected >= 0) { s.SetCity(map.Selected, cityFields[k], (int)cn[k].Value); UpdateState(); } };
            }
            Ui.Label(p, "Officers here (double-click to edit)", 12, 196, 300);
            men = Ui.List(p, true, "Name", 106, "Role", 72, "Faction", 86, "LDR", 36, "STR", 36, "INT", 36, "POL", 36, "CHR", 36); men.SetBounds(12, 218, 468, 340);
            men.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; men.DoubleClick += delegate { EditSelected(men); };
            Button b1 = Ui.Button(p, "Add Officers...", 12, 566, 104, delegate { AddOfficers(); }), b2 = Ui.Button(p, "Move to...", 120, 566, 84, delegate { MoveOfficers(); }),
                b3 = Ui.Button(p, "Set Free", 208, 566, 76, delegate { FreeOfficers(); }), b4 = Ui.Button(p, "New Faction...", 360, 566, 120, delegate { NewFaction(); });
            foreach (Button b in new Button[] { b1, b2, b3 }) b.Anchor = AnchorStyles.Bottom | AnchorStyles.Left; b4.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            owner.SelectionChangeCommitted += delegate { Do(s.SetOwner(map.Selected, Ui.Value(owner))); };
            prefect.SelectionChangeCommitted += delegate { Do(s.SetPrefect(map.Selected, Ui.Value(prefect))); };

            // ---- officers
            p = Page("Officers");
            Ui.Label(p, "Search", 10, 10, 46); find.SetBounds(58, 10, 120, 23); p.Controls.Add(find);
            fStatus = Ui.Combo(p, 188, 10, 130); fForce = Ui.Combo(p, 326, 10, 154);
            List<Choice> st = new List<Choice>(Ui.Names(EditorData.Status, "Any status")); Ui.Fill(fStatus, st, -1);
            officers = Ui.List(p, false, "Name", 100, "Faction", 100, "City", 68, "LDR", 36, "STR", 36, "INT", 36, "POL", 36, "CHR", 36); officers.SetBounds(10, 42, 470, 550);
            officers.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; officers.DoubleClick += delegate { EditSelected(officers); };
            officers.ColumnClick += delegate(object o, ColumnClickEventArgs e) { sortDesc = e.Column == sortCol ? !sortDesc : e.Column >= 3; sortCol = e.Column; RefreshOfficers(); };
            find.TextChanged += delegate { RefreshOfficers(); }; fStatus.SelectedIndexChanged += delegate { RefreshOfficers(); }; fForce.SelectedIndexChanged += delegate { if (!loading) RefreshOfficers(); };

            // ---- factions
            p = Page("Factions");
            factions = Ui.List(p, false, "Ruler", 130, "Capital", 80, "Cities", 46, "Officers", 56, "Gold", 66, "Food", 66); factions.SmallImageList = swatches; factions.SetBounds(10, 10, 470, 546);
            factions.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; factions.DoubleClick += delegate { EditFaction(); };
            Button e1 = Ui.Button(p, "Edit...", 10, 566, 84, delegate { EditFaction(); }), e2 = Ui.Button(p, "New Faction...", 98, 566, 110, delegate { NewFaction(); }), e3 = Ui.Button(p, "Remove", 212, 566, 84, delegate { RemoveFaction(); });
            foreach (Button b in new Button[] { e1, e2, e3 }) b.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;

            // ---- treasures
            p = Page("Treasures");
            items = Ui.List(p, false, "Treasure", 210, "Bonus", 50, "Owner", 180); items.SetBounds(10, 10, 470, 546); items.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Label il = Ui.Label(p, "Owner", 10, 568, 46); itemOwner = Ui.Combo(p, 58, 566, 220); il.Anchor = itemOwner.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            List<Choice> on = OfficerDialog.OfficerNames(); on[0] = new Choice(-1, "Nobody (hidden)"); Ui.Fill(itemOwner, on, -1);
            items.SelectedIndexChanged += delegate { if (items.SelectedItems.Count == 0) return; loading = true; int v = s.Item((int)items.SelectedItems[0].Tag, "Owner"); for (int i = 0; i < itemOwner.Items.Count; i++) if (((Choice)itemOwner.Items[i]).Value == v) itemOwner.SelectedIndex = i; loading = false; };
            itemOwner.SelectionChangeCommitted += delegate { if (items.SelectedItems.Count == 0) return; ListViewItem it = items.SelectedItems[0]; s.SetItem((int)it.Tag, "Owner", Ui.Value(itemOwner)); it.SubItems[2].Text = EditorScenario.OfficerName(Ui.Value(itemOwner)); UpdateState(); };

            // ---- check
            p = Page("Check");
            problems = Ui.List(p, false, "Result", 460); problems.SetBounds(10, 10, 470, 580); problems.HeaderStyle = ColumnHeaderStyle.None; problems.ShowItemToolTips = true;
            problems.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

            FormClosing += delegate(object o, FormClosingEventArgs e) { if (!CanDiscard()) e.Cancel = true; };
            KeyPreview = true; KeyDown += delegate(object o, KeyEventArgs e) { if (e.Control && e.KeyCode == Keys.S) { if (s != null) Save(); e.SuppressKeyPress = true; } };
            ShowStart();
        }

        // ---------- start screen ----------
        void BuildStart()
        {
            start.Dock = DockStyle.Fill; Controls.Add(start);
            Panel b = new Panel(); b.Size = new Size(560, 330); start.Controls.Add(b);
            Label h = Ui.Label(b, "Scenario Editor", 0, 0, 560); h.Font = new Font("Segoe UI", 18f); h.Height = 38;
            Label q = Ui.Label(b, "What would you like to do?", 2, 40, 540); q.Height = 20;
            StartButton(b, 0, "New...", "Add a scenario to the game, starting from a copy of an existing one.", delegate { NewScenario(); });
            StartButton(b, 1, "Open...", "Continue with one of your scenarios, or change an original one.", delegate { OpenScenario(); });
            StartButton(b, 2, "Import...", "Add a scenario you received as a .zip file and open it.", delegate { ImportScenario(); });
            startExport = StartButton(b, 3, "Export...", "Save one of your scenarios as a .zip file for other players.", delegate { ExportOther(); });
            EventHandler centre = delegate { b.Location = new Point(Math.Max(0, (start.ClientSize.Width - b.Width) / 2), Math.Max(0, (start.ClientSize.Height - b.Height) * 2 / 5)); };
            start.Resize += centre; centre(null, null);
        }

        static Button StartButton(Control p, int i, string text, string more, EventHandler click)
        {
            Button b = Ui.Button(p, text, 2, 82 + 60 * i, 130, click); b.Height = 44; Label l = Ui.Label(p, more, 148, 82 + 60 * i + 10, 408); l.Height = 22; return b;
        }

        void ShowStart()
        {
            startExport.Enabled = ModEngine.FindMods(gameDir).Exists(m => EditorScenario.Editable(m).Count > 0);
            top.Visible = tabs.Visible = map.Visible = s != null; start.Visible = s == null;
        }

        void ExportOther()
        {
            using (OpenDialog d = new OpenDialog(ModEngine.FindMods(gameDir), "Export Scenario", false)) if (d.ShowDialog(this) == DialogResult.OK) ModPackage.ExportWithDialog(this, d.Mod);
        }

        TabPage Page(string t) { TabPage p = new TabPage(t); p.UseVisualStyleBackColor = true; p.Size = new Size(492, 604); tabs.TabPages.Add(p); return p; }

        static GroupBox Box(Control p, string t, int y, int h) { GroupBox g = new GroupBox(); g.Text = t; g.SetBounds(10, y, 470, h); p.Controls.Add(g); return g; }

        /// A tick box for one option of the scenario. "Nobody ages" is ticked when its flag is set, the other two when it is not.
        void Option(GroupBox g, CheckBox c, int flag, string text, int y, string more)
        {
            c.Text = text; c.SetBounds(12, y, 440, 20); g.Controls.Add(c); Label l = Ui.Label(g, more, 28, y + 15, 430); l.ForeColor = SystemColors.GrayText;
            c.CheckedChanged += delegate { if (loading) return; if (c.Checked == (flag == ModEngine.Ageless)) s.Flags |= flag; else s.Flags &= ~flag; s.Dirty = true; RefreshProblems(); };
        }

        // ---------- show ----------
        void ShowScenario()
        {
            loading = true;
            events.Checked = (s.Flags & ModEngine.NoEvents) == 0; intro.Checked = (s.Flags & ModEngine.NoIntro) == 0; ageless.Checked = (s.Flags & ModEngine.Ageless) != 0;
            int kind = s.EmperorKind, owner = s.Owner(s.EmperorCity); bool other = kind == EditorScenario.OtherEmperor, none = kind == EditorScenario.NoEmperor;
            Pick(emperor, kind); Pick(emCity, s.EmperorCity); emNameL.Visible = emName.Visible = emFaceL.Visible = emFace.Visible = other;
            if (emName.Text.Trim() != s.EmperorName) { emName.Text = s.EmperorName; emName.SelectionStart = emName.Text.Length; } Ui.Set(emFace, s.EmperorPortrait); emPic.Image = none ? null : GameArt.Portrait(s.EmperorPortrait);
            emCityL.Text = none ? "Capital" : "Lives in"; emHolderL.Visible = !none; emHolder.Text = none ? "The capital of the empire that is gone." : owner >= 0 ? s.FactionName(owner) + ", who owns the city" : "nobody, the city has no owner";
            Ui.Set(emVirtue, s.EmperorVirtue); emVirtue.Enabled = !none;
            int n = s.Absent().Count; eras.Text = n == 0 ? "Everybody is in this scenario." : n + " officers are not in this scenario, because they have not appeared yet or are already dead. Bring them all in at once for a scenario outside of history, with everyone at their best.";
            loading = false;
        }
        static void Pick(ComboBox c, int v) { for (int i = 0; i < c.Items.Count; i++) if (((Choice)c.Items[i]).Value == v) { c.SelectedIndex = i; return; } }

        void SetEmperor()
        {
            int k = Ui.Value(emperor);
            if (k == EditorScenario.OtherEmperor)
            {
                bool now = s.EmperorKind != k; string e = s.SetOtherEmperor(now ? "Liu Bian" : emName.Text.Trim(), now ? int.Parse(EditorData.Emperors[1, 2]) : (int)emFace.Value); if (e != null) Ui.Warn(this, e);
            }
            else s.SetEmperor(k);
            ShowScenario(); RefreshProblems();
        }

        void AllEras()
        {
            using (AllErasDialog d = new AllErasDialog(s)) { if (d.ShowDialog(this) != DialogResult.OK) return; RefreshAll(); Ui.Say(this, d.Count + " officers were brought in."); }
        }

        public void Load0(EditorScenario n)
        {
            s = n; map.S = n; loading = true;
            Portraits.OpenMod = s.ModFolder == null ? null : s.ModDir; try { Portraits.Load(gameDir); } catch { }
            title.Text = s.Title; Ui.Set(year, s.Year); Ui.Set(month, s.Month);
            int no = Array.IndexOf(ModEngine.CampaignFiles, s.BaseFile);
            based.Text = (s.Wide ? "[51] " : "") + (s.Original ? "changes scenario " + (no + 1) + " of the game (title and year are fixed)" : "based on " + EditorData.Scenarios[no]);
            title.ReadOnly = s.Original; year.Enabled = !s.Original;
            loading = false; s.Dirty = false; savedTitle = s.ModFolder == null ? "" : s.Title;
            if (map.Selected < 0) map.Selected = Math.Max(0, s.Capital(s.FactionList()[0]));
            RefreshAll(); ShowStart();
        }

        public void RefreshAll()
        {
            map.Invalidate(); ShowScenario(); ShowCity(); RefreshFactions(); RefreshOfficers(); RefreshItems(); RefreshProblems();
        }

        void UpdateState()
        {
            Text = "Scenario Editor - " + s.Title + (s.Dirty ? " *" : "");
            state.Text = s.ModFolder == null ? (s.Original && !s.Dirty ? "Original scenario, not changed yet" : "Not saved yet") : "Mods\\" + s.ModFolder + "\\" + s.FileName;
        }

        void ShowCity()
        {
            int c = map.Selected; if (c < 0 || s == null) return;
            loading = true;
            cityName.Text = EditorScenario.CityName(c);
            List<Choice> l = new List<Choice>(); l.Add(new Choice(-1, "Nobody")); foreach (int f in s.FactionList()) l.Add(new Choice(f, s.FactionName(f))); Ui.Fill(owner, l, s.Owner(c));
            l = new List<Choice>(); l.Add(new Choice(-1, "-"));
            men.BeginUpdate(); men.Items.Clear();
            List<int> here = s.OfficersIn(c); here.Sort((a, b) => Role(a, c) != Role(b, c) ? Role(a, c) - Role(b, c) : string.CompareOrdinal(EditorScenario.OfficerName(a), EditorScenario.OfficerName(b)));
            foreach (int o in here)
            {
                if (s.Status(o) == EditorScenario.Serving) l.Add(new Choice(o, EditorScenario.OfficerName(o)));
                int r = Role(o, c); ListViewItem i = new ListViewItem(new string[] { EditorScenario.OfficerName(o), r == 0 ? "Ruler" : r == 1 ? "Prefect" : r == 2 ? "Officer" : EditorData.Status[s.Status(o)], s.FactionName(s.ForceOf(o)),
                    s.Off(o, "LDR").ToString(), s.Off(o, "STR").ToString(), s.Off(o, "INT").ToString(), s.Off(o, "POL").ToString(), s.Off(o, "CHR").ToString() });
                i.Tag = o; if (r > 2) i.ForeColor = SystemColors.GrayText; men.Items.Add(i);
            }
            men.EndUpdate(); Ui.Fill(prefect, l, s.City(c, "Prefect")); prefect.Enabled = s.Owner(c) >= 0 && s.Capital(s.Owner(c)) != c;
            for (int i = 0; i < cn.Length; i++) Ui.Set(cn[i], s.City(c, cityFields[i]));
            loading = false; UpdateState();
        }
        int Role(int o, int c) { return s.Status(o) != EditorScenario.Serving ? 3 : s.IsRuler(o) ? 0 : s.City(c, "Prefect") == o ? 1 : 2; }

        void RefreshOfficers()
        {
            if (s == null) return;
            string q = find.Text.Trim().ToLowerInvariant(); int st = Ui.Value(fStatus), fo = Ui.Value(fForce); List<ListViewItem> l = new List<ListViewItem>();
            for (int o = 0; o < EditorScenario.NamedOfficers; o++)
            {
                string n = EditorScenario.OfficerName(o);
                if (q.Length > 0 && n.ToLowerInvariant().IndexOf(q) < 0 || st >= 0 && s.Status(o) != st || fo >= 0 && s.ForceOf(o) != fo) continue;
                ListViewItem i = new ListViewItem(new string[] { n, s.Status(o) == 0 ? s.FactionName(s.ForceOf(o)) : EditorData.Status[s.Status(o)], EditorScenario.CityName(s.CityOf(o)),
                    s.Off(o, "LDR").ToString(), s.Off(o, "STR").ToString(), s.Off(o, "INT").ToString(), s.Off(o, "POL").ToString(), s.Off(o, "CHR").ToString() });
                i.Tag = o; if (s.Status(o) != 0) i.ForeColor = SystemColors.GrayText; l.Add(i);
            }
            l.Sort(delegate(ListViewItem a, ListViewItem b)
            {
                string x = a.SubItems[sortCol].Text, y = b.SubItems[sortCol].Text;
                int k = sortCol >= 3 ? int.Parse(x) - int.Parse(y) : string.CompareOrdinal(x, y);
                if (sortDesc) k = -k; return k != 0 ? k : string.CompareOrdinal(a.Text, b.Text);
            });
            officers.BeginUpdate(); officers.Items.Clear(); officers.Items.AddRange(l.ToArray()); officers.EndUpdate();
        }

        void RefreshFactions()
        {
            loading = true; int keep = Ui.Value(fForce);
            List<Choice> l = new List<Choice>(); l.Add(new Choice(-1, "Any faction"));
            factions.BeginUpdate(); factions.Items.Clear();
            foreach (int f in s.FactionList())
            {
                l.Add(new Choice(f, s.FactionName(f)));
                ListViewItem i = new ListViewItem(new string[] { s.FactionName(f), EditorScenario.CityName(s.Capital(f)), s.CitiesOf(f).Count.ToString(), s.OfficersOf(f).Count.ToString(), s.Fac(f, "Gold").ToString("N0"), s.Fac(f, "Food").ToString("N0") }, f);
                i.Tag = f; factions.Items.Add(i);
            }
            factions.EndUpdate(); Ui.Fill(fForce, l, l.Exists(x => x.Value == keep) ? keep : -1); loading = false;
        }

        void RefreshItems()
        {
            items.BeginUpdate(); items.Items.Clear();
            for (int i = 0; i < EditorScenario.Items; i++)
            {
                if (s.Item(i, "Type") == 8) continue;        // empty slot
                ListViewItem v = new ListViewItem(new string[] { EditorData.Items[i], s.Item(i, "0x18") > 0 ? "+" + s.Item(i, "0x18") : "", EditorScenario.OfficerName(s.Item(i, "Owner")) }); v.Tag = i; items.Items.Add(v);
            }
            items.EndUpdate();
        }

        void RefreshProblems()
        {
            List<string> l = s.Check(); int bad = 0;
            problems.BeginUpdate(); problems.Items.Clear();
            foreach (string x in l) { bool b = x.StartsWith("!"); if (b) bad++; ListViewItem i = new ListViewItem(b ? "Must be fixed: " + x.Substring(2) : x); i.ToolTipText = i.Text; i.ForeColor = b ? Color.Firebrick : SystemColors.ControlText; problems.Items.Add(i); }
            if (l.Count == 0) problems.Items.Add("No problems found.");
            problems.EndUpdate(); tabs.TabPages[CheckTab].Text = bad > 0 ? "Check (" + bad + "!)" : l.Count > 0 ? "Check (" + l.Count + ")" : "Check";
            UpdateState();
        }

        // ---------- actions ----------
        void Do(string error) { if (error != null) Ui.Warn(this, error); RefreshAll(); }

        List<int> Selected(ListView v) { List<int> l = new List<int>(); foreach (ListViewItem i in v.SelectedItems) l.Add((int)i.Tag); return l; }

        void EditSelected(ListView v)
        {
            List<int> l = Selected(v); if (l.Count == 0) return;
            using (OfficerDialog d = new OfficerDialog(s, l[0])) if (d.ShowDialog(this) == DialogResult.OK) RefreshAll();
        }

        void AddOfficers()
        {
            int c = map.Selected, f = s.Owner(c);
            if (f < 0) { Ui.Say(this, EditorScenario.CityName(c) + " has no owner yet. Choose an owner or create a new faction here first."); return; }
            using (OfficerPicker d = new OfficerPicker(s, "Add officers to " + EditorScenario.CityName(c) + " (" + s.FactionName(f) + ")", true, o => !s.IsRuler(o) && !(s.ForceOf(o) == f && s.CityOf(o) == c && s.Status(o) == 0)))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                foreach (int o in d.Picked) s.Serve(o, f, c);
                RefreshAll();
            }
        }

        void MoveOfficers()
        {
            List<int> l = Selected(men).FindAll(o => !s.IsRuler(o)); if (l.Count == 0) { Ui.Say(this, "Select one or more officers first. Rulers move by changing the capital of their faction."); return; }
            ContextMenuStrip m = new ContextMenuStrip(); int f = s.Owner(map.Selected);
            foreach (int c in s.CitiesOf(f)) if (c != map.Selected) { int to = c; m.Items.Add(EditorScenario.CityName(c), null, delegate { foreach (int o in l) if (s.Status(o) == 0) s.Serve(o, f, to); else s.Release(o, s.Status(o), to); RefreshAll(); }); }
            if (m.Items.Count == 0) { Ui.Say(this, "The faction has no other city."); return; }
            m.Show(Cursor.Position);
        }

        void FreeOfficers()
        {
            List<int> l = Selected(men).FindAll(o => !s.IsRuler(o)); if (l.Count == 0) { Ui.Say(this, "Select one or more officers first. A ruler cannot be set free."); return; }
            foreach (int o in l) s.Release(o, EditorScenario.Free, -1); RefreshAll();
        }

        void NewFaction()
        {
            int c = map.Selected;
            using (OfficerPicker d = new OfficerPicker(s, "New faction in " + EditorScenario.CityName(c) + ": choose the ruler", false, o => !s.IsRuler(o)))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string e; int f = s.NewFaction(d.Picked[0], c, out e);
                if (f < 0) { Ui.Warn(this, e); return; }
                if (f == Factions51.Stock) Ui.Say(this, "This is ruler number 22. From here on the scenario needs the setting \"51 factions\" (launcher, Mods window) and is marked [51].\n\nTest in Game turns it on by itself.");
                tabs.SelectedIndex = CityTab; RefreshAll();
            }
        }

        void EditFaction()
        {
            List<int> l = Selected(factions); if (l.Count == 0) { Ui.Say(this, "Select a faction first."); return; }
            using (FactionDialog d = new FactionDialog(s, l[0])) if (d.ShowDialog(this) == DialogResult.OK) RefreshAll();
        }

        void RemoveFaction()
        {
            List<int> l = Selected(factions); if (l.Count == 0) { Ui.Say(this, "Select a faction first."); return; }
            if (!Ui.Ask(this, "Remove the faction of " + s.FactionName(l[0]) + "?\n\nIts cities become empty and its officers become free officers.")) return;
            s.RemoveFaction(l[0]); RefreshAll();
        }

        // ---------- files ----------
        bool CanDiscard()
        {
            map.Focus();
            if (s == null || !s.Dirty) return true;
            DialogResult r = MessageBox.Show(this, "Save the changes to \"" + s.Title + "\"?", "Scenario Editor", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            return r == DialogResult.No || r == DialogResult.Yes && Save();
        }

        void NewScenario()
        {
            if (!CanDiscard()) return;
            using (NewDialog d = new NewDialog(gameDir)) if (d.ShowDialog(this) == DialogResult.OK) { Load0(d.Create(gameDir)); s.Dirty = true; UpdateState(); }
        }

        void OpenScenario()
        {
            if (!CanDiscard()) return;
            using (OpenDialog d = new OpenDialog(ModEngine.FindMods(gameDir), "Open Scenario", true))
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    EditorScenario n = d.Original > 0 ? EditorScenario.NewOriginal(gameDir, d.Original) : EditorScenario.Open(gameDir, d.Mod, d.Scenario); n.Normalize(); Load0(n);
                }
        }

        bool Save()
        {
            map.Focus();      // finishes a number that is still being typed
            if (s.Original && s.ModFolder == null && !s.Dirty) { Ui.Say(this, "You have not changed anything in this scenario yet."); return false; }
            string t = s.Original ? null : ModEngine.CheckTitle(s.Title); if (t != null) { Ui.Warn(this, t); return false; }
            List<string> bad = s.Check().FindAll(x => x.StartsWith("!"));
            if (bad.Count > 0) { tabs.SelectedIndex = CheckTab; RefreshProblems(); Ui.Warn(this, "Please fix this first:\n\n" + bad[0].Substring(2)); return false; }
            bool enable = false;
            if (s.ModFolder == null) using (SaveDialog d = new SaveDialog(s)) { if (d.ShowDialog(this) != DialogResult.OK) return false; enable = d.Enable; }
            else if (!s.Original && s.ModName == savedTitle) s.ModName = s.Title;      // the mod was named after the scenario: rename both
            try { s.Save(); savedTitle = s.Title; if (enable) EnableInLauncher(s.ModFolder); }
            catch (Exception ex) { Ui.Warn(this, "The scenario could not be saved:\n\n" + ex.Message); return false; }
            RefreshAll(); return true;
        }
        string savedTitle = "";

        void Details()
        {
            if (s.ModFolder == null) { Save(); return; }
            using (SaveDialog d = new SaveDialog(s)) if (d.ShowDialog(this) == DialogResult.OK) Save();
        }

        void ExportScenario()
        {
            if ((s.Dirty || s.ModFolder == null) && !Save()) return;
            ModPackage.ExportWithDialog(this, ModEngine.ReadMod(s.ModDir));
        }

        void ImportScenario()
        {
            if (!CanDiscard()) return;
            foreach (string folder in ModPackage.ImportWithDialog(this, gameDir)) OpenImported(folder);
            ShowStart();
        }

        public void OpenImported(string folder)
        {
            ModInfo m = ModEngine.ReadMod(Path.Combine(Path.Combine(gameDir, "Mods"), folder)); EnableInLauncher(folder);
            if (EditorScenario.Editable(m).Count == 0) { Ui.Say(this, "\"" + m.Name + "\" was imported. There is no scenario in it that can be opened here. It is turned on in the launcher."); return; }
            EditorScenario n = EditorScenario.Open(gameDir, m, EditorScenario.Editable(m)[0]); n.Normalize(); Load0(n);
        }

        void EnableInLauncher(string folder)
        {
            string ini = Path.Combine(gameDir, "San6WPK_EN_Launcher.ini"); List<string> l = new List<string>();
            if (File.Exists(ini)) l.AddRange(File.ReadAllLines(ini)); else l.Add("[Launcher]");
            foreach (string key in new string[] { "ModOrder", "ModsEnabled" })
            {
                int at = l.FindIndex(x => x.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)); string v = at < 0 ? "" : l[at].Substring(key.Length + 1).Trim();
                if (Array.Exists(v.Split('|'), x => string.Equals(x.Trim(), folder, StringComparison.OrdinalIgnoreCase))) continue;
                v = key + "=" + (v.Length > 0 ? v + "|" : "") + folder; if (at < 0) l.Add(v); else l[at] = v;
            }
            File.WriteAllLines(ini, l.ToArray());
        }

        void TestInGame()
        {
            if (!Save()) return;
            try
            {
                ModInfo m = ModEngine.ReadMod(s.ModDir);
                // this scenario, with the ticked mods that only bring portraits
                List<ModInfo> all = Portraits.EnabledMods(gameDir).FindAll(x => x.Errors.Count == 0 && x.Portraits.Count > 0 && x.Scenarios.Count == 0 && x.Added.Count == 0 && x.Patches.Count == 0 && x.Folder != m.Folder); all.Add(m);
                ModEngine.Build(gameDir, "San6WPK_EN.exe", all, gameDir, null, s.Wide);
                ProcessStartInfo i = new ProcessStartInfo(Path.Combine(gameDir, ModEngine.ModExe)); i.WorkingDirectory = gameDir; i.UseShellExecute = false; Process.Start(i);
            }
            catch (Exception ex) { Ui.Warn(this, "The game could not be started with this scenario:\n\n" + ex.Message + "\n\nIf the game is still running, close it and try again."); }
        }

        // used by the automatic window tests
        public void Demo(int tab, int city) { map.Selected = city; tabs.SelectedIndex = tab; RefreshAll(); }
        public EditorScenario Current { get { return s; } }
    }

    static class EditorProgram
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            string dir = args.Length > 0 && Directory.Exists(args[0]) ? args[0] : AppDomain.CurrentDomain.BaseDirectory;
            if (!File.Exists(Path.Combine(dir, "San6WPK_EN.exe"))) { MessageBox.Show("Put the scenario editor into the game folder (next to San6WPK_EN.exe) and start it there.", "Scenario Editor", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            GameArt.Dir = dir;
            try { Application.Run(new EditorForm(dir)); }
            catch (Exception ex) { MessageBox.Show(ex.ToString(), "Scenario Editor", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }
    }
}
