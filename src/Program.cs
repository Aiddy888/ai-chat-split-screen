// AI多視窗對話分屏器 v1.0.0
// 極簡原則：只做「每隻蛋一個隔離 WebView2 profile + 一窗分屏」。
// 明確不做：代理/VPN、MCP/API、自動核准、讀 cookie、存密碼。
// 腳本用途只有兩個：(1) 使用者擷取帳號頭像時，找出畫面上可能是頭像的方框
// （見 AvatarPicker.cs），頭像由截圖裁切；(2) Muse 用量長條（見 UsageBar.cs，
// 上方控制列「設定」選單總開關，預設開）：開啟程式時在背景開 Muse 用量頁，
// 只抓百分比數字（腳本只回傳數字與關鍵字旗標，不回傳頁面文字、不讀對話）。
// 兩者都不送出任何資料。
//           遙測、自動更新、開機自啟、雲端同步。
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AISplitShell;

internal static class Program
{
    internal const string AppVersion = "1.0.0";

    [STAThread]
    private static void Main()
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        L.SetLanguage("auto");
        Application.ThreadException += (_, e) =>
            MessageBox.Show(L.Format("error.unexpected", e.Exception.Message),
                L.Get("app.title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        Application.Run(new MainForm());
    }
}

internal sealed class MainForm : Form
{
    private readonly string _baseDir = AppContext.BaseDirectory;
    private readonly string _settingsPath;
    private readonly AppSettings _settings;
    private readonly Panel _container = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(45, 45, 48) };
    private readonly List<EggPane> _panes = new();
    private ComboBox _layoutBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private readonly ToolStrip _toolbar = new() { GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(6, 3, 6, 3) };
    private bool _buildingToolbar;
    private readonly Panel _splitter = new()
    {
        Width = 8,
        BackColor = Color.FromArgb(90, 90, 96),
        Cursor = Cursors.SizeWE,
    };
    private readonly Panel _rail = new() { BackColor = Color.FromArgb(35, 32, 40), Visible = false };
    // 左欄中段的帳號卡清單：帳號超過一屏（約 7 個以上）時靠這個卷軸捲動，
    // 標題、「新增 AI」與版權列固定不動，隨時點得到。
    private readonly Panel _railScroll = new()
    {
        BackColor = Color.FromArgb(35, 32, 40),
        AutoScroll = true,
    };
    private Label? _railTitle;
    private Label? _railFooter;
    private RailCard? _railAddCard;
    private int _railContentHeight;
    private bool _draggingSplitter;
    private bool _runtimeMissing;

    public MainForm()
    {
        _settingsPath = Path.Combine(_baseDir, "settings.json");
        string legacy = Path.Combine(_baseDir, "eggs.json");
        if (!File.Exists(_settingsPath) && File.Exists(legacy))
        {
            try { File.Copy(legacy, _settingsPath); } catch { }
        }
        // 先用系統語言，讓第一次啟動的預設帳號名跟著系統；讀完設定再套用使用者選的語言。
        L.SetLanguage("auto");
        _settings = SettingsStore.Load(_settingsPath, out string? loadError);
        L.SetLanguage(_settings.Language);

        Text = L.Get("app.title");
        Font = new Font("Microsoft JhengHei UI", 9.5f);
        MinimumSize = new Size(720, 480);
        Icon = EggIcon.Create();
        RestoreWindowBounds();

        BuildToolbarItems();
        Controls.Add(_container);
        Controls.Add(_toolbar);
        _container.Resize += (_, _) => ArrangePanes();
        _container.Controls.Add(_rail);
        _container.Controls.Add(_splitter);
        BuildRailChrome();
        _splitter.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            _draggingSplitter = true;
            _splitter.Capture = true;
            _splitter.BackColor = Color.FromArgb(242, 153, 74);
        };
        _splitter.MouseMove += (_, e) =>
        {
            if (!_draggingSplitter || _container.ClientSize.Width <= 0) return;
            int x = _splitter.Left + e.X;
            if (_settings.Layout == "sidebar")
                _settings.SidebarWidth = Math.Clamp(x, 200, 420);
            else
                _settings.SplitRatio = Math.Clamp(
                    (double)x / _container.ClientSize.Width, 0.15, 0.85);
            ArrangePanes();
        };
        _splitter.MouseUp += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || !_draggingSplitter) return;
            _draggingSplitter = false;
            _splitter.Capture = false;
            _splitter.BackColor = Color.FromArgb(90, 90, 96);
            SaveSettings();
            _rail.Refresh();
        };
        _splitter.DoubleClick += (_, _) =>
        {
            if (_settings.Layout == "sidebar") _settings.SidebarWidth = 250;
            else _settings.SplitRatio = 0.5;
            ArrangePanes();
            SaveSettings();
        };

        // 先檢查 WebView2 Runtime 在不在；不在就友善提示，不崩潰。
        try
        {
            string version = CoreWebView2Environment.GetAvailableBrowserVersionString();
            if (string.IsNullOrEmpty(version)) _runtimeMissing = true;
        }
        catch
        {
            _runtimeMissing = true;
        }

        foreach (var egg in _settings.Eggs)
            AddPane(egg, save: false);

        Shown += (_, _) =>
        {
            if (loadError != null)
                MessageBox.Show(
                    L.Format("settings.loadFailed", loadError),
                    L.Get("app.title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            if (_runtimeMissing)
            {
                var result = MessageBox.Show(
                    L.Get("runtime.missing.body"),
                    L.Get("runtime.missing.title"), MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (result == DialogResult.Yes)
                    OpenExternal("https://developer.microsoft.com/microsoft-edge/webview2/");
            }
        };
    }

    /// <summary>（重）建工具列項目；切換語言時整排重建，文字即時生效。</summary>
    private void BuildToolbarItems()
    {
        _buildingToolbar = true;
        var oldItems = new List<ToolStripItem>();
        foreach (ToolStripItem item in _toolbar.Items) oldItems.Add(item);
        _toolbar.Items.Clear();
        foreach (var item in oldItems) item.Dispose();

        _toolbar.Items.Add(new ToolStripLabel(L.Get("app.title")) { Font = new Font(Font, FontStyle.Bold) });
        _toolbar.Items.Add(new ToolStripSeparator());
        _toolbar.Items.Add(new ToolStripLabel(L.Get("toolbar.layout")));
        _layoutBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
        _layoutBox.Items.AddRange(new object[]
        {
            L.Get("layout.auto"), L.Get("layout.columns"), L.Get("layout.rows"),
            L.Get("layout.grid"), L.Get("layout.sidebar"),
        });
        _layoutBox.SelectedIndex = _settings.Layout switch
        {
            "columns" => 1,
            "rows" => 2,
            "grid" => 3,
            "sidebar" => 4,
            _ => 0,
        };
        _layoutBox.SelectedIndexChanged += (_, _) =>
        {
            if (_buildingToolbar) return;
            _settings.Layout = _layoutBox.SelectedIndex switch
            {
                1 => "columns",
                2 => "rows",
                3 => "grid",
                4 => "sidebar",
                _ => "auto",
            };
            SaveSettings();
            ArrangePanes();
        };
        _toolbar.Items.Add(new ToolStripControlHost(_layoutBox));

        // 版型旁邊的設定選單：各家用量長條獨立開關，一家一個。
        var settingsMenu = new ToolStripDropDownButton(L.Get("toolbar.settings"));
        foreach (var provider in UsageProviders.All)
        {
            var item = new ToolStripMenuItem(
                $"{provider.Name} {L.Get("menu.usageWatch")}")
            {
                Checked = _settings.IsUsageEnabled(provider.Name),
            };
            string providerName = provider.Name;
            item.Click += (_, _) =>
            {
                bool on = !_settings.IsUsageEnabled(providerName);
                _settings.SetUsageEnabled(providerName, on);
                item.Checked = on;
                SaveSettings();
                RebuildRail();
                if (on)
                    foreach (var p in _panes) p.CheckUsageNow();
            };
            settingsMenu.DropDownItems.Add(item);
        }
        settingsMenu.DropDownItems.Add(new ToolStripSeparator());
        var cleanCache = new ToolStripMenuItem(L.Get("menu.cleanCache"));
        cleanCache.Click += (_, _) => CleanCache();
        settingsMenu.DropDownItems.Add(cleanCache);
        _toolbar.Items.Add(settingsMenu);

        var refreshAll = new ToolStripButton(L.Get("toolbar.refreshAll"));
        refreshAll.Click += (_, _) => { foreach (var p in _panes) p.Reload(); };
        _toolbar.Items.Add(refreshAll);

        var language = new ToolStripDropDownButton(L.Get("toolbar.language"));
        foreach (var (value, label) in new[]
        {
            ("auto", L.Get("language.auto")),
            ("zh-TW", "繁體中文"),
            ("en", "English"),
            ("ja", "日本語"),
        })
        {
            var item = new ToolStripMenuItem(label)
            {
                Checked = _settings.Language == value,
                CheckOnClick = false,
            };
            string chosen = value;
            // 延後套用：不要在選單項目自己的 Click 裡重建工具列把它 Dispose 掉。
            item.Click += (_, _) => BeginInvoke(() => ApplyLanguage(chosen));
            language.DropDownItems.Add(item);
        }
        _toolbar.Items.Add(language);

        var help = new ToolStripButton(L.Get("toolbar.help"));
        help.Click += (_, _) => ShowAbout();
        var about = new ToolStripButton(L.Get("toolbar.about"));
        about.Click += (_, _) => ShowCopyright();
        _toolbar.Items.Add(help);
        _toolbar.Items.Add(about);
        _buildingToolbar = false;
    }

    /// <summary>切換介面語言並即時重建工具列、左欄與各格工作列，不用重開程式。</summary>
    private void ApplyLanguage(string value)
    {
        _settings.Language = value;
        L.SetLanguage(value);
        SaveSettings();
        Text = L.Get("app.title");
        BuildToolbarItems();
        RefreshRailChromeText();
        RebuildRail();
        foreach (var pane in _panes) pane.RefreshLanguage();
        ArrangePanes();
    }

    private void RefreshRailChromeText()
    {
        if (_railTitle != null) _railTitle.Text = L.Get("rail.title");
        if (_railAddCard != null) _railAddCard.DisplayName = L.Get("rail.add");
        if (_railFooter != null)
            _railFooter.Text = L.Format("rail.footer", L.Get("app.title"), Program.AppVersion);
    }

    private void RestoreWindowBounds()
    {
        Width = Math.Clamp(_settings.WindowWidth, 720, 7680);
        Height = Math.Clamp(_settings.WindowHeight, 480, 4320);
        if (_settings.WindowX.HasValue && _settings.WindowY.HasValue)
        {
            var rect = new Rectangle(_settings.WindowX.Value, _settings.WindowY.Value, Width, Height);
            bool visible = false;
            foreach (var screen in Screen.AllScreens)
                if (screen.WorkingArea.IntersectsWith(rect)) visible = true;
            if (visible)
            {
                StartPosition = FormStartPosition.Manual;
                Location = rect.Location;
            }
        }
        if (_settings.Maximized) WindowState = FormWindowState.Maximized;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (WindowState == FormWindowState.Normal)
        {
            _settings.WindowX = Location.X;
            _settings.WindowY = Location.Y;
            _settings.WindowWidth = Width;
            _settings.WindowHeight = Height;
            _settings.Maximized = false;
        }
        else if (WindowState == FormWindowState.Maximized)
        {
            _settings.Maximized = true;
            var b = RestoreBounds;
            _settings.WindowX = b.X;
            _settings.WindowY = b.Y;
            _settings.WindowWidth = b.Width;
            _settings.WindowHeight = b.Height;
        }
        SaveSettings();
        base.OnFormClosing(e);
    }

    // 清理各帳號 WebView2 快取（只清 Cache 類資料夾，不碰登入與網站資料）。
    private void CleanCache(string? accountId = null)
    {
        if (MessageBox.Show(this, L.Get("cache.confirm"), L.Get("menu.cleanCache"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        string[] cacheDirs =
        {
            "Cache", "Code Cache", "GPUCache",
            Path.Combine("Service Worker", "CacheStorage"),
            Path.Combine("Service Worker", "ScriptCache"),
        };
        long freed = 0;
        string dataRoot = Path.Combine(_baseDir, "data");
        if (Directory.Exists(dataRoot))
            foreach (string account in Directory.GetDirectories(dataRoot)
                         .Where(d => accountId == null ||
                                     Path.GetFileName(d) == accountId))
            {
                string profile = Path.Combine(account, "EBWebView", "Default");
                foreach (string rel in cacheDirs)
                    freed += DeleteDirContents(Path.Combine(profile, rel));
                freed += DeleteDirContents(Path.Combine(account, "EBWebView", "GrShaderCache"));
                freed += DeleteDirContents(Path.Combine(account, "EBWebView", "ShaderCache"));
            }
        MessageBox.Show(this,
            string.Format(L.Get("cache.done"), freed / 1024.0 / 1024.0),
            L.Get("menu.cleanCache"), MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static long DeleteDirContents(string dir)
    {
        if (!Directory.Exists(dir)) return 0;
        long freed = 0;
        foreach (string file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
        {
            try
            {
                long len = new FileInfo(file).Length;
                File.Delete(file);
                freed += len;
            }
            catch { /* 使用中的檔案跳過 */ }
        }
        return freed;
    }

    private void SaveSettings()
    {
        try { SettingsStore.Save(_settingsPath, _settings); }
        catch (Exception ex)
        {
            MessageBox.Show(L.Format("settings.saveFailed", ex.Message),
                L.Get("app.title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void AddEgg()
    {
        var preset = PresetDialog.Show(this);
        if (preset == null) return;
        string name = preset.Value.Name;
        string url = preset.Value.Url;
        if (url.Length == 0)
        {
            string? customName = InputDialog.Show(this, L.Get("add.title"), L.Get("add.customNamePrompt"), "");
            if (string.IsNullOrWhiteSpace(customName)) return;
            name = customName.Trim();
            string? customUrl = InputDialog.Show(this, L.Get("add.title"), L.Get("add.customUrlPrompt"), "https://");
            if (string.IsNullOrWhiteSpace(customUrl) || customUrl.Trim() == "https://") return;
            url = customUrl.Trim();
            if (!url.StartsWith("https://") && !url.StartsWith("http://"))
                url = "https://" + url;
        }
        else
        {
            string? renamed = InputDialog.Show(this, L.Get("add.title"),
                L.Get("add.namePrompt"), name);
            if (renamed == null) return;
            if (!string.IsNullOrWhiteSpace(renamed)) name = renamed.Trim();
        }
        var ids = new HashSet<string>();
        foreach (var e in _settings.Eggs) ids.Add(e.Id);
        var egg = new EggConfig
        {
            Id = EggIdentity.NewId(ids),
            Name = name,
            Color = EggIdentity.NextColor(_settings.Eggs),
            Url = url,
        };
        _settings.Eggs.Add(egg);
        SaveSettings();
        AddPane(egg, save: false);
        ScrollRailToBottom();
    }

    private void AddPane(EggConfig egg, bool save)
    {
        var pane = new EggPane(egg, _baseDir, _runtimeMissing, name => _settings.IsUsageEnabled(name));
        pane.RenameRequested += (_, _) =>
        {
            string? name = InputDialog.Show(this, L.Get("rename.title"), L.Get("rename.prompt"), egg.Name);
            if (string.IsNullOrWhiteSpace(name)) return;
            egg.Name = name.Trim();
            pane.RefreshHeader();
            RebuildRail();
            SaveSettings();
        };
        pane.RemoveRequested += (_, _) => RemovePane(pane);
        pane.AvatarCaptured += (_, _) => RebuildRail();
        pane.UsageUpdated += (_, _) => { SaveSettings(); RebuildRail(); };
        _panes.Add(pane);
        _container.Controls.Add(pane);
        ArrangePanes();
        _ = pane.InitializeAsync();
        if (save) SaveSettings();
    }

    private void RemovePane(EggPane pane)
    {
        if (_panes.Count <= 1)
        {
            MessageBox.Show(L.Get("remove.lastOne"),
                L.Get("app.title"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        string dataPath = Path.Combine(_baseDir, "data", pane.Egg.Id);
        var result = MessageBox.Show(
            L.Format("remove.confirm", pane.Egg.Name, dataPath),
            L.Get("remove.title"), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (result != DialogResult.Yes) return;

        _panes.Remove(pane);
        _container.Controls.Remove(pane);
        _settings.Eggs.Remove(pane.Egg);
        pane.Dispose();
        SaveSettings();
        ArrangePanes();
    }

    private EggPane SelectedPane()
    {
        foreach (var p in _panes)
            if (p.Egg.Id == _settings.SelectedEggId) return p;
        return _panes[0];
    }

    /// <summary>左欄固定件：標題、卷軸清單、「新增 AI」、版權列，只建一次。</summary>
    private void BuildRailChrome()
    {
        _railTitle = new Label
        {
            Text = L.Get("rail.title"),
            ForeColor = Color.FromArgb(245, 240, 235),
            Font = new Font("Microsoft JhengHei UI", 14f, FontStyle.Bold),
            AutoSize = false,
            Height = 42,
            Padding = new Padding(14, 10, 0, 0),
        };
        _railTitle.MouseWheel += RailMouseWheel;
        _railAddCard = new RailCard(L.Get("rail.add"), null, Color.FromArgb(150, 145, 160), false, isAdd: true)
        {
            Height = 72,
        };
        _railAddCard.Click += (_, _) => AddEgg();
        _railAddCard.MouseWheel += RailMouseWheel;
        _railFooter = new Label
        {
            Text = L.Format("rail.footer", L.Get("app.title"), Program.AppVersion),
            ForeColor = Color.FromArgb(140, 132, 155),
            Font = new Font("Microsoft JhengHei UI", 8.5f),
            TextAlign = ContentAlignment.MiddleCenter,
            AutoSize = false,
            Height = 44,
        };
        _railFooter.MouseWheel += RailMouseWheel;
        _rail.Controls.Add(_railTitle);
        _rail.Controls.Add(_railScroll);
        _rail.Controls.Add(_railAddCard);
        _rail.Controls.Add(_railFooter);
    }

    /// <summary>滑鼠停在左欄卡片上滾輪時，捲動帳號清單（子控件不會自己把滾輪交給卷軸）。</summary>
    private void RailMouseWheel(object? sender, MouseEventArgs e)
    {
        int max = _railContentHeight - _railScroll.ClientSize.Height;
        if (max <= 0) return;
        int current = -_railScroll.AutoScrollPosition.Y;
        int next = Math.Clamp(current - e.Delta / 2, 0, max);
        _railScroll.AutoScrollPosition = new Point(0, next);
    }

    private void ScrollRailToBottom()
    {
        int max = _railContentHeight - _railScroll.ClientSize.Height;
        if (max > 0) _railScroll.AutoScrollPosition = new Point(0, max);
    }

    private void RebuildRail()
    {
        // 重建卡片（切換帳號、改名、換頭像）時保留捲動位置，不跳回最上面。
        // 先把卷軸歸零再放卡片：WinForms 在捲動狀態下新增控件會把捲動量
        // 吃進控件座標，捲回最上面時就會空出一大塊（v0.7.7 實測 bug）。
        int scrollY = -_railScroll.AutoScrollPosition.Y;
        _railScroll.AutoScrollPosition = new Point(0, 0);
        _railScroll.AutoScrollMinSize = Size.Empty;
        _railScroll.SuspendLayout();
        while (_railScroll.Controls.Count > 0)
        {
            var old = _railScroll.Controls[0];
            _railScroll.Controls.Remove(old);
            old.Dispose();
        }
        int y = 2;
        foreach (var pane in _panes)
        {
            bool selected = pane == SelectedPane();
            var card = new RailCard(pane.Egg.Name, LoadAvatar(pane.Egg),
                BrandMark(pane.Egg.Url).Color ?? EggPane.ParseColor(pane.Egg.Color), selected,
                usagePercent: pane.Egg.UsagePercent,
                usageWatch: UsageProviders.ForUrl(pane.Egg.Url) is { } prov && _settings.IsUsageEnabled(prov.Name))
            {
                Top = y,
                Height = 104,
            };
            card.Click += (_, _) =>
            {
                // 延後重建：不要在卡片自己的 Click 事件裡把它 Dispose 掉，
                // 不然舊卡的畫面會殘留在左欄上（v0.7.8 實測殘影）。
                BeginInvoke(() =>
                {
                    _settings.SelectedEggId = pane.Egg.Id;
                    SaveSettings();
                    RebuildRail();
                    ArrangePanes();
                });
            };
            var menu = new ContextMenuStrip();
            menu.Items.Add(L.Get("menu.captureAvatar"), null, async (_, _) =>
            {
                // 網頁要先顯示出來才截得到圖，所以先切到這一格。
                _settings.SelectedEggId = pane.Egg.Id;
                SaveSettings();
                RebuildRail();
                ArrangePanes();
                await Task.Delay(400);
                await pane.CaptureAvatarAsync();
            });
            menu.Items.Add(L.Get("menu.manualAvatar"), null, (_, _) => SetAvatar(pane));
            menu.Items.Add(L.Get("menu.setUrl"), null, (_, _) =>
            {
                string? url = InputDialog.Show(this, L.Get("setUrl.title"),
                    L.Get("setUrl.prompt"), pane.Egg.Url);
                if (string.IsNullOrWhiteSpace(url)) return;
                if (!url.StartsWith("https://") && !url.StartsWith("http://"))
                    url = "https://" + url.Trim();
                pane.Egg.Url = url.Trim();
                SaveSettings();
                pane.NavigateHome();
            });
            menu.Items.Add(L.Get("menu.rename"), null, (_, _) =>
            {
                string? name = InputDialog.Show(this, L.Get("rename.title"), L.Get("rename.prompt"), pane.Egg.Name);
                if (string.IsNullOrWhiteSpace(name)) return;
                pane.Egg.Name = name.Trim();
                pane.RefreshHeader();
                SaveSettings();
                RebuildRail();
            });
            if (UsageProviders.ForUrl(pane.Egg.Url) != null && pane.Egg.UsagePercent != null)
            {
                menu.Items.Add(L.Get("menu.usageClear"), null, (_, _) =>
                {
                    pane.Egg.UsagePercent = null;
                    pane.Egg.UsageUpdatedAt = null;
                    SaveSettings();
                    RebuildRail();
                });
            }
            menu.Items.Add(L.Get("menu.cleanCacheOne"), null,
                (_, _) => CleanCache(pane.Egg.Id));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(L.Get("menu.remove"), null, (_, _) => RemovePane(pane));
            card.ContextMenuStrip = menu;
            card.MouseWheel += RailMouseWheel;
            _railScroll.Controls.Add(card);
            y += 108;
        }
        _railContentHeight = _panes.Count == 0 ? 0 : y - 108 + 104 + 4;
        _railScroll.ResumeLayout();
        LayoutRail();
        int max = _railContentHeight - _railScroll.ClientSize.Height;
        if (max > 0)
            _railScroll.AutoScrollPosition = new Point(0, Math.Clamp(scrollY, 0, max));
        _rail.Refresh();
    }

    private string AvatarPath(EggConfig egg) =>
        Path.Combine(_baseDir, "avatars", egg.Id + ".png");

    private Image LoadAvatar(EggConfig egg)
    {
        try
        {
            string path = AvatarPath(egg);
            if (File.Exists(path))
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read);
                using var src = Image.FromStream(fs);
                return new Bitmap(src, new Size(96, 96));
            }
            string? brand = BrandResource(egg.Url);
            if (brand != null)
            {
                using var stream = typeof(MainForm).Assembly.GetManifestResourceStream(brand);
                if (stream != null)
                {
                    using var src = Image.FromStream(stream);
                    return new Bitmap(src, new Size(96, 96));
                }
            }
        }
        catch { /* 頭像壞掉就用預設圖，不崩潰 */ }
        // 公開版預設頭像：各大模型的標準識別色＋標誌字母（2026-12-30 定案，
        // 不抓帳號頭像也一眼認得出；手動抓取/設定仍可覆蓋）。
        var (brandMark, brandColor) = BrandMark(egg.Url);
        var bmp = new Bitmap(96, 96);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var brush = new SolidBrush(brandColor ?? EggPane.ParseColor(egg.Color));
            g.FillEllipse(brush, 2, 2, 92, 92);
            string initial = brandMark ??
                (string.IsNullOrEmpty(egg.Name) ? "AI" : egg.Name.Substring(0, 1));
            using var font = new Font("Microsoft JhengHei UI", 36f, FontStyle.Bold);
            var size = g.MeasureString(initial, font);
            g.DrawString(initial, font, Brushes.White,
                (96 - size.Width) / 2, (96 - size.Height) / 2);
        }
        return bmp;
    }

    private static string? BrandResource(string url)
    {
        string host = "";
        try { host = new Uri(url).Host.ToLowerInvariant(); } catch { }
        return host switch
        {
            "muse.ai" => "brand-muse.png",
            "chatgpt.com" => "brand-chatgpt.png",
            "claude.ai" => "brand-claude.png",
            "gemini.google.com" => "brand-gemini.png",
            "grok.com" => "brand-grok.png",
            "chat.deepseek.com" => "brand-deepseek.png",
            "copilot.microsoft.com" => "brand-copilot.png",
            "www.perplexity.ai" => "brand-perplexity.png",
            "www.meta.ai" => "brand-metaai.png",
            "www.kimi.com" => "brand-kimi.png",
            "chat.qwen.ai" => "brand-qwen.png",
            "www.doubao.com" => "brand-doubao.png",
            _ => null,
        };
    }

    internal static Color? BrandColorFor(string url) => BrandMark(url).Color;

    private static (string? Mark, Color? Color) BrandMark(string url)
    {
        string host = "";
        try { host = new Uri(url).Host.ToLowerInvariant(); } catch { }
        return host switch
        {
            "muse.ai" => ("M", Color.FromArgb(0, 100, 224)),
            "chatgpt.com" => ("G", Color.FromArgb(16, 163, 127)),
            "claude.ai" => ("C", Color.FromArgb(217, 119, 87)),
            "gemini.google.com" => ("✦", Color.FromArgb(66, 133, 244)),
            "grok.com" => ("X", Color.FromArgb(220, 220, 220)),
            "chat.deepseek.com" => ("D", Color.FromArgb(77, 107, 254)),
            "copilot.microsoft.com" => ("Co", Color.FromArgb(124, 58, 237)),
            "www.perplexity.ai" => ("P", Color.FromArgb(32, 128, 128)),
            "www.meta.ai" => ("∞", Color.FromArgb(0, 100, 224)),
            "www.kimi.com" => ("K", Color.FromArgb(0, 122, 255)),
            "chat.qwen.ai" => ("Q", Color.FromArgb(0, 0, 255)),
            "www.doubao.com" => ("豆", Color.FromArgb(230, 60, 60)),
            _ => (null, null),
        };
    }

    private void SetAvatar(EggPane pane)
    {
        using var dlg = new OpenFileDialog
        {
            Title = L.Format("avatar.chooseTitle", pane.Egg.Name),
            Filter = L.Get("avatar.filter"),
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            Directory.CreateDirectory(Path.Combine(_baseDir, "avatars"));
            using var src = Image.FromFile(dlg.FileName);
            int s = Math.Min(src.Width, src.Height);
            using var square = new Bitmap(128, 128);
            using (var g = Graphics.FromImage(square))
                g.DrawImage(src, new Rectangle(0, 0, 128, 128),
                    new Rectangle((src.Width - s) / 2, (src.Height - s) / 2, s, s),
                    GraphicsUnit.Pixel);
            square.Save(AvatarPath(pane.Egg), System.Drawing.Imaging.ImageFormat.Png);
            RebuildRail();
        }
        catch (Exception ex)
        {
            MessageBox.Show(L.Format("avatar.setFailed", ex.Message), L.Get("app.title"),
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>左欄排版：標題固定上方、「新增 AI」與版權列固定下方，中段清單捲動。</summary>
    private void LayoutRail()
    {
        if (_railTitle == null || _railFooter == null || _railAddCard == null) return;
        int w = _rail.ClientSize.Width;
        int h = _rail.ClientSize.Height;
        if (w <= 0 || h <= 0) return;
        int scrollY = -_railScroll.AutoScrollPosition.Y;
        _railTitle.SetBounds(12, 4, Math.Max(60, w - 24), 42);
        int footerTop = Math.Max(0, h - _railFooter.Height - 10);
        _railFooter.SetBounds(12, footerTop, Math.Max(60, w - 24), _railFooter.Height);
        int addTop = Math.Max(0, footerTop - _railAddCard.Height - 8);
        _railAddCard.SetBounds(12, addTop, Math.Max(60, w - 24), _railAddCard.Height);
        int scrollTop = 50;
        int scrollHeight = Math.Max(0, addTop - 8 - scrollTop);
        _railScroll.SetBounds(0, scrollTop, w, scrollHeight);
        // 內容超過一屏才預留卷軸寬度，卡片不被卷軸壓住、也不出現橫向卷軸。
        bool needScroll = _railContentHeight > scrollHeight;
        int reserve = needScroll ? SystemInformation.VerticalScrollBarWidth : 0;
        foreach (Control c in _railScroll.Controls)
        {
            c.Left = 12;
            c.Width = Math.Max(60, w - 24 - reserve);
        }
        _railScroll.AutoScrollMinSize = new Size(0, _railContentHeight);
        int max = _railContentHeight - scrollHeight;
        if (max > 0 && scrollY > 0)
            _railScroll.AutoScrollPosition = new Point(0, Math.Clamp(scrollY, 0, max));
        _rail.Invalidate(true);
    }

    private void ArrangePanes()
    {
        if (_panes.Count == 0) return;
        if (_settings.Layout == "sidebar")
        {
            int sw = _container.ClientSize.Width;
            int sh = _container.ClientSize.Height;
            int railW = Math.Clamp(_settings.SidebarWidth, Math.Min(200, Math.Max(120, sw - 320)), Math.Max(120, sw - 320));
            _rail.Visible = true;
            _rail.SetBounds(0, 0, railW, sh);
            if (_railScroll.Controls.Count != _panes.Count) RebuildRail();
            else LayoutRail();
            var selected = SelectedPane();
            foreach (var pane in _panes)
            {
                pane.Visible = pane == selected;
                if (pane.Visible)
                    pane.SetBounds(railW + 3, 3, Math.Max(50, sw - railW - 6), Math.Max(50, sh - 6));
            }
            _splitter.Visible = true;
            _splitter.SetBounds(railW - _splitter.Width / 2, 0, _splitter.Width, sh);
            _splitter.BringToFront();
            return;
        }
        _rail.Visible = false;
        foreach (var pane in _panes) pane.Visible = true;
        var cells = LayoutCalculator.Compute(_panes.Count, _settings.Layout, _settings.SplitRatio);
        int w = _container.ClientSize.Width;
        int h = _container.ClientSize.Height;
        const int gap = 3;
        for (int i = 0; i < _panes.Count; i++)
        {
            var c = cells[i];
            int x = (int)Math.Round(c.X * w) + gap;
            int y = (int)Math.Round(c.Y * h) + gap;
            int cw = (int)Math.Round(c.Width * w) - gap * 2;
            int ch = (int)Math.Round(c.Height * h) - gap * 2;
            _panes[i].SetBounds(x, y, Math.Max(cw, 50), Math.Max(ch, 50));
        }
        bool showSplitter =
            (_settings.Layout == "columns" && _panes.Count == 2) ||
            (_settings.Layout == "auto" && _panes.Count is 2 or 3);
        _splitter.Visible = showSplitter;
        if (showSplitter)
        {
            int sx = (int)Math.Round(_settings.SplitRatio * w) - _splitter.Width / 2;
            _splitter.SetBounds(Math.Clamp(sx, 0, Math.Max(0, w - _splitter.Width)), 0, _splitter.Width, h);
            _splitter.BringToFront();
        }
    }

    private void ShowCopyright()
    {
        using var form = new Form
        {
            Text = L.Get("copyright.title"),
            ClientSize = new Size(520, 330),
            AutoScaleMode = AutoScaleMode.Dpi,
            AutoScaleDimensions = new SizeF(96f, 96f),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            Font = new Font("Microsoft JhengHei UI", 10f),
        };
        var label = new Label
        {
            Text = L.Format("copyright.body", L.Get("app.title"), Program.AppVersion),
            Left = 20, Top = 16, Width = 470, Height = 170,
        };
        var link = new LinkLabel
        {
            Text = L.Get("copyright.github"),
            Left = 20, Top = 196, Width = 470, Height = 24,
        };
        link.LinkClicked += (_, _) =>
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    "https://github.com/Aiddy888/ai-chat-split-screen") { UseShellExecute = true });
            }
            catch { }
        };
        var ok = new Button { Text = L.Get("common.ok"), Left = 400, Top = 238, Width = 90, Height = 32,
            DialogResult = DialogResult.OK };
        form.Controls.Add(label);
        form.Controls.Add(link);
        form.Controls.Add(ok);
        form.AcceptButton = ok;
        form.ShowDialog(this);
    }

    private void ShowAbout()
    {
        MessageBox.Show(
            L.Format("help.body", L.Get("app.title"), Program.AppVersion,
                _settingsPath, Path.Combine(_baseDir, "data")),
            L.Get("help.title"), MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    internal static void OpenExternal(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch { /* 開不了就算了，不崩潰 */ }
    }
}


internal sealed class RailCard : Panel
{
    private string _name;
    /// <summary>卡片顯示文字（切換語言時更新「新增 AI」卡）。</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string DisplayName
    {
        get => _name;
        set { _name = value; Invalidate(); }
    }
    private readonly Image? _avatar;
    private readonly Color _accent;
    private readonly bool _selected;
    private readonly bool _isAdd;
    private readonly double? _usagePercent;
    private readonly bool _usageWatch;
    private bool _hover;

    public RailCard(string name, Image? avatar, Color accent, bool selected, bool isAdd = false,
        double? usagePercent = null, bool usageWatch = false)
    {
        _name = name;
        _avatar = avatar;
        _accent = accent;
        _selected = selected;
        _isAdd = isAdd;
        _usagePercent = usagePercent;
        _usageWatch = usageWatch;
        DoubleBuffered = true;
        // 拉寬左欄時整張卡重畫，不然舊邊框會留殘影（v0.7.8 實測 bug）。
        SetStyle(ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
        BackColor = Color.FromArgb(35, 32, 40);
        MouseEnter += (_, _) => { _hover = true; Invalidate(); };
        MouseLeave += (_, _) => { _hover = false; Invalidate(); };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _avatar?.Dispose();
        base.Dispose(disposing);
    }

    private static System.Drawing.Drawing2D.GraphicsPath Rounded(Rectangle r, int radius)
    {
        var path = new System.Drawing.Drawing2D.GraphicsPath();
        int d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var rect = new Rectangle(2, 2, Width - 5, Height - 5);
        using var path = Rounded(rect, 22);
        Color fill = _isAdd
            ? (_hover ? Color.FromArgb(52, 48, 62) : Color.FromArgb(42, 39, 50))
            : _selected
                ? Color.FromArgb(66, 58, 74)
                : (_hover ? Color.FromArgb(56, 51, 66) : Color.FromArgb(47, 43, 56));
        using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
        using (var pen = new Pen(_selected ? _accent : Color.FromArgb(84, 78, 98),
                   _selected ? 3f : 1.5f))
        {
            if (_isAdd) pen.DashStyle = System.Drawing.Drawing2D.DashStyle.Dash;
            g.DrawPath(pen, path);
        }
        if (_isAdd)
        {
            using var font = new Font("Microsoft JhengHei UI", 13f, FontStyle.Bold);
            var size = g.MeasureString(_name, font);
            using var brush = new SolidBrush(Color.FromArgb(205, 198, 215));
            g.DrawString(_name, font, brush, (Width - size.Width) / 2, (Height - size.Height) / 2);
            return;
        }
        int avatarSize = 76;
        var avatarRect = new Rectangle(14, (Height - avatarSize) / 2, avatarSize, avatarSize);
        if (_avatar != null)
        {
            using var clip = new System.Drawing.Drawing2D.GraphicsPath();
            clip.AddEllipse(avatarRect);
            var oldClip = g.Clip;
            g.SetClip(clip);
            g.DrawImage(_avatar, avatarRect);
            g.Clip = oldClip;
        }
        using (var pen = new Pen(_accent, _selected ? 4f : 2.5f))
            g.DrawEllipse(pen, avatarRect);
        int textX = avatarRect.Right + 14;
        bool showUsage = _usagePercent != null || _usageWatch;
        // 有用量長條時文字整塊上移，騰出「已使用量百分比」標籤列＋長條的空間。
        int nameY = showUsage ? Height / 2 - 40 : Height / 2 - 30;
        int statusY = showUsage ? Height / 2 - 16 : Height / 2 + 4;
        using (var font = new Font("Microsoft JhengHei UI", 14f, FontStyle.Bold))
        using (var brush = new SolidBrush(Color.White))
            g.DrawString(_name, font, brush, textX, nameY);
        string status = _selected ? L.Get("card.active") : L.Get("card.switch");
        using (var font = new Font("Microsoft JhengHei UI", 9.5f))
        using (var brush = new SolidBrush(_selected ? _accent : Color.FromArgb(165, 158, 178)))
            g.DrawString(status, font, brush, textX + 2, statusY);
        // 用量長條：標籤「已使用量百分比」在長條前面（上一列，百分比靠右），
        // 長條畫在標籤正下方。有數字就畫實心比例；開了開關還沒抓到，
        // 畫空軌道＋「—%」表示等待中。
        if (showUsage)
        {
            int barX = textX + 2;
            int barY = Height / 2 + 28;
            int barW = Math.Max(40, Width - barX - 16);
            int barH = 8;
            using (var labelFont = new Font("Microsoft JhengHei UI", 9f))
            using (var labelBrush = new SolidBrush(Color.FromArgb(190, 205, 230)))
                g.DrawString(L.Get("card.usageLabel"), labelFont, labelBrush,
                    barX, Height / 2 + 8);
            string label = _usagePercent is double p
                ? UsageParser.FormatPercent(p) : "Not Get";
            using (var pctFont = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold))
            using (var pctBrush = new SolidBrush(_usagePercent != null
                ? Color.FromArgb(190, 205, 230) : Color.FromArgb(255, 90, 90)))
            {
                var pctSize = g.MeasureString(label, pctFont);
                g.DrawString(label, pctFont, pctBrush,
                    barX + barW - pctSize.Width, Height / 2 + 7);
            }
            using var trackPath = Rounded(new Rectangle(barX, barY, barW, barH), 4);
            using (var trackBrush = new SolidBrush(Color.FromArgb(95, 86, 110)))
                g.FillPath(trackBrush, trackPath);
            double pct = Math.Clamp(_usagePercent ?? 0, 0, 100);
            if (pct > 0)
            {
                int fillW = Math.Max(barH, (int)Math.Round(barW * pct / 100.0));
                using var fillPath = Rounded(new Rectangle(barX, barY, fillW, barH), 4);
                using var fillBrush = new SolidBrush(Color.FromArgb(59, 130, 246));
                g.FillPath(fillBrush, fillPath);
            }
        }
    }
}

internal static class ColorUtil
{
    public static Color Blend(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    // 長條填色：品牌色太接近白色（如 Grok）時壓成可辨識的灰藍，
    // 免得白條畫在深色卡片上看不出比例。
    public static Color BarFill(Color accent) =>
        (0.299 * accent.R + 0.587 * accent.G + 0.114 * accent.B) > 200
            ? Color.FromArgb(148, 163, 184) : accent;
    public static Color TextOn(Color bg) =>
        (0.299 * bg.R + 0.587 * bg.G + 0.114 * bg.B) > 150 ? Color.FromArgb(30, 30, 30) : Color.White;
}

internal sealed class EmbossedButton : Button
{
    private readonly Color _brand;
    private bool _hover, _down;
    public EmbossedButton(Color brand)
    {
        _brand = brand;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        ForeColor = ColorUtil.TextOn(brand);
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        MouseEnter += (_, _) => { _hover = true; Invalidate(); };
        MouseLeave += (_, _) => { _hover = _down = false; Invalidate(); };
        MouseDown += (_, _) => { _down = true; Invalidate(); };
        MouseUp += (_, _) => { _down = false; Invalidate(); };
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        Color top = ColorUtil.Blend(_brand, Color.White, _down ? 0.05f : _hover ? 0.35f : 0.25f);
        Color bottom = ColorUtil.Blend(_brand, Color.Black, _down ? 0.25f : 0.12f);
        if (_down) (top, bottom) = (bottom, top);
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Rounded(rect, 0);
        using (var brush = new System.Drawing.Drawing2D.LinearGradientBrush(rect, top, bottom, 90f))
            g.FillPath(brush, path);
        // 浮雕：上緣高光、下緣陰影
        using var hi = new Pen(Color.FromArgb(160, Color.White), 1f);
        using var sh = new Pen(Color.FromArgb(140, Color.Black), 1f);
        g.DrawLine(_down ? sh : hi, 0, 1, Width - 1, 1);
        g.DrawLine(_down ? hi : sh, 0, Height - 2, Width - 1, Height - 2);
        using var border = new Pen(ColorUtil.Blend(_brand, Color.Black, 0.35f), 1f);
        g.DrawPath(border, path);
        var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;
        var textRect = new Rectangle(0, _down ? 1 : 0, Width, Height);
        if (ForeColor == Color.White)
            TextRenderer.DrawText(g, Text, Font, new Rectangle(1, textRect.Y + 1, Width, Height),
                Color.FromArgb(120, Color.Black), flags);
        TextRenderer.DrawText(g, Text, Font, textRect, ForeColor, flags);
    }
    private static System.Drawing.Drawing2D.GraphicsPath Rounded(Rectangle r, int radius)
    {
        var p = new System.Drawing.Drawing2D.GraphicsPath();
        if (radius <= 0) { p.AddRectangle(r); return p; }
        int d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

internal sealed class EggPane : Panel
{
    public EggConfig Egg { get; }
    public event EventHandler? RenameRequested;
    public event EventHandler? RemoveRequested;
    public event EventHandler? AvatarCaptured;
    public event EventHandler? UsageUpdated;
    private bool _capturing;
    private bool _autoFetchingUsage;
    private readonly System.Windows.Forms.Timer _usageTimer = new() { Interval = 5000 };
    private readonly UsageWatcher _usageWatcher;

    private readonly string _baseDir;
    private readonly bool _runtimeMissing;
    private readonly WebView2 _web = new() { Dock = DockStyle.Fill };
    private readonly Label _nameLabel = new() { AutoSize = true, Font = new Font("Microsoft JhengHei UI", 10f, FontStyle.Bold) };
    private readonly Label _dotLabel = new() { AutoSize = true, Text = "●", Font = new Font("Microsoft JhengHei UI", 12f) };
    private readonly Button _back;
    private readonly Button _forward;
    private readonly Button _reload;
    private readonly Button _home;
    private readonly Button _rename;
    private readonly Button _remove;
    private readonly Button _avatar;
    private Label? _placeholder;
    private Func<string>? _placeholderText;
    private CoreWebView2Environment? _environment;
    private bool _ready;

    public EggPane(EggConfig egg, string baseDir, bool runtimeMissing,
        Func<string, bool> usageEnabledFor)
    {
        Egg = egg;
        _usageWatcher = new UsageWatcher(egg,
            canCheckVisible: () => IsOnUsagePage && !_capturing,
            executeVisible: script => _web.CoreWebView2.ExecuteScriptAsync(script),
            onUpdated: () => UsageUpdated?.Invoke(this, EventArgs.Empty),
            globalEnabled: () => _usageWatcher?.Provider is { } p &&
                                 usageEnabledFor(p.Name));
        _back = HeaderButton("◀");
        _forward = HeaderButton("▶");
        _reload = HeaderButton("⟳");
        _home = HeaderButton(L.Get("pane.home"));
        _baseDir = baseDir;
        _runtimeMissing = runtimeMissing;
        BackColor = Color.White;
        BorderStyle = BorderStyle.FixedSingle;

        var header = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 34,
            WrapContents = false,
            Padding = new Padding(4, 3, 4, 3),
            BackColor = Blend(MainForm.BrandColorFor(egg.Url) ?? ParseColor(egg.Color), Color.White, 0.88f),
        };
        var stripe = new Panel { Dock = DockStyle.Left, Width = 5, BackColor = MainForm.BrandColorFor(egg.Url) ?? ParseColor(egg.Color) };

        _rename = HeaderButton(L.Get("pane.rename"));
        _remove = HeaderButton(L.Get("pane.remove"));
        var rename = _rename;
        var remove = _remove;
        _back.Click += (_, _) => { if (_ready && _web.CoreWebView2.CanGoBack) _web.CoreWebView2.GoBack(); };
        _forward.Click += (_, _) => { if (_ready && _web.CoreWebView2.CanGoForward) _web.CoreWebView2.GoForward(); };
        _reload.Click += (_, _) => Reload();
        _home.Click += (_, _) => NavigateHome();
        rename.Click += (_, _) => RenameRequested?.Invoke(this, EventArgs.Empty);
        remove.Click += (_, _) => RemoveRequested?.Invoke(this, EventArgs.Empty);

        header.Controls.Add(_dotLabel);
        header.Controls.Add(_nameLabel);
        header.Controls.Add(_back);
        header.Controls.Add(_forward);
        header.Controls.Add(_reload);
        header.Controls.Add(_home);
        header.Controls.Add(rename);
        header.Controls.Add(remove);
        _avatar = HeaderButton(L.Get("pane.avatar"));
        var avatar = _avatar;
        avatar.Click += async (_, _) => await CaptureAvatarAsync();
        header.Controls.Add(avatar);

        Controls.Add(_web);
        Controls.Add(header);
        Controls.Add(stripe);
        _usageTimer.Tick += async (_, _) => await _usageWatcher.CheckVisibleAsync();
        _usageTimer.Start();
        RefreshHeader();
        UpdateNavButtons();
    }

    private static Color Blend(Color a, Color b, float t) => ColorUtil.Blend(a, b, t);

    private Button HeaderButton(string text)
    {
        Color brand = MainForm.BrandColorFor(Egg.Url) ?? ParseColor(Egg.Color);
        var b = new EmbossedButton(brand)
        {
            Text = text,
            AutoSize = true,
            Height = 28,
            Margin = new Padding(0),
            Font = new Font("Microsoft JhengHei UI", 9f, FontStyle.Bold),
        };
        return b;
    }

    public void RefreshHeader()
    {
        _nameLabel.Text = Egg.Name;
        _dotLabel.ForeColor = ParseColor(Egg.Color);
    }

    /// <summary>切換語言時更新格子工作列與佔位訊息文字。</summary>
    public void RefreshLanguage()
    {
        _home.Text = L.Get("pane.home");
        _rename.Text = L.Get("pane.rename");
        _remove.Text = L.Get("pane.remove");
        _avatar.Text = L.Get("pane.avatar");
        if (_placeholder != null && _placeholderText != null)
            _placeholder.Text = _placeholderText();
    }

    internal static Color ParseColor(string? hex)
    {
        try { return ColorTranslator.FromHtml(hex ?? "#F2994A"); }
        catch { return Color.Orange; }
    }

    public async Task InitializeAsync()
    {
        if (_runtimeMissing)
        {
            ShowPlaceholder(() => L.Get("pane.runtimeMissing"));
            return;
        }
        try
        {
            string userDataFolder = Path.Combine(_baseDir, "data", Egg.Id);
            Directory.CreateDirectory(userDataFolder);
            // 右側對話框卷軸：用微軟官方 Fluent 覆蓋式卷軸（滑鼠移過去會變粗可拖），
            // 不注入任何腳本到網頁裡。若某網站自己用 CSS 把卷軸藏起來，這裡也救不回來。
            var options = new CoreWebView2EnvironmentOptions
            {
                ScrollBarStyle = CoreWebView2ScrollbarStyle.FluentOverlay,
            };
            _environment = await CoreWebView2Environment.CreateAsync(null, userDataFolder, options);
            await _web.EnsureCoreWebView2Async(_environment);
            ConfigureCore(_web.CoreWebView2, isPopup: false);
            _ready = true;
            _web.CoreWebView2.Navigate(Egg.Url);
            // 開啟程式時自動抓這個 Muse 帳號的用量（總開關在控制列「設定」）。
            _ = AutoFetchUsageAsync();
        }
        catch (Exception ex)
        {
            string initError = ex.Message;
            ShowPlaceholder(() => L.Format("pane.initFailed", initError));
        }
    }

    private void ShowPlaceholder(Func<string> text)
    {
        _placeholderText = text;
        var label = new Label
        {
            Dock = DockStyle.Fill,
            Text = text(),
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Microsoft JhengHei UI", 11f),
            Padding = new Padding(24),
        };
        _placeholder = label;
        Controls.Remove(_web);
        Controls.Add(label);
        label.BringToFront();
    }

    private void ConfigureCore(CoreWebView2 core, bool isPopup, bool isHiddenFetch = false)
    {
        core.Settings.IsWebMessageEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = true;

        core.NavigationStarting += (_, e) =>
        {
            // 格內只允許 http/https/about；其他 scheme 不在格內開。
            if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri))
            {
                if (uri.Scheme is not ("https" or "http" or "about"))
                    e.Cancel = true;
            }
        };

        core.NewWindowRequested += async (_, e) =>
        {
            e.Handled = true;
            if (isHiddenFetch) return; // 背景抓用量不開任何彈窗
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri)) return;

            if (!LinkClassifier.IsLoginFlow(uri))
            {
                // 一般外部連結：用預設瀏覽器開，不污染這隻蛋的 profile。
                if (uri.Scheme is "https" or "http")
                    MainForm.OpenExternal(uri.ToString());
                return;
            }

            // 登入流程：在同一隻蛋的 environment 內開彈窗，cookie 才會回到這隻蛋。
            var deferral = e.GetDeferral();
            try
            {
                var popup = new Form
                {
                    Text = L.Format("popup.loginTitle", Egg.Name),
                    Width = 560,
                    Height = 760,
                    StartPosition = FormStartPosition.CenterParent,
                    Icon = EggIcon.Create(),
                };
                var popupWeb = new WebView2 { Dock = DockStyle.Fill };
                popup.Controls.Add(popupWeb);
                await popupWeb.EnsureCoreWebView2Async(_environment);
                ConfigureCore(popupWeb.CoreWebView2, isPopup: true);
                popupWeb.CoreWebView2.WindowCloseRequested += (_, _) =>
                {
                    try { popup.Close(); } catch { }
                };
                e.NewWindow = popupWeb.CoreWebView2;
                popup.FormClosed += (_, _) => { try { popupWeb.Dispose(); } catch { } };
                popup.Show(this);
            }
            catch (Exception ex)
            {
                MessageBox.Show(L.Format("popup.loginFailed", ex.Message),
                    L.Get("app.title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                deferral.Complete();
            }
        };

        core.PermissionRequested += (_, e) =>
        {
            string kind = e.PermissionKind switch
            {
                CoreWebView2PermissionKind.Microphone => L.Get("permission.microphone"),
                CoreWebView2PermissionKind.Camera => L.Get("permission.camera"),
                CoreWebView2PermissionKind.Notifications => L.Get("permission.notifications"),
                _ => e.PermissionKind.ToString(),
            };
            if (isHiddenFetch)
            {
                e.State = CoreWebView2PermissionState.Deny;
            }
            else if (e.PermissionKind is CoreWebView2PermissionKind.Microphone
                or CoreWebView2PermissionKind.Camera
                or CoreWebView2PermissionKind.Notifications)
            {
                var result = MessageBox.Show(
                    L.Format("permission.request", Egg.Name, kind),
                    L.Get("permission.title"), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                e.State = result == DialogResult.Yes
                    ? CoreWebView2PermissionState.Allow
                    : CoreWebView2PermissionState.Deny;
            }
            else
            {
                e.State = CoreWebView2PermissionState.Deny;
            }
            e.Handled = true;
        };

        if (!isPopup)
        {
            core.HistoryChanged += (_, _) => UpdateNavButtons();
            core.NavigationCompleted += (_, _) =>
            {
                UpdateNavButtons();
                _ = _usageWatcher.CheckVisibleAsync();
            };
            core.ProcessFailed += (_, _) =>
            {
                var result = MessageBox.Show(
                    L.Format("pane.processFailed", Egg.Name),
                    L.Get("app.title"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (result == DialogResult.Yes) Reload();
            };
        }
    }

    private void UpdateNavButtons()
    {
        bool canBack = false, canForward = false;
        try
        {
            if (_ready && _web.CoreWebView2 != null)
            {
                canBack = _web.CoreWebView2.CanGoBack;
                canForward = _web.CoreWebView2.CanGoForward;
            }
        }
        catch { }
        _back.Enabled = canBack;
        _forward.Enabled = canForward;
    }

    public void Reload()
    {
        try { if (_ready) _web.CoreWebView2.Reload(); } catch { }
    }

    public void NavigateHome()
    {
        try { if (_ready) _web.CoreWebView2.Navigate(Egg.Url); } catch { }
    }

    /// <summary>目前是不是停在 Muse 訂閱／用量／設定頁。</summary>
    public bool IsOnUsagePage
    {
        get
        {
            try
            {
                return _ready && _web.CoreWebView2 != null &&
                    _usageWatcher.Provider != null &&
                    Uri.TryCreate(_web.CoreWebView2.Source, UriKind.Absolute, out var uri) &&
                    (_usageWatcher.Provider.IsUsagePage(uri) ||
                     (_usageWatcher.Provider.VisibleCheckAnyPage &&
                      UsageProviders.ForUrl(uri.ToString()) != null));
            }
            catch { return false; }
        }
    }

    /// <summary>立刻抓一次用量：可見頁面是用量頁就直接抓，
    /// 同時背景開用量頁抓，確保不用手動導航也更新得到。</summary>
    public void CheckUsageNow()
    {
        if (!_usageWatcher.Enabled) return;
        _ = _usageWatcher.CheckVisibleAsync(force: true);
        _ = AutoFetchUsageAsync();
    }

    private bool IsUsageSource(WebView2 web)
    {
        try
        {
            return web.CoreWebView2 != null &&
                _usageWatcher.Provider != null &&
                Uri.TryCreate(web.CoreWebView2.Source, UriKind.Absolute, out var uri) &&
                (_usageWatcher.Provider.IsUsagePage(uri) ||
                 // Muse 的用量是彈出視窗、網址停在首頁；腳本自己只讀那個視窗
                 (_usageWatcher.Provider.VisibleCheckAnyPage &&
                  UsageProviders.ForUrl(uri.ToString()) == _usageWatcher.Provider));
        }
        catch { return false; }
    }

    /// <summary>
    /// 背景自動抓取：用同一個帳號的登入資料夾開一個隱藏的 Muse 用量頁，
    /// 抓到百分比就關掉，不打擾可見格子。總開關關閉或不是 Muse 帳號時直接跳過；
    /// 沒登入會被導向登入頁，抓不到就安靜放棄。
    /// </summary>
    private static string SafePath(string? source) =>
        Uri.TryCreate(source, UriKind.Absolute, out var uri)
            ? uri.Host + uri.AbsolutePath
            : "(unknown)";

    private async Task AutoFetchUsageAsync()
    {
        if (!_usageWatcher.Enabled || !_ready || _autoFetchingUsage ||
            _environment == null)
            return;
        _autoFetchingUsage = true;
        WebView2? hidden = null;
        Form? host = null;
        try
        {
            // 背景抓取的瀏覽器要放在一個真的顯示中、但移到畫面外的視窗裡：
            // 沒掛畫面、負座標、被其他控制項蓋住，WebView2 都會把頁面
            // 當隱藏頁（visibilityState=hidden），SPA 不渲染、抓不到文字。
            // 獨立視窗移到畫面外，頁面認為自己可見，照常載入。
            host = new Form
            {
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-3000, -3000),
                Size = new Size(1400, 900),
                ShowInTaskbar = false,
                FormBorderStyle = FormBorderStyle.None,
            };
            hidden = new WebView2 { Dock = DockStyle.Fill };
            host.Controls.Add(hidden);
            host.Show();
            await hidden.EnsureCoreWebView2Async(_environment);
            ConfigureCore(hidden.CoreWebView2, isPopup: true, isHiddenFetch: true);
            UsageDebugLog.Write(
                $"{_usageWatcher.Provider!.Name} auto-fetch start");
            var urls = _usageWatcher.Provider!.UsagePageUrls
                ?? new[] { _usageWatcher.Provider!.UsagePageUrl };
            foreach (string url in urls)
            {
            var navDone = new TaskCompletionSource<bool>();
            void OnNav(object? s, CoreWebView2NavigationCompletedEventArgs e) =>
                navDone.TrySetResult(e.IsSuccess);
            hidden.CoreWebView2.NavigationCompleted += OnNav;
            hidden.CoreWebView2.Navigate(url);
            await Task.WhenAny(navDone.Task, Task.Delay(20000));
            hidden.CoreWebView2.NavigationCompleted -= OnNav;
            UsageDebugLog.Write(
                $"{_usageWatcher.Provider!.Name} landed " +
                $"{SafePath(hidden.CoreWebView2.Source)}");
            if (_usageWatcher.Provider!.OpenScript is { } openScript)
            {
                try
                {
                    string opened = await hidden.CoreWebView2
                        .ExecuteScriptAsync(openScript);
                    UsageDebugLog.Write(
                        $"{_usageWatcher.Provider!.Name} open-settings {opened}");
                    await Task.Delay(1500);
                }
                catch { /* 點不開就照常嘗試抓取 */ }
            }
            // 用量頁是 SPA，數字常是非同步載入（實測 Grok 頁面先到、
            // 百分比晚到）；等它畫完再抓，抓不到隔幾秒重試。
            // 多個候選網址時每個試四次，單一網址試八次。
            int attempts = urls.Length > 1 ? 4 : 8;
            for (int i = 0; i < attempts; i++)
            {
                await Task.Delay(3000);
                var web = hidden;
                bool canCheck = IsUsageSource(web);
                // 探針：只回報頁面可見狀態、文字長度、百分比個數，不回文字內容，
                // 用來分辨「頁面沒渲染」還是「渲染了但挑不到」。
                string probe = "";
                try
                {
                    probe = await web.CoreWebView2.ExecuteScriptAsync(
                        "(() => { const t = (document.body && document.body.innerText) || '';" +
                        " return document.visibilityState + ' len=' + t.length +" +
                        " ' pct=' + (t.match(/\\d+(?:\\.\\d+)?\\s*%/g) || []).length +" +
                        // 只記有幾個彈窗、畫面有沒有「每週上限」，不記文字
                        " ' dlg=' + document.querySelectorAll('[role=dialog],[aria-modal=true]').length +" +
                        " ' wk=' + /每週上限|每周上限|weekly limit/i.test(t); })()");
                }
                catch { probe = "(probe failed)"; }
                UsageDebugLog.Write(
                    $"{_usageWatcher.Provider!.Name} attempt={i + 1} " +
                    $"canCheck={canCheck} at={SafePath(web.CoreWebView2.Source)} {probe}");
                if (!canCheck) continue;
                bool found = await _usageWatcher.CheckWithAsync(
                    canCheck: () => IsUsageSource(web),
                    execute: script => web.CoreWebView2.ExecuteScriptAsync(script));
                if (found) return;
            }
            }
        }
        catch (Exception ex)
        {
            UsageDebugLog.Write(
                $"{_usageWatcher.Provider?.Name} auto-fetch error={ex.GetType().Name}");
        }
        finally
        {
            try
            {
                hidden?.Dispose();
                host?.Close();
                host?.Dispose();
            }
            catch { }
            _autoFetchingUsage = false;
        }
    }

    /// <summary>擷取帳號頭像：定格畫面讓使用者選，成功後通知左欄更新。</summary>
    public async Task CaptureAvatarAsync()
    {
        if (!_ready || _capturing) return;
        _capturing = true;
        try
        {
            string path = Path.Combine(_baseDir, "avatars", Egg.Id + ".png");
            if (await AvatarCapture.RunAsync(FindForm(), _web.CoreWebView2, Egg.Name, path))
                AvatarCaptured?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            MessageBox.Show(L.Format("avatar.captureFailed", Egg.Name, ex.Message),
                L.Get("app.title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally { _capturing = false; }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            try { _usageTimer.Stop(); _usageTimer.Dispose(); } catch { }
            try { _web.Dispose(); } catch { }
        }
        base.Dispose(disposing);
    }
}


internal static class PresetDialog
{
    public static readonly (string Name, string Url)[] Presets =
    {
        ("Muse", "https://muse.ai"),
        ("ChatGPT", "https://chatgpt.com"),
        ("Claude", "https://claude.ai"),
        ("Gemini", "https://gemini.google.com"),
        ("Grok", "https://grok.com"),
        ("DeepSeek", "https://chat.deepseek.com"),
        ("Copilot", "https://copilot.microsoft.com"),
        ("Perplexity", "https://www.perplexity.ai"),
        ("Meta AI", "https://www.meta.ai"),
        ("Kimi", "https://www.kimi.com"),
        ("千問 Qwen", "https://chat.qwen.ai"),
        ("豆包", "https://www.doubao.com"),
        ("自訂網址…", ""),
    };

    public static (string Name, string Url)? Show(IWin32Window owner)
    {
        using var form = new Form
        {
            Text = L.Get("preset.title"),
            ClientSize = new Size(360, 520),
            AutoScaleMode = AutoScaleMode.Dpi,
            AutoScaleDimensions = new SizeF(96f, 96f),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false,
            MinimizeBox = false,
            Font = new Font("Microsoft JhengHei UI", 11f),
        };
        var label = new Label
        {
            Text = L.Get("preset.prompt"),
            Dock = DockStyle.Top,
            Height = 34,
            Padding = new Padding(14, 10, 0, 0),
        };
        var list = new ListBox { Dock = DockStyle.Fill, ItemHeight = 36 };
        foreach (var p in Presets) list.Items.Add(p.Url.Length == 0 ? L.Get("preset.custom") : p.Name);
        list.SelectedIndex = 0;
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, Height = 52,
            FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8),
        };
        var ok = new Button { Text = L.Get("preset.add"), DialogResult = DialogResult.OK, Width = 90, Height = 34 };
        var cancel = new Button { Text = L.Get("common.cancel"), DialogResult = DialogResult.Cancel, Width = 90, Height = 34 };
        panel.Controls.Add(ok);
        panel.Controls.Add(cancel);
        var host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 4, 14, 4) };
        host.Controls.Add(list);
        form.Controls.Add(host);
        form.Controls.Add(label);
        form.Controls.Add(panel);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        list.DoubleClick += (_, _) => { form.DialogResult = DialogResult.OK; form.Close(); };
        return form.ShowDialog(owner) == DialogResult.OK && list.SelectedIndex >= 0
            ? Presets[list.SelectedIndex]
            : null;
    }
}

internal static class InputDialog
{
    public static string? Show(IWin32Window owner, string title, string prompt, string initial)
    {
        using var form = new Form
        {
            Text = title,
            ClientSize = new Size(440, 200),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false,
            MinimizeBox = false,
            Font = new Font("Microsoft JhengHei UI", 11f),
            // 高 DPI 螢幕上整窗依 DPI 放大，不然標籤與輸入框會被壓扁切字（v0.7.8 實測）。
            AutoScaleMode = AutoScaleMode.Dpi,
            AutoScaleDimensions = new SizeF(96f, 96f),
        };
        var label = new Label { Text = prompt, Dock = DockStyle.Top, Height = 40, Padding = new Padding(14, 12, 14, 0) };
        var box = new TextBox { Text = initial, Dock = DockStyle.Top, Height = 36, Font = new Font("Microsoft JhengHei UI", 12f) };
        var panel = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 56, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(10) };
        var ok = new Button { Text = L.Get("common.ok"), DialogResult = DialogResult.OK, Width = 100, Height = 38 };
        var cancel = new Button { Text = L.Get("common.cancel"), DialogResult = DialogResult.Cancel, Width = 100, Height = 38 };
        panel.Controls.Add(ok);
        panel.Controls.Add(cancel);
        var boxHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 6, 14, 6) };
        boxHost.Controls.Add(box);
        form.Controls.Add(boxHost);
        form.Controls.Add(label);
        form.Controls.Add(panel);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        box.SelectAll();
        return form.ShowDialog(owner) == DialogResult.OK ? box.Text : null;
    }
}

internal static class EggIcon
{
    /// <summary>藍色晶片＋不對襯電路線圖示（內嵌 app.ico）。</summary>
    public static Icon Create()
    {
        using var stream = typeof(EggIcon).Assembly.GetManifestResourceStream("app.ico");
        if (stream != null) return new Icon(stream);
        return SystemIcons.Application;
    }
}
