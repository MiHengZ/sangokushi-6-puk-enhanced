// RTK VI Enhanced: game rules the player can change (difficulty, disasters, tribes, uprisings, officers' discontent, titles).
// Every rule is a small change in the copy of the game program that the launcher starts; at the original values nothing is changed.
using System; using System.Collections.Generic; using System.Drawing; using System.Globalization; using System.IO; using System.Text; using System.Windows.Forms;

namespace San6Launcher
{
    sealed class Rule
    {
        public string Key, Group, Label, Unit, Help; public int Min, Max, Stock;
        /// The rule has a value of its own for the game's Advanced setting: the rule that holds it, and in that one Second is true.
        public Rule Advanced; public bool Second;
        public bool Toggle { get { return Min == 0 && Max == 1; } }
    }

    static class GameRules
    {
        public const string FileName = "San6WPK_EN_Rules.ini";
        public static readonly string[] Groups = { "Difficulty", "Disasters", "Dreams and discontent", "Titles", "New factions", "Tribes" };

        static Rule R(int g, string key, string label, string unit, int min, int max, int stock, string help)
        { return new Rule { Group = Groups[g], Key = key, Label = label, Unit = unit, Min = min, Max = max, Stock = stock, Help = help }; }

        /// A rule with one value for Beginner and one for Advanced; the second is stored as "<key>Advanced".
        static Rule P(int g, string key, string label, string unit, int min, int max, int stock, int advanced, string help)
        { Rule r = R(g, key, label, unit, min, max, stock, help); r.Advanced = R(g, key + "Advanced", label, unit, min, max, advanced, help); r.Advanced.Second = true; return r; }
        static Rule[] Expand(params Rule[] a) { List<Rule> l = new List<Rule>(); foreach (Rule r in a) { l.Add(r); if (r.Advanced != null) l.Add(r.Advanced); } return l.ToArray(); }

        public static readonly Rule[] All = Expand(
            P(0, "ReinforceMonths", "No reinforcements against a small player for", "months", 0, 1200, 24, 0, "Computer armies attacking you get no reinforcements while you hold few cities (next rule). 0 = no limit."),
            R(0, "ReinforceCities", "A player is small with up to", "cities", 1, 50, 3, "For the rule above."),
            P(0, "PlotOfficers", "Officers a computer ruler uses for plots", "a month", 1, 10, 1, 2, "For each kind of plot: enticing, rumours, incitement, revolts, infiltration."),
            P(0, "PlotMinChance", "Computer plots against you: chance at least", "%", 0, 100, 30, 50, "Below this chance of success the computer does not try. Higher = fewer attempts, but more of them succeed."),
            P(0, "RecruitOfficers", "Officers a computer ruler recruits", "a month", 1, 10, 1, 2, "Free officers and those of other rulers, each. Cao Cao recruits up to 3, or more if you set more."),
            P(0, "RecruitSpare", "The computer leaves your officers alone", "%", 0, 100, 80, 0, "How often it passes over one of your cities when it looks for officers to recruit."),
            P(0, "SearchOfficers", "Officers a computer ruler sends to search", "a month", 1, 10, 1, 2, "Cao Cao sends up to 3, or more if you set more."),
            R(0, "WorkVigorPlayer", "Vigor your officers lose in domestic work", "", 0, 100, 20, "The same on both settings."),
            P(0, "WorkVigor", "Vigor the computer's officers lose", "", 0, 100, 10, 0, "In domestic work. This is the computer's biggest advantage on Advanced."),
            P(0, "AudienceChance", "Computer rulers see the Emperor", "% a month", 0, 100, 16, 25, "Only the ruler who holds him. An audience can bring a title."),
            P(0, "DecreeStart", "No decrees against anyone in the first", "months", 0, 1200, 6, 3, "Afterwards a computer ruler who holds the Emperor gives rivals titles and orders them against an enemy."),
            P(0, "DecreeRivals", "Rivals ordered against an enemy at once", "", 1, 20, 1, 2, "By a computer ruler who holds the Emperor."),
            P(0, "DecreePlayer", "Extra points for choosing you as that enemy", "points", 0, 100, 0, 20, "The computer picks the ruler with the most points. Hostility gives 20 to 100, a main enemy 60 more."),

            R(1, "EpidemicChance", "Epidemics: chance that one breaks out", "%", 0, 1000, 100, "100 = as in the original: 4% in spring, 6% in summer and autumn, 10% in winter. 200 = twice as often, 0 = never."),
            R(1, "EpidemicCities", "Epidemics: cities hit at the start", "%", 0, 100, 10, "Each city's chance when one breaks out. It can spread to neighbouring cities later."),
            R(1, "LocustChance", "Locusts: chance that they appear", "%", 0, 1000, 100, "100 = as in the original: 3% in spring, 6% in summer, 9% in autumn, never in winter."),
            R(1, "LocustCities", "Locusts: cities hit at the start", "%", 0, 100, 10, "Each city's chance when they appear. They move on to neighbouring cities."),
            R(1, "TyphoonChance", "Typhoon", "% a year", 0, 100, 25, "One a year at most, in summer. It moves from the coast through several cities."),
            R(1, "FloodChance", "Floods in a year without a typhoon", "% a year", 0, 100, 20, "In summer, in the cities along one of the rivers."),
            R(1, "FloodTyphoon", "Floods in a year with a typhoon", "% a year", 0, 100, 40, "In most of the cities the typhoon has passed through."),
            R(1, "GoodHarvest", "Good harvest", "% a year", 0, 100, 35, "In autumn, in up to 15 cities."),
            R(1, "PoorHarvest", "Poor harvest", "% a year", 0, 100, 25, "In autumn, in up to 10 cities, mostly those hit by a typhoon or a flood. Only in years without a good harvest."),

            R(2, "DiscontentGain", "Discontent gained", "%", 0, 300, 100, "How strongly officers react to what they dislike. 50 = half as much, 0 = they never become discontented."),
            R(2, "DiscontentRelief", "Discontent relieved", "%", 0, 500, 100, "How much orders they like, meetings, ranks and items calm them down. 200 = twice as much."),
            R(2, "DiscontentMonthly", "Discontent added every month", "points", 0, 5, 1, "Every officer gains this each month, whatever you do. The percentage for discontent gained applies to it too."),

            R(3, "AnyDream", "Any officer can propose a title or a palace", "", 0, 1, 0, "Originally only officers with the right dream do: mostly Hegemony, sometimes Royal Aide or Advancement."),
            R(3, "DukeBelow", "Duke: the Emperor's virtue is below", "", 1, 101, 30, "For a Chancellor who holds the Emperor. 101 = his virtue does not matter."),
            R(3, "KingBelow", "King: the Emperor's virtue is below", "", 1, 101, 20, "For a Duke who holds the Emperor."),
            R(3, "KingBelowMinister", "King without being Duke first: below", "", 1, 101, 10, "For a Chancellor who holds the Emperor."),
            R(3, "AbdicationAtMost", "Emperor by abdication: virtue at most", "", 0, 100, 0, "For a King who holds the Emperor in the imperial capital."),
            R(3, "ClaimKingVirtue", "Declare yourself King: your virtue is at least", "", 0, 100, 10, "Without the Emperor, when a rival is already King."),
            R(3, "ClaimEmperorVirtue", "Declare yourself Emperor: your virtue is at least", "", 0, 100, 20, "With the Imperial Seal, or as a King after the Emperor has abdicated to someone else."),
            R(3, "RefusalEmperor", "Refusing the Emperor: his virtue drops by", "points", 0, 50, 5, "In an audience."),
            R(3, "RefusalRuler", "Refusing the Emperor: your virtue drops by", "points", 0, 50, 5, "In an audience."),
            R(3, "TitleHostility", "Hostility of the rivals after a new title", "%", 0, 500, 100, "Originally 10 points when you declare yourself King and 15 to 30 when you become Emperor."),

            R(4, "UprisingChance", "Chance that free officers seize a city", "% a month", 0, 100, 100, "Rolled once a month, when at least one city fulfils the conditions below. 0 = never. A free place among the factions is needed."),
            R(4, "UprisingOfficers", "Free officers needed in the city", "", 1, 10, 3, "The city must also have no officers in service, whether it has an owner or not."),
            R(4, "UprisingAmbitious", "of these with an ambitious dream", "", 0, 10, 2, "Hegemony, Conquest or Advancement."),
            R(4, "UprisingOrder", "Public order in the city is below", "", 1, 101, 60, "101 = public order does not matter."),
            R(4, "UprisingEmptyOnly", "Only in cities without an owner", "", 0, 1, 0, "Originally they also take cities whose owner left no officers there."),

            R(5, "RaidChance", "Chance that a tribe attacks", "% a month", 0, 100, 4, "Each tribe, against a random neighbouring city."),
            P(5, "RaidStart", "No attacks in the first", "months", 0, 1200, 12, 6, "Counted from the start of the scenario."),
            R(5, "RaidSpare", "Rulers with one city are spared", "%", 0, 100, 95, "How often a tribe calls off an attack on a ruler's last city."),
            R(5, "RaidKeep", "Tribes keep the cities they take", "", 0, 1, 0, "Originally they go home and leave the city empty."),
            R(5, "TribeTroops", "Tribal troops grow up to", "", 0, 3000, 300, "Of the tribe's own kind, in its village."),
            R(5, "TribeGrowth", "Tribal troops gained a month", "", 0, 120, 20, "While they are below the limit."),
            R(5, "TribeGold", "Gold a tribe always has", "", 0, 30000, 1000, "Filled up again when it is less."),
            R(5, "TribeFood", "Food a tribe always has", "", 0, 30000, 2000, "Filled up again when it is less."),
            R(5, "TribeRevolt", "Chance that a conquered village revolts", "%", 0, 500, 100, "100 = as in the original: 1 to 5% a month, 15% when it is cut off or has no officers or troops.")
        );

        public static Dictionary<string, int> Stock() { Dictionary<string, int> d = new Dictionary<string, int>(); foreach (Rule r in All) d[r.Key] = r.Stock; return d; }

        public static Dictionary<string, int> Load(string gameDir)
        {
            Dictionary<string, int> d = Stock(); string f = Path.Combine(gameDir, FileName);
            if (!File.Exists(f)) return d; bool old = false;
            foreach (string line in File.ReadAllLines(f))
            {
                int e = line.IndexOf('='), v; if (e < 1) continue;
                Rule r = Array.Find(All, x => string.Equals(x.Key, line.Substring(0, e).Trim(), StringComparison.OrdinalIgnoreCase));
                if (r != null && int.TryParse(line.Substring(e + 1).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) d[r.Key] = Math.Max(r.Min, Math.Min(r.Max, v)); if (r != null && r.Key == "RaidStart") old = true; if (r != null && r.Key == "RaidStartAdvanced") old = false;
            }
            if (old) d["RaidStartAdvanced"] = d["RaidStart"] / 2;   // files of the first version, with one value for both settings
            return d;
        }

        public static void Save(string gameDir, Dictionary<string, int> d)
        {
            StringBuilder s = new StringBuilder("; Game rules of RTK VI Enhanced. Only rules that differ from the original game are listed.\r\n[Rules]\r\n"); string f = Path.Combine(gameDir, FileName);
            foreach (Rule r in All) if (d[r.Key] != r.Stock || r.Advanced != null && d[r.Advanced.Key] != r.Advanced.Stock || r.Second && d[Of(r.Key).Key] != Of(r.Key).Stock) s.Append(r.Key).Append('=').Append(d[r.Key].ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            if (Changed(d) == 0) { if (File.Exists(f)) File.Delete(f); return; }
            File.WriteAllText(f, s.ToString());
        }

        static Rule Of(string advanced) { return Array.Find(All, x => x.Advanced != null && x.Advanced.Key == advanced); }

        public static int Changed(Dictionary<string, int> d) { int n = 0; foreach (Rule r in All) if (!r.Second && (d[r.Key] != r.Stock || r.Advanced != null && d[r.Advanced.Key] != r.Advanced.Stock)) n++; return n; }

        // ---------------- changing the program ----------------

        // rulesasm.py: scales a number by a percentage (the rest decides by chance), entries for discontent up / down, hostility, uprising, empty cities
        const int Block = 0x493C00; const uint BlockAt = 0x936C00;
        const string Code = "0fafc231d2b964000000f7f15052e8fc7ec2ff83c4045901c8c3518b4424088b15006c9300e8d6ffffff89442408595589e551894dfce97644adff518b4424"
            + "088b15046c9300e8b5ffffff89442408595589e551894dfce9b944adff518b44240c8b15086c9300e894ffffff8944240c595589e56affe9244bc0ff51ff350c6c9300e8887ec2ff83c4"
            + "045985c07405e9ba46d4ff31c0c208008b4424048b40483b05c8db77007505e9a6e5d6ff31c0c3";
        const uint Up = 0x936C2A, Down = 0x936C4B, Hostile = 0x936C6C, Rise = 0x936C8B, Free = 0x936CA9;

        // rulesasm2.py: rules with one value for Beginner and one for Advanced; the code starts behind ten numbers
        const int Pairs = 0x493E00; static readonly string[] PairKeys = { "ReinforceMonths", "PlotMinChance", "WorkVigor", "DecreePlayer", "RecruitSpare" };
        const string PairCode = "508d8d98feffffe8fcb4aeff89c1e8366fd1ff5985c98b0d006e930074068b0d046e930085c9740939c87f05e91d72afffe99472afff508d4de8e8c9b4aeff89c1e89021c1ff5985c0741da1086e930085c97405a10c6e93003945f87d05e95e99afffe94e9aafffe93e9aafff508d4dece892b4aeff89c1"
            + "e85921c1ff5985c0741da1086e930085c97405a10c6e93003945f87d05e9959aafffe9d19bafffe9c19bafff837dfc00750bff35106e9300e90d1fd7ffff35146e9300e9021fd7ff8b0d186e9300837db40074068b0d1c6e9300014df0e90fe0afffa1206e9300837dbc007405a1246e930050e8077cc2ffe90dceafff";
        const uint Protect = 0x936E28, PlotA = 0x936E5E, PlotB = 0x936E95, Vigor = 0x936ECC, Enemy = 0x936EE8, Spare = 0x936F02;

        /// Puts the rules into the game program. Values equal to the original leave the program as it is.
        public static void Apply(byte[] exe, Dictionary<string, int> d)
        {
            if (Changed(d) == 0) return;
            if (exe.Length < Block + 0x400) throw new ModException("Unsupported game EXE: the game rules cannot be changed.");
            Patcher p = new Patcher { Exe = exe, D = d };
            if (p.Any("DiscontentGain", "DiscontentRelief", "TitleHostility", "UprisingChance", "UprisingEmptyOnly"))
            {
                for (int i = 0; i < 0x400; i++) if (exe[Block + i] != 0) throw new ModException("The game rules cannot be changed: another mod uses their place in the EXE.");
                string[] pct = { "DiscontentGain", "DiscontentRelief", "TitleHostility", "UprisingChance" };
                for (int i = 0; i < 4; i++) p.Put32(Block + 4 * i, d[pct[i]]);
                for (int i = 0; i < Code.Length / 2; i++) exe[Block + 16 + i] = Convert.ToByte(Code.Substring(2 * i, 2), 16);
            }
            if (p.Any("DiscontentGain")) p.Jump(0x40B0BA, "558bec51894dfc", 0xE9, Up);
            if (p.Any("DiscontentRelief")) p.Jump(0x40B11E, "558bec51894dfc", 0xE9, Down);
            if (p.Any("TitleHostility")) p.Jump(0x53B7AA, "558bec6aff", 0xE9, Hostile);
            if (p.Any("UprisingChance")) p.Jump(0x6A51F3, "e86661fdff", 0xE8, Rise);
            if (p.Any("UprisingEmptyOnly")) p.Value32(0x6A51E9, "68", 0x6A5263, (int)Free);

            bool pairs = false; foreach (string k in PairKeys) if (p.Any(k, k + "Advanced")) pairs = true;
            if (pairs)
            {
                for (int i = 0; i < 0x200; i++) if (exe[Pairs + i] != 0) throw new ModException("The game rules cannot be changed: another mod uses their place in the EXE.");
                for (int i = 0; i < PairKeys.Length; i++) { p.Put32(Pairs + 8 * i, d[PairKeys[i]]); p.Put32(Pairs + 8 * i + 4, d[PairKeys[i] + "Advanced"]); }
                for (int i = 0; i < PairCode.Length / 2; i++) exe[Pairs + 40 + i] = Convert.ToByte(PairCode.Substring(2 * i, 2), 16);
                p.Jump(0x42E057, "85c00f8593000000", 0xE9, Protect);
                p.Jump(0x4308B1, "85c0741e8d4de8", 0xE9, PlotA); p.Jump(0x430A6B, "85c0741e8d4dec", 0xE9, PlotB);
                p.Jump(0x6A8DE2, "837dfc0075116a0a", 0xE9, Vigor);
                p.Bytes(0x434EF3, "741c", "9090"); p.Jump(0x434F08, "8b4df083c114894df0", 0xE9, Enemy);
                p.Bytes(0x433D0B, "7529", "9090"); p.Jump(0x433D23, "6a50e8f5ad1200", 0xE9, Spare);
            }
            p.Byte("ReinforceCities", 0x42E0A4, "83bd68feffff", 0);
            string[] plot = { "c78570ffffff", "c78500ffffff", "c78540ffffff", "c745a8", "c78540ffffff", "c7853cffffff", "c78514ffffff" };
            int[] plotB = { 0x430CC5, 0x43127E, 0x4317BF, 0x431BA6, 0x431F92, 0x432574, 0x432AB7 }, plotA = { 0x430CB9, 0x43126B, 0x4317AC, 0x431B9D, 0x431F7F, 0x432561, 0x432AAB };
            for (int i = 0; i < 7; i++) p.Two("PlotOfficers", plotB[i], plotA[i], plot[i]);
            p.Two("RecruitOfficers", 0x433A3F, 0x433A33, "c78548ffffff"); p.Two("RecruitOfficers", 0x433E47, 0x433E3B, "c78548ffffff");
            p.Two("SearchOfficers", 0x434119, 0x43410D, "c7856cffffff");
            int most = Math.Max(3, Math.Max(d["RecruitOfficers"], d["RecruitOfficersAdvanced"]));   // the ruler who recruits more than the others
            if (most > 3) { p.Value32(0x433A62, "c78548ffffff", 3, most); p.Value32(0x433E6A, "c78548ffffff", 3, most); }
            most = Math.Max(3, Math.Max(d["SearchOfficers"], d["SearchOfficersAdvanced"])); if (most > 3) p.Value32(0x43413C, "c7856cffffff", 3, most);
            p.Byte("WorkVigorPlayer", 0x6A8DCF, "6a", 0);
            p.Byte("AudienceChance", 0x435AD2, "6a", 0); p.Byte("AudienceChanceAdvanced", 0x435A92, "6a", 0);
            p.Two("DecreeStart", 0x435A07, 0x435A21, "c745fc"); p.Two("DecreeRivals", 0x435378, 0x435392, "c745b4");

            int[] epidemic = { 4, 6, 6, 10 }, locusts = { 3, 6, 9, 0 };   // per season, starting with spring
            for (int i = 0; i < 4; i++)
            {
                if (p.Any("EpidemicChance")) p.Set(0x77A380 + i, epidemic[i], Math.Min(100, (epidemic[i] * d["EpidemicChance"] + 50) / 100));
                if (p.Any("LocustChance")) p.Set(0x77A388 + i, locusts[i], Math.Min(100, (locusts[i] * d["LocustChance"] + 50) / 100));
            }
            p.Byte("EpidemicCities", 0x69B685, "6a", 0); p.Byte("LocustCities", 0x69CB89, "6a", 0); p.Byte("TyphoonChance", 0x696E33, "6a", 0);
            p.Int("FloodChance", 0x6973D9, "c745fc", 20, d["FloodChance"]); p.Int("FloodTyphoon", 0x6973F1, "c745fc", 40, d["FloodTyphoon"]);
            p.Byte("GoodHarvest", 0x6970D8, "6a", 0); p.Byte("PoorHarvest", 0x697267, "6a", 0);

            p.Byte("DiscontentMonthly", 0x6AA778, "6a", 0);
            if (d["AnyDream"] == 1)
                foreach (int a in new int[] { 0x530133, 0x53026C, 0x5303F4, 0x5304F2, 0x5306AD, 0x530A18, 0x530B54 }) p.Set(a, 0x74, 0xEB);
            p.Byte("DukeBelow", 0x5309FD, "83f8", 0);
            p.Byte("KingBelow", 0x53054C, "83f8", 0);
            p.Byte("KingBelowMinister", 0x53057B, "83f8", 0);
            if (p.Any("AbdicationAtMost")) { p.Set(0x530119, 0x85, 0x3C); p.Set(0x53011A, 0xC0, d["AbdicationAtMost"]); p.Set(0x53011B, 0x74, 0x76); }   // test eax,eax / je -> cmp al,n / jbe
            p.Byte("ClaimKingVirtue", 0x530680, "83f8", 0);
            p.Byte("ClaimEmperorVirtue", 0x530252, "83f8", 0); p.Byte("ClaimEmperorVirtue", 0x5303D9, "83f8", 0);
            p.Byte("RefusalEmperor", 0x486C67, "6a", 0); p.Byte("RefusalRuler", 0x486C78, "6a", 0);

            p.Byte("UprisingOfficers", 0x6A535B, "837db4", 0); p.Byte("UprisingOfficers", 0x6A4F33, "837d80", 0);
            p.Byte("UprisingAmbitious", 0x6A538B, "837dec", 0);
            p.Byte("UprisingOrder", 0x6A531F, "83f8", 0); p.Byte("UprisingOrder", 0x6A4EF5, "83f8", 0);

            p.Int("RaidChance", 0x42FED9, "c74588", 4, d["RaidChance"]);
            p.Two("RaidStart", 0x42FEE0, 0x42FF00, "c78518ffffff");
            p.Int("RaidSpare", 0x4303D8, "c745f0", 95, d["RaidSpare"]);
            if (d["RaidKeep"] == 1) p.Bytes(0x4D3A62, "0f840e010000", "e90f01000090");
            p.Int("TribeTroops", 0x42FF65, "3d", 300, d["TribeTroops"]);
            p.Byte("TribeGrowth", 0x42FF6C, "6a", 0);
            p.Int("TribeGold", 0x696010, "3d", 1000, d["TribeGold"]); p.Int("TribeGold", 0x696017, "68", 1000, d["TribeGold"]);
            p.Int("TribeFood", 0x69DD4C, "3d", 2000, d["TribeFood"]); p.Int("TribeFood", 0x69DD53, "68", 2000, d["TribeFood"]);
            int r = d["TribeRevolt"];
            p.Int("TribeRevolt", 0x6AD30E, "c745f0", 15, Math.Min(100, 15 * r / 100)); p.Int("TribeRevolt", 0x6AD33B, "b9", 25, r == 0 ? 100000 : Math.Max(1, 2500 / r));
        }

        sealed class Patcher
        {
            public byte[] Exe; public Dictionary<string, int> D;
            static readonly Dictionary<string, int> S = Stock();
            public bool Any(params string[] keys) { foreach (string k in keys) if (D[k] != S[k]) return true; return false; }
            static ModException Bad(int va) { return new ModException(string.Format("The game rules cannot be changed: the EXE code at {0:X} is different (another mod, or an unsupported version).", va - 0x400000)); }
            public void Set(int va, int old, int now) { int o = va - 0x400000; if (Exe[o] != old) throw Bad(va); Exe[o] = (byte)now; }
            public void Bytes(int va, string old, string now) { for (int i = 0; i < old.Length / 2; i++) Set(va + i, Convert.ToByte(old.Substring(2 * i, 2), 16), Convert.ToByte(now.Substring(2 * i, 2), 16)); }
            public void Put32(int o, int v) { for (int i = 0; i < 4; i++) Exe[o + i] = (byte)(v >> (8 * i)); }
            public void Value32(int va, string pre, int old, int now)
            {
                Bytes(va, pre, pre); int o = va - 0x400000 + pre.Length / 2;
                if (BitConverter.ToInt32(Exe, o) != old) throw Bad(va); Put32(o, now);
            }
            public void Int(string key, int va, string pre, int old, int now) { if (Any(key)) Value32(va, pre, old, now); }
            /// The values for Beginner and for Advanced, at two places.
            public void Two(string key, int va, int vaAdvanced, string pre) { Int(key, va, pre, S[key], D[key]); key += "Advanced"; Int(key, vaAdvanced, pre, S[key], D[key]); }
            /// A value in one byte (0-127); "add" is added to it.
            public void Byte(string key, int va, string pre, int add) { if (!Any(key)) return; Bytes(va, pre, pre); Set(va + pre.Length / 2, S[key] + add, D[key] + add); }
            public void Jump(int va, string old, byte op, uint to)
            {
                Bytes(va, old, old); int o = va - 0x400000; Exe[o] = op; Put32(o + 1, (int)to - (va + 5)); for (int i = 5; i < old.Length / 2; i++) Exe[o + i] = 0x90;
            }
        }
    }

    // ---------------- the window ----------------

    sealed class RulesForm : Form
    {
        readonly string gameDir; readonly Dictionary<string, Control> box = new Dictionary<string, Control>(); readonly Dictionary<string, Label> name = new Dictionary<string, Label>();
        readonly Label state = new Label(); readonly Font bold;

        public RulesForm(string gameDir)
        {
            this.gameDir = gameDir; Text = "Game Rules"; Font = new Font("Segoe UI", 9f); bold = new Font(Font, FontStyle.Bold);
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(760, 640);
            Label head = new Label { Text = "Changes to the rules of the English version. They also count for games you have already started, for you and the computer." };
            head.SetBounds(12, 10, 736, 20); Controls.Add(head);
            TabControl tabs = new TabControl(); tabs.SetBounds(12, 34, 736, 554); Controls.Add(tabs);
            Dictionary<string, int> d = GameRules.Load(gameDir); int tallest = 0;
            foreach (string g in GameRules.Groups)
            {
                TabPage page = new TabPage(g); page.UseVisualStyleBackColor = true; page.AutoScroll = true; tabs.TabPages.Add(page); int y = 10;
                bool pair = false;
                foreach (Rule rule in GameRules.All)
                {
                    if (rule.Group != g || rule.Second) continue; Rule r = rule;
                    if (r.Advanced != null && !pair)
                        for (int i = 0; i < 2; i++) { Label c = new Label { Text = i == 0 ? "Beginner" : "Advanced", TextAlign = ContentAlignment.MiddleCenter, Font = bold }; c.SetBounds(306 + 78 * i, y - 4, 78, 18); page.Controls.Add(c); }
                    if (r.Advanced != null && !pair) y += 16; pair = r.Advanced != null || pair;
                    Label l = new Label { Text = r.Label, TextAlign = ContentAlignment.MiddleLeft }; l.SetBounds(12, y, 294, 22); page.Controls.Add(l); name[r.Key] = l;
                    if (r.Toggle)
                    {
                        CheckBox c = new CheckBox { Text = "Yes", Checked = d[r.Key] == 1 }; c.SetBounds(310, y, 70, 22); c.CheckedChanged += delegate { Mark(); }; page.Controls.Add(c); box[r.Key] = c;
                    }
                    else
                    {
                        Number(page, r, d, 310, y); if (r.Advanced != null) Number(page, r.Advanced, d, 388, y);
                        Label u = new Label { Text = r.Unit, TextAlign = ContentAlignment.MiddleLeft }; u.SetBounds(r.Advanced != null ? 462 : 384, y, 76, 22); page.Controls.Add(u);
                    }
                    Label o = new Label { Text = "Original: " + (r.Toggle ? (r.Stock == 1 ? "yes" : "no") : r.Stock + (r.Advanced != null ? " / " + r.Advanced.Stock : "")), TextAlign = ContentAlignment.MiddleLeft, ForeColor = SystemColors.GrayText };
                    o.SetBounds(550, y, 140, 22); page.Controls.Add(o);
                    Label h = new Label { Text = r.Help, ForeColor = SystemColors.GrayText }; int lines = r.Help.Length > 112 ? 2 : 1; h.SetBounds(12, y + 22, 690, 17 * lines); page.Controls.Add(h);
                    y += 29 + 17 * lines;
                }
                tallest = Math.Max(tallest, y);
            }
            // tall enough for the longest page; a page only scrolls when the screen is too small
            int more = Math.Min(tallest + 34, Screen.FromPoint(Cursor.Position).WorkingArea.Height - 50 - (ClientSize.Height - tabs.Height)) - tabs.Height;
            ClientSize = new Size(ClientSize.Width, ClientSize.Height + more); tabs.Height += more;
            state.SetBounds(12, 598 + more, 340, 26); state.TextAlign = ContentAlignment.MiddleLeft; Controls.Add(state);
            Button reset = new Button { Text = "Original Values" }, ok = new Button { Text = "OK", DialogResult = DialogResult.OK }, no = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel };
            reset.SetBounds(416, 598 + more, 130, 28); ok.SetBounds(558, 598 + more, 90, 28); no.SetBounds(658, 598 + more, 90, 28);
            reset.Click += delegate { Dictionary<string, int> s = GameRules.Stock(); foreach (Rule r in GameRules.All) Put(r, s[r.Key]); };
            Controls.Add(reset); Controls.Add(ok); Controls.Add(no); AcceptButton = ok; CancelButton = no;
            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (DialogResult != DialogResult.OK) return;
                try { GameRules.Save(this.gameDir, Values()); }
                catch (Exception ex) { e.Cancel = true; MessageBox.Show(this, "The rules could not be saved:\n\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            Mark();
        }

        void Number(Control page, Rule r, Dictionary<string, int> d, int x, int y)
        {
            NumericUpDown n = new NumericUpDown { Minimum = r.Min, Maximum = r.Max, Value = d[r.Key] }; n.SetBounds(x, y, 70, 22);
            n.ValueChanged += delegate { Mark(); }; page.Controls.Add(n); box[r.Key] = n;
        }

        void Put(Rule r, int v) { CheckBox c = box[r.Key] as CheckBox; if (c != null) c.Checked = v == 1; else ((NumericUpDown)box[r.Key]).Value = v; }
        Dictionary<string, int> Values()
        {
            Dictionary<string, int> d = new Dictionary<string, int>();
            foreach (Rule r in GameRules.All) { CheckBox c = box[r.Key] as CheckBox; d[r.Key] = c != null ? (c.Checked ? 1 : 0) : (int)((NumericUpDown)box[r.Key]).Value; }
            return d;
        }
        void Mark()
        {
            if (box.Count < GameRules.All.Length) return; Dictionary<string, int> d = Values(); int n = GameRules.Changed(d);
            foreach (Rule r in GameRules.All) if (!r.Second) name[r.Key].Font = d[r.Key] != r.Stock || r.Advanced != null && d[r.Advanced.Key] != r.Advanced.Stock ? bold : Font;
            state.Text = n == 0 ? "All rules are as in the original game." : n == 1 ? "1 rule changed." : n + " rules changed.";
        }
    }
}
