// Claude 用量抓取模組（Claude 依規格交付，蛋蛋統合時未改邏輯）：
// using 齊全、腳本回傳格式正確、只認每週額度・所有模型，
// 5 小時工作階段與單一模型週額度都不頂替，是五家裡最嚴謹的一份。
// 【未實證】設定彈出視窗的網址形式（/new#settings/usage）與頁面文字
// 還沒實機驗證；背景抓取重試次數比作者建議少，抓不到顯示「—%」再調整。
using System;
using System.Collections.Generic;
using System.Linq;

namespace AISplitShell;

// Claude（claude.ai）用量解析。純邏輯，不依賴 WinForms／WebView2。
// 抓的是「每週額度・所有模型」的已使用百分比；不抓 5 小時工作階段、單一模型週額度、用量點數。
public static class ClaudeUsageParser
{
    // 候選：腳本回傳的百分比數字＋關鍵字旗標
    // Extra 在 Claude 代表「不是主額度」：用量點數／額外用量，或單一模型的週額度
    public readonly record struct Candidate(
        double Percent, bool Weekly, bool Keyword, bool Extra, bool Remaining);

    // 只收：週額度、有用量字樣、非額外、非剩餘量。
    // 沒有符合的，或符合的數字彼此不同，就回 null，不退而求其次拿 5 小時額度頂替。
    public static double? Choose(IReadOnlyList<Candidate> candidates)
    {
        if (candidates is null) return null;
        var values = candidates
            .Where(c => c.Weekly && c.Keyword && !c.Extra && !c.Remaining)
            .Where(c => c.Percent >= 0 && c.Percent <= 100)
            .Select(c => c.Percent)
            .Distinct()
            .ToList();
        return values.Count == 1 ? values[0] : null;
    }

    public static bool IsHost(Uri uri) =>
        uri is { IsAbsoluteUri: true } && uri.Scheme == Uri.UriSchemeHttps &&
        (uri.Host == "claude.ai" || uri.Host == "www.claude.ai");

    // 只准設定裡的用量頁。對話頁（/chat/...）一律 false。
    // 設定頁可能以視窗形式蓋在新對話上（網址 /new#settings/usage，未實證），
    // 這種情況腳本只讀那個彈出視窗，不讀底下頁面。
    public static bool IsUsagePage(Uri uri)
    {
        if (!IsHost(uri)) return false;
        var path = uri.AbsolutePath.TrimEnd('/');
        if (path == "/settings/usage") return true;
        return (path == "" || path == "/new") && uri.Fragment == "#settings/usage";
    }

    public const string UsagePageUrl = "https://claude.ai/settings/usage";

    // 頁面是非同步載入的：回傳 [] 時，呼叫端應隔 1 秒重試（建議最多 15 次）。
    public const string Script = @"(() => {
  // 腳本自己再檢查一次網址，避免轉址後跑到對話頁
  if (location.protocol !== 'https:' || !/^(www\.)?claude\.ai$/.test(location.hostname)) return [];
  const path = location.pathname.replace(/\/+$/, '');
  const direct = path === '/settings/usage';
  const modal = (path === '' || path === '/new') && location.hash === '#settings/usage';
  if (!direct && !modal) return [];

  const session = /^(current session|目前(的)?(工作階段|對話)|現在のセッション)/i;
  const weekly = /^(weekly( usage)? limits?|this week|每週(用量)?(限制|上限|額度)?|本週|週間(の)?(使用)?(制限|上限)?)/i;
  const extra = /^(usage credits?|extra usage|additional usage|用量點數|使用點數|額外(用量|使用量|額度)|追加(の)?使用)/i;
  const allModels = /^(all models|所有模型|全部模型|すべてのモデル)$/i;
  const reset = /^(resets?\b|重置|重設|將於|リセット)|(重置|重設|リセット)$/i;
  const usedWord = /used|usage|limit|已使用|已用|用量|額度|使用済/i;
  const left = /remaining|\bleft\b|剩|残り/i;

  // 只讀用量所在的容器：優先彈出視窗；直接開設定頁時才退回 main。絕不讀整個 body
  const dialog = Array.from(document.querySelectorAll('[role=dialog]'))
    .find(d => d.innerText.split('\n').some(s => session.test(s.trim()) || weekly.test(s.trim())));
  const root = dialog || (direct ? document.querySelector('main') : null);
  if (!root) return [];

  const out = [];
  let section = null;  // 目前在哪個區塊
  let main = false;    // 週區塊裡，下一個百分比是不是「所有模型」
  for (const raw of root.innerText.split('\n')) {
    const line = raw.trim();
    if (!line) continue;
    const found = Array.from(line.matchAll(/(\d{1,3}(?:\.\d+)?)\s*[%％]/g));
    if (found.length === 0) {
      if (reset.test(line)) continue;           // 重置時間行不影響判斷
      if (extra.test(line)) { section = 'extra'; continue; }
      if (session.test(line)) { section = 'session'; continue; }
      if (weekly.test(line)) {
        section = 'weekly';
        const sub = line.replace(weekly, '').replace(/^[\s:：·・\-—()（）]+|[\s()（）]+$/g, '');
        main = sub === '' || allModels.test(sub);
        continue;
      }
      // 週區塊裡的小標：只有「所有模型」算主額度，其他名稱視為單一模型額度
      if (section === 'weekly') main = allModels.test(line);
      continue;
    }
    for (const m of found) {
      const p = Number(m[1]);
      if (p > 100 || out.length >= 20) continue;
      out.push({
        p: p,
        w: section === 'weekly',
        k: section !== null || usedWord.test(line),
        x: section === 'extra' || (section === 'weekly' && !main),
        r: left.test(line)
      });
    }
    if (!left.test(line)) main = false;  // 下一條長條要有自己的小標；剩餘量行不算用掉一條
  }
  return out;
})()";
}
