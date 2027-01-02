// GitHub Copilot 用量抓取模組（Claude 查證官方文件後交付，蛋蛋統合未改邏輯）：
// 注意這是 GitHub Copilot（github.com），不是分屏器預設的 Microsoft Copilot
// （copilot.microsoft.com，官方沒給網頁用量頁，不寫）。每月 AI credits。
// 【未實證】百分比實際文字與位置；頁面若只顯示次數不顯示百分比，會顯示「—%」。
using System;
using System.Collections.Generic;
using System.Linq;

namespace AISplitShell;

// GitHub Copilot（不是 Microsoft Copilot）：本期 AI credits，「每月」1 日重置。
public static class GitHubCopilotUsageParser
{
    public readonly record struct Candidate(
        double Percent, bool Weekly, bool Keyword, bool Extra, bool Remaining);

    // 回傳「已使用量」。頁面只寫剩餘量時用 100 − 剩餘換算；
    // 同時有兩種寫法必須互相吻合，否則視為挑不準回 null。
    public static double? Choose(IReadOnlyList<Candidate> candidates)
    {
        if (candidates is null) return null;
        var main = candidates
            .Where(c => c.Keyword && !c.Extra)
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
        uri.Host is "github.com";

    // 只准用量頁，對話頁一律 false
    public static bool IsUsagePage(Uri uri) =>
        IsHost(uri) && uri.AbsolutePath.TrimEnd('/') == "/settings/copilot";

    public const string UsagePageUrl = "https://github.com/settings/copilot";

    // 回傳 [] 時呼叫端隔 1 秒重試（最多約 15 次）
    public const string Script = @"(() => {
  if (location.protocol !== 'https:' || !/^(github\.com)$/.test(location.hostname)) return [];
  if (location.pathname.replace(/\/+$/, '') !== '/settings/copilot') return [];
  const main = /^(usage( this cycle)?$|ai credits|included (ai )?credits|monthly limit|premium requests)/i;      // 主額度區塊的標題
  const other = /^(additional|extra|budget|code completions|inline suggestions|chat messages|features|models|privacy)/i;    // 其他區塊：裡面的百分比都不算主額度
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
    else if (main.test(line)) { section = 'main'; dir = 'used'; }
    const here = left.test(line) ? 'left' : used.test(line) ? 'used' : null;
    const found = Array.from(line.matchAll(/(\d{1,3}(?:\.\d+)?)\s*[%％]/g));
    if (found.length === 0) { if (here) dir = here; continue; }
    const d = here || dir;
    if (!d) continue;   // 分不出已用或剩餘就不回傳，不猜
    for (const m of found) {
      const p = Number(m[1]);
      if (p > 100 || out.length >= 20) continue;
      out.push({ p: p, w: false, k: section !== null, x: section !== 'main', r: d === 'left' });
    }
  }
  return out;
})()";
}
