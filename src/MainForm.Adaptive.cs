using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SRLogbook
{
    // All dimensions below are specified in 96-DPI units. Only convert when laying out
    // controls. WinForms' initial automatic form scaling must not apply them twice.
    public partial class MainForm
    {
        private Label brandMark, brandTitle, brandCaption, postHeading, syncHeading, syncLogHeading;
        private Panel sideRule;
        private Action layoutTeamPanel, layoutReferencesPanel, layoutWorkingPanel;
        private bool reflowing, sizingRail, sizingSync;
        private const TextFormatFlags SingleLine = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        private static int Dip(int logical) { return Ui.S(logical); }
        private static int MinimumButton(Button b, int minimum)
        {
            return Math.Max(Dip(minimum), TextRenderer.MeasureText(Lang.T(b.Text), b.Font, Size.Empty, SingleLine).Width + Dip(22));
        }
        private static int WrappedHeight(Label l, int width, int minHeight)
        {
            return Math.Max(Dip(minHeight), TextRenderer.MeasureText(Lang.T(l.Text), l.Font,
                new Size(Math.Max(1, width), Int32.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + Dip(3));
        }
        private static void FitLabel(Label label, int x, int y, int w, int h)
        {
            label.AutoEllipsis = true;
            label.UseMnemonic = false;
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.SetBounds(x, y, Math.Max(1, w), Math.Max(1, h));
        }
        private static void Place(Button button, int x, int y, int w, int h)
        {
            button.AutoSize = false;
            button.UseMnemonic = false;
            button.Padding = Padding.Empty;
            button.SetBounds(x, y, Math.Max(1, w), Math.Max(1, h));
        }
        private static void DrawRule(Control c)
        {
            c.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen line = new Pen(Theme.CardBorder))
                    e.Graphics.DrawLine(line, 0, c.Height - 1, c.Width - 1, c.Height - 1);
            };
        }
        private void SetInitialWindowSize()
        {
            Rectangle work = Screen.PrimaryScreen == null ? new Rectangle(0, 0, 1280, 800) : Screen.PrimaryScreen.WorkingArea;
            int roomW = Math.Max(1, work.Width - Dip(20));
            int roomH = Math.Max(1, work.Height - Dip(20));
            Size target = SizeFromClientSize(new Size(Dip(1180), Dip(730)));
            Size minimum = SizeFromClientSize(new Size(Dip(760), Dip(490)));
            MinimumSize = new Size(Math.Min(roomW, minimum.Width), Math.Min(roomH, minimum.Height));
            Size = new Size(Math.Min(target.Width, roomW), Math.Min(target.Height, roomH));
        }
        internal void ReflowWorkspace()
        {
            if (!uiReady || reflowing || Ui.StaticBuild || pagesHost == null || navs == null || IsDisposed ||
                WindowState == FormWindowState.Minimized || ClientSize.Width < 1 || ClientSize.Height < 1) return;
            reflowing = true;
            try
            {
                bool narrow = ClientSize.Width < Dip(960);
                sidebar.Width = Dip(narrow ? 188 : 224);
                int outer = Dip(narrow || ClientSize.Height < Dip(560) ? 10 : 16);
                pagesHost.Padding = new Padding(outer);
                LayoutHeader();
                LayoutRail();
                if (pages == null) return;
                if (layoutTeamPanel != null && pageIndex == 0) layoutTeamPanel();
                if (pageIndex == 1) LayoutPostsPage(pages[1]);
                if (layoutReferencesPanel != null && pageIndex == 2) layoutReferencesPanel();
                if (layoutWorkingPanel != null && pageIndex == 3) layoutWorkingPanel();
                if (pageIndex == 4) LayoutSyncPage(pages[4], syncCard);
                if (pageIndex == 5 && helpToolbar != null)
                {
                    pages[5].Padding = new Padding(Dip(14), Dip(6), Dip(14), Dip(14));
                    helpToolbar.Padding = new Padding(0, Dip(4), 0, Dip(8));
                    foreach (Button b in helpToolbarButtons)
                    {
                        b.Margin = new Padding(0, Dip(3), Dip(8), Dip(3));
                        b.MinimumSize = new Size(Dip(104), Dip(34));
                    }
                }
            }
            finally { reflowing = false; }
        }
        private void LayoutTopBar()
        {
            if (header == null || lblHeaderTitle == null || btnOpenWorkspaceHeader == null || btnWorkspaceHeader == null) return;
            bool actions = pageIndex == 0;
            btnWorkspaceHeader.Visible = btnOpenWorkspaceHeader.Visible = actions;
            int w = header.ClientSize.Width, pad = Dip(w < Dip(600) ? 14 : 24), gap = Dip(8);
            int changeWidth = MinimumButton(btnWorkspaceHeader, 112), openWidth = MinimumButton(btnOpenWorkspaceHeader, 112);
            bool wrap = actions && w - pad * 2 - changeWidth - openWidth - 2 * gap < Dip(162);
            int h = Dip(wrap ? 86 : (ClientSize.Height < Dip(560) ? 52 : 66));
            if (header.Height != h) header.Height = h;
            int available = Math.Max(1, w - 2 * pad);
            int titleWidth = actions && !wrap ? available - changeWidth - openWidth - gap * 2 : available;
            FitLabel(lblHeaderTitle, pad, 0, titleWidth, wrap ? Dip(40) : h - 1);
            if (actions)
            {
                int row = Dip(34);
                int y = wrap ? Dip(42) : (h - row) / 2;
                int maxWidth = Math.Max(1, (available - gap) / 2);
                changeWidth = Math.Min(changeWidth, maxWidth);
                openWidth = Math.Min(openWidth, maxWidth);
                int x = wrap ? pad : w - pad - openWidth - gap - changeWidth;
                Place(btnWorkspaceHeader, x, y, changeWidth, row);
                Place(btnOpenWorkspaceHeader, x + gap + changeWidth, y, openWidth, row);
            }
        }
        private void LayoutRail()
        {
            if (sizingRail || sidebar == null || brandCaption == null || navs == null || loginPanel == null) return;
            sizingRail = true;
            try
            {
                int viewport = sidebar.ClientSize.Height;
                bool small = viewport < Dip(600);
                int brandHeight = Dip(small ? 56 : 86);
                int step = Dip(small ? 34 : (viewport < Dip(670) ? 41 : 46));
                int accountHeight = Dip(Program.LocalOnly ? 44 : !string.IsNullOrEmpty(sessionLogin) ? 82 : (savedLoginExists && !useTokenMode ? 114 : 142));
                int accountGap = Dip(small ? 8 : 16);
                int footer = Dip(56);
                int required = brandHeight + step * navs.Length + accountGap + accountHeight + footer;
                sidebar.AutoScrollMinSize = new Size(0, required);
                int w = sidebar.ClientSize.Width;
                int pad = Dip(w < Dip(202) ? 11 : 16), gap = Dip(6);
                int y = sidebar.AutoScrollPosition.Y;
                int bottom = y + Math.Max(viewport, required);
                int langW = Dip(40);
                brandTitle.Text = small ? "SRP Recorder" : "Recorder";
                brandMark.Visible = !small;
                brandCaption.Visible = !small;
                if (!small)
                {
                    FitLabel(brandMark, pad, y + Dip(7), Dip(47), Dip(38));
                    FitLabel(brandCaption, pad, y + Dip(53), w - pad * 2, Dip(20));
                }
                Place(langButton, w - pad - langW, y + Dip(small ? 13 : 12), langW, Dip(28));
                int nameLeft = small ? pad : pad + Dip(47);
                FitLabel(brandTitle, nameLeft, y + Dip(small ? 10 : 9), langButton.Left - nameLeft - Dip(3), Dip(34));
                sideRule.SetBounds(pad, y + brandHeight - Dip(4), Math.Max(1, w - pad * 2), Math.Max(1, Dip(1)));
                for (int i = 0; i < navs.Length; i++)
                {
                    navs[i].SetBounds(0, y + brandHeight + i * step, w, step);
                    navs[i].Arrange(i);
                }
                int inner = Math.Max(1, w - pad * 2);
                loginPanel.SetBounds(pad, bottom - footer - accountHeight, inner, accountHeight);
                avatarPanel.SetBounds(0, 0, Dip(34), Dip(34));
                int left = Dip(41);
                FitLabel(loginNameLabel, left, 0, inner - left, Dip(19));
                FitLabel(loginHintLabel, left, Dip(19), inner - left, Dip(18));
                int top = Dip(43), commandHeight = Dip(27);
                int showW = Dip(50), unlockW = Dip(64);
                loginTokenBox.SetBounds(0, top, inner - gap - showW, commandHeight);
                loginPinBox.SetBounds(0, top, inner - gap - unlockW, commandHeight);
                Place(loginShowButton, inner - showW, top, showW, commandHeight);
                Place(unlockButton, inner - unlockW, top, unlockW, commandHeight);
                loginTokenBox.Top += Math.Max(0, (commandHeight - loginTokenBox.Height) / 2);
                loginPinBox.Top += Math.Max(0, (commandHeight - loginPinBox.Height) / 2);
                int split = (inner - gap) / 2;
                Place(useTokenButton, 0, Dip(78), split, Dip(28));
                Place(forgetButton, split + gap, Dip(78), inner - gap - split, Dip(28));
                bool pinOffer = useTokenMode && savedLoginExists;
                int pinW = Dip(42);
                rememberCheck.SetBounds(0, Dip(75), inner - (pinOffer ? pinW + gap : 0), Dip(24));
                Place(usePinButton, inner - pinW, Dip(75), pinW, Dip(24));
                Place(loginButton, 0, Dip(105), inner, Dip(30));
                Place(logoutButton, 0, Dip(44), inner, Dip(30));
                int versionW = Dip(49);
                Place(updateButton, pad, bottom - Dip(42), inner - gap - versionW, Dip(29));
                FitLabel(versionLabel, updateButton.Right + gap, updateButton.Top, versionW, updateButton.Height);
                versionLabel.TextAlign = ContentAlignment.MiddleRight;
            }
            finally { sizingRail = false; }
        }

        // Scroll the card as one piece when the available height cannot accommodate
        // its contents. Text and controls never occupy the same rectangle.
        private static void FitCard(Panel page, Panel card, int minimumHeight)
        {
            int w = Math.Max(1, page.ClientSize.Width - 2);
            int h = Math.Max(minimumHeight, page.ClientSize.Height - 2);
            card.SetBounds(page.AutoScrollPosition.X, page.AutoScrollPosition.Y, w, h);
            // A vertical scrollbar can appear while fitting the minimum height.
            if (card.Width != page.ClientSize.Width - 2) card.Width = Math.Max(1, page.ClientSize.Width - 2);
        }
        // Reserve a stable gutter before WinForms calculates scrollbars. Sizing
        // against ClientSize while a feed is loading may briefly create a horizontal bar.
        private static int FeedWidth(FlowLayoutPanel feed)
        {
            return Math.Max(1, feed.Width - Math.Max(Dip(19), SystemInformation.VerticalScrollBarWidth + Dip(2)));
        }

        private static void StyleDanger(Button b)
        {
            EventHandler refresh = delegate
            {
                if (!b.Enabled) return;
                b.ForeColor = Color.FromArgb(174, 52, 57);
                b.FlatAppearance.BorderColor = Color.FromArgb(237, 209, 212);
                b.FlatAppearance.MouseOverBackColor = Color.FromArgb(255, 242, 243);
            };
            b.EnabledChanged += refresh;
            refresh(b, EventArgs.Empty);
        }
    }

    public partial class SideButton
    {
        private int icon;
        private readonly Font normalFace = Theme.F(9.6f), selectedFace = Theme.FB(9.6f);
        internal void Arrange(int index)
        {
            icon = index;
            bool narrow = Width < Ui.S(200);
            int inset = Ui.S(narrow ? 37 : 47);
            bar.SetBounds(0, Ui.S(6), Ui.S(3), Math.Max(1, Height - Ui.S(12)));
            lbl.AutoEllipsis = true;
            lbl.UseMnemonic = false;
            lbl.SetBounds(inset, 0, Math.Max(1, Width - inset - Ui.S(24)), Height);
            AccessibleName = lbl.Text;
            Invalidate();
        }
        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Space || keyData == Keys.Enter || base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                e.Handled = e.SuppressKeyPress = true;
                if (Clicked != null) Clicked(this, EventArgs.Empty);
                return;
            }
            base.OnKeyDown(e);
        }
        private void PaintNavigation(Graphics g)
        {
            GraphicsState state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(Ui.S(Width < Ui.S(200) ? 12 : 18), (Height - Ui.S(18)) / 2f);
            g.ScaleTransform(Ui.Scale, Ui.Scale);
            using (Pen pen = new Pen(lbl.ForeColor, 1.35f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                switch (icon)
                {
                    case 0:
                        g.DrawEllipse(pen, 3, 2, 6, 6);
                        g.DrawArc(pen, 1, 10, 10, 10, 181, 178);
                        g.DrawArc(pen, 9, 3, 5, 5, -84, 168);
                        g.DrawArc(pen, 9, 10, 7, 9, 285, 70);
                        break;
                    case 1:
                        g.DrawPolygon(pen, new [] { new Point(2, 3), new Point(16, 3), new Point(16, 13), new Point(7, 13), new Point(3, 16), new Point(3, 13), new Point(2, 13) });
                        g.DrawLine(pen, 5, 7, 13, 7); g.DrawLine(pen, 5, 10, 10, 10);
                        break;
                    case 2:
                        g.DrawRectangle(pen, 2, 3, 4, 12); g.DrawRectangle(pen, 6, 3, 4, 12);
                        g.DrawLine(pen, 12, 4, 16, 15); break;
                    case 3:
                        g.DrawRectangle(pen, 3, 2, 12, 14);
                        g.DrawLine(pen, 6, 6, 12, 6); g.DrawLine(pen, 6, 9, 12, 9); g.DrawLine(pen, 6, 12, 9, 12); break;
                    case 4:
                        g.DrawLines(pen, new [] { new Point(2, 6), new Point(15, 6), new Point(12, 3) });
                        g.DrawLines(pen, new [] { new Point(16, 12), new Point(3, 12), new Point(6, 15) }); break;
                    default:
                        g.DrawEllipse(pen, 2, 2, 14, 14); g.DrawArc(pen, 7, 5, 4, 4, 190, 250);
                        g.DrawLine(pen, 9, 9, 9, 10); g.DrawLine(pen, 9, 12, 9, 12.25f); break;
                }
            }
            g.Restore(state);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -2, -2), Color.White, BackColor);
        }
    }
}
