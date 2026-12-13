#if !SRPREC_OFFLINE_TEST
#error These tests must never access an installed user's account.
#endif
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using SRLogbook;

// Native WinForms check. Run in an isolated, freshly generated app folder via test-windows-layout.ps1.
internal static class VerifyWindowsLayout
{
    static readonly string root = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string working = Path.Combine(AppPaths.MatLocal(root), "Synthetic selected folder");
    const string user = "qa-long-user-name-for-layout-checks-123";
    const string sample = "Checked from fixture - 人工测试记录 · English / 中文。";
    const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static readonly HashSet<string> errors = new HashSet<string>();
    static readonly HashSet<string> warnings = new HashSet<string>();
    static int cases, checks, controls, requests, badRequests;
    static bool ran, quick, virtual96, captures;
    static readonly ManualResetEvent loginGate = new ManualResetEvent(true);
    static string context;
    static MainForm f;
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr mode);

    static T Get<T>(string name) { return (T)typeof(MainForm).GetField(name, flags).GetValue(f); }
    static void Set(string name, object value) { typeof(MainForm).GetField(name, flags).SetValue(f, value); }
    static object Call(string name, params object[] args) { return typeof(MainForm).GetMethod(name, flags).Invoke(f, args); }
    static void Check(bool value, string problem)
    {
        ++checks;
        if (!value) errors.Add(context + ": " + problem);
    }

    static string LabelFor(Control c)
    {
        string text = c is TextBoxBase ? c.Name : c.Text;
        text = (text ?? "").Replace("\n", " ").Replace("\r", " ");
        return c.GetType().Name + " '" + text.Substring(0, Math.Min(text.Length, 35)) + "'";
    }

    static void Inspect(Control parent)
    {
        var visible = parent.Controls.Cast<Control>().Where(c => c.Visible && !(c is ScrollBar)).ToList();
        var sc = parent as ScrollableControl;
        Rectangle area = sc != null && sc.AutoScroll ? Rectangle.Union(sc.DisplayRectangle, sc.ClientRectangle) : parent.ClientRectangle;
        if (sc != null && sc.AutoScroll)
        {
            var origin = sc.AutoScrollPosition;
            int width = sc.HorizontalScroll.Visible ? sc.HorizontalScroll.Maximum + 1 : sc.ClientSize.Width;
            int height = sc.VerticalScroll.Visible ? sc.VerticalScroll.Maximum + 1 : sc.ClientSize.Height;
            area = Rectangle.Union(sc.ClientRectangle, new Rectangle(origin, new Size(width,height)));
            if (sc.HorizontalScroll.Visible && sc is FlowLayoutPanel)
                warnings.Add(context + ": horizontal card scrolling: " + LabelFor(sc) + ", content " + width + " vs client " + sc.ClientSize.Width);
        }
        for (int i = 0; i < visible.Count; ++i)
        {
            Control c = visible[i];
            ++controls;
            bool interactive = c is ButtonBase || c is SideButton || c is LinkLabel || c is TextBoxBase || c is ListControl || c is ListView;
            if (interactive) Check(c.Width > 0 && c.Height > 0, "zero-size " + LabelFor(c));
            if (c.Width < 1 || c.Height < 1) continue;
            if (interactive || c is Label || c.HasChildren)
                Check(area.Contains(c.Bounds), LabelFor(c) + " " + c.Bounds + " outside " + LabelFor(parent) + " " + area);
            if (c is ButtonBase && !string.IsNullOrEmpty(c.Text))
            {
                var text = TextRenderer.MeasureText(c.Text, c.Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                int availableW = c.ClientSize.Width - c.Padding.Horizontal - ((c is CheckBox) ? Ui.S(16) : 4);
                int availableH = c.ClientSize.Height - c.Padding.Vertical - 2;
                if (text.Width > availableW + 1 || text.Height > availableH + 1)
                    warnings.Add(context + ": caption " + LabelFor(c) + " needs " + text + " available " + availableW + "x" + availableH);
            }
            for (int j = 0; j < i; ++j)
            {
                Control other = visible[j];
                if (other.Width < 1 || other.Height < 1) continue;
                if (c.Bounds.IntersectsWith(other.Bounds))
                    errors.Add(context + ": overlap " + LabelFor(c) + " " + c.Bounds + " and " + LabelFor(other) + " " + other.Bounds);
            }
            if (c.HasChildren) Inspect(c);
        }
    }

    // Emulate the repository API in memory. No credential read and no outbound writes.
    static string Api(string method, string url, string token, string body, string accept)
    {
        Interlocked.Increment(ref requests);
        if (method != "GET") { Interlocked.Increment(ref badRequests); throw new InvalidOperationException("unexpected edit request"); }
        var path = new Uri(url).AbsolutePath;
        if (path == "/user") loginGate.WaitOne(3000);
        if (path == "/user") return "{\"login\":\"" + user + "\"}";
        if (path.EndsWith("/collaborators")) return "[{\"login\":\"another-long-member-name-for-ui-qa\"}]";
        if (path.EndsWith("/invitations")) return "[{\"invitee\":{\"login\":\"pending-member\"}}]";
        if (path.EndsWith("/contents/team")) return "[{\"type\":\"dir\",\"name\":\"example-member\"}]";
        if (path.EndsWith("/contents/posts"))
        {
            var posts = new List<object>();
            for (int i = 0; i < 10; ++i)
                posts.Add(new { type = "file", sha = "sample-blob", name = "2026121312000" + i + "-" + ((i%2 == 1) ? user : "other-user") + "-abcd.txt" });
            return SyncData.Serializer().Serialize(posts);
        }
        if (path.Contains("/contents/posts/read/")) return FileJson("[\"20261213120000-other-user-abcd\",\"20261213120001-" + user + "-abcd\"]");
        if (path.Contains("/contents/posts/")) return FileJson(sample + " " + new string('Q', 128) + "\n" + sample);
        if (path.EndsWith("/contents/help/help.md")) return FileJson("Fixture help");
        return "[]";
    }

    static string FileJson(string text) { return "{\"sha\":\"synthetic\",\"content\":\"" + Convert.ToBase64String(Encoding.UTF8.GetBytes(text)) + "\"}"; }
    static void Pump(Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        do { Application.DoEvents(); if (done()) break; Thread.Sleep(2); } while (clock.ElapsedMilliseconds < 2200);
        Application.DoEvents();
    }

    static void Visit(int i, bool signed)
    {
        f.SetPagePublic(i);
        Pump(delegate { return !signed || (i != 0 || !Get<bool>("teamLoading")) && (i != 1 || Get<Control>("postFlow").Controls.Count >= 8); });
        var pages = Get<Panel[]>("pages");
        Check(pages.Count(c => c.Visible) == 1 && pages[i].Visible, "incorrect visible page " + i);
        if (i == 0)
        {
            Check(Get<Button>("teamRefreshButton") != null && Get<Button>("teamRefreshButton").Enabled == signed, "team refresh gate");
            Check(Get<Button>("teamMergeButton") != null && Get<Button>("teamMergeButton").Enabled == signed, "team merge gate");
            Check(Get<Control>("btnOpenWorkspaceHeader").Enabled && Get<Control>("btnWorkspaceHeader").Enabled, "local work actions disabled");
        }
        if (signed && i == 0)
            Check(Get<Control>("teamFlow").Controls.Count >= 3, "team cards missing under mock user");
        if (signed && i == 1)
            Check(Get<Control>("postFlow").Controls.Count == 8, "author and team post cards not fully populated");
        Check(Get<Control>("btnWorkspaceHeader").Visible == (i == 0), "workspace action visible on unrelated page");
        Check(Get<Control>("btnOpenWorkspaceHeader").Visible == (i == 0), "workspace open action visible on unrelated page");
    }


    static void State(bool signed)
    {
        Check(Get<Button>("postPublishButton").Enabled == signed, "post publish auth");
        Check(Get<Button>("postHistoryButton").Enabled == signed, "post history auth");
        Check(Get<TextBox>("postComposer").ReadOnly == !signed, "post compose auth");
        Check(Get<TextBox>("helpEditor").ReadOnly == !signed, "help editor auth");
        Check(Get<Button[]>("helpToolbarButtons").All(b => b.Enabled == signed), "help buttons auth");
        Check(Get<Button[][]>("syncGroups").SelectMany(group => group).All(b => b.Enabled == signed), "sync button auth");
    }

    static void Auth(int mode)
    {
        bool signed = mode == 3;
        Set("sessionLogin", signed ? user : null);
        Set("sessionToken", signed ? "dummy-only-no-network" : null);
        Set("savedLoginExists", mode == 1 || mode == 2);
        Set("savedLoginName", mode == 1 || mode == 2 ? user : null);
        Set("useTokenMode", mode == 2);
        Call("UpdateLoginUi");
        Application.DoEvents();
        Check(Get<Control>("loginPinBox").Visible == (mode == 1), "PIN field visible in wrong mode");
        Check(Get<Control>("loginTokenBox").Visible == (mode == 0 || mode == 2), "token field visible in wrong mode");
        Check(Get<Control>("logoutButton").Visible == signed, "sign out visible in wrong mode");
        Check(Get<Control>("usePinButton").Visible == (mode == 2), "switch to PIN visible in wrong mode");
        Check(Get<Control>("useTokenButton").Visible == (mode == 1), "switch to token visible in wrong mode");
        State(signed);
    }

    static void Dialog(string title, Action show)
    {
        string prev = context;
        context += "/" + title;
        bool seen = false;
        using (var timer = new System.Windows.Forms.Timer { Interval = 35 })
        {
            timer.Tick += delegate {
                Form d = Application.OpenForms.Cast<Form>().FirstOrDefault(t => t != f && t.Visible);
                if (d == null) return;
                timer.Stop();
                try
                {
                    seen = true;
                    ++cases;
                    Check(Screen.FromControl(d).WorkingArea.Contains(d.Bounds), "dialog extends beyond work area: " + d.Bounds);
                    Inspect(d);
                    if (title == "post-history")
                    {
                        var list = d.Controls.OfType<ListView>().Single();
                        Check(list.Items.Count == 2, "history must contain only read posts");
                        Button remove = d.Controls.OfType<Panel>().SelectMany(c => c.Controls.OfType<FlowLayoutPanel>())
                            .SelectMany(c => c.Controls.OfType<Button>()).Single(b => !b.Enabled);
                        foreach (ListViewItem item in list.Items)
                        {
                            list.SelectedIndices.Clear();
                            item.Selected = true;
                            Application.DoEvents();
                            Check(remove.Enabled == (((PostItem)item.Tag).Author == user), "only post owner can remove history item");
                        }
                    }
                }
                finally { d.DialogResult = DialogResult.Cancel; d.Close(); }
            };
            timer.Start();
            show();
            if (!seen) Pump(delegate { return seen; });
            Check(seen, "modal did not open");
        }
        context = prev;
    }

    static void Dialogs()
    {
        var rows = new List<KeyValuePair<string,string>>();
        rows.Add(new KeyValuePair<string,string>("1", "QA fake file — example.txt"));
        rows.Add(new KeyValuePair<string,string>("2", "Another item"));
        Dialog("choose-upload", delegate { Call("PickItems", "Choose files", "Inspect all selected files.", rows, true); });
        Dialog("choose-download", delegate { Call("PickItems", "Choose files", "Inspect all selected files.", rows, false); });
        Dialog("confirm-pin", delegate { PinDialog.Ask(f,"PIN","Create your personal PIN.",true); });
        Dialog("enter-pin", delegate { PinDialog.Ask(f,"PIN","Unlock using your PIN.",false); });
        Dialog("prompt", delegate { Prompt.Show(f, "New local file", "Project name", "Fixture"); });
        Dialog("member-files", delegate { Call("ShowMemberFiles", user, working); });
        Dialog("repository", delegate { Prompt.Show(f, "Team repository", "Team repository: owner/repo or owner/repo@branch", ""); });
        Dialog("post", delegate { Call("ShowPost", new PostItem { Author=user, Time="2026-12-12", Body=sample }); });
        Dialog("post-history", delegate { Call("ShowPostHistory"); });
    }

    static void LoginCheck()
    {
        context = "mock-login";
        Auth(1);
        Get<Button>("useTokenButton").PerformClick();
        Check(Get<Button>("usePinButton").Visible && !Get<Control>("loginPinBox").Visible, "PIN to token navigation");
        Get<Button>("usePinButton").PerformClick();
        Check(Get<Control>("loginPinBox").Visible && !Get<Control>("loginTokenBox").Visible, "token to PIN navigation");
        Get<Button>("useTokenButton").PerformClick();
        Get<TextBox>("loginTokenBox").Text = "dummy-only-no-network";
        Get<Button>("loginShowButton").PerformClick();
        Check(!Get<TextBox>("loginTokenBox").UseSystemPasswordChar, "show token");
        loginGate.Reset();
        try
        {
            Get<Button>("loginButton").PerformClick();
            Check(!Get<Control>("usePinButton").Enabled && !Get<Control>("loginButton").Enabled && !Get<Control>("loginTokenBox").Enabled, "login must lock alternate auth controls");
            Get<Button>("usePinButton").PerformClick();
            Check(Get<Button>("usePinButton").Visible, "auth mode changed during login");
        }
        finally { loginGate.Set(); }
        Pump(delegate { return Get<string>("sessionLogin") == user && !Get<bool>("teamLoading") && !Get<bool>("newsBusy"); });
        Check(Get<string>("sessionLogin") == user, "mock sign-in did not complete");
        Check(Get<TextBox>("loginTokenBox").Text.Length == 0 && Get<TextBox>("loginTokenBox").UseSystemPasswordChar, "token not cleared and remasked after login");
        State(true);
        Call("StopNewsTimer");
        Auth(0);
    }
    static void Run()
    {
        f = Application.OpenForms.OfType<MainForm>().First();
        f.ShowInTaskbar = false;
        f.Opacity = 0;
        float native = Ui.Scale;
        Console.WriteLine("Runtime DPI scale: {0:F2}; native work area {1}; initial client {2}; minimum {3}.", native, Screen.FromControl(f).WorkingArea, f.ClientSize, f.MinimumSize);
        var reflow = typeof(MainForm).GetMethod("ReflowWorkspace", flags);
        context = "startup";
        Check(Screen.FromControl(f).WorkingArea.Contains(f.Bounds), "window larger than monitor: " + f.Bounds);
        Check(Get<Store>("store").Entries.Count == 0 && Get<Store>("store").Categories.Count == 0, "unexpected pre-seeded data");
        if (virtual96) Check(Math.Abs(native - 1f) < .02f, "expected OS-emulated 96 dpi");
        f.MinimumSize = Size.Empty;
        LoginCheck();
        context = "offline working folder";
        WorkingFiles.Select(root, working);
        string missing = Path.Combine(working, "missing");
        File.WriteAllText(Path.Combine(root, "progress.json"), SyncData.Serializer().Serialize(new { folder = missing }));
        Visit(3, false);
        Check(!Get<Button>("newWorkButton").Enabled && !Get<Button>("openWorkButton").Enabled && !Get<Button>("btnOpenWorkspaceHeader").Enabled,
              "unavailable folders must disable create/open actions");
        Check(Get<ListView>("progList").Items.Count == 0 && Get<Button>("chooseWorkButton").Enabled,
              "unavailable folder must have empty list and permit reselecting");
        WorkingFiles.Select(root, working);
        Visit(3, false);
        foreach (float scale in (quick || !virtual96 ? new float[]{native} : new float[]{native, 1.25f, 1.5f, 2f}))
        {
            Console.WriteLine("Checking layout scale {0:F2}x ({1})", scale, scale == native ? "OS DPI" : "simulated geometry");
            Ui.Scale = scale;
            if (reflow != null) reflow.Invoke(f, null);
            foreach (bool en in new[]{false, true})
            {
                if (Lang.En != en) Get<Button>("langButton").PerformClick();
                Application.DoEvents();
                Check(Lang.En == en, "language button does not switch the language");
                foreach (Size dip in quick ? new[] {new Size(760,490), new Size(1020,680)} :
                    new[] {new Size(1020,680), new Size(760,490), new Size(820,560),new Size(900,600),new Size(1180,730),new Size(1280,800)})
                {
                    f.MinimumSize = Size.Empty;
                    f.SetSizePublic(Ui.S(dip.Width),Ui.S(dip.Height));
                    if (reflow != null) reflow.Invoke(f, null);
                    Application.DoEvents();
                    string tag = String.Format("{0} {1:F2}x {2}x{3}",en?"en":"zh",scale,dip.Width,dip.Height);
                    context = tag;
                    if (f.ClientSize != new Size(Ui.S(dip.Width),Ui.S(dip.Height)))
                        warnings.Add(context + ": OS clamped client to " + f.ClientSize);
                    for (int mode = 0; mode < 4; ++mode)
                    {
                        context = tag + "/state-" + mode;
                        Auth(mode);
                        if (mode == 1 || mode == 2) { ++cases; Inspect(Get<Control>("sidebar")); continue; }
                        bool signed = mode == 3;
                        for (int page = 0; page < 6; ++page)
                        {
                            context = tag + (signed ? "/user-" : "/guest-") + page;
                            ++cases;
                            Visit(page, signed);
                            if (page == 2)
                            {
                                var folders = Get<ListBox>("refsFolders");
                                var files = Get<ListView>("refsFiles");
                                var open = Get<Button>("refsOpenButton");
                                folders.SelectedIndex = 2;
                                Application.DoEvents();
                                Check(files.Visible && files.Items.Count == 1 && files.Items[0].Text == "fixture-reference.txt", "cannot browse personal reference");
                                if (files.Items.Count == 1)
                                {
                                    files.Items[0].Selected = true;
                                    Application.DoEvents();
                                    Check(open.Enabled, "Open is disabled after selecting a reference");
                                }
                                Inspect(f);
                                folders.SelectedIndex = 0;
                                Application.DoEvents();
                                Check(!files.Visible && !open.Enabled && Get<Control>("refsEmpty").Visible, "empty-folder state retained stale selection");
                            }
                            if (page == 3)
                            {
                                var list = Get<ListView>("progList");
                                Check(Get<Button>("newWorkButton").Enabled && Get<Button>("openWorkButton").Enabled && Get<Button>("chooseWorkButton").Enabled, "local actions not available");
                                Check(Get<TextBox>("txtProgPath").Text == working, "working path does not reflect saved selection");
                                Check(list.Items.Cast<ListViewItem>().Any(it => it.Text == "fixture.txt"), "working list does not show selected folder");
                                Check(!list.Items.Cast<ListViewItem>().Any(it => it.Text == "other.txt"), "default working folder leaked into selected folder");
                            }
                            Inspect(f);
                            if (signed && (page == 0 || page == 1))
                            {
                                var recording = Get<FlowLayoutPanel>(page == 0 ? "teamFlow" : "postFlow");
                                recording.AutoScrollPosition = new Point(0, Int32.MaxValue / 2);
                                Application.DoEvents();
                                var last = recording.Controls.Cast<Control>().LastOrDefault();
                                Check(last != null && last.Bottom <= recording.ClientSize.Height, "cannot scroll to bottom of member/post stream");
                                recording.AutoScrollPosition = Point.Empty;
                            }
                            if (captures && scale == native && (dip.Width == 760 || dip.Width == 1020))
                                f.CaptureTo(Path.Combine(root, (signed ? "" : "guest-") + (en ? "en" : "zh") + "-" + dip.Width + "-p" + page + ".png"));
                        }
                    }
                }
                if ((!quick || en) && scale == native) Dialogs();
            }
        }
        Auth(0);
        Check(requests > 0 && badRequests == 0, "API fake did not receive read-only traffic");
    }

    [STAThread] static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        quick = args.Contains("--quick");
        captures = args.Contains("--capture");
        virtual96 = args.Contains("--virtual96");
        if (virtual96) SetThreadDpiAwarenessContext(new IntPtr(-1));
        GitHubSync.RequestForTests = Api;
        GitHubSync.BytesForTests = delegate { throw new InvalidOperationException("File downloads disabled in this test."); };
        Directory.CreateDirectory(working);
        File.WriteAllText(Path.Combine(working,"fixture.txt"), "example text");
        File.WriteAllText(Path.Combine(AppPaths.ReferenceDir(root),"fixture-reference.txt"),"sample");
        File.WriteAllText(Path.Combine(AppPaths.MatLocal(root),"other.txt"), "default work-only file");
        File.WriteAllText(Path.Combine(root,"progress.json"), SyncData.Serializer().Serialize(new {folder=working}));
        File.WriteAllText(Path.Combine(root,"workspace.json"), SyncData.Serializer().Serialize(new {folder=working}));
        File.WriteAllText(Path.Combine(root,"lang.txt"), "zh");
        GitHubSync.SaveConfig(root, new SyncConfig { owner="example-user", repo="sample-long-team-project-repository", branch="example-feature-branch", path="test.json" });
        Application.Idle += delegate
        {
            if (ran || !Application.OpenForms.OfType<MainForm>().Any()) return;
            ran = true;
            try { Run(); }
            catch (Exception ex) { errors.Add(context + ": EXCEPTION " + ex); }
            finally { if (f != null) f.Dispose(); Application.ExitThread(); }
        };
        typeof(MainForm).Assembly.GetType("SRLogbook.Program").GetMethod("Main", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null,new object[]{new string[0]});
        Check(ran, "The production entry did not open a MainForm.");
        string summary = String.Format("tested {0} UI scenarios, {1} controls, {2} assertions, {3} mock API reads, {4} errors, {5} warnings", cases,controls,checks,requests,errors.Count,warnings.Count);
        File.WriteAllLines(Path.Combine(root,"layout-audit.txt"), new[] {summary}.Concat(errors.Select(s=>"ERROR "+s)).Concat(warnings.Select(s=>"WARN "+s)), new UTF8Encoding(false));
        foreach (string err in errors.Take(15)) Console.WriteLine(err);
        Console.WriteLine(summary);
        return errors.Count == 0 ? 0 : 1;
    }
}
