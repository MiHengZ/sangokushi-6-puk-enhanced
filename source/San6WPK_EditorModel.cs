// San6WPK_EditorModel.cs
// The scenario being edited, and the operations the editor offers on it. Every operation keeps the rules all stock
// scenarios follow: serving officers stand in a city of their own faction, a ruler sits in the capital and is its
// prefect, prefects serve in their city. Linked lists and checksums are left to ModEngine.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace San6Launcher
{
    sealed class EditorScenario
    {
        public const int Officers = 650, NamedOfficers = 550, Cities = 51, RealCities = 45, Factions = Factions51.Count, PlayableFactions = Factions51.Rulers, Items = 80;
        public const int Serving = 0, Free = 1, Undiscovered = 2, NotYet = 3, Captive = 4, Dead = 5;

        public string GameDir, Title = "New Scenario";
        public int BaseFile = 1;
        public bool Original;      // changes the game's own scenario BaseFile (SNDATAnn.txt) instead of adding one (NEW_*.txt)
        public byte[] Stock, B;
        public bool Dirty;
        string emperorText = "";   // the full name of an emperor of one's own; the scenario itself only holds the first letters
        public int Flags;          // ModEngine.NoEvents, NoIntro, Ageless
        // where it is stored
        public string ModFolder, FileName, ModName = "", Author = "", Description = "", Version = "1.0";

        static readonly Dictionary<string, FieldDef> cache = new Dictionary<string, FieldDef>();
        static FieldDef F(string t, string n)
        {
            FieldDef f; string k = t + "|" + n;
            if (!cache.TryGetValue(k, out f)) cache[k] = f = ModEngine.Field(t, n);
            return f;
        }
        int Get(string t, int i, string n) { return ModEngine.GetField(B, F(t, n), i); }
        void Set(string t, int i, string n, int v)
        {
            if (Get(t, i, n) == v) return;
            ModEngine.SetField(B, F(t, n), i, v); Dirty = true;
        }
        public int Off(int i, string n) { return Get("Officer", i, n); }
        public void SetOff(int i, string n, int v) { Set("Officer", i, n, v); }
        public int City(int i, string n) { return Get("City", i, n); }
        public void SetCity(int i, string n, int v) { Set("City", i, n, v); }
        public int Fac(int i, string n) { return Get("Faction", i, n); }
        public void SetFac(int i, string n, int v) { Set("Faction", i, n, v); }
        public int Item(int i, string n) { return Get("Item", i, n); }
        public void SetItem(int i, string n, int v) { Set("Item", i, n, v); }
        public int Year { get { return Get("Scenario", 0, "Year"); } set { Set("Scenario", 0, "Year", value); } }
        public int Month { get { return Get("Scenario", 0, "Month"); } set { Set("Scenario", 0, "Month", value); } }

        // ---------- loading and saving ----------

        public static EditorScenario New(string gameDir, int baseFile, string title)
        {
            EditorScenario s = new EditorScenario();
            s.GameDir = gameDir; s.BaseFile = baseFile; s.Title = title;
            s.Stock = ModEngine.Widen(ModEngine.ReadStock(gameDir, baseFile));      // room for 51 factions; only used ones are saved
            s.B = (byte[])s.Stock.Clone();
            return s;
        }

        public static string OriginalTitle(int file) { return EditorData.Scenarios[Array.IndexOf(ModEngine.CampaignFiles, file)]; }

        /// One of the ten scenarios of the game, to be changed.
        public static EditorScenario NewOriginal(string gameDir, int file) { EditorScenario s = New(gameDir, file, OriginalTitle(file)); s.Original = true; return s; }

        /// Everything in a mod that can be edited: the scenarios it adds and the original ones it changes.
        public static List<NewScenario> Editable(ModInfo m)
        {
            List<NewScenario> l = new List<NewScenario>(m.Added);
            foreach (int f in ModEngine.CampaignFiles) { NewScenario n; if (m.Originals.TryGetValue(f, out n)) { n.Title = OriginalTitle(f); l.Add(n); } }
            return l;
        }
        public static bool IsOriginal(ModInfo m, NewScenario n) { return m.Originals.ContainsValue(n); }

        public static EditorScenario Open(string gameDir, ModInfo mod, NewScenario n)
        {
            EditorScenario s = New(gameDir, n.Base, n.Title); s.Original = IsOriginal(mod, n);
            ModEngine.ApplyAll(s.B, n.Changes); s.Flags = n.Flags; s.emperorText = n.Emperor; if (n.Emperor.Length > 0 && s.EmperorKind < OtherEmperor) s.SetOtherEmperor(n.Emperor, s.EmperorPortrait);
            s.ModFolder = mod.Folder; s.FileName = n.File; s.ModName = mod.Name; s.Author = mod.Author;
            s.Description = mod.Description; s.Version = mod.Version;
            return s;
        }

        /// The NEW_*.txt text: header lines, then every field that differs from the stock scenario.
        public string ToText()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("; Made with the RTK VI scenario editor\r\n");
            if (Original) sb.Append("; Changes the original scenario \"" + Title + "\"\r\n");
            else sb.Append("Base = ").Append(BaseFile).Append("\r\n");
            if (!Original) sb.Append("Title = ").Append(Title).Append("\r\n");
            if (EmperorKind == OtherEmperor && emperorText.Length > 0) sb.Append("EmperorName = ").Append(emperorText).Append("\r\n");
            for (int k = 0; k < ModEngine.Options.Length; k++) if ((Flags >> k & 1) != 0) sb.Append(ModEngine.Options[k].Key).Append(ModEngine.Options[k].Value ? " = On\r\n" : " = Off\r\n");
            sb.Append("\r\n");
            foreach (FieldDef f in ModEngine.AllFields)
            {
                int n = ModEngine.Count(f.Table);
                for (int i = 0; i < n; i++)
                {
                    int a = ModEngine.GetField(Stock, f, i), b = ModEngine.GetField(B, f, i);
                    if (a == b) continue;
                    string line = f.Table == "Scenario" ? f.Table + " " + f.Name + " = " + b : f.Table + " " + i + " " + f.Name + " = " + b;
                    string who = f.Table == "Officer" ? OfficerName(i) : f.Table == "City" ? EditorData.Cities[i] : f.Table == "Faction" ? FactionName(i) : f.Table == "Item" ? EditorData.Items[i] : f.Table == "Emperor" ? "the Emperor" : "";
                    sb.Append(line.PadRight(40)).Append(" ; ").Append(who.Length > 0 ? who + ", " : "").Append("was ").Append(a).Append("\r\n");
                }
            }
            return sb.ToString();
        }

        List<int> OwnPortraits()
        {
            List<int> l = new List<int>(); if (ModFolder == null || !Directory.Exists(Path.Combine(ModDir, Portraits.SubFolder))) return l;
            ModInfo m = new ModInfo(); m.Dir = ModDir; Portraits.ReadFolder(m); foreach (PortraitPic p in m.Portraits) l.Add(p.Number); return l;
        }
        static string PortraitProblem(int n, List<int> own)
        {
            if (n <= 0) return " has no portrait.";
            return !Portraits.Ready || Portraits.Exists(n) || own.Contains(n) ? null : " uses portrait " + n + ", which does not exist or belongs to a mod that is not ticked.";
        }

        public static string SafeName(string s)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in s) if (c < 128 && (char.IsLetterOrDigit(c) || c == '-')) sb.Append(c);
            return sb.Length == 0 ? "Scenario" : sb.ToString();
        }

        public string ModDir { get { return Path.Combine(Path.Combine(GameDir, "Mods"), ModFolder); } }

        public void Save()
        {
            Normalize();
            Directory.CreateDirectory(ModDir);
            File.WriteAllText(Path.Combine(ModDir, FileName), ToText(), new UTF8Encoding(false));
            WriteModIni(Path.Combine(ModDir, "mod.ini"));
            Dirty = false;
        }

        void WriteModIni(string path)
        {
            // keep everything already in the file (for example [Exe] lines); only replace the four descriptive lines
            List<string> lines = new List<string>();
            if (File.Exists(path)) lines.AddRange(File.ReadAllLines(path, Encoding.UTF8));
            int start = lines.FindIndex(l => l.Trim().ToLowerInvariant() == "[mod]");
            if (start < 0) { lines.Insert(0, "[Mod]"); start = 0; }
            string[] keys = { "Name", "Author", "Version", "Description" };
            string[] vals = { ModName, Author, Version, Description.Replace("\r", "").Replace("\n", "\\n") };
            int end = start + 1;
            while (end < lines.Count && !lines[end].TrimStart().StartsWith("[")) end++;
            for (int k = 0; k < keys.Length; k++)
            {
                int at = -1;
                for (int i = start + 1; i < end; i++)
                {
                    int eq = lines[i].IndexOf('=');
                    if (eq > 0 && string.Equals(lines[i].Substring(0, eq).Trim(), keys[k], StringComparison.OrdinalIgnoreCase)) at = i;
                }
                if (at >= 0) lines[at] = keys[k] + "=" + vals[k];
                else { lines.Insert(start + 1 + k <= end ? start + 1 + k : end, keys[k] + "=" + vals[k]); end++; }
            }
            File.WriteAllLines(path, lines.ToArray(), new UTF8Encoding(false));
        }

        // ---------- names ----------

        public static string OfficerName(int i) { return i >= 0 && i < Officers ? EditorData.Officers[i] : "-"; }
        public string FactionName(int f) { return f < 0 ? "-" : Exists(f) ? OfficerName(Ruler(f)) : "Faction " + f; }
        public static string CityName(int c) { return c < 0 || c >= Cities ? "-" : EditorData.Cities[c]; }

        // ---------- queries ----------

        public int Ruler(int f) { return Fac(f, "Ruler"); }
        public bool Exists(int f) { return f >= 0 && f < Factions && Ruler(f) >= 0; }
        /// More rulers than the game has room for: the scenario needs the setting "51 factions".
        public bool Wide { get { for (int f = Factions51.Stock; f < Factions; f++) if (Exists(f)) return true; return false; } }
        public int Owner(int c) { return c < 0 ? -1 : City(c, "Owner"); }
        public int Capital(int f) { return Fac(f, "Capital"); }
        public int Status(int o) { return Off(o, "Status"); }
        public int ForceOf(int o) { return Off(o, "Force"); }
        public int CityOf(int o) { return Off(o, "Location"); }
        public bool IsRuler(int o) { int f = ForceOf(o); return Status(o) == Serving && f >= 0 && Ruler(f) == o; }
        public List<int> OfficersIn(int c) { return Where(o => CityOf(o) == c && Status(o) != Dead && Status(o) != NotYet); }
        public List<int> OfficersOf(int f) { return Where(o => Status(o) == Serving && ForceOf(o) == f); }
        public List<int> CitiesOf(int f) { List<int> l = new List<int>(); for (int c = 0; c < Cities; c++) if (Owner(c) == f) l.Add(c); return l; }
        public List<int> FactionList() { List<int> l = new List<int>(); for (int f = 0; f < Factions; f++) if (Exists(f)) l.Add(f); return l; }
        List<int> Where(Predicate<int> p) { List<int> l = new List<int>(); for (int o = 0; o < NamedOfficers; o++) if (p(o)) l.Add(o); return l; }

        // ---------- officers ----------

        /// Status and the mark that goes with it (every dead officer of the stock files has it, nobody else).
        void SetStatus(int o, int st) { SetOff(o, "Status", st); SetOff(o, "Flag 0x7A.11", st == Dead ? 1 : 0); }

        void LeaveRoles(int o)
        {
            for (int c = 0; c < Cities; c++) if (City(c, "Prefect") == o) SetCity(c, "Prefect", -1);
            for (int f = 0; f < Factions; f++) if (Fac(f, "Heir?") == o) SetFac(f, "Heir?", -1);
        }

        /// o serves faction f in city c (which must belong to f).
        public string Serve(int o, int f, int c)
        {
            if (!Exists(f)) return "That faction does not exist.";
            if (Owner(c) != f) return CityName(c) + " does not belong to " + FactionName(f) + ".";
            if (IsRuler(o))
            {
                if (ForceOf(o) != f) return OfficerName(o) + " rules a faction. Give it another ruler or remove it first.";
                SetCapital(f, c); return null;
            }
            bool joining = Status(o) != Serving || ForceOf(o) != f;
            if (joining || CityOf(o) != c) LeaveCity(o);
            if (joining)
            {
                LeaveRoles(o);
                SetStatus(o, Serving); SetOff(o, "Force", f); SetOff(o, "Force (Infiltr.)", -1);
                SetOff(o, "Svc since", Year); SetOff(o, "Rank", -1); SetOff(o, "Task", 0);
                if (Off(o, "LOY") <= 0) SetOff(o, "LOY", 90);
                if (Off(o, "VIG") <= 0) SetOff(o, "VIG", 100);
            }
            SetOff(o, "Position", 2); SetOff(o, "Location", c);
            FixPrefect(c);
            return null;
        }

        void LeaveCity(int o) { int c = CityOf(o); if (c >= 0 && City(c, "Prefect") == o) { SetCity(c, "Prefect", -1); SetOff(o, "Position", 2); } }

        /// Not serving: Free or Undiscovered in a city, NotYet (debut city/year apply), or Dead.
        public string Release(int o, int status, int c)
        {
            if (IsRuler(o)) return OfficerName(o) + " rules a faction. Give it another ruler or remove it first.";
            int old = CityOf(o);
            LeaveRoles(o);
            SetStatus(o, status); SetOff(o, "Force", -1); SetOff(o, "Force (Infiltr.)", -1); SetOff(o, "Position", 2);
            SetOff(o, "Rank", -1); SetOff(o, "Task", 0);
            if (c >= 0) SetOff(o, "Location", c);
            else if (old < 0) SetOff(o, "Location", Math.Max(0, Off(o, "Debut City")));
            if (status == NotYet)
            {
                if (Off(o, "Debut City") < 0) SetOff(o, "Debut City", CityOf(o));
                if (Off(o, "Debut") <= Year) SetOff(o, "Debut", Year + 1);
            }
            if (old >= 0) FixPrefect(old);
            return null;
        }

        /// The best officer of the owner becomes prefect when the post is empty or its holder is gone.
        void FixPrefect(int c)
        {
            int f = Owner(c), p = City(c, "Prefect");
            if (f < 0) { if (p >= 0) SetCity(c, "Prefect", -1); return; }
            if (Exists(f) && Capital(f) == c) { SetPrefectRaw(c, Ruler(f)); return; }
            if (p >= 0 && Status(p) == Serving && ForceOf(p) == f && CityOf(p) == c) { SetPrefectRaw(c, p); return; }
            int best = -1, score = -1;
            foreach (int o in OfficersIn(c))
                if (Status(o) == Serving && ForceOf(o) == f && !IsRuler(o))
                {
                    int s = Off(o, "LDR") + Off(o, "STR") + Off(o, "INT") + Off(o, "POL") + Off(o, "CHR");
                    if (s > score) { score = s; best = o; }
                }
            SetPrefectRaw(c, best);
        }

        void SetPrefectRaw(int c, int o)
        {
            SetCity(c, "Prefect", o);
            foreach (int x in OfficersIn(c)) if (Status(x) == Serving) SetOff(x, "Position", IsRuler(x) ? 0 : x == o ? 1 : 2);
        }

        public string SetPrefect(int c, int o)
        {
            int f = Owner(c);
            if (f >= 0 && Capital(f) == c) return "The ruler is always the prefect of the capital.";
            if (o >= 0 && (Status(o) != Serving || ForceOf(o) != f || CityOf(o) != c)) return OfficerName(o) + " does not serve in " + CityName(c) + ".";
            if (o < 0) SetPrefectRaw(c, -1); else SetPrefectRaw(c, o);
            return null;
        }

        // ---------- factions and cities ----------

        /// Moves the ruler to c and makes it the capital.
        public string SetCapital(int f, int c)
        {
            if (Owner(c) != f) return CityName(c) + " does not belong to " + FactionName(f) + ".";
            int old = Capital(f), r = Ruler(f);
            SetFac(f, "Capital", c); SetOff(r, "Location", c); SetOff(r, "Position", 0);
            FixPrefect(c);
            if (old >= 0 && old != c) { if (City(old, "Prefect") == r) SetCity(old, "Prefect", -1); FixPrefect(old); }
            return null;
        }

        /// Gives city c to faction f (-1 = nobody). Officers of the previous owner fall back to their capital.
        public string SetOwner(int c, int f)
        {
            int old = Owner(c);
            if (old == f) return null;
            if (f >= 0 && !Exists(f)) return "That faction does not exist.";
            if (old >= 0 && Exists(old))
            {
                List<int> rest = CitiesOf(old); rest.Remove(c);
                if (rest.Count == 0) return CityName(c) + " is the last city of " + FactionName(old) + ". Remove that faction instead.";
                List<int> staff = OfficersIn(c).FindAll(o => Status(o) == Serving && ForceOf(o) == old);
                if (Capital(old) == c) SetCapital(old, rest[0]);
                foreach (int o in staff) if (!IsRuler(o)) { SetOff(o, "Location", Capital(old)); SetOff(o, "Position", 2); }
                SetCity(c, "Owner", f); SetCity(c, "Prefect", -1);
                FixPrefect(Capital(old));
            }
            SetCity(c, "Owner", f);
            FixPrefect(c);
            return null;
        }

        /// A new faction for ruler r in city c. Returns its number, or -1 and an error.
        public int NewFaction(int r, int c, out string error)
        {
            error = null;
            if (IsRuler(r)) { error = OfficerName(r) + " already rules a faction."; return -1; }
            int f = -1;
            for (int i = 0; i < Factions && f < 0; i++) if (Factions51.IsRuler(i) && !Exists(i)) f = i;
            if (f < 0) { error = "All " + (PlayableFactions + Factions51.Extra) + " faction slots are used."; return -1; }
            int old = Owner(c);
            if (old >= 0 && CitiesOf(old).Count == 1) { error = CityName(c) + " is the last city of " + FactionName(old) + ". Remove that faction first."; return -1; }
            if (old >= 0) { error = SetOwner(c, -1); if (error != null) return -1; }
            LeaveCity(r); LeaveRoles(r);
            SetFac(f, "Ruler", r); SetFac(f, "Gold", 3000); SetFac(f, "Food", 3000); SetFac(f, "Title", 19); SetFac(f, "Virtue", 50);
            SetFac(f, "Heir?", -1); SetFac(f, "Capital", c);
            for (int g = 0; g < Factions; g++) { int v = g == f || !Exists(g) ? 0 : 20; SetFac(f, "Rel " + g, v); SetFac(g, "Rel " + f, v); }
            SetStatus(r, Serving); SetOff(r, "Force", f); SetOff(r, "Force (Infiltr.)", -1); SetOff(r, "Rank", -1); SetOff(r, "Task", 0);
            SetOff(r, "Location", c); SetOff(r, "Position", 0);
            if (Off(r, "VIG") <= 0) SetOff(r, "VIG", 100);
            SetCity(c, "Owner", f); FixPrefect(c);
            int troops = 0; foreach (string t in new string[] { "Infantry", "Cavalry", "Mountain", "Navy", "Tribal", "Armored Cav.", "Shanyue" }) troops += City(c, t);
            if (troops == 0) SetCity(c, "Infantry", 60);       // an empty city has no garrison
            return f;
        }

        /// Removes a faction: its cities become empty and its officers free officers where they are.
        public void RemoveFaction(int f)
        {
            int r = Ruler(f);
            SetFac(f, "Ruler", -1); SetFac(f, "Capital", -1); SetFac(f, "Heir?", -1);
            foreach (int c in CitiesOf(f)) { SetCity(c, "Owner", -1); SetCity(c, "Prefect", -1); }
            foreach (int o in OfficersOf(f)) Release(o, Free, -1);
            if (r >= 0 && Status(r) == Serving && ForceOf(r) == f) Release(r, Free, -1);
            for (int g = 0; g < Factions; g++) { SetFac(f, "Rel " + g, 0); SetFac(g, "Rel " + f, 0); }
            SetFac(f, "Gold", 0); SetFac(f, "Food", 0);
        }

        /// Another officer of the faction takes over; the old ruler stays as an officer.
        public string SetRuler(int f, int o)
        {
            int old = Ruler(f);
            if (old == o) return null;
            if (Status(o) != Serving || ForceOf(o) != f) return OfficerName(o) + " does not serve " + FactionName(f) + ".";
            int cap = Capital(f), from = CityOf(o);
            LeaveCity(o); if (Fac(f, "Heir?") == o) SetFac(f, "Heir?", -1);
            SetFac(f, "Ruler", o); SetOff(o, "Rank", -1); SetOff(o, "Location", cap); SetOff(o, "Position", 0);
            SetOff(old, "Position", 2); if (Off(old, "LOY") <= 0) SetOff(old, "LOY", 100);
            FixPrefect(cap); if (from != cap) FixPrefect(from);
            return null;
        }

        /// One officer per rank and faction; returns the officer who had to give the rank up, or -1.
        public int SetRank(int o, int rank)
        {
            int lost = -1;
            if (rank >= 0) foreach (int x in OfficersOf(ForceOf(o))) if (x != o && Off(x, "Rank") == rank) { SetOff(x, "Rank", -1); lost = x; }
            SetOff(o, "Rank", rank);
            return lost;
        }

        // ---------- text stored in number fields (two bytes per field, ten in all) ----------

        string ReadText(string table, int i, string field)
        {
            StringBuilder sb = new StringBuilder();
            for (int k = 0; k < 5; k++) { int v = Get(table, i, field + " " + k); sb.Append((v & 255).ToString("x2")).Append((v >> 8 & 255).ToString("x2")); }
            string h = sb.ToString(); for (int k = 0; k < 20; k += 2) if (h.Substring(k, 2) == "00") return h.Substring(0, k);
            return h;
        }
        void WriteText(string table, int i, string field, string hex)
        {
            if (ReadText(table, i, field) == hex) return;
            byte[] b = new byte[10]; int n = Math.Min(8, hex.Length / 2);
            for (int k = 0; k < 9; k++) b[k] = (byte)(k < n ? Convert.ToByte(hex.Substring(2 * k, 2), 16) : k == n ? 0 : 32);
            for (int k = 0; k < 5; k++) Set(table, i, field + " " + k, b[2 * k] | b[2 * k + 1] << 8);
        }

        /// State name of a faction as stored ("" = none).
        public string State(int f) { return ReadText("Faction", f, "State"); }
        public void SetState(int f, string hex) { WriteText("Faction", f, "State", hex); }

        // ---------- the Han Emperor ----------

        public const int OtherEmperor = 3, NoEmperor = 4;
        const int EmperorHere = 0x4000, HoldsEmperor = 4, HanEnded = 0x4000;

        public int EmperorCity { get { return Get("Emperor", 0, "City"); } }
        public int EmperorVirtue { get { return Get("Emperor", 0, "Virtue"); } set { Set("Emperor", 0, "Virtue", value); } }
        public int EmperorPortrait { get { return Get("Emperor", 0, "Portrait"); } }
        public string EmperorName
        {
            get
            {
                string h = ReadText("Emperor", 0, "Name");
                for (int k = 0; k < 3; k++) if (h == EditorData.Emperors[k, 1]) return EditorData.Emperors[k, 0];
                if (emperorText.Length > 0) return emperorText;
                StringBuilder sb = new StringBuilder(); for (int k = 0; k < h.Length; k += 2) sb.Append((char)Convert.ToByte(h.Substring(k, 2), 16)); return sb.ToString();
            }
        }
        /// 0-2 = the three emperors of the game, OtherEmperor, or NoEmperor when the Han has ended.
        public int EmperorKind
        {
            get
            {
                if ((Get("Emperor", 0, "Flags") & HanEnded) != 0) return NoEmperor;
                string h = ReadText("Emperor", 0, "Name"); for (int k = 0; k < 3; k++) if (h == EditorData.Emperors[k, 1]) return k;
                return OtherEmperor;
            }
        }
        public void SetEmperor(int kind)
        {
            int fl = Get("Emperor", 0, "Flags") & 0xFFFF;
            Set("Emperor", 0, "Flags", kind == NoEmperor ? fl | HanEnded : fl & ~HanEnded);
            if (kind == NoEmperor) EmperorVirtue = 0; else if ((fl & HanEnded) != 0 && EmperorVirtue == 0) EmperorVirtue = 50;
            if (kind < 3) { WriteText("Emperor", 0, "Name", EditorData.Emperors[kind, 1]); Set("Emperor", 0, "Portrait", int.Parse(EditorData.Emperors[kind, 2])); }
        }
        public string SetOtherEmperor(string name, int portrait)
        {
            string bad = ModEngine.CheckEmperorName(name); if (bad != null) return bad;
            StringBuilder sb = new StringBuilder(); foreach (char c in name.Length > 8 ? name.Substring(0, 8) : name) sb.Append(((int)c).ToString("x2"));
            SetEmperor(OtherEmperor); if (emperorText != name) { emperorText = name; Dirty = true; } WriteText("Emperor", 0, "Name", sb.ToString()); Set("Emperor", 0, "Portrait", portrait); return null;
        }
        /// The emperor lives in city c. The city and the faction that owns it carry a mark for this.
        public void SetEmperorCity(int c) { Set("Emperor", 0, "City", c); SyncEmperor(); }
        void SyncEmperor()
        {
            int home = EmperorCity, owner = Owner(home);
            for (int c = 0; c < Cities; c++) { int v = City(c, "0x44") & 0xFFFF; SetCity(c, "0x44", (short)(c == home ? v | EmperorHere : v & ~EmperorHere)); }
            for (int f = 0; f < Factions; f++) { int v = Fac(f, "0xA8") & 0xFFFF; SetFac(f, "0xA8", (short)(f == owner ? v | HoldsEmperor : v & ~HoldsEmperor)); }
        }

        // ---------- officers of all eras ----------

        public const int KeepBirth = 0, NobodyAges = 1, SameAge = 2;
        public List<int> Absent() { return Where(o => Status(o) == NotYet || Status(o) == Dead); }

        /// For every officer the rulers he served in the stock scenarios, the most frequent first.
        List<int>[] HistoricalLords()
        {
            Dictionary<int, int>[] n = new Dictionary<int, int>[NamedOfficers]; List<int>[] l = new List<int>[NamedOfficers];
            for (int o = 0; o < NamedOfficers; o++) n[o] = new Dictionary<int, int>();
            foreach (int file in ModEngine.CampaignFiles)
            {
                byte[] b; try { b = ModEngine.ReadStock(GameDir, file); } catch (Exception) { continue; }
                for (int o = 0; o < NamedOfficers; o++)
                {
                    int f = ModEngine.GetField(b, F("Officer", "Force"), o), st = ModEngine.GetField(b, F("Officer", "Status"), o), lord = ModEngine.GetField(b, F("Officer", "Debut Lord"), o);
                    if (st == Serving && f >= 0 && f < Factions51.Stock) lord = ModEngine.GetField(b, F("Faction", "Ruler"), f);
                    if (lord < 0 || lord == o) continue;
                    int k; n[o].TryGetValue(lord, out k); n[o][lord] = k + 1;
                }
            }
            for (int o = 0; o < NamedOfficers; o++) { Dictionary<int, int> d = n[o]; l[o] = new List<int>(d.Keys); l[o].Sort((a, b) => d[a] != d[b] ? d[b] - d[a] : a - b); }
            return l;
        }

        /// Everyone who has not appeared yet or is already dead enters the scenario: as a free or undiscovered officer in his home city,
        /// or (join) in the service of the lord he had in history, or of a relative, if that man rules a faction here.
        public int BringEveryone(int status, bool join, int ages, int age)
        {
            List<int> all = Absent(); List<int>[] lords = join ? HistoricalLords() : null;
            Dictionary<int, int> size = new Dictionary<int, int>(); for (int c = 0; c < Cities; c++) size[c] = OfficersIn(c).Count;
            List<int> rulers = FactionList().FindAll(Factions51.IsRuler).ConvertAll(f => Ruler(f));
            foreach (int o in all)
            {
                int home = Status(o) == NotYet && Off(o, "Debut City") >= 0 ? Off(o, "Debut City") : CityOf(o), lord = -1;
                if (home < 0 || home >= Cities) home = 16;
                if (home >= RealCities)      // the villages of the tribes only hold their own people
                {
                    if (Owner(home) >= 0 && Exists(Owner(home))) lord = Ruler(Owner(home)); else home = 16;
                }
                else if (join)
                {
                    foreach (int x in lords[o]) if (lord < 0 && rulers.Contains(x)) lord = x;
                    int kin = Off(o, "Relatives"); if (lord < 0 && kin >= 0) foreach (int x in rulers) if (lord < 0 && Off(x, "Relatives") == kin) lord = x;
                }
                if (lord >= 0)
                {
                    int f = ForceOf(lord), c = home;
                    if (Owner(home) != f) { c = Capital(f); foreach (int k in CitiesOf(f)) if (size[k] < size[c]) c = k; }
                    Serve(o, f, c); size[c]++;
                }
                else { Release(o, status, home); size[home]++; }
                SetOff(o, "Debut City", -1); SetOff(o, "Debut Lord", -1); if (Off(o, "Debut") >= Year) SetOff(o, "Debut", Year - 1);
                if (Off(o, "Dom. Exp.") == 0) SetOff(o, "Dom. Exp.", 2500);
                if (Off(o, "Mil. Exp.") == 0) SetOff(o, "Mil. Exp.", 2500);
                if (Off(o, "VIG") <= 0) SetOff(o, "VIG", 100);
            }
            foreach (int o in Where(x => true)) { SetOff(o, "Health", 0); if (ages == SameAge) SetOff(o, "Born", Year + 1 - age); }
            Dirty = true;
            if (ages == NobodyAges) Flags |= ModEngine.Ageless; else Flags &= ~ModEngine.Ageless;
            Normalize();
            return all.Count;
        }

        /// Re-applies the rules to the whole scenario (after opening a hand-written file, and before saving).
        public void Normalize()
        {
            for (int f = 0; f < Factions; f++)
            {
                if (!Exists(f)) continue;
                int r = Ruler(f);
                if (Owner(Capital(f)) != f) { List<int> l = CitiesOf(f); if (l.Count > 0) SetFac(f, "Capital", l[0]); }
                if (Status(r) == Serving && ForceOf(r) == f && Owner(Capital(f)) == f) SetOff(r, "Location", Capital(f));
            }
            for (int c = 0; c < Cities; c++) if (Owner(c) < 0 || City(c, "Prefect") >= 0 || Exists(Owner(c)) && Capital(Owner(c)) == c) FixPrefect(c);
            foreach (int o in Where(x => (Off(x, "Flag 0x7A.11") != 0) != (Status(x) == Dead))) SetStatus(o, Status(o));
            SyncEmperor();
        }

        /// Problems that would break the scenario ("!" first) or are worth knowing.
        public List<string> Check()
        {
            List<string> l = new List<string>();
            string t = ModEngine.CheckTitle(Title); if (t != null) l.Add("! " + t);
            if (Month < 1 || Month > 12) l.Add("! The start month must be 1-12.");
            if (Year < 180 || Year > 280) l.Add("The start year " + Year + " is outside the period the game was made for (184-280).");
            int playable = 0; bool ageless = (Flags & ModEngine.Ageless) != 0;
            for (int f = 0; f < Factions; f++)
            {
                if (!Exists(f)) { foreach (int c in CitiesOf(f)) l.Add("! " + CityName(c) + " belongs to a faction that does not exist."); continue; }
                if (Factions51.IsRuler(f)) playable++;
                int r = Ruler(f); string n = FactionName(f);
                if (Status(r) != Serving || ForceOf(r) != f) l.Add("! " + n + ": the ruler does not belong to the faction.");
                if (CitiesOf(f).Count == 0) l.Add("! " + n + " has no city.");
                else if (Owner(Capital(f)) != f) l.Add("! " + n + ": the capital " + CityName(Capital(f)) + " belongs to someone else.");
                if (Factions51.IsRuler(f) && !ageless && Year - Off(r, "Born") < 12) l.Add(n + " is only " + (Year - Off(r, "Born")) + " years old.");
            }
            if (playable == 0) l.Add("! There is no faction to play.");
            if (Wide) l.Add("There are more than 21 rulers: the scenario needs the setting \"51 factions\" (launcher, Mods window).");
            int shown = ModEngine.AutoRulers(B, BaseFile);
            if (shown > ModEngine.PageRulers) l.Add(string.Format("{0} rulers: the Select Ruler window shows them on several pages, and its three New Ruler buttons turn the pages.", shown));
            else if (shown > 15) l.Add("With more than 15 selectable factions there is less room for New Ruler buttons.");
            for (int o = 0; o < NamedOfficers; o++)
            {
                int st = Status(o);
                if (st == Serving)
                {
                    if (!Exists(ForceOf(o))) l.Add("! " + OfficerName(o) + " serves a faction that does not exist.");
                    else if (Owner(CityOf(o)) != ForceOf(o)) l.Add("! " + OfficerName(o) + " serves " + FactionName(ForceOf(o)) + " but stands in " + CityName(CityOf(o)) + ".");
                    if (!ageless && Off(o, "Born") > Year) l.Add(OfficerName(o) + " serves but is born later (" + Off(o, "Born") + ").");
                }
                else if (st == NotYet && Off(o, "Debut") <= Year && Off(o, "Debut City") >= 0 && ModEngine.GetField(Stock, F("Officer", "Status"), o) != NotYet)
                    l.Add(OfficerName(o) + " has not appeared yet, but the debut year " + Off(o, "Debut") + " has passed.");
            }
            List<int> own = OwnPortraits();
            for (int o = 0; o < NamedOfficers; o++) { string p = PortraitProblem(Off(o, "Portrait"), own); if (p != null && Status(o) != Dead) l.Add(OfficerName(o) + p); }
            if (EmperorKind != NoEmperor) { string p = PortraitProblem(EmperorPortrait, own); if (p != null) l.Add("! The Emperor" + p); }
            if (EmperorKind == OtherEmperor) { string p = ModEngine.CheckEmperorName(EmperorName); if (p != null) l.Add("! " + p); }
            if (Owner(EmperorCity) < 0) l.Add((EmperorKind == NoEmperor ? "The imperial capital " : "The Emperor lives in ") + CityName(EmperorCity) + (EmperorKind == NoEmperor ? " has no owner." : ", which has no owner."));
            for (int f = 0; f < Factions; f++) if (Factions51.IsRuler(f) && Exists(f) && Fac(f, "Title") < 3 && State(f).Length == 0) l.Add(FactionName(f) + " is " + EditorData.Titles[Fac(f, "Title")] + " but has no state name.");
            for (int c = 0; c < Cities; c++) if (Owner(c) >= 0 && Exists(Owner(c)) && OfficersIn(c).FindAll(o => Status(o) == Serving).Count == 0)
                l.Add(CityName(c) + " (" + FactionName(Owner(c)) + ") has no officers.");
            l.Sort((a, b) => (b.StartsWith("!") ? 1 : 0) - (a.StartsWith("!") ? 1 : 0));
            return l;
        }
    }
}
