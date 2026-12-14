using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace SRLogbook
{
    public class Entry
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Date { get; set; }
        public string Category { get; set; }
        public string Status { get; set; }
        public int Progress { get; set; }
        public string Content { get; set; }
        public string Updated { get; set; }
    }

    public class RefItem
    {
        public string Title { get; set; }
        public string Path { get; set; }
        public string RelPath { get; set; }
        public string Kind { get; set; }
        public bool Personal { get; set; }
    }

    public class CatLink
    {
        public string Title { get; set; }
        public string Url { get; set; }
        public string Kind { get; set; }
    }

    public class Category
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Updated { get; set; }
        public int TaskTotal { get; set; }
        public int TaskDone { get; set; }
        public double Hours { get; set; }
        public List<CatLink> Links { get; set; }

        public Category()
        {
            Links = new List<CatLink>();
        }
    }

    public class LocalDoc
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Path { get; set; }
        public string Category { get; set; }
        public string Updated { get; set; }
    }

    public class DeletedCategory
    {
        public string Id { get; set; }
        public string At { get; set; }
    }

    public class Store
    {
        public string ProjectRoot { get; set; }
        public List<Entry> Entries { get; set; }
        public List<RefItem> Refs { get; set; }
        public List<Category> Categories { get; set; }
        public List<LocalDoc> Documents { get; set; }
        public List<DeletedCategory> DeletedCategories { get; set; }
        public List<DeletedCategory> DeletedEntries { get; set; }
        public bool CategoriesInitialized { get; set; }
        public string DocProject { get; set; }

        public Store()
        {
            Entries = new List<Entry>();
            Refs = new List<RefItem>();
            Categories = new List<Category>();
            Documents = new List<LocalDoc>();
            DeletedCategories = new List<DeletedCategory>();
            DeletedEntries = new List<DeletedCategory>();
        }
    }

    public static class Ui
    {
        [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("shcore.dll")] private static extern int SetProcessDpiAwareness(int value);
        public static void EnableHighDpi()
        {
            try { if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; } catch (EntryPointNotFoundException) { } catch (DllNotFoundException) { }
            try { SetProcessDpiAwareness(2); } catch (EntryPointNotFoundException) { } catch (DllNotFoundException) { }
        }
        public static float Scale = 1f;
        public static bool StaticBuild = false;
        public static void Init()
        {
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) { Scale = g.DpiX / 96f; }
            }
            catch { Scale = 1f; }
            if (Scale < 1f) Scale = 1f;
        }
        public static int S(int v) { return StaticBuild ? v : (int)Math.Round(v * Scale); }
    }

    public static class Theme
    {
        public static readonly Color Navy = Color.FromArgb(24, 38, 61);
        public static readonly Color SideActive = Color.FromArgb(39, 63, 101);
        public static readonly Color Accent = Color.FromArgb(38, 95, 202);
        public static readonly Color AccentSoft = Color.FromArgb(232, 239, 253);
        public static readonly Color AccentHover = Color.FromArgb(29, 78, 169);
        public static readonly Color Warm = Color.FromArgb(196, 122, 42);
        public static readonly Color Bg = Color.FromArgb(244, 246, 250);
        public static readonly Color CardBorder = Color.FromArgb(215, 223, 234);
        public static readonly Color TextMain = Color.FromArgb(31, 41, 55);
        public static readonly Color TextMuted = Color.FromArgb(94, 105, 122);
        public static readonly Color TextFaint = Color.FromArgb(132, 141, 158);
        public const string UiFont = "Microsoft YaHei UI";

        public static Font F(float size)
        {
            return new Font(UiFont, size, FontStyle.Regular);
        }

        public static Font FB(float size)
        {
            return new Font(UiFont, size, FontStyle.Bold);
        }
    }

    public partial class SideButton : Panel
    {
        private Label lbl;
        private Panel bar;
        public event EventHandler Clicked;

        public SideButton(string text, int y, int width)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            BackColor = Theme.Navy;
            TabStop = true;
            SetStyle(ControlStyles.Selectable, true);
            AccessibleRole = AccessibleRole.PushButton;
            Height = 46;
            Width = width;
            Location = new Point(0, y);
            Cursor = Cursors.Hand;

            bar = new Panel();
            bar.SetBounds(0, 12, 4, 22);
            bar.BackColor = Theme.Navy;
            Controls.Add(bar);

            lbl = new Label();
            lbl.Text = text;
            lbl.AutoSize = false;
            // 右侧留出 30px 给未读红点，否则 Label 会盖住它
            lbl.SetBounds(26, 0, width - 62, 46);
            lbl.TextAlign = ContentAlignment.MiddleLeft;
            lbl.ForeColor = Color.FromArgb(196, 208, 228);
            lbl.Font = normalFace;
            lbl.BackColor = Theme.Navy;
            lbl.Cursor = Cursors.Hand;
            Controls.Add(lbl);



            EventHandler h = delegate(object s, EventArgs e) { if (Clicked != null) Clicked(this, e); };
            lbl.Click += h;
            Click += h;
            lbl.MouseEnter += delegate { if (BackColor == Theme.Navy) { BackColor = Color.FromArgb(38, 51, 79); lbl.BackColor = Color.FromArgb(38, 51, 79); } };
            lbl.MouseLeave += delegate { if (BackColor == Color.FromArgb(38, 51, 79)) { BackColor = Theme.Navy; lbl.BackColor = Theme.Navy; } };
        }

        public void SetSelected(bool sel)
        {
            bar.BackColor = sel ? Theme.Accent : Theme.Navy;
            BackColor = sel ? Theme.SideActive : Theme.Navy;
            lbl.BackColor = BackColor;
            lbl.ForeColor = sel ? Color.White : Color.FromArgb(196, 208, 228);
            lbl.Font = sel ? selectedFace : normalFace;
            Invalidate();
        }

        public override string Text
        {
            get { return lbl == null ? base.Text : lbl.Text; }
            set { base.Text = value; if (lbl != null) lbl.Text = value; }
        }

        /// <summary>栏目未读红点：有新内容时在右侧画一个红点，进入该栏目后清掉。</summary>
        private bool badge;
        public bool HasBadge { get { return badge; } }
        public void SetBadge(bool on)
        {
            if (badge == on) return;
            badge = on;
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            PaintNavigation(e.Graphics);
            if (!badge) return;
            int d = Ui.S(9);
            int x = Width - d - Ui.S(10), y = (Height - d) / 2;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(226, 64, 64)))
                e.Graphics.FillEllipse(b, x, y, d, d);
        }
    }

    /// <summary>
    /// 把鼠标滚轮事件转发给参考文献页的 FlowLayoutPanel：
    /// WinForms 的滚轮消息只会送到焦点控件，鼠标停在卡片上时页面不会滚动。
    /// </summary>
    public class WheelRouter : IMessageFilter
    {
        private readonly FlowLayoutPanel target;
        public WheelRouter(FlowLayoutPanel t) { target = t; }

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(Point p);

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x020A) return false;   // WM_MOUSEWHEEL
            if (target == null || target.IsDisposed) return false;
            Control c = Control.FromHandle(WindowFromPoint(Cursor.Position));
            if (c == null) return false;
            Control p = c;
            while (p != null && p != target) p = p.Parent;
            if (p == null) return false;

            int delta = (short)((long)m.WParam >> 16);
            int max = target.VerticalScroll.Maximum - target.VerticalScroll.LargeChange + 1;
            if (max < 0) max = 0;
            int y = -target.AutoScrollPosition.Y - delta;
            if (y < 0) y = 0;
            if (y > max) y = max;
            target.AutoScrollPosition = new Point(0, y);
            return true;
        }
    }

    public class RefCard : Panel
    {
        private Color borderColor = Theme.CardBorder;
        private ToolTip tip = new ToolTip();

        public RefCard(RefItem item, Action<RefItem> onOpen, Action<RefItem> onLocate, Action<RefItem> onRemove)
        {
            Width = Ui.S(430);
            Height = Ui.S(126);
            BackColor = Color.White;
            Margin = new Padding(0, 0, Ui.S(14), Ui.S(14));
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            string kind = item.Kind == null ? "file" : item.Kind.ToLower();
            Color kc;
            string badge;
            if (kind == "folder") { kc = Theme.Warm; badge = "文件夹"; }
            else if (kind == "pdf") { kc = Color.FromArgb(190, 60, 55); badge = "PDF"; }
            else if (kind == "docx") { kc = Color.FromArgb(46, 84, 150); badge = "DOCX"; }
            else { kc = Color.FromArgb(80, 110, 140); badge = "文件"; }

            Panel strip = new Panel();
            strip.SetBounds(0, 0, Ui.S(5), Height);
            strip.BackColor = kc;
            Controls.Add(strip);

            Label lbBadge = new Label();
            lbBadge.Text = badge;
            lbBadge.Font = Theme.FB(8f);
            lbBadge.ForeColor = kc;
            lbBadge.BackColor = Color.White;
            lbBadge.SetBounds(Ui.S(18), Ui.S(12), Ui.S(90), Ui.S(16));
            Controls.Add(lbBadge);

            Label lbTitle = new Label();
            lbTitle.Text = item.Title;
            lbTitle.Font = Theme.FB(11f);
            lbTitle.ForeColor = Theme.Navy;
            lbTitle.BackColor = Color.White;
            lbTitle.AutoEllipsis = true;
            lbTitle.SetBounds(Ui.S(18), Ui.S(32), Width - Ui.S(36), Ui.S(24));
            Controls.Add(lbTitle);

            tip.SetToolTip(lbTitle, item.Title);
            tip.SetToolTip(lbBadge, item.Title + "\r\n" + item.Path);
            Label lbPath = new Label();
            lbPath.Text = item.Path;
            lbPath.Font = Theme.F(8.2f);
            lbPath.ForeColor = Theme.TextFaint;
            lbPath.BackColor = Color.White;
            lbPath.AutoEllipsis = true;
            lbPath.SetBounds(Ui.S(18), Ui.S(60), Width - Ui.S(36), Ui.S(18));
            tip.SetToolTip(lbPath, item.Path);
            Controls.Add(lbPath);

            Button bOpen = MakeFlat("打开", 66, 28, Theme.Accent, Color.White, true);
            bOpen.SetBounds(Ui.S(18), Ui.S(86), Ui.S(66), Ui.S(28));
            bOpen.Click += delegate { onOpen(item); };
            Controls.Add(bOpen);

            Button bLoc = MakeFlat("定位", 66, 28, Color.White, Theme.TextMain, false);
            bLoc.SetBounds(Ui.S(92), Ui.S(86), Ui.S(66), Ui.S(28));
            bLoc.Click += delegate { onLocate(item); };
            Controls.Add(bLoc);

            Button bDel = MakeFlat("移除", 58, 28, Color.White, Theme.TextFaint, false);
            bDel.SetBounds(Ui.S(166), Ui.S(86), Ui.S(58), Ui.S(28));
            bDel.Click += delegate { onRemove(item); };
            Controls.Add(bDel);
            if (item.Personal || (item.Kind != null && item.Kind == "default")) bDel.Visible = false;

            this.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(borderColor))
                {
                    e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
                }
            };
            this.MouseEnter += delegate { borderColor = Color.FromArgb(178, 198, 232); Invalidate(); };
            this.MouseLeave += delegate { borderColor = Theme.CardBorder; Invalidate(); };
            this.DoubleClick += delegate { onOpen(item); };
            lbTitle.DoubleClick += delegate { onOpen(item); };
            lbBadge.DoubleClick += delegate { onOpen(item); };
            lbPath.DoubleClick += delegate { onOpen(item); };
        }

        private Button MakeFlat(string text, int w, int h, Color back, Color fore, bool filled)
        {
            Button b = new Button();
            b.Text = text;
            b.Font = Theme.F(9.2f);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = filled ? 0 : 1;
            b.FlatAppearance.BorderColor = Theme.CardBorder;
            b.BackColor = back;
            b.ForeColor = fore;
            b.Cursor = Cursors.Hand;
            b.TabStop = false;
            return b;
        }
    }

    public partial class MainForm : Form
    {
        private string appDir;
        private string dataPath;
        private string projectRoot;
        private string workspaceFolder;
        private Store store;
        public static bool StartupCancelled;

        private Panel sidebar;
        private Panel loginPanel;
        private Panel avatarPanel;
        private Label loginNameLabel;
        private Label loginHintLabel;
        private TextBox loginTokenBox;
        private Button loginButton;
        private Button loginShowButton;
        private Button logoutButton;
        private CheckBox rememberCheck;
        private TextBox loginPinBox;
        private Button unlockButton;
        private Button useTokenButton;
        private Button forgetButton;
        private Button usePinButton;
        private Button updateButton;
        private Label versionLabel;
        private Button langButton;
        private string[] navTexts;
        private string[] pageTitles;
        private bool savedLoginExists;
        private string savedLoginName;
        private bool useTokenMode;
        private string sessionToken;
        private string sessionLogin;
        private Panel header;
        private Panel pagesHost;
        private Label lblHeaderTitle;
        private Button btnWorkspaceHeader;
        private Button btnOpenWorkspaceHeader;
        /* ---------- 栏目未读红点 ---------- */
        private readonly Dictionary<int, string> newsSeen = new Dictionary<int, string>();
        private readonly Dictionary<int, string> newsNow = new Dictionary<int, string>();
        private Timer newsTimer;
        private SideButton[] navs;
        private Panel[] pages;
        private int pageIndex;

        private ListBox lstEntries;
        private TextBox txtSearch;
        private TextBox txtTitle;
        private TextBox txtContent;
        private DateTimePicker dtDate;
        private ComboBox cbCat;
        private ComboBox cbStatus;
        private TrackBar tbProg;
        private Label lblProgress;
        private Label lblSaved;
        private Label lblCount;
        private Button btnDelete;
        private FlowLayoutPanel flow;
        private Panel p3;
        private Timer saveTimer;
        private Entry current;
        private bool loading;
        private Action layoutLog;
        private Panel refsTop;

        public MainForm()
        {
            Ui.Init();
            appDir = Path.GetDirectoryName(Application.ExecutablePath);
            Lang.Load(appDir);
            LoadNews();
            workspaceFolder = Program.LocalOnly ? AppPaths.Ensure(appDir) : LoadWorkspace();
            if (!Directory.Exists(workspaceFolder))
            {
                workspaceFolder = AppPaths.Ensure(appDir);
                SaveWorkspace(workspaceFolder);
            }
            projectRoot = workspaceFolder;
            dataPath = Path.Combine(appDir, "research_log.json");
            store = LoadStore();
            RefItem defaultRef = store.Refs.Find(r => r.Kind == "default" || r.Title == "Default Reference Material");
            if (defaultRef == null) { defaultRef = new RefItem { Title = "Default Reference Material" }; store.Refs.Insert(0, defaultRef); }
            defaultRef.Kind = "default";
            defaultRef.Path = AppPaths.DefaultReferences(appDir);
            defaultRef.RelPath = "";

            this.Text = "SRPRecorder2027 · " + Updater.CurrentText();
            AutoScaleMode = AutoScaleMode.None;
            SetInitialWindowSize();
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Theme.Bg;
            this.Font = Theme.F(10f);
            this.DoubleBuffered = true;

            saveTimer = new Timer();
            saveTimer.Interval = 700;
            saveTimer.Tick += delegate { saveTimer.Stop(); SaveCurrent(); };

            BuildHeader();
            BuildSidebar();
            RefreshSavedLogin();
            UpdateLoginUi();
            Ui.StaticBuild = true;
            BuildPages();
            Ui.StaticBuild = false;
            pagesHost.BringToFront();
            ClientSizeChanged += delegate { ReflowWorkspace(); };
            Shown += delegate { Dlg.Clamp(this); ReflowWorkspace(); };
            SetPage(Program.LocalOnly ? 3 : 0);
            RefreshCategoryCombo();
            RefreshList();
            if (lstEntries != null && lstEntries.Items.Count > 0)
            {
                lstEntries.SelectedIndex = 0;
            }
            FormClosing += ClosingWorkspace;
            ShowWorkingFolderState(LoadProgressFolder(), null);
            Lang.Apply(this);
        }

        private string ComputeProjectRoot()
        {
            try
            {
                string up2 = Path.GetFullPath(Path.Combine(appDir, "..", ".."));
                if (Directory.Exists(up2) && Path.GetFileName(up2).IndexOf("Synchrotron", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return up2;
                }
            }
            catch { }
            return appDir;
        }

        private string WorkspacePath() { return Path.Combine(appDir, "workspace.json"); }

        private string LoadWorkspace()
        {
            try
            {
                if (File.Exists(WorkspacePath()))
                {
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    Dictionary<string, object> d = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(WorkspacePath(), Encoding.UTF8));
                    if (d != null && d.ContainsKey("folder"))
                    {
                        string f = Convert.ToString(d["folder"]);
                        if (!string.IsNullOrEmpty(f) && Directory.Exists(f)) return f;
                    }
                }
            }
            catch { }
            return "";
        }

        private void SaveWorkspace(string folder)
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["folder"] = folder;
                File.WriteAllText(WorkspacePath(), ser.Serialize(d), new UTF8Encoding(false));
            }
            catch { }
        }

        private Store LoadStore()
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = 20000000;
            try
            {
                if (File.Exists(dataPath))
                {
                    string json = File.ReadAllText(dataPath, Encoding.UTF8);
                    Store s = SyncData.Read(json);
                    if (s != null)
                    {
                        SyncData.Normalize(s);
                        foreach (Entry e in s.Entries)
                        {
                            if (string.IsNullOrEmpty(e.Id)) e.Id = Guid.NewGuid().ToString("N");
                            DateTime date;
                            e.Date = DateTime.TryParse(e.Date, out date) ? date.ToString("yyyy-MM-dd") : DateTime.Today.ToString("yyyy-MM-dd");
                        }
                        if (s.Categories.Count == 0 && !s.CategoriesInitialized) MigrateCategories(s);
                        s.CategoriesInitialized = true;
                        for (int i = s.Refs.Count - 1; i >= 0; i--)
                        {
                            for (int j = i - 1; j >= 0; j--)
                            {
                                if (!string.IsNullOrEmpty(s.Refs[i].Path) && s.Refs[i].Path == s.Refs[j].Path) { s.Refs.RemoveAt(i); break; }
                            }
                        }
                        bool hasDefault = false;
                        foreach (RefItem r0 in s.Refs) if (r0.Kind == "default") hasDefault = true;
                        if (!hasDefault)
                        {
                            string def = AppPaths.DefaultReferences(appDir);
                            if (!Directory.Exists(def)) def = Path.Combine(projectRoot, "同步辐射器件资料", "Default Reference Material");
                            RefItem found = null;
                            foreach (RefItem r1 in s.Refs)
                                if ((r1.Title != null && r1.Title.IndexOf("Default Reference Material", StringComparison.OrdinalIgnoreCase) >= 0) ||
                                    (r1.Path != null && r1.Path.EndsWith("Default Reference Material", StringComparison.OrdinalIgnoreCase))) found = r1;
                            if (found != null) found.Kind = "default";
                            else if (Directory.Exists(def)) s.Refs.Insert(0, new RefItem { Title = "Default Reference Material", Path = def, RelPath = "", Kind = "default" });
                        }
                        projectRoot = !string.IsNullOrEmpty(workspaceFolder) && Directory.Exists(workspaceFolder)
                            ? workspaceFolder
                            : ((s.ProjectRoot != null && Directory.Exists(s.ProjectRoot)) ? s.ProjectRoot : ComputeProjectRoot());
                        s.ProjectRoot = projectRoot;
                        return s;
                    }
                }
            }
            catch (Exception ex) { throw new InvalidDataException("Cannot read research_log.json. The original file was preserved; restore research_log.json.bak if needed.", ex); }
            Store ns = new Store();
            projectRoot = workspaceFolder;
            ns.ProjectRoot = projectRoot;
            ns.CategoriesInitialized = true;
            // Start empty on a new installation; no personal sample data.

            return ns;
        }

        private void MigrateCategories(Store s)
        {
            Dictionary<string, Category> map = new Dictionary<string, Category>();
            foreach (Entry e in s.Entries)
            {
                string name = string.IsNullOrEmpty(e.Category) ? "其他" : e.Category;
                if (!map.ContainsKey(name))
                {
                    Category c = new Category();
                    c.Id = Guid.NewGuid().ToString("N");
                    c.Name = name;
                    c.TaskTotal = 0; c.TaskDone = 0; c.Hours = 0;
                    map[name] = c;
                }
                map[name].TaskTotal++;
                if (e.Status == "已完成") map[name].TaskDone++;
            }
            foreach (Category c in map.Values) s.Categories.Add(c);
            AddDefaultCategory(s, "文献阅读", 8, 2, 20);
            AddDefaultCategory(s, "实验设计", 4, 0, 12);
            AddDefaultCategory(s, "数据分析", 4, 1, 10);
            AddDefaultCategory(s, "写作/汇报", 5, 2, 15);
            AddDefaultCategory(s, "组会/讨论", 6, 1, 6);
            AddDefaultCategory(s, "其他", 3, 0, 4);
            if (s.Categories.Count == 0)
            {
                s.Categories.Add(new Category { Id = Guid.NewGuid().ToString("N"), Name = "文献阅读", TaskTotal = 5, TaskDone = 0, Hours = 10 });
                s.Categories.Add(new Category { Id = Guid.NewGuid().ToString("N"), Name = "其他", TaskTotal = 3, TaskDone = 0, Hours = 4 });
            }
        }

        private void AddDefaultCategory(Store s, string name, int total, int done, double hours)
        {
            foreach (Category c in s.Categories) if (c.Name == name) return;
            s.Categories.Add(new Category { Id = Guid.NewGuid().ToString("N"), Name = name, TaskTotal = total, TaskDone = done, Hours = hours });
        }

        private void Persist()
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = 20000000;
                store.ProjectRoot = projectRoot;
                string json = ser.Serialize(store);
                SyncData.WriteAtomic(dataPath, json);
            }
            catch (Exception ex)
            {
                Msg.Show("保存失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void BuildSidebar()
        {
            sidebar = new Panel();
            sidebar.Dock = DockStyle.Left;
            sidebar.Width = 252;
            sidebar.BackColor = Theme.Navy;
            Controls.Add(sidebar);

            Label brand = brandMark = new Label();
            brand.Text = "SRP";
            brand.Font = new Font("Segoe UI", 12.5f, FontStyle.Bold);
            brand.ForeColor = Color.FromArgb(120, 170, 230);
            brand.BackColor = Theme.Navy;
            brand.SetBounds(22, 22, 60, 36);
            sidebar.Controls.Add(brand);

            langButton = new Button();
            langButton.Text = Lang.En ? "中文" : "EN";
            langButton.Font = Theme.F(8f);
            langButton.FlatStyle = FlatStyle.Flat;
            langButton.FlatAppearance.BorderColor = Color.FromArgb(90, 106, 134);
            langButton.FlatAppearance.BorderSize = 1;
            langButton.BackColor = Color.FromArgb(48, 62, 92);
            langButton.ForeColor = Color.White;
            langButton.Cursor = Cursors.Hand;
            langButton.SetBounds(150, 26, 78, 26);
            langButton.Click += delegate { ToggleLanguage(); };
            sidebar.Controls.Add(langButton);

            Label title = brandTitle = new Label();
            title.Text = "Recorder";
            title.Font = Theme.FB(10.1f);
            title.ForeColor = Color.White;
            title.BackColor = Theme.Navy;
            title.SetBounds(22, 62, 190, 48);
            sidebar.Controls.Add(title);

            Panel divider = sideRule = new Panel();
            divider.BackColor = Color.FromArgb(55, 74, 101);
            divider.SetBounds(22, 118, 188, 1);
            sidebar.Controls.Add(divider);

            navs = new SideButton[6];
            navTexts = new string[] { "成员资料 / Members", "Quick Post", "参考资料 / Refs", "本地记录 / Local Records", "进度同步 / Progress Sync", "使用说明 / Help" };
            for (int i = 0; i < navTexts.Length; i++)
            {
                int idx = i;
                navs[i] = new SideButton(Lang.T(navTexts[i]), 136 + i * 46, 252);
                navs[i].Clicked += delegate { SetPage(idx); };
                sidebar.Controls.Add(navs[i]);
            }

            loginPanel = new Panel();
            loginPanel.BackColor = Theme.Navy;
            loginPanel.SetBounds(14, 0, 224, 152);
            sidebar.Controls.Add(loginPanel);

            avatarPanel = new Panel();
            avatarPanel.SetBounds(0, 0, 40, 40);
            avatarPanel.BackColor = Theme.Navy;
            avatarPanel.Paint += delegate(object s, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                string initial = Program.LocalOnly ? "L" : "";
                string who = !string.IsNullOrEmpty(sessionLogin) ? sessionLogin : savedLoginName;
                if (!string.IsNullOrEmpty(who)) initial = who.Substring(0, 1).ToUpperInvariant();
                using (SolidBrush b = new SolidBrush(string.IsNullOrEmpty(who) ? Color.FromArgb(64, 78, 104) : Theme.Accent))
                    e.Graphics.FillEllipse(b, 0, 0, avatarPanel.Width - 1, avatarPanel.Height - 1);
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    if (initial.Length == 0)
                    {
                        using (Pen silhouette = new Pen(Color.FromArgb(215, 227, 245), Ui.S(1) + 0.5f))
                        {
                            e.Graphics.DrawEllipse(silhouette, Ui.S(13), Ui.S(8), Ui.S(8), Ui.S(8));
                            e.Graphics.DrawArc(silhouette, Ui.S(9), Ui.S(19), Ui.S(16), Ui.S(14), 180, 180);
                        }
                    }
                    else
                    {
                        using (Font fnt = Theme.FB(12f))
                            e.Graphics.DrawString(initial, fnt, Brushes.White, new RectangleF(0, 0, avatarPanel.Width, avatarPanel.Height), sf);
                    }
                }
            };
            loginPanel.Controls.Add(avatarPanel);

            loginNameLabel = new Label();
            loginNameLabel.Font = Theme.FB(9.5f);
            loginNameLabel.ForeColor = Color.White;
            loginNameLabel.BackColor = Theme.Navy;
            loginNameLabel.SetBounds(50, 2, 174, 20);
            loginPanel.Controls.Add(loginNameLabel);

            loginHintLabel = new Label();
            loginHintLabel.Font = Theme.F(7.6f);
            loginHintLabel.ForeColor = Color.FromArgb(150, 166, 190);
            loginHintLabel.BackColor = Theme.Navy;
            loginHintLabel.SetBounds(50, 22, 174, 18);
            loginPanel.Controls.Add(loginHintLabel);

            loginTokenBox = new TextBox();
            loginTokenBox.Font = Theme.F(10f);
            loginTokenBox.AccessibleName = "GitHub token";
            loginTokenBox.UseSystemPasswordChar = true;
            loginTokenBox.ShortcutsEnabled = true;
            loginTokenBox.SetBounds(0, 50, 132, 26);
            loginTokenBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SignIn(); }
            };
            loginPanel.Controls.Add(loginTokenBox);

            loginShowButton = new Button();
            loginShowButton.Text = "显示 / Show";
            loginShowButton.Font = Theme.F(7.2f);
            loginShowButton.FlatStyle = FlatStyle.Flat;
            loginShowButton.FlatAppearance.BorderColor = Color.FromArgb(90, 106, 134);
            loginShowButton.FlatAppearance.BorderSize = 1;
            loginShowButton.BackColor = Color.FromArgb(48, 62, 92);
            loginShowButton.ForeColor = Color.White;
            loginShowButton.Cursor = Cursors.Hand;
            loginShowButton.SetBounds(136, 50, 86, 26);
            loginShowButton.Click += delegate
            {
                loginTokenBox.UseSystemPasswordChar = !loginTokenBox.UseSystemPasswordChar;
                loginShowButton.Text = Lang.T(loginTokenBox.UseSystemPasswordChar ? "显示 / Show" : "隐藏 / Hide");
            };
            loginPanel.Controls.Add(loginShowButton);

            rememberCheck = new CheckBox();
            rememberCheck.Text = "记住登录 / Remember";
            rememberCheck.Font = Theme.F(7.2f);
            rememberCheck.ForeColor = Color.FromArgb(170, 186, 210);
            rememberCheck.BackColor = Theme.Navy;
            rememberCheck.SetBounds(0, 78, 156, 22);
            rememberCheck.FlatStyle = FlatStyle.Flat;
            loginPanel.Controls.Add(rememberCheck);

            loginButton = new Button();
            loginButton.Text = "登录";
            loginButton.Font = Theme.F(9f);
            loginButton.FlatStyle = FlatStyle.Flat;
            loginButton.FlatAppearance.BorderSize = 0;
            loginButton.BackColor = Theme.Accent;
            loginButton.ForeColor = Color.White;
            loginButton.Cursor = Cursors.Hand;
            loginButton.SetBounds(0, 106, 92, 28);
            loginButton.Click += delegate { SignIn(); };
            loginPanel.Controls.Add(loginButton);

            logoutButton = new Button();
            logoutButton.Text = "退出";
            logoutButton.Font = Theme.F(9f);
            logoutButton.FlatStyle = FlatStyle.Flat;
            logoutButton.FlatAppearance.BorderColor = Color.FromArgb(90, 106, 134);
            logoutButton.FlatAppearance.BorderSize = 1;
            logoutButton.BackColor = Color.FromArgb(48, 62, 92);
            logoutButton.ForeColor = Color.White;
            logoutButton.Cursor = Cursors.Hand;
            logoutButton.SetBounds(100, 106, 92, 28);
            logoutButton.Click += delegate { SignOut(); };
            loginPanel.Controls.Add(logoutButton);

            loginPinBox = new TextBox();
            loginPinBox.Font = Theme.F(10f);
            loginPinBox.UseSystemPasswordChar = true;
            loginPinBox.MaxLength = 6;
            loginPinBox.TextAlign = HorizontalAlignment.Center;
            loginPinBox.ShortcutsEnabled = true;
            loginPinBox.SetBounds(0, 50, 118, 26);
            loginPinBox.KeyPress += delegate(object s, KeyPressEventArgs e)
            {
                if (char.IsControl(e.KeyChar)) return;
                if (e.KeyChar < '0' || e.KeyChar > '9') e.Handled = true;
            };
            loginPinBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; UnlockSaved(); }
            };
            loginPanel.Controls.Add(loginPinBox);

            unlockButton = new Button();
            unlockButton.Text = "解锁 / Unlock";
            unlockButton.Font = Theme.F(8.4f);
            unlockButton.FlatStyle = FlatStyle.Flat;
            unlockButton.FlatAppearance.BorderSize = 0;
            unlockButton.BackColor = Theme.Accent;
            unlockButton.ForeColor = Color.White;
            unlockButton.Cursor = Cursors.Hand;
            unlockButton.SetBounds(122, 50, 102, 26);
            unlockButton.Click += delegate { UnlockSaved(); };
            loginPanel.Controls.Add(unlockButton);

            useTokenButton = SmallLoginButton("改用令牌 / Use token", 0, 82, 108);
            useTokenButton.Click += delegate { useTokenMode = true; UpdateLoginUi(); loginTokenBox.Focus(); };
            loginPanel.Controls.Add(useTokenButton);

            forgetButton = SmallLoginButton("忘记 / Forget", 114, 82, 110);
            forgetButton.Click += delegate { ForgetSaved(); };
            loginPanel.Controls.Add(forgetButton);

            usePinButton = SmallLoginButton("用 PIN / PIN", 160, 78, 64);
            usePinButton.Click += delegate { useTokenMode = false; UpdateLoginUi(); loginPinBox.Focus(); };
            loginPanel.Controls.Add(usePinButton);

            updateButton = new Button();
            updateButton.Text = "检查更新 / Check updates";
            updateButton.Font = Theme.F(8.2f);
            updateButton.FlatStyle = FlatStyle.Flat;
            updateButton.FlatAppearance.BorderColor = Color.FromArgb(90, 106, 134);
            updateButton.FlatAppearance.BorderSize = 1;
            updateButton.BackColor = Color.FromArgb(48, 62, 92);
            updateButton.ForeColor = Color.White;
            updateButton.Cursor = Cursors.Hand;
            updateButton.SetBounds(14, 0, 224, 30);
            updateButton.Click += delegate { CheckForUpdates(); };
            sidebar.Controls.Add(updateButton);

            versionLabel = new Label();
            versionLabel.Text = "v" + Updater.CurrentText();
            versionLabel.Font = Theme.F(7.5f);
            versionLabel.ForeColor = Color.FromArgb(120, 136, 164);
            versionLabel.BackColor = Theme.Navy;
            versionLabel.SetBounds(22, 0, 190, 16);
            sidebar.Controls.Add(versionLabel);

            brandCaption = new Label();
            brandCaption.Text = "Synchrotron Project 2027";
            brandCaption.Font = Theme.F(8.1f);
            brandCaption.ForeColor = Color.FromArgb(164, 184, 213);
            brandCaption.BackColor = Theme.Navy;
            sidebar.Controls.Add(brandCaption);
            sidebar.AutoScroll = true;
            sidebar.Resize += delegate { if (uiReady) LayoutRail(); };
        }

        private bool RequireLogin(string caption)
        {
            if (!string.IsNullOrEmpty(sessionToken)) return true;
            Msg.Show("请先在左下角登录 GitHub 账号。", caption);
            return false;
        }

        /// <summary>切换界面语言：静态控件按保存的原文重译，导航与页头单独刷新。</summary>
        private void ToggleLanguage()
        {
            Lang.En = !Lang.En;
            Lang.Save(appDir);
            if (langButton != null) langButton.Text = Lang.En ? "中文" : "EN";
            Lang.ApplyAll();
            UpdateLoginUi();
            RefreshSyncPage();
            if (refsFolders != null) { refsFolders.Invalidate(); ShowRefsFolder(); }
            if (navs != null && navTexts != null)
                for (int i = 0; i < navs.Length && i < navTexts.Length; i++)
                {
                    navs[i].Text = Lang.T(navTexts[i]);
                    navs[i].Invalidate();
                }
            if (pageTitles != null && pageIndex >= 0 && pageIndex < pageTitles.Length)
                lblHeaderTitle.Text = Lang.T(pageTitles[pageIndex]);
            if (progList != null && progList.Columns.Count >= 3)
            {
                progList.Columns[0].Text = Lang.T("名称 / Name");
                progList.Columns[1].Text = Lang.T("大小 / Size");
                progList.Columns[2].Text = Lang.T("修改 / Modified");
            }
            if (pageIndex == 3) RefreshProgressFiles();
            LayoutActivePage();
        }

        private Button SmallLoginButton(string text, int x, int y, int w)
        {
            Button b = new Button();
            b.Text = text;
            b.Font = Theme.F(7.4f);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Color.FromArgb(90, 106, 134);
            b.FlatAppearance.BorderSize = 1;
            b.BackColor = Color.FromArgb(48, 62, 92);
            b.ForeColor = Color.White;
            b.Cursor = Cursors.Hand;
            b.SetBounds(x, y, w, 22);
            return b;
        }

        private void RefreshSavedLogin()
        {
            savedLoginExists = !Program.LocalOnly && RememberedLogin.Exists();
            savedLoginName = savedLoginExists ? RememberedLogin.SavedLogin() : null;
            if (savedLoginExists && string.IsNullOrEmpty(savedLoginName))
            {
                // A temporary credential-store read failure is not a request to erase a saved sign-in.
                savedLoginExists = false;
            }
            if (!savedLoginExists) { savedLoginName = null; useTokenMode = false; }
        }

        private void UpdateLoginUi()
        {
            if (loginNameLabel == null) return;
            bool signed = !string.IsNullOrEmpty(sessionLogin);
            bool saved = !signed && savedLoginExists && !useTokenMode;
            loginNameLabel.Text = signed ? sessionLogin : (saved ? savedLoginName : "未登录 / Not signed in");
            loginHintLabel.Text = signed
                ? "已登录 / Signed in"
                : (saved ? "6 位 PIN 解锁 / Unlock with PIN" : "GitHub 访问令牌 / GitHub token");
            if (loginTokenBox != null) loginTokenBox.Visible = !signed && !saved;
            if (loginShowButton != null) loginShowButton.Visible = !signed && !saved;
            if (rememberCheck != null) rememberCheck.Visible = !signed && !saved;
            if (loginButton != null) loginButton.Visible = !signed && !saved;
            if (loginPinBox != null) loginPinBox.Visible = saved;
            if (unlockButton != null) unlockButton.Visible = saved;
            if (useTokenButton != null) useTokenButton.Visible = saved;
            if (forgetButton != null) forgetButton.Visible = saved;
            if (usePinButton != null) usePinButton.Visible = !signed && useTokenMode && savedLoginExists;
            if (logoutButton != null) logoutButton.Visible = signed;
            if (Program.LocalOnly)
            {
                loginNameLabel.Text = "本机模式 / Local mode";
                loginHintLabel.Text = "常规启动可登录 / Relaunch to sign in";
                foreach (Control item in new Control[] { loginTokenBox, loginShowButton, rememberCheck, loginButton,
                    loginPinBox, unlockButton, useTokenButton, forgetButton, usePinButton, logoutButton })
                    if (item != null) item.Visible = false;
                if (updateButton != null) { updateButton.Enabled = false; updateButton.Visible = false; }
            }
            if (helpEditor != null) helpEditor.ReadOnly = !signed;
            if (avatarPanel != null) avatarPanel.Invalidate();
            if (loginShowButton != null && loginTokenBox != null)
                loginShowButton.Text = loginTokenBox.UseSystemPasswordChar ? "显示 / Show" : "隐藏 / Hide";
            if (loginPanel != null) Lang.Apply(loginPanel);
            if (uiReady) ReflowWorkspace();
            UpdateGithubState();
            UpdateSyncActionState();
        }

        private async void SignIn()
        {
            if (Program.LocalOnly || loginButton == null || !loginButton.Enabled) return;
            string token = CleanToken(loginTokenBox.Text);
            if (token.Length == 0)
            {
                Msg.Show("请先粘贴你的 GitHub 访问密钥 / Paste your GitHub token first.", "登录");
                return;
            }
            authBusy = true; UpdateActionGates();
            loginHintLabel.Text = "正在验证… / Checking…";
            try
            {
                string login = await Task.Run(() => GitHubSync.GetUserLogin(token));
                if (!(await EnsureTeamDestination(token))) { UpdateLoginUi(); return; }
                sessionToken = token;
                sessionLogin = login;
                authBusy = false;
                CompletedSignIn();
                if (rememberCheck.Checked) SaveLoginWithPin(login, token);
            }
            catch (Exception ex)
            {
                sessionToken = null;
                sessionLogin = null;
                UpdateLoginUi();
                Msg.Show("登录失败 / Sign-in failed: " + ex.Message, "登录", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally { authBusy = false; UpdateActionGates(); Lang.Apply(this); }
        }

        /// <summary>首次使用令牌登录后，可选地设置 6 位 PIN 并把登录保存在系统凭据库。</summary>
        private void SaveLoginWithPin(string login, string token)
        {
            string pin = PinDialog.Ask(this, "设置 6 位 PIN / Set a 6-digit PIN",
                "PIN 只解锁本机保存的令牌，每次登录仍须在线验证。令牌失效后需更换。 / A PIN unlocks the saved token. Each sign-in still requires online verification. Replace expired tokens.",
                true);
            if (pin == null) { rememberCheck.Checked = false; return; }
            if (!RememberedLogin.Save(login, token, pin))
            {
                Msg.Show("保存失败：系统凭据库不可用。 / Could not save to the credential store.", "登录", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                rememberCheck.Checked = false;
                return;
            }
            savedLoginExists = true;
            savedLoginName = login;
            useTokenMode = false;
            RememberedLogin.ResetFailures(appDir);
            rememberCheck.Checked = false;
            UpdateLoginUi();
            Msg.Show("已保存登录，下次用 6 位 PIN 解锁。 / Saved; next time unlock with your 6-digit PIN.", "登录");
        }

        private async void UnlockSaved()
        {
            if (Program.LocalOnly || authBusy || !string.IsNullOrEmpty(sessionToken) || !savedLoginExists ||
                useTokenMode || string.IsNullOrEmpty(savedLoginName) || unlockButton == null || !unlockButton.Enabled) return;
            string pin = (loginPinBox.Text ?? "").Trim();
            if (!RememberedLogin.ValidPin(pin))
            {
                loginHintLabel.Text = "请输入 6 位数字 / Enter 6 digits";
                loginPinBox.Focus();
                return;
            }
            authBusy = true; UpdateActionGates();
            loginHintLabel.Text = "正在解锁… / Unlocking…";
            try
            {
                RememberedLogin.Saved saved = await Task.Run(() => RememberedLogin.Unlock(pin));
                loginPinBox.Text = "";
                if (saved == null)
                {
                    int fails = RememberedLogin.RecordFailure(appDir);
                    if (fails >= RememberedLogin.MaxAttempts)
                    {
                        RememberedLogin.Delete(appDir);
                        savedLoginExists = false;
                        savedLoginName = null;
                        useTokenMode = false;
                        UpdateLoginUi();
                        Msg.Show("连续 5 次 PIN 错误，已清除保存的登录。请改用 GitHub 令牌登录。 / Too many wrong PINs; the saved sign-in was cleared. Sign in with your token.", "登录", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    else
                    {
                        UpdateLoginUi();
                        loginHintLabel.Text = "PIN 错误，还可尝试 " + (RememberedLogin.MaxAttempts - fails) + " 次 / Wrong PIN";
                        loginPinBox.Focus();
                    }
                    return;
                }
                // A PIN only unlocks local storage. Always verify the token before publishing a session.
                RememberedLogin.ResetFailures(appDir);
                loginHintLabel.Text = "正在验证 GitHub 令牌… / Checking GitHub token…";
                string verified = await Task.Run(() => GitHubSync.VerifyRememberedLogin(saved));
                if (!(await EnsureTeamDestination(saved.Token))) { UpdateLoginUi(); return; }
                sessionToken = saved.Token;
                sessionLogin = verified;
                useTokenMode = false;
                authBusy = false;
                CompletedSignIn();
            }
            catch (GitHubApiException ex)
            {
                sessionToken = null;
                sessionLogin = null;
                if (ex.StatusCode == 401)
                {
                    // Don't delete user credentials automatically. Hide this PIN option until app restart or replacement.
                    savedLoginExists = false;
                    savedLoginName = null;
                    useTokenMode = true;
                    UpdateLoginUi();
                    Msg.Show("保存的 GitHub 令牌已失效。请用新的令牌登录。 / Your saved GitHub token is no longer valid. Sign in with a new token.", "登录", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                else
                {
                    UpdateLoginUi();
                    Msg.Show("GitHub 暂未确认登录。请稍后重试。 / GitHub could not confirm sign-in. Try again later.", "登录", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            catch (Exception)
            {
                sessionToken = null;
                sessionLogin = null;
                UpdateLoginUi();
                Msg.Show("无法验证保存的登录。请重试，或改用 GitHub 令牌登录。 / Could not verify saved sign-in. Retry or sign in with a GitHub token.", "登录", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally { authBusy = false; UpdateActionGates(); Lang.Apply(this); }
        }

        private void ForgetSaved()
        {
            if (Msg.Show("忘记这台电脑上保存的登录？下次需要用 GitHub 令牌重新登录。 / Forget the saved sign-in? You will need your token next time.", "忘记登录", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            RememberedLogin.Delete(appDir);
            savedLoginExists = false;
            savedLoginName = null;
            useTokenMode = false;
            UpdateLoginUi();
        }

        private void SignOut()
        {
            if (Msg.Show("退出登录将直接关闭程序，确定退出？", "退出登录", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            // Mutate credentials only once FormClosing accepts the close (unsent drafts may cancel).
            Close();
        }

        private void BuildHeader()
        {
            header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 88;
            header.BackColor = Color.White;
            header.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.CardBorder))
                {
                    e.Graphics.DrawLine(p, 0, header.Height - 1, header.Width, header.Height - 1);
                }
            };
            Controls.Add(header);

            lblHeaderTitle = new Label();
            lblHeaderTitle.UseMnemonic = false;   // “References & Materials”中的 & 不是快捷键前缀，要原样显示
            lblHeaderTitle.Text = "研究日志";
            lblHeaderTitle.Font = Theme.FB(15.5f);
            lblHeaderTitle.ForeColor = Theme.Navy;
            lblHeaderTitle.BackColor = Color.White;
            lblHeaderTitle.SetBounds(28, 16, 700, 30);
            lblHeaderTitle.AutoEllipsis = true;
            header.Controls.Add(lblHeaderTitle);

            Button bWs = new Button();
            btnWorkspaceHeader = bWs;
            bWs.Text = "更换工作文件夹";
            bWs.Font = Theme.F(8.8f);
            bWs.FlatStyle = FlatStyle.Flat;
            bWs.FlatAppearance.BorderSize = 1;
            bWs.FlatAppearance.BorderColor = Theme.CardBorder;
            bWs.BackColor = Color.White;
            bWs.ForeColor = Theme.TextMain;
            bWs.Cursor = Cursors.Hand;
            bWs.SetBounds(header.Width - 560, 24, 270, 40);
            bWs.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            bWs.Click += delegate { ChangeWorkspace(); };
            header.Controls.Add(bWs);

            Button bOpen = new Button();
            btnOpenWorkspaceHeader = bOpen;
            bOpen.Text = "打开工作文件夹";
            bOpen.Font = Theme.F(8.8f);
            bOpen.FlatStyle = FlatStyle.Flat;
            bOpen.FlatAppearance.BorderSize = 1;
            bOpen.FlatAppearance.BorderColor = Theme.CardBorder;
            bOpen.BackColor = Color.White;
            bOpen.ForeColor = Theme.TextMain;
            bOpen.Cursor = Cursors.Hand;
            bOpen.SetBounds(header.Width - 276, 24, 248, 40);
            bOpen.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            bOpen.Click += delegate { OpenProgressFolder(); };
            header.Controls.Add(bOpen);

            // 窄窗口下标题不能压在右侧按钮下面：按剩余宽度收窄并省略。
            header.Resize += delegate { LayoutHeader(); };
            LayoutHeader();
        }

        private void LayoutHeader() { LayoutTopBar(); }

        private void LayoutActivePage() { ReflowWorkspace(); }

        private void BuildPages()
        {
            pagesHost = new Panel();
            pagesHost.Dock = DockStyle.Fill;
            pagesHost.BackColor = Theme.Bg;
            pagesHost.Padding = new Padding(18);
            Controls.Add(pagesHost);

            pages = new Panel[6];
            pages[0] = BuildTeamPage();
            pages[1] = BuildPostsPage();
            pages[2] = BuildRefsAndCategoriesPage();
            pages[3] = BuildLocalProgressPage();
            pages[4] = BuildSyncPage();
            pages[5] = BuildHelpPage();
            for (int i = 0; i < pages.Length; i++)
            {
                pages[i].Dock = DockStyle.Fill;
                pages[i].BackColor = Color.White;
                pages[i].Visible = false;
                pagesHost.Controls.Add(pages[i]);
            }
            // UpdateLoginUi 在页面建立前就运行过；页面齐全后再套用一次登录状态，未登录时按钮一开始就是禁用外观。
            UpdateSyncActionState();
        }

        private Panel BuildLogPage()
        {
            Panel page = new Panel();
            page.Padding = new Padding(0);

            Panel editor = new Panel();
            editor.Dock = DockStyle.Fill;
            editor.BackColor = Color.White;

            Panel left = new Panel();
            left.Dock = DockStyle.Left;
            left.Width = 316;
            left.BackColor = Color.FromArgb(250, 251, 253);
            left.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.CardBorder))
                {
                    e.Graphics.DrawLine(p, left.Width - 1, 0, left.Width - 1, left.Height);
                }
            };

            page.Controls.Add(editor);
            page.Controls.Add(left);

            txtSearch = new TextBox();
            txtSearch.Font = Theme.F(9.2f);
            txtSearch.BorderStyle = BorderStyle.FixedSingle;
            txtSearch.SetBounds(16, 16, 282, 28);
            txtSearch.ForeColor = Theme.TextFaint;
            txtSearch.Text = "搜索标题或内容";
            txtSearch.GotFocus += delegate { if (txtSearch.Text == "搜索标题或内容") { txtSearch.Text = ""; txtSearch.ForeColor = Theme.TextMain; } };
            txtSearch.LostFocus += delegate { if (txtSearch.Text.Trim().Length == 0) { txtSearch.Text = "搜索标题或内容"; txtSearch.ForeColor = Theme.TextFaint; } };
            txtSearch.TextChanged += delegate { if (txtSearch.ForeColor != Theme.TextFaint) RefreshList(true); };
            left.Controls.Add(txtSearch);

            Button btnNew = new Button();
            btnNew.Text = "＋  新建记录";
            btnNew.Font = Theme.FB(9.2f);
            btnNew.FlatStyle = FlatStyle.Flat;
            btnNew.FlatAppearance.BorderSize = 0;
            btnNew.BackColor = Theme.Accent;
            btnNew.ForeColor = Color.White;
            btnNew.Cursor = Cursors.Hand;
            btnNew.SetBounds(16, 54, 282, 34);
            btnNew.Click += delegate { NewEntry(); };
            left.Controls.Add(btnNew);

            lstEntries = new ListBox();
            lstEntries.SetBounds(0, 102, 316, 400);
            lstEntries.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            lstEntries.BorderStyle = BorderStyle.None;
            lstEntries.DrawMode = DrawMode.OwnerDrawFixed;
            lstEntries.ItemHeight = Ui.S(68);
            lstEntries.BackColor = Color.FromArgb(250, 251, 253);
            lstEntries.Font = Theme.F(9.5f);
            lstEntries.IntegralHeight = false;
            lstEntries.DrawItem += LstEntries_DrawItem;
            lstEntries.SelectedIndexChanged += delegate
            {
                if (loading) return;
                SaveCurrent();
                if (lstEntries.SelectedIndex >= 0 && lstEntries.SelectedIndex < lstEntries.Items.Count)
                {
                    LoadEntry(lstEntries.Items[lstEntries.SelectedIndex] as Entry);
                }
            };
            left.Controls.Add(lstEntries);

            lblCount = new Label();
            lblCount.Text = "";
            lblCount.Font = Theme.F(8.3f);
            lblCount.ForeColor = Theme.TextFaint;
            lblCount.BackColor = Color.FromArgb(250, 251, 253);
            lblCount.SetBounds(16, 0, 200, 18);
            lblCount.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            lblCount.Top = left.Height - 26;
            left.Controls.Add(lblCount);

            // editor contents
            txtTitle = new TextBox();
            txtTitle.Font = Theme.FB(16f);
            txtTitle.BorderStyle = BorderStyle.None;
            txtTitle.ForeColor = Theme.Navy;
            txtTitle.BackColor = Color.White;
            txtTitle.SetBounds(28, 18, 552, 38);
            txtTitle.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            txtTitle.TextChanged += delegate { ScheduleSave(); if (lblSaved != null) lblSaved.Text = ""; UpdateSelectedTitle(); };
            editor.Controls.Add(txtTitle);

            Panel line = new Panel();
            line.BackColor = Color.FromArgb(226, 231, 240);
            line.SetBounds(28, 64, 552, 1);
            line.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            editor.Controls.Add(line);

            AddMetaLabel(editor, "日期", 28, 78);
            dtDate = new DateTimePicker();
            dtDate.Format = DateTimePickerFormat.Custom;
            dtDate.CustomFormat = "yyyy-MM-dd";
            dtDate.Font = Theme.F(9f);
            dtDate.SetBounds(28, 98, 118, 26);
            dtDate.ValueChanged += delegate { ScheduleSave(); };
            editor.Controls.Add(dtDate);

            AddMetaLabel(editor, "类别", 156, 78);
            cbCat = new ComboBox();
            cbCat.DropDownStyle = ComboBoxStyle.DropDownList;
            cbCat.Font = Theme.F(9f);

            cbCat.SetBounds(156, 98, 118, 26);
            cbCat.SelectedIndexChanged += delegate { ScheduleSave(); };
            editor.Controls.Add(cbCat);

            AddMetaLabel(editor, "状态", 282, 78);
            cbStatus = new ComboBox();
            cbStatus.DropDownStyle = ComboBoxStyle.DropDownList;
            cbStatus.Font = Theme.F(9f);
            cbStatus.Items.AddRange(new object[] { "进行中", "已完成", "暂停" });
            cbStatus.SetBounds(282, 98, 88, 26);
            cbStatus.SelectedIndexChanged += delegate { ScheduleSave(); };
            editor.Controls.Add(cbStatus);

            AddMetaLabel(editor, "进度", 380, 78);
            tbProg = new TrackBar();
            tbProg.Minimum = 0;
            tbProg.Maximum = 100;
            tbProg.TickStyle = TickStyle.None;
            tbProg.SetBounds(378, 96, 116, 34);
            tbProg.ValueChanged += delegate
            {
                lblProgress.Text = tbProg.Value + "%";
                ScheduleSave();
            };
            editor.Controls.Add(tbProg);

            lblProgress = new Label();
            lblProgress.Text = "0%";
            lblProgress.Font = Theme.FB(9f);
            lblProgress.ForeColor = Theme.Accent;
            lblProgress.SetBounds(500, 102, 46, 20);
            editor.Controls.Add(lblProgress);

            Label lc = new Label();
            lc.Text = "研究内容 / 备注";
            lc.Font = Theme.F(8.5f);
            lc.ForeColor = Theme.TextMuted;
            lc.SetBounds(28, 142, 200, 18);
            editor.Controls.Add(lc);

            txtContent = new TextBox();
            txtContent.Multiline = true;
            txtContent.ScrollBars = ScrollBars.Vertical;
            txtContent.BorderStyle = BorderStyle.FixedSingle;
            txtContent.BackColor = Color.White;
            txtContent.Font = Theme.F(10f);
            txtContent.SetBounds(28, 164, 552, 300);
            txtContent.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            txtContent.TextChanged += delegate { ScheduleSave(); if (lblSaved != null) lblSaved.Text = ""; };
            editor.Controls.Add(txtContent);

            Button btnSave = new Button();
            btnSave.Text = "保存";
            btnSave.Font = Theme.FB(9f);
            btnSave.FlatStyle = FlatStyle.Flat;
            btnSave.FlatAppearance.BorderSize = 1;
            btnSave.FlatAppearance.BorderColor = Theme.Accent;
            btnSave.BackColor = Color.White;
            btnSave.ForeColor = Theme.Accent;
            btnSave.Cursor = Cursors.Hand;
            btnSave.SetBounds(28, 0, 82, 32);
            btnSave.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            btnSave.Top = 520;
            btnSave.Click += delegate { SaveCurrent(); };
            editor.Controls.Add(btnSave);

            btnDelete = new Button();
            btnDelete.Text = "删除此记录";
            btnDelete.Font = Theme.F(8.6f);
            btnDelete.FlatStyle = FlatStyle.Flat;
            btnDelete.FlatAppearance.BorderSize = 0;
            btnDelete.BackColor = Color.White;
            btnDelete.ForeColor = Theme.TextFaint;
            btnDelete.Cursor = Cursors.Hand;
            btnDelete.SetBounds(508, 520, 96, 32);
            btnDelete.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            btnDelete.Click += delegate { DeleteCurrent(); };
            editor.Controls.Add(btnDelete);

            lblSaved = new Label();
            lblSaved.Text = "自动保存";
            lblSaved.Font = Theme.F(8f);
            lblSaved.ForeColor = Theme.TextFaint;
            lblSaved.SetBounds(122, 528, 300, 18);
            lblSaved.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            editor.Controls.Add(lblSaved);

            layoutLog = delegate
            {
                btnSave.Top = page.Height - Ui.S(50);
                btnDelete.Top = page.Height - Ui.S(50);
                btnDelete.Left = Math.Max(Ui.S(400), editor.Width - Ui.S(116));
                lblSaved.Top = page.Height - Ui.S(42);
                txtTitle.Width = Math.Max(Ui.S(300), editor.Width - Ui.S(56));
                line.Width = Math.Max(Ui.S(300), editor.Width - Ui.S(56));
                txtContent.Width = Math.Max(Ui.S(300), editor.Width - Ui.S(56));
                txtContent.Height = Math.Max(Ui.S(120), page.Height - Ui.S(164) - Ui.S(66));
                lblCount.Top = left.Height - Ui.S(26);
            };
            page.Resize += delegate { if (uiReady) layoutLog(); };

            return page;
        }

        private void AddMetaLabel(Panel parent, string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = Theme.F(8.8f);
            l.ForeColor = Theme.TextMuted;
            l.SetBounds(x, y, 90, 16);
            parent.Controls.Add(l);
        }

        private Panel BuildRefPage()
        {
            Panel page = new Panel();

            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Height = 76;
            top.BackColor = Color.White;
            page.Controls.Add(top);
            refsTop = top;

            Label h = new Label();
            h.Text = "资料库";
            h.Font = Theme.FB(12.5f);
            h.ForeColor = Theme.Navy;
            h.BackColor = Color.White;
            h.SetBounds(0, 14, 400, 26);
            top.Controls.Add(h);

            Label t = new Label();
            t.Text = "左边选择文件夹，右边查看其中的文件；参考资料只读，上传与下载在“进度同步”页。";
            t.Font = Theme.F(8.8f);
            t.ForeColor = Theme.TextMuted;
            t.BackColor = Color.White;
            t.AutoEllipsis = true;
            t.SetBounds(2, 46, 900, 22);
            top.Controls.Add(t);
            DrawRule(top);

            // 用户 2026-11-05 要求：竖排文件夹列表 + 右侧文件列表（可滚动），取代横排卡片。
            Panel body = new Panel();
            body.Dock = DockStyle.Fill;
            body.BackColor = Color.White;

            refsFolders = new ListBox();
            refsFolders.Dock = DockStyle.Left;
            refsFolders.Width = Ui.S(270);
            refsFolders.BorderStyle = BorderStyle.None;
            refsFolders.BackColor = Theme.Bg;
            refsFolders.DrawMode = DrawMode.OwnerDrawFixed;
            refsFolders.ItemHeight = Ui.S(52);
            refsFolders.IntegralHeight = false;
            refsFolders.DrawItem += DrawRefsFolder;
            refsFolders.SelectedIndexChanged += delegate { ShowRefsFolder(); };

            Panel right = new Panel();
            right.Dock = DockStyle.Fill;
            right.BackColor = Color.White;
            right.Padding = new Padding(Ui.S(16), 0, 0, 0);

            Panel head = new Panel();
            head.Dock = DockStyle.Top;
            head.Height = Ui.S(66);
            head.BackColor = Color.White;
            refsFolderTitle = new Label();
            refsFolderTitle.Font = Theme.FB(11f);
            refsFolderTitle.ForeColor = Theme.Navy;
            refsFolderTitle.BackColor = Color.White;
            refsFolderTitle.AutoEllipsis = true;
            refsFolderTitle.SetBounds(0, Ui.S(6), Ui.S(400), Ui.S(26));
            head.Controls.Add(refsFolderTitle);
            refsFolderPath = new Label();
            refsFolderPath.Font = Theme.F(8.4f);
            refsFolderPath.ForeColor = Theme.TextMuted;
            refsFolderPath.BackColor = Color.White;
            refsFolderPath.AutoEllipsis = true;
            refsFolderPath.SetBounds(0, Ui.S(36), Ui.S(400), Ui.S(22));
            head.Controls.Add(refsFolderPath);
            refsOpenButton = MakeTopButton("打开文件", 120);
            refsOpenButton.Click += delegate { OpenRefsSelection(); };
            DisabledLook(refsOpenButton); SetPrimary(refsOpenButton);
            head.Controls.Add(refsOpenButton);
            refsLocateButton = MakeTopButton("打开文件夹", 120);
            refsLocateButton.Click += delegate { LocateRefsSelection(); };
            DisabledLook(refsLocateButton);
            head.Controls.Add(refsLocateButton);
            refsFiles = new ListView();
            refsFiles.Dock = DockStyle.Fill;
            refsFiles.View = View.Details;
            refsFiles.FullRowSelect = true;
            refsFiles.MultiSelect = false;
            refsFiles.HideSelection = false;
            refsFiles.BorderStyle = BorderStyle.FixedSingle;
            refsFiles.Font = Theme.F(9.2f);
            refsFiles.Columns.Add("名称", Ui.S(360));
            refsFiles.Columns.Add("子文件夹", Ui.S(160));
            refsFiles.Columns.Add("大小", Ui.S(100));
            refsFiles.Columns.Add("修改时间", Ui.S(170));
            refsFiles.DoubleClick += delegate { OpenRefsSelection(); };
            refsFiles.Resize += delegate
            {
                int w = Math.Max(1, refsFiles.ClientSize.Width - Dip(6));
                refsFiles.Columns[1].Width = Math.Min(Dip(160), w / 5);
                refsFiles.Columns[2].Width = Math.Min(Dip(96), w / 6);
                refsFiles.Columns[3].Width = Math.Min(Dip(165), w / 3);
                refsFiles.Columns[0].Width = Math.Max(1, w - refsFiles.Columns[1].Width - refsFiles.Columns[2].Width - refsFiles.Columns[3].Width);
            };
            refsFiles.SelectedIndexChanged += delegate { refsOpenButton.Enabled = refsFiles.SelectedItems.Count > 0; };

            refsEmpty = new Label();
            refsEmpty.Dock = DockStyle.Fill;
            refsEmpty.TextAlign = ContentAlignment.MiddleCenter;
            refsEmpty.Font = Theme.F(9.5f);
            refsEmpty.ForeColor = Theme.TextMuted;
            refsEmpty.BackColor = Color.White;
            refsEmpty.Visible = false;

            right.Controls.Add(head);
            body.Controls.Add(right);
            body.Controls.Add(refsFolders);
            // A single Fill container avoids hidden ListView/empty-state siblings
            // incorrectly reclaiming space under the action bar when swapped.
            Panel listing = new Panel { Dock = DockStyle.Fill };
            listing.Controls.Add(refsFiles);
            listing.Controls.Add(refsEmpty);
            right.Controls.Add(listing); listing.BringToFront();
            page.Controls.Add(body); body.BringToFront();
            bool arrangingRefs = false;
            layoutReferencesPanel = delegate
            {
                if (arrangingRefs || !uiReady) return;
                arrangingRefs = true;
                try
                {
                    int pad = Dip(page.Width < Dip(650) ? 12 : 18), gap = Dip(8);
                    page.Padding = new Padding(pad, 0, pad, pad);
                    int available = Math.Max(1, page.ClientSize.Width - 2 * pad);
                    FitLabel(h, 0, pad, available, Dip(27));
                    FitLabel(t, 0, h.Bottom + Dip(3), available, WrappedHeight(t, available, 22));
                    top.Height = t.Bottom + Dip(10);
                    int folderWidth = Math.Max(Dip(130), Math.Min(Dip(222), available / 3));
                    refsFolders.Width = folderWidth;
                    refsFolders.ItemHeight = Math.Min(255, Dip(54));
                    right.Padding = new Padding(pad, 0, 0, 0);
                    int w = Math.Max(1, available - folderWidth - pad);
                    int bw = Math.Min((w - gap) / 2, Math.Max(MinimumButton(refsOpenButton, 105), MinimumButton(refsLocateButton, 105)));
                    bool stack = w - 2 * bw - 2 * gap < Dip(180);
                    int actionX = stack ? 0 : w - 2 * bw - gap;
                    int titleW = stack ? w : actionX - gap;
                    FitLabel(refsFolderTitle, 0, Dip(10), titleW, Dip(26));
                    FitLabel(refsFolderPath, 0, refsFolderTitle.Bottom, titleW, Dip(22));
                    int y = stack ? refsFolderPath.Bottom + Dip(4) : Dip(15);
                    Place(refsOpenButton, actionX, y, bw, Dip(33));
                    Place(refsLocateButton, refsOpenButton.Right + gap, y, bw, Dip(33));
                    head.Height = Math.Max(refsFolderPath.Bottom, refsLocateButton.Bottom) + Dip(10);
                    refsOpenButton.Enabled = refsFiles.SelectedItems.Count > 0;
                    refsEmpty.AutoEllipsis = true;
                    refsEmpty.Padding = new Padding(Dip(6));
                    refsFolders.Invalidate();
                }
                finally { arrangingRefs = false; }
            };
            page.Resize += delegate { layoutReferencesPanel(); };
            page.VisibleChanged += delegate { if (page.Visible) layoutReferencesPanel(); };
            return page;
        }

        /* ---------- 参考资料页：竖排文件夹 + 文件列表 ---------- */

        private ListBox refsFolders;
        private ListView refsFiles;
        private Label refsFolderTitle, refsFolderPath, refsEmpty;
        private Button refsOpenButton, refsLocateButton;
        private class RefsFolder { public string Zh, En, Path, EmptyZh, EmptyEn; public int Count; }
        private readonly List<RefsFolder> refsFolderItems = new List<RefsFolder>();

        private static int CountRefFiles(string dir)
        {
            try { return Directory.Exists(dir) ? RefFiles(dir).Count : 0; } catch { return 0; }
        }

        /// <summary>文件夹中的资料文件（递归），不含下载过程中的临时文件与 .bak 备份。</summary>
        private static List<string> RefFiles(string dir)
        {
            List<string> files = new List<string>();
            foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
            {
                string name = Path.GetFileName(f);
                if (name.IndexOf(".bak-", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf(".tmp-", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf(".dl-", StringComparison.OrdinalIgnoreCase) >= 0 || name.Equals("README.txt", StringComparison.OrdinalIgnoreCase) || name.StartsWith("~$")) continue;
                files.Add(f);
            }
            files.Sort(StringComparer.OrdinalIgnoreCase);
            return files;
        }

        private void DrawRefsFolder(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= refsFolderItems.Count) return;
            RefsFolder item = refsFolderItems[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush bg = new SolidBrush(selected ? Color.White : Theme.Bg)) e.Graphics.FillRectangle(bg, e.Bounds);
            if (selected) using (SolidBrush bar = new SolidBrush(Theme.Accent)) e.Graphics.FillRectangle(bar, e.Bounds.X, e.Bounds.Y, Ui.S(4), e.Bounds.Height);
            Rectangle title = new Rectangle(e.Bounds.X + Ui.S(16), e.Bounds.Y + Ui.S(7), e.Bounds.Width - Ui.S(24), Ui.S(22));
            Rectangle sub = new Rectangle(title.X, e.Bounds.Y + Ui.S(28), title.Width, Ui.S(18));
            using (Font name = selected ? Theme.FB(9.6f) : Theme.F(9.6f))
            using (Font meta = Theme.F(8.2f))
            {
                TextRenderer.DrawText(e.Graphics, Lang.En ? item.En : item.Zh, name, title, selected ? Theme.Navy : Theme.TextMain, TextFormatFlags.EndEllipsis | SingleLine);
                TextRenderer.DrawText(e.Graphics, item.Count + (Lang.En ? (item.Count == 1 ? " file" : " files") : " 个文件"), meta, sub, Theme.TextMuted, TextFormatFlags.EndEllipsis | SingleLine);
            }
        }

        private void LayoutRefsPage() { RebuildRefs(); }

        /// <summary>刷新文件夹列表（团队默认资料库、公共资料、我的参考资料、他人内容），保留当前选择。</summary>
        private void RebuildRefs()
        {
            if (refsFolders == null || !uiReady) return;
            string keep = refsFolders.SelectedIndex >= 0 && refsFolders.SelectedIndex < refsFolderItems.Count ? refsFolderItems[refsFolders.SelectedIndex].Path : null;
            refsFolderItems.Clear();
            refsFolderItems.Add(new RefsFolder { Zh = "团队默认资料库", En = "Team default library", Path = AppPaths.DefaultReferences(appDir),
                EmptyZh = "还没有下载团队默认资料库。\n在“进度同步 → 从团队获取”点“下载默认资料库”。", EmptyEn = "The team default library has not been downloaded.\nUse Progress Sync → Get from the team → Download Default Library." });
            refsFolderItems.Add(new RefsFolder { Zh = "公共资料", En = "Public library", Path = AppPaths.PublicLib(appDir),
                EmptyZh = "还没有公共资料。\n在“进度同步”点“下载公共资料库”，文件会永久保存在这里。", EmptyEn = "No public files yet.\nUse Progress Sync → Download Public Library; files stay here permanently." });
            refsFolderItems.Add(new RefsFolder { Zh = "我的参考资料", En = "My references", Path = AppPaths.ReferenceDir(appDir),
                EmptyZh = "这里放你自己的参考资料（PersonalWorkspaceSRRec\\Reference）。", EmptyEn = "Put your own references here (PersonalWorkspaceSRRec\\Reference)." });
            string pub = AppPaths.PublicTemp(appDir);
            if (Directory.Exists(pub))
                foreach (string d in Directory.GetDirectories(pub))
                    refsFolderItems.Add(new RefsFolder { Zh = "他人内容（临时）· " + Path.GetFileName(d), En = "Others (temp) · " + Path.GetFileName(d), Path = d,
                        EmptyZh = "该成员还没有可查看的文件。", EmptyEn = "No files from this member." });
            foreach (RefsFolder f in refsFolderItems) f.Count = CountRefFiles(f.Path);
            refsFolders.BeginUpdate();
            refsFolders.Items.Clear();
            foreach (RefsFolder f in refsFolderItems) refsFolders.Items.Add(f.Zh);
            int index = refsFolderItems.FindIndex(f => string.Equals(f.Path, keep, StringComparison.OrdinalIgnoreCase));
            refsFolders.SelectedIndex = index >= 0 ? index : 0;
            refsFolders.EndUpdate();
            ShowRefsFolder();
        }

        private RefsFolder CurrentRefsFolder()
        {
            int i = refsFolders == null ? -1 : refsFolders.SelectedIndex;
            return i >= 0 && i < refsFolderItems.Count ? refsFolderItems[i] : null;
        }

        private void ShowRefsFolder()
        {
            RefsFolder folder = CurrentRefsFolder();
            if (folder == null || refsFiles == null) return;
            refsFolderTitle.Text = Lang.En ? folder.En : folder.Zh;
            refsFolderPath.Text = folder.Path;
            refsFiles.BeginUpdate();
            refsFiles.Items.Clear();
            List<string> files = Directory.Exists(folder.Path) ? RefFiles(folder.Path) : new List<string>();
            foreach (string f in files)
            {
                FileInfo info = new FileInfo(f);
                string sub = Path.GetDirectoryName(f).Length > folder.Path.Length ? Path.GetDirectoryName(f).Substring(folder.Path.Length).TrimStart('\\') : "";
                ListViewItem item = new ListViewItem(info.Name);
                item.SubItems.Add(sub);
                item.SubItems.Add(Math.Max(1, info.Length / 1024).ToString("N0") + " KB");
                item.SubItems.Add(info.LastWriteTime.ToString("yyyy-MM-dd HH:mm"));
                item.Tag = f;
                refsFiles.Items.Add(item);
            }
            refsFiles.EndUpdate();
            folder.Count = files.Count;
            refsFolders.Invalidate();
            refsEmpty.Text = Lang.En ? folder.EmptyEn : folder.EmptyZh;
            refsEmpty.Visible = files.Count == 0;
            refsFiles.Visible = files.Count > 0;
            if (refsOpenButton != null) refsOpenButton.Enabled = refsFiles.SelectedItems.Count > 0;
        }

        private void OpenRefsSelection()
        {
            if (refsFiles == null || refsFiles.SelectedItems.Count == 0)
            {
                if (refsFiles != null && refsFiles.Items.Count > 0) Msg.Show("请先在右侧列表中选择一个文件。 / Select a file first.", "参考资料");
                return;
            }
            string file = refsFiles.SelectedItems[0].Tag as string;
            if (File.Exists(file)) OpenPath(file); else { Msg.Show("找不到该文件，它可能已被移动或删除。 / File not found.", "参考资料"); RebuildRefs(); }
        }

        private void LocateRefsSelection()
        {
            RefsFolder folder = CurrentRefsFolder();
            if (folder == null) return;
            try
            {
                string file = refsFiles != null && refsFiles.SelectedItems.Count > 0 ? refsFiles.SelectedItems[0].Tag as string : null;
                Directory.CreateDirectory(folder.Path);
                if (file != null && File.Exists(file)) Process.Start("explorer.exe", "/select,\"" + file + "\"");
                else Process.Start("explorer.exe", "\"" + folder.Path + "\"");
            }
            catch { }
        }

        private Button MakeTopButton(string text, int w)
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

        private Panel BuildOverviewPage()
        {
            p3 = new Panel();
            p3.BackColor = Color.White;
            p3.AutoScroll = true;
            return p3;
        }

        private TextBox helpEditor;
        private bool helpDirty;
        private FlowLayoutPanel helpToolbar;
        private Button[] helpToolbarButtons;

        private Panel BuildHelpPage()
        {
            Panel page = new Panel();
            page.BackColor = Color.White;

            helpToolbar = new FlowLayoutPanel();
            helpToolbar.Dock = DockStyle.Top;
            helpToolbar.AutoSize = true;
            helpToolbar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            helpToolbar.FlowDirection = FlowDirection.LeftToRight;
            helpToolbar.WrapContents = true;
            helpToolbar.Padding = new Padding(Ui.S(8), Ui.S(6), Ui.S(8), Ui.S(6));
            helpToolbar.BackColor = Color.White;

            Button upload = CreateHelpButton("上传到 GitHub");
            upload.Click += delegate { UploadHelp(); };
            Button reload = CreateHelpButton("读取云端版本");
            reload.Click += delegate { LoadHelpFromGitHub(true); };
            Button reset = CreateHelpButton("恢复默认");
            reset.Click += delegate { RestoreDefaultHelp(); };
            // 日志同步已取消（用户 2026-11-05 要求），不再提供“改动日志”。
            helpToolbarButtons = new Button[] { upload, reload, reset };
            foreach (Button button in helpToolbarButtons) helpToolbar.Controls.Add(button);

            helpEditor = new TextBox();
            helpEditor.Dock = DockStyle.Fill;
            helpEditor.BorderStyle = BorderStyle.None;
            helpEditor.BackColor = Color.White;
            helpEditor.Font = Theme.F(10f);
            helpEditor.Multiline = true;
            helpEditor.ReadOnly = string.IsNullOrEmpty(sessionToken);
            helpEditor.ScrollBars = ScrollBars.Vertical;
            helpEditor.WordWrap = true;
            helpEditor.ForeColor = Theme.TextMain;
            helpEditor.Name = "helpEditor";
            string local = Path.Combine(appDir, "help_local.md");
            if (File.Exists(local))
            {
                try { helpEditor.Text = HelpEditorText(File.ReadAllText(local, Encoding.UTF8)); }
                catch { helpEditor.Text = Lang.HelpText(); }
            }
            else helpEditor.Text = Lang.HelpText();
            helpEditor.MaxLength = 1000000;
            if (File.Exists(local))
            {
                try
                {
                    helpBaseline = File.ReadAllText(Path.Combine(appDir, "help_origin.sha256")).Trim();
                }
                catch { helpBaseline = ""; } // A draft from an older build is never auto-replaced.
                helpDirty = HelpHash(helpEditor.Text) != helpBaseline;
            }
            helpEditor.TextChanged += delegate { helpDirty = true; ++helpEditRevision; };

            page.Controls.Add(helpEditor);
            page.Controls.Add(helpToolbar);
            return page;
        }

        /// <summary>
        /// Windows 文本框只认 CRLF：Mac 或脚本上传的 help.md 只有 LF 时会挤成一整段。
        /// 读入时统一换行，内容本身不变。
        /// </summary>
        internal static string HelpEditorText(string text)
        {
            return (text ?? "").Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n");
        }

        private Button CreateHelpButton(string text)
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
            b.MinimumSize = new Size(Ui.S(130), Ui.S(34));
            b.Padding = new Padding(Ui.S(8), Ui.S(2), Ui.S(8), Ui.S(2));
            b.Margin = new Padding(Ui.S(4));
            DisabledLook(b);
            return b;
        }

        private string helpBaseline;
        private int helpEditRevision;
        private bool helpLoading;

        private static string HelpHash(string value)
        {
            using (var hash = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(HelpEditorText(value)))).Replace("-", "");
        }

        private void SaveHelpDraft()
        {
            string path = Path.Combine(appDir, "help_local.md");
            if (!File.Exists(path) || File.ReadAllText(path, Encoding.UTF8) != helpEditor.Text)
                SyncData.WriteAtomic(path, helpEditor.Text);
        }

        private void RememberRemoteHelp(string remote)
        {
            // Record the version actually sent or retrieved, not a newer in-flight edit.
            helpBaseline = HelpHash(remote);
            helpDirty = HelpHash(helpEditor.Text) != helpBaseline;
            SaveHelpDraft();
            SyncData.WriteAtomic(Path.Combine(appDir, "help_origin.sha256"), helpBaseline);
        }

        private async void UploadHelp()
        {
            if (RemoteBusy || helpLoading || !RequireLogin("使用说明")) return;
            string text = helpEditor.Text;
            if (string.IsNullOrWhiteSpace(text)) { Msg.Show("使用说明不能为空。 / Help cannot be empty.", "使用说明"); return; }
            SyncConfig c = GitHubSync.LoadConfig(appDir);
            string token = sessionToken;
            helpBusy = true; UpdateActionGates();
            bool sent = false;
            try
            {
                SaveHelpDraft();
                string sha = null;
                string remote = await Task.Run(() => GitHubSync.GetFile(c.owner, c.repo, "help/help.md", c.branch, token, out sha));
                if (remote != null && HelpHash(remote) != HelpHash(text) && HelpHash(remote) != helpBaseline)
                {
                    if (Msg.Show("团队说明与上次读取的版本不同，仍要用当前稿件替换？ / The team version has changed. Replace it with this draft?",
                        "使用说明", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                }
                if (remote == null || HelpHash(remote) != HelpHash(text))
                    await Task.Run(() => GitHubSync.PutFile(c.owner, c.repo, "help/help.md", c.branch, token, text, sha));
                sent = true;
                RememberRemoteHelp(text);
                Msg.Show(helpDirty ? "已上传，之后的修改保留为本地草稿。 / Uploaded. Newer edits remain a local draft."
                    : "团队说明已更新。 / Team help is up to date.", "使用说明");
            }
            catch (Exception ex)
            {
                Msg.Show(Lang.T(sent ? "上传成功，本地保存失败： / Uploaded, but local save failed: "
                    : "上传失败： / Upload failed: ") + ex.Message, "使用说明");
            }
            finally { helpBusy = false; if (!IsDisposed) UpdateActionGates(); }
        }

        private async void LoadHelpFromGitHub(bool manual)
        {
            if (helpEditor == null || helpLoading || helpBusy || updateBusy || string.IsNullOrEmpty(sessionToken)) return;
            if (helpDirty && (!manual || Msg.Show("读取云端将替换当前草稿，继续？ / Replace the current draft with cloud help?", "使用说明", MessageBoxButtons.YesNo) != DialogResult.Yes)) return;
            int revision = helpEditRevision;
            SyncConfig c = GitHubSync.LoadConfig(appDir);
            string token = sessionToken;
            helpLoading = true; UpdateActionGates();
            try
            {
                string sha = null;
                string text = await Task.Run(() => GitHubSync.GetFile(c.owner, c.repo, "help/help.md", c.branch, token, out sha));
                if (!IsCurrentSession(token) || revision != helpEditRevision || updateBusy) return;
                if (string.IsNullOrEmpty(text))
                {
                    if (manual) Msg.Show("云端还没有上传过使用说明。 / No shared help yet.", "使用说明");
                    return;
                }
                helpEditor.Text = HelpEditorText(text);
                RememberRemoteHelp(text);
                if (manual) Msg.Show("已读取云端使用说明。 / Team help loaded.", "使用说明");
            }
            catch (Exception ex) { if (manual && IsCurrentSession(token)) Msg.Show("读取失败：" + ex.Message, "使用说明"); }
            finally { helpLoading = false; if (!IsDisposed) UpdateActionGates(); }
        }

        /// <summary>应用内更新：从公开 Release 下载、校验并在重启后替换程序文件；不触碰用户数据。</summary>
        private async void CheckForUpdates()
        {
            if (Program.LocalOnly) return;
            if (RemoteBusy || historyBusy) return;
            updateBusy = true; UpdateActionGates();
            Cursor = Cursors.WaitCursor;
            try
            {
                Updater.Release rel = await Task.Run(() => Updater.Check());
                Cursor = Cursors.Default;
                if (rel == null)
                {
                    // 与 Mac 一致：检查失败时提供用浏览器打开发布页手动下载。
                    if (Msg.Show("检查更新失败：无法读取 GitHub 发布信息（请确认网络可用，或稍后再试）。\n\n要用浏览器打开发布页手动下载吗？ / Update check failed: cannot read GitHub releases. Open the release page in your browser to download manually?", "检查更新", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                        OpenReleasePage();
                    return;
                }
                if (!Updater.IsNewer(rel.tag_name))
                {
                    Msg.Show("已是最新版本 / Up to date: " + Updater.CurrentText(), "检查更新");
                    return;
                }
                string notes = (rel.body ?? "").Trim();
                if (notes.Length == 0 && Updater.LastCheckUsedReleasePage)
                    notes = "（GitHub 接口暂时限流，已改用发布页检查；更新说明见发布页。） / (GitHub API is rate-limited; checked via the release page. See the release page for notes.)\nhttps://github.com/" + Updater.Owner + "/" + Updater.Repo + "/releases/tag/" + rel.tag_name;
                if (notes.Length > 1200) notes = notes.Substring(0, 1200) + "…";
                string ask = "发现新版本 " + rel.tag_name + "（当前 " + Updater.CurrentText() + "）。\n\n" + notes +
                    "\n\n下载并在重启后安装？本地记录、参考资料与配置不会被删除。 / Download and install after restart? Local progress, references and settings are preserved.";
                if (Msg.Show(ask, "检查更新", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                using (UpdateProgressForm form = new UpdateProgressForm(rel))
                {
                    if (form.ShowDialog(this) != DialogResult.OK)
                    {
                        if (form.Error == null) return;   // 用户取消
                        if (Msg.Show("下载或校验失败 / Download or verification failed: " + form.Error.Message + "\n\n要用浏览器打开发布页手动下载吗？ / Open the release page to download manually?", "检查更新", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                            OpenReleasePage();
                        return;
                    }
                    if (Msg.Show("更新已下载并通过 SHA-256 校验。现在关闭程序并安装？安装后会自动重新打开。 / The update is downloaded and verified. Close and install now? The app reopens automatically.", "检查更新", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    if (!PrepareExit()) return;
                    Updater.ApplyAndRestart(form.Source, appDir, Application.ExecutablePath);
                    updateRestart = true;
                }
                Close();
            }
            catch (Exception ex)
            {
                Cursor = Cursors.Default;
                if (Msg.Show("检查更新失败 / Update failed: " + ex.Message + "\n\n要用浏览器打开发布页手动下载吗？ / Open the release page to download manually?", "检查更新", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    OpenReleasePage();
            }
            finally { updateBusy = false; if (!IsDisposed) { UpdateActionGates(); Cursor = Cursors.Default; } }
        }

        /// <summary>只打开本仓库的公开发布页（固定地址），用于更新失败时手动下载。</summary>
        private static void OpenReleasePage()
        {
            try { Process.Start(new ProcessStartInfo("https://github.com/" + Updater.Owner + "/" + Updater.Repo + "/releases/latest") { UseShellExecute = true }); }
            catch { }
        }

        private void RestoreDefaultHelp()
        {
            if (Msg.Show("将编辑框恢复为软件自带的使用说明（上传前不影响云端）。继续？", "使用说明", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            if (!RequireLogin("使用说明")) return;
            helpEditor.Text = Lang.HelpText();
            helpDirty = true;
        }



        private void SetPage(int idx) { SetPage(idx, true); }

        /// <summary>切换页面。interactive=false 用于程序化导航（--shot 截图自检、离线测试），
        /// 此时拦截不弹模态对话框，否则无人点击会让进程永久阻塞（曾导致 Windows CI 卡满 15 分钟超时）。</summary>
        private void SetPage(int idx, bool interactive)
        {
            if (idx < 0 || idx >= pages.Length) throw new ArgumentOutOfRangeException("idx");
            if (saveTimer != null && saveTimer.Enabled) { saveTimer.Stop(); SaveCurrent(); }
            if (idx == 5 && helpEditor != null && !helpDirty)
                LoadHelpFromGitHub(false);
            pageIndex = idx;
            LayoutHeader();
            if (uiReady) LayoutActivePage();
            MarkNewsSeen(idx);
            for (int i = 0; i < pages.Length; i++)
            {
                pages[i].Visible = (i == idx);
                navs[i].SetSelected(i == idx);
            }
            string[] titles = new string[] { "成员资料", "Quick Post", "参考文献与资料", "本地记录", "进度同步", "使用说明" };
            pageTitles = titles;
            lblHeaderTitle.Text = Lang.T(titles[idx]);
            if (idx == 0) RefreshTeamPage();
            if (idx == 1) RefreshPostsPage();
            if (idx == 2) RebuildRefs();
            if (idx == 3 && txtProgPath != null) RefreshProgressFiles();
            if (idx == 4) RefreshSyncPage();
            Lang.Apply(this);
            ReflowWorkspace();
        }

        /* ---------- 栏目未读红点：有变化亮红点，进入栏目即清除 ---------- */

        private string NewsPath() { return Path.Combine(appDir, "news.json"); }

        private void LoadNews()
        {
            try
            {
                if (!File.Exists(NewsPath())) return;
                Dictionary<string, string> d = SyncData.Serializer().Deserialize<Dictionary<string, string>>(File.ReadAllText(NewsPath(), Encoding.UTF8));
                if (d == null) return;
                foreach (KeyValuePair<string, string> kv in d)
                {
                    int k;
                    if (int.TryParse(kv.Key, out k)) newsSeen[k] = kv.Value;
                }
            }
            catch { }
        }

        private void SaveNews()
        {
            try
            {
                Dictionary<string, string> d = new Dictionary<string, string>();
                foreach (KeyValuePair<int, string> kv in newsSeen) d[kv.Key.ToString()] = kv.Value;
                SyncData.WriteAtomic(NewsPath(), SyncData.Serializer().Serialize(d));
            }
            catch { }
        }

        private void MarkNewsSeen(int idx)
        {
            if (navs != null && idx >= 0 && idx < navs.Length && navs[idx] != null) navs[idx].SetBadge(false);
            string sig;
            if (newsNow.TryGetValue(idx, out sig) && (!newsSeen.ContainsKey(idx) || newsSeen[idx] != sig))
            {
                newsSeen[idx] = sig;
                SaveNews();
            }
        }

        private void ApplyBadges()
        {
            if (navs == null) return;
            foreach (KeyValuePair<int, string> kv in newsNow)
            {
                int idx = kv.Key;
                if (idx < 0 || idx >= navs.Length || navs[idx] == null) continue;
                string seen;
                if (!newsSeen.TryGetValue(idx, out seen) || (idx == pageIndex && seen != kv.Value))
                {
                    // 第一次运行不亮，先把当前状态记为已读，避免一登录满屏红点。
                    newsSeen[idx] = kv.Value;
                    SaveNews();
                    navs[idx].SetBadge(false);
                    continue;
                }
                navs[idx].SetBadge(seen != kv.Value && idx != pageIndex);
            }
        }

        /// <summary>
        /// 拉一次远端状态，算出各栏目是否有新内容。活动日志已取消（用户 2026-11-05 要求），红点只看实际内容：
        /// 成员资料=成员目录，Quick Post=未读帖子与最新帖子，参考资料=默认库与公共资料库的文件，本地记录=本机文件，使用说明=help.md。
        /// </summary>
        private async void RefreshNews()
        {
            if (newsBusy || string.IsNullOrEmpty(sessionToken) || string.IsNullOrEmpty(sessionLogin)) return;
            newsBusy = true;
            SyncConfig c = GitHubSync.LoadConfig(appDir);
            string token = sessionToken, login = sessionLogin;
            Dictionary<int, string> sig = new Dictionary<int, string>();
            try
            {
                List<PostItem> posts = await Task.Run(() => Posts.ListHeaders(c.owner, c.repo, c.branch, token));
                List<string> read = await Task.Run(() => Posts.ReadIds(c.owner, c.repo, c.branch, token, login));
                int unread = 0;
                string newest = "-";
                foreach (PostItem p in posts) { if (!read.Contains(p.Id)) unread++; if (string.CompareOrdinal(p.Id, newest) > 0) newest = p.Id; }
                List<string> members = await Task.Run(() => GitHubSync.ListDir(c.owner, c.repo, "team", c.branch, token));
                members.Sort(StringComparer.OrdinalIgnoreCase);
                string helpSha = "-", libraries = "-";
                try
                {
                    Dictionary<string, string> help = await Task.Run(() => GitHubSync.ListFileShas(c.owner, c.repo, "help", c.branch, token));
                    if (help.ContainsKey("help.md")) helpSha = help["help.md"];
                }
                catch { }
                try
                {
                    Dictionary<string, string> def = await Task.Run(() => GitHubSync.ListFileShas(c.owner, c.repo, "default", c.branch, token));
                    Dictionary<string, string> pub = await Task.Run(() => GitHubSync.ListFileShas(c.owner, c.repo, PublicRemoteDir, c.branch, token));
                    libraries = ShaSignature(def) + "|" + ShaSignature(pub);
                }
                catch { }
                sig[0] = "team:" + string.Join(",", members.ToArray());
                sig[1] = "posts:" + unread + "|" + newest;
                sig[2] = "refs:" + libraries;
                sig[3] = "progress:" + await Task.Run(() => LocalFolderSignature());
                sig[5] = "help:" + helpSha;
            }
            catch { return; }
            finally { newsBusy = false; }
            if (!IsCurrentSession(token)) return;
            newsNow.Clear();
            foreach (KeyValuePair<int, string> kv in sig) newsNow[kv.Key] = kv.Value;
            ApplyBadges();
        }

        /// <summary>远端文件夹的“名称=sha”清单（排序后拼接），文件新增、删除或内容变化都会改变它。</summary>
        private static string ShaSignature(Dictionary<string, string> shas)
        {
            List<string> keys = new List<string>(shas.Keys);
            keys.Sort(StringComparer.OrdinalIgnoreCase);
            StringBuilder sb = new StringBuilder();
            foreach (string k in keys) sb.Append(k).Append('=').Append(shas[k]).Append(';');
            return sb.Length == 0 ? "-" : sb.ToString();
        }

        /// <summary>本地记录文件夹（Mat_Local / Reference）的文件数与最新修改时间，用于本地记录栏目的红点。</summary>
        private string LocalFolderSignature()
        {
            try
            {
                string folder = LoadProgressFolder();
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return "none";
                int n = 0;
                long ticks = 0;
                foreach (string dir in new string[] { folder, AppPaths.ReferenceDir(appDir) })
                {
                    if (!Directory.Exists(dir)) continue;
                    foreach (string f in WorkingFiles.Files(dir, false))
                    {
                        n++;
                        try { long t = File.GetLastWriteTimeUtc(f).Ticks; if (t > ticks) ticks = t; } catch { }
                    }
                }
                return n + ":" + ticks;
            }
            catch { return "err"; }
        }

        private void StartNewsTimer()
        {
            if (newsTimer == null)
            {
                newsTimer = new Timer();
                newsTimer.Interval = 90000;
                newsTimer.Tick += delegate { RefreshNews(); };
            }
            newsTimer.Start();
        }

        private void StopNewsTimer()
        {
            if (newsTimer != null) newsTimer.Stop();
            if (navs != null) foreach (SideButton b in navs) if (b != null) b.SetBadge(false);
        }

        private void RefreshList()
        {
            RefreshList(false);
        }

        private void RefreshList(bool keepQuery)
        {
            if (lstEntries == null) return;
            if (saveTimer != null && saveTimer.Enabled) { saveTimer.Stop(); SaveCurrent(); }
            loading = true;
            string q = (txtSearch.Text == "搜索标题或内容") ? "" : txtSearch.Text.Trim().ToLower();
            string selId = current == null ? null : current.Id;
            lstEntries.BeginUpdate();
            lstEntries.Items.Clear();
            foreach (Entry e in store.Entries)
            {
                string hay = ((e.Title == null ? "" : e.Title) + " " + (e.Content == null ? "" : e.Content)).ToLower();
                if (q.Length == 0 || hay.IndexOf(q) >= 0)
                {
                    lstEntries.Items.Add(e);
                }
            }
            lstEntries.EndUpdate();
            if (lblCount != null) lblCount.Text = store.Entries.Count + " 条记录";
            int sel = -1;
            if (selId != null)
            {
                for (int i = 0; i < lstEntries.Items.Count; i++)
                {
                    Entry e = lstEntries.Items[i] as Entry;
                    if (e != null && e.Id == selId) { sel = i; break; }
                }
            }
            if (sel < 0 && lstEntries.Items.Count > 0) sel = 0;
            lstEntries.SelectedIndex = sel;
            loading = false;
            if (sel >= 0) LoadEntry(lstEntries.Items[sel] as Entry);
            else { current = null; loading = true; txtTitle.Clear(); txtContent.Clear(); loading = false; }
        }

        private void LstEntries_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            Entry en = lstEntries.Items[e.Index] as Entry;
            if (en == null) return;
            bool sel = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            Rectangle r = new Rectangle(0, e.Bounds.Top, lstEntries.ClientSize.Width, e.Bounds.Height);
            int pad = Ui.S(18);
            using (SolidBrush bg = new SolidBrush(sel ? Theme.AccentSoft : Color.FromArgb(250, 251, 253)))
            {
                e.Graphics.FillRectangle(bg, r);
            }
            if (sel)
            {
                using (SolidBrush bar = new SolidBrush(Theme.Accent))
                {
                    e.Graphics.FillRectangle(bar, new Rectangle(0, r.Top, Ui.S(4), r.Height));
                }
            }
            string title = en.Title == null ? "（未命名）" : en.Title;
            if (title.Length > 22) title = title.Substring(0, 22) + "…";
            using (Font f1 = Theme.FB(10.3f))
            using (SolidBrush b1 = new SolidBrush(Theme.Navy))
            {
                e.Graphics.DrawString(title, f1, b1, new RectangleF(pad, r.Top + Ui.S(11), r.Width - Ui.S(30), Ui.S(24)));
            }
            string meta = (en.Date == null ? "" : en.Date) + "  ·  " + (en.Category == null ? "" : en.Category) +
                          "  ·  " + en.Progress + "%  ·  " + (en.Status == null ? "" : en.Status);
            using (Font f2 = Theme.F(8.3f))
            using (SolidBrush b2 = new SolidBrush(Theme.TextFaint))
            {
                e.Graphics.DrawString(meta, f2, b2, new RectangleF(pad, r.Top + Ui.S(37), r.Width - Ui.S(30), Ui.S(20)));
            }
            using (Pen p = new Pen(Color.FromArgb(238, 241, 247)))
            {
                e.Graphics.DrawLine(p, Ui.S(16), r.Bottom - 1, r.Width - Ui.S(16), r.Bottom - 1);
            }
        }

        private void UpdateSelectedTitle()
        {
            if (loading || current == null) return;
            lstEntries.Invalidate();
        }

        private void LoadEntry(Entry e)
        {
            if (e == null) return;
            loading = true;
            current = e;
            txtTitle.Text = e.Title == null ? "" : e.Title;
            txtContent.Text = e.Content == null ? "" : e.Content;
            try { dtDate.Value = DateTime.Parse(e.Date); } catch { dtDate.Value = DateTime.Now; }
            cbCat.SelectedItem = e.Category;
            if (cbCat.SelectedIndex < 0) cbCat.SelectedIndex = 0;
            cbStatus.SelectedItem = e.Status;
            if (cbStatus.SelectedIndex < 0) cbStatus.SelectedIndex = 0;
            tbProg.Value = Math.Max(0, Math.Min(100, e.Progress));
            lblProgress.Text = tbProg.Value + "%";
            lblSaved.Text = "上次保存：" + (e.Updated == null ? "—" : e.Updated);
            loading = false;
        }

        private void NewEntry()
        {
            SaveCurrent();
            txtSearch.Text = "搜索标题或内容"; txtSearch.ForeColor = Theme.TextFaint;
            Entry e = new Entry();
            e.Id = Guid.NewGuid().ToString("N");
            e.Title = "新记录";
            e.Date = DateTime.Now.ToString("yyyy-MM-dd");
            e.Category = "";
            e.Status = "进行中";
            e.Progress = 0;
            e.Updated = SyncData.Now();
            e.Content = "";
            store.Entries.Insert(0, e);
            Persist();
            current = e;
            RefreshList();
            if (lstEntries.Items.Count > 0) lstEntries.SelectedIndex = 0;
            txtTitle.Focus();
            txtTitle.SelectAll();
        }

        private void DeleteCurrent()
        {
            if (current == null) return;
            if (Msg.Show("确定删除这条记录吗？该操作不可撤销。", "删除记录", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            saveTimer.Stop();
            store.DeletedEntries.Add(new DeletedCategory { Id = current.Id, At = SyncData.Now() });
            store.Entries.Remove(current);
            current = null;
            Persist();
            RefreshList();
        }

        private void ScheduleSave()
        {
            if (loading) return;
            saveTimer.Stop();
            saveTimer.Start();
        }

        private void SaveCurrent()
        {
            if (loading || current == null) return;
            string title = txtTitle.Text.Trim().Length == 0 ? "（未命名）" : txtTitle.Text.Trim();
            string content = txtContent.Text;
            string date = dtDate.Value.ToString("yyyy-MM-dd");
            string category = cbCat.SelectedItem == null ? "" : cbCat.SelectedItem.ToString();
            string status = cbStatus.SelectedItem == null ? "进行中" : cbStatus.SelectedItem.ToString();
            int progress = tbProg.Value;
            if (current.Title == title && current.Content == content && current.Date == date &&
                current.Category == category && current.Status == status && current.Progress == progress) return;
            current.Title = title;
            current.Content = content;
            current.Date = date;
            current.Category = category;
            current.Status = status;
            current.Progress = progress;
            current.Updated = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ");
            Persist();
            if (lblSaved != null) lblSaved.Text = "已保存 " + DateTime.Now.ToString("HH:mm:ss");
            lstEntries.Invalidate();
        }

        /// <summary>旧版卡片式参考资料页的数据整理（2026-11-05 起页面改为文件夹列表，此方法不再被调用）。</summary>
        private void SyncRefsFromFolders()
        {
            try
            {
                string ws = AppPaths.PersonalProgress(appDir);
                string def = AppPaths.DefaultReferences(appDir);
                List<RefItem> keep = new List<RefItem>();
                foreach (RefItem r in store.Refs)
                {
                    if (r == null) continue;
                    string p = r.Path;
                    if (!string.IsNullOrEmpty(p) && (SyncData.IsWithin(p, ws) || SyncData.IsWithin(p, def))) continue;
                    keep.Add(r);
                }
                store.Refs = keep;
                AddRefFolder(def, "团队默认资料库 / Default Library");
                AddRefFolder(AppPaths.ReferenceDir(appDir), "我的参考资料 / My References");
                string pub = AppPaths.PublicTemp(appDir);
                if (Directory.Exists(pub))
                    foreach (string d in Directory.GetDirectories(pub))
                        AddRefFolder(d, "成员 / Member: " + Path.GetFileName(d));
            }
            catch { }
        }

        private void AddRefFolder(string dir, string title)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            foreach (RefItem r in store.Refs)
                if (string.Equals(r.Path, dir, StringComparison.OrdinalIgnoreCase)) return;
            store.Refs.Add(new RefItem { Title = title, Path = dir, Kind = "dir" });
        }

        private string Resolve(RefItem r)
        {
            if (r.Path != null && (File.Exists(r.Path) || Directory.Exists(r.Path))) return r.Path;
            if (!string.IsNullOrEmpty(r.RelPath))
            {
                string p = Path.Combine(projectRoot, r.RelPath);
                if (File.Exists(p) || Directory.Exists(p)) return p;
            }
            return r.Path;
        }

        private void OpenRef(RefItem r)
        {
            string p = Resolve(r);
            if (p == null || (!File.Exists(p) && !Directory.Exists(p)))
            {
                Msg.Show("找不到该文件：\r\n" + r.Path + "\r\n\r\n它可能已被移动或删除。可以移除这张卡片后重新添加。", "文件不存在", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            OpenPath(p);
        }

        private void OpenPath(string p)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = p, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Msg.Show("无法打开：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void LocateRef(RefItem r)
        {
            string p = Resolve(r);
            try
            {
                if (Directory.Exists(p))
                {
                    Process.Start("explorer.exe", "\"" + p + "\"");
                }
                else if (File.Exists(p))
                {
                    Process.Start("explorer.exe", "/select,\"" + p + "\"");
                }
                else
                {
                    Msg.Show("找不到该文件。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch { }
        }

        private void RemoveRef(RefItem r)
        {
            if (r.Kind == "default" || r.Personal)
            {
                Msg.Show("参考资料为只读；个人资料请在“进度同步”页重新上传。", "参考资料");
                return;
            }
            string p = Resolve(r);
            if (Msg.Show("删除“" + r.Title + "”？\r\n这会将该文件或文件夹移入回收站。", "删除", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            if (!string.IsNullOrEmpty(p) && (SyncData.IsWithin(projectRoot, p) || SyncData.IsWithin(appDir, p)))
            {
                Msg.Show("不能删除工作文件夹本身。", "提示");
                return;
            }
            try
            {
                if (File.Exists(p)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(p, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                else if (Directory.Exists(p))
                {
                    if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) throw new IOException("Cannot delete a linked folder.");
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(p, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                }
            }
            catch (Exception ex)
            {
                Msg.Show("删除失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            store.Refs.Remove(r);
            Persist();
            RebuildRefs();
        }

        private void AddFileRef()
        {
            OpenFileDialog dlg = new OpenFileDialog();
            dlg.Multiselect = true;
            dlg.Title = "选择要加入资料库的文件";
            dlg.Filter = "常用资料|*.pdf;*.docx;*.doc;*.pptx;*.xlsx;*.txt;*.md|所有文件|*.*";
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            foreach (string f in dlg.FileNames)
            {
                string ext = Path.GetExtension(f).ToLower();
                string kind = "file";
                if (ext == ".pdf") kind = "pdf";
                else if (ext == ".docx" || ext == ".doc") kind = "docx";
                string rel = "";
                try
                {
                    if (SyncData.IsWithin(f, projectRoot))
                    {
                        rel = f.Substring(projectRoot.Length).TrimStart('\\');
                    }
                }
                catch { }
                store.Refs.Add(new RefItem { Title = Path.GetFileNameWithoutExtension(f), Path = f, RelPath = rel, Kind = kind });
            }
            Persist();
            RebuildRefs();
        }

        private void AddFolderRef()
        {
            FolderBrowserDialog dlg = new FolderBrowserDialog();
            dlg.Description = "选择要加入资料库的文件夹";
            if (!string.IsNullOrEmpty(projectRoot)) dlg.SelectedPath = projectRoot;
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            string f = dlg.SelectedPath;
            string rel = "";
            try
            {
                if (SyncData.IsWithin(f, projectRoot)) rel = f.Substring(projectRoot.Length).TrimStart('\\');
            }
            catch { }
            store.Refs.Add(new RefItem { Title = new DirectoryInfo(f).Name, Path = f, RelPath = rel, Kind = "folder" });
            Persist();
            RebuildRefs();
        }

        private void RefreshOverview()
        {
            if (p3 == null) return;
            p3.SuspendLayout();
            p3.Controls.Clear();

            int total = store.Entries.Count;
            int sum = 0;
            foreach (Entry e in store.Entries) sum += e.Progress;
            int avg = total == 0 ? 0 : sum / total;

            AddStatCard(p3, 0, "记录总数", total.ToString(), "条", Theme.Accent);
            AddStatCard(p3, 1, "平均进度", avg.ToString(), "%", Theme.Warm);
            AddStatCard(p3, 2, "资料条目", store.Refs.Count.ToString(), "项", Color.FromArgb(46, 130, 110));

            Label lc = new Label();
            lc.Text = "研究类别分布";
            lc.Font = Theme.FB(11f);
            lc.ForeColor = Theme.Navy;
            lc.SetBounds(Ui.S(4), Ui.S(124), Ui.S(300), Ui.S(24));
            p3.Controls.Add(lc);

            string[] cats = new string[] { "文献阅读", "实验设计", "数据分析", "写作/汇报", "组会/讨论", "其他" };
            int y = Ui.S(160);
            foreach (string c in cats)
            {
                int n = 0;
                foreach (Entry e in store.Entries) if (e.Category == c) n++;
                int w = total == 0 ? 0 : (int)(240.0 * n / total);
                Label ln = new Label();
                ln.Text = c;
                ln.Font = Theme.F(9f);
                ln.ForeColor = Theme.TextMain;
                ln.SetBounds(Ui.S(4), y, Ui.S(96), Ui.S(20));
                p3.Controls.Add(ln);
                Panel track = new Panel();
                track.SetBounds(Ui.S(104), y + Ui.S(6), Ui.S(240), Ui.S(9));
                track.BackColor = Color.FromArgb(237, 241, 248);
                p3.Controls.Add(track);
                Panel fill = new Panel();
                fill.SetBounds(0, 0, w, Ui.S(9));
                fill.BackColor = Theme.Accent;
                track.Controls.Add(fill);
                Label lv = new Label();
                lv.Text = n.ToString();
                lv.Font = Theme.F(8.8f);
                lv.ForeColor = Theme.TextMuted;
                lv.SetBounds(Ui.S(352), y, Ui.S(40), Ui.S(20));
                p3.Controls.Add(lv);
                y += Ui.S(36);
            }

            Label lr = new Label();
            lr.Text = "最近更新";
            lr.Font = Theme.FB(11f);
            lr.ForeColor = Theme.Navy;
            lr.SetBounds(Ui.S(440), Ui.S(124), Ui.S(300), Ui.S(24));
            p3.Controls.Add(lr);

            List<Entry> sorted = new List<Entry>(store.Entries);
            sorted.Sort(delegate(Entry a, Entry b) { return string.Compare(b.Updated, a.Updated); });
            int yy = Ui.S(160);
            int shown = 0;
            foreach (Entry e in sorted)
            {
                if (shown >= 6) break;
                Label lt = new Label();
                string t = e.Title;
                if (t.Length > 26) t = t.Substring(0, 26) + "…";
                lt.Text = t;
                lt.Font = Theme.F(9.2f);
                lt.ForeColor = Theme.TextMain;
                lt.AutoEllipsis = true;
                lt.SetBounds(Ui.S(440), yy, Ui.S(330), Ui.S(20));
                p3.Controls.Add(lt);
                Label ld = new Label();
                ld.Text = (e.Updated == null ? "" : e.Updated) + "  ·  " + e.Progress + "%";
                ld.Font = Theme.F(7.8f);
                ld.ForeColor = Theme.TextFaint;
                ld.SetBounds(Ui.S(440), yy + Ui.S(20), Ui.S(330), Ui.S(16));
                p3.Controls.Add(ld);
                yy += Ui.S(50);
                shown++;
            }
            if (shown == 0)
            {
                Label le = new Label();
                le.Text = "还没有记录。切换到“研究日志”开始第一条。";
                le.Font = Theme.F(9f);
                le.ForeColor = Theme.TextFaint;
                le.SetBounds(Ui.S(440), Ui.S(160), Ui.S(380), Ui.S(20));
                p3.Controls.Add(le);
            }
            p3.ResumeLayout();
        }

        private void AddStatCard(Panel host, int idx, string caption, string value, string unit, Color accent)
        {
            Panel card = new Panel();
            card.SetBounds(Ui.S(4) + idx * Ui.S(292), Ui.S(8), Ui.S(276), Ui.S(96));
            card.BackColor = Color.FromArgb(250, 251, 253);
            string val = value;
            string unitText = unit;
            string cap = caption;
            card.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.CardBorder)) e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
                using (SolidBrush b = new SolidBrush(accent)) e.Graphics.FillRectangle(b, 0, 0, 4, card.Height);
                using (Font fv = new Font("Times New Roman", 26f, FontStyle.Bold))
                using (Font fu = Theme.F(9f))
                using (Font fc = Theme.F(8.8f))
                using (SolidBrush bv = new SolidBrush(accent))
                using (SolidBrush bu = new SolidBrush(Theme.TextMuted))
                {
                    e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                    e.Graphics.DrawString(val, fv, bv, new PointF(Ui.S(18), Ui.S(8)));
                    float w = e.Graphics.MeasureString(val, fv).Width;
                    e.Graphics.DrawString(unitText, fu, bu, new PointF(Ui.S(22) + w, Ui.S(34)));
                    e.Graphics.DrawString(cap, fc, bu, new PointF(Ui.S(20), Ui.S(64)));
                }
            };
            host.Controls.Add(card);
        }

        private bool uiReady = false;

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Reflow in device pixels. Scaling the already fitted window twice
            // made the minimum size larger than many high-DPI displays.
            uiReady = true;
            LayoutHeader();
            LayoutActivePage();
            if (layoutLog != null) layoutLog();
            LayoutRefsPage();
            RebuildCategories();
            RefreshOverview2();
        }

        protected override void WndProc(ref Message m)
        {
            bool dpiChanged = m.Msg == 0x02E0;
            if (dpiChanged) Ui.Scale = Math.Max(1f, (m.WParam.ToInt64() & 0xffff) / 96f);
            base.WndProc(ref m);
            if (dpiChanged && uiReady)
            {
                Rectangle work = Screen.FromControl(this).WorkingArea;
                Size min = SizeFromClientSize(new Size(Ui.S(760), Ui.S(490)));
                MinimumSize = new Size(Math.Min(min.Width, work.Width), Math.Min(min.Height, work.Height));
                ReflowWorkspace();
                if (layoutLog != null) layoutLog();
                if (pageIndex == 2) refsFolders.Invalidate();
                Invalidate(true);
            }
        }

        public void SetPagePublic(int idx) { SetPage(idx, false); }

        public void SetSizePublic(int w, int h) { this.ClientSize = new Size(w, h); }

        public void DumpLayout(string path)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("client=" + ClientSize.Width + "x" + ClientSize.Height);
            if (flow != null)
            {
                sb.AppendLine("flow.client=" + flow.ClientSize.Width + "x" + flow.ClientSize.Height);
                sb.AppendLine("flow.display=" + flow.DisplayRectangle.Width + "x" + flow.DisplayRectangle.Height);
                sb.AppendLine("scroll.min=" + flow.VerticalScroll.Minimum + " max=" + flow.VerticalScroll.Maximum +
                              " large=" + flow.VerticalScroll.LargeChange + " value=" + flow.VerticalScroll.Value +
                              " visible=" + flow.VerticalScroll.Visible);
                sb.AppendLine("autoscrollpos=" + flow.AutoScrollPosition.X + "," + flow.AutoScrollPosition.Y);
                sb.AppendLine("cards=" + flow.Controls.Count);
                foreach (Control c in flow.Controls)
                {
                    sb.AppendLine("  card " + c.Bounds.X + "," + c.Bounds.Y + " " + c.Width + "x" + c.Height);
                }
            }
            if (pages != null && pages.Length > 1)
            {
                sb.AppendLine("page1=" + pages[1].Bounds);
                foreach (Control c in pages[1].Controls)
                {
                    sb.AppendLine("  P1 " + c.GetType().Name + " " + c.Bounds + " vis=" + c.Visible);
                    foreach (Control d in c.Controls)
                    {
                        sb.AppendLine("    " + d.GetType().Name + " '" + d.Text + "' " + d.Bounds + " vis=" + d.Visible);
                    }
                }
            }
            if (pages != null && pages.Length > 0)
            {
                sb.AppendLine("page0=" + pages[0].Bounds);
                foreach (Control c in pages[0].Controls)
                {
                    sb.AppendLine("  P0 " + c.GetType().Name + " " + c.Bounds);
                    if (c is Panel)
                    {
                        foreach (Control d in c.Controls)
                        {
                            sb.AppendLine("    " + d.GetType().Name + " '" + d.Text + "' " + d.Bounds);
                        }
                    }
                }
            }
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }

        public void CaptureTo(string path)
        {
            Bitmap bmp = new Bitmap(this.Width, this.Height);
            this.DrawToBitmap(bmp, new Rectangle(0, 0, this.Width, this.Height));
            bmp.Save(path, ImageFormat.Png);
            bmp.Dispose();
        }
    }

    static class Program
    {
        internal static bool LocalOnly;

        [STAThread]
        static void Main(string[] args)
        {
            LocalOnly = Array.Exists(args, a => string.Equals(a, "--local-only", StringComparison.OrdinalIgnoreCase));
            Ui.EnableHighDpi();
            Application.EnableVisualStyles();
            bool firstInstance;
            string instanceName = @"Local\SRLogbook_ResearchProgressRecorder";
#if SRPREC_OFFLINE_TEST
            instanceName += "_test_" + Process.GetCurrentProcess().Id;
#endif
            using (System.Threading.Mutex instance = new System.Threading.Mutex(true, instanceName, out firstInstance))
            {
                if (!firstInstance)
                {
                    Msg.Show("SRPRecorder2027 已经打开。请切换到现有窗口，避免同时修改研究数据。", "SRPRecorder2027", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
            Application.SetCompatibleTextRenderingDefault(false);
            // 0.2.0 的一次性迁移：清理更早版本留下的软件数据；后续更新保留用户状态。
            try { CleanUpgrade.Run(AppDomain.CurrentDomain.BaseDirectory); } catch { }
            // 0.2.13 及更早的更新脚本会把 src、卸载工具 复制成 src\src 等嵌套副本；新版启动时清掉这些纯程序文件副本。
            try { Updater.RemoveNestedProgramCopies(AppDomain.CurrentDomain.BaseDirectory); } catch { }
            // Public_Temp 只放本次运行临时下载的他人内容：启动时先清空。
            try { AppPaths.ClearPublicTemp(AppDomain.CurrentDomain.BaseDirectory); } catch { }
            try { AppPaths.MigrateLegacyReferences(AppDomain.CurrentDomain.BaseDirectory); } catch { }
            MainForm f;
            try
            {
                f = new MainForm();
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "startup_error.txt"), ex.ToString()); } catch { }
                return;
            }
            if (MainForm.StartupCancelled) return;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--page") f.SetPagePublic(int.Parse(args[i + 1]));
            }
            if (args.Length >= 2 && args[0] == "--dump")
            {
                f.SetPagePublic(1);
                f.Shown += delegate
                {
                    Timer td = new Timer();
                    td.Interval = 1200;
                    td.Tick += delegate
                    {
                        td.Stop();
                        try { f.DumpLayout(args[1]); } catch (Exception ex) { File.WriteAllText(args[1] + ".err.txt", ex.ToString()); }
                        f.Close();
                    };
                    td.Start();
                };
            }
            if (args.Length >= 3 && args[0] == "--shot")
            {
                int page = int.Parse(args[1]);
                string outPath = args[2];
                if (args.Length >= 5) f.SetSizePublic(int.Parse(args[3]), int.Parse(args[4]));
                f.SetPagePublic(page);
                f.Shown += delegate
                {
                    Timer t = new Timer();
                    t.Interval = 1400;
                    t.Tick += delegate
                    {
                        t.Stop();
                        try { f.CaptureTo(outPath); } catch (Exception ex) { File.WriteAllText(outPath + ".err.txt", ex.ToString()); }
                        f.Close();
                    };
                    t.Start();
                };
            }
            Application.Run(f);
            }
        }
    }
}
