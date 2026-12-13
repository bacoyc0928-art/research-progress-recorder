using System;
using System.Drawing;
using System.Windows.Forms;

namespace SRLogbook
{
    /// <summary>6 位数字 PIN 输入框；confirm=true 时要求输入两次。</summary>
    public static class PinDialog
    {
        public static string Ask(IWin32Window owner, string title, string hint, bool confirm)
        {
            string result = null;
            using (Form form = new Form())
            {
                form.Text = Lang.T(title);
                form.BackColor = Color.White;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.MaximizeBox = false;
                form.MinimizeBox = false;
                form.ShowInTaskbar = false;
                Dlg.Fit(form, 480, confirm ? 286 : 240);
                Panel content = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
                form.Controls.Add(content);

                Label tip = new Label();
                tip.Text = Lang.T(hint);
                tip.Font = Theme.F(9f);
                tip.ForeColor = Theme.TextMuted;
                tip.SetBounds(Ui.S(20), Ui.S(14), Ui.S(430), Ui.S(44));
                content.Controls.Add(tip);

                Label l1 = new Label();
                l1.Text = "6 位 PIN / 6-digit PIN";
                l1.Font = Theme.F(9f);
                l1.ForeColor = Theme.TextMain;
                l1.SetBounds(Ui.S(20), Ui.S(64), Ui.S(150), Ui.S(24));
                content.Controls.Add(l1);

                TextBox first = PinBox();
                first.SetBounds(Ui.S(176), Ui.S(60), Ui.S(150), Ui.S(28));
                content.Controls.Add(first);

                TextBox second = null;
                Label l2 = null;
                if (confirm)
                {
                    l2 = new Label();
                    l2.Text = "再次输入 / Confirm";
                    l2.Font = Theme.F(9f);
                    l2.ForeColor = Theme.TextMain;
                    l2.SetBounds(Ui.S(20), Ui.S(104), Ui.S(150), Ui.S(24));
                    content.Controls.Add(l2);
                    second = PinBox();
                    second.SetBounds(Ui.S(176), Ui.S(100), Ui.S(150), Ui.S(28));
                    content.Controls.Add(second);
                }

                Label error = new Label();
                error.Text = "";
                error.Font = Theme.F(8.5f);
                error.ForeColor = Color.FromArgb(190, 60, 50);
                error.SetBounds(Ui.S(20), Ui.S(confirm ? 142 : 100), Ui.S(430), Ui.S(40));
                content.Controls.Add(error);

                Button ok = Dlg.Button("确定 / OK");
                Button cancel = Dlg.Button("取消 / Cancel");
                ok.Click += delegate
                {
                    string pin = (first.Text ?? "").Trim();
                    if (!RememberedLogin.ValidPin(pin))
                    {
                        error.Text = Lang.T("请输入 6 位数字 / Enter exactly 6 digits.");
                        first.Focus();
                        return;
                    }
                    if (second != null && second.Text.Trim() != pin)
                    {
                        error.Text = Lang.T("两次输入不一致 / The two PINs do not match.");
                        second.Focus();
                        return;
                    }
                    result = pin;
                    form.DialogResult = DialogResult.OK;
                    form.Close();
                };
                cancel.Click += delegate { form.Close(); };
                Dlg.BottomBar(form, ok, cancel);
                form.AcceptButton = ok;
                form.CancelButton = cancel;
                Lang.Apply(form);
                first.AccessibleName = l1.Text;
                if (second != null) second.AccessibleName = l2.Text;
                bool sizing = false;
                Action fit = delegate
                {
                    if (sizing) return;
                    sizing = true;
                    try
                    {
                        int pad = Ui.S(20);
                        int w = Math.Max(1, content.ClientSize.Width - 2 * pad);
                        int top = content.AutoScrollPosition.Y + Ui.S(14);
                        int tipHeight = TextRenderer.MeasureText(tip.Text, tip.Font, new Size(w, Int32.MaxValue),
                            TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak).Height + Ui.S(4);
                        tip.SetBounds(pad, top, w, tipHeight);
                        int y = tip.Bottom + Ui.S(12);
                        int labelWidth = Math.Min(w / 2, Ui.S(150));
                        int fieldWidth = Math.Max(1, w - labelWidth - Ui.S(10));
                        l1.SetBounds(pad, y, labelWidth, Ui.S(28));
                        first.SetBounds(pad + labelWidth + Ui.S(10), y, fieldWidth, Ui.S(30));
                        if (second != null)
                        {
                            y = Math.Max(first.Bottom, l1.Bottom) + Ui.S(10);
                            l2.SetBounds(pad, y, labelWidth, Ui.S(28));
                            second.SetBounds(first.Left, y, fieldWidth, Ui.S(30));
                        }
                        error.SetBounds(pad, (second == null ? first.Bottom : second.Bottom) + Ui.S(12), w, Ui.S(38));
                    }
                    finally { sizing = false; }
                };
                content.Resize += delegate { fit(); };
                form.Shown += delegate { fit(); first.Focus(); };
                if (form.ShowDialog(owner) != DialogResult.OK) result = null;
            }
            return result;
        }

        private static TextBox PinBox()
        {
            TextBox box = new TextBox();
            box.MaxLength = 6;
            box.PasswordChar = '●';
            box.TextAlign = HorizontalAlignment.Center;
            box.Font = Theme.F(12f);
            box.ShortcutsEnabled = true;
            box.KeyPress += delegate(object s, KeyPressEventArgs e)
            {
                if (char.IsControl(e.KeyChar)) return;
                if (e.KeyChar < '0' || e.KeyChar > '9') e.Handled = true;
            };
            return box;
        }
    }
}
