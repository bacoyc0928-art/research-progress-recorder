using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace SRLogbook
{
    public partial class MainForm
    {
        /* ---------- 本地记录页的文件夹内容列表 ---------- */
        private ListView progList;

        /* ---------- 参考文献与资料（仅参考资料） ---------- */

        private Panel BuildRefsAndCategoriesPage()
        {
            Panel page = new Panel();
            page.BackColor = Color.White;
            Panel refs = BuildRefPage();
            refs.Dock = DockStyle.Fill;
            page.Controls.Add(refs);
            return page;
        }

        /* ---------- 本地记录（仅：选文件夹 / 新建 docx / 打开文件夹） ---------- */

        private TextBox txtProgPath;

        private void ShowResearchEntry(Entry entry) { SetPage(3); }

        private Label workingNote;
        private Button chooseWorkButton, newWorkButton, openWorkButton;
        private string localSessionFolder;

        private string LoadProgressFolder()
        {
            try
            {
                return Program.LocalOnly ? WorkingFiles.Folder(appDir, localSessionFolder) : WorkingFiles.Read(appDir);
            }
            catch { return ""; } // A missing/invalid configuration must not silently redirect uploads.
        }

        private void ShowWorkingFolderState(string folder, string error)
        {
            bool available = string.IsNullOrEmpty(error) && Directory.Exists(folder);
            if (newWorkButton != null) newWorkButton.Enabled = available;
            if (openWorkButton != null) openWorkButton.Enabled = available;
            if (btnOpenWorkspaceHeader != null) btnOpenWorkspaceHeader.Enabled = available;
            if (txtProgPath != null) txtProgPath.Text = folder ?? "";
            if (workingNote != null)
            {
                workingNote.Text = available
                    ? Lang.T("切换文件夹不会移动已有文件。 / Changing folders never moves files.")
                    : Lang.T("文件夹不可用，请重新选择。 / Folder unavailable. Choose another folder.");
                workingNote.ForeColor = available ? Theme.Accent : Theme.Warm;
            }
            if (!string.IsNullOrEmpty(error)) Log(error);
        }

        private Panel BuildLocalProgressPage()
        {
            Panel page = new Panel();
            page.BackColor = Color.White;
            Panel card = new Panel();
            card.SetBounds(0, 0, 880, 604);
            card.BackColor = Color.White;
            card.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.CardBorder)) e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
            };
            page.Controls.Add(card);

            Label h = new Label();
            h.Text = "本地记录文件夹";
            h.Font = Theme.FB(13f);
            h.ForeColor = Theme.Navy;
            h.BackColor = Color.White;
            h.SetBounds(Ui.S(24), Ui.S(16), Ui.S(400), Ui.S(28));
            card.Controls.Add(h);

            Label hint = new Label();
            hint.Text = Program.LocalOnly
                ? "本机模式仅在此文件夹新建和浏览文档。 / Create and browse documents locally in this folder."
                : "新建、浏览和上传都使用此文件夹。 / Create, browse and upload from this folder.";
            hint.Font = Theme.F(8.8f);
            hint.ForeColor = Theme.TextMuted;
            hint.BackColor = Color.White;
            hint.SetBounds(Ui.S(24), Ui.S(48), Ui.S(800), Ui.S(22));
            card.Controls.Add(hint);

            txtProgPath = new TextBox();
            txtProgPath.ReadOnly = true;
            txtProgPath.Font = Theme.F(9.5f);
            txtProgPath.BorderStyle = BorderStyle.FixedSingle;
            txtProgPath.TextChanged += delegate
            {
                // Keep the selected directory, not merely its drive and user name, in view.
                txtProgPath.SelectionStart = txtProgPath.TextLength;
                if (txtProgPath.IsHandleCreated) txtProgPath.ScrollToCaret();
            };
            txtProgPath.SetBounds(Ui.S(24), Ui.S(84), Ui.S(620), Ui.S(30));
            card.Controls.Add(txtProgPath);

            Button bChoose = new Button();
            bChoose.Text = "选择文件夹 / Choose";
            bChoose.Font = Theme.F(9f);
            bChoose.FlatStyle = FlatStyle.Flat;
            // 换文件夹是偶尔才做的设置，用次要按钮；本页的主要操作是“新建文档”。
            bChoose.FlatAppearance.BorderSize = 1;
            bChoose.FlatAppearance.BorderColor = Theme.CardBorder;
            bChoose.BackColor = Color.White;
            bChoose.ForeColor = Theme.TextMain;
            bChoose.Cursor = Cursors.Hand;
            DisabledLook(bChoose);
            bChoose.SetBounds(Ui.S(660), Ui.S(84), Ui.S(160), Ui.S(30));
            bChoose.Click += delegate { ChooseProgressFolder(); };
            card.Controls.Add(bChoose);

            Button bDoc = new Button();
            bDoc.Text = "新建文档 / New Document";
            bDoc.Font = Theme.F(9f);
            bDoc.FlatStyle = FlatStyle.Flat;
            bDoc.FlatAppearance.BorderSize = 1;
            bDoc.FlatAppearance.BorderColor = Theme.CardBorder;
            bDoc.BackColor = Color.White;
            bDoc.ForeColor = Theme.TextMain;
            bDoc.Cursor = Cursors.Hand;
            bDoc.SetBounds(Ui.S(24), Ui.S(128), Ui.S(220), Ui.S(40));
            bDoc.Click += delegate { CreateProgressDoc(); };
            SetPrimary(bDoc);
            card.Controls.Add(bDoc);

            Button bOpen = new Button();
            bOpen.Text = "打开工作资料 / Open Working Files";
            bOpen.Font = Theme.F(9f);
            bOpen.FlatStyle = FlatStyle.Flat;
            bOpen.FlatAppearance.BorderSize = 1;
            bOpen.FlatAppearance.BorderColor = Theme.CardBorder;
            bOpen.BackColor = Color.White;
            bOpen.ForeColor = Theme.TextMain;
            bOpen.Cursor = Cursors.Hand;
            bOpen.SetBounds(Ui.S(258), Ui.S(128), Ui.S(280), Ui.S(40));
            bOpen.Click += delegate { OpenProgressFolder(); };
            DisabledLook(bOpen);
            card.Controls.Add(bOpen);

            Label note = new Label();
            note.Text = "切换文件夹不会移动已有文件。 / Changing folders never moves files.";
            note.Font = Theme.F(8.2f);
            note.ForeColor = Theme.Accent;
            note.BackColor = Color.White;
            note.SetBounds(Ui.S(24), Ui.S(172), Ui.S(800), Ui.S(20));
            card.Controls.Add(note);
            workingNote = note; chooseWorkButton = bChoose; newWorkButton = bDoc; openWorkButton = bOpen;

            AddWorkspaceCard(card, 24, "工作资料 / Working files", "当前文件夹 / Current folder",
                "打开上方所选文件夹 / Open selected folder", null);
            AddWorkspaceCard(card, 306, "个人参考资料 / My references", "Reference",
                Program.LocalOnly ? "本机参考资料 / Local references" : "上传参考资料的默认来源 / Default reference source", AppPaths.ReferenceDir(appDir));
            AddWorkspaceCard(card, 588, "他人内容（临时） / Others (temp)", "Public_Temp",
                "下载他人内容，退出即清空 / Team downloads, cleared on exit", AppPaths.PublicTemp(appDir));

            Label fh = new Label();
            fh.Text = "工作资料文件 / Working files";
            fh.Font = Theme.FB(10.5f);
            fh.ForeColor = Theme.Navy;
            fh.BackColor = Color.White;
            fh.SetBounds(Ui.S(24), Ui.S(316), Ui.S(320), Ui.S(24));
            card.Controls.Add(fh);

            Button bRefresh = new Button();
            bRefresh.Text = "刷新 / Refresh";
            bRefresh.Font = Theme.F(8.8f);
            bRefresh.FlatStyle = FlatStyle.Flat;
            bRefresh.FlatAppearance.BorderSize = 1;
            bRefresh.FlatAppearance.BorderColor = Theme.CardBorder;
            bRefresh.BackColor = Color.White;
            bRefresh.ForeColor = Theme.TextMain;
            bRefresh.Cursor = Cursors.Hand;
            bRefresh.SetBounds(Ui.S(744), Ui.S(312), Ui.S(112), Ui.S(30));
            bRefresh.Click += delegate { RefreshProgressFiles(); };
            card.Controls.Add(bRefresh);

            progList = new ListView();
            progList.View = View.Details;
            progList.FullRowSelect = true;
            progList.GridLines = false;
            progList.HideSelection = false;
            progList.Font = Theme.F(9f);
            progList.BackColor = Color.White;
            progList.Columns.Add("名称 / Name", Ui.S(380), HorizontalAlignment.Left);
            progList.Columns.Add("大小 / Size", Ui.S(150), HorizontalAlignment.Left);
            progList.Columns.Add("修改 / Modified", Ui.S(230), HorizontalAlignment.Left);
            progList.SetBounds(Ui.S(24), Ui.S(346), Ui.S(832), Ui.S(236));
            progList.DoubleClick += delegate { OpenProgressListItem(); };
            card.Controls.Add(progList);

            page.AutoScroll = true;
            bool sizing = false;
            layoutWorkingPanel = delegate
            {
                if (sizing || !uiReady) return;
                sizing = true;
                try
                {
                    for (int pass = 0; pass < 3; pass++)
                    {
                        int width = page.ClientSize.Width;
                        bool small = width < Dip(650) || page.ClientSize.Height < Dip(500);
                        int pad = Dip(small ? 12 : 20), gap = Dip(8), row = Dip(small ? 32 : 35);
                        int cw = Math.Max(1, width - 2 - pad * 2);
                        FitLabel(h, pad, pad, cw, Dip(28));
                        FitLabel(hint, pad, h.Bottom + Dip(2), cw, WrappedHeight(hint, cw, 21));
                        int y = hint.Bottom + Dip(8);
                        int chooseW = Math.Min(cw / 2, MinimumButton(bChoose, 112));
                        Place(bChoose, pad + cw - chooseW, y, chooseW, row);
                        txtProgPath.SetBounds(pad, y, Math.Max(1, cw - chooseW - gap), row);
                        txtProgPath.Top += Math.Max(0, (row - txtProgPath.Height) / 2);
                        txtProgPath.BackColor = Theme.Bg;
                        txtProgPath.ForeColor = Theme.TextMain;
                        txtProgPath.AccessibleName = Lang.En ? "Working folder" : "工作文件夹";
                        y = bChoose.Bottom + gap;
                        int buttonW = Math.Min((cw - gap) / 2, Math.Max(MinimumButton(bOpen, 154), MinimumButton(bDoc, 154)));
                        Place(bDoc, pad, y, buttonW, row);
                        Place(bOpen, bDoc.Right + gap, y, buttonW, row);
                        if (cw - 2 * buttonW - 3 * gap >= Dip(232))
                        {
                            int textW = cw - 2 * buttonW - 3 * gap;
                            FitLabel(note, bOpen.Right + 2 * gap, y, textW, WrappedHeight(note, textW, small ? 32 : 35));
                        }
                        else FitLabel(note, pad, bOpen.Bottom + Dip(3), cw, WrappedHeight(note, cw, 21));
                        y = Math.Max(bOpen.Bottom, note.Bottom) + Dip(12);
                        int tileW = (cw - gap * 2) / 3;
                        int tilePad = Dip(small ? 9 : 12);
                        int labelW = Math.Max(1, tileW - 2 * tilePad);
                        int descriptionH = Dip(32);
                        foreach (Control child in card.Controls)
                            if (child is Panel) descriptionH = Math.Max(descriptionH, WrappedHeight((Label)child.Controls[2], labelW, 32));
                        int tileH = Dip(56) + descriptionH;
                        int i = 0;
                        foreach (Control tile in card.Controls)
                        {
                            if (!(tile is Panel)) continue;
                            tile.SetBounds(pad + i * (tileW + gap), y, tileW, tileH); i++;
                            // Each row ends exactly where the next starts. Rounding a
                            // position and its height independently overlaps by a pixel
                            // at fractional scale factors such as 125% and 150%.
                            int first = Dip(7), second = Dip(29), third = Dip(47);
                            FitLabel((Label)tile.Controls[0], tilePad, first, labelW, second - first);
                            FitLabel((Label)tile.Controls[1], tilePad, second, labelW, third - second);
                            FitLabel((Label)tile.Controls[2], tilePad, third, labelW, descriptionH);
                        }
                        y += tileH + Dip(12);
                        int refreshW = Math.Min(cw / 2, MinimumButton(bRefresh, 88));
                        Place(bRefresh, pad + cw - refreshW, y, refreshW, Dip(31));
                        FitLabel(fh, pad, y, cw - refreshW - gap, Dip(31));
                        int listTop = bRefresh.Bottom + gap;
                        FitCard(page, card, listTop + Dip(104) + pad);
                        progList.SetBounds(pad, listTop, cw, Math.Max(1, card.Height - listTop - pad));
                        int columns = Math.Max(1, progList.ClientSize.Width - Dip(6));
                        progList.Columns[1].Width = Math.Min(Dip(112), columns / 6);
                        progList.Columns[2].Width = Math.Min(Dip(185), columns / 3);
                        progList.Columns[0].Width = Math.Max(1, columns - progList.Columns[1].Width - progList.Columns[2].Width);
                        if (width == page.ClientSize.Width) break;
                    }
                }
                finally { sizing = false; }
            };
            page.Resize += delegate { layoutWorkingPanel(); };
            note.TextChanged += delegate { if (page.Visible) layoutWorkingPanel(); };
            page.VisibleChanged += delegate { if (page.Visible) layoutWorkingPanel(); };
            return page;
        }

        /// <summary>三个固定文件夹以“功能卡片”呈现，原始文件夹名作为副标题。</summary>
        private void AddWorkspaceCard(Panel parent, int x, string title, string rawName, string desc, string path)
        {
            Panel p = new Panel();
            p.SetBounds(Ui.S(x), Ui.S(196), Ui.S(270), Ui.S(104));
            p.BackColor = Color.FromArgb(248, 250, 253);
            p.Cursor = Cursors.Hand;
            p.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(Theme.CardBorder)) e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
                using (SolidBrush b = new SolidBrush(Theme.Accent)) e.Graphics.FillRectangle(b, 0, 0, Ui.S(4), p.Height);
            };
            Label t = new Label();
            t.Text = title;
            t.Font = Theme.FB(9.2f);
            t.ForeColor = Theme.Navy;
            t.BackColor = p.BackColor;
            t.SetBounds(Ui.S(14), Ui.S(10), Ui.S(244), Ui.S(20));
            p.Controls.Add(t);
            Label r = new Label();
            r.Text = rawName;
            r.Font = Theme.F(7.8f);
            r.ForeColor = Theme.TextMuted;
            r.BackColor = p.BackColor;
            r.SetBounds(Ui.S(14), Ui.S(32), Ui.S(244), Ui.S(16));
            p.Controls.Add(r);
            Label d = new Label();
            d.Text = desc;
            d.Font = Theme.F(7.8f);
            d.ForeColor = Theme.TextMuted;
            d.BackColor = p.BackColor;
            d.SetBounds(Ui.S(14), Ui.S(52), Ui.S(244), Ui.S(42));
            p.Controls.Add(d);
            EventHandler open = delegate { if (path == null) OpenProgressFolder(); else OpenPath(path); };
            p.Click += open; t.Click += open; r.Click += open; d.Click += open;
            parent.Controls.Add(p);
        }

        /// <summary>列出本地记录文件夹里的文件与子文件夹（用户要求：选定文件夹后在软件内直接看到内容）。</summary>
        private void RefreshProgressFiles()
        {
            if (progList == null) return;
            string folder = LoadProgressFolder();
            string error = null;
            progList.BeginUpdate();
            try
            {
                progList.Items.Clear();
                if (!Directory.Exists(folder)) return;
                FileTransfers.NoLinks(folder);
                var rows = new List<FileSystemInfo>();
                foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
                    if (WorkingFiles.Visible(entry)) rows.Add(entry);
                rows.Sort(delegate(FileSystemInfo a, FileSystemInfo b) {
                    int byType = (a is FileInfo).CompareTo(b is FileInfo);
                    return byType != 0 ? byType : StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
                });
                foreach (var entry in rows)
                {
                    bool directory = entry is DirectoryInfo;
                    var item = new ListViewItem(entry.Name + (directory ? "\\" : ""));
                    item.SubItems.Add(directory ? Lang.T("文件夹 / Folder") : WorkingFiles.Size(((FileInfo)entry).Length));
                    item.SubItems.Add(entry.LastWriteTime.ToString("yyyy-MM-dd HH:mm"));
                    item.Tag = entry.FullName;
                    if (directory) item.ForeColor = Theme.Navy;
                    progList.Items.Add(item);
                }
            }
            catch (Exception ex) { error = ex.Message; }
            finally { progList.EndUpdate(); ShowWorkingFolderState(folder, error); }
        }

        private void OpenProgressListItem()
        {
            if (progList == null || progList.SelectedItems.Count == 0) return;
            string path = progList.SelectedItems[0].Tag as string;
            if (string.IsNullOrEmpty(path)) return;
            if (Directory.Exists(path)) { OpenPath(path); return; }
            if (File.Exists(path)) { OpenPath(path); return; }
            Msg.Show("文件不存在，可能已被移动或删除 / File not found.", "本地记录");
        }

        private void ChooseProgressFolder()
        {
            if (syncBusy) return;
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = Lang.T("选择工作文件夹（不会移动旧文件） / Choose a folder. Existing files will not move.");
                string cur = LoadProgressFolder();
                if (Directory.Exists(cur)) d.SelectedPath = cur;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    if (Program.LocalOnly) localSessionFolder = WorkingFiles.Folder(appDir, d.SelectedPath);
                    else WorkingFiles.Select(appDir, d.SelectedPath);
                    RefreshProgressFiles();
                }
                catch (Exception ex) { Msg.Show(Lang.En ? "Folder unchanged: " + ex.Message : "未切换文件夹：" + ex.Message, "本地记录"); }
            }
        }

        private void CreateProgressDoc()
        {
            string folder = LoadProgressFolder();
            if (!Directory.Exists(folder)) { RefreshProgressFiles(); return; }
            string project = Prompt.Show(this, "新建文档", "项目名称", "本地记录");
            if (string.IsNullOrWhiteSpace(project)) return;
            string title = DateTime.Now.ToString("yyyy-MM-dd") + " " + project.Trim();
            try
            {
                FileTransfers.NoLinks(folder);
                if (!Directory.Exists(folder)) throw new DirectoryNotFoundException(folder);
                string path = LocalDocs.CreateDocxIn(folder, project.Trim(), title);
                RefreshProgressFiles();
                foreach (ListViewItem row in progList.Items)
                    if (string.Equals(row.Tag as string, path, StringComparison.OrdinalIgnoreCase))
                    { row.Selected = true; row.EnsureVisible(); break; }
                OpenPath(path);
            }
            catch (Exception ex) { Msg.Show("创建失败：" + ex.Message, "本地记录"); }
        }

        private void OpenProgressFolder()
        {
            string folder = LoadProgressFolder();
            if (Directory.Exists(folder)) OpenPath(folder);
            else
            {
                RefreshProgressFiles();
                Msg.Show("文件夹不可用，请重新选择。 / Folder unavailable. Choose another folder.", "本地记录");
            }
        }

        /* ---------- 本地资料（选定文件夹作为参考） ---------- */

        private string localRefsFolder;
        private TextBox txtLocalRefsPath;
        private ListBox lstLocalRefs;

        private string LocalRefsPath() { return Path.Combine(appDir, "localrefs.json"); }

        private string LoadLocalRefsFolder()
        {
            try
            {
                if (File.Exists(LocalRefsPath()))
                {
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    Dictionary<string, object> d = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(LocalRefsPath(), System.Text.Encoding.UTF8));
                    if (d != null && d.ContainsKey("folder")) return Convert.ToString(d["folder"]);
                }
            }
            catch { }
            return "";
        }

        private void SaveLocalRefsFolder(string f)
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["folder"] = f;
                File.WriteAllText(LocalRefsPath(), ser.Serialize(d), new System.Text.UTF8Encoding(false));
            }
            catch { }
        }

        private Panel BuildLocalRefsPanel()
        {
            Panel p = new Panel();
            p.BackColor = Color.White;
            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Height = Ui.S(60);
            top.BackColor = Color.White;
            Label t = new Label();
            t.Text = "本地资料：选定一个文件夹作为参考，程序读取其中所有文件；未选定则为空。";
            t.Font = Theme.F(8.8f);
            t.ForeColor = Theme.TextMuted;
            t.SetBounds(Ui.S(2), Ui.S(8), Ui.S(820), Ui.S(20));
            top.Controls.Add(t);
            txtLocalRefsPath = new TextBox();
            txtLocalRefsPath.ReadOnly = true;
            txtLocalRefsPath.Font = Theme.F(9f);
            txtLocalRefsPath.SetBounds(Ui.S(2), Ui.S(32), Ui.S(560), Ui.S(26));
            top.Controls.Add(txtLocalRefsPath);
            Button bs = SegBtn("选择文件夹");
            bs.SetBounds(Ui.S(570), Ui.S(32), Ui.S(110), Ui.S(26));
            bs.Click += delegate { ChooseLocalRefsFolder(); };
            top.Controls.Add(bs);
            Button br = SegBtn("补录文件");
            br.SetBounds(Ui.S(688), Ui.S(32), Ui.S(110), Ui.S(26));
            br.Click += delegate { AddLocalRefsFile(); };
            top.Controls.Add(br);
            p.Controls.Add(top);

            lstLocalRefs = new ListBox();
            lstLocalRefs.Dock = DockStyle.Fill;
            lstLocalRefs.Font = Theme.F(9.5f);
            lstLocalRefs.BorderStyle = BorderStyle.FixedSingle;
            lstLocalRefs.IntegralHeight = false;
            lstLocalRefs.DoubleClick += delegate { OpenSelectedLocalRef(); };
            p.Controls.Add(lstLocalRefs);
            return p;
        }

        private void RefreshLocalRefs()
        {
            if (lstLocalRefs == null) return;
            localRefsFolder = LoadLocalRefsFolder();
            txtLocalRefsPath.Text = localRefsFolder;
            lstLocalRefs.BeginUpdate();
            lstLocalRefs.Items.Clear();
            if (Directory.Exists(localRefsFolder))
            {
                foreach (string f in Directory.GetFiles(localRefsFolder))
                    lstLocalRefs.Items.Add(Path.GetFileName(f));
            }
            lstLocalRefs.EndUpdate();
        }

        private void ChooseLocalRefsFolder()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "选择本地参考资料文件夹";
                if (Directory.Exists(localRefsFolder)) d.SelectedPath = localRefsFolder;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                localRefsFolder = d.SelectedPath;
                SaveLocalRefsFolder(localRefsFolder);
                RefreshLocalRefs();
            }
        }

        private void AddLocalRefsFile()
        {
            if (!Directory.Exists(localRefsFolder))
            {
                ChooseLocalRefsFolder();
                if (!Directory.Exists(localRefsFolder)) return;
            }
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Filter = "所有文件|*.*";
                d.Multiselect = true;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                foreach (string f in d.FileNames)
                {
                    string dest = Path.Combine(localRefsFolder, Path.GetFileName(f));
                    if (string.Equals(Path.GetFullPath(f), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase)) continue;
                    if (File.Exists(dest) && Msg.Show("Replace existing file: " + dest + "?", "Confirm", MessageBoxButtons.YesNo) != DialogResult.Yes) continue;
                    try { File.Copy(f, dest, true); }
                    catch (Exception ex) { Msg.Show(ex.Message, "Error"); }
                }
                RefreshLocalRefs();
            }
        }

        private void OpenSelectedLocalRef()
        {
            if (lstLocalRefs == null || lstLocalRefs.SelectedIndex < 0 || !Directory.Exists(localRefsFolder)) return;
            string f = Path.Combine(localRefsFolder, Convert.ToString(lstLocalRefs.SelectedItem));
            if (File.Exists(f)) OpenPath(f);
        }

        /* ---------- 分段按钮工具 ---------- */

        private Button[] AddSegBar(Panel bar, string[] labels, Action<int> onSel)
        {
            Button[] btns = new Button[labels.Length];
            int x = Ui.S(2);
            for (int i = 0; i < labels.Length; i++)
            {
                int idx = i;
                Button b = new Button();
                b.Text = labels[i];
                b.Font = Theme.F(9f);
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 1;
                b.FlatAppearance.BorderColor = Theme.CardBorder;
                b.BackColor = Color.White;
                b.ForeColor = Theme.TextMain;
                b.Cursor = Cursors.Hand;
                b.SetBounds(x, Ui.S(6), Ui.S(110), Ui.S(30));
                b.Click += delegate
                {
                    SelectSeg(btns, idx);
                    onSel(idx);
                };
                bar.Controls.Add(b);
                btns[i] = b;
                x += Ui.S(116);
            }
            SelectSeg(btns, 0);
            return btns;
        }

        private void SelectSeg(Button[] btns, int sel)
        {
            for (int j = 0; j < btns.Length; j++)
            {
                btns[j].BackColor = j == sel ? Color.FromArgb(235, 241, 252) : Color.White;
                btns[j].ForeColor = j == sel ? Theme.Accent : Theme.TextMain;
            }
        }

        private Button SegBtn(string text)
        {
            Button b = new Button();
            b.Text = text;
            b.Font = Theme.F(8.8f);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = Theme.CardBorder;
            b.BackColor = Color.White;
            b.ForeColor = Theme.TextMain;
            b.Cursor = Cursors.Hand;
            return b;
        }
    }
}
