// San6WPK_SaveManager.cs
// Save file manager of the English launcher: lists the game's save files with their details, deletes them, and
// exports/imports them as one .zip file. Files on both sides can be compared before anything is replaced.
//
// The game's files in Documents\KOEI\35th\(game name):
//   SAVEDA01-10.S6  632834 bytes  campaign saves (74-byte header with a text label, then the scenario tables)
//   SAVEDA11-13.S6      64 bytes  Tactical Simulation progress (40-byte label, then six numbers)
//   NBDATA.S6        65000 bytes  100 created officers     NIDATA.S6  1496 bytes  44 created treasures
//   RECDATA.S6          16 bytes  one bit per event unlocked in the Historical Event Collection (100 events)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace San6Launcher
{
    enum SaveKind { Campaign, Tactical, Data, Other }

    /// One save file, from the save folder or from a package.
    sealed class SaveFile
    {
        public string Name;                 // canonical file name, e.g. SAVEDA02.S6
        public readonly string DiskName;    // the same as spelled on disk; Steam Cloud may care about upper and lower case
        public SaveKind Kind; public int Slot;
        public byte[] Bytes; public DateTime Time;
        public string Title, Problem;       // Problem: why the file is not usable, or null
        public DateTime Saved;              // when the game wrote it (from its label), otherwise the file time
        public readonly List<KeyValuePair<string, string>> Details = new List<KeyValuePair<string, string>>();

        const int CampaignSize = 632834, HeaderSize = 74;
        static readonly CultureInfo inv = CultureInfo.InvariantCulture;
        static readonly Encoding jis = Encoding.GetEncoding(932);

        public static string FileName(int slot) { return string.Format("SAVEDA{0:D2}.S6", slot); }

        /// Kind and slot by file name; Other when the game does not use the name.
        public static SaveKind Classify(string name, out int slot)
        {
            slot = 0; Match m = Regex.Match(name, @"^SAVEDA(\d\d)\.S6$", RegexOptions.IgnoreCase);
            if (m.Success) { slot = int.Parse(m.Groups[1].Value); if (slot >= 1 && slot <= 10) return SaveKind.Campaign; if (slot >= 11 && slot <= 13) return SaveKind.Tactical; }
            slot = 0; return Regex.IsMatch(name, @"^(NBDATA|NIDATA|RECDATA)\.S6$", RegexOptions.IgnoreCase) ? SaveKind.Data : SaveKind.Other;
        }

        public SaveFile(string name, byte[] bytes, DateTime time, List<ModInfo> mods)
        {
            Bytes = bytes; Time = Saved = time; DiskName = name; Kind = Classify(name, out Slot); Name = Kind == SaveKind.Other ? name : name.ToUpperInvariant(); Title = Name;
            try
            {
                if (Kind == SaveKind.Campaign) ReadCampaign(mods);
                else if (Kind == SaveKind.Tactical) ReadTactical();
                else if (Kind == SaveKind.Data) ReadData();
                else Add("About", "A leftover or backup copy. The game never opens it.");
            }
            catch (Exception) { Problem = "This file is damaged."; }
            if (Problem != null) { Details.Clear(); Add("Problem", Problem); }
            else if (Kind != SaveKind.Other) Add("Saved", Saved.ToString("d MMM yyyy, HH:mm", inv));
            Add("File", Name + ", " + (bytes.Length >= 10240 ? (bytes.Length / 1024).ToString("N0", inv) + " KB" : bytes.Length.ToString("N0", inv) + " bytes"));
        }

        void Add(string k, string v) { Details.Add(new KeyValuePair<string, string>(k, v)); }
        public string Detail(string k) { foreach (KeyValuePair<string, string> d in Details) if (d.Key == k) return d.Value; return ""; }

        public string SlotText { get { return Kind == SaveKind.Campaign ? "Slot " + Slot : Kind == SaveKind.Tactical ? "Slot " + (Slot - 10) : Title; } }

        public bool SameAs(SaveFile o)
        {
            if (o == null || o.Bytes.Length != Bytes.Length) return false;
            for (int i = 0; i < Bytes.Length; i++) if (Bytes[i] != o.Bytes[i]) return false;
            return true;
        }

        static string Text(byte[] b, int at, int max) { int n = 0; while (n < max && b[at + n] != 0) n++; return jis.GetString(b, at, n); }

        void ReadDate(string label)
        {
            Match m = Regex.Match(label, @"(\d{4})/ ?(\d{1,2})/ ?(\d{1,2}) +(\d{1,2}): ?(\d{1,2})(?:: ?(\d{1,2}))?\s*$"); DateTime t;
            if (m.Success && DateTime.TryParse(string.Format("{0}-{1}-{2} {3}:{4}:{5}", m.Groups[1], m.Groups[2], m.Groups[3], m.Groups[4], m.Groups[5], m.Groups[6].Success ? m.Groups[6].Value : "0"), inv, DateTimeStyles.None, out t)) Saved = t;
        }

        // ---------- campaign ----------

        static int Get(byte[] b, string table, string field, int i) { return ModEngine.GetField(b, ModEngine.Field(table, field), i); }

        /// A save of the mode with 51 factions has a block with the additional factions behind the usual data.
        public bool Wide { get { return Kind == SaveKind.Campaign && Bytes.Length == CampaignSize + Factions51.BlockSize; } }

        /// The same save for the folder of the 51 factions mode, which only loads the longer kind.
        public SaveFile Widened()
        {
            if (Kind != SaveKind.Campaign || Wide) return this;
            byte[] b = new byte[CampaignSize + Factions51.BlockSize]; Array.Copy(Bytes, b, Bytes.Length); return new SaveFile(DiskName, b, Time, new List<ModInfo>());
        }

        void ReadCampaign(List<ModInfo> mods)
        {
            if (Bytes.Length != CampaignSize && !Wide || Encoding.ASCII.GetString(Bytes, 0, 13) != "SAN6VERSION01") { Problem = "This is not a save file of this game."; return; }
            string label = Text(Bytes, 14, 60); ReadDate(label);
            byte[] b = new byte[ModEngine.ScenarioSize]; Array.Copy(Bytes, HeaderSize, b, 0, b.Length); int count = Factions51.Stock;
            if (Wide && BitConverter.ToInt32(Bytes, CampaignSize) == Factions51.Magic) { b = ModEngine.Widen(b); Array.Copy(Bytes, CampaignSize, b, ModEngine.ScenarioSize, Factions51.BlockSize); count = Factions51.Count; }
            int year = BitConverter.ToInt16(b, 0), month = BitConverter.ToInt16(b, 2), camp = Array.IndexOf(ModEngine.CampaignFiles, (int)BitConverter.ToInt16(b, 4)),
                me = BitConverter.ToInt16(b, 6), key = BitConverter.ToUInt16(b, 8);
            string scenario = camp < 0 ? "?" : (camp + 1) + ". " + EditorData.Scenarios[camp];
            if (key != 0 && camp >= 0 && key == ModEngine.OriginalKey(ModEngine.CampaignFiles[camp])) scenario += " (changed by a mod)";
            else if (key != 0)
            {
                string t = null; foreach (ModInfo m in mods) foreach (NewScenario s in m.Added) if (ModEngine.ScenarioKey(m.Folder + "/" + s.File) == key) t = s.Title;
                scenario = (t ?? "Added scenario (mod not installed)") + (camp < 0 ? "" : ", based on " + EditorData.Scenarios[camp]);
            }
            string ruler = "?"; int cities = 0, officers = 0, factions = 0;
            if (me >= 0 && me < count)
            {
                int o = Get(b, "Faction", "Ruler", me); if (o >= 0 && o < 650) ruler = OfficerName(b, 0x17D04 + 650 * o, o);
                for (int c = 0; c < 51; c++) if (Get(b, "City", "Owner", c) == me) cities++;
                for (int i = 0; i < 650; i++) if (Get(b, "Officer", "Status", i) == 0 && Get(b, "Officer", "Force", i) == me) officers++;
            }
            bool[] has = new bool[count]; for (int c = 0; c < 51; c++) { int f = Get(b, "City", "Owner", c); if (f >= 0 && f < count) has[f] = true; }
            for (int f = 0; f < count; f++) if (has[f] && Factions51.IsRuler(f)) factions++;
            Title = ruler + ", " + year + "/" + month;
            Add("Ruler", ruler); Add("Game date", year + "/" + month); Add("Scenario", scenario);
            Match p = Regex.Match(label, @"\b(\d)-player"); if (p.Success && p.Groups[1].Value != "1") Add("Players", p.Groups[1].Value);
            if (me >= 0 && me < count)
            {
                int cap = Get(b, "Faction", "Capital", me); if (cap >= 0 && cap < 51) Add("Capital", EditorData.Cities[cap]);
                Add("Cities", cities + " of 51"); Add("Officers", officers.ToString(inv));
                Add("Gold", Get(b, "Faction", "Gold", me).ToString("N0", inv)); Add("Food", Get(b, "Faction", "Food", me).ToString("N0", inv));
            }
            Add("Rulers left", factions.ToString(inv));
        }

        /// English name of an officer record. Created officers keep their first letters in the name fields and the rest,
        /// packed five bits per letter, in the hidden Reading field (see tools\asm\names.s of the translation patch).
        static string OfficerName(byte[] b, int at, int index)
        {
            if (index >= 0 && index < 550) return EditorData.Officers[index];
            string[] part = { Text(b, at, 5), Text(b, at + 6, 5) }; int r = at + 18; bool packed = b[r] >= 0x80 && b[r] <= 0x9F && b[r + 10] == 0;
            for (int i = 1; i < 10; i++) if (b[r + i] < 0x80) packed = false;
            if (packed)
            {
                List<int> code = new List<int>(); code.Add(b[r] & 31); int acc = 0, bits = 0;
                for (int i = 1; i < 10; i++) { acc = (acc << 7 | b[r + i] & 127) & 0xFFFF; bits += 7; while (bits >= 5) { bits -= 5; code.Add(acc >> bits & 31); } }
                int k = 0; bool upper = false;
                foreach (int c in code)
                {
                    if (c == 0) { if (++k > 1) break; upper = false; continue; }
                    if (c == 30) { upper = true; continue; }
                    char ch = c <= 26 ? (char)((upper ? 'A' : 'a') + c - 1) : c == 27 ? '\'' : c == 28 ? '-' : ' '; upper = false; part[k] += ch;
                }
            }
            return (part[0] + " " + part[1]).Trim();
        }

        // ---------- the small files ----------

        void ReadTactical()
        {
            if (Bytes.Length != 64) { Problem = "This is not a save file of this game."; return; }
            string label = Text(Bytes, 0, 40); ReadDate(label);
            string battle = Regex.Replace(label, @"\s+\d{4}/.*$", "").Trim(); int n = BitConverter.ToInt32(Bytes, 44);
            if (battle.Length == 0 || n < 0 || n > 100) { Problem = "This save is damaged and can freeze the Load menu."; return; }
            Title = battle == "Ending" ? "Campaign finished" : battle; Add(battle == "Ending" ? "Progress" : "Next battle", Title);
        }

        void ReadData()
        {
            List<string> names = new List<string>();
            if (Name == "NBDATA.S6")
            {
                Title = "Created officers"; if (Bytes.Length != 65000) { Problem = "This is not a file of this game."; return; }
                for (int i = 0; i < 100; i++) if (!Text(Bytes, i * 650, 5).StartsWith("武将")) names.Add(OfficerName(Bytes, i * 650, -1));      // unused entries are called 武将00, 武将01...
            }
            else if (Name == "NIDATA.S6")
            {
                Title = "Created treasures"; if (Bytes.Length != 1496) { Problem = "This is not a file of this game."; return; }
                for (int i = 0; i < 44; i++) { string t = Text(Bytes, i * 34, 14); if (!t.StartsWith("アイテム")) names.Add(t); }
            }
            else
            {
                Title = "Unlocked events"; if (Bytes.Length != 16) { Problem = "This is not a file of this game."; return; }
                List<int> have = new List<int>(); for (int i = 0; i < EditorData.Events.Length; i++) if ((Bytes[i >> 3] >> (i & 7) & 1) != 0) have.Add(i);
                Title += " (" + have.Count + " of " + EditorData.Events.Length + ")"; Add("Unlocked", have.Count + " of " + EditorData.Events.Length + " events");
                foreach (int i in have) Add("Event " + (i + 1), EditorData.Events[i]);
                return;
            }
            Add("Created", names.Count.ToString(inv));
            if (names.Count > 0) Add("Names", string.Join(", ", names.GetRange(0, Math.Min(12, names.Count)).ToArray()) + (names.Count > 12 ? "..." : ""));
        }
    }

    // ------------------------------------------------------------------ folder and packages
    static class SaveStore
    {
        public const long CloudLimit = 3000000;      // Steam Cloud space of this game
        const string GameFolder = "三國志Ⅵ with パワーアップキット";

        /// The folder the game saves in. The game asks Windows for it with a Japanese file name; on a PC that is not set to
        /// Japanese, Windows can turn that into other letters, so both spellings are checked and the one in use wins.
        public static string FindFolder()
        {
            string root = Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "KOEI"), "35th"), plain = Path.Combine(root, GameFolder), other = plain;
            try { other = Path.Combine(root, Encoding.Default.GetString(Encoding.GetEncoding(932).GetBytes(GameFolder))); } catch (ArgumentException) { }
            return Newest(other) > Newest(plain) ? other : plain;
        }
        static DateTime Newest(string dir)
        {
            DateTime t = DateTime.MinValue; if (!Directory.Exists(dir)) return t;
            foreach (string f in Directory.GetFiles(dir, "*.S6")) { DateTime x = File.GetLastWriteTime(f); if (x > t) t = x; } return t;
        }

        public static List<SaveFile> List(string dir, List<ModInfo> mods)
        {
            List<SaveFile> l = new List<SaveFile>(); if (!Directory.Exists(dir)) return l;
            foreach (string f in Directory.GetFiles(dir))
                if (string.Equals(Path.GetExtension(f), ".S6", StringComparison.OrdinalIgnoreCase)) l.Add(new SaveFile(Path.GetFileName(f), File.ReadAllBytes(f), File.GetLastWriteTime(f), mods));
            Sort(l); return l;
        }

        static void Sort(List<SaveFile> l) { l.Sort((a, b) => a.Kind != b.Kind ? a.Kind - b.Kind : a.Slot != b.Slot ? a.Slot - b.Slot : string.CompareOrdinal(a.Name, b.Name)); }

        public static void Export(IEnumerable<SaveFile> saves, string path)
        {
            List<ZipItem> l = new List<ZipItem>(); StringBuilder info = new StringBuilder("Save files of Romance of the Three Kingdoms VI with Power Up Kit\r\nTo add them on another PC: launcher, Save Files, Import.\r\n");
            foreach (SaveFile s in saves)
            {
                l.Add(new ZipItem { Name = s.Name, Data = s.Bytes, Time = s.Time }); info.Append("\r\n");
                foreach (KeyValuePair<string, string> d in s.Details) info.Append(d.Key + ": " + d.Value + "\r\n");
            }
            l.Add(new ZipItem { Name = "Contents.txt", Data = new UTF8Encoding(true).GetBytes("\uFEFF" + info), Time = DateTime.Now });
            ModPackage.WriteZip(path, l);
        }

        /// The usable saves of a package (.zip) or of a single save file.
        public static List<SaveFile> ReadPackage(string path, List<ModInfo> mods)
        {
            Dictionary<string, SaveFile> found = new Dictionary<string, SaveFile>(); List<ZipItem> items; int slot;
            if (string.Equals(Path.GetExtension(path), ".zip", StringComparison.OrdinalIgnoreCase)) items = ModPackage.ReadZip(path, n => SaveFile.Classify(n, out slot) != SaveKind.Other);
            else
            {
                if (new FileInfo(path).Length > 1000000) throw new ModException("This is not a save file of this game.");
                items = new List<ZipItem>(); items.Add(new ZipItem { Name = Path.GetFileName(path), Data = File.ReadAllBytes(path), Time = File.GetLastWriteTime(path) });
            }
            foreach (ZipItem i in items)
            {
                string name = i.Name.Substring(i.Name.LastIndexOf('/') + 1); if (SaveFile.Classify(name, out slot) == SaveKind.Other) continue;
                SaveFile s = new SaveFile(name, i.Data, i.Time, mods); if (s.Problem == null && !found.ContainsKey(s.Name)) found.Add(s.Name, s);
            }
            if (found.Count == 0) throw new ModException("No usable save file was found in it.");
            List<SaveFile> l = new List<SaveFile>(found.Values); Sort(l); return l;
        }

        /// Writes a save under the given name. A file that is replaced goes to the Recycle Bin.
        public static void Write(string dir, string name, SaveFile s)
        {
            Directory.CreateDirectory(dir); int slot; if (SaveFile.Classify(name, out slot) == SaveKind.Tactical) name = name.ToLowerInvariant();      // as the game spells them
            foreach (string f in Directory.GetFiles(dir)) if (string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase)) name = Path.GetFileName(f);
            string to = Path.Combine(dir, name), temp = Path.Combine(dir, name + ".importing");
            File.WriteAllBytes(temp, s.Bytes);
            try { if (File.Exists(to)) Recycle(to); File.Move(temp, to); File.SetLastWriteTime(to, s.Time); }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        public static void Recycle(string file)
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(file, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        }

        public static bool GameRunning()
        {
            foreach (string n in new string[] { "San6WPK", "San6WPK_EN", "San6WPK_MOD" }) if (Process.GetProcessesByName(n).Length > 0) return true;
            return false;
        }

        /// Steam only accepts deleted files while it sees the game (here: the launcher) running.
        public static bool StartedBySteam()
        {
            foreach (string v in new string[] { "SteamAppId", "SteamGameId", "SteamClientLaunch" }) if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(v))) return true;
            return false;
        }
    }

    // ------------------------------------------------------------------ import plan (no window, so it can be tested)
    enum ImportAction { Skip, Own, Free }

    sealed class ImportItem
    {
        public SaveFile New, Old, Twin;      // Old: file with the same name here; Twin: identical file here, in any slot
        public ImportAction Action; public string Target;

        /// Unlocked events can be combined: every event that either file has. Null for other files, or if nothing would be gained.
        public byte[] Combined
        {
            get
            {
                if (Old == null || New.Name != "RECDATA.S6" || Old.Problem != null) return null;
                byte[] b = (byte[])Old.Bytes.Clone(); bool more = false;
                for (int i = 0; i < b.Length; i++) { if ((New.Bytes[i] & ~b[i]) != 0) more = true; b[i] |= New.Bytes[i]; }
                return more ? b : null;
            }
        }
    }

    sealed class ImportPlan
    {
        public readonly List<ImportItem> Items = new List<ImportItem>(); readonly List<SaveFile> here;

        public ImportPlan(List<SaveFile> package, List<SaveFile> here)
        {
            this.here = here;
            foreach (SaveFile s in package)
            {
                ImportItem i = new ImportItem(); i.New = s; i.Old = here.Find(x => x.Name == s.Name); i.Twin = here.Find(x => x.Kind == s.Kind && x.SameAs(s) && (s.Kind != SaveKind.Data || x.Name == s.Name)); Items.Add(i);
                i.Action = i.Twin != null ? ImportAction.Skip : i.Old == null ? ImportAction.Own : ImportAction.Free;
            }
            Update(); foreach (ImportItem i in Items) if (i.Action == ImportAction.Free && i.Target == null) i.Action = ImportAction.Skip;      // nothing is ever replaced unless chosen
            Update();
        }

        /// The name the item would get in the next free slot of its kind, or null.
        public string FreeSlot(ImportItem item)
        {
            if (item.New.Kind == SaveKind.Data) return item.Combined != null ? item.New.Name : null;
            int from = item.New.Kind == SaveKind.Campaign ? 1 : 11, to = item.New.Kind == SaveKind.Campaign ? 10 : 13;
            for (int n = from; n <= to; n++)
            {
                string name = SaveFile.FileName(n); bool taken = here.Exists(x => x.Name == name);
                foreach (ImportItem i in Items)
                {
                    if (i == item) continue;
                    if (i.Action == ImportAction.Own && i.New.Name == name) taken = true;
                    if (i.Action == ImportAction.Free && Items.IndexOf(i) < Items.IndexOf(item) && i.Target == name) taken = true;
                }
                if (!taken) return name;
            }
            return null;
        }

        public void Update()
        {
            foreach (ImportItem i in Items) i.Target = i.Action == ImportAction.Own ? i.New.Name : null;
            foreach (ImportItem i in Items) if (i.Action == ImportAction.Free) i.Target = FreeSlot(i);
        }

        public int Count { get { int n = 0; foreach (ImportItem i in Items) if (i.Target != null) n++; return n; } }
        /// An item that should go to a free slot although none is left.
        public ImportItem Stuck { get { return Items.Find(i => i.Action != ImportAction.Skip && i.Target == null); } }

        public void Run(string dir) { foreach (ImportItem i in Items) if (i.Target != null) SaveStore.Write(dir, i.Target, i.Action == ImportAction.Free && i.Combined != null ? new SaveFile(i.New.Name, i.Combined, DateTime.Now, new List<ModInfo>()) : i.New); }
    }

    // ------------------------------------------------------------------ windows
    sealed class SaveTree : TreeView
    {
        // Windows ticks the box without telling the program when it is double-clicked
        protected override void WndProc(ref Message m) { if (m.Msg == 0x203) m.Msg = 0x201; base.WndProc(ref m); }
    }

    sealed class SavesForm : Form
    {
        readonly string gameDir, usual; string dir; readonly ComboBox section = new ComboBox(); List<SaveFile> files = new List<SaveFile>();
        readonly SaveTree tree = new SaveTree(); readonly ListView info = new ListView(); readonly Label cloud = new Label(); readonly Button export, delete; bool busy;
        static readonly string[] kinds = { "Campaign saves", "Tactical Simulation", "Created officers, treasures and unlocked events", "Other files" };

        public SavesForm(string gameDir, string dir)
        {
            this.gameDir = gameDir; this.dir = usual = dir;
            Text = "Save Files"; Font = new Font("Segoe UI", 9f); ClientSize = new Size(900, 470); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            Label top = new Label(); top.Text = "Tick the saves you want to export or delete. Tick a heading to select everything under it."; top.SetBounds(12, 10, 540, 18); Controls.Add(top);
            Label sl = new Label(); sl.Text = "Saves of"; sl.SetBounds(610, 10, 56, 18); Controls.Add(sl);
            section.DropDownStyle = ComboBoxStyle.DropDownList; section.Items.Add("the normal game"); section.Items.Add("the 51 factions mode"); section.SetBounds(668, 6, 220, 23); section.SelectedIndex = 0; Controls.Add(section);
            section.SelectedIndexChanged += delegate { this.dir = Wide ? Factions51.SaveFolder : usual; Reload(null); };
            // Windows measures every line with the list's font: a bold line in a list with a normal font is cut off
            tree.CheckBoxes = true; tree.HideSelection = false; tree.ShowLines = false; tree.FullRowSelect = true; tree.SetBounds(12, 32, 390, 350); tree.Font = new Font(Font, FontStyle.Bold); Controls.Add(tree);
            info.View = View.Details; info.HeaderStyle = ColumnHeaderStyle.None; info.FullRowSelect = true; info.ShowItemToolTips = true; info.Columns.Add("", 92); info.Columns.Add("", 362); info.SetBounds(412, 32, 476, 350); Controls.Add(info);
            cloud.SetBounds(12, 390, 876, 34); Controls.Add(cloud);
            Make("Import...", 12, delegate { Import(); }); export = Make("Export...", 102, delegate { Export(); }); delete = Make("Delete", 192, delegate { Delete(); });
            Make("Open Folder", 282, delegate { if (Directory.Exists(dir)) Process.Start("explorer.exe", "\"" + dir + "\""); }); Button close = Make("Close", 804, null); close.DialogResult = DialogResult.Cancel; CancelButton = close;
            tree.AfterCheck += delegate(object o, TreeViewEventArgs e)
            {
                if (busy) return; busy = true;
                foreach (TreeNode n in e.Node.Nodes) n.Checked = e.Node.Checked;
                if (e.Node.Parent != null) { bool all = true; foreach (TreeNode n in e.Node.Parent.Nodes) all &= n.Checked; e.Node.Parent.Checked = all; }
                busy = false; UpdateButtons();
            };
            tree.AfterSelect += delegate { ShowInfo(); };
            Reload(null);
        }

        Button Make(string t, int x, EventHandler h) { Button b = new Button(); b.Text = t; b.SetBounds(x, 432, 84, 26); b.UseVisualStyleBackColor = true; if (h != null) b.Click += h; Controls.Add(b); return b; }

        bool Wide { get { return section.SelectedIndex == 1; } }
        /// Shows the saves of the mode the player uses.
        public void ShowMode(bool wide) { section.SelectedIndex = wide ? 1 : 0; }

        public void Reload(string select)
        {
            files = SaveStore.List(dir, ModEngine.FindMods(gameDir)); long size = 0, campaign = 632834; foreach (SaveFile f in files) size += f.Bytes.Length;
            tree.BeginUpdate(); tree.Nodes.Clear(); TreeNode sel = null;
            for (int k = 0; k < 4; k++)
            {
                List<SaveFile> l = files.FindAll(x => (int)x.Kind == k); if (l.Count == 0 && (k > 1 || Wide && k > 0)) continue;
                TreeNode g = tree.Nodes.Add(kinds[k] + (k == 0 ? " (" + l.Count + " of 10 slots)" : k == 1 ? " (" + l.Count + " of 3 slots)" : ""));
                foreach (SaveFile f in l)
                {
                    TreeNode n = g.Nodes.Add((k < 2 ? f.SlotText + ":  " + f.Title : f.Title) + (f.Problem != null ? "  (damaged)" : k < 2 ? "   -   saved " + f.Saved.ToString("d MMM yyyy", CultureInfo.InvariantCulture) : "")); n.NodeFont = Font;
                    n.Tag = f; if (f.Problem != null) n.ForeColor = Color.Firebrick; if (f.Name == select || sel == null) sel = n;
                }
            }
            tree.ExpandAll(); tree.EndUpdate(); if (sel != null) { tree.SelectedNode = sel; if (tree.Nodes.Count > 0) tree.Nodes[0].EnsureVisible(); }
            long room = SaveStore.CloudLimit - size;
            cloud.Text = files.Count == 0 ? "No save files yet. The game keeps them in:\n" + dir
                : string.Format(CultureInfo.InvariantCulture, "Steam Cloud: {0:0.00} of about {1:0} MB used. ", size / 1e6, SaveStore.CloudLimit / 1e6) + (room < 0 ? "Too much: Steam cannot sync everything and shows an error. Export and delete a save to fix this."
                    : room < campaign ? "No room for another campaign save. A further one would cause a sync error." : "Room for " + room / campaign + " more campaign save" + (room / campaign == 1 ? "." : "s."));
            if (Wide)
            {
                cloud.Text = (files.Count == 0 ? "No saves of the 51 factions mode yet. " : "") + "These saves are not in the Steam Cloud, so there is no space limit, but they are only on this PC.\nThey only load while \"51 factions\" is ticked in the Mods window. Created officers and unlocked events are shared with the normal game.";
                room = 0;
            }
            cloud.ForeColor = room < 0 ? Color.Firebrick : SystemColors.ControlText;
            ShowInfo(); UpdateButtons();
        }

        void ShowInfo()
        {
            info.Items.Clear(); SaveFile f = tree.SelectedNode == null ? null : tree.SelectedNode.Tag as SaveFile; if (f == null || !files.Contains(f)) return;
            foreach (KeyValuePair<string, string> d in f.Details) { ListViewItem i = new ListViewItem(new string[] { d.Key, d.Value }); i.ToolTipText = d.Value; info.Items.Add(i); }
        }

        List<SaveFile> Ticked() { List<SaveFile> l = new List<SaveFile>(); foreach (TreeNode g in tree.Nodes) foreach (TreeNode n in g.Nodes) if (n.Checked) l.Add((SaveFile)n.Tag); return l; }
        void UpdateButtons() { export.Enabled = delete.Enabled = Ticked().Count > 0; }
        static string Names(List<SaveFile> l) { List<string> s = new List<string>(); foreach (SaveFile f in l) s.Add(f.Kind == SaveKind.Campaign || f.Kind == SaveKind.Tactical ? (f.Kind == SaveKind.Tactical ? "Tactical Simulation " : "") + f.SlotText + ": " + f.Title : f.Title); return string.Join("\n", s.ToArray()); }

        bool Busy()
        {
            if (!SaveStore.GameRunning()) return false;
            MessageBox.Show(this, "Close the game first.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information); return true;
        }

        void Delete()
        {
            List<SaveFile> l = Ticked(); if (l.Count == 0 || Busy()) return;
            if (MessageBox.Show(this, "Delete " + (l.Count == 1 ? "this file" : "these " + l.Count + " files") + "?\n\n" + Names(l) + "\n\nThey go to the Recycle Bin."
                + (SaveStore.StartedBySteam() || Wide ? "" : "\n\nThe launcher was not started from Steam, so Steam may bring deleted saves back. Start it from Steam to delete them for good."),
                Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            try { foreach (SaveFile f in l) SaveStore.Recycle(Path.Combine(dir, f.DiskName)); }
            catch (Exception ex) { MessageBox.Show(this, "Not everything could be deleted:\n\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            Reload(null);
        }

        void Export()
        {
            List<SaveFile> l = Ticked(), good = l.FindAll(f => f.Problem == null && f.Kind != SaveKind.Other);
            if (good.Count == 0) { MessageBox.Show(this, "The ticked files are damaged or not used by the game, so there is nothing to export.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Title = "Export"; d.Filter = "Save package (*.zip)|*.zip"; d.DefaultExt = "zip"; d.FileName = "RTK6 saves " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".zip"; d.RestoreDirectory = true;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { SaveStore.Export(good, d.FileName); }
                catch (Exception ex) { MessageBox.Show(this, "The file could not be saved:\n\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                MessageBox.Show(this, good.Count + (good.Count == 1 ? " file" : " files") + " saved in " + Path.GetFileName(d.FileName) + "." + (good.Count < l.Count ? "\n\nDamaged files and files the game does not use were left out." : ""), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        void Import()
        {
            if (Busy()) return;
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "Import"; d.Filter = "Save package or save file (*.zip, *.S6)|*.zip;*.S6"; d.RestoreDirectory = true;
                if (d.ShowDialog(this) == DialogResult.OK) Import(d.FileName);
            }
        }

        public void Import(string path)
        {
            try
            {
                List<SaveFile> pack = SaveStore.ReadPackage(path, ModEngine.FindMods(gameDir));
                if (Wide)
                {
                    pack = pack.FindAll(f => f.Kind == SaveKind.Campaign).ConvertAll(f => f.Widened());
                    if (pack.Count == 0) throw new ModException("There is no campaign save in it. Everything else is imported under \"the normal game\".");
                }
                else
                {
                    pack.RemoveAll(f => f.Wide);
                    if (pack.Count == 0) throw new ModException("This is a save of the 51 factions mode. Choose \"the 51 factions mode\" at the top right first.");
                }
                ImportPlan plan = new ImportPlan(pack, SaveStore.List(dir, ModEngine.FindMods(gameDir)));
                using (ImportForm f = new ImportForm(plan, Path.GetFileName(path)))
                {
                    if (f.ShowDialog(this) != DialogResult.OK || Busy()) return;
                    plan.Run(dir);
                }
                ImportItem first = plan.Items.Find(i => i.Target != null); Reload(first == null ? null : first.Target);
            }
            catch (Exception ex) { MessageBox.Show(this, "The file could not be imported:\n\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); Reload(null); }
        }
    }

    /// Shows every save of a package next to the one on this PC and asks what to do with it.
    sealed class ImportForm : Form
    {
        readonly ImportPlan plan; readonly ListView list = new ListView(), compare = new ListView(); readonly RadioButton skip = new RadioButton(), own = new RadioButton(), free = new RadioButton(); readonly Button ok = new Button(); readonly Label note = new Label(); bool busy;

        public ImportForm(ImportPlan plan, string file)
        {
            this.plan = plan;
            Text = "Import - " + file; Font = new Font("Segoe UI", 9f); ClientSize = new Size(760, 560); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            list.View = View.Details; list.FullRowSelect = true; list.HideSelection = false; list.MultiSelect = false; list.Columns.Add("In the package", 290); list.Columns.Add("What happens", 420); list.SetBounds(12, 12, 736, 170); Controls.Add(list);
            compare.View = View.Details; compare.FullRowSelect = true; compare.ShowItemToolTips = true; compare.HeaderStyle = ColumnHeaderStyle.Nonclickable; compare.Columns.Add("", 100); compare.Columns.Add("On this PC", 306); compare.Columns.Add("In the package", 306); compare.SetBounds(12, 192, 736, 236); Controls.Add(compare);
            int y = 436; foreach (RadioButton r in new RadioButton[] { skip, own, free }) { r.SetBounds(14, y, 560, 22); y += 24; Controls.Add(r); r.CheckedChanged += delegate { Choose(); }; }
            note.SetBounds(14, 516, 550, 34); note.ForeColor = Color.Firebrick; Controls.Add(note);
            ok.Text = "Import"; ok.SetBounds(574, 522, 84, 26); ok.DialogResult = DialogResult.OK; Button cancel = new Button(); cancel.Text = "Cancel"; cancel.SetBounds(664, 522, 84, 26); cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(ok); Controls.Add(cancel); AcceptButton = ok; CancelButton = cancel;
            foreach (ImportItem i in plan.Items) { ListViewItem v = new ListViewItem(new string[] { i.New.Kind == SaveKind.Data ? i.New.Title : (i.New.Kind == SaveKind.Tactical ? "Tactical " : "") + i.New.SlotText + ":  " + i.New.Title, "" }); v.Tag = i; list.Items.Add(v); }
            list.SelectedIndexChanged += delegate { ShowItem(); };
            int start = Math.Max(0, plan.Items.FindIndex(i => i.Old != null && i.Twin == null)); list.Items[start].Selected = true; RefreshList(); ShowItem();
        }

        ImportItem Current { get { return list.SelectedItems.Count == 0 ? null : (ImportItem)list.SelectedItems[0].Tag; } }

        static string SlotName(string file) { int s; SaveKind k = SaveFile.Classify(file, out s); return k == SaveKind.Tactical ? "slot " + (s - 10) : "slot " + s; }

        void RefreshList()
        {
            foreach (ListViewItem v in list.Items)
            {
                ImportItem i = (ImportItem)v.Tag; bool data = i.New.Kind == SaveKind.Data;
                v.SubItems[1].Text = i.Action == ImportAction.Skip ? (i.Twin != null ? "Nothing: already on this PC" + (data ? "" : " (" + SlotName(i.Twin.Name) + ")") : i.Old != null ? "Nothing: the one on this PC is kept" : "Nothing: not imported")
                    : i.Target == null ? "No free slot left!" : i.Action == ImportAction.Free ? (data ? "Combined: adds the events you do not have yet" : "Goes into free " + SlotName(i.Target))
                    : i.Old != null ? "REPLACES the one on this PC" + (data ? "" : " in " + SlotName(i.Target)) : data ? "Imported" : "Goes into " + SlotName(i.Target);
                v.ForeColor = i.Action != ImportAction.Skip && i.Target == null || i.Action == ImportAction.Own && i.Old != null ? Color.Firebrick : i.Action == ImportAction.Skip ? SystemColors.GrayText : SystemColors.ControlText;
            }
            int n = plan.Count; ok.Text = n == 0 ? "Import" : "Import " + n; ok.Enabled = n > 0 && plan.Stuck == null;
            note.Text = plan.Stuck != null ? "There is no free slot left. Choose something else for the save marked red." : "";
        }

        void ShowItem()
        {
            ImportItem i = Current; compare.Items.Clear(); if (i == null) return;
            SaveFile old = i.Old ?? i.Twin; busy = true;
            List<string> keys = new List<string>(); foreach (KeyValuePair<string, string> d in i.New.Details) keys.Add(d.Key);
            if (old != null) for (int k = 0; k < old.Details.Count; k++) if (!keys.Contains(old.Details[k].Key)) keys.Insert(Math.Min(k, keys.Count), old.Details[k].Key);
            List<string> events = keys.FindAll(x => x.StartsWith("Event "));      // by number
            if (events.Count > 0) { int at = keys.IndexOf(events[0]); keys.RemoveAll(x => x.StartsWith("Event ")); events.Sort((x, z) => int.Parse(x.Substring(6)) - int.Parse(z.Substring(6))); keys.InsertRange(at, events); }
            foreach (string k in keys)
            {
                string a = old == null ? "" : old.Detail(k), b = i.New.Detail(k); bool differ = old != null && a != b;
                if (k == "Saved" && old != null) { if (old.Saved > i.New.Saved) a += "  (newer)"; else if (old.Saved < i.New.Saved) b += "  (newer)"; }
                ListViewItem v = new ListViewItem(new string[] { k, a, b }); v.ToolTipText = a + "\n" + b; if (differ) v.Font = new Font(Font, FontStyle.Bold); compare.Items.Add(v);
            }
            if (old == null) compare.Items.Insert(0, new ListViewItem(new string[] { "", "(this slot is empty)", "" }));
            bool data = i.New.Kind == SaveKind.Data; string slot = data ? "" : " " + SlotName(i.New.Name), next = null;
            { ImportAction was = i.Action; i.Action = ImportAction.Free; plan.Update(); next = i.Target; i.Action = was; plan.Update(); }
            bool same = i.Old != null && i.Old.SameAs(i.New);
            skip.Text = i.Old != null ? "Keep the one on this PC" : "Don't import this one";
            own.Text = i.Old != null ? "Replace the one on this PC (it goes to the Recycle Bin)" : data ? "Import it" : "Import it into" + slot;
            free.Text = data ? "Combine both: keep every event that either one has" : next == null ? "Keep both: no free slot left" : (i.Old != null ? "Keep both: import it into free " : "Import it into free ") + SlotName(next);
            own.Enabled = !same; free.Visible = (!data || next != null) && !(i.Old == null && next == i.New.Name); free.Enabled = next != null;
            skip.Checked = i.Action == ImportAction.Skip; own.Checked = i.Action == ImportAction.Own; free.Checked = i.Action == ImportAction.Free; busy = false;
        }

        void Choose()
        {
            if (busy || Current == null) return;
            Current.Action = own.Checked ? ImportAction.Own : free.Checked ? ImportAction.Free : ImportAction.Skip; plan.Update(); RefreshList();
        }
    }
}
