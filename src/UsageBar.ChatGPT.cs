// ChatGPT 用量抓取模組（ChatGPT 依規格交付，蛋蛋統合時修正一處）：
// 腳本改回傳陣列本身（原稿回傳 JSON 字串，會被 WebView2 再包一層，
// 跟 Gemini 同一個毛病）。
// 與規格不同但保留的設計：ChatGPT 用量頁顯示的是「剩餘量」，
// Choose 會換算成已使用量（100－剩餘）；若實測發現頁面顯示的其實是
// 已用量，這個換算要拿掉，屆時以截圖為準。
// 【未實證】用量頁路徑、剩餘量顯示方式與週期都還沒實機驗證；
// IsUsagePage 收得很嚴（只認 /settings/usage 等明確路徑），
// 路徑不對就顯示「—%」，不會亂抓。
// ChatGPT（OpenAI）用量長條抓取模組
// 依 AISplitShell 分屏器規格撰寫；只讀取 ChatGPT 設定中的用量頁面。

using System;
using System.Collections.Generic;
using System.Linq;

namespace AISplitShell;

public static class ChatGPTUsageParser
{
    // 腳本回傳的百分比與語意旗標。
    public readonly record struct Candidate(
        double Percent, bool Weekly, bool Keyword, bool Extra, bool Remaining);

    /// <summary>
    /// 從頁面候選值挑選主要額度的「已使用量百分比」。
    /// 優先選每週主額度；若頁面沒有每週額度，才退回其他主額度。
    /// 剩餘量會換算成已使用量（100 - 剩餘量）。
    /// 若同一優先層級存在互相矛盾的百分比，回傳 null，不猜測。
    /// </summary>
    public static double? Choose(IReadOnlyList<Candidate> candidates)
    {
        if (candidates is null || candidates.Count == 0)
            return null;

        // 只接受範圍正確、具有用量關鍵字，且不是額外額度的候選值。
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

        // 頁面同時顯示每週與短週期額度時，以每週額度作為長條代表值。
        // 這可避免短週期數字隨時間重置，造成同一長條意義不固定。
        var weekly = valid.Where(c => c.Weekly).ToList();
        var preferred = weekly.Count > 0 ? weekly : valid;

        // 同一百分比可能因 DOM 巢狀結構被讀到數次，先合併近似重複值。
        var distinct = new List<double>();
        foreach (var item in preferred)
        {
            if (!distinct.Any(value => Math.Abs(value - item.Used) < 0.05))
                distinct.Add(item.Used);
        }

        // 同一優先層級若有不同百分比，無法由介面契約判斷哪個是主額度。
        if (distinct.Count != 1)
            return null;

        return Math.Round(distinct[0], 1, MidpointRounding.AwayFromZero);
    }

    // 僅接受 ChatGPT 正式網域，避免在相似網域執行頁面腳本。
    public static bool IsHost(Uri uri)
    {
        if (uri is null || !uri.IsAbsoluteUri || uri.Scheme != Uri.UriSchemeHttps)
            return false;

        return string.Equals(uri.Host, "chatgpt.com", StringComparison.OrdinalIgnoreCase);
    }

    // 只允許用量設定頁，不允許在一般對話頁執行抓取腳本。
    // 同時接受目前設定頁路徑，以及仍可能出現的設定頁 hash 路由。
    public static bool IsUsagePage(Uri uri)
    {
        if (!IsHost(uri))
            return false;

        var path = uri.AbsolutePath.TrimEnd('/');
        var fragment = Uri.UnescapeDataString(uri.Fragment ?? string.Empty)
            .TrimStart('#');

        if (string.Equals(path, "/settings/usage", StringComparison.OrdinalIgnoreCase))
            return true;

        // 舊式 SPA hash 路由；只接受明確的 settings/usage 頁面。
        if (path.Length == 0 || path == "/")
        {
            return string.Equals(fragment, "settings/usage", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(fragment, "settings/Usage", StringComparison.OrdinalIgnoreCase);
        }

        // Codex 分析頁只有在明確定位到 usage 區段時才允許。
        return string.Equals(path, "/codex/cloud/settings/analytics",
                   StringComparison.OrdinalIgnoreCase) &&
               string.Equals(fragment, "usage", StringComparison.OrdinalIgnoreCase);
    }

    // OpenAI 說明文件指示從 ChatGPT「Settings > Usage」檢視剩餘額度與重置時間。
    // 此網址為目前可見的設定頁路徑；登入後內容依帳號方案而異。
    public const string UsagePageUrl = "https://chatgpt.com/settings/usage?tab=overview";

    // 只在 IsUsagePage(uri) 為 true 時執行。
    // 只讀取畫面上可見的百分比與其附近語意，不讀取對話內容、Cookie 或密碼。
    public const string Script = @"
(() => {
  const results = [];
  const seen = new Set();

  const visible = (el) => {
    if (!el || !el.getBoundingClientRect) return false;
    const style = window.getComputedStyle(el);
    const rect = el.getBoundingClientRect();
    return style.display !== 'none' &&
           style.visibility !== 'hidden' &&
           Number(style.opacity) !== 0 &&
           rect.width > 0 && rect.height > 0;
  };

  // 以繁體中文、英文及常見日文標示辨識週期與額度語意。
  const weeklyRe = /(weekly|week|per\s+week|每週|每周|週額度|周额度|週間|週間上限)/i;
  const usageRe = /(usage|used|limit|allowance|quota|使用量|已使用|用量|額度|额度|上限|利用量|使用制限)/i;
  const extraRe = /(extra|additional|bonus|額外|额外|加購|加购|追加|ボーナス)/i;
  const remainingRe = /(remaining|left|available|剩餘|剩余|可用|尚餘|尚余|残り|利用可能)/i;
  const excludedRe = /(app\s+limit|應用程式限制|應用限制|应用限制|credit\s+balance|credits?\s+balance|點數餘額|点数余额)/i;

  // 由百分比文字節點向上尋找最靠近、且同時帶有用量語意的區塊。
  const nodes = Array.from(document.querySelectorAll('body *'));
  for (const el of nodes) {
    if (!visible(el)) continue;
    if (el.tagName === 'SCRIPT' || el.tagName === 'STYLE' ||
        el.tagName === 'NOSCRIPT' || el.tagName === 'SVG') continue;

    const ownText = (el.innerText || el.textContent || '').replace(/\s+/g, ' ').trim();
    if (!ownText || !/\d+(?:[.,]\d+)?\s*%/.test(ownText)) continue;

    // 避免父節點和子節點重複回報同一個百分比。
    const childHasPercent = Array.from(el.children).some(child =>
      /\d+(?:[.,]\d+)?\s*%/.test(child.innerText || child.textContent || '')
    );
    if (childHasPercent) continue;

    let context = ownText;
    let parent = el.parentElement;
    for (let depth = 0; parent && depth < 4; depth++, parent = parent.parentElement) {
      const candidateText = (parent.innerText || '').replace(/\s+/g, ' ').trim();
      if (!candidateText) continue;
      if (candidateText.length <= 360 &&
          usageRe.test(candidateText) &&
          /\d+(?:[.,]\d+)?\s*%/.test(candidateText)) {
        context = candidateText;
        break;
      }
    }

    // 排除只表示應用程式自訂上限或點數餘額的百分比。
    if (excludedRe.test(context) && !/(weekly|每週|每周|週額度|周额度)/i.test(context))
      continue;

    const match = ownText.match(/(\d+(?:[.,]\d+)?)\s*%/);
    if (!match) continue;

    const p = Number(match[1].replace(',', '.'));
    if (!Number.isFinite(p) || p < 0 || p > 100) continue;

    const keyword = usageRe.test(context);
    if (!keyword) continue;

    const item = {
      p: Math.round(p * 10) / 10,
      w: weeklyRe.test(context),
      k: keyword,
      x: extraRe.test(context),
      r: remainingRe.test(context)
    };

    const key = [item.p, item.w, item.k, item.x, item.r].join('|');
    if (seen.has(key)) continue;
    seen.add(key);
    results.push(item);

    if (results.length >= 20) break;
  }

  return results;
})()";
}
