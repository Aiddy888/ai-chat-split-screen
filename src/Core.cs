// AI多視窗對話分屏器 - 純邏輯核心（不依賴 WinForms，可獨立測試）
// 只做：設定讀寫、版型計算、配色與 id 產生。不碰網路、不碰 cookie。
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AISplitShell;

public sealed class EggConfig
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("color")] public string Color { get; set; } = "#F2994A";
    [JsonPropertyName("url")] public string Url { get; set; } = "https://muse.ai";
    /// <summary>上次抓到的用量百分比（0–100）；null = 還沒抓到。</summary>
    [JsonPropertyName("usagePercent")] public double? UsagePercent { get; set; }
    /// <summary>上次抓到用量的時間（ISO 8601 字串，僅供紀錄）。</summary>
    [JsonPropertyName("usageUpdatedAt")] public string? UsageUpdatedAt { get; set; }
}

public sealed class AppSettings
{
    [JsonPropertyName("eggs")] public List<EggConfig> Eggs { get; set; } = new();
    [JsonPropertyName("layout")] public string Layout { get; set; } = "sidebar";
    [JsonPropertyName("sidebarDefaultApplied")] public bool SidebarDefaultApplied { get; set; }
    [JsonPropertyName("windowX")] public int? WindowX { get; set; }
    [JsonPropertyName("windowY")] public int? WindowY { get; set; }
    [JsonPropertyName("windowWidth")] public int WindowWidth { get; set; } = 1600;
    [JsonPropertyName("windowHeight")] public int WindowHeight { get; set; } = 950;
    [JsonPropertyName("maximized")] public bool Maximized { get; set; }
    [JsonPropertyName("splitRatio")] public double SplitRatio { get; set; } = 0.5;
    [JsonPropertyName("sidebarWidth")] public int SidebarWidth { get; set; } = 250;
    [JsonPropertyName("selectedEggId")] public string SelectedEggId { get; set; } = "";
    /// <summary>介面語言："auto"（跟隨系統）/ "zh-TW" / "en" / "ja"。舊設定檔沒有這欄位時預設 auto。</summary>
    [JsonPropertyName("language")] public string Language { get; set; } = "auto";
    /// <summary>Muse 用量長條總開關（上方控制列「設定」選單）：預設開，
    /// 開啟程式時自動抓每個 Muse 帳號的用量；關閉後完全不抓。</summary>
    [JsonPropertyName("usageBarEnabled")] public bool UsageBarEnabled { get; set; } = true;
    /// <summary>各家用量長條獨立開關（控制列「設定」選單，一家一個）。
    /// 沒記錄過的服務跟隨舊總開關的值，舊設定檔升級後行為不變。</summary>
    [JsonPropertyName("usageSwitches")]
    public Dictionary<string, bool> UsageSwitches { get; set; } = new();

    public bool IsUsageEnabled(string providerName) =>
        UsageSwitches.TryGetValue(providerName, out var on) ? on : UsageBarEnabled;

    public void SetUsageEnabled(string providerName, bool on) =>
        UsageSwitches[providerName] = on;

    public static AppSettings CreateDefault() => new()
    {
        Eggs = new List<EggConfig>
        {
            new() { Id = "muse-1", Name = L.Get("default.egg1"), Color = "#F2994A", Url = "https://muse.ai" },
            new() { Id = "muse-2", Name = L.Get("default.egg2"), Color = "#9AA5B1", Url = "https://muse.ai" },
        },
        Layout = "sidebar",
        SidebarDefaultApplied = true,
    };
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>讀設定。檔案不存在回傳預設；內容壞掉時把原檔改名備份後回傳預設，並在 error 帶回訊息。</summary>
    public static AppSettings Load(string path, out string? error)
    {
        error = null;
        try
        {
            if (!File.Exists(path)) return AppSettings.CreateDefault();
            string text = File.ReadAllText(path);
            var settings = JsonSerializer.Deserialize<AppSettings>(text, JsonOptions);
            if (settings == null || settings.Eggs == null || settings.Eggs.Count == 0)
                throw new InvalidDataException(L.Get("core.eggsEmpty"));
            // 基本消毒：id 只允許英數字、-、_，避免路徑穿越；缺漏欄位補預設。
            var seen = new HashSet<string>();
            foreach (var egg in settings.Eggs)
            {
                egg.Id = SanitizeId(egg.Id);
                if (egg.Id.Length == 0 || !seen.Add(egg.Id))
                    egg.Id = EggIdentity.NewId(seen);
                if (string.IsNullOrWhiteSpace(egg.Name)) egg.Name = egg.Id;
                if (string.IsNullOrWhiteSpace(egg.Color)) egg.Color = EggIdentity.NextColor(settings.Eggs);
                if (string.IsNullOrWhiteSpace(egg.Url) ||
                    !(egg.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                      egg.Url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
                    egg.Url = "https://muse.ai";
                if (egg.UsagePercent is double up &&
                    (double.IsNaN(up) || double.IsInfinity(up)))
                    egg.UsagePercent = null;
                else if (egg.UsagePercent is double up2)
                    egg.UsagePercent = Math.Clamp(up2, 0, 100);
            }
            if (settings.Layout is not ("auto" or "columns" or "rows" or "grid" or "sidebar"))
                settings.Layout = "sidebar";
            // 一次性遷移：舊版預設「自動」改成大小框側欄；之後使用者自己切回自動不會再被改。
            if (!settings.SidebarDefaultApplied)
            {
                if (settings.Layout == "auto") settings.Layout = "sidebar";
                settings.SidebarDefaultApplied = true;
            }
            if (double.IsNaN(settings.SplitRatio) || double.IsInfinity(settings.SplitRatio))
                settings.SplitRatio = 0.5;
            settings.SplitRatio = Math.Clamp(settings.SplitRatio, 0.15, 0.85);
            settings.SidebarWidth = Math.Clamp(settings.SidebarWidth, 200, 420);
            settings.SelectedEggId = SanitizeId(settings.SelectedEggId);
            if (settings.Language is not ("auto" or "zh-TW" or "en" or "ja"))
                settings.Language = "auto";
            return settings;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            try
            {
                if (File.Exists(path))
                {
                    string backup = path + ".corrupt-" + DateTime.Now.ToString("yyyyMMddHHmmss");
                    File.Copy(path, backup, overwrite: false);
                }
            }
            catch { /* 備份失敗不擋啟動 */ }
            return AppSettings.CreateDefault();
        }
    }

    public static void Save(string path, AppSettings settings)
    {
        string text = JsonSerializer.Serialize(settings, JsonOptions);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, overwrite: true);
    }

    public static string SanitizeId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return "";
        var chars = new List<char>();
        foreach (char c in id.Trim())
        {
            if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                (c >= '0' && c <= '9') || c == '-' || c == '_')
                chars.Add(char.ToLowerInvariant(c));
        }
        string result = new string(chars.ToArray());
        if (result.Length > 40) result = result.Substring(0, 40);
        return result;
    }
}

public static class EggIdentity
{
    private static readonly string[] Palette =
    {
        "#F2994A", // 橘
        "#9AA5B1", // 銀灰
        "#8B5E34", // 棕
        "#56CCF2", // 天藍
        "#BB6BD9", // 紫
        "#27AE60", // 綠
        "#EB5757", // 紅
        "#F2C94C", // 黃
    };

    public static string NextColor(IReadOnlyList<EggConfig> existing)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in existing) used.Add(e.Color ?? "");
        foreach (string c in Palette)
            if (!used.Contains(c)) return c;
        return Palette[existing.Count % Palette.Length];
    }

    public static string NewId(HashSet<string>? existingIds = null)
    {
        string id;
        do
        {
            id = "egg-" + Guid.NewGuid().ToString("N").Substring(0, 8);
        } while (existingIds != null && existingIds.Contains(id));
        existingIds?.Add(id);
        return id;
    }
}

/// <summary>版型計算：回傳每格的相對座標（0..1）。</summary>
public static class LayoutCalculator
{
    public readonly record struct Cell(double X, double Y, double Width, double Height);

    public static List<Cell> Compute(int count, string mode, double splitRatio = 0.5)
    {
        double ratio = double.IsNaN(splitRatio) || double.IsInfinity(splitRatio)
            ? 0.5 : Math.Clamp(splitRatio, 0.15, 0.85);
        var cells = new List<Cell>();
        if (count <= 0) return cells;
        if (count == 1)
        {
            cells.Add(new Cell(0, 0, 1, 1));
            return cells;
        }

        switch (mode)
        {
            case "columns": // 左右：一列多欄；兩欄時左欄寬度由可拖拉分隔比例決定
                if (count == 2)
                {
                    cells.Add(new Cell(0, 0, ratio, 1));
                    cells.Add(new Cell(ratio, 0, 1 - ratio, 1));
                    return cells;
                }
                for (int i = 0; i < count; i++)
                    cells.Add(new Cell((double)i / count, 0, 1.0 / count, 1));
                return cells;

            case "rows": // 上下：一欄多列
                for (int i = 0; i < count; i++)
                    cells.Add(new Cell(0, (double)i / count, 1, 1.0 / count));
                return cells;

            case "grid":
                return Grid(count);

            default: // auto
                if (count == 2) return Compute(count, "columns", ratio);
                if (count == 3)
                {
                    // 左大、右上下；左欄寬度由可拖拉分隔比例決定
                    cells.Add(new Cell(0, 0, ratio, 1));
                    cells.Add(new Cell(ratio, 0, 1 - ratio, 0.5));
                    cells.Add(new Cell(ratio, 0.5, 1 - ratio, 0.5));
                    return cells;
                }
                return Grid(count);
        }
    }

    private static List<Cell> Grid(int count)
    {
        int cols = (int)Math.Ceiling(Math.Sqrt(count));
        int rows = (int)Math.Ceiling((double)count / cols);
        var cells = new List<Cell>();
        for (int i = 0; i < count; i++)
        {
            int col = i % cols;
            int row = i / cols;
            // 最後一列若沒填滿，讓該列的格子平均拉寬，不留空格
            int inThisRow = Math.Min(cols, count - row * cols);
            double w = 1.0 / inThisRow;
            cells.Add(new Cell(col * w, (double)row / rows, w, 1.0 / rows));
        }
        return cells;
    }
}

/// <summary>判斷彈窗是不是登入流程（要在同一隻蛋的 profile 內開），還是一般外部連結。</summary>
public static class LinkClassifier
{
    private static readonly string[] LoginHosts =
    {
        "muse.ai",
        "meta.com", "facebook.com", "instagram.com",
        "accounts.google.com",
        "login.microsoftonline.com", "login.live.com",
        "appleid.apple.com",
        "grok.com", "x.ai", "x.com", "twitter.com",
        "chatgpt.com", "openai.com", "claude.ai", "anthropic.com",
        "gemini.google.com", "deepseek.com", "microsoft.com", "live.com",
        "perplexity.ai", "meta.ai", "kimi.com", "qwen.ai", "doubao.com",
    };

    public static bool IsLoginFlow(Uri uri)
    {
        string host = uri.Host.ToLowerInvariant();
        foreach (string h in LoginHosts)
        {
            if (host == h || host.EndsWith("." + h, StringComparison.Ordinal))
                return true;
        }
        string path = uri.AbsolutePath.ToLowerInvariant();
        return path.Contains("/oauth") || path.Contains("/login") ||
               path.Contains("/auth") || host.StartsWith("login.") ||
               host.StartsWith("auth.") || host.StartsWith("accounts.");
    }
}

