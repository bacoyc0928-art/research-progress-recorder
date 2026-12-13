using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SRLogbook
{
    public partial class MainForm
    {
        private Panel postCard;
        private TextBox postComposer;
        private Button postPublishButton;
        private Button postHistoryButton;
        private FlowLayoutPanel postFlow;
        private Label postStatus;
        private Label postHint;

        private Panel BuildPostsPage()
        {
            Panel page = new Panel();
            page.BackColor = Color.White;

            Panel card = new Panel();
            card.SetBounds(0, 0, 900, 640);
            postCard = card;
            card.BackColor = Color.White;
            card.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.CardBorder)) e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
            };
            page.Controls.Add(card);

            Label h = postHeading = new Label();
            h.Text = "团队留言 / Team notes";
            h.Font = Theme.FB(13f);
            h.ForeColor = Theme.Navy;
            h.BackColor = Color.White;
            h.SetBounds(Ui.S(24), Ui.S(16), Ui.S(300), Ui.S(28));
            card.Controls.Add(h);

            postHint = new Label();
            postHint.Text = "向团队发布消息；已阅内容可在历史记录查看。 / Team notes; read items move to History.";
            postHint.Font = Theme.F(8.6f);
            postHint.ForeColor = Theme.TextMuted;
            postHint.BackColor = Color.White;
            postHint.AutoEllipsis = true;
            postHint.SetBounds(Ui.S(24), Ui.S(46), Ui.S(840), Ui.S(20));
            card.Controls.Add(postHint);

            postComposer = new TextBox();
            postComposer.Multiline = true;
            postComposer.ReadOnlyChanged += delegate { postComposer.BackColor = postComposer.ReadOnly ? Theme.Bg : Color.White; };
            postComposer.ScrollBars = ScrollBars.Vertical;
            postComposer.Font = Theme.F(9.5f);
            postComposer.SetBounds(Ui.S(24), Ui.S(74), Ui.S(620), Ui.S(84));
            card.Controls.Add(postComposer);

            postPublishButton = PostButton("发布", 660, 74, 100);
            SetPrimary(postPublishButton);
            postPublishButton.Click += delegate { PublishPost(); };
            card.Controls.Add(postPublishButton);

            postHistoryButton = PostButton("历史记录", 766, 74, 114);
            postHistoryButton.Click += delegate { ShowPostHistory(); };
            card.Controls.Add(postHistoryButton);

            postStatus = new Label();
            postStatus.Font = Theme.F(8.6f);
            postStatus.ForeColor = Theme.TextMuted;
            postStatus.BackColor = Color.White;
            postStatus.SetBounds(Ui.S(24), Ui.S(166), Ui.S(856), Ui.S(20));
            card.Controls.Add(postStatus);

            postFlow = new FlowLayoutPanel();
            postFlow.SetBounds(Ui.S(24), Ui.S(192), Ui.S(856), Ui.S(430));
            postFlow.AutoScroll = true;
            postFlow.FlowDirection = FlowDirection.TopDown;
            postFlow.WrapContents = false;
            postFlow.BackColor = Color.White;
            card.Controls.Add(postFlow);

            page.AutoScroll = true;
            postFlow.ClientSizeChanged += delegate { ResizePostCards(); };
            page.Resize += delegate { if (uiReady) LayoutPostsPage(page); };
            return page;
        }

        private void ResizePostCards()
        {
            if (postFlow == null || postFlow.ClientSize.Width < 1) return;
            int available = FeedWidth(postFlow);
            foreach (Control card in postFlow.Controls)
                if (card.Width != available) card.Width = available;
        }

        private bool arrangingPosts;
        private void LayoutPostsPage(Panel page)
        {
            if (postCard == null || postFlow == null || arrangingPosts || page == null) return;
            arrangingPosts = true;
            try
            {
                FitCard(page, postCard, Dip(320));
                int pad = Dip(postCard.Width < Dip(600) ? 14 : 20), gap = Dip(10);
                int cw = Math.Max(1, postCard.Width - 2 * pad);
                int actionWidth = Math.Min(cw / 2, Math.Max(MinimumButton(postPublishButton, 104), MinimumButton(postHistoryButton, 104)));
                FitLabel(postHeading, pad, pad, cw, Dip(29));
                FitLabel(postHint, pad, postHeading.Bottom + Dip(3), cw, WrappedHeight(postHint, cw, 21));
                int y = postHint.Bottom + Dip(12), half = Dip(36);
                postComposer.AccessibleName = Lang.En ? "New team note" : "团队留言";
                postComposer.BackColor = postComposer.ReadOnly ? Theme.Bg : Color.White;
                postComposer.SetBounds(pad, y, Math.Max(1, cw - actionWidth - gap), 2 * half + gap);
                Place(postPublishButton, postComposer.Right + gap, y, actionWidth, half);
                Place(postHistoryButton, postPublishButton.Left, postPublishButton.Bottom + gap, actionWidth, half);
                FitLabel(postStatus, pad, postComposer.Bottom + Dip(12), cw, Dip(24));
                postFlow.SetBounds(pad, postStatus.Bottom + Dip(8), cw, Math.Max(1, postCard.Height - postStatus.Bottom - pad - Dip(8)));
                ResizePostCards();
            }
            finally { arrangingPosts = false; }
        }

        private Button PostButton(string text, int x, int y, int w)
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
            b.SetBounds(Ui.S(x), Ui.S(y), Ui.S(w), Ui.S(34));
            DisabledLook(b);
            return b;
        }

        private static string PostPreview(string body)
        {
            if (string.IsNullOrEmpty(body)) return "(空)";
            string s = body.Replace("\r", " ").Replace("\n", " ").Trim();
            if (s.Length > 140) s = s.Substring(0, 140) + "…";
            return s;
        }

        private void AddPostCard(PostItem p)
        {
            Panel card = new Panel();
            card.SetBounds(0, 0, Math.Max(Ui.S(300), postFlow.ClientSize.Width - Ui.S(30)), Ui.S(92));
            card.Margin = new Padding(0, 0, 0, Ui.S(8));
            card.BackColor = Color.White;
            card.Cursor = Cursors.Hand;
            card.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(Theme.CardBorder)) e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
            };
            Label head = new Label();
            head.Text = p.Author + "  ·  " + p.Time;
            head.Font = Theme.FB(9.5f);
            head.ForeColor = Theme.Navy;
            head.BackColor = Color.White;
            head.SetBounds(Ui.S(14), Ui.S(8), Ui.S(520), Ui.S(20));
            card.Controls.Add(head);
            Label body = new Label();
            body.Text = PostPreview(p.Body);
            body.Font = Theme.F(8.8f);
            body.ForeColor = Theme.TextMuted;
            body.BackColor = Color.White;
            body.SetBounds(Ui.S(14), Ui.S(30), Math.Max(Ui.S(300), card.Width - Ui.S(200)), Ui.S(52));
            card.Controls.Add(body);
            Button read = PostButton("已阅", 0, 0, 70);
            read.SetBounds(card.Width - Ui.S(78), Ui.S(30), Ui.S(64), Ui.S(28));
            read.Click += delegate { MarkPostRead(p); };
            card.Controls.Add(read);
            Button del = null;
            if (string.Equals(p.Author, sessionLogin, StringComparison.OrdinalIgnoreCase))
            {
                del = PostButton("删除", 0, 0, 70);
                del.SetBounds(card.Width - Ui.S(78), Ui.S(62), Ui.S(64), Ui.S(24));
                StyleDanger(del);
                del.Click += delegate { DeletePost(p); };
                card.Controls.Add(del);
            }
            EventHandler open = delegate { ShowPost(p); };
            card.Click += open; head.Click += open; body.Click += open;
            Action arrange = delegate
            {
                int inset = Dip(12), bw = Math.Min(Dip(100), card.Width / 2 - inset), gap = Dip(10);
                int textWidth = Math.Max(1, card.Width - 2 * inset - bw - gap);
                FitLabel(head, inset, Dip(9), textWidth, Dip(22));
                FitLabel(body, inset, Dip(32), textWidth, Dip(52));
                body.TextAlign = ContentAlignment.TopLeft;
                Place(read, card.Width - inset - bw, Dip(del == null ? 30 : 12), bw, Dip(31));
                if (del != null) Place(del, read.Left, read.Bottom + Dip(6), bw, Dip(31));
            };
            // Post bodies are user content. Do not run the bilingual slash splitter on them.
            head.Name = body.Name = "postContent";
            Lang.Apply(read);
            if (del != null) Lang.Apply(del);
            card.Resize += delegate { arrange(); };
            card.Width = FeedWidth(postFlow);
            arrange();
            postFlow.Controls.Add(card);
        }

        private async void RefreshPostsPage()
        {
            if (postFlow == null || postBusy) return;
            int request = ++postRequest;
            if (string.IsNullOrEmpty(sessionToken))
            {
                DisposeCards(postFlow);
                postStatus.Text = Program.LocalOnly
                    ? "本机模式下不连接 GitHub。 / GitHub is unavailable in local mode."
                    : "请先在左下角登录 GitHub 账号。";
                return;
            }
            postStatus.Text = Lang.T("正在读取帖子… / Loading posts…");
            string token = sessionToken, login = sessionLogin;
            try
            {
                SyncConfig c = GitHubSync.LoadConfig(appDir);
                List<string> read = await Task.Run(() => Posts.ReadIds(c.owner, c.repo, c.branch, token, login));
                if (!IsCurrentSession(token) || request != postRequest) return;
                var rset = new HashSet<string>(read, StringComparer.OrdinalIgnoreCase);
                List<PostItem> all = await Task.Run(() => Posts.ListSelected(c.owner, c.repo, c.branch, token, rset, false));
                if (!IsCurrentSession(token) || request != postRequest) return;
                postFlow.SuspendLayout();
                DisposeCards(postFlow);
                int shown = 0;
                foreach (PostItem p in all)
                {
                    AddPostCard(p);
                    shown++;
                }
                postFlow.ResumeLayout();
                postStatus.Text = shown == 0
                    ? Lang.T("没有未读消息，已读消息在历史记录中。 / No unread posts. See History for past posts.")
                    : (Lang.En ? "Unread posts: " + shown : "共 " + shown + " 条未读帖子");
                Lang.Apply(postFlow);
            }
            catch (Exception ex) { if (IsCurrentSession(token) && request == postRequest) postStatus.Text = Lang.T("读取失败：") + ex.Message; }
        }

        private async void PublishPost()
        {
            if (string.IsNullOrEmpty(sessionToken)) { Msg.Show("请先在左下角登录 GitHub 账号。", "Quick Post"); return; }
            if (RemoteBusy || historyBusy) return;
            string original = postComposer.Text;
            string body = original.Trim();
            if (body.Length == 0) { Msg.Show("请先写点内容再发布。", "Quick Post"); return; }
            SyncConfig c = GitHubSync.LoadConfig(appDir);
            string token = sessionToken, login = sessionLogin;
            SetPostBusy(true);
            try
            {
                await Task.Run(() => Posts.Publish(c.owner, c.repo, c.branch, token, login, body));
                if (postComposer.Text == original) postComposer.Clear();
                Msg.Show("已发布；其他成员登录后即可看到。", "Quick Post");
            }
            catch (Exception ex) { Msg.Show("发布失败：" + ex.Message, "Quick Post"); }
            finally { SetPostBusy(false); RefreshPostsPage(); }
        }

        private void ShowPost(PostItem p)
        {
            using (Form dialog = new Form())
            {
                dialog.Text = p.Author + " · " + p.Time;
                Dlg.Fit(dialog, 720, 520);
                dialog.BackColor = Color.White;
                TextBox body = new TextBox();
                body.Dock = DockStyle.Fill;
                body.Multiline = true;
                body.ReadOnly = true;
                body.ScrollBars = ScrollBars.Vertical;
                body.WordWrap = true;
                body.BorderStyle = BorderStyle.None;
                body.Font = Theme.F(10f);
                body.Text = p.Body;
                Button read = Dlg.Button("已阅");
                read.Click += delegate { dialog.Close(); MarkPostRead(p); };
                Button close = Dlg.Button("关闭");
                close.Click += delegate { dialog.Close(); };
                dialog.Controls.Add(body);
                // 后加入的 Dock=Bottom 按钮栏先停靠，正文 Fill 只占剩余空间；窗口缩小时按钮不被挤掉。
                if (historyBusy) Dlg.BottomBar(dialog, close); else Dlg.BottomBar(dialog, close, read);
                Lang.Apply(dialog);
                dialog.ShowDialog(this);
            }
        }

        private async void MarkPostRead(PostItem p)
        {
            if (RemoteBusy || historyBusy || string.IsNullOrEmpty(sessionToken)) return;
            SyncConfig c = GitHubSync.LoadConfig(appDir);
            string token = sessionToken, login = sessionLogin;
            SetPostBusy(true);
            try
            {
                await Task.Run(() => Posts.MarkRead(c.owner, c.repo, c.branch, token, login, p.Id));
            }
            catch (Exception ex) { Msg.Show("标记已阅失败：" + ex.Message, "Quick Post"); }
            finally { SetPostBusy(false); RefreshPostsPage(); }
        }

        private async void DeletePost(PostItem p)
        {
            if (RemoteBusy || historyBusy || string.IsNullOrEmpty(sessionToken)) return;
            if (!string.Equals(p.Author, sessionLogin, StringComparison.OrdinalIgnoreCase))
            { Msg.Show("只能删除自己发布的帖子。", "Quick Post"); return; }
            if (Msg.Show("确定删除这条帖子吗？删除后其他人也看不到了。", "Quick Post", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            SyncConfig c = GitHubSync.LoadConfig(appDir);
            string token = sessionToken;
            SetPostBusy(true);
            try
            {
                await Task.Run(() => Posts.Delete(c.owner, c.repo, c.branch, token, p.Id));
            }
            catch (Exception ex) { Msg.Show("删除失败：" + ex.Message, "Quick Post"); }
            finally { SetPostBusy(false); RefreshPostsPage(); }
        }

        private async void ShowPostHistory()
        {
            if (RemoteBusy || historyBusy) return;
            if (string.IsNullOrEmpty(sessionToken)) { Msg.Show("请先在左下角登录 GitHub 账号。", "历史记录"); return; }
            SyncConfig c = GitHubSync.LoadConfig(appDir);
            string token = sessionToken, login = sessionLogin;
            historyBusy = true; UpdateActionGates();
            try
            {
                List<string> read = await Task.Run(() => Posts.ReadIds(c.owner, c.repo, c.branch, token, login));
                if (!IsCurrentSession(token)) return;
                HashSet<string> rset = new HashSet<string>(read, StringComparer.OrdinalIgnoreCase);
                List<PostItem> seen = await Task.Run(() => Posts.ListSelected(c.owner, c.repo, c.branch, token, rset, true));
                if (!IsCurrentSession(token)) return;
                if (seen.Count == 0) { Msg.Show("还没有已阅的帖子。", "历史记录"); return; }
                using (Form dialog = new Form())
                {
                    dialog.Text = "历史记录（已阅）";
                    Dlg.Fit(dialog, 820, 480);
                    dialog.BackColor = Color.White;
                    ListView list = new ListView();
                    list.Dock = DockStyle.Fill;
                    list.View = View.Details;
                    list.FullRowSelect = true;
                    list.Columns.Add("作者", 150);
                    list.Columns.Add("时间", 150);
                    list.Columns.Add("内容", 460);
                    foreach (PostItem p in seen)
                    {
                        ListViewItem it = new ListViewItem(p.Author);
                        it.SubItems.Add(p.Time);
                        it.SubItems.Add(PostPreview(p.Body));
                        it.Tag = p;
                        list.Items.Add(it);
                    }
                    list.DoubleClick += delegate
                    {
                        if (list.SelectedItems.Count > 0) ShowPost((PostItem)list.SelectedItems[0].Tag);
                    };
                    Button close = Dlg.Button("关闭");
                    close.Click += delegate { dialog.Close(); };
                    // 历史记录中的帖子也可由发帖人本人删除（用户 2026-11-05 要求）；只对自己的帖子可用。
                    Button remove = Dlg.Button("删除");
                    remove.Enabled = false;
                    bool removing = false;
                    dialog.FormClosing += delegate(object sender, FormClosingEventArgs e) { if (removing) e.Cancel = true; };
                    DisabledLook(remove);
                    StyleDanger(remove);
                    list.SelectedIndexChanged += delegate
                    {
                        PostItem sel = list.SelectedItems.Count > 0 ? (PostItem)list.SelectedItems[0].Tag : null;
                        remove.Enabled = !removing && sel != null && string.Equals(sel.Author, login, StringComparison.OrdinalIgnoreCase);
                    };
                    remove.Click += async delegate
                    {
                        if (removing || list.SelectedItems.Count == 0) return;
                        ListViewItem row = list.SelectedItems[0];
                        PostItem p = (PostItem)row.Tag;
                        if (!string.Equals(p.Author, login, StringComparison.OrdinalIgnoreCase)) { Msg.Show("只能删除自己发布的帖子。", "Quick Post"); return; }
                        if (Msg.Show("确定删除这条帖子吗？删除后其他人也看不到了。", "Quick Post", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                        removing = true; remove.Enabled = false; list.Enabled = false; close.Enabled = false;
                        try
                        {
                            await Task.Run(() => Posts.Delete(c.owner, c.repo, c.branch, token, p.Id));
                            list.Items.Remove(row);
                            RefreshPostsPage();
                        }
                        catch (Exception ex) { Msg.Show("删除失败：" + ex.Message, "Quick Post"); }
                        finally
                        {
                            removing = false; list.Enabled = true; close.Enabled = true;
                            PostItem selected = list.SelectedItems.Count > 0 ? (PostItem)list.SelectedItems[0].Tag : null;
                            remove.Enabled = selected != null && string.Equals(selected.Author, login, StringComparison.OrdinalIgnoreCase);
                        }
                    };
                    dialog.Controls.Add(list);
                    Dlg.BottomBar(dialog, close, remove);
                    Lang.Apply(dialog);
                    dialog.ShowDialog(this);
                }
            }
            catch (Exception ex) { if (IsCurrentSession(token)) Msg.Show("读取历史记录失败：" + ex.Message, "历史记录"); }
            finally { historyBusy = false; if (!IsDisposed) UpdateActionGates(); }
        }
    }
}
