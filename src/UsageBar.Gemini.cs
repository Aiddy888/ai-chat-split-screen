// Gemini 用量抓取模組（Gemini 依規格交付，蛋蛋統合時修正三處）：
// 1. 補上 using（原稿缺 System／Collections／Linq，編不過）。
// 2. 腳本改回傳陣列本身（原稿回傳 JSON 字串，會被 WebView2 再包一層）。
// 3. 主機收窄為 gemini.google.com，拿掉 one.google.com 與 AI Studio：
//    Google One 頁面上的百分比多半是儲存空間用量，不是 Gemini 用量，
//    抓錯比不抓更糟；關鍵字也拿掉 storage／儲存空間。
// 【未實證】Gemini 網頁版沒有獨立的純用量頁，用量頁網址與頁面文字格式
// 都還沒實機驗證；抓不到就顯示「—%」，等實測截圖再對格式。
using System;
using System.Collections.Generic;
using System.Linq;

namespace AISplitShell;

public static class GeminiUsageParser
{
    // 候選：腳本回傳的百分比數字＋關鍵字旗標
    public readonly record struct Candidate(
        double Percent, bool Weekly, bool Keyword, bool Extra, bool Remaining);

    // 背景自動抓取要開的用量頁（Claude 查證建議；原 /app/settings 實測被導回 /app）
    public const string UsagePageUrl = "https://gemini.google.com/usage";

    public static bool IsHost(Uri uri)
    {
        if (uri is null || !uri.IsAbsoluteUri) return false;
        return uri.Host.ToLowerInvariant() == "gemini.google.com";
    }

    // 是不是訂閱／用量／設定頁（對話頁絕對不抓）
    public static bool IsUsagePage(Uri uri)
    {
        if (!IsHost(uri)) return false;
        var path = uri.AbsolutePath.ToLowerInvariant();
        // 排除 Gemini 一般對話頁（如 /app 或 /app/{chatId}）
        return path.StartsWith("/app/settings")
            || path.StartsWith("/settings")
            || path.StartsWith("/usage")
            || path.StartsWith("/updates")
            || path.StartsWith("/subscription");
    }

    // 從候選挑出正確的已使用量百分比；挑不準回傳 null，不亂猜
    public static double? Choose(IReadOnlyList<Candidate> candidates)
    {
        if (candidates is null || candidates.Count == 0)
            return null;

        // 先過濾不合法數值與明顯不是主額度已用量的候選（額外／剩餘）
        var valid = candidates
            .Where(c => c.Percent >= 0 && c.Percent <= 100 && !c.Extra && !c.Remaining)
            .ToList();
        if (valid.Count == 0)
            return null;

        // 優先同時具備週期字樣（w）與額度字樣（k）的候選
        var both = valid.Where(c => c.Weekly && c.Keyword).ToList();
        if (both.Count == 1)
            return both[0].Percent;

        // 次優：具備額度／用量字樣（k）的候選（Gemini 可能是每日／每月額度）
        var byKeyword = valid.Where(c => c.Keyword).ToList();
        if (byKeyword.Count == 1)
            return byKeyword[0].Percent;

        // 多個候選但數值一致才可信；數值不同代表分不清哪個是主額度，不亂猜
        var distinctBoth = both.Select(c => c.Percent).Distinct().ToList();
        if (distinctBoth.Count == 1)
            return distinctBoth[0];

        var distinctKeyword = byKeyword.Select(c => c.Percent).Distinct().ToList();
        if (distinctKeyword.Count == 1)
            return distinctKeyword[0];

        return null;
    }

    // 抓取腳本：只回傳百分比數字與關鍵字旗標（陣列，最多 20 個）
    // 絕不回傳頁面文字、不讀 cookie、不點按鈕、不送出表單
    // 抓取腳本：逐行分區，實測頁面（2027-01-01 截圖）有「目前用量 已使用 6%」
    // 與「每週上限 已使用 0%」兩條，只認每週上限那條。
    public const string Script = @"(() => {
  try {
    const text = (document.body && document.body.innerText) || '';
    const out = [];
    let section = null;
    for (const raw of text.split('\n')) {
      const line = raw.trim();
      if (!line) continue;
      if (/^(每週上限|每周上限|weekly limit)/i.test(line)) section = 'weekly';
      else if (/^(目前用量|当前用量|current usage)/i.test(line)) section = 'current';
      else if (/^(用量限制|usage limits?)/i.test(line)) section = null;
      for (const m of line.matchAll(/(\d+(?:\.\d+)?)\s*%/g)) {
        const p = parseFloat(m[1]);
        if (!(p >= 0 && p <= 100) || out.length >= 20) continue;
        out.push({
          p: p,
          w: section === 'weekly',
          k: section !== null || /已使用|已用|used|用量|上限|limit/i.test(line),
          x: /額外|额外|extra/i.test(line),
          r: /剩餘|剩余|remaining|left/i.test(line)
        });
      }
    }
    return out;
  } catch (e) { return []; }
})()";
}
