// Perplexity 用量抓取模組（Claude 查證官方說明後交付，蛋蛋統合未改邏輯）：
// Pro 方案 Computer 每週額度，官方頁顯示剩餘百分比，換算已用量。
// 【未實證】實際 DOM 排版與中文用字。
using System;
using System.Collections.Generic;
using System.Linq;

namespace AISplitShell;

// Perplexity：Pro 方案內含的 Computer「每週」額度。官方頁面顯示剩餘百分比。不含一般搜尋與點數。
public static class PerplexityUsageParser
{
    public readonly record struct Candidate(
        double Percent, bool Weekly, bool Keyword, bool Extra, bool Remaining);

    // 回傳「已使用量」。頁面只寫剩餘量時用 100 − 剩餘換算；
    // 同時有兩種寫法必須互相吻合，否則視為挑不準回 null。
    public static double? Choose(IReadOnlyList<Candidate> candidates)
    {
        if (candidates is null) return null;
        var main = candidates
            .Where(c => c.Keyword && !c.Extra && c.Weekly)
            .Where(c => c.Percent >= 0 && c.Percent <= 100)
            .ToList();
        var used = main.Where(c => !c.Remaining).Select(c => c.Percent).Distinct().ToList();
        var left = main.Where(c => c.Remaining).Select(c => c.Percent).Distinct().ToList();
        if (used.Count > 1 || left.Count > 1) return null;
        if (used.Count == 1)
            return left.Count == 0 || Math.Abs(used[0] + left[0] - 100) < 0.01 ? used[0] : null;
        return left.Count == 1 ? Math.Round(100 - left[0], 2) : null;
    }

    public static bool IsHost(Uri uri) =>
        uri is { IsAbsoluteUri: true } && uri.Scheme == Uri.UriSchemeHttps &&
        uri.Host is "www.perplexity.ai" or "perplexity.ai";

    // 只准用量頁，對話頁一律 false
    public static bool IsUsagePage(Uri uri) =>
        IsHost(uri) && uri.AbsolutePath.TrimEnd('/') == "/account/usage";

    public const string UsagePageUrl = "https://www.perplexity.ai/account/usage";

    // 回傳 [] 時呼叫端隔 1 秒重試（最多約 15 次）
    public const string Script = @"(() => {
  if (location.protocol !== 'https:' || !/^(www\.perplexity\.ai|perplexity\.ai)$/.test(location.hostname)) return [];
  if (location.pathname.replace(/\/+$/, '') !== '/account/usage') return [];
  const main = /^(included in pro|weekly limit|(Pro )?内含|(Pro )?內含|每週(限制|上限|額度)|每周(限制|上限|额度))/i;      // 主額度區塊的標題
  const other = /^(credits?\b|credit usage|auto-?refill|usage (by|breakdown)|点数|點數|积分|額外|额外)/i;    // 其他區塊：裡面的百分比都不算主額度
  const left = /remaining|\bleft\b|剩余|剩餘|剩下|余额|餘額|残り/i;
  const used = /\bused\b|consumed|已使用|已用|使用済/i;
  // 優先讀含主標題的彈出視窗，否則只讀 main；絕不讀整個 body
  const has = e => e.innerText.split('\n').some(s => main.test(s.trim()));
  const root = Array.from(document.querySelectorAll('[role=dialog]')).find(has)
    || document.querySelector('main');
  if (!root) return [];
  const out = [];
  let section = null, dir = null;
  for (const raw of root.innerText.split('\n')) {
    const line = raw.trim();
    if (!line) continue;
    if (other.test(line)) { section = 'other'; dir = null; }
    else if (main.test(line)) { section = 'main'; dir = null; }
    const here = left.test(line) ? 'left' : used.test(line) ? 'used' : null;
    const found = Array.from(line.matchAll(/(\d{1,3}(?:\.\d+)?)\s*[%％]/g));
    if (found.length === 0) { if (here) dir = here; continue; }
    const d = here || dir;
    if (!d) continue;   // 分不出已用或剩餘就不回傳，不猜
    for (const m of found) {
      const p = Number(m[1]);
      if (p > 100 || out.length >= 20) continue;
      out.push({ p: p, w: section === 'main', k: section !== null, x: section !== 'main', r: d === 'left' });
    }
  }
  return out;
})()";
}
