// Muse 用量長條模組（獨立檔案，用總開關限制）。
//
// 開關規則：上方控制列「設定」選單有一個總開關（AppSettings.UsageBarEnabled，
// 預設開）。開啟時，每次開啟程式會自動抓每個 Muse 帳號的用量；
// 關閉時本模組完全不執行任何腳本。其他服務永遠不抓。
//
// 抓取範圍：只在 Muse 訂閱／用量／設定頁執行腳本，腳本只回傳
// 「百分比數字＋附近有沒有關鍵字」的候選，不回傳頁面文字、不讀對話、不外送。
// 挑不準就回傳 null，不亂猜。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace AISplitShell;

public static class UsageParser
{
    /// <param name="Percent">百分比數字 0–100。</param>
    /// <param name="Weekly">附近有每週／weekly 字樣。</param>
    /// <param name="Keyword">附近有用量／額度／limit 等字樣。</param>
    /// <param name="Extra">附近有額外／extra 字樣（額外符元，不是週額度）。</param>
    /// <param name="Remaining">附近有剩下／remaining 字樣（剩餘量，不是已用量）。</param>
    public readonly record struct Candidate(
        double Percent, bool Weekly, bool Keyword, bool Extra, bool Remaining);

    /// <summary>開關實際狀態：總開關開、而且有對應服務的抓取模組才抓。</summary>
    public static bool EffectiveWatch(EggConfig egg, bool globalEnabled) =>
        globalEnabled && UsageProviders.ForUrl(egg.Url) != null;

    public static double? Choose(IReadOnlyList<Candidate> candidates)
    {
        var usable = new List<Candidate>();
        foreach (var c in candidates)
        {
            if (double.IsNaN(c.Percent) || double.IsInfinity(c.Percent)) continue;
            if (c.Percent < 0 || c.Percent > 100) continue;
            if (c.Extra || c.Remaining) continue;
            usable.Add(c);
        }
        // 只認每週額度：實測設定頁還有其他百分比（滑桿、上下文等），
        // 沒有每週字樣的數字寧可不顯示，也不抓錯（曾抓到 57% 誤報）。
        var weekly = usable.Where(c => c.Weekly && c.Keyword)
            .Select(c => c.Percent).Distinct().ToList();
        return weekly.Count == 1 ? weekly[0] : null;
    }

    public static bool IsMuseHost(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && IsMuseHost(uri);

    public static bool IsMuseHost(Uri uri)
    {
        string host = uri.Host.ToLowerInvariant();
        return host == "muse.ai" || host.EndsWith(".muse.ai", StringComparison.Ordinal);
    }

    /// <summary>只在 Muse 的訂閱／用量／設定類頁面抓百分比，對話頁不抓。</summary>
    public static bool IsMuseUsagePage(Uri uri)
    {
        if (!IsMuseHost(uri)) return false;
        string path = uri.AbsolutePath.ToLowerInvariant();
        return path.Contains("subscription") || path.Contains("usage") ||
               path.Contains("billing") || path.Contains("plan") ||
               path.Contains("settings");
    }

    public static string FormatPercent(double percent)
    {
        double p = Math.Clamp(percent, 0, 100);
        return p == Math.Floor(p)
            ? ((int)p).ToString(CultureInfo.InvariantCulture) + "%"
            : p.ToString("0.0", CultureInfo.InvariantCulture) + "%";
    }
}

/// <summary>
/// 一家服務的用量抓取模組（各家 AI 照規格交付，蛋蛋在此登記統合）。
/// 新增一家：在這裡加一個 Provider，並在 ForUrl 加主機判斷即可，
/// 卡片長條、總開關、背景抓取都不用改。
/// </summary>
public sealed class UsageProvider
{
    public required string Name { get; init; }
    public required string UsagePageUrl { get; init; }
    /// <summary>背景抓取依序嘗試的網址（用量入口不確定時多試幾個）。</summary>
    public string[]? UsagePageUrls { get; init; }
    /// <summary>背景頁面載入後先執行的開啟腳本（例如點開設定彈出視窗）。</summary>
    public string? OpenScript { get; init; }
    /// <summary>可見格子在任何頁面都可檢查（腳本自己認用量區塊）。</summary>
    public bool VisibleCheckAnyPage { get; init; }
    public required string Script { get; init; }
    public required Func<Uri, bool> IsUsagePage { get; init; }
    public required Func<IReadOnlyList<UsageParser.Candidate>, double?> Choose { get; init; }
}

public static class UsageProviders
{
    private static readonly UsageProvider Muse = new()
    {
        Name = "Muse",
        // 實測用量在「設定 > 一般」彈出視窗（免費方案每週上限已使用%），
        // 訂閱頁幾乎沒文字；依序試設定頁幾個可能網址，最後才試訂閱頁。
        UsagePageUrl = "https://muse.ai/settings/general",
        UsagePageUrls = new[]
        {
            "https://muse.ai/settings/general",
            "https://muse.ai/settings",
            "https://muse.ai/",
        },
        // 用量在「設定 > 一般」彈出視窗裡，網址不變；
        // 背景頁面載入後點開設定，再抓使用量區塊。
        OpenScript = UsageWatcher.OpenSettingsScript,
        VisibleCheckAnyPage = true,
        Script = UsageWatcher.Script,
        IsUsagePage = UsageParser.IsMuseUsagePage,
        Choose = UsageParser.Choose,
    };

    private static readonly UsageProvider Gemini = new()
    {
        Name = "Gemini",
        UsagePageUrl = GeminiUsageParser.UsagePageUrl,
        Script = GeminiUsageParser.Script,
        IsUsagePage = GeminiUsageParser.IsUsagePage,
        Choose = candidates => GeminiUsageParser.Choose(
            ConvertAll(candidates,
                c => new GeminiUsageParser.Candidate(
                    c.Percent, c.Weekly, c.Keyword, c.Extra, c.Remaining))),
    };

    private static readonly UsageProvider Grok = new()
    {
        Name = "Grok",
        UsagePageUrl = GrokUsageParser.UsagePageUrl,
        // 使用情況是彈出面板；腳本自己只讀那個面板
        VisibleCheckAnyPage = true,
        Script = GrokUsageParser.Script,
        IsUsagePage = GrokUsageParser.IsUsagePage,
        Choose = candidates => GrokUsageParser.Choose(
            ConvertAll(candidates,
                c => new GrokUsageParser.Candidate(
                    c.Percent, c.Weekly, c.Keyword, c.Extra, c.Remaining))),
    };

    private static readonly UsageProvider ChatGPT = new()
    {
        Name = "ChatGPT",
        UsagePageUrl = ChatGPTUsageParser.UsagePageUrl,
        Script = ChatGPTUsageParser.Script,
        IsUsagePage = ChatGPTUsageParser.IsUsagePage,
        Choose = candidates => ChatGPTUsageParser.Choose(
            ConvertAll(candidates,
                c => new ChatGPTUsageParser.Candidate(
                    c.Percent, c.Weekly, c.Keyword, c.Extra, c.Remaining))),
    };

    private static readonly UsageProvider Claude = new()
    {
        Name = "Claude",
        UsagePageUrl = ClaudeUsageParser.UsagePageUrl,
        Script = ClaudeUsageParser.Script,
        IsUsagePage = ClaudeUsageParser.IsUsagePage,
        Choose = candidates => ClaudeUsageParser.Choose(
            ConvertAll(candidates,
                c => new ClaudeUsageParser.Candidate(
                    c.Percent, c.Weekly, c.Keyword, c.Extra, c.Remaining))),
    };

    private static readonly UsageProvider Perplexity = new()
    {
        Name = "Perplexity",
        UsagePageUrl = PerplexityUsageParser.UsagePageUrl,
        Script = PerplexityUsageParser.Script,
        IsUsagePage = PerplexityUsageParser.IsUsagePage,
        Choose = candidates => PerplexityUsageParser.Choose(
            ConvertAll(candidates,
                c => new PerplexityUsageParser.Candidate(
                    c.Percent, c.Weekly, c.Keyword, c.Extra, c.Remaining))),
    };

    private static readonly UsageProvider Kimi = new()
    {
        Name = "Kimi",
        UsagePageUrl = KimiUsageParser.UsagePageUrl,
        Script = KimiUsageParser.Script,
        IsUsagePage = KimiUsageParser.IsUsagePage,
        Choose = candidates => KimiUsageParser.Choose(
            ConvertAll(candidates,
                c => new KimiUsageParser.Candidate(
                    c.Percent, c.Weekly, c.Keyword, c.Extra, c.Remaining))),
    };

    private static readonly UsageProvider GitHubCopilot = new()
    {
        Name = "GitHub Copilot",
        UsagePageUrl = GitHubCopilotUsageParser.UsagePageUrl,
        Script = GitHubCopilotUsageParser.Script,
        IsUsagePage = GitHubCopilotUsageParser.IsUsagePage,
        Choose = candidates => GitHubCopilotUsageParser.Choose(
            ConvertAll(candidates,
                c => new GitHubCopilotUsageParser.Candidate(
                    c.Percent, c.Weekly, c.Keyword, c.Extra, c.Remaining))),
    };

    private static List<T> ConvertAll<T>(
        IReadOnlyList<UsageParser.Candidate> candidates,
        Func<UsageParser.Candidate, T> convert)
    {
        var list = new List<T>();
        foreach (var c in candidates)
            list.Add(convert(c));
        return list;
    }

    /// <summary>全部已登記的抓取模組（設定選單逐家開關用）。</summary>
    public static IReadOnlyList<UsageProvider> All { get; } = new[]
    {
        Muse, Gemini, Grok, ChatGPT, Claude, Perplexity, Kimi, GitHubCopilot,
    };

    /// <summary>依帳號網址找抓取模組；沒有模組的服務回傳 null（不抓）。</summary>
    public static UsageProvider? ForUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
        if (UsageParser.IsMuseHost(uri)) return Muse;
        if (GeminiUsageParser.IsHost(uri)) return Gemini;
        if (GrokUsageParser.IsHost(uri)) return Grok;
        if (ChatGPTUsageParser.IsHost(uri)) return ChatGPT;
        if (ClaudeUsageParser.IsHost(uri)) return Claude;
        if (PerplexityUsageParser.IsHost(uri)) return Perplexity;
        if (KimiUsageParser.IsHost(uri)) return Kimi;
        if (GitHubCopilotUsageParser.IsHost(uri)) return GitHubCopilot;
        return null;
    }
}

/// <summary>
/// 用量抓取器：開關、節流、腳本、解析、寫回設定都收在這裡。
/// 不依賴 WinForms／WebView2，宿主只要提供「現在能不能抓」與「執行腳本」兩個委派，
/// 所以可見格子與啟動時背景抓取共用同一套邏輯，也可獨立測試。
/// </summary>
public sealed class UsageWatcher
{
    private readonly EggConfig _egg;
    private readonly Func<bool> _canCheckVisible;
    private readonly Func<string, Task<string>> _executeVisible;
    private readonly Action _onUpdated;
    private readonly Func<bool> _globalEnabled;
    private readonly UsageProvider? _provider;
    private string? _lastLogKey;
    private bool _checking;
    private DateTime _lastCheck = DateTime.MinValue;

    public UsageWatcher(EggConfig egg,
        Func<bool> canCheckVisible,
        Func<string, Task<string>> executeVisible,
        Action onUpdated,
        Func<bool> globalEnabled)
    {
        _egg = egg;
        _canCheckVisible = canCheckVisible;
        _executeVisible = executeVisible;
        _onUpdated = onUpdated;
        _globalEnabled = globalEnabled;
        _provider = UsageProviders.ForUrl(egg.Url);
    }

    public UsageProvider? Provider => _provider;

    public bool Enabled => _provider != null && _globalEnabled();

    /// <summary>檢查可見格子目前停的頁面（定時器與導航完成時呼叫）。</summary>
    public async Task CheckVisibleAsync(bool force = false)
    {
        if (!Enabled || _checking) return;
        if (!force && (DateTime.Now - _lastCheck).TotalSeconds < 4) return;
        if (!_canCheckVisible()) return;
        await RunAsync(_executeVisible);
    }

    /// <summary>
    /// 用宿主提供的執行器抓一次（啟動時背景用量頁用）。
    /// canCheck 由宿主確認該頁面確實是 Muse 用量頁才放行。
    /// 回傳有沒有抓到百分比。
    /// </summary>
    public async Task<bool> CheckWithAsync(
        Func<bool> canCheck, Func<string, Task<string>> execute)
    {
        if (!Enabled || _checking || !canCheck()) return false;
        return await RunAsync(execute);
    }

    private async Task<bool> RunAsync(Func<string, Task<string>> execute)
    {
        _checking = true;
        _lastCheck = DateTime.Now;
        try
        {
            string json = await execute(_provider!.Script);
            var candidates = ParseCandidates(json);
            double? percent = _provider.Choose(candidates);
            // 只在結果變化時記 log，避免可見頁面每 5 秒檢查灌爆檔案。
            string logKey = _provider.Name + "|" + (percent?.ToString("0.#") ?? "null");
            if (candidates.Count > 0 && logKey != _lastLogKey)
            {
                _lastLogKey = logKey;
                UsageDebugLog.Write(
                $"{_provider.Name} candidates={candidates.Count} " +
                $"[{string.Join(" ", candidates.Select(c =>
                    $"{c.Percent:0.#}{(c.Weekly ? "w" : "")}{(c.Keyword ? "k" : "")}" +
                    $"{(c.Extra ? "x" : "")}{(c.Remaining ? "r" : "")}"))}] " +
                $"chosen={(percent?.ToString("0.#") ?? "null")}");
            }
            if (percent is not double pct) return false;
            if (_egg.UsagePercent == null ||
                Math.Abs(_egg.UsagePercent.Value - pct) > 0.001)
            {
                _egg.UsagePercent = pct;
                _egg.UsageUpdatedAt = DateTimeOffset.Now.ToString("o");
                _onUpdated();
            }
            return true;
        }
        catch (Exception ex)
        {
            // 頁面跳轉中抓不到就等下一次，不打擾使用者。
            UsageDebugLog.Write($"{_provider?.Name} error={ex.GetType().Name}");
            return false;
        }
        finally { _checking = false; }
    }

    public static List<UsageParser.Candidate> ParseCandidates(string json)
    {
        var candidates = new List<UsageParser.Candidate>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return candidates;
        foreach (var el in doc.RootElement.EnumerateArray())
        {
            if (!el.TryGetProperty("p", out var pEl) ||
                pEl.ValueKind != JsonValueKind.Number) continue;
            bool Flag(string name) =>
                el.TryGetProperty(name, out var v) &&
                v.ValueKind == JsonValueKind.True;
            candidates.Add(new UsageParser.Candidate(
                pEl.GetDouble(), Flag("w"), Flag("k"), Flag("x"), Flag("r")));
        }
        return candidates;
    }

    // 只回傳百分比數字與關鍵字旗標，頁面文字不離開 WebView。
    // 實測畫面（2027-01-01）：設定 > 一般 > 使用量，
    // 「免費方案／每週上限會於…重設／已使用 23%」與「額外符元／已使用 2%」。
    // 只認每週上限附近的已使用百分比，額外符元排除。
    public const string Script = @"(() => {
      try {
        const weekly = /^(每週上限|每周上限|weekly (usage )?limit)/i;
        const extra = /^(額外|额外|extra|additional)/i;
        const used = /已使用|已用|used/i;
        // 只讀含「每週上限」的彈出視窗；沒有視窗時，只有設定／訂閱／用量頁才讀頁面。
        // 對話頁絕對不讀，避免把聊天裡的百分比當成用量。
        const has = e => (e.innerText || '').split('\n').some(s => weekly.test(s.trim()));
        let root = Array.from(document.querySelectorAll('[role=dialog],[aria-modal=true]')).find(has);
        if (!root && /^\/(settings|subscriptions?|usage|billing)(\/|$)/i.test(location.pathname))
          root = document.querySelector('main') || document.body;
        if (!root) return [];
        const lines = (root.innerText || '').split('\n').map(s => s.trim()).filter(Boolean);
        const out = [];
        let section = null;  // 只看百分比「上面」最近的標題，不看下面
        for (let i = 0; i < lines.length; i++) {
          const line = lines[i];
          if (weekly.test(line)) section = 'weekly';
          else if (extra.test(line)) section = 'extra';
          for (const m of line.matchAll(/(\d+(?:\.\d+)?)\s*%/g)) {
            const p = parseFloat(m[1]);
            if (!(p >= 0 && p <= 100) || out.length >= 20) continue;
            out.push({ p: p,
              w: section === 'weekly',
              k: used.test(line) || used.test(lines[i - 1] || ''),
              x: section === 'extra',
              r: /剩下|剩餘|剩余|remaining|left/i.test(line) });
          }
        }
        return out;
      } catch (e) { return []; }
    })()";

    // 點開設定彈出視窗（只點設定入口與「一般」，不送出任何表單）。
    public const string OpenSettingsScript = @"(() => {
      try {
        const els = Array.from(document.querySelectorAll(
          'button, a, [role=button], [role=menuitem]'));
        const label = e => ((e.getAttribute('aria-label') || '') + ' ' +
          (e.innerText || '')).trim();
        const settings = els.find(e => /^(設定|Settings)$/.test(label(e)) ||
          /設定|Settings/.test(e.getAttribute('aria-label') || ''));
        if (settings) settings.click();
        // 用量在「設定 > 一般」：等視窗畫出來再點「一般」分頁，只比對完全相同的標籤
        if (settings) setTimeout(() => {
          const box = document.querySelector('[role=dialog],[aria-modal=true]') || document;
          const general = Array.from(box.querySelectorAll(
            'button, a, [role=button], [role=menuitem], [role=tab]'))
            .find(e => /^(一般|General)$/.test((e.innerText || '').trim()));
          if (general) general.click();
        }, 800);
        return settings ? 'clicked' : 'not-found';
      } catch (e) { return 'error'; }
    })()";
}

/// <summary>
/// 用量抓取除錯紀錄：寫在程式旁邊的 usage-debug.log，只記服務名、
/// 頁面路徑、百分比數字與旗標，不記頁面文字、帳號或對話內容。
/// 抓不到時把這個檔案給開發者看，就知道卡在哪一步。
/// </summary>
public static class UsageDebugLog
{
    private static readonly object Gate = new();

    public static void Write(string line)
    {
        try
        {
            lock (Gate)
            {
                string path = Path.Combine(
                    AppContext.BaseDirectory, "usage-debug.log");
                File.AppendAllText(path,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}");
            }
        }
        catch { /* 紀錄失敗不影響抓取 */ }
    }
}
