// Grok 用量抓取模組（ChatGPT 代寫版，取代 Grok 原稿；蛋蛋統合時修正一處）：
// 腳本改回傳陣列本身（原稿回傳 JSON 字串包錯一層，ChatGPT 自己那份也犯過）。
// 資料已查證（2027-01-01 對照 xAI 官方 FAQ docs.grok.com）：
// 2026 年 6 月起付費方案改為整體每週用量池，Settings → Usage 顯示
// 已使用百分比、各產品拆分（API／Build／Chat／圖影／Voice）、
// 每週重置時間與 Extra Usage Credits 餘額。故只認整體每週額度，
// 產品拆分值不當總用量；用量頁網址 /settings/usage。
// 【未實證】頁面實際文字與 DOM 結構還沒實機驗證，抓不到顯示「—%」。
// Grok（xAI）用量長條抓取模組
// 依 AISplitShell 分屏器規格撰寫；只讀取 Grok 設定中的 Usage 頁面。

using System;
using System.Collections.Generic;
using System.Linq;

namespace AISplitShell;

public static class GrokUsageParser
{
    // 腳本回傳的百分比與語意旗標。
    public readonly record struct Candidate(
        double Percent, bool Weekly, bool Keyword, bool Extra, bool Remaining);

    /// <summary>
    /// 從候選值挑出帳號「整體每週用量池」的已使用百分比。
    /// Grok Usage 頁會同時顯示整體 Weekly Limit、各產品拆分百分比及額外點數。
    /// Weekly 旗標只應由整體每週額度標題附近的百分比設定；
    /// Chat／Imagine／Build 等產品拆分值不得取代整體長條。
    /// </summary>
    public static double? Choose(IReadOnlyList<Candidate> candidates)
    {
        if (candidates is null || candidates.Count == 0)
            return null;

        var valid = candidates
            .Where(c =>
                double.IsFinite(c.Percent) &&
                c.Percent >= 0 && c.Percent <= 100 &&
                c.Keyword &&
                !c.Extra)
            .Select(c => new
            {
                Used = Math.Clamp(c.Remaining ? 100.0 - c.Percent : c.Percent, 0.0, 100.0),
                c.Weekly
            })
            .ToList();

        if (valid.Count == 0)
            return null;

        // 優先認整體每週額度。實測頁面（2027-01-01 截圖）標題是「每週上限」，
        // 主數字「41% 已使用」與產品拆分「對話 41%」並列；若標題沒被腳本
        // 連到主數字，退回「所有額度候選數值一致才可信」，拆分值不同就回 null。
        var overallWeekly = valid.Where(c => c.Weekly).ToList();
        if (overallWeekly.Count == 0)
            overallWeekly = valid;

        // 同一數字可能因 DOM 巢狀節點重複出現，容許極小的浮點差異。
        var distinct = new List<double>();
        foreach (var item in overallWeekly)
        {
            if (!distinct.Any(value => Math.Abs(value - item.Used) < 0.05))
                distinct.Add(item.Used);
        }

        // 若整體每週額度區塊附近有互相矛盾的值，不任意挑選。
        if (distinct.Count != 1)
            return null;

        return Math.Round(distinct[0], 1, MidpointRounding.AwayFromZero);
    }

    // 僅接受 Grok 正式網站 HTTPS 主機。
    public static bool IsHost(Uri uri)
    {
        if (uri is null || !uri.IsAbsoluteUri || uri.Scheme != Uri.UriSchemeHttps)
            return false;

        return string.Equals(uri.Host, "grok.com", StringComparison.OrdinalIgnoreCase);
    }

    // 只允許 Grok Settings > Usage 頁面；一般聊天頁與其他設定頁不執行。
    public static bool IsUsagePage(Uri uri)
    {
        if (!IsHost(uri))
            return false;

        var path = uri.AbsolutePath.TrimEnd('/');
        if (string.Equals(path, "/settings/usage", StringComparison.OrdinalIgnoreCase))
            return true;
        // 使用情況是蓋在首頁上的面板：grok.com/?_s=usage
        return path == "" && uri.Query.TrimStart('?').Split('&').Contains("_s=usage");
    }

    // xAI 官方說明指定從 Settings → Usage 查看整體使用百分比、
    // 各產品拆分、每週重置時間及 Extra Usage Credits 餘額。
    public const string UsagePageUrl = "https://grok.com/?_s=usage";

    // 僅能在 IsUsagePage(uri) 為 true 時執行。
    // 腳本只回傳百分比及旗標，不回傳頁面文字或帳號資料。
    public const string Script = @"(() => {
  const weekly = /^(weekly (supergrok )?(usage )?limit|每週(使用)?(上限|額度|用量)|每周(使用)?(上限|额度|用量))/i;
  const extra = /^(extra usage|extra credits|額外使用|额外使用|monthly spend)/i;
  const used = /已使用|\bused\b/i;
  const left = /remaining|\bleft\b|剩餘|剩余/i;
  // 只讀含「每週上限」的彈出視窗；沒有視窗時只讀 /settings/usage。對話內容絕對不讀。
  const has = e => (e.innerText || '').split('\n').some(s => weekly.test(s.trim()));
  let root = Array.from(document.querySelectorAll('[role=dialog],[aria-modal=true]')).find(has);
  if (!root && location.pathname.replace(/\/+$/, '') === '/settings/usage')
    root = document.querySelector('main') || document.body;
  if (!root) return [];
  const lines = (root.innerText || '').split('\n').map(s => s.trim()).filter(Boolean);
  const out = [];
  let inWeekly = false;
  for (let i = 0; i < lines.length; i++) {
    if (weekly.test(lines[i])) inWeekly = true;
    else if (extra.test(lines[i])) inWeekly = false;
    const m = inWeekly && lines[i].match(/(\d+(?:\.\d+)?)\s*%/);
    if (!m) continue;
    // 主數字旁邊一定有「已使用」或「剩餘」；產品拆分（如「對話 46%」）沒有，不回傳
    const near = lines[i] + ' ' + (/%$/.test(lines[i]) ? (lines[i + 1] || '') : '');
    const isUsed = used.test(near), isLeft = left.test(near);
    const p = Number(m[1]);
    if ((!isUsed && !isLeft) || p > 100 || out.length >= 20) continue;
    out.push({ p: p, w: true, k: true, x: false, r: isLeft });
  }
  return out;
})()";
}
