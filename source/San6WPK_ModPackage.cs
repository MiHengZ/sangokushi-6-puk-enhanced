// San6WPK_ModPackage.cs
// Sharing mods as one .zip file: export, import and delete. Used by the launcher's Mods window and the scenario editor.
// Only the text files and portraits a mod consists of are read from or written to a package; anything else in a zip is ignored.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace San6Launcher
{
    sealed class ZipItem { public string Name; public byte[] Data; public DateTime Time; }

    static class ModPackage
    {
        public const string Filter = "Mod package (*.zip)|*.zip";
        const int MaxFile = 4 << 20, MaxTotal = 32 << 20;
        static readonly Regex allowed = new Regex(@"^(mod\.ini|SNDATA\d\d\.txt|(NEW_|README)[^:*?""<>|]{0,80}\.txt)$", RegexOptions.IgnoreCase);

        // the part of a mod's file name after its folder: "mod.ini", "Portraits/0005 Yuan Shao.png"
        static bool Belongs(string rel)
        {
            string sub = Portraits.SubFolder + "/";
            return rel.StartsWith(sub, StringComparison.OrdinalIgnoreCase) ? Portraits.NameRx.IsMatch(rel.Substring(sub.Length)) : allowed.IsMatch(rel);
        }
        static string SubDir(string dir) { return Path.Combine(dir, Portraits.SubFolder); }

        // ---------- zip ----------

        static uint Crc(byte[] d)
        {
            uint c = 0xFFFFFFFF;
            foreach (byte b in d) { c ^= b; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? c >> 1 ^ 0xEDB88320u : c >> 1; }
            return ~c;
        }

        public static void WriteZip(string path, IList<ZipItem> files)
        {
            using (MemoryStream all = new MemoryStream(), dir = new MemoryStream())
            {
                BinaryWriter w = new BinaryWriter(all), c = new BinaryWriter(dir);
                foreach (ZipItem f in files)
                {
                    DateTime t = f.Time.Year < 1980 ? new DateTime(1980, 1, 1) : f.Time; ushort time = (ushort)(t.Hour << 11 | t.Minute << 5 | t.Second / 2), date = (ushort)(t.Year - 1980 << 9 | t.Month << 5 | t.Day);
                    byte[] name = Encoding.UTF8.GetBytes(f.Name), packed;
                    using (MemoryStream m = new MemoryStream()) { using (DeflateStream z = new DeflateStream(m, CompressionMode.Compress, true)) z.Write(f.Data, 0, f.Data.Length); packed = m.ToArray(); }
                    uint crc = Crc(f.Data); int at = (int)all.Position;
                    w.Write(0x04034B50); c.Write(0x02014B50); c.Write((ushort)20);
                    foreach (BinaryWriter x in new BinaryWriter[] { w, c })
                    {
                        x.Write((ushort)20); x.Write((ushort)0x800); x.Write((ushort)8); x.Write(time); x.Write(date);
                        x.Write(crc); x.Write(packed.Length); x.Write(f.Data.Length); x.Write((ushort)name.Length); x.Write((ushort)0);
                    }
                    c.Write((ushort)0); c.Write((ushort)0); c.Write((ushort)0); c.Write(0); c.Write(at); c.Write(name);
                    w.Write(name); w.Write(packed);
                }
                int start = (int)all.Position; byte[] d = dir.ToArray();
                w.Write(d); w.Write(0x06054B50); w.Write(0); w.Write((ushort)files.Count); w.Write((ushort)files.Count); w.Write(d.Length); w.Write(start); w.Write((ushort)0);
                File.WriteAllBytes(path, all.ToArray());
            }
        }

        /// The files of a mod package, by full path inside the zip.
        static Dictionary<string, byte[]> ReadZip(string path)
        {
            Dictionary<string, byte[]> d = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (ZipItem i in ReadZip(path, n => allowed.IsMatch(n) || Portraits.NameRx.IsMatch(n))) d[i.Name] = i.Data;
            return d;
        }

        /// All files of a zip whose name (without folder) is wanted.
        public static List<ZipItem> ReadZip(string path, Predicate<string> wanted)
        {
            if (new FileInfo(path).Length > MaxTotal) throw new ModException("This file is too large.");
            byte[] z = File.ReadAllBytes(path); List<ZipItem> outl = new List<ZipItem>();
            try
            {
                int e = z.Length - 22; while (e >= 0 && BitConverter.ToInt32(z, e) != 0x06054B50) e--;
                if (e < 0) throw new ModException("This is not a zip file.");
                int n = BitConverter.ToUInt16(z, e + 10), p = BitConverter.ToInt32(z, e + 16), total = 0;
                for (int i = 0; i < n; i++)
                {
                    if (BitConverter.ToInt32(z, p) != 0x02014B50) throw new ModException("The zip file is damaged.");
                    int flags = BitConverter.ToUInt16(z, p + 8), method = BitConverter.ToUInt16(z, p + 10), packed = BitConverter.ToInt32(z, p + 20), size = BitConverter.ToInt32(z, p + 24),
                        nl = BitConverter.ToUInt16(z, p + 28), at = BitConverter.ToInt32(z, p + 42);
                    uint crc = BitConverter.ToUInt32(z, p + 16); int time = BitConverter.ToUInt16(z, p + 12), date = BitConverter.ToUInt16(z, p + 14); DateTime when;
                    try { when = new DateTime(1980 + (date >> 9), date >> 5 & 15, date & 31, time >> 11, time >> 5 & 63, (time & 31) * 2); } catch (ArgumentException) { when = DateTime.Now; }
                    string name = Encoding.UTF8.GetString(z, p + 46, nl).Replace('\\', '/');
                    p += 46 + nl + BitConverter.ToUInt16(z, p + 30) + BitConverter.ToUInt16(z, p + 32);
                    if (!wanted(name.Substring(name.LastIndexOf('/') + 1))) continue;
                    if ((flags & 1) != 0) throw new ModException("The zip file is protected with a password.");
                    if (method != 0 && method != 8) throw new ModException("The zip file uses a compression method that is not supported.");
                    if (size < 0 || size > MaxFile || (total += size) > MaxTotal) throw new ModException("The zip file contains a file that is too large.");
                    int data = at + 30 + BitConverter.ToUInt16(z, at + 26) + BitConverter.ToUInt16(z, at + 28);
                    byte[] b = new byte[size];
                    using (MemoryStream m = new MemoryStream(z, data, packed))
                    using (Stream s = method == 0 ? (Stream)m : new DeflateStream(m, CompressionMode.Decompress))
                    { int got = 0, r; while (got < size && (r = s.Read(b, got, size - got)) > 0) got += r; if (got != size || Crc(b) != crc) throw new ModException("The zip file is damaged."); }
                    outl.Add(new ZipItem { Name = name, Data = b, Time = when });
                }
            }
            catch (ArgumentException) { throw new ModException("The zip file is damaged."); }
            catch (InvalidDataException) { throw new ModException("The zip file is damaged."); }
            return outl;
        }

        // ---------- mods ----------

        public static void Export(ModInfo m, string path)
        {
            List<ZipItem> l = new List<ZipItem>();
            string[] files = Directory.GetFiles(m.Dir); Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (string f in files) if (allowed.IsMatch(Path.GetFileName(f))) l.Add(new ZipItem { Name = m.Folder + "/" + Path.GetFileName(f), Data = File.ReadAllBytes(f), Time = File.GetLastWriteTime(f) });
            List<PortraitPic> pics = new List<PortraitPic>(m.Portraits); pics.AddRange(Borrowed(m));
            foreach (PortraitPic p in pics) l.Add(new ZipItem { Name = m.Folder + "/" + Portraits.SubFolder + "/" + Path.GetFileName(p.File), Data = File.ReadAllBytes(p.File), Time = File.GetLastWriteTime(p.File) });
            WriteZip(path, l);
        }

        /// Added portraits that officers of this mod use but that belong to another mod, such as My Portraits. They go into the package,
        /// or other players would see no picture.
        static List<PortraitPic> Borrowed(ModInfo m)
        {
            List<PortraitPic> outl = new List<PortraitPic>(); List<int> need = new List<int>(); List<Change> all = new List<Change>();
            foreach (List<Change> c in m.Scenarios.Values) all.AddRange(c);
            foreach (NewScenario s in m.Added) all.AddRange(s.Changes);
            foreach (Change c in all) { int n = (int)c.Value; if (c.Field.Name == "Portrait" && n >= Portraits.Stock && !need.Contains(n) && !m.Portraits.Exists(p => p.Number == n)) need.Add(n); }
            if (need.Count == 0) return outl;
            string root = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(m.Dir)));
            Dictionary<int, PortraitPic> have = new Dictionary<int, PortraitPic>();
            foreach (ModInfo o in Portraits.EnabledMods(root)) foreach (PortraitPic p in o.Portraits) have[p.Number] = p;
            foreach (int n in need) if (have.ContainsKey(n)) outl.Add(have[n]);
            return outl;
        }

        public static string SafeFolder(string s)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in s) if (c < 128 && (char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == ' ')) sb.Append(c);
            string r = sb.ToString().Trim(); if (r.Length > 60) r = r.Substring(0, 60).Trim();
            return r.Length == 0 || Regex.IsMatch(r, @"^(con|prn|aux|nul|com\d|lpt\d)$", RegexOptions.IgnoreCase) ? "Mod" + r : r;
        }

        /// Reads a package into mods stored in a temporary folder: checked, but not installed yet.
        public static List<ModInfo> Unpack(string zip, string temp)
        {
            Dictionary<string, byte[]> files = ReadZip(zip); List<ModInfo> mods = new List<ModInfo>(); int k = 0;
            foreach (string name in files.Keys)
            {
                int cut = name.LastIndexOf('/') + 1; if (!string.Equals(name.Substring(cut), "mod.ini", StringComparison.OrdinalIgnoreCase)) continue;
                string dir = name.Substring(0, cut), last = dir.TrimEnd('/'); last = last.Substring(last.LastIndexOf('/') + 1);
                string folder = SafeFolder(last.Length > 0 ? last : Path.GetFileNameWithoutExtension(zip));
                string to = Path.Combine(Path.Combine(temp, (k++).ToString()), folder); Directory.CreateDirectory(to);
                foreach (KeyValuePair<string, byte[]> f in files)
                {
                    if (f.Key.Length <= cut || !f.Key.StartsWith(dir, StringComparison.OrdinalIgnoreCase) || !Belongs(f.Key.Substring(cut))) continue;
                    string rel = f.Key.Substring(cut); int s = rel.IndexOf('/');
                    if (s >= 0) Directory.CreateDirectory(SubDir(to));
                    File.WriteAllBytes(s < 0 ? Path.Combine(to, rel) : Path.Combine(SubDir(to), rel.Substring(s + 1)), f.Value);
                }
                mods.Add(ModEngine.ReadMod(to));
            }
            if (mods.Count == 0) throw new ModException("No mod was found in this file.");
            return mods;
        }

        /// Copies an unpacked mod into Mods\. replace: overwrite a mod in the same folder; otherwise it gets a new folder and name.
        public static string Install(string gameDir, ModInfo m, bool replace)
        {
            string root = Path.Combine(gameDir, "Mods"), folder = m.Folder; bool renamed = false;
            Directory.CreateDirectory(root);
            if (Directory.Exists(Path.Combine(root, folder)))
            {
                if (replace) Recycle(Path.Combine(root, folder));
                else { int n = 2; while (Directory.Exists(Path.Combine(root, m.Folder + n))) n++; folder = m.Folder + n; renamed = true; }
            }
            string to = Path.Combine(root, folder); Directory.CreateDirectory(to);
            foreach (string f in Directory.GetFiles(m.Dir)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
            if (Directory.Exists(SubDir(m.Dir)))
            {
                Directory.CreateDirectory(SubDir(to));
                foreach (string f in Directory.GetFiles(SubDir(m.Dir))) File.Copy(f, Path.Combine(SubDir(to), Path.GetFileName(f)), true);
            }
            Renumber(gameDir, to);
            if (renamed)
            {
                string ini = Path.Combine(to, "mod.ini"); string[] l = File.ReadAllLines(ini, Encoding.UTF8);
                for (int i = 0; i < l.Length; i++) if (Regex.IsMatch(l[i], @"^\s*Name\s*=", RegexOptions.IgnoreCase)) { l[i] = "Name=" + m.Name + " (" + folder.Substring(m.Folder.Length) + ")"; break; }
                File.WriteAllLines(ini, l, new UTF8Encoding(false));
            }
            return folder;
        }

        /// New portraits are numbered from 685 by every player, so an imported one can have the number of a different picture that is
        /// already here. It gets a free number then, in the file name and in the scenarios of its mod.
        static void Renumber(string gameDir, string dir)
        {
            ModInfo m = ModEngine.ReadMod(dir);
            foreach (PortraitPic p in m.Portraits)
            {
                if (p.Number < Portraits.Stock) continue;
                bool taken = false;
                foreach (ModInfo o in ModEngine.FindMods(gameDir))
                    if (!string.Equals(o.Folder, m.Folder, StringComparison.OrdinalIgnoreCase) && o.Portraits.Exists(q => q.Number == p.Number && !ModEngine.SameFile(q.File, p.File))) taken = true;
                int n = taken ? Portraits.FreeNumber(gameDir) : -1; if (n < 0) continue;
                File.Move(p.File, Path.Combine(SubDir(dir), Portraits.FileName(n, p.Female, p.Label)));
                Regex use = new Regex(@"^(\s*(?:Officer\s+\d+|Emperor\s+0)\s+Portrait\s*=\s*)" + p.Number + @"\b", RegexOptions.IgnoreCase | RegexOptions.Multiline);
                foreach (string f in Directory.GetFiles(dir, "*.txt"))
                {
                    if (Path.GetFileName(f).StartsWith("README", StringComparison.OrdinalIgnoreCase)) continue;
                    string t = File.ReadAllText(f, Encoding.UTF8), u = use.Replace(t, x => x.Groups[1].Value + "#" + n); if (t != u) File.WriteAllText(f, u, new UTF8Encoding(false));
                }
            }
            // "#" kept the new numbers apart from those still to be replaced
            foreach (string f in Directory.GetFiles(dir, "*.txt"))
            {
                string t = File.ReadAllText(f, Encoding.UTF8), u = Regex.Replace(t, @"^(\s*(?:Officer\s+\d+|Emperor\s+0)\s+Portrait\s*=\s*)#", "$1", RegexOptions.IgnoreCase | RegexOptions.Multiline); if (t != u) File.WriteAllText(f, u, new UTF8Encoding(false));
            }
        }

        /// Moves a folder to the Windows Recycle Bin.
        public static void Recycle(string dir)
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(dir, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        }

        // ---------- with windows ----------

        /// Asks for a file and installs the mods in it. Returns the folders that were installed (empty when cancelled).
        public static List<string> ImportWithDialog(IWin32Window owner, string gameDir)
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "Import"; d.Filter = Filter; d.RestoreDirectory = true;
                return d.ShowDialog(owner) == DialogResult.OK ? Import(owner, gameDir, d.FileName) : new List<string>();
            }
        }

        public static List<string> Import(IWin32Window owner, string gameDir, string zip)
        {
            List<string> done = new List<string>(); string temp = Path.Combine(Path.GetTempPath(), "San6WPK_import_" + Guid.NewGuid().ToString("N"));
            try
            {
                foreach (ModInfo m in Unpack(zip, temp))
                {
                    if (m.Errors.Count > 0) { Say(owner, "\"" + m.Name + "\" has errors and was not imported:\n\n" + string.Join("\n", m.Errors.ToArray()), MessageBoxIcon.Warning); continue; }
                    if (m.Patches.Count > 0 && MessageBox.Show(owner, "\"" + m.Name + "\" also changes the game program itself, not only scenarios.\n\nImport it only if you trust the person who made it. Import it?",
                        "Import", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) continue;
                    bool replace = false;
                    if (Directory.Exists(Path.Combine(Path.Combine(gameDir, "Mods"), m.Folder)))
                    {
                        DialogResult r = MessageBox.Show(owner, "You already have \"" + m.Name + "\" (folder Mods\\" + m.Folder + ").\n\nReplace it?\n\nYes: replace it (the old one goes to the Recycle Bin)\nNo: keep both",
                            "Import", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                        if (r == DialogResult.Cancel) continue;
                        replace = r == DialogResult.Yes;
                    }
                    done.Add(Install(gameDir, m, replace));
                }
            }
            catch (Exception ex) { Say(owner, "The file could not be imported:\n\n" + ex.Message, MessageBoxIcon.Warning); }
            finally { try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { } }
            return done;
        }

        public static void ExportWithDialog(IWin32Window owner, ModInfo m)
        {
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Title = "Export"; d.Filter = Filter; d.DefaultExt = "zip"; d.FileName = m.Folder + ".zip"; d.RestoreDirectory = true;
                if (d.ShowDialog(owner) != DialogResult.OK) return;
                try { Export(m, d.FileName); Say(owner, "Saved as " + Path.GetFileName(d.FileName) + ".\n\nOther players can add it with Import.", MessageBoxIcon.Information); }
                catch (Exception ex) { Say(owner, "The file could not be saved:\n\n" + ex.Message, MessageBoxIcon.Warning); }
            }
        }

        static void Say(IWin32Window o, string s, MessageBoxIcon i) { MessageBox.Show(o, s, "Mods", MessageBoxButtons.OK, i); }
    }
}
