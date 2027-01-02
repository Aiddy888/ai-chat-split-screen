// Kimi 用量抓取模組（Claude 查證後交付，蛋蛋統合未改邏輯）：
// 會員每月額度，官方說明訂閱頁顯示剩餘百分比；網址來源為錯誤訊息與使用者文章。
// 【未實證】標題用字、版面、國際站 kimi.ai 不收。
using System;
using System.Collections.Generic;
using System.Linq;

namespace AISplitShell;

// Kimi：會員共享額度池，按「每月訂閱週期」刷新（不是每週）。不含 Kimi Code 的 5 小時／7 天限制與額外用量包。
public static class KimiUsageParser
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
        uri.Host is "www.kimi.com" or "kimi.com";

    // 只准用量頁，對話頁一律 false
    public static bool IsUsagePage(Uri uri) =>
        IsHost(uri) && uri.AbsolutePath.TrimEnd('/') == "/membership/subscription";

    public const string UsagePageUrl = "https://www.kimi.com/membership/subscription?tab=quota";

    // 回傳 [] 時呼叫端隔 1 秒重試（最多約 15 次）
    public const string Script = @"(() => {
  if (location.protocol !== 'https:' || !/^(www\.kimi\.com|kimi\.com)$/.test(location.hostname)) return [];
  if (location.pathname.replace(/\/+$/, '') !== '/membership/subscription') return [];
  const main = /^(我的额度|我的額度|月额度|月額度|本月(额度|額度|用量)|(当前)?额度余额|剩余额度|剩餘額度|my quota|monthly (usage|quota|credits?)|(remaining|current) (credits?|credit balance))/i;      // 主額度區塊的標題
  const other = /^(kimi code|code |5\s*(小时|小時|-?hour)|7\s*(天|-?day)|周(用量|限额|额度)|週(用量|限額|額度)|weekly|extra usage|额外|額外|(使用|用量|消耗)(明细|明細|记录|記錄)|usage (details|records|history))/i;    // 其他區塊：裡面的百分比都不算主額度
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
      out.push({ p: p, w: false, k: section !== null, x: section !== 'main', r: d === 'left' });
    }
  }
  return out;
})()";
}
