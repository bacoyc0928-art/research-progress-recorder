using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace SRLogbook
{
    public partial class MainForm
    {
        private FlowLayoutPanel teamFlow;
        private Label teamStatus;
        private Label lblGithubState;
        private LinkLabel lblPersonal;
        private Label lblPersonalPath;
        private string personalFolder;

        private Panel BuildTeamPage()
        {
            Panel page = new Panel();
            page.BackColor = Color.White;

            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Height = Ui.S(122);
            top.BackColor = Color.White;

            Label h = new Label();
            h.Text = "团队目录 / Team directory";
            h.Font = Theme.FB(13f);
            h.ForeColor = Theme.Navy;
            h.BackColor = Color.White;
            h.SetBounds(Ui.S(2), Ui.S(12), Ui.S(520), Ui.S(28));
            top.Controls.Add(h);

            Label sub = new Label();
            sub.Text = "他人内容下载到 PersonalWorkspaceSRRec\\Public_Temp（退出即清空）。";
            sub.Font = Theme.F(8.4f);
            sub.ForeColor = Theme.TextMuted;
            sub.BackColor = Color.White;
            sub.SetBounds(Ui.S(2), Ui.S(52), Ui.S(880), Ui.S(20));
            sub.AutoEllipsis = true;
            top.Controls.Add(sub);

            // 只占标题那一行的高度；用 Anchor 而不是 Dock=Right，否则白色面板会盖住下面的副标题。
            FlowLayoutPanel topRight = new FlowLayoutPanel();
            topRight.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            // 高度只容纳一行按钮（32 + 上边距 6），不能伸到 y=52 的副标题行，否则会遮住路径文字。
            topRight.Size = new Size(Ui.S(500), Ui.S(46));
            topRight.FlowDirection = FlowDirection.RightToLeft;
            topRight.WrapContents = false;
            topRight.BackColor = Color.White;
            topRight.Padding = new Padding(0, Ui.S(6), Ui.S(10), 0);
            Button b = TeamBtn("刷新");
            b.Click += delegate { RefreshTeamPage(); };
            teamRefreshButton = b;
            DisabledLook(b);
            Button bMerge = TeamBtn("下载并合并团队参考资料");
            bMerge.Click += delegate { MergeTeamRefs(); };
            teamMergeButton = bMerge;
            DisabledLook(bMerge);
            topRight.Controls.Add(b);
            topRight.Controls.Add(bMerge);
            top.Controls.Add(topRight);

            teamStatus = new Label();
            teamStatus.Text = "";
            teamStatus.Font = Theme.F(8.6f);
            teamStatus.ForeColor = Theme.TextMuted;
            teamStatus.BackColor = Color.White;
            teamStatus.SetBounds(Ui.S(2), Ui.S(96), Ui.S(880), Ui.S(18));
            top.Controls.Add(teamStatus);

            lblGithubState = new Label();
            lblGithubState.Text = "";
            lblGithubState.Font = Theme.FB(9f);
            lblGithubState.ForeColor = Theme.TextMuted;
            lblGithubState.BackColor = Color.White;
            lblGithubState.SetBounds(Ui.S(2), Ui.S(74), Ui.S(880), Ui.S(20));
            top.Controls.Add(lblGithubState);
            lblGithubState.BringToFront();
            UpdateGithubState();

            Panel pp = new Panel();
            pp.Dock = DockStyle.Top;
            pp.Height = Ui.S(92);
            pp.BackColor = Color.White;

            Label ph = new Label();
            ph.Text = "我的参考资料";
            ph.Font = Theme.FB(10.5f);
            ph.ForeColor = Theme.Navy;
            ph.BackColor = Color.White;
            ph.SetBounds(Ui.S(2), Ui.S(8), Ui.S(230), Ui.S(22));
            pp.Controls.Add(ph);

            lblPersonal = new LinkLabel();
            lblPersonal.Text = "打开 Reference 文件夹";
            lblPersonal.Font = Theme.FB(10f);
            lblPersonal.LinkColor = Theme.Accent;
            lblPersonal.BackColor = Color.White;
            lblPersonal.SetBounds(Ui.S(240), Ui.S(8), Ui.S(360), Ui.S(22));
            lblPersonal.AutoEllipsis = false;
            lblPersonal.LinkClicked += delegate { OpenPersonalFolder(); };
            pp.Controls.Add(lblPersonal);

            lblPersonalPath = new Label();
            lblPersonalPath.Text = "";
            lblPersonalPath.Font = Theme.F(8.6f);
            lblPersonalPath.ForeColor = Theme.TextMuted;
            lblPersonalPath.BackColor = Color.White;
            lblPersonalPath.SetBounds(Ui.S(2), Ui.S(48), Ui.S(880), Ui.S(22));
            lblPersonalPath.AutoEllipsis = true;
            pp.Controls.Add(lblPersonalPath);
            personalFolder = LoadPersonalFolder();
            UpdatePersonalLabels();

            FlowLayoutPanel ppRight = new FlowLayoutPanel();
            ppRight.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            ppRight.Size = new Size(Ui.S(300), Ui.S(44));
            ppRight.FlowDirection = FlowDirection.RightToLeft;
            ppRight.WrapContents = false;
            ppRight.BackColor = Color.White;
            ppRight.Padding = new Padding(0, Ui.S(6), Ui.S(10), 0);
            Button bOpenP = TeamBtn("打开 Reference");
            bOpenP.Click += delegate { OpenPersonalFolder(); };
            bOpenP.Text = "打开参考文件夹 / Open references";
            ppRight.Controls.Add(bOpenP);
            pp.Controls.Add(ppRight);

            teamFlow = new FlowLayoutPanel();
            teamFlow.Dock = DockStyle.Fill;
            teamFlow.FlowDirection = FlowDirection.TopDown;
            teamFlow.WrapContents = false;
            teamFlow.AutoScroll = true;
            teamFlow.BackColor = Color.White;
            teamFlow.Padding = Padding.Empty;
            teamFlow.SizeChanged += delegate
            {
                foreach (Control card in teamFlow.Controls) card.Width = FeedWidth(teamFlow);
            };

            // A signed-out workspace is still useful: keep both local destinations one click away.
            Panel welcome = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
            Label welcomeTitle = new Label { Text = "本机工作区 / Local workspace", Font = Theme.FB(13f), ForeColor = Theme.Navy };
            Label welcomeNote = new Label { Text = "无需登录即可整理研究记录，查看已下载的参考资料。 / Work on local documents and browse downloaded references without signing in.", Font = Theme.F(9.2f), ForeColor = Theme.TextMuted };
            Button local = TeamBtn("打开本地记录 / Local records"), library = TeamBtn("浏览参考资料 / Browse references");
            local.Click += delegate { SetPage(3); };
            library.Click += delegate { SetPage(2); };
            SetPrimary(local);
            welcome.Controls.AddRange(new Control[] { welcomeTitle, welcomeNote, local, library });
            DrawRule(top); DrawRule(pp);
            welcome.Dock = teamFlow.Dock = pp.Dock = top.Dock = DockStyle.None;
            page.Controls.Add(welcome);
            page.Controls.Add(teamFlow);
            page.Controls.Add(pp);
            page.Controls.Add(top);
            bool sizing = false;
            layoutTeamPanel = delegate
            {
                if (sizing || !uiReady) return;
                sizing = true;
                try
                {
                    bool signedIn = !string.IsNullOrEmpty(sessionLogin);
                    int width = page.ClientSize.Width;
                    bool small = width < Dip(640) || page.ClientSize.Height < Dip(480);
                    int pad = Dip(small ? 12 : 20), gap = Dip(8);
                    int available = Math.Max(1, width - 2 * pad);
                    top.SetBounds(pad, 0, available, top.Height);
                    pp.SetBounds(pad, 0, available, pp.Height);
                    topRight.Anchor = ppRight.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                    topRight.Padding = ppRight.Padding = Padding.Empty;
                    int row = Dip(33), inset = Dip(small ? 10 : 16);
                    int bWidth = MinimumButton(b, 70), mergeWidth = MinimumButton(bMerge, 112);
                    int toolWidth = Math.Min(available, bWidth + mergeWidth + gap);
                    b.Margin = new Padding(gap, 0, 0, 0);
                    bMerge.Margin = bOpenP.Margin = Padding.Empty;
                    Place(b, 0, 0, bWidth, row);
                    Place(bMerge, 0, 0, toolWidth - bWidth - gap, row);
                    bool stack = available - toolWidth < Dip(145);
                    int toolTop = inset + (stack ? Dip(34) : 0);
                    topRight.SetBounds(available - toolWidth, toolTop, toolWidth, row);
                    FitLabel(h, 0, inset, stack ? available : topRight.Left - gap, row);
                    int y = topRight.Bottom + Dip(6);
                    // Use a full line for paths; don't run an account name under a toolbar.
                    FitLabel(sub, 0, y, available, WrappedHeight(sub, available, 20));
                    y = sub.Bottom + Dip(2);
                    int stateW = Math.Min(available / 2, TextRenderer.MeasureText(lblGithubState.Text, lblGithubState.Font).Width + Dip(10));
                    FitLabel(lblGithubState, 0, y, stateW, Dip(24));
                    FitLabel(teamStatus, stateW + gap, y, available - stateW - gap, Dip(24));
                    top.Height = teamStatus.Bottom + Dip(10);
                    int ppWidth = Math.Min(available / 2, MinimumButton(bOpenP, 126));
                    Place(bOpenP, 0, 0, ppWidth, row);
                    ppRight.SetBounds(available - ppWidth, inset, ppWidth, row);
                    int titleW = Math.Min(ppRight.Left - gap, TextRenderer.MeasureText(ph.Text, ph.Font).Width + Dip(8));
                    FitLabel(ph, 0, inset, titleW, row);
                    lblPersonal.Visible = signedIn && ppRight.Left - titleW > Dip(84);
                    if (signedIn) FitLabel(lblPersonal, titleW + gap, inset, ppRight.Left - titleW - 2 * gap, row);
                    FitLabel(lblPersonalPath, 0, ppRight.Bottom + Dip(4), available, Dip(24));
                    pp.Height = lblPersonalPath.Bottom + Dip(10);
                    pp.Top = top.Bottom;
                    teamFlow.SetBounds(pad, pp.Bottom + Dip(10), available, Math.Max(1, page.ClientSize.Height - pp.Bottom - Dip(18)));
                    welcome.Bounds = teamFlow.Bounds;
                    teamFlow.Visible = signedIn;
                    welcome.Visible = !signedIn;
                    teamFlow.Padding = Padding.Empty;
                    int cWidth = Math.Max(1, welcome.ClientSize.Width);
                    int noteHeight = WrappedHeight(welcomeNote, cWidth, 24);
                    int start = Math.Max(Dip(4), (welcome.ClientSize.Height - noteHeight - Dip(96)) / 2);
                    FitLabel(welcomeTitle, 0, start, cWidth, Dip(32));
                    FitLabel(welcomeNote, 0, welcomeTitle.Bottom + Dip(4), cWidth, noteHeight);
                    welcomeTitle.TextAlign = welcomeNote.TextAlign = ContentAlignment.MiddleCenter;
                    int actionW = Math.Min((cWidth - gap) / 2, Math.Max(MinimumButton(library, 136), MinimumButton(local, 136)));
                    int actionX = (cWidth - actionW * 2 - gap) / 2;
                    int actionY = welcomeNote.Bottom + Dip(14);
                    Place(local, actionX, actionY, actionW, Dip(34));
                    Place(library, local.Right + gap, actionY, actionW, Dip(34));
                    welcome.AutoScroll = true;
                }
                finally { sizing = false; }
            };
            page.Resize += delegate { layoutTeamPanel(); };
            page.VisibleChanged += delegate { if (page.Visible) layoutTeamPanel(); };
            lblGithubState.TextChanged += delegate { layoutTeamPanel(); };
            return page;
        }

        private string LoadPersonalFolder()
        {
            // 0.2.2 规则：个人参考资料固定放在 PersonalWorkspaceSRRec\Reference，不再允许自选。
            return AppPaths.ReferenceDir(appDir);
        }

        private void SavePersonalFolder(string f)
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["folder"] = f;
                File.WriteAllText(Path.Combine(appDir, "personal.json"), ser.Serialize(d), new System.Text.UTF8Encoding(false));
            }
            catch { }
        }

        private static string MemberState(string login, bool uploaded, Dictionary<string, DateTime> last, HashSet<string> logged)
        {
            // 不再读取登录日志：只说明是否已经上传过资料。
            return uploaded
                ? (Lang.En ? "Uploaded files" : "已上传资料")
                : (Lang.En ? "Joined · no uploads yet" : "已加入 · 尚未上传");
        }

        private void UpdateGithubState()
        {
            if (lblGithubState == null) return;
            bool signed = !string.IsNullOrEmpty(sessionLogin);
            lblGithubState.Text = signed
                ? (Lang.En ? "Connected to GitHub: " : "已连接 GitHub：") + sessionLogin
                : (Lang.En ? "Not connected" : "未连接 GitHub");
            lblGithubState.ForeColor = signed ? Color.FromArgb(24, 138, 86) : Theme.TextMuted;
            if (lblSyncAccount != null)
            {
                lblSyncAccount.Text = signed
                    ? (Lang.En ? "Connected to GitHub: " : "已连接 GitHub：") + sessionLogin
                    : (Lang.En ? "Not connected" : "未连接 GitHub");
                lblSyncAccount.ForeColor = signed ? Color.FromArgb(24, 138, 86) : Theme.TextMuted;
            }
        }

        private void UpdatePersonalLabels()
        {
            if (lblPersonalPath == null) return;
            lblPersonalPath.Text = personalFolder;
            lblPersonalPath.ForeColor = Theme.TextMuted;
        }

        private void ChoosePersonalFolder()
        {
            // 规则固定：个人参考资料目录不可更换；此方法仅保留给旧调用点，直接打开 Reference。
            OpenPath(AppPaths.ReferenceDir(appDir));
        }

        private void OpenPersonalFolder()
        {
            string dir = AppPaths.ReferenceDir(appDir);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            OpenPath(dir);
        }

        private async void RefreshTeamPage()
        {
            if (teamFlow == null) return;
            if (teamLoading || updateBusy) return;
            SyncConfig cfg = GitHubSync.LoadConfig(appDir);
            string token = sessionToken;
            if (string.IsNullOrEmpty(token))
            {
                teamFlow.SuspendLayout(); DisposeCards(teamFlow); teamFlow.ResumeLayout();
                lblPersonal.Text = Lang.T("打开 Reference 文件夹 / Open Reference");
                teamStatus.Text = Program.LocalOnly ? Lang.T("本机模式 / Local mode") : Lang.T("请先在左下角登录 GitHub 账号。");
                return;
            }
            teamStatus.Text = "正在读取团队成员…";
            teamLoading = true; UpdateActionGates();
            Cursor = Cursors.WaitCursor;
            try
            {
                string login = sessionLogin;
                lblPersonal.Text = login;
                personalFolder = LoadPersonalFolder();
                UpdatePersonalLabels();
                // Opening or refreshing this page only reads. Upload actions create the profile when needed.
                bool created = false;
                List<string> members = await Task.Run(() => GitHubSync.ListDir(cfg.owner, cfg.repo, "team", cfg.branch, token));
                // Roster shows accepted collaborators even before their first upload; failures are ignored on purpose.
                List<string> roster = new List<string>();
                try { roster = await Task.Run(() => GitHubSync.ListCollaborators(cfg.owner, cfg.repo, cfg.branch, token)); }
                catch { roster = new List<string>(); }
                List<string> invites = new List<string>();
                try { invites = await Task.Run(() => GitHubSync.ListPendingInvitations(cfg.owner, cfg.repo, cfg.branch, token)); }
                catch { invites = new List<string>(); }
                if (!IsCurrentSession(token)) return;
                // 活动日志已取消（用户 2026-11-05 要求）：成员状态只根据是否上传、是否已加入、是否待接受邀请判断。
                Dictionary<string, DateTime> last = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
                HashSet<string> logged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                teamFlow.SuspendLayout();
                DisposeCards(teamFlow);
                AddTeamCard(login + "（我）", Lang.En ? "Connected to GitHub" : "已连接 GitHub 账号", true, true);
                foreach (string m in members)
                {
                    if (string.Equals(m, login, StringComparison.OrdinalIgnoreCase)) continue;
                    AddTeamCard(m, MemberState(m, true, last, logged), false, logged.Contains(m));
                    roster.RemoveAll(x => string.Equals(x, m, StringComparison.OrdinalIgnoreCase));
                }
                foreach (string m in roster)
                {
                    if (string.Equals(m, login, StringComparison.OrdinalIgnoreCase)) continue;
                    AddTeamCard(m, MemberState(m, false, last, logged), false, logged.Contains(m));
                }
                int invited = 0;
                foreach (string m in invites)
                {
                    if (string.Equals(m, login, StringComparison.OrdinalIgnoreCase)) continue;
                    if (members.Exists(x => string.Equals(x, m, StringComparison.OrdinalIgnoreCase))) continue;
                    if (roster.Exists(x => string.Equals(x, m, StringComparison.OrdinalIgnoreCase))) continue;
                    AddTeamCard(m, Lang.En ? "Invitation pending" : "待接受邀请", false);
                    invited++;
                }
                teamFlow.ResumeLayout();
                HashSet<string> uniqueMembers = new HashSet<string>(members, StringComparer.OrdinalIgnoreCase);
                uniqueMembers.UnionWith(roster); uniqueMembers.Add(login);
                teamStatus.Text = (Lang.En ? "Members: " : "共 ") + uniqueMembers.Count + (Lang.En ? " · pending invitations: " : " 位成员；待接受邀请：") + invited + (created ? (Lang.En ? "; created team/" + login + "/" : "；已为 " + login + " 创建 team/" + login + "/") : "");
            }
            catch (Exception ex)
            {
                if (IsCurrentSession(token)) teamStatus.Text = Lang.T("读取失败：") + ex.Message;
            }
            finally { teamLoading = false; if (!IsDisposed) { UpdateActionGates(); Cursor = Cursors.Default; Lang.Apply(this); } }
        }

        private bool teamLoading;

        private string MemberFolder(string login)
        {
            return AppPaths.MemberReferences(appDir, login);
        }

        private string TeamConRefRoot(string myLogin)
        {
            // 他人内容只放在临时区 Public_Temp，退出/启动时清空（用户 2026-10-21 要求）。
            return AppPaths.PublicTemp(appDir);
        }

        private void ShowMemberFiles(string login, string dir)
        {
            using (Form dialog = new Form())
            {
                dialog.Text = login + " - 团队内容";
                Dlg.Fit(dialog, 800, 560);
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.BackColor = Color.White;
                ListView list = new ListView();
                list.Dock = DockStyle.Fill;
                list.View = View.Details;
                list.FullRowSelect = true;
                list.Columns.Add("文件", 320);
                list.Columns.Add("目录", 300);
                var files = WorkingFiles.Files(dir, false);
                foreach (string f in files)
                {
                    string rel = f.Substring(dir.Length).TrimStart('\\');
                    ListViewItem it = new ListViewItem(Path.GetFileName(f));
                    it.SubItems.Add(Path.GetDirectoryName(rel));
                    it.Tag = f;
                    list.Items.Add(it);
                }
                list.DoubleClick += delegate
                {
                    if (list.SelectedItems.Count > 0) OpenPath(Convert.ToString(list.SelectedItems[0].Tag));
                };
                Button open = Dlg.Button("打开文件"), openDir = Dlg.Button("打开文件夹"), close = Dlg.Button("关闭");
                open.Click += delegate
                {
                    if (list.SelectedItems.Count > 0) OpenPath(Convert.ToString(list.SelectedItems[0].Tag));
                };
                openDir.Click += delegate { OpenPath(dir); };
                close.Click += delegate { dialog.Close(); };
                open.Enabled = false;
                list.SelectedIndexChanged += delegate { open.Enabled = list.SelectedItems.Count > 0; };
                list.Resize += delegate
                {
                    int w = Math.Max(Dip(260), list.ClientSize.Width - Dip(12));
                    list.Columns[0].Width = w / 2;
                    list.Columns[1].Width = w - list.Columns[0].Width;
                };
                dialog.Controls.Add(list);
                Dlg.BottomBar(dialog, close, openDir, open);
                dialog.CancelButton = close;
                Lang.Apply(dialog); dialog.ShowDialog(this);
            }
        }

        private async void ShowMemberResearch(string login)
        {
            if (RemoteBusy || teamLoading) return;
            SyncConfig cfg = GitHubSync.LoadConfig(appDir);
            string token = sessionToken;
            if (string.IsNullOrEmpty(token)) { Msg.Show("请先在左下角登录 GitHub 账号。", "成员资料"); return; }
            SetTransferBusy(true); Cursor = Cursors.WaitCursor;
            try
            {
                string me = sessionLogin;
                if (string.Equals(login, me, StringComparison.OrdinalIgnoreCase))
                {
                    string refs = AppPaths.ReferenceDir(appDir);
                    if (WorkingFiles.Files(refs, false).Count > 0) ShowMemberFiles(login + "（我）", refs);
                    else OpenPath(refs);
                    return;
                }
                string dir = FileTransfers.Child(TeamConRefRoot(me), login);
                bool downloaded = await Task.Run(() => GitHubSync.DownloadMemberFiles(cfg.owner, cfg.repo, login, cfg.branch, token, dir));
                if (!downloaded) { Msg.Show("该成员尚未上传文件；已有本地副本保留。", "成员资料"); return; }
                RebuildRefs();
                ShowMemberFiles(login, dir);
            }
            catch (Exception ex) { Msg.Show("打开成员内容失败：" + ex.Message, "成员资料"); }
            finally { SetTransferBusy(false); Cursor = Cursors.Default; }
        }

        private Button TeamBtn(string text)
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
            b.AutoSize = true;
            b.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            b.Padding = new Padding(Ui.S(10), Ui.S(3), Ui.S(10), Ui.S(3));
            b.MinimumSize = new Size(Ui.S(70), Ui.S(30));
            b.Margin = new Padding(Ui.S(4), 0, 0, 0);
            return b;
        }

        private void AddTeamCard(string name, string note, bool me, bool connected = false)
        {
            Panel card = new Panel();
            card.SetBounds(0, 0, Math.Max(Ui.S(600), teamFlow.ClientSize.Width - Ui.S(30)), Ui.S(64));
            card.Margin = new Padding(0, 0, 0, Ui.S(8));
            card.BackColor = Color.White;
            card.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.CardBorder)) e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
                using (SolidBrush b = new SolidBrush(me ? Theme.Accent : Color.FromArgb(200, 210, 225))) e.Graphics.FillRectangle(b, 0, 0, Ui.S(4), card.Height);
            };
            Label n = new Label();
            n.Text = name;
            n.Font = Theme.FB(10.5f);
            n.ForeColor = Theme.Navy;
            n.BackColor = Color.White;
            n.SetBounds(Ui.S(18), Ui.S(10), Ui.S(400), Ui.S(22));
            card.Controls.Add(n);
            Label d = new Label();
            d.Text = note;
            d.Font = Theme.F(8.6f);
            d.ForeColor = connected ? Color.FromArgb(24, 138, 86) : Theme.TextMuted;
            d.BackColor = Color.White;
            d.SetBounds(Ui.S(18), Ui.S(34), Ui.S(500), Ui.S(18));
            card.Controls.Add(d);
            Button view = TeamBtn("打开文件夹 / Open folder");
            view.AutoSize = false;
            view.SetBounds(card.Width - Ui.S(210), Ui.S(16), Ui.S(190), Ui.S(32));
            string login = name.Replace("（我）", "");
            view.Click += delegate { ShowMemberResearch(login); };
            card.Controls.Add(view);
            if (me)
            {
                int labelWidth = Math.Max(Ui.S(160), card.Width - Ui.S(210) - Ui.S(220) - Ui.S(24));
                n.Width = labelWidth; d.Width = labelWidth;
                Button remove = TeamBtn("撤除参考资料 / Remove");
                remove.AutoSize = false;
                StyleDanger(remove);
                remove.SetBounds(card.Width - Ui.S(210) - Ui.S(220), Ui.S(16), Ui.S(210), Ui.S(32));
                remove.Click += delegate { RemoveMyUploadedRefs(); };
                card.Controls.Add(remove);
            }
            Action layoutCard = delegate
            {
                int gap = Dip(8), pad = Dip(14);
                int available = Math.Max(1, card.ClientSize.Width - 2 * pad);
                int bw = Math.Min(Dip(128), (available - gap) / 2);
                int actions = me ? bw * 2 + gap : bw;
                bool compact = available - actions < Dip(148);
                int rowTop = compact ? Dip(62) : Dip(17);
                int newHeight = Dip(compact ? 108 : 68);
                if (card.Height != newHeight) card.Height = newHeight;
                Place(view, card.ClientSize.Width - pad - bw, rowTop, bw, Dip(33));
                foreach (Control child in card.Controls)
                    if (child is Button && child != view)
                        Place((Button)child, view.Left - bw - gap, rowTop, bw, Dip(33));
                int textW = compact ? available : available - actions - gap;
                FitLabel(n, pad, Dip(9), textW, Dip(24));
                FitLabel(d, pad, Dip(34), textW, Dip(22));
            };
            card.Resize += delegate { layoutCard(); };
            card.Width = FeedWidth(teamFlow);
            Lang.Apply(card);
            layoutCard();
            teamFlow.Controls.Add(card);
        }
    }
}
