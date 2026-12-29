// San6WPK_ModEngine.cs
// Mod engine for the RTK VI PUK English launcher (mod format v1.1, see MODS.md).
// Applies the enabled mods' change lists to the player's own scenario files, rebuilds the officer/city
// lists, recomputes record checksums and writes SNDATAnn.MD plus San6WPK_MOD.exe. No Koei data is shipped.
// The field table below is generated from tools/modlib.py; checksum formulas match tools/s6check.py.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace San6Launcher
{
    sealed class FieldDef
    {
        public readonly string Table, Name; public readonly int Offset, Size, Shift, Width;
        public FieldDef(string t, string n, int o, int s, int sh, int w) { Table = t; Name = n; Offset = o; Size = s; Shift = sh; Width = w; }
    }

    sealed class ModInfo
    {
        public string Folder, Dir, Name, Author = "", Version = "", Description = "";
        public readonly Dictionary<int, List<Change>> Scenarios = new Dictionary<int, List<Change>>();
        public readonly Dictionary<int, NewScenario> Originals = new Dictionary<int, NewScenario>();      // the same files as Scenarios, with their options
        public readonly List<NewScenario> Added = new List<NewScenario>();
        public readonly Dictionary<int, int> RulerLimits = new Dictionary<int, int>();
        public readonly List<ExePatch> Patches = new List<ExePatch>();
        public readonly List<PortraitPic> Portraits = new List<PortraitPic>();
        public readonly List<string> Errors = new List<string>();
        public override string ToString() { return Name + (Version.Length > 0 ? " " + Version : "") + (NeedsWide ? "  [51]" : "") + (Errors.Count > 0 ? "  (problem)" : ""); }
        /// A scenario of this mod has more rulers than the game has room for (setting "51 factions").
        public bool NeedsWide { get { foreach (List<Change> l in Scenarios.Values) if (ModEngine.NeedsWide(l)) return true; foreach (NewScenario s in Added) if (ModEngine.NeedsWide(s.Changes)) return true; return false; } }
        public int ChangeCount { get { int n = 0; foreach (List<Change> l in Scenarios.Values) n += l.Count; foreach (NewScenario s in Added) n += s.Changes.Count; return n + Portraits.Count; } }
    }

    sealed class Change { public FieldDef Field; public int Index; public uint Value; public int Line; }
    // a scenario added after the stock ones (NEW_*.txt)
    sealed class NewScenario
    {
        public string File = "", Title = "", Emperor = ""; public int Base, Rulers, Flags; public List<Change> Changes = new List<Change>();
        public int Key, Year; public string OutName; public byte[] Data;      // filled while building
    }
    sealed class ExePatch { public int Offset; public byte[] Old, New; }

    sealed class ModException : Exception { public ModException(string m) : base(m) { } }

    static class ModEngine
    {
        public const string ModExe = "San6WPK_MOD.exe";
        public const int RulerLimitOffset = 0x3764A0;
        static readonly int[] RulerLimitStock = { 11, 18, 18, 10, 13, 3, 3, 17, 8, 5 };

        const int OffTable = 0x17D04, OffStride = 650, OffCount = 650;
        const int FacTable = 0x7EF68, FacStride = 0xC0, FacCount = 27;
        const int CityTable = 0x803A8, CityStride = 104, CityCount = 51;
        const int ProvTable = 0x81860, ProvStride = 22, ProvCount = 14;
        const int LocTable = 0x81994, LocStride = 30, LocCount = 117;
        const int RankTable = 0x8274A, RankStride = 0x50, RankCount = 56;
        const int EmperorTable = 0x87F88, EmperorStride = 20, EmperorCount = 1;
        const int ItemTable = 0x838CA, ItemStride = 0x22, ItemCount = 80;
        public const int ScenarioSize = 557124;
        // a scenario with more than 27 factions has a block behind the data of the original (see Factions51)
        public static bool IsWide(byte[] b) { return b.Length > ScenarioSize; }
        public static int FactionsOf(byte[] b) { return IsWide(b) ? Factions51.Count : FacCount; }
        const int WideRel = 0x10000;             // "Rel 27" and up: one byte each in the block
        static int FacAt(int f) { return f < FacCount ? FacTable + f * FacStride : ScenarioSize + Factions51.Records + (f - FacCount) * FacStride; }

        /// Room for 51 factions. The additional ones are empty.
        public static byte[] Widen(byte[] b)
        {
            if (IsWide(b)) return b;
            byte[] w = new byte[ScenarioSize + Factions51.BlockSize]; Array.Copy(b, w, ScenarioSize);
            Put32(w, ScenarioSize, Factions51.Magic); Put32(w, ScenarioSize + 4, 1);
            for (int f = FacCount; f < Factions51.Count; f++) { int o = FacAt(f); for (int k = 1; k < 9; k++) w[o + k] = 32; foreach (int k in EmptyRefs) Put16(w, o + k, -1); Put16(w, o + 0x86, 20); }
            for (int o = Factions51.Posts; o < Factions51.Posts + RankCount * Factions51.Extra * 2; o += 2) Put16(w, ScenarioSize + o, -1);
            for (int k = 0; k < Factions51.Extra; k++) Put16(w, ScenarioSize + Factions51.Turn + 2 * k, -1);
            return w;
        }
        // references of a faction record; -1 = none
        static readonly int[] EmptyRefs = { 0x0A, 0x80, 0x82, 0x84, 0x8A, 0x8C, 0x8E, 0x90, 0x96, 0x98, 0x9A, 0xA0, 0xA2, 0xA4, 0xA6 };

        /// The full tables of relations, from the records and from what was set for the additional factions.
        static void PackRelations(byte[] b)
        {
            for (int f = 0; f < Factions51.Count; f++)
                for (int k = 0; k < FacCount; k++)
                {
                    b[ScenarioSize + Factions51.RelA + f * Factions51.Count + k] = (byte)Math.Min(100, U16(b, FacAt(f) + 0x14 + 2 * k));
                    b[ScenarioSize + Factions51.RelB + f * Factions51.Count + k] = (byte)Math.Min(100, U16(b, FacAt(f) + 0x4A + 2 * k));
                }
        }

        static int FieldAt(FieldDef f, int i)
        {
            if (f.Table == "Faction" && f.Offset >= WideRel) return ScenarioSize + Factions51.RelA + i * Factions51.Count + f.Offset - WideRel;
            return TableBase(f.Table, i) + f.Offset;
        }

        /// Does this list of changes need the additional factions?
        public static bool NeedsWide(IEnumerable<Change> l)
        {
            foreach (Change c in l)
                if (c.Field.Table == "Faction" && (c.Index >= FacCount || c.Field.Offset >= WideRel)) return true;
            return false;
        }

        static readonly FieldDef[] Fields = {
            new FieldDef("Scenario", "Year", 0x0, 2, 0, 16),
            new FieldDef("Scenario", "Month", 0x2, 2, 0, 16),
            new FieldDef("Officer", "Portrait", 0x1E, 2, 0, 16),
            new FieldDef("Officer", "Position", 0x20, 2, 0, 16),
            new FieldDef("Officer", "Status", 0x22, 2, 0, 16),
            new FieldDef("Officer", "Debut", 0x24, 2, 0, 16),
            new FieldDef("Officer", "Born", 0x26, 2, 0, 16),
            new FieldDef("Officer", "Svc since", 0x28, 2, 0, 16),
            new FieldDef("Officer", "Infiltr. since", 0x2A, 2, 0, 16),
            new FieldDef("Officer", "Force", 0x2C, 2, 0, 16),
            new FieldDef("Officer", "Force (Infiltr.)", 0x2E, 2, 0, 16),
            new FieldDef("Officer", "LDR", 0x30, 2, 0, 16),
            new FieldDef("Officer", "STR", 0x32, 2, 0, 16),
            new FieldDef("Officer", "INT", 0x34, 2, 0, 16),
            new FieldDef("Officer", "POL", 0x36, 2, 0, 16),
            new FieldDef("Officer", "CHR", 0x38, 2, 0, 16),
            new FieldDef("Officer", "LOY", 0x44, 2, 0, 16),
            new FieldDef("Officer", "VIG", 0x46, 2, 0, 16),
            new FieldDef("Officer", "Dom. Exp.", 0x48, 2, 0, 16),
            new FieldDef("Officer", "Mil. Exp.", 0x4A, 2, 0, 16),
            new FieldDef("Officer", "Location", 0x4C, 2, 0, 16),
            new FieldDef("Officer", "Rank", 0x4E, 2, 0, 16),
            new FieldDef("Officer", "Relatives", 0x50, 2, 0, 16),
            new FieldDef("Officer", "Parent", 0x52, 2, 0, 16),
            new FieldDef("Officer", "Compat.", 0x54, 2, 0, 16),
            new FieldDef("Officer", "Discontent", 0x56, 2, 0, 16),
            new FieldDef("Officer", "Dream", 0x58, 2, 0, 16),
            new FieldDef("Officer", "Infiltr. Time", 0x5A, 2, 0, 16),
            new FieldDef("Officer", "Captive Time", 0x5C, 2, 0, 16),
            new FieldDef("Officer", "Force (Search)", 0x5E, 2, 0, 16),
            new FieldDef("Officer", "Search Time", 0x60, 2, 0, 16),
            new FieldDef("Officer", "Task", 0x62, 2, 0, 16),
            new FieldDef("Officer", "0x64 city", 0x64, 2, 0, 16),
            new FieldDef("Officer", "0x66", 0x66, 2, 0, 16),
            new FieldDef("Officer", "Devoted to", 0x68, 2, 0, 16),
            new FieldDef("Officer", "Disliked", 0x6A, 2, 0, 16),
            new FieldDef("Officer", "Debut City", 0x6C, 2, 0, 16),
            new FieldDef("Officer", "Debut Lord", 0x6E, 2, 0, 16),
            new FieldDef("Officer", "Next Officer", 0x70, 2, 0, 16),
            new FieldDef("Officer", "0x72", 0x72, 2, 0, 16),
            new FieldDef("Officer", "Duty", 0x76, 2, 0, 4),
            new FieldDef("Officer", "Ambition", 0x76, 2, 4, 4),
            new FieldDef("Officer", "Composure", 0x76, 2, 8, 3),
            new FieldDef("Officer", "Bravery", 0x76, 2, 11, 3),
            new FieldDef("Officer", "Tribe", 0x76, 2, 14, 1),
            new FieldDef("Officer", "Female", 0x76, 2, 15, 1),
            new FieldDef("Officer", "Hawkishness", 0x78, 2, 0, 3),
            new FieldDef("Officer", "Health", 0x78, 2, 3, 3),
            new FieldDef("Officer", "Growth", 0x78, 2, 6, 3),
            new FieldDef("Officer", "Lifespan", 0x78, 2, 9, 3),
            new FieldDef("Officer", "Abilities", 0x7A, 2, 0, 6),
            new FieldDef("Officer", "Flag 0x7A.11", 0x7A, 2, 11, 1),
            new FieldDef("Officer", "Duel Tactics", 0x7E, 2, 0, 12),
            new FieldDef("Faction", "Ruler", 0xA, 2, 0, 16),
            new FieldDef("Faction", "Gold", 0xC, 4, 0, 32),
            new FieldDef("Faction", "Food", 0x10, 4, 0, 32),
            new FieldDef("Faction", "Capital", 0x8A, 2, 0, 16),
            new FieldDef("Faction", "Heir?", 0x96, 2, 0, 16),
            new FieldDef("Faction", "Title", 0x86, 2, 0, 16),
            new FieldDef("Faction", "Virtue", 0x88, 2, 0, 16),
            new FieldDef("Faction", "0x8C", 0x8C, 2, 0, 16),
            new FieldDef("Faction", "0x8E", 0x8E, 2, 0, 16),
            new FieldDef("Faction", "0xA8", 0xA8, 2, 0, 16),
            new FieldDef("Faction", "Rel 0", 0x14, 2, 0, 16),
            new FieldDef("Faction", "Rel 1", 0x16, 2, 0, 16),
            new FieldDef("Faction", "Rel 2", 0x18, 2, 0, 16),
            new FieldDef("Faction", "Rel 3", 0x1A, 2, 0, 16),
            new FieldDef("Faction", "Rel 4", 0x1C, 2, 0, 16),
            new FieldDef("Faction", "Rel 5", 0x1E, 2, 0, 16),
            new FieldDef("Faction", "Rel 6", 0x20, 2, 0, 16),
            new FieldDef("Faction", "Rel 7", 0x22, 2, 0, 16),
            new FieldDef("Faction", "Rel 8", 0x24, 2, 0, 16),
            new FieldDef("Faction", "Rel 9", 0x26, 2, 0, 16),
            new FieldDef("Faction", "Rel 10", 0x28, 2, 0, 16),
            new FieldDef("Faction", "Rel 11", 0x2A, 2, 0, 16),
            new FieldDef("Faction", "Rel 12", 0x2C, 2, 0, 16),
            new FieldDef("Faction", "Rel 13", 0x2E, 2, 0, 16),
            new FieldDef("Faction", "Rel 14", 0x30, 2, 0, 16),
            new FieldDef("Faction", "Rel 15", 0x32, 2, 0, 16),
            new FieldDef("Faction", "Rel 16", 0x34, 2, 0, 16),
            new FieldDef("Faction", "Rel 17", 0x36, 2, 0, 16),
            new FieldDef("Faction", "Rel 18", 0x38, 2, 0, 16),
            new FieldDef("Faction", "Rel 19", 0x3A, 2, 0, 16),
            new FieldDef("Faction", "Rel 20", 0x3C, 2, 0, 16),
            new FieldDef("Faction", "Rel 21", 0x3E, 2, 0, 16),
            new FieldDef("Faction", "Rel 22", 0x40, 2, 0, 16),
            new FieldDef("Faction", "Rel 23", 0x42, 2, 0, 16),
            new FieldDef("Faction", "Rel 24", 0x44, 2, 0, 16),
            new FieldDef("Faction", "Rel 25", 0x46, 2, 0, 16),
            new FieldDef("Faction", "Rel 26", 0x48, 2, 0, 16),
            new FieldDef("City", "Owner", 0xE, 2, 0, 16),
            new FieldDef("City", "Prefect", 0x10, 2, 0, 16),
            new FieldDef("City", "Population", 0x12, 2, 0, 16),
            new FieldDef("City", "Farming", 0x14, 2, 0, 16),
            new FieldDef("City", "Farming lv", 0x16, 2, 0, 16),
            new FieldDef("City", "Commerce", 0x18, 2, 0, 16),
            new FieldDef("City", "Commerce lv", 0x1A, 2, 0, 16),
            new FieldDef("City", "Order", 0x1C, 2, 0, 16),
            new FieldDef("City", "Infantry", 0x1E, 2, 0, 16),
            new FieldDef("City", "Cavalry", 0x20, 2, 0, 16),
            new FieldDef("City", "Mountain", 0x22, 2, 0, 16),
            new FieldDef("City", "Navy", 0x24, 2, 0, 16),
            new FieldDef("City", "Tribal", 0x26, 2, 0, 16),
            new FieldDef("City", "Armored Cav.", 0x28, 2, 0, 16),
            new FieldDef("City", "Shanyue", 0x2A, 2, 0, 16),
            new FieldDef("City", "Size", 0x2E, 2, 0, 16),
            new FieldDef("City", "Climate", 0x30, 2, 0, 16),
            new FieldDef("City", "0x32", 0x32, 2, 0, 16),
            new FieldDef("City", "0x34", 0x34, 2, 0, 16),
            new FieldDef("City", "0x36", 0x36, 2, 0, 16),
            new FieldDef("City", "0x38", 0x38, 2, 0, 16),
            new FieldDef("City", "0x3A", 0x3A, 2, 0, 16),
            new FieldDef("City", "0x3C", 0x3C, 2, 0, 16),
            new FieldDef("City", "0x3E", 0x3E, 2, 0, 16),
            new FieldDef("City", "0x40", 0x40, 2, 0, 16),
            new FieldDef("City", "0x42", 0x42, 2, 0, 16),
            new FieldDef("City", "0x44", 0x44, 2, 0, 16),
            new FieldDef("City", "0x46", 0x46, 2, 0, 16),
            new FieldDef("City", "0x48", 0x48, 2, 0, 16),
            new FieldDef("City", "0x4A", 0x4A, 2, 0, 16),
            new FieldDef("City", "0x4C", 0x4C, 2, 0, 16),
            new FieldDef("Item", "Owner", 0x10, 2, 0, 16),
            new FieldDef("Item", "Type", 0x12, 2, 0, 16),
            new FieldDef("Item", "0x14", 0x14, 2, 0, 16),
            new FieldDef("Item", "0x16", 0x16, 2, 0, 16),
            new FieldDef("Item", "0x18", 0x18, 2, 0, 16),
            new FieldDef("Item", "0x1A", 0x1A, 2, 0, 16),
            new FieldDef("Item", "0x1C", 0x1C, 2, 0, 16),
            new FieldDef("Emperor", "Portrait", 0xA, 2, 0, 16),
            new FieldDef("Emperor", "City", 0xC, 2, 0, 16),
            new FieldDef("Emperor", "Virtue", 0xE, 2, 0, 16),
            new FieldDef("Emperor", "Flags", 0x10, 2, 0, 16),
            new FieldDef("Emperor", "Name 0", 0x0, 2, 0, 16),
            new FieldDef("Emperor", "Name 1", 0x2, 2, 0, 16),
            new FieldDef("Emperor", "Name 2", 0x4, 2, 0, 16),
            new FieldDef("Emperor", "Name 3", 0x6, 2, 0, 16),
            new FieldDef("Emperor", "Name 4", 0x8, 2, 0, 16),
            new FieldDef("Faction", "State 0", 0x0, 2, 0, 16),
            new FieldDef("Faction", "State 1", 0x2, 2, 0, 16),
            new FieldDef("Faction", "State 2", 0x4, 2, 0, 16),
            new FieldDef("Faction", "State 3", 0x6, 2, 0, 16),
            new FieldDef("Faction", "State 4", 0x8, 2, 0, 16),
        };

        static readonly Dictionary<string, FieldDef> FieldIndex = BuildIndex();
        static Dictionary<string, FieldDef> BuildIndex()
        {
            Dictionary<string, FieldDef> d = new Dictionary<string, FieldDef>(StringComparer.OrdinalIgnoreCase);
            foreach (FieldDef f in Fields) d[f.Table + "|" + f.Name] = f;
            // names used before version 1.1
            d["Officer|Corps"] = d["Officer|Rank"]; d["Officer|Gen. Rank"] = d["Officer|0x72"];
            // the name before translation patch 1.6.4
            d["Officer|WAR"] = d["Officer|STR"];
            for (int k = FacCount; k < Factions51.Count; k++) d["Faction|Rel " + k] = new FieldDef("Faction", "Rel " + k, WideRel + k, 2, 0, 8);
            return d;
        }
        static readonly string[] Computed = { "Checksum", "Next in City", "First Officer", "Next City", "First City" };

        static int TableBase(string t, int i)
        {
            switch (t)
            {
                case "Officer": return OffTable + i * OffStride;
                case "Faction": return FacAt(i);
                case "City": return CityTable + i * CityStride;
                case "Item": return ItemTable + i * ItemStride;
                case "Emperor": return EmperorTable;
                default: return 0;
            }
        }
        static int TableCount(string t)
        {
            switch (t) { case "Officer": return OffCount; case "Faction": return Factions51.Count; case "City": return CityCount; case "Item": return ItemCount; case "Emperor": return EmperorCount; default: return -1; }
        }

        // ---------------- reading mods ----------------

        public static List<ModInfo> FindMods(string gameDir)
        {
            List<ModInfo> list = new List<ModInfo>();
            string root = Path.Combine(gameDir, "Mods");
            if (!Directory.Exists(root)) return list;
            string[] dirs = Directory.GetDirectories(root);
            Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
            foreach (string d in dirs)
                if (File.Exists(Path.Combine(d, "mod.ini"))) list.Add(ReadMod(d));
            return list;
        }

        static Dictionary<string, Dictionary<string, string>> ReadIni(string path)
        {
            Dictionary<string, Dictionary<string, string>> ini = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> sec = null;
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
                if (line[0] == '[' && line.EndsWith("]"))
                {
                    string name = line.Substring(1, line.Length - 2).Trim();
                    if (!ini.TryGetValue(name, out sec)) { sec = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); ini[name] = sec; }
                    continue;
                }
                int eq = line.IndexOf('=');
                if (eq < 0 || sec == null) continue;
                sec[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            return ini;
        }

        static string Get(Dictionary<string, Dictionary<string, string>> ini, string s, string k, string def)
        {
            Dictionary<string, string> sec; string v;
            return ini.TryGetValue(s, out sec) && sec.TryGetValue(k, out v) ? v : def;
        }

        public static ModInfo ReadMod(string dir)
        {
            ModInfo m = new ModInfo();
            m.Dir = dir; m.Folder = Path.GetFileName(dir); m.Name = m.Folder;
            try
            {
                Dictionary<string, Dictionary<string, string>> ini = ReadIni(Path.Combine(dir, "mod.ini"));
                m.Name = Get(ini, "Mod", "Name", m.Folder);
                m.Author = Get(ini, "Mod", "Author", "");
                m.Version = Get(ini, "Mod", "Version", "");
                m.Description = Get(ini, "Mod", "Description", "").Replace("\\n", "\n");
                Dictionary<string, string> exe;
                if (ini.TryGetValue("Exe", out exe))
                    foreach (KeyValuePair<string, string> kv in exe)
                    {
                        Match rl = Regex.Match(kv.Key, @"^RulerLimit\.Campaign(\d+)$", RegexOptions.IgnoreCase);
                        if (rl.Success)
                        {
                            int k = int.Parse(rl.Groups[1].Value), v;
                            if (k < 1 || k > 10 || !int.TryParse(kv.Value, out v) || v < 1 || v > 18)
                                m.Errors.Add("mod.ini: bad " + kv.Key + "=" + kv.Value + " (campaign 1-10, limit 1-18)");
                            else m.RulerLimits[k] = v;
                            continue;
                        }
                        if (kv.Key.StartsWith("Patch.", StringComparison.OrdinalIgnoreCase))
                        {
                            Match p = Regex.Match(kv.Value, @"^([0-9A-Fa-f]+)\s*=\s*([0-9A-Fa-f ]+?)\s*>\s*([0-9A-Fa-f ]+)$");
                            byte[] o = p.Success ? Hex(p.Groups[2].Value) : null, n = p.Success ? Hex(p.Groups[3].Value) : null;
                            if (o == null || n == null || o.Length != n.Length || o.Length == 0)
                                m.Errors.Add("mod.ini: cannot read " + kv.Key + " (expected: offset = old bytes > new bytes, same length)");
                            else m.Patches.Add(new ExePatch { Offset = Convert.ToInt32(p.Groups[1].Value, 16), Old = o, New = n });
                        }
                    }
                Portraits.ReadFolder(m);
                string[] modFiles = Directory.GetFiles(dir);
                Array.Sort(modFiles, StringComparer.OrdinalIgnoreCase);
                foreach (string f in modFiles)
                {
                    if (Regex.IsMatch(Path.GetFileName(f), @"^new_.+\.txt$", RegexOptions.IgnoreCase))
                    {
                        m.Added.Add(ParseNew(File.ReadAllLines(f, Encoding.UTF8), Path.GetFileName(f), m.Errors, 0));
                        continue;
                    }
                    Match sm = Regex.Match(Path.GetFileName(f), @"^sndata(\d\d)\.txt$", RegexOptions.IgnoreCase);
                    if (!sm.Success) continue;
                    int num = int.Parse(sm.Groups[1].Value);
                    if (num == 15) { m.Errors.Add(Path.GetFileName(f) + ": SNDATA15 (duel data) cannot be modded"); continue; }
                    if (num < 1 || num > 23) { m.Errors.Add(Path.GetFileName(f) + ": there is no scenario " + num); continue; }
                    NewScenario o = ParseNew(File.ReadAllLines(f, Encoding.UTF8), Path.GetFileName(f), m.Errors, num);
                    m.Originals[num] = o; m.Scenarios[num] = o.Changes;
                }
            }
            catch (Exception ex) { m.Errors.Add(ex.Message); }
            return m;
        }

        static byte[] Hex(string s)
        {
            s = s.Replace(" ", "");
            if (s.Length % 2 != 0) return null;
            byte[] b = new byte[s.Length / 2];
            for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(s.Substring(2 * i, 2), 16);
            return b;
        }

        static readonly Regex LineRx = new Regex(@"^\s*(\w+)\s+(?:(-?\d+)\s+)?(.+?)\s*=\s*(-?(?:0x[0-9A-Fa-f]+|\d+))\s*$");

        public static List<Change> ParseChanges(string[] lines, string src, List<string> errors)
        {
            List<Change> list = new List<Change>();
            for (int n = 1; n <= lines.Length; n++)
            {
                string raw = lines[n - 1], line = raw;
                int c = line.IndexOf(';'); if (c >= 0) line = line.Substring(0, c);
                if (line.Trim().Length == 0) continue;
                string at = src + " line " + n + ": ";
                Match m = LineRx.Match(line);
                if (!m.Success) { errors.Add(at + "cannot read \"" + raw.Trim() + "\""); continue; }
                string t = m.Groups[1].Value.Substring(0, 1).ToUpperInvariant() + m.Groups[1].Value.Substring(1).ToLowerInvariant();
                string fname = m.Groups[3].Value.Trim();
                string vs = m.Groups[4].Value;
                long v = vs.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? Convert.ToInt64(vs.Substring(2), 16) : long.Parse(vs);
                int idx = 0;
                if (t == "Scenario")
                {
                    if (m.Groups[2].Success) { errors.Add(at + "Scenario takes no index"); continue; }
                }
                else
                {
                    int count = TableCount(t);
                    if (count < 0) { errors.Add(at + "unknown table " + m.Groups[1].Value); continue; }
                    if (!m.Groups[2].Success) { errors.Add(at + t + " needs an index"); continue; }
                    idx = int.Parse(m.Groups[2].Value);
                    if (idx < 0 || idx >= count) { errors.Add(at + t + " index " + idx + " out of range"); continue; }
                }
                FieldDef f;
                if (!FieldIndex.TryGetValue(t + "|" + fname, out f))
                {
                    errors.Add(at + "unknown field \"" + fname + "\" for " + t + (Array.IndexOf(Computed, fname) >= 0 ? " (computed automatically)" : ""));
                    continue;
                }
                if (f.Width == 16 && f.Size == 2 && v < 0) v &= 0xFFFF;
                if (v < 0 || (f.Width < 32 && v >= (1L << f.Width)) || v > uint.MaxValue) { errors.Add(at + "value " + vs + " does not fit " + fname); continue; }
                list.Add(new Change { Field = f, Index = idx, Value = (uint)v, Line = n });
            }
            return list;
        }

        // ---------------- added scenarios (NEW_*.txt) ----------------

        public static readonly int[] CampaignFiles = { 1, 2, 3, 4, 5, 6, 7, 16, 17, 18 };
        public const int MaxAdded = 14, MaxTitle = 30;

        public static string CheckTitle(string t)
        {
            if (t.Length == 0) return "The title is empty.";
            if (t.Length > MaxTitle) return "The title is longer than " + MaxTitle + " characters.";
            foreach (char ch in t) if (ch < 32 || ch > 126) return "The title may only use plain English characters.";
            return null;
        }

        // options of an added scenario; bit k of Flags is set when option k has the value given here
        public const int NoEvents = 1, NoIntro = 2, Ageless = 4;
        public static readonly KeyValuePair<string, bool>[] Options = { new KeyValuePair<string, bool>("Events", false), new KeyValuePair<string, bool>("Intro", false), new KeyValuePair<string, bool>("Ageless", true) };

        /// A scenario file. original = 0: an added scenario (NEW_*.txt), else the number of the original one it changes (SNDATAnn.txt).
        public static NewScenario ParseNew(string[] lines, string src, List<string> errors, int original)
        {
            NewScenario s = new NewScenario(); s.File = src; s.Base = original; string words = original == 0 ? "Base|Title|Rulers|" : "";
            string[] rest = (string[])lines.Clone();
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i]; int c = line.IndexOf(';'); if (c >= 0) line = line.Substring(0, c);
                Match m = Regex.Match(line, @"^\s*(" + words + @"Events|Intro|Ageless|EmperorName)\s*=\s*(.*?)\s*$", RegexOptions.IgnoreCase);
                if (!m.Success) continue;
                rest[i] = "";
                string v = m.Groups[2].Value;
                switch (m.Groups[1].Value.ToLowerInvariant())
                {
                    case "base": int.TryParse(v, out s.Base); break;
                    case "title": s.Title = v; break;
                    case "emperorname": s.Emperor = v; string wrong = CheckEmperorName(v); if (wrong != null) errors.Add(src + ": " + wrong); break;
                    case "rulers": if (!int.TryParse(v, out s.Rulers) || s.Rulers < 1 || s.Rulers > 18) errors.Add(src + ": \"Rulers\" must be 1-18"); break;
                    default:
                        int k = Array.FindIndex(Options, o => string.Equals(o.Key, m.Groups[1].Value, StringComparison.OrdinalIgnoreCase)); bool on = v.ToLowerInvariant() == "on";
                        if (!on && v.ToLowerInvariant() != "off") errors.Add(src + ": \"" + Options[k].Key + "\" must be On or Off");
                        else if (on == Options[k].Value) s.Flags |= 1 << k; else s.Flags &= ~(1 << k);
                        break;
                }
            }
            if (original != 0) { s.Changes = ParseChanges(rest, src, errors); return s; }
            if (Array.IndexOf(CampaignFiles, s.Base) < 0) errors.Add(src + ": \"Base = n\" is missing or not a campaign scenario file (1-7, 16-18)");
            string bad = CheckTitle(s.Title);
            if (bad != null) errors.Add(src + ": " + bad);
            s.Changes = ParseChanges(rest, src, errors);
            return s;
        }

        // ---------- the emperor's name ----------
        // The game copies the name of whoever speaks into a field of 4 letters; with a longer name the speech window stays blank.
        // So a longer name is stored as a code of 4 letters, and the code and the name are added to the patch's own dictionary, which
        // already turns the Japanese names of the emperors into English.
        public const int MaxEmperorName = 12;
        const int DictPointer = 0x3FE19B, DictBase = 0x8A1000 - 0x3FE000, OldDict = 0x8B5000, NewDict = 0x8BB000, DictEnd = 0x8C1000;

        public static string CheckEmperorName(string n)
        {
            if (n.Length < 1 || n.Length > MaxEmperorName) return "The emperor's name must have 1 to " + MaxEmperorName + " characters.";
            if (!Regex.IsMatch(n, @"^[A-Za-z0-9 .,'()-]+$")) return "The emperor's name may only have English letters, digits, spaces and . , ' ( ) -";
            if (n.Trim().Length == 0 || n != n.Trim()) return "The emperor's name must not begin or end with a space.";
            return null;
        }

        /// The name in a scenario: up to 9 letters. "" for the Japanese names of the original.
        static string PlainEmperor(byte[] b)
        {
            StringBuilder sb = new StringBuilder();
            for (int k = 0; k < 5; k++)
            {
                int v = GetField(b, Field("Emperor", "Name " + k), 0);
                foreach (int c in new int[] { v & 255, v >> 8 & 255 }) { if (c == 0) return sb.ToString(); if (c < 32 || c > 126) return ""; sb.Append((char)c); }
            }
            return sb.ToString();
        }

        static void NameEmperor(byte[] b, string name, SortedDictionary<string, string> names)
        {
            if (name.Length == 0) name = PlainEmperor(b); if (name.Length == 0) return;
            string code = name;
            if (name.Length > 4)
            {
                int k = ScenarioKey("emperor " + name) % 46656; const string d = "0123456789abcdefghijklmnopqrstuvwxyz"; string old;
                while (names.TryGetValue(code = "~" + d[k / 1296] + d[k / 36 % 36] + d[k % 36], out old) && old != name) k = (k + 1) % 46656;
                names[code] = name;
            }
            for (int k = 0; k < 5; k++) { int v = 0; for (int j = 0; j < 2; j++) if (2 * k + j < code.Length) v |= code[2 * k + j] << 8 * j; SetField(b, Field("Emperor", "Name " + k), 0, v); }
        }

        /// Moves the dictionary to free space of its section and adds the names.
        static void AddNames(byte[] exe, SortedDictionary<string, string> names)
        {
            if (names.Count == 0) return;
            if (U32(exe, DictPointer) != OldDict || exe[DictPointer - 1] != 0xBB) throw new ModException("Unsupported game EXE: the name dictionary was not found.");
            for (int i = NewDict - DictBase; i < DictEnd - DictBase; i++) if (exe[i] != 0) throw new ModException("Unsupported game EXE: no room for new names.");
            int from = OldDict - DictBase, to = NewDict - DictBase, n = 0; while (U32(exe, from + 8 * n) != 0) n++;
            int text = to + 8 * (n + names.Count + 1); if (text + 24 * names.Count > DictEnd - DictBase) throw new ModException("Too many emperor names.");
            Array.Copy(exe, from, exe, to, 8 * n);
            foreach (KeyValuePair<string, string> p in names)
            {
                foreach (string s in new string[] { p.Key, p.Value }) { Put32(exe, to + 8 * n + (s == p.Key ? 0 : 4), (uint)(text + DictBase)); Encoding.ASCII.GetBytes(s, 0, s.Length, exe, text); text += s.Length + 1; }
                n++;
            }
            Put32(exe, DictPointer, NewDict);
        }

        // 16-bit marker kept in the scenario header (+8) and in save games, so a save finds its scenario again
        public static int ScenarioKey(string name)
        {
            uint h = 0x811C9DC5;
            foreach (byte b in Encoding.UTF8.GetBytes(name.ToLowerInvariant())) h = unchecked((h ^ b) * 0x01000193);
            int k = (int)((h >> 16) ^ (h & 0xFFFF));
            return k == 0 ? 1 : k;
        }

        /// The marker of a changed original scenario that has options. The options of an added one hang on its ScenarioKey.
        public static int OriginalKey(int file) { return ScenarioKey(string.Format("SNDATA{0:D2}", file)); }

        /// Rulers on one page of the Select Ruler window.
        public const int PageRulers = 18;

        public static int CountRulers(byte[] b)
        {
            int n = 0; for (int f = 0; f < Factions51.Count; f++) if (Factions51.IsRuler(f) && (f < Factions51.Stock || IsWide(b)) && U16(b, FacAt(f) + 0x0A) != 0xFFFF) n++;
            return n;
        }

        /// The number of rulers the Select Ruler window lists.
        public static int AutoRulers(byte[] b, int baseFile)
        {
            int lim = RulerLimitStock[Array.IndexOf(CampaignFiles, baseFile)];
            for (int f = 0; f < 21; f++) if (U16(b, FacTable + f * FacStride + 0x0A) != 0xFFFF) lim = Math.Max(lim, f + 1);
            int all = CountRulers(b); return all > PageRulers ? all : Math.Min(lim, PageRulers);
        }

        // Machine code and hooks of the extension (source: tools/addasm.py). It is linked for AddBase and only fits
        // the EXE of the English patch, which is why every hook checks the original bytes first.
        const int AddBase = 0x937000, DlgEntry = 0x420938, DlgOffset = 0x477490, DlgSize = 1556, MsgMap = 0x324EB8, ClickCode = 0x1a0;
        const string AddKeys = "ACFIJLMPQUVWYZ";      // button letters the stock window does not use
        const string AddCode = "8b55080fb74a08890d0474930031c0a30c74930085c974463b05087493007d1c3b0c8590749300740340ebec8b0c85c8749300890d0c74"
            + "930040eb2231c03b0c853875930074084083f80a7cf1eb0d8b0c8598759300890d0c74930031c0a3007493000fbf420450e94077d1ffcc"
            + "cccc8b4d0866894104668b150474930066895108e93e7bd1ffcccccccccccccccccc8b4df083f90a7d0a8b548dc852e910f6b2ff8b148d"
            + "d874930052e903f6b2ffcc8b45f083f80a7c1583e8093b05007493007505e9eff6b2ffe9b7f6b2ff8b8d04ffffffe970f6b2ffcccccccc"
            + "cccccccca10074930085c0740c83c0098b55e48982440c00008d4df0e853c8acffe9d0fed1ffcccccccccccccccccccccccccccca10074"
            + "930085c074088b04855c759300c3e9b97fd1ffcccccccccccccccccccca10074930085c074088b0485bc759300c3e9c97fd1ffcccccccc"
            + "cccccccccccca10074930085c074088b04851c769300c3e90980d1ffcccccccccccccccccccca10074930085c0740983c00a50e9efcad7"
            + "ff837db0147e05e955cad7ffe96dcad7ffcccccccccccccccccccccccccccc588941786a17e860a4daffc3ccccccccf6050c7493000174"
            + "01c35589e551894dfce95d86c9ffccccccccccccccccccccf6050c749300017403c204005589e583ec08e9e688c9ffcccccccccccccccc"
            + "ccf6050c74930002740531c0c20400e9c26ed1ffccccccccccccccccccccccccccf6050c749300047406b81e000000c35589e583ec08e9"
            + "df1dadffccccccccccccf6050c7493000474078b442408c208005589e583ec1ce97c1fadffcccccccccc";
        static readonly ExePatch[] AddHooks = {
            new ExePatch { Offset = 0x24E7A5, Old = Hex("8b55080fbf420450"), New = Hex("e956882e00909090") },
            new ExePatch { Offset = 0x24EBBE, Old = Hex("8b4d0866894104"), New = Hex("e9ad842e009090") },
            new ExePatch { Offset = 0x666AA, Old = Hex("8b4df08b548dc852"), New = Hex("e9e1094d00909090") },
            new ExePatch { Offset = 0x66742, Old = Hex("8b8d04ffffff"), New = Hex("e969094d0090") },
            new ExePatch { Offset = 0x256FCA, Old = Hex("8d4df0e87ec9daff"), New = Hex("e911012e00909090") },
            new ExePatch { Offset = 0x2B3BDC, Old = Hex("837db0147e1d"), New = Hex("e98f35280090") },
            new ExePatch { Offset = 0x1CF81C, Old = Hex("558bec51894dfc"), New = Hex("e98f7936009090") },
            new ExePatch { Offset = 0x1CFAC7, Old = Hex("558bec83ec08"), New = Hex("e90477360090") },
            new ExePatch { Offset = 0x9003, Old = Hex("558bec83ec08"), New = Hex("e908e2520090") },
            new ExePatch { Offset = 0x91C1, Old = Hex("558bec83ec1c"), New = Hex("e96ae0520090") },
            new ExePatch { Offset = 0x2533E7, Old = Hex("e883bdffff"), New = Hex("e8643d2e00") },
            new ExePatch { Offset = 0x2533FA, Old = Hex("e810bdffff"), New = Hex("e8313d2e00") },
            new ExePatch { Offset = 0x25340D, Old = Hex("e8cdbcffff"), New = Hex("e8fe3c2e00") },
            new ExePatch { Offset = 0x25701D, Old = Hex("e84d81ffff"), New = Hex("e82e012e00") },
            new ExePatch { Offset = 0x257030, Old = Hex("e8da80ffff"), New = Hex("e8fb002e00") },
            new ExePatch { Offset = 0x257043, Old = Hex("e89780ffff"), New = Hex("e8c8002e00") },
            new ExePatch { Offset = 0x68B5C, Old = Hex("e864551e00"), New = Hex("e88fe64c00") },
            new ExePatch { Offset = 0x2553A8, Old = Hex("a0647700"), New = Hex("10749300") },
            new ExePatch { Offset = 0x255CC1, Old = Hex("a0647700"), New = Hex("10749300") },
            new ExePatch { Offset = 0x257167, Old = Hex("a0647700"), New = Hex("10749300") },
            new ExePatch { Offset = 0x257272, Old = Hex("a0647700"), New = Hex("10749300") },
            new ExePatch { Offset = 0x2527C6, Old = Hex("b04e7200"), New = Hex("80769300") },
        };

        static int RowY(int r) { int[] ys = { 26, 44, 63, 81, 100, 118, 137 }; return r < 7 ? ys[r] : 137 + (37 * (r - 6) + 1) / 2; }

        // The Select Scenario window with one more button per added scenario.
        static byte[] ScenarioDialog(byte[] tmpl, List<NewScenario> added)
        {
            int n = added.Count, pos = 26;
            for (int k = 0; k < 3; k++) { while (U16(tmpl, pos) != 0) pos += 2; pos += 2; }
            pos += 6; while (U16(tmpl, pos) != 0) pos += 2; pos += 2;
            List<int[]> slots = new List<int[]>();
            for (int r = 3; r < 6; r++) slots.Add(new int[] { 1, r });
            int back = 6;
            if (n > 3)
            {
                slots.Add(new int[] { 1, 6 }); int row = 7;
                for (int extra = n - 4; extra > 0; extra -= 2, row++) { slots.Add(new int[] { 0, row }); slots.Add(new int[] { 1, row }); }
                back = row;
            }
            int grow = RowY(back) - 137, items = U16(tmpl, 16);
            byte[] t = (byte[])tmpl.Clone();
            Put16(t, 16, items + n); Put16(t, 24, U16(t, 24) + grow);
            int p = pos;
            for (int k = 0; k < items; k++)
            {
                p = (p + 3) & ~3;
                if (U32(t, p + 20) == 0x42A) Put16(t, p + 14, U16(t, p + 14) + grow);
                p += 28; while (U16(t, p) != 0) p += 2;
                p += 4 + U16(t, p + 2);
            }
            MemoryStream o = new MemoryStream(); o.Write(t, 0, p);
            BinaryWriter w = new BinaryWriter(o);
            for (int i = 0; i < n; i++)
            {
                while (o.Length % 4 != 0) w.Write((byte)0);
                bool left = slots[i][0] == 0;
                w.Write(0); w.Write(0); w.Write(0x50010100);
                w.Write((short)(left ? 23 : 230)); w.Write((short)RowY(slots[i][1])); w.Write((short)(left ? 202 : 191)); w.Write((short)15);
                w.Write(0x1200 + i); w.Write((ushort)0xFFFF); w.Write((ushort)128);
                w.Write(Encoding.Unicode.GetBytes(string.Format((IsWide(added[i].Data) && added[i].Title.Length > 24 ? "" : "      ") + "Scenario {0}  {1}  {2} (&{3})\0", 11 + i, added[i].Year, added[i].Title.Replace("&", "&&") + (IsWide(added[i].Data) ? " [51]" : ""), AddKeys[i])));
                w.Write((short)0);
            }
            w.Flush();
            return o.ToArray();
        }

        // Added portraits (685 and up): code generated by tools/addportraits.py, placed in the second part of the same section.
        // It registers KAOADD.MD as pictures 0x2000 and up and adds them to the lists of the Create Officer window.
        const string PortraitCode = "51ff742414ff742414ff742414ff742414e8d5f3b3ff5985c0741c6a02a100b4930005ff1f00005068002000006810b49300e8b4f3b3ff"
            + "c21000cccccccccccc81faad0200007c1ca100b4930005ad02000039c27d0e81c2531d00008955fce929aaacff81c233040000e902aaac"
            + "ffcc81fa002000007c0b81ea531d0000e9808dc5ff81ea33040000e9758dc5ffcccc3d002000007c0a2d531d0000e97bb7c5ff2d330400"
            + "00e971b7c5ffcccccccccc3d002000007c0a2d531d0000e93bf5d1ff2d33040000e931f5d1ffcccccccccc8b45b88b8034010000a80174"
            + "098b1504b493000155f0a80274098b1508b493000155f06affff75f0e9a9a6c0ffcccccc5631f68b45b8f680340100000174263b3504b4"
            + "93007d1eff34b500b59300ff75f48b4db881c1a4010000e8dbacc0ffff45f446ebda31f68b45b8f680340100000274263b3508b493007d"
            + "1eff34b500ba9300ff75f48b4db881c1a4010000e8a7acc0ffff45f446ebda5ec745f8ffffffffe9aea7c0ffcccccccccccccccccccc";
        static readonly ExePatch[] PortraitHooks = {
            new ExePatch { Offset = 0x7A7C8, Old = Hex("e81efcffff"), New = Hex("e833084c00") },
            new ExePatch { Offset = 0x5A6B, Old = Hex("81c233040000"), New = Hex("e9d055530090") },
            new ExePatch { Offset = 0x193DFD, Old = Hex("81ea33040000"), New = Hex("e96e723a0090") },
            new ExePatch { Offset = 0x196817, Old = Hex("2d33040000"), New = Hex("e974483a00") },
            new ExePatch { Offset = 0x25A5F7, Old = Hex("2d33040000"), New = Hex("e9b40a2e00") },
            new ExePatch { Offset = 0x1457A0, Old = Hex("6aff8b45f050"), New = Hex("e92b593f0090") },
            new ExePatch { Offset = 0x14591D, Old = Hex("c745f8ffffffff"), New = Hex("e9de573f009090") },
            new ExePatch { Offset = 0x7AE7F, Old = Hex("72150000"), New = Hex("00240000") },
        };
        const int PortraitName = 0x3743AC;    // "KAODATA.S6"
        // A bug of the original game: a defending corps with an officer but no soldiers makes the battle calculation fail, and the game
        // then tries again forever (frozen in the Battle phase, seen with many wars going on). The function now answers 0 for such a corps.
        static readonly ExePatch[] Fixes = {
            new ExePatch { Offset = 0x99B45, Old = Hex("558bec51894dfc8b4dfc83c108e8d987f8ff8bc8e8c0c8ffff8be55dc3"), New = Hex("8b410885c074038b4010c3cccccccccccccccccccccccccccccccccccc") },
        };

        const int PortraitPart = 0x4000, FirstPicture = 0x2000;

        static void PutHooks(byte[] exe, ExePatch[] hooks, string what)
        {
            foreach (ExePatch h in hooks)
            {
                for (int i = 0; i < h.Old.Length; i++)
                    if (exe[h.Offset + i] != h.Old[i]) throw new ModException(string.Format("{0} cannot be added: the EXE code at {1:X} was changed by another mod.", what, h.Offset));
                Array.Copy(h.New, 0, exe, h.Offset, h.New.Length);
            }
        }

        /// Adds a section with the code for more scenarios and more portraits to the EXE.
        static byte[] Extend(byte[] src, List<NewScenario> added, int[] limits, SortedDictionary<int, PortraitPic> faces, int[] flags)
        {
            int pe = (int)U32(src, 0x3C), nsec = U16(src, pe + 6), hdr = pe + 24 + U16(src, pe + 20) + 40 * nsec;
            int sizeImg = (int)U32(src, pe + 24 + 56);
            bool free = sizeImg == AddBase - 0x400000 && src.Length % 0x1000 == 0;
            for (int i = 0; i < 40; i++) free &= src[hdr + i] == 0;
            if (!free) throw new ModException("Unsupported game EXE: scenarios and portraits cannot be added to it.");
            int size = faces.Count > 0 ? 0x6000 : 0x4000;
            byte[] exe = new byte[src.Length + size], sec = new byte[size];
            Array.Copy(src, exe, src.Length);
            if (added.Count > 0 || flags != null) ScenarioPart(src, exe, sec, added, limits, flags ?? new int[10]);
            if (faces.Count > 0)
            {
                PutHooks(exe, PortraitHooks, "Portraits");
                byte[] c = Hex(PortraitCode); Array.Copy(c, 0, sec, PortraitPart, c.Length);
                int men = 0, women = 0, last = 0;
                foreach (KeyValuePair<int, PortraitPic> f in faces)
                {
                    last = f.Key; uint pic = (uint)(FirstPicture + f.Key - Portraits.Stock);
                    if (f.Value.Female) Put32(sec, PortraitPart + 0xA00 + 4 * women++, pic); else Put32(sec, PortraitPart + 0x500 + 4 * men++, pic);
                }
                Put32(sec, PortraitPart + 0x400, (uint)(last - Portraits.Stock + 1)); Put32(sec, PortraitPart + 0x404, (uint)men); Put32(sec, PortraitPart + 0x408, (uint)women);
                Encoding.ASCII.GetBytes(AddedFaces, 0, AddedFaces.Length, sec, PortraitPart + 0x410);
            }
            Encoding.ASCII.GetBytes(".rtkM", 0, 5, exe, hdr);
            Put32(exe, hdr + 8, (uint)size); Put32(exe, hdr + 12, (uint)sizeImg); Put32(exe, hdr + 16, (uint)size); Put32(exe, hdr + 20, (uint)src.Length);
            Put32(exe, hdr + 36, 0xE0000060);
            Put16(exe, pe + 6, nsec + 1); Put32(exe, pe + 24 + 56, (uint)(sizeImg + size));
            Array.Copy(sec, 0, exe, src.Length, sec.Length);
            return exe;
        }

        const string ChangedFaces = "KAODATA.MD", AddedFaces = "KAOADD.MD";

        /// The portraits of the mods, the last mod wins.
        static SortedDictionary<int, PortraitPic> CollectPortraits(IList<ModInfo> mods)
        {
            SortedDictionary<int, PortraitPic> d = new SortedDictionary<int, PortraitPic>();
            foreach (ModInfo m in mods) foreach (PortraitPic p in m.Portraits) d[p.Number] = p;
            return d;
        }

        /// The game's portrait file with the changed pictures in it.
        static byte[] ChangedPortraits(string gameDir, SortedDictionary<int, PortraitPic> pics)
        {
            byte[] k = Portraits.ReadStock(gameDir), pal = Portraits.ReadPalette(gameDir); int start = 4 + 16 * Portraits.Stock;
            foreach (KeyValuePair<int, PortraitPic> p in pics) Array.Copy(Portraits.ReadPicture(p.Value.File, pal), 0, k, start + (int)U32(k, 4 + 16 * p.Key), Portraits.Size);
            return k;
        }

        /// A second portrait file for the numbers from 685. Numbers nobody uses hold the game's empty portrait.
        static byte[] AddedPortraits(string gameDir, SortedDictionary<int, PortraitPic> pics)
        {
            byte[] k = Portraits.ReadStock(gameDir), pal = Portraits.ReadPalette(gameDir); int n = 0; foreach (int i in pics.Keys) n = i - Portraits.Stock + 1;
            byte[] o = new byte[4 + n * (16 + Portraits.Size)]; Put32(o, 0, (uint)n);
            for (int i = 0; i < n; i++)
            {
                Put32(o, 4 + 16 * i, (uint)(i * Portraits.Size)); Put32(o, 8 + 16 * i, Portraits.Size); Put32(o, 12 + 16 * i, Portraits.W); Put32(o, 16 + 16 * i, Portraits.H);
                PortraitPic p; int at = 4 + 16 * n + i * Portraits.Size;
                if (pics.TryGetValue(Portraits.Stock + i, out p)) Array.Copy(Portraits.ReadPicture(p.File, pal), 0, o, at, Portraits.Size);
                else Array.Copy(k, 4 + 16 * Portraits.Stock + (int)U32(k, 4), o, at, Portraits.Size);
            }
            return o;
        }

        static void ScenarioPart(byte[] src, byte[] exe, byte[] sec, List<NewScenario> added, int[] limits, int[] flags)
        {
            PutHooks(exe, AddHooks, "Scenarios");
            byte[] code = Hex(AddCode);
            Array.Copy(code, sec, code.Length);
            Put32(sec, 0x408, (uint)added.Count);
            for (int k = 0; k < 10; k++) Put32(sec, 0x410 + 4 * k, (uint)limits[k]);
            for (int k = 0; k < 10; k++) if (flags[k] != 0) { Put32(sec, 0x538 + 4 * k, (uint)OriginalKey(CampaignFiles[k])); Put32(sec, 0x598 + 4 * k, (uint)flags[k]); }
            int sp = 0x1000;
            for (int i = 0; i < added.Count; i++)
            {
                NewScenario a = added[i];
                Put32(sec, 0x410 + 40 + 4 * i, (uint)a.Rulers); Put32(sec, 0x490 + 4 * i, (uint)a.Key); Put32(sec, 0x4C8 + 4 * i, (uint)a.Flags);
                Put32(sec, 0x500 + 4 * i, PutText(sec, ref sp, a.OutName));
                Put32(sec, 0x560 + 4 * i, PutText(sec, ref sp, (11 + i).ToString()));
                Put32(sec, 0x5C0 + 4 * i, (uint)a.Year);
                Put32(sec, 0x620 + 4 * i, PutText(sec, ref sp, a.Title));
                int e = 0x690 + 24 * (12 + i);                               // message map entry -> button handler
                Put32(sec, e, 0x111); Put32(sec, e + 8, (uint)(0x1200 + i)); Put32(sec, e + 12, (uint)(0x1200 + i));
                Put32(sec, e + 16, 0xC); Put32(sec, e + 20, (uint)(AddBase + 0xA00 + 16 * i));
                int o = 0xA00 + 16 * i;                                      // push index; jmp common code
                sec[o] = 0x6A; sec[o + 1] = (byte)(10 + i); sec[o + 2] = 0xE9; Put32(sec, o + 3, (uint)(ClickCode - (o + 7)));
            }
            Put32(sec, 0x680, 0x70F870); Put32(sec, 0x684, AddBase + 0x690);
            Array.Copy(src, MsgMap, sec, 0x690, 24 * 12);
            if (U32(exe, DlgEntry + 4) != DlgSize) throw new ModException("Unsupported game EXE: scenario window not found.");
            byte[] tmpl = new byte[DlgSize]; Array.Copy(src, DlgOffset, tmpl, 0, DlgSize);
            byte[] dlg = ScenarioDialog(tmpl, added);
            Array.Copy(dlg, 0, sec, 0x2000, dlg.Length);
            Put32(exe, DlgEntry, (uint)(AddBase - 0x400000 + 0x2000)); Put32(exe, DlgEntry + 4, (uint)dlg.Length);
        }

        static uint PutText(byte[] sec, ref int sp, string s)
        {
            uint a = (uint)(AddBase + sp); byte[] e = Encoding.ASCII.GetBytes(s);
            Array.Copy(e, 0, sec, sp, e.Length); sp += e.Length + 1; return a;
        }

        // ---------------- building ----------------

        static int U16(byte[] b, int o) { return b[o] | (b[o + 1] << 8); }
        static int S16(byte[] b, int o) { return (short)U16(b, o); }
        static uint U32(byte[] b, int o) { return (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24)); }
        static void Put16(byte[] b, int o, int v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); }
        static void Put32(byte[] b, int o, uint v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24); }

        static void Apply(byte[] b, Change c)
        {
            int at = FieldAt(c.Field, c.Index);
            if (c.Field.Size == 4) { Put32(b, at, c.Value); return; }
            int mask = ((1 << c.Field.Width) - 1) << c.Field.Shift;
            Put16(b, at, (U16(b, at) & ~mask & 0xFFFF) | ((int)c.Value << c.Field.Shift));
        }

        // ---------------- field access for the scenario editor ----------------

        public static IEnumerable<FieldDef> AllFields
        {
            get { foreach (FieldDef f in Fields) yield return f; for (int k = FacCount; k < Factions51.Count; k++) yield return FieldIndex["Faction|Rel " + k]; }
        }
        public static FieldDef Field(string table, string name)
        {
            FieldDef f;
            if (!FieldIndex.TryGetValue(table + "|" + name, out f)) throw new ModException("Unknown field " + table + " " + name);
            return f;
        }
        public static int Count(string table) { return table == "Scenario" ? 1 : TableCount(table); }

        /// Value of a field; -1 for "none" in 16-bit fields.
        public static int GetField(byte[] b, FieldDef f, int index)
        {
            int at = FieldAt(f, index);
            if (f.Size == 4) return (int)U32(b, at);
            int v = (U16(b, at) >> f.Shift) & ((1 << f.Width) - 1);
            return f.Width == 16 ? (int)(short)v : v;
        }
        public static void SetField(byte[] b, FieldDef f, int index, int value)
        {
            uint v = f.Size == 4 ? (uint)value : (uint)value & ((1u << f.Width) - 1);
            Apply(b, new Change { Field = f, Index = index, Value = v });
        }
        public static byte[] ReadStock(string gameDir, int num)
        {
            byte[] b = File.ReadAllBytes(FindScenario(gameDir, num));
            if (b.Length != ScenarioSize) throw new ModException(string.Format("SNDATA{0:D2}.S6 has an unexpected size.", num));
            return b;
        }
        public static void ApplyAll(byte[] b, IEnumerable<Change> changes) { foreach (Change c in changes) Apply(b, c); }

        static string FindScenario(string gameDir, int num)
        {
            string want = string.Format("SNDATA{0:D2}.S6", num);
            foreach (string f in Directory.GetFiles(gameDir))
                if (string.Equals(Path.GetFileName(f), want, StringComparison.OrdinalIgnoreCase)) return f;
            throw new ModException("Scenario file " + want + " was not found in the game folder.");
        }

        /// Builds San6WPK_MOD.exe and SNDATAnn.MD in outDir from the mods (in load order).
        /// Returns warnings; throws ModException when the mods cannot be applied.
        public static List<string> Build(string gameDir, string baseExe, IList<ModInfo> mods, string outDir) { return Build(gameDir, baseExe, mods, outDir, null); }
        public static List<string> Build(string gameDir, string baseExe, IList<ModInfo> mods, string outDir, Dictionary<string, int> rules) { return Build(gameDir, baseExe, mods, outDir, rules, false); }
        static string NoRoom(ModInfo m) { return m.Name + " has a scenario with more than 21 rulers.\nTick \"51 factions\" in the Mods window to play it, or untick the mod."; }
        /// wide = the game gets room for 51 factions (Factions51).
        public static List<string> Build(string gameDir, string baseExe, IList<ModInfo> mods, string outDir, Dictionary<string, int> rules, bool wide)
        {
            List<string> warnings = new List<string>();
            foreach (ModInfo m in mods)
                if (m.Errors.Count > 0) throw new ModException(m.Name + ":\n" + string.Join("\n", m.Errors.ToArray()));

            Dictionary<int, byte[]> scen = new Dictionary<int, byte[]>(); Dictionary<int, string> emperors = new Dictionary<int, string>(); Dictionary<int, int> options = new Dictionary<int, int>();
            foreach (ModInfo m in mods)
                foreach (KeyValuePair<int, List<Change>> kv in m.Scenarios)
                {
                    byte[] b;
                    if (!scen.TryGetValue(kv.Key, out b))
                    {
                        b = File.ReadAllBytes(FindScenario(gameDir, kv.Key));
                        if (b.Length != ScenarioSize) throw new ModException(string.Format("SNDATA{0:D2}.S6 has an unexpected size.", kv.Key));
                        if (CountBadChecksums(b) > 0) warnings.Add(string.Format("SNDATA{0:D2}.S6 is not a stock file (its checksums do not match).", kv.Key));
                        scen[kv.Key] = b;
                    }
                    if (NeedsWide(kv.Value) && !IsWide(b)) { if (!wide) throw new ModException(NoRoom(m)); b = scen[kv.Key] = Widen(b); }
                    foreach (Change c in kv.Value)
                    {
                        Apply(b, c);
                        if (c.Field.Table == "Emperor" && c.Field.Name.StartsWith("Name")) emperors.Remove(kv.Key);
                    }
                    NewScenario o; int f; if (!m.Originals.TryGetValue(kv.Key, out o)) continue;
                    if (o.Emperor.Length > 0) emperors[kv.Key] = o.Emperor;
                    options.TryGetValue(kv.Key, out f); options[kv.Key] = f | o.Flags;
                }

            SortedDictionary<string, string> names = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (KeyValuePair<int, byte[]> kv in scen) { string n; emperors.TryGetValue(kv.Key, out n); NameEmperor(kv.Value, n ?? "", names); }
            List<NewScenario> added = new List<NewScenario>();
            List<int> keys = new List<int>(); int[] flags = new int[10]; bool optional = false;
            for (int k = 0; k < 10; k++)
            {
                keys.Add(OriginalKey(CampaignFiles[k]));
                if (options.TryGetValue(CampaignFiles[k], out flags[k]) && flags[k] != 0) { optional = true; Put16(scen[CampaignFiles[k]], 8, keys[k]); }
            }
            foreach (ModInfo m in mods)
                foreach (NewScenario s in m.Added)
                {
                    if (added.Count == MaxAdded) throw new ModException("Too many added scenarios (at most " + MaxAdded + ").");
                    s.Data = File.ReadAllBytes(FindScenario(gameDir, s.Base));
                    if (s.Data.Length != ScenarioSize) throw new ModException(string.Format("SNDATA{0:D2}.S6 has an unexpected size.", s.Base));
                    if (NeedsWide(s.Changes)) { if (!wide) throw new ModException(NoRoom(m)); s.Data = Widen(s.Data); }
                    foreach (Change c in s.Changes) Apply(s.Data, c);
                    NameEmperor(s.Data, s.Emperor, names);
                    s.Key = ScenarioKey(m.Folder + "/" + s.File);
                    while (keys.Contains(s.Key)) s.Key = s.Key % 0xFFFF + 1;
                    keys.Add(s.Key);
                    Put16(s.Data, 8, s.Key);
                    s.OutName = string.Format("SNADD{0:D2}.MD", added.Count + 1);
                    s.Year = U16(s.Data, 0);
                    if (s.Rulers == 0) s.Rulers = AutoRulers(s.Data, s.Base);
                    RebuildChains(s.Data); FixChecksums(s.Data);
                    added.Add(s);
                }

            byte[] exe = File.ReadAllBytes(Path.Combine(gameDir, baseExe));
            if (exe.Length < RulerLimitOffset + 40) throw new ModException("Unsupported game EXE.");
            int[] limits = new int[10];
            for (int k = 0; k < 10; k++)
            {
                limits[k] = (int)U32(exe, RulerLimitOffset + 4 * k);
                if (limits[k] != RulerLimitStock[k]) throw new ModException("Unsupported game EXE: " + baseExe + " is not an English patch EXE this launcher supports.");
            }
            bool pages = RulerPages.Fits(exe);
            Dictionary<int, KeyValuePair<string, byte>> pbytes = new Dictionary<int, KeyValuePair<string, byte>>();
            foreach (ModInfo m in mods)
            {
                foreach (KeyValuePair<int, int> kv in m.RulerLimits) limits[kv.Key - 1] = Math.Max(limits[kv.Key - 1], kv.Value);
                foreach (ExePatch p in m.Patches)
                {
                    if (p.Offset < 0 || p.Offset + p.Old.Length > exe.Length) throw new ModException(m.Name + ": EXE patch outside the file.");
                    for (int i = 0; i < p.Old.Length; i++)
                        if (exe[p.Offset + i] != p.Old[i] && !pbytes.ContainsKey(p.Offset + i))
                            throw new ModException(string.Format("{0}: EXE patch at {1:X} does not match this EXE.", m.Name, p.Offset));
                    for (int i = 0; i < p.New.Length; i++)
                    {
                        pbytes[p.Offset + i] = new KeyValuePair<string, byte>(m.Name, p.New[i]);
                    }
                }
            }
            for (int k = 0; k < 10; k++) { byte[] b; if (scen.TryGetValue(CampaignFiles[k], out b)) limits[k] = Math.Max(limits[k], AutoRulers(b, CampaignFiles[k])); }
            if (!pages) { for (int k = 0; k < 10; k++) limits[k] = Math.Min(limits[k], PageRulers); foreach (NewScenario s in added) s.Rulers = Math.Min(s.Rulers, PageRulers); }
            for (int k = 0; k < 10; k++) Put32(exe, RulerLimitOffset + 4 * k, (uint)limits[k]);
            foreach (KeyValuePair<int, KeyValuePair<string, byte>> kv in pbytes) exe[kv.Key] = kv.Value.Value;

            foreach (KeyValuePair<int, byte[]> kv in scen)
            {
                RebuildChains(kv.Value);
                FixChecksums(kv.Value);
                if (CountBadChecksums(kv.Value) != 0) throw new ModException("Internal error: checksums still wrong after rebuilding.");
                Redirect(exe, kv.Key);
            }
            SortedDictionary<int, PortraitPic> changed = new SortedDictionary<int, PortraitPic>(), faces = new SortedDictionary<int, PortraitPic>();
            foreach (KeyValuePair<int, PortraitPic> p in CollectPortraits(mods)) (p.Key < Portraits.Stock ? changed : faces)[p.Key] = p.Value;
            byte[] kao = changed.Count > 0 ? ChangedPortraits(gameDir, changed) : null, more = faces.Count > 0 ? AddedPortraits(gameDir, faces) : null;
            if (kao != null)
            {
                if (Encoding.ASCII.GetString(exe, PortraitName, 11) != "KAODATA.S6\0") throw new ModException("Unsupported game EXE: the portrait file name was not found.");
                exe[PortraitName + 8] = (byte)'M'; exe[PortraitName + 9] = (byte)'D';
            }
            PutHooks(exe, Fixes, "The mods"); AddNames(exe, names); if (rules != null) GameRules.Apply(exe, rules);
            if (added.Count > 0 || faces.Count > 0 || optional) exe = Extend(exe, added, limits, faces, optional ? flags : null);
            if (wide) { exe = Factions51.Apply(exe); Directory.CreateDirectory(Factions51.SaveFolder); }
            if (Array.Exists(limits, x => x > PageRulers) || added.Exists(x => x.Rulers > PageRulers)) RulerPages.Apply(exe);
            Directory.CreateDirectory(outDir);
            if (wide) WriteFile(Path.Combine(outDir, Factions51.FlagFile), Factions51.FlagPack(gameDir));
            if (kao != null) WriteFile(Path.Combine(outDir, ChangedFaces), kao);
            if (more != null) WriteFile(Path.Combine(outDir, AddedFaces), more);
            foreach (NewScenario s in added) WriteFile(Path.Combine(outDir, s.OutName), s.Data);
            foreach (KeyValuePair<int, byte[]> kv in scen)
                WriteFile(Path.Combine(outDir, string.Format("SNDATA{0:D2}.MD", kv.Key)), kv.Value);
            WriteFile(Path.Combine(outDir, ModExe), exe);
            warnings.AddRange(FindConflicts(mods));
            return warnings;
        }

        /// Turns a table entry into a readable name ("Liu Bei"); set by programs that know the names.
        public static Func<string, int, string> NameOf;

        sealed class Clash { public ModInfo A, B; public string Where; public int Count; public List<string> Samples = new List<string>(); }

        static void AddClash(List<Clash> l, ModInfo a, ModInfo b, string where, string what)
        {
            Clash c = l.Find(x => x.A == a && x.B == b && x.Where == where);
            if (c == null) l.Add(c = new Clash { A = a, B = b, Where = where });
            c.Count++; if (c.Samples.Count < 3 && !c.Samples.Contains(what)) c.Samples.Add(what);
        }

        /// Conflicts between mods, without touching any file: the same value of the same original scenario, or the same EXE byte,
        /// set differently by two mods. Added scenarios are separate files and cannot conflict; only their number is limited.
        public static List<string> FindConflicts(IList<ModInfo> mods)
        {
            List<Clash> found = new List<Clash>(); int added = 0;
            Dictionary<string, KeyValuePair<ModInfo, uint>> owner = new Dictionary<string, KeyValuePair<ModInfo, uint>>();
            Dictionary<int, KeyValuePair<ModInfo, byte>> bytes = new Dictionary<int, KeyValuePair<ModInfo, byte>>();
            Dictionary<int, PortraitPic> faces = new Dictionary<int, PortraitPic>();
            foreach (ModInfo m in mods)
            {
                added += m.Added.Count;
                foreach (PortraitPic p in m.Portraits)
                {
                    PortraitPic prev;
                    if (faces.TryGetValue(p.Number, out prev) && !SameFile(prev.File, p.File)) AddClash(found, prev.Mod, m, "portraits", p.Number + (p.Label.Length > 0 ? " " + p.Label : ""));
                    faces[p.Number] = p;
                }
                foreach (KeyValuePair<int, List<Change>> kv in m.Scenarios)
                {
                    int camp = Array.IndexOf(CampaignFiles, kv.Key);
                    string where = camp >= 0 ? "scenario " + (camp + 1) : "scenario file " + kv.Key;
                    Dictionary<string, Change> last = new Dictionary<string, Change>();      // a repeated line replaces the earlier one
                    foreach (Change c in kv.Value) last[kv.Key + "|" + c.Field.Table + "|" + c.Index + "|" + c.Field.Name] = c;
                    foreach (KeyValuePair<string, Change> lc in last)
                    {
                        string key = lc.Key; Change c = lc.Value;
                        KeyValuePair<ModInfo, uint> prev;
                        if (owner.TryGetValue(key, out prev) && prev.Value != c.Value && prev.Key != m)
                        {
                            string n = NameOf == null ? null : NameOf(c.Field.Table, c.Index);
                            AddClash(found, prev.Key, m, where, (n ?? c.Field.Table + " " + c.Index) + " " + c.Field.Name);
                        }
                        owner[key] = new KeyValuePair<ModInfo, uint>(m, c.Value);
                    }
                }
                foreach (ExePatch p in m.Patches)
                    for (int i = 0; i < p.New.Length; i++)
                    {
                        KeyValuePair<ModInfo, byte> prev;
                        if (bytes.TryGetValue(p.Offset + i, out prev) && prev.Value != p.New[i] && prev.Key != m)
                            AddClash(found, prev.Key, m, "the game program", "byte " + (p.Offset + i).ToString("X"));
                        bytes[p.Offset + i] = new KeyValuePair<ModInfo, byte>(m, p.New[i]);
                    }
            }
            List<string> outl = new List<string>();
            foreach (Clash c in found)
                outl.Add(string.Format("{0} and {1} both change {2}: {3}{4}. {1} wins.", c.A.Name == c.B.Name ? c.A.Name + " (folder " + c.A.Folder + ")" : c.A.Name,
                    c.A.Name == c.B.Name ? c.B.Name + " (folder " + c.B.Folder + ")" : c.B.Name, c.Where, string.Join(", ", c.Samples.ToArray()),
                    c.Count > c.Samples.Count ? " and " + (c.Count - c.Samples.Count) + " more" : ""));
            if (added > MaxAdded) outl.Add("Too many added scenarios: " + added + " are ticked, the game can show " + MaxAdded + ".");
            return outl;
        }

        public static bool SameFile(string a, string b)
        {
            byte[] x = File.ReadAllBytes(a), y = File.ReadAllBytes(b); if (x.Length != y.Length) return false;
            for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false;
            return true;
        }

        public static string Summary(ModInfo m)
        {
            StringBuilder sb = new StringBuilder();
            List<int> nums = new List<int>(m.Scenarios.Keys); nums.Sort();
            foreach (int n in nums) 
            {
                int camp = Array.IndexOf(CampaignFiles, n); NewScenario o; string more0 = "";
                if (m.Originals.TryGetValue(n, out o)) for (int k = 0; k < Options.Length; k++) if ((o.Flags >> k & 1) != 0) more0 += ", " + Options[k].Key + (Options[k].Value ? " on" : " off");
                sb.AppendFormat(camp < 0 ? "Changes scenario file {0:D2} ({1} changes{2})\r\n" : "Changes original scenario {0} ({1} changes{2})\r\n", camp < 0 ? n : camp + 1, m.Scenarios[n].Count, more0);
            }
            foreach (NewScenario s in m.Added) sb.AppendFormat("Adds scenario: {0} ({1} changes){2}\r\n", s.Title, s.Changes.Count, NeedsWide(s.Changes) ? "\r\n   [51] needs \"51 factions\"" : "");
            List<int> rl = new List<int>(m.RulerLimits.Keys); rl.Sort();
            foreach (int k in rl) sb.AppendFormat("Campaign {0}: {1} selectable rulers\r\n", k, m.RulerLimits[k]);
            int more = m.Portraits.FindAll(p => p.Number >= Portraits.Stock).Count, other = m.Portraits.Count - more;
            if (other > 0) sb.AppendFormat("Changes {0} portrait{1}\r\n", other, other == 1 ? "" : "s");
            if (more > 0) sb.AppendFormat("Adds {0} portrait{1}\r\n", more, more == 1 ? "" : "s");
            if (m.Patches.Count > 0) sb.AppendFormat("EXE patches: {0}\r\n", m.Patches.Count);
            return sb.ToString();
        }

        static void WriteFile(string path, byte[] data)
        {
            string tmp = path + ".tmp";
            File.WriteAllBytes(tmp, data);
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        static void Redirect(byte[] exe, int num)
        {
            byte[] pat = Encoding.ASCII.GetBytes(string.Format("sndata{0:D2}.s6", num));
            int hit = -1, hits = 0;
            for (int i = 1; i + pat.Length < exe.Length; i++)
            {
                if (exe[i - 1] != 0 || exe[i + pat.Length] != 0) continue;
                bool ok = true;
                for (int j = 0; j < pat.Length && ok; j++)
                {
                    byte a = exe[i + j]; if (a >= 'A' && a <= 'Z') a += 32;
                    ok = a == pat[j];
                }
                if (ok) { hit = i; hits++; }
            }
            if (hits != 1) throw new ModException(string.Format("Scenario {0}: its file name was found {1} times in the EXE.", num, hits));
            exe[hit + 9] = (byte)'M'; exe[hit + 10] = (byte)'D';
        }

        // ---------------- lists (game places officers by these) ----------------

        static List<int> Chain(byte[] b, int head, Func<int, int> next, int limit)
        {
            List<int> outl = new List<int>(); int x = head;
            while (x >= 0 && x < limit && !outl.Contains(x)) { outl.Add(x); x = S16(b, next(x)); }
            return outl;
        }

        static void Relink(byte[] b, List<int> items, int headOff, Func<int, int> next)
        {
            Put16(b, headOff, items.Count > 0 ? items[0] : -1);
            for (int i = 0; i < items.Count; i++) Put16(b, next(items[i]), i + 1 < items.Count ? items[i + 1] : -1);
        }

        public static void RebuildChains(byte[] b)
        {
            Func<int, int> nextOff = s => OffTable + s * OffStride + 0x74; int facs = FactionsOf(b);
            if (IsWide(b)) PackRelations(b);
            for (int c = 0; c < CityCount; c++)
            {
                int city = CityTable + c * CityStride;
                List<int> want = new List<int>();
                for (int s = 0; s < OffCount; s++)
                    if (S16(b, OffTable + s * OffStride + 0x4C) == c && S16(b, OffTable + s * OffStride + 0x22) != 5) want.Add(s);
                List<int> old = Chain(b, S16(b, city + 0x4E), nextOff, OffCount).FindAll(s => want.Contains(s));
                List<int> fresh = want.FindAll(s => !old.Contains(s));
                int pre = S16(b, city + 0x10);
                if (fresh.Contains(pre)) { fresh.Remove(pre); if (old.Count == 0 || old[0] != pre) old.Insert(0, pre); }
                old.AddRange(fresh);
                Relink(b, old, city + 0x4E, nextOff);
            }
            // rank holders: rank +0x16 + 2 * faction -> officer (from officer Rank, serving officers only)
            for (int k = 0; k < RankCount; k++)
            {
                int[] hold = new int[facs];
                for (int f = 0; f < facs; f++) hold[f] = -1;
                for (int s = 0; s < OffCount; s++)
                {
                    int o = OffTable + s * OffStride, f = S16(b, o + 0x2C);
                    if (S16(b, o + 0x4E) != k || S16(b, o + 0x22) == 5) continue;
                    if (f >= 0 && f < facs && S16(b, o + 0x22) == 0 && hold[f] < 0) hold[f] = s; else Put16(b, o + 0x4E, -1);
                }
                for (int f = 0; f < facs; f++) Put16(b, f < FacCount ? RankTable + k * RankStride + 0x16 + 2 * f : ScenarioSize + Factions51.Posts + (k * Factions51.Extra + f - FacCount) * 2, hold[f]);
            }
            Func<int, int> nextCity = c => CityTable + c * CityStride + 0x50;
            for (int f = 0; f < facs; f++)
            {
                int fac = FacAt(f);
                List<int> want = new List<int>();
                for (int c = 0; c < CityCount; c++) if (S16(b, CityTable + c * CityStride + 0x0E) == f) want.Add(c);
                List<int> old = Chain(b, S16(b, fac + 0xA6), nextCity, CityCount).FindAll(c => want.Contains(c));
                List<int> fresh = want.FindAll(c => !old.Contains(c));
                int cap = S16(b, fac + 0x8A);
                if (old.Count == 0 && fresh.Contains(cap)) { fresh.Remove(cap); fresh.Insert(0, cap); }
                old.AddRange(fresh);
                Relink(b, old, fac + 0xA6, nextCity);
            }
        }

        // ---------------- checksums (see tools/s6check.py) ----------------

        static readonly int[,] OfficerWeights = { {0x1E, 2}, {0x20, 3}, {0x22, 4}, {0x24, 5}, {0x26, 6}, {0x30, 8}, {0x32, 9}, {0x34, 10}, {0x36, 11}, {0x38, 12}, {0x44, 13}, {0x46, 18}, {0x54, 19}, {0x56, 20}, {0x58, 21}, {0x5A, 22}, {0x5C, 47}, {0x76, 25}, {0x78, 26}, {0x7A, 27}, {0x7C, 28}, {0x7E, 29} };
        static readonly int[,] FactionRefWeights = { {0xA, 2}, {0x96, 3}, {0x86, 10}, {0x88, 11}, {0x8A, 12}, {0x8C, 14}, {0x8E, 15}, {0xA8, 16} };
        static readonly int[] CitySum = { 0x12, 0x14, 0x16, 0x18, 0x1C, 0x1E, 0x20, 0x22, 0x24, 0x26, 0x28, 0x2A, 0x2E, 0x30, 0x42, 0x44, 0x48, 0x4A };

        static int Ref(byte[] b, int o) { int v = U16(b, o); return v == 0xFFFF ? 0 : v; }

        static int Checksum(string table, byte[] b, int r, int i)
        {
            long s = i;
            switch (table)
            {
                case "officers":
                    for (int k = 0; k < OfficerWeights.GetLength(0); k++) s += (long)OfficerWeights[k, 1] * U16(b, r + OfficerWeights[k, 0]);
                    break;
                case "factions":
                    s += 4L * U32(b, r + 0x0C) + 5L * U32(b, r + 0x10);
                    for (int k = 0; k < 27; k++) s += U16(b, r + 0x14 + 2 * k);
                    for (int k = 0; k < FactionRefWeights.GetLength(0); k++) s += (long)FactionRefWeights[k, 1] * Ref(b, r + FactionRefWeights[k, 0]);
                    break;
                case "cities":
                    s += Ref(b, r + 0x0E);
                    foreach (int o in CitySum) s += U16(b, r + o);
                    break;
                case "provinces": s += 2L * U16(b, r + 0x10); break;
                case "locations": s += U16(b, r + 0x18) + U16(b, r + 0x1A) + b[r]; break;
                case "ranks":
                    s += U16(b, r + 0x12);
                    for (int o = 0x16; o < 0x4E; o += 2) s += U16(b, r + o);
                    break;
                case "items":
                    s += 2L * Ref(b, r + 0x10);
                    for (int k = 0; k < 6; k++) s += (long)(k + 3) * U16(b, r + 0x12 + 2 * k);
                    break;
                case "emperor": s += 2L * Ref(b, r + 0x0C) + 3L * U16(b, r + 0x0E) + 4L * U16(b, r + 0x10); break;
            }
            return (int)(s % 0xFFFF);
        }

        static readonly object[][] ChecksumTables = {
            new object[] { "officers", OffTable, OffStride, OffCount, 0x288 },
            new object[] { "factions", FacTable, FacStride, FacCount, 0xBE },
            new object[] { "cities", CityTable, CityStride, CityCount, 0x66 },
            new object[] { "provinces", ProvTable, ProvStride, ProvCount, 0x14 },
            new object[] { "locations", LocTable, LocStride, LocCount, 0x1C },
            new object[] { "ranks", RankTable, RankStride, RankCount, 0x4E },
            new object[] { "items", ItemTable, ItemStride, ItemCount, 0x20 },
            new object[] { "emperor", EmperorTable, EmperorStride, EmperorCount, 0x12 },
        };

        // file header (year, month, id, ...): checksum at 0x17D02
        static int HeaderChecksum(byte[] b)
        {
            long s = 0;
            foreach (int o in new int[] { 0, 2, 4, 0x40, 0x42, 0x6E }) s += S16(b, o);
            for (int o = 0x44; o < 0x64; o += 2) s += S16(b, o);
            s += (long)U16(b, 0x64) + U16(b, 0x66) + U32(b, 0x70) + U16(b, 0x74);
            return (int)((uint)(s & 0xFFFFFFFF) % 0xFFFF);
        }

        static int Walk(byte[] b, bool fix)
        {
            int bad = 0, hc = HeaderChecksum(b);
            if (U16(b, 0x17D02) != hc) { bad++; if (fix) Put16(b, 0x17D02, hc); }
            foreach (object[] t in ChecksumTables)
            {
                int bas = (int)t[1], stride = (int)t[2], count = (int)t[3], at = (int)t[4];
                for (int i = 0; i < count; i++)
                {
                    int r = bas + i * stride, want = Checksum((string)t[0], b, r, i);
                    if (U16(b, r + at) != want) { bad++; if (fix) Put16(b, r + at, want); }
                }
            }
            for (int f = FacCount; f < FactionsOf(b); f++)
            {
                int r = FacAt(f), want = Checksum("factions", b, r, f);
                if (U16(b, r + 0xBE) != want) { bad++; if (fix) Put16(b, r + 0xBE, want); }
            }
            return bad;
        }
        public static int CountBadChecksums(byte[] b) { return Walk(b, false); }
        public static int FixChecksums(byte[] b) { return Walk(b, true); }
    }

    // Select Ruler with pages, for scenarios with more than 18 rulers (source: tools/pagesasm.py). The three buttons for new rulers turn the pages.
    static class RulerPages
    {
        const int At = 0x492800, Room = 0x800, TableAt = 97;
        const string Code = "00000000000000000000000000000000840a0000880a00008c0a0000900a0000940a0000980a00009c0a0000a00a0000a40a0000a80a0000bc0a0000ac0a0000b00a0000b40a0000b80a0000c00a0000"
            + "c40a0000c80a00008b81440c00008b0485a0647700c3cccc535689cbe8e7ffffff89c6a10058930031d2b912000000f7f10431a2045893008d461131d2f7f10430c70505589300202f2000a208589300"
            + "c605095893000066c7050c5893003c00680c589300686c05000089d9e89aa6daff66c7050c5893003e00680c589300687005000089d9e880a6daff6804589300686e05000089d9e86fa6daff686c0500"
            + "0089d9e8d6a5daff89c1ff3500589300e8baa8daff687005000089d9e8bda5daff89c18b150058930083c21231c039f20f9cc050e896a8daff5e5bc3c705005893000000000051e8f017d2ff8b0c24e8"
            + "14ffffff5983f8127e05e819ffffffc3c745fc00000000568b350058930085f6741f837df40074198d45f4508d45d0508b4dc881c1e00a0000e832e8aeff4eebdd5ee9d117d2ffcc8b4dc8e8c8feffff"
            + "2b050058930083f8127e05b8120000003945fc7d05e9c717d2ffe95618d2ffcca1005893000145f48b4de481c1e00a0000e97f05d2ffcccc8b4df82b0d00589300894de4e90e07d2ffcccccc5589e583"
            + "ec0853565789cb31f6ff34b5f064770089d9e8d7a4daff89c16a05e87da7daffff34b54465770089d9e8c0a4daff89c16a05e866a7daff8b14b510589300c70413000000004683fe127cbe8d8be00a00"
            + "00e85ae7aeff8945fc8b3d00589300f7df837dfc00743e8d45fc508d45f8508d8be00a0000e856e7aeff8b0083ff12732131c939848b200c000074084183f9087cf1eb0e8b0cbd10589300c7040b0100"
            + "000047ebbc89d9e8a016d2ff89d9e8d5fdffff5f5e5bc9c35389cb31c08983cc0a00008983d00a00008983d40a0000e8a4fdffff85d2742e7c158b0d0058930083c11239c17d1f890d00589300eb1083"
            + "3d00589300127c0e832d005893001289d9e8f6feffff6a0089d9e86999daff5bc3cccccce85ffdffff83f8127e07baffffffffeb935589e551894dfce9a4f4d1ffcccccce83ffdffff83f8127e0aba00"
            + "000000e970ffffff5589e551894dfce90af5d1ffe81ffdffff83f8127e0aba01000000e950ffffff5589e551894dfce973f5d1ff";
        static readonly int[] Places = { 0x654CBD, 0x657146, 0x657158, 0x655F3C, 0x6560E1, 0x654FAE, 0x655037, 0x6550C0 }, Targets = { 0x93592C, 0x935950, 0x935988, 0x9359B0, 0x9359C8, 0x935AF4, 0x935B14, 0x935B34 };
        static readonly string[] Old = { "e86a240000", "c745fc00000000", "8b4dc88b91440c0000", "8b4de481c1e00a0000", "8b4df8894de4", "558bec51894dfc", "558bec51894dfc", "558bec51894dfc" };

        /// There is room for the code in this EXE.
        public static bool Fits(byte[] exe)
        {
            if (exe.Length < At + Room) return false; for (int i = 0; i < Room; i++) if (exe[At + i] != 0) return false;
            for (int k = 0; k < Places.Length; k++) for (int i = 0; i < Old[k].Length / 2; i++) if (exe[Places[k] - 0x400000 + i] != Convert.ToByte(Old[k].Substring(2 * i, 2), 16)) return false;
            int h = Header(exe); return h > 0;
        }

        /// The header of the section with the texts of the English patch.
        static int Header(byte[] exe)
        {
            int pe = BitConverter.ToInt32(exe, 60), n = BitConverter.ToUInt16(exe, pe + 6), h = pe + 24 + BitConverter.ToUInt16(exe, pe + 20);
            for (int i = 0; i < n; i++, h += 40) { int raw = BitConverter.ToInt32(exe, h + 20); if (BitConverter.ToInt32(exe, h + 12) == 0x52E000 && raw <= At && raw + BitConverter.ToInt32(exe, h + 16) >= At + Room) return h; }
            return 0;
        }

        static void Put(byte[] b, int o, int v) { for (int i = 0; i < 4; i++) b[o + i] = (byte)(v >> (8 * i)); }

        /// To be called last: the list of ruler limits may have moved.
        public static void Apply(byte[] exe)
        {
            int table = BitConverter.ToInt32(exe, 0x257167), h = Header(exe);
            for (int i = 0; i < Code.Length / 2; i++) exe[At + i] = Convert.ToByte(Code.Substring(2 * i, 2), 16);
            Put(exe, At + TableAt, table);
            for (int k = 0; k < Places.Length; k++) { int o = Places[k] - 0x400000; exe[o] = (byte)(k == 0 ? 0xE8 : 0xE9); Put(exe, o + 1, Targets[k] - (Places[k] + 5)); for (int i = 5; i < Old[k].Length / 2; i++) exe[o + i] = 0x90; }
            exe[h + 39] |= 0x20;   // the section may hold code
            Put(exe, h + 8, Math.Max(BitConverter.ToInt32(exe, h + 8), At + Room - BitConverter.ToInt32(exe, h + 20)));
        }
    }
}
