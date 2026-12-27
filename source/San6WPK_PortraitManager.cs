// San6WPK_PortraitManager.cs
// The launcher's Portrait Editor: look through all portraits by who uses them, replace or add pictures, save them as files,
// back up, import and restore. Everything is stored in the mod folder Mods\MyPortraits; the game's own file is never changed.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace San6Launcher
{
    sealed class PortraitsForm : Form
    {
        const string Pictures = "Pictures|*.png;*.bmp;*.jpg;*.jpeg;*.gif;*.tif;*.tiff";
        readonly string gameDir; readonly Action<string> enable;
        readonly PortraitBrowser b = new PortraitBrowser(true, true);
        readonly PictureBox now = new PictureBox(), was = new PictureBox(); readonly Label title = new Label(), info = new Label(), nowL = new Label(), wasL = new Label(), note = new Label();
        readonly Button replace, export, restore, backup; ToolTip tip = new ToolTip();

        /// enable: ticks a mod folder in the Mods window.
        public PortraitsForm(string gameDir, Action<string> enable)
        {
            this.gameDir = gameDir; this.enable = enable;
            Text = "Portrait Editor"; Font = new Font("Segoe UI", 9f); StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = false; ClientSize = new Size(1026, 620); MinimumSize = new Size(800, 560);
            int x = ClientSize.Width - 252; AnchorStyles right = AnchorStyles.Top | AnchorStyles.Right;
            b.SetBounds(10, 10, x - 22, ClientSize.Height - 56); b.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom; Controls.Add(b);

            title.Font = new Font(Font.FontFamily, 11f, FontStyle.Bold); Put(title, x, 10, 242, 42, right);
            foreach (PictureBox p in new PictureBox[] { now, was }) { p.BorderStyle = BorderStyle.FixedSingle; p.SizeMode = PictureBoxSizeMode.CenterImage; }
            Put(now, x, 56, 98, 122, right); Put(was, x + 120, 56, 98, 122, right);
            nowL.TextAlign = wasL.TextAlign = ContentAlignment.TopCenter; Put(nowL, x, 180, 98, 18, right); Put(wasL, x + 120, 180, 98, 18, right);
            Put(info, x, 202, 242, 128, right);

            replace = Button("Replace...", x, 336, 118, right, "Put another picture in the place of the selected portrait"); replace.Click += delegate { Replace(); };
            export = Button("Save Picture...", x + 124, 336, 118, right, "Save the selected portraits as PNG files, for example to edit them in a paint program"); export.Click += delegate { SavePictures(); };
            restore = Button("Restore Original", x, 368, 242, right, "Remove your picture and show the game's own again"); restore.Click += delegate { Restore(b.Grid.Selected); };

            Button add = Button("Add New Portrait...", x, 416, 242, right, "Add a portrait next to the game's own, for officers you create"); add.Click += delegate { AddNew(); };
            Button import = Button("Import...", x, 448, 118, right, "Add pictures or a package (.zip) from another player"); import.Click += delegate { Import(); };
            backup = Button("Back Up...", x + 124, 448, 118, right, "Save all your portraits in one .zip file. Import brings them back"); backup.Click += delegate { BackUp(); };
            Button all = Button("Restore All", x, 480, 118, right, "Remove all your portraits"); all.Click += delegate { RestoreAll(); };

            Button close = Button("Close", ClientSize.Width - 94, ClientSize.Height - 36, 84, AnchorStyles.Right | AnchorStyles.Bottom, null); close.DialogResult = DialogResult.Cancel; CancelButton = close;
            note.ForeColor = SystemColors.GrayText; Put(note, 10, ClientSize.Height - 34, ClientSize.Width - 120, 22, AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom);
            b.Grid.SelectionChanged += delegate { ShowDetails(); }; b.Grid.Activated += delegate { Replace(); };
            AllowDrop = true;
            DragEnter += delegate(object s, DragEventArgs e) { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            DragDrop += delegate(object s, DragEventArgs e) { string[] f = (string[])e.Data.GetData(DataFormats.FileDrop); BeginInvoke((MethodInvoker)delegate { ImportFiles(f); }); };
            Reload(); b.ShowGroup(1);
            Shown += delegate { b.Grid.Focus(); };
        }

        void Put(Control c, int x, int y, int w, int h, AnchorStyles a) { c.SetBounds(x, y, w, h); c.Anchor = a; Controls.Add(c); }
        Button Button(string text, int x, int y, int w, AnchorStyles a, string hint) { Button k = new Button(); k.Text = text; Put(k, x, y, w, 27, a); if (hint != null) tip.SetToolTip(k, hint); return k; }

        void Reload()
        {
            now.Image = was.Image = null; Portraits.Load(gameDir); b.Reload();
            ModInfo own = Portraits.Own(gameDir); bool any = own != null && own.Portraits.Count > 0;
            bool on = Portraits.EnabledMods(gameDir).Exists(m => string.Equals(m.Folder, Portraits.OwnFolder, StringComparison.OrdinalIgnoreCase));
            backup.Enabled = any;
            note.Text = own != null && own.Errors.Count > 0 ? "My Portraits has a problem: " + own.Errors[0]
                : any && !on ? "\"My Portraits\" is not ticked in the Mods window, so your portraits are not shown."
                : "A golden corner marks portraits changed or added by you or by a mod. English version only; the game's own file stays untouched.";
            note.ForeColor = own != null && own.Errors.Count > 0 || any && !on ? Color.Firebrick : SystemColors.GrayText;
            ShowDetails();
        }

        void ShowDetails()
        {
            List<int> s = b.Grid.Selected; int n = s.Count == 1 ? s[0] : -1;
            replace.Enabled = n > 0; export.Enabled = s.Count > 0; restore.Enabled = s.Exists(k => Mine(k)); restore.Text = n >= Portraits.Stock ? "Remove Portrait" : s.Count > 1 ? "Restore Originals" : "Restore Original";
            now.Image = was.Image = null; now.Visible = nowL.Visible = n > 0; was.Visible = wasL.Visible = false;
            if (n < 0) { title.Text = s.Count == 0 ? "No portrait selected" : s.Count + " portraits selected"; info.Text = s.Count == 0 ? "Click a portrait. Hold Ctrl or Shift to select several." : ""; return; }
            PortraitPic p = Portraits.Source(n); title.Text = n + "  " + Portraits.Name(n);
            now.Image = Portraits.Current(n); nowL.Text = p == null ? "Original" : n < Portraits.Stock ? "Now" : "New";
            if (p != null && n < Portraits.Stock) { was.Image = Portraits.Original(n); was.Visible = wasL.Visible = true; wasL.Text = "Original"; }
            info.Text = Portraits.Usage(n) + (p == null ? "" : "\n\nFrom: " + p.Mod.Name + (p.Label.Length > 0 && n < Portraits.Stock ? " (" + p.Label + ")" : "") + (Mine(n) ? "" : ". Untick that mod to remove it."));
        }

        static bool IsOwn(PortraitPic p) { return p != null && string.Equals(p.Mod.Folder, Portraits.OwnFolder, StringComparison.OrdinalIgnoreCase); }
        bool Mine(int n) { return IsOwn(Portraits.Source(n)); }

        // ---------- changing ----------

        static Bitmap Open(string file)
        {
            using (MemoryStream ms = new MemoryStream(File.ReadAllBytes(file))) using (Bitmap t = new Bitmap(ms))
            {
                foreach (int id in t.PropertyIdList) if (id == 0x112)          // photos: turned as the camera noted
                    {
                        int o = t.GetPropertyItem(id).Value[0];
                        t.RotateFlip(o == 2 ? RotateFlipType.RotateNoneFlipX : o == 3 ? RotateFlipType.Rotate180FlipNone : o == 4 ? RotateFlipType.RotateNoneFlipY : o == 5 ? RotateFlipType.Rotate90FlipX
                            : o == 6 ? RotateFlipType.Rotate90FlipNone : o == 7 ? RotateFlipType.Rotate270FlipX : o == 8 ? RotateFlipType.Rotate270FlipNone : RotateFlipType.RotateNoneFlipNone);
                        break;
                    }
                double k = Math.Min(1, 1600.0 / Math.Max(t.Width, t.Height)); int w = Math.Max(1, (int)(t.Width * k)), h = Math.Max(1, (int)(t.Height * k));      // large photos: enough for any crop, and quick to drag
                Bitmap c = new Bitmap(w, h, PixelFormat.Format32bppArgb); c.SetResolution(96, 96);
                using (Graphics g = Graphics.FromImage(c)) { if (k < 1) g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(t, new Rectangle(0, 0, w, h), 0, 0, t.Width, t.Height, GraphicsUnit.Pixel); }
                return c;
            }
        }

        string Ask(string caption)
        {
            using (OpenFileDialog d = new OpenFileDialog()) { d.Title = caption; d.Filter = Pictures; d.RestoreDirectory = true; return d.ShowDialog(this) == DialogResult.OK ? d.FileName : null; }
        }

        void Replace()
        {
            int n = b.Grid.Single; if (n <= 0) return;
            string f = Ask("Replace portrait " + n); if (f != null) Fit(f, n);
        }
        void AddNew() { string f = Ask("Add a new portrait"); if (f != null) Fit(f, -1); }

        /// Opens the fitting window. n = -1: a new portrait.
        bool Fit(string file, int n)
        {
            try
            {
                if (n < 0 && Portraits.FreeNumber(gameDir) < 0) throw new ModException("All " + Portraits.MaxAdded + " numbers for new portraits are in use.");
                using (Bitmap src = Open(file))
                {
                    PortraitPic old = n < 0 ? null : Portraits.Source(n); bool isNew = n < 0 || n >= Portraits.Stock;
                    string label = old != null ? old.Label : n < 0 ? Path.GetFileNameWithoutExtension(file) : Portraits.Name(n);
                    using (FitForm d = new FitForm(src, n, isNew, old != null && old.Female, label))
                    {
                        if (d.ShowDialog(this) != DialogResult.OK) return false;
                        if (n < 0) n = Portraits.FreeNumber(gameDir);
                        Save(n, d.Female, d.Label, d.Result);
                    }
                }
                Reload(); b.ShowPortrait(n); return true;
            }
            catch (Exception ex) { Say("The picture could not be used:\n\n" + (ex is ArgumentException ? Path.GetFileName(file) + " is not a picture this program can read." : ex.Message)); return false; }
        }
        void Save(int n, bool female, string label, Bitmap p) { Portraits.SaveOwn(gameDir, n, female, label, p); enable(Portraits.OwnFolder); }

        void Restore(List<int> l)
        {
            l = l.FindAll(k => Mine(k)); if (l.Count == 0) return;
            List<int> added = l.FindAll(k => k >= Portraits.Stock); string what = l.Count == 1 ? "portrait " + l[0] : l.Count + " portraits";
            string q = added.Count == l.Count ? "Remove " + what + "?" : "Show the game's original again for " + what + "?";
            if (added.Count > 0) q += "\n\nOfficers who use a new portrait you remove are shown without a picture.";
            if (MessageBox.Show(this, q + "\n\nYour picture goes to the Recycle Bin.", Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            now.Image = was.Image = null;
            try
            {
                foreach (int n in l) foreach (string f in Portraits.OwnFiles(gameDir, n))
                        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                Portraits.TidyOwn(gameDir);
            }
            catch (Exception ex) { Say("Not everything could be removed:\n\n" + ex.Message); }
            Reload();
        }

        void RestoreAll()
        {
            List<int> mine = Portraits.All().FindAll(k => Mine(k)); if (mine.Count == 0) { Say("You have not changed or added any portraits."); return; }
            Restore(mine);
        }

        // ---------- files ----------

        void SavePictures()
        {
            List<int> l = b.Grid.Selected; if (l.Count == 0) return;
            try
            {
                if (l.Count == 1)
                    using (SaveFileDialog d = new SaveFileDialog())
                    {
                        d.Title = "Save Picture"; d.Filter = "PNG picture (*.png)|*.png"; d.DefaultExt = "png"; d.FileName = NameFor(l[0]); d.RestoreDirectory = true;
                        if (d.ShowDialog(this) == DialogResult.OK) Portraits.Current(l[0]).Save(d.FileName, ImageFormat.Png);
                        return;
                    }
                using (FolderBrowserDialog d = new FolderBrowserDialog())
                {
                    d.Description = "Save " + l.Count + " portraits as PNG files in this folder. Import can read them back in, all at once."; if (d.ShowDialog(this) != DialogResult.OK) return;
                    int done = 0; foreach (int n in l) { Bitmap p = Portraits.Current(n); if (p == null) continue; p.Save(Path.Combine(d.SelectedPath, NameFor(n)), ImageFormat.Png); done++; }
                    Tell(done + " pictures were saved.\n\nKeep the numbers at the start of the names: Import uses them to put each picture back in its place.");
                }
            }
            catch (Exception ex) { Say("The pictures could not be saved:\n\n" + ex.Message); }
        }
        static string NameFor(int n) { PortraitPic p = Portraits.Source(n); return Portraits.FileName(n, p != null && p.Female, Portraits.Name(n)); }

        void BackUp()
        {
            ModInfo m = Portraits.Own(gameDir); if (m == null) return;
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Title = "Back Up"; d.Filter = ModPackage.Filter; d.DefaultExt = "zip"; d.FileName = "MyPortraits " + DateTime.Now.ToString("yyyy-MM-dd") + ".zip"; d.RestoreDirectory = true;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { ModPackage.Export(m, d.FileName); Tell(m.Portraits.Count + (m.Portraits.Count == 1 ? " portrait was" : " portraits were") + " saved in " + Path.GetFileName(d.FileName) + ".\n\nImport brings them back, and other players can add them with Import too."); }
                catch (Exception ex) { Say("The file could not be saved:\n\n" + ex.Message); }
            }
        }

        void Import()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "Import"; d.Filter = "Pictures and packages|*.zip;*.png;*.bmp;*.jpg;*.jpeg;*.gif;*.tif;*.tiff"; d.Multiselect = true; d.RestoreDirectory = true;
                if (d.ShowDialog(this) == DialogResult.OK) ImportFiles(d.FileNames);
            }
        }

        sealed class Numbered { public int N; public bool Female; public string Label; public Bitmap Pic; }

        /// Ready pictures (96 x 120, number in the name) go straight to their place, others open the fitting window one by one.
        void ImportFiles(string[] files)
        {
            List<Numbered> ready = new List<Numbered>(); List<string> loose = new List<string>(); int bad = 0;
            try
            {
                foreach (string f in files)
                {
                    if (Directory.Exists(f)) { ImportFiles(Directory.GetFiles(f)); continue; }
                    if (f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) { ImportZip(f, ready); continue; }
                    if (!Regex.IsMatch(f, @"\.(png|bmp|jpe?g|gif|tiff?)$", RegexOptions.IgnoreCase)) continue;
                    try { using (Bitmap p = Open(f)) if (!Ready(Path.GetFileName(f), p, ready)) loose.Add(f); } catch (ArgumentException) { bad++; }
                }
                if (ready.Count > 0) Place(ready);
                for (int i = 0; i < loose.Count; i++)
                    if (!Fit(loose[i], -1) && i + 1 < loose.Count && MessageBox.Show(this, "Go on with the other " + (loose.Count - i - 1) + "?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) break;
                if (bad > 0) Say(bad + (bad == 1 ? " file is" : " files are") + " not a picture this program can read.");
            }
            catch (Exception ex) { Say("The import did not finish:\n\n" + ex.Message); Reload(); }
            finally { foreach (Numbered r in ready) r.Pic.Dispose(); }
        }

        static bool Ready(string name, Bitmap p, List<Numbered> l)
        {
            Match m = Portraits.NameRx.Match(Path.ChangeExtension(name, ".png")); int n = m.Success ? int.Parse(m.Groups[1].Value) : 0;
            if (n < 1 || n > Portraits.Last || p.Width != Portraits.W || p.Height != Portraits.H) return false;
            l.Add(new Numbered { N = n, Female = m.Groups[2].Value.ToUpperInvariant() == "F", Label = m.Groups[3].Value, Pic = new Bitmap(p) }); return true;
        }

        void Place(List<Numbered> l)
        {
            List<Numbered> over = l.FindAll(r => Mine(r.N) && r.N < Portraits.Stock);
            if (over.Count > 0)
            {
                DialogResult r = MessageBox.Show(this, over.Count + " of the " + l.Count + " pictures would replace portraits you already changed.\n\nYes: replace them\nNo: import only the others", Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (r == DialogResult.Cancel) return;
                if (r == DialogResult.No) l = l.FindAll(k => !over.Contains(k));
            }
            // a new portrait keeps its number when that is free, or when it is the player's own (an edited picture coming back)
            int added = 0, changed = 0, moved = 0, same = 0;
            foreach (Numbered r in l)
            {
                Bitmap o = Portraits.Original(r.N); if (o != null && !Mine(r.N) && Equal(o, r.Pic)) { same++; continue; }
                int n = r.N;
                if (n >= Portraits.Stock && !Mine(n) && Taken(n)) { n = Portraits.FreeNumber(gameDir); moved++; if (n < 0) throw new ModException("All " + Portraits.MaxAdded + " numbers for new portraits are in use."); }
                using (Bitmap c = Portraits.InGameColours(r.Pic, false)) Save(n, r.Female, r.Label, c);
                if (n >= Portraits.Stock) added++; else changed++;
            }
            Reload(); if (l.Count == 1 && Portraits.Exists(l[0].N)) b.ShowPortrait(l[0].N);
            string t = "Replaced: " + changed + "\nNew: " + added; if (same > 0) t += "\nSkipped, same as the original: " + same; if (moved > 0) t += "\n\n" + moved + " got another number, because theirs is used by another mod.";
            Tell(t);
        }
        bool Taken(int n) { return ModEngine.FindMods(gameDir).Exists(m => m.Portraits.Exists(p => p.Number == n)); }
        static bool Equal(Bitmap a, Bitmap c)
        {
            for (int y = 0; y < Portraits.H; y++) for (int x = 0; x < Portraits.W; x++) if (((a.GetPixel(x, y).ToArgb() ^ c.GetPixel(x, y).ToArgb()) & 0xFFFFFF) != 0) return false;
            return true;
        }

        void ImportZip(string f, List<Numbered> ready)
        {
            if (ModPackage.ReadZip(f, n => string.Equals(n, "mod.ini", StringComparison.OrdinalIgnoreCase)).Count > 0)
            {
                foreach (string folder in ModPackage.Import(this, gameDir, f)) enable(folder);
                Reload(); return;
            }
            int skipped = 0;
            foreach (ZipItem i in ModPackage.ReadZip(f, n => Regex.IsMatch(n, @"\.(png|bmp|jpe?g|gif)$", RegexOptions.IgnoreCase)))
                try { using (MemoryStream ms = new MemoryStream(i.Data)) using (Bitmap p = new Bitmap(ms)) if (!Ready(i.Name.Substring(i.Name.LastIndexOf('/') + 1), p, ready)) skipped++; } catch (ArgumentException) { skipped++; }
            if (skipped > 0) Say(skipped + (skipped == 1 ? " picture" : " pictures") + " in " + Path.GetFileName(f) + " left out: inside a .zip, pictures must be 96 x 120 pixels and have the portrait number at the start of the name.\n\nUnpack the file and import the pictures one by one to fit them.");
            else if (ready.Count == 0) Say("No pictures were found in " + Path.GetFileName(f) + ".");
        }

        void Say(string s) { MessageBox.Show(this, s, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        void Tell(string s) { MessageBox.Show(this, s, Text, MessageBoxButtons.OK, MessageBoxIcon.Information); }
    }

    /// Fits any picture into a portrait: drag to move, wheel or slider to zoom, with a preview in the game's colours.
    sealed class FitForm : Form
    {
        const int Z = 3; readonly Bitmap src; readonly Frame frame = new Frame(); readonly PictureBox preview = new PictureBox();
        readonly TrackBar zoom = Bar(0, 1000, 0), light = Bar(-50, 50, 0), contrast = Bar(-50, 50, 0), look = Bar(0, 100, 0); readonly int look0; readonly CheckBox flip = new CheckBox(), dither = new CheckBox();
        readonly TextBox label = new TextBox(); readonly RadioButton man = new RadioButton(), woman = new RadioButton(); readonly Timer timer = new Timer();
        double scale, min, max; PointF centre; bool busy; Bitmap result;

        sealed class Frame : Control { public Frame() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable, true); } }
        static TrackBar Bar(int a, int z, int v) { TrackBar t = new TrackBar(); t.AutoSize = false; t.Minimum = a; t.Maximum = z; t.Value = v; t.TickStyle = TickStyle.None; t.LargeChange = (z - a) / 10; t.SmallChange = Math.Max(1, (z - a) / 100); return t; }

        public Bitmap Result { get { return result; } }
        public string Label { get { return label.Text; } }
        public bool Female { get { return woman.Checked; } }

        public FitForm(Bitmap src, int n, bool isNew, bool female, string name)
        {
            this.src = src; Text = n < 0 ? "New Portrait" : "Portrait " + n; Font = new Font("Segoe UI", 9f); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(620, 444);
            Say("Drag the picture to move it, turn the mouse wheel to zoom.", 12, 10, 400, 18);
            frame.SetBounds(12, 32, Portraits.W * Z, Portraits.H * Z); frame.Cursor = Cursors.SizeAll; Controls.Add(frame);
            int x = 316; Say("In the game", x, 32, 110, 18); preview.SetBounds(x, 52, Portraits.W + 2, Portraits.H + 2); preview.BorderStyle = BorderStyle.FixedSingle; Controls.Add(preview);
            Say("Portraits have 96 x 120 pixels\nand share the 234 colours of\nthe game. The preview shows\nexactly what you will get.", x + 112, 52, 184, 80);
            Say("Zoom", x, 190, 70, 18); Put(zoom, x + 70, 188); Say("Brightness", x, 220, 70, 18); Put(light, x + 70, 218); Say("Contrast", x, 250, 70, 18); Put(contrast, x + 70, 248); Say("Game look", x, 280, 70, 18); Put(look, x + 70, 278);
            flip.Text = "Mirror"; flip.SetBounds(x + 4, 310, 80, 22); dither.Text = "Mix colours (smoother shades)"; dither.SetBounds(x + 90, 310, 206, 22); Controls.Add(flip); Controls.Add(dither);
            // a picture that already has portrait size is most likely finished work: leave its pixels alone
            dither.Checked = src.Width != Portraits.W || src.Height != Portraits.H; look.Value = look0 = dither.Checked ? 80 : 0;
            Say(isNew ? "Name" : "Note", x, 347, 50, 18); label.MaxLength = 40; label.Text = name; label.SetBounds(x + 54, 344, 238, 23); Controls.Add(label);
            if (isNew)
            {
                Say("For", x, 377, 50, 18); man.Text = "Men"; woman.Text = "Women"; man.SetBounds(x + 56, 375, 60, 22); woman.SetBounds(x + 120, 375, 80, 22); man.Checked = !female; woman.Checked = female; Controls.Add(man); Controls.Add(woman);
            }
            Button ok = new Button(), no = new Button(), reset = new Button(); ok.Text = "OK"; no.Text = "Cancel"; reset.Text = "Reset"; ok.SetBounds(ClientSize.Width - 188, 408, 84, 26); no.SetBounds(ClientSize.Width - 96, 408, 84, 26); reset.SetBounds(x, 408, 84, 26);
            Controls.Add(ok); Controls.Add(no); Controls.Add(reset); AcceptButton = ok; CancelButton = no; no.DialogResult = DialogResult.Cancel;
            ok.Click += delegate { Render(); DialogResult = DialogResult.OK; };
            reset.Click += delegate { light.Value = contrast.Value = 0; look.Value = look0; flip.Checked = false; Whole(); };

            // smallest zoom: the whole picture is visible (free space stays black); largest: 4 screen pixels per picture pixel
            min = Math.Min((double)Portraits.W / src.Width, (double)Portraits.H / src.Height); max = Math.Max(4, min * 4);
            zoom.ValueChanged += delegate { if (busy) return; scale = min * Math.Pow(max / min, zoom.Value / 1000.0); Keep(); Changed(); };
            foreach (TrackBar t in new TrackBar[] { light, contrast, look }) t.ValueChanged += delegate { Changed(); };
            flip.CheckedChanged += delegate { Changed(); }; dither.CheckedChanged += delegate { Changed(); };
            Point last = Point.Empty; bool drag = false;
            frame.MouseDown += delegate(object s, MouseEventArgs e) { frame.Focus(); drag = true; last = e.Location; };
            frame.MouseUp += delegate { drag = false; };
            frame.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!drag) return; float d = (float)(scale * Z); centre = new PointF(centre.X - (flip.Checked ? -1 : 1) * (e.X - last.X) / d, centre.Y - (e.Y - last.Y) / d); last = e.Location; Keep(); Changed();
            };
            MouseWheel += delegate(object s, MouseEventArgs e) { Point p = PointToClient(MousePosition); if (frame.Bounds.Contains(p)) { zoom.Value = Math.Max(0, Math.Min(1000, zoom.Value + e.Delta / 4)); HandledMouseEventArgs h = e as HandledMouseEventArgs; if (h != null) h.Handled = true; } };
            frame.Paint += delegate(object s, PaintEventArgs e) { using (Bitmap p = Compose(Z)) e.Graphics.DrawImageUnscaled(p, 0, 0); };
            timer.Interval = 60; timer.Tick += delegate { timer.Stop(); Render(); };
            Whole(); Render();
            FormClosed += delegate { timer.Dispose(); };
        }

        void Say(string t, int x, int y, int w, int h) { System.Windows.Forms.Label l = new System.Windows.Forms.Label(); l.Text = t; l.SetBounds(x, y, w, h); Controls.Add(l); }
        void Put(Control c, int x, int y) { c.SetBounds(x, y, 226, 26); Controls.Add(c); }

        /// Fills the frame completely, centred; portraits in tall pictures are usually near the top.
        void Whole()
        {
            double fill = Math.Max((double)Portraits.W / src.Width, (double)Portraits.H / src.Height); Zoom(fill);
            centre = new PointF(src.Width / 2f, (float)Math.Min(src.Height / 2.0, Portraits.H / fill / 2 + src.Height * 0.03)); Keep(); Changed();
        }
        void Zoom(double s) { scale = s; busy = true; zoom.Value = Math.Max(0, Math.Min(1000, (int)Math.Round(1000 * Math.Log(s / min) / Math.Log(max / min)))); busy = false; }
        // no empty border where the picture is large enough to cover it
        void Keep()
        {
            double w = Portraits.W / scale / 2, h = Portraits.H / scale / 2;
            centre = new PointF((float)(src.Width <= 2 * w + 0.01 ? src.Width / 2.0 : Math.Max(w, Math.Min(src.Width - w, centre.X))), (float)(src.Height <= 2 * h + 0.01 ? src.Height / 2.0 : Math.Max(h, Math.Min(src.Height - h, centre.Y))));
        }
        void Changed() { frame.Invalidate(); timer.Stop(); timer.Start(); }

        /// The picture as it lies in the frame, k times enlarged.
        Bitmap Compose(int k)
        {
            Bitmap o = new Bitmap(Portraits.W * k, Portraits.H * k, PixelFormat.Format32bppArgb); o.SetResolution(96, 96);
            bool exact = Math.Abs(scale - 1) < 0.002 && src.Width == Portraits.W && src.Height == Portraits.H;
            using (Graphics g = Graphics.FromImage(o)) using (ImageAttributes a = new ImageAttributes())
            {
                g.Clear(Color.Black); g.InterpolationMode = exact ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half;
                if (flip.Checked) { g.TranslateTransform(o.Width, 0); g.ScaleTransform(-1, 1); }
                float c = 1 + contrast.Value / 60f, t = light.Value / 100f + (1 - c) / 2;
                ColorMatrix m = new ColorMatrix(); m.Matrix00 = m.Matrix11 = m.Matrix22 = c; m.Matrix40 = m.Matrix41 = m.Matrix42 = t; a.SetColorMatrix(m); a.SetWrapMode(WrapMode.TileFlipXY);
                double s = exact ? k : scale * k; int w = (int)Math.Round(src.Width * s), h = (int)Math.Round(src.Height * s);
                g.DrawImage(src, new Rectangle((int)Math.Round(o.Width / 2.0 - centre.X * s), (int)Math.Round(o.Height / 2.0 - centre.Y * s), w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, a);
            }
            return o;
        }
        void Render()
        {
            timer.Stop(); Bitmap r; using (Bitmap c = Compose(1)) using (Bitmap g = look.Value > 0 ? Portraits.GameLook(c, look.Value / 100f) : null) r = Portraits.InGameColours(g ?? c, dither.Checked);
            preview.Image = r; if (result != null) result.Dispose(); result = r;
        }
    }
}
