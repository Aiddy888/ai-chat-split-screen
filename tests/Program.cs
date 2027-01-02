// 純邏輯小測試：版型計算、設定讀寫、id 消毒、連結分類。無測試框架依賴。
using System;
using System.Collections.Generic;
using System.IO;
using AISplitShell;
using C = AISplitShell.UsageParser.Candidate;
using G = AISplitShell.GeminiUsageParser.Candidate;
using K = AISplitShell.GrokUsageParser.Candidate;
using T = AISplitShell.ChatGPTUsageParser.Candidate;
using A = AISplitShell.ClaudeUsageParser.Candidate;
using P = AISplitShell.PerplexityUsageParser.Candidate;
using I = AISplitShell.KimiUsageParser.Candidate;
using H = AISplitShell.GitHubCopilotUsageParser.Candidate;

int failures = 0;
void Check(bool cond, string name)
{
    Console.WriteLine((cond ? "PASS " : "FAIL ") + name);
    if (!cond) failures++;
}
bool Near(double a, double b) => Math.Abs(a - b) < 1e-9;

// 版型
Check(LayoutCalculator.Compute(0, "auto").Count == 0, "0 隻 = 0 格");
var one = LayoutCalculator.Compute(1, "auto");
Check(one.Count == 1 && Near(one[0].Width, 1) && Near(one[0].Height, 1), "1 隻全屏");
var two = LayoutCalculator.Compute(2, "auto");
Check(two.Count == 2 && Near(two[0].Width, 0.5) && Near(two[1].X, 0.5) && Near(two[0].Height, 1), "2 隻左右");
var three = LayoutCalculator.Compute(3, "auto");
Check(three.Count == 3 && Near(three[0].Height, 1) && Near(three[1].Height, 0.5) && Near(three[2].Y, 0.5), "3 隻左大右上下");
var four = LayoutCalculator.Compute(4, "auto");
Check(four.Count == 4 && Near(four[3].X, 0.5) && Near(four[3].Y, 0.5), "4 隻田字");
var five = LayoutCalculator.Compute(5, "auto");
double area5 = 0; foreach (var c in five) area5 += c.Width * c.Height;
Check(five.Count == 5 && Near(area5, 1.0), "5 隻格狀面積總和=1（無空格）");
var cols = LayoutCalculator.Compute(3, "columns");
Check(Near(cols[2].X, 2.0 / 3) && Near(cols[0].Height, 1), "左右模式 3 欄");
var dragTwo = LayoutCalculator.Compute(2, "auto", 0.7);
Check(Near(dragTwo[0].Width, 0.7) && Near(dragTwo[1].X, 0.7) && Near(dragTwo[1].Width, 0.3), "2 隻拖拉分隔 70/30");
var dragClamp = LayoutCalculator.Compute(2, "columns", 0.99);
Check(Near(dragClamp[0].Width, 0.85), "分隔比例夾在 15%-85%");
var dragThree = LayoutCalculator.Compute(3, "auto", 0.6);
Check(Near(dragThree[0].Width, 0.6) && Near(dragThree[1].X, 0.6), "3 隻左欄拖拉分隔");
var rows = LayoutCalculator.Compute(3, "rows");
Check(Near(rows[2].Y, 2.0 / 3) && Near(rows[0].Width, 1), "上下模式 3 列");

// 設定讀寫往返
string tmp = Path.Combine(Path.GetTempPath(), "egg-test-" + Guid.NewGuid().ToString("N") + ".json");
var settings = AppSettings.CreateDefault();
settings.Eggs.Add(new EggConfig { Id = "ludan", Name = "滷蛋", Color = "#8B5E34", Url = "https://muse.ai" });
settings.Layout = "grid";
settings.SplitRatio = 0.7;
SettingsStore.Save(tmp, settings);
var loaded = SettingsStore.Load(tmp, out string? err);
Check(err == null && loaded.Eggs.Count == 3 && loaded.Eggs[2].Name == "滷蛋" && loaded.Layout == "grid" && Near(loaded.SplitRatio, 0.7), "設定存讀往返（含中文名與分隔比例）");
File.Delete(tmp);

// 壞掉的設定 -> 預設 + 備份
File.WriteAllText(tmp, "{ not json");
var fallback = SettingsStore.Load(tmp, out string? err2);
Check(err2 != null && fallback.Eggs.Count == 2, "壞設定回退預設兩隻");
File.Delete(tmp);

// id 消毒（路徑穿越防護）
Check(SettingsStore.SanitizeId("../../evil") == "evil", "id 消毒擋路徑穿越");
Check(SettingsStore.SanitizeId("DanDan_1") == "dandan_1", "id 消毒小寫化");

// 配色不重複
var eggs = AppSettings.CreateDefault().Eggs;
string next = EggIdentity.NextColor(eggs);
Check(next != eggs[0].Color && next != eggs[1].Color, "新增蛋配色不撞色");

// 連結分類
Check(LinkClassifier.IsLoginFlow(new Uri("https://muse.ai/login")), "muse.ai = 登入流程");
Check(LinkClassifier.IsLoginFlow(new Uri("https://www.facebook.com/dialog/oauth")), "facebook oauth = 登入流程");
Check(LinkClassifier.IsLoginFlow(new Uri("https://accounts.google.com/o/oauth2/auth")), "google accounts = 登入流程");
Check(!LinkClassifier.IsLoginFlow(new Uri("https://github.com/some/repo")), "github = 外部連結");
Check(!LinkClassifier.IsLoginFlow(new Uri("https://www.google.com/search?q=x")), "google 搜尋 = 外部連結");


// 多語言
Check(L.Resolve("auto", "zh-TW") == "zh-TW", "auto + zh-TW 系統 = 繁中");
Check(L.Resolve("auto", "zh-Hans-CN") == "zh-TW", "auto + zh 開頭 = 繁中");
Check(L.Resolve("auto", "ja-JP") == "ja", "auto + ja 系統 = 日文");
Check(L.Resolve("auto", "en-US") == "en", "auto + 其他系統 = 英文");
Check(L.Resolve("auto", "") == "en", "auto + 空系統語言 = 英文");
Check(L.Resolve("en", "zh-TW") == "en", "手動選英文不看系統");
Check(L.Resolve("ja", "en-US") == "ja", "手動選日文不看系統");
Check(L.Resolve("bogus", "ja-JP") == "ja", "未知設定值當 auto");
var zhKeys = new HashSet<string>(L.KeysFor("zh-TW"));
var enKeys = new HashSet<string>(L.KeysFor("en"));
var jaKeys = new HashSet<string>(L.KeysFor("ja"));
Check(zhKeys.Count > 50 && zhKeys.SetEquals(enKeys) && zhKeys.SetEquals(jaKeys),
    "三語 key 完整性（" + zhKeys.Count + " 個 key 三邊一致）");
bool allNonEmpty = true;
foreach (string lang in new[] { "zh-TW", "en", "ja" })
    foreach (string key in L.KeysFor(lang))
        if (string.IsNullOrWhiteSpace(L.GetFor(lang, key))) allNonEmpty = false;
Check(allNonEmpty, "三語每個 key 都有非空字串");
Check(L.GetFor("en", "no.such.key") == "no.such.key", "缺 key fallback 回傳 key 本身不崩潰");
Check(L.GetFor("fr", "app.title") == L.GetFor("zh-TW", "app.title"), "未知語言 fallback 繁中");
L.SetLanguage("en");
Check(L.Current == "en" && L.Format("rename.title") == "Rename", "切換英文後取字串");
Check(L.Format("popup.loginTitle", "Muse") == "Muse – Sign in", "Format 帶參數");
L.SetLanguage("zh-TW");

// 語言設定存讀與舊檔相容
var langSettings = AppSettings.CreateDefault();
langSettings.Language = "ja";
SettingsStore.Save(tmp, langSettings);
Check(SettingsStore.Load(tmp, out _)!.Language == "ja", "語言設定存讀往返");
File.WriteAllText(tmp, "{\"eggs\":[{\"id\":\"muse-1\",\"name\":\"Muse\",\"color\":\"#F2994A\",\"url\":\"https://muse.ai\"}],\"layout\":\"sidebar\",\"sidebarDefaultApplied\":true}");
Check(SettingsStore.Load(tmp, out _)!.Language == "auto", "舊 settings.json 無 language 欄位 = auto");
File.WriteAllText(tmp, "{\"eggs\":[{\"id\":\"muse-1\",\"name\":\"Muse\",\"color\":\"#F2994A\",\"url\":\"https://muse.ai\"}],\"layout\":\"sidebar\",\"sidebarDefaultApplied\":true,\"language\":\"fr\"}");
Check(SettingsStore.Load(tmp, out _)!.Language == "auto", "language 值不合法 = auto");
File.Delete(tmp);

// 用量長條：百分比挑選
Check(UsageParser.Choose(new List<C> { new(21, true, true, false, false), new(2, false, true, true, false) }) == 21,
    "週用量優先於額外符元百分比");
Check(UsageParser.Choose(new List<C> { new(79, true, true, false, true), new(21, true, true, false, false) }) == 21,
    "剩餘量百分比不當已用量");
Check(UsageParser.Choose(new List<C> { new(57, false, true, false, false) }) == null,
    "沒有每週字樣的百分比不抓（防誤報）");
Check(UsageParser.Choose(new List<C> { new(23, true, true, false, false), new(2, false, true, true, true) }) == 23,
    "每週上限已使用優先於額外符元");
Check(UsageParser.Choose(new List<C> { new(50, false, false, false, false), new(60, false, false, false, false) }) == null,
    "多個無關鍵字百分比不亂猜");
Check(UsageParser.Choose(new List<C> { new(2, false, true, true, false) }) == null,
    "只有額外符元百分比時不顯示");
Check(UsageParser.Choose(new List<C>()) == null, "沒有候選回傳 null");
Check(UsageParser.IsMuseUsagePage(new Uri("https://muse.ai/subscriptions")), "Muse 訂閱頁是抓取範圍");
Check(UsageParser.IsMuseUsagePage(new Uri("https://muse.ai/settings/usage")), "Muse 用量設定頁是抓取範圍");
Check(!UsageParser.IsMuseUsagePage(new Uri("https://muse.ai/chat/abc")), "Muse 對話頁不抓");
Check(!UsageParser.IsMuseUsagePage(new Uri("https://chatgpt.com/subscriptions")), "其他服務不抓");
Check(UsageParser.IsMuseHost("https://muse.ai") && !UsageParser.IsMuseHost("https://grok.com"),
    "Muse 主機判斷");
Check(UsageParser.FormatPercent(21) == "21%" && UsageParser.FormatPercent(21.5) == "21.5%",
    "百分比格式");

// 用量設定存讀與舊檔相容
var usageSettings = AppSettings.CreateDefault();
usageSettings.UsageBarEnabled = false;
usageSettings.Eggs[0].UsagePercent = 21;
SettingsStore.Save(tmp, usageSettings);
var usageLoaded = SettingsStore.Load(tmp, out _)!;
Check(!usageLoaded.UsageBarEnabled && usageLoaded.Eggs[0].UsagePercent == 21,
    "用量總開關與百分比存讀往返");
Check(AppSettings.CreateDefault().UsageBarEnabled, "用量總開關預設開啟");
Check(UsageParser.EffectiveWatch(new EggConfig { Url = "https://muse.ai" }, true),
    "總開關開 + Muse 帳號 = 自動抓");
Check(!UsageParser.EffectiveWatch(new EggConfig { Url = "https://muse.ai" }, false),
    "總開關關 = 不抓");
Check(!UsageParser.EffectiveWatch(new EggConfig { Url = "https://chat.deepseek.com" }, true),
    "沒有抓取模組的服務不抓");
Check(UsageParser.EffectiveWatch(new EggConfig { Url = "https://gemini.google.com" }, true),
    "總開關開 + Gemini 帳號 = 自動抓");
Check(UsageProviders.ForUrl("https://gemini.google.com/app")?.Name == "Gemini",
    "Gemini 模組已登記");
Check(UsageProviders.ForUrl("https://chat.deepseek.com") == null, "未登記服務無模組");
Check(UsageProviders.ForUrl("https://claude.ai")?.Name == "Claude", "Claude 模組已登記");
Check(UsageProviders.ForUrl("https://chatgpt.com")?.Name == "ChatGPT", "ChatGPT 模組已登記");
Check(UsageProviders.ForUrl("https://grok.com")?.Name == "Grok", "Grok 模組已登記");

// Grok 模組（Grok 交付、統合修正版）
Check(GrokUsageParser.Choose(new List<K> { new(40, true, true, false, false), new(5, false, true, true, false) }) == 40,
    "Grok 週用量優先於額外額度");
Check(GrokUsageParser.Choose(new List<K> { new(41, false, true, false, false), new(41, false, true, false, false) }) == 41,
    "Grok 主數字與拆分一致可信");
Check(GrokUsageParser.Choose(new List<K> { new(41, false, true, false, false), new(20, false, true, false, false) }) == null,
    "Grok 拆分值不同不亂猜");
Check(GrokUsageParser.Choose(new List<K> { new(40, true, true, false, false), new(60, true, true, false, false) }) == null,
    "Grok 多個不同候選不亂猜");
Check(GrokUsageParser.Choose(new List<K> { new(150, true, true, false, false) }) == null,
    "Grok 超過 100% 的數字不抓");
Check(GrokUsageParser.Choose(new List<K> { new(90, true, true, false, true) }) == 10,
    "Grok 剩餘量換算已使用量");
Check(GrokUsageParser.IsUsagePage(new Uri("https://grok.com/settings/usage")),
    "Grok 用量頁是抓取範圍");
Check(!GrokUsageParser.IsUsagePage(new Uri("https://grok.com/dashboard/usage")),
    "Grok 原稿編的網址不抓");
Check(!GrokUsageParser.IsUsagePage(new Uri("https://grok.com/chat/abc123")),
    "Grok 對話頁不抓");

// ChatGPT 模組（ChatGPT 交付、統合修正版）
Check(ChatGPTUsageParser.Choose(new List<T> { new(80, true, true, false, true) }) == 20,
    "ChatGPT 剩餘量換算已使用量");
Check(ChatGPTUsageParser.Choose(new List<T> { new(20, true, true, false, false), new(80, true, true, false, true) }) == 20,
    "ChatGPT 已用與剩餘並列換算一致");
Check(ChatGPTUsageParser.Choose(new List<T> { new(30, true, true, false, false), new(10, false, true, false, false) }) == 30,
    "ChatGPT 每週額度優先於短週期");
Check(ChatGPTUsageParser.Choose(new List<T> { new(30, true, true, false, false), new(50, true, true, false, false) }) == null,
    "ChatGPT 同層不同候選不亂猜");
Check(ChatGPTUsageParser.Choose(new List<T> { new(30, true, true, true, false) }) == null,
    "ChatGPT 額外額度不抓");
Check(ChatGPTUsageParser.IsUsagePage(new Uri("https://chatgpt.com/settings/usage?tab=overview")),
    "ChatGPT 用量設定頁是抓取範圍");
Check(!ChatGPTUsageParser.IsUsagePage(new Uri("https://chatgpt.com/c/abc123")),
    "ChatGPT 對話頁不抓");
Check(!ChatGPTUsageParser.IsHost(new Uri("http://chatgpt.com/settings/usage")),
    "ChatGPT 非 HTTPS 不抓");

// Claude 模組（Claude 交付、未改邏輯）
Check(ClaudeUsageParser.Choose(new List<A> { new(55, true, true, false, false), new(80, false, true, false, false) }) == 55,
    "Claude 每週所有模型優先，不拿 5 小時頂替");
Check(ClaudeUsageParser.Choose(new List<A> { new(80, false, true, false, false) }) == null,
    "Claude 只有 5 小時額度不顯示");
Check(ClaudeUsageParser.Choose(new List<A> { new(55, true, true, false, false), new(70, true, true, true, false) }) == 55,
    "Claude 單一模型週額度不當主額度");
Check(ClaudeUsageParser.Choose(new List<A> { new(55, true, true, false, false), new(60, true, true, false, false) }) == null,
    "Claude 多個不同候選不亂猜");
Check(ClaudeUsageParser.IsUsagePage(new Uri("https://claude.ai/settings/usage")),
    "Claude 用量設定頁是抓取範圍");
Check(!ClaudeUsageParser.IsUsagePage(new Uri("https://claude.ai/chat/abc123")),
    "Claude 對話頁不抓");

// Claude 代寫三家（Perplexity／Kimi／GitHub Copilot，查證後交付）
Check(UsageProviders.ForUrl("https://www.perplexity.ai")?.Name == "Perplexity", "Perplexity 模組已登記");
Check(UsageProviders.ForUrl("https://www.kimi.com")?.Name == "Kimi", "Kimi 模組已登記");
Check(UsageProviders.ForUrl("https://github.com")?.Name == "GitHub Copilot", "GitHub Copilot 模組已登記");
Check(UsageProviders.ForUrl("https://copilot.microsoft.com") == null, "Microsoft Copilot 無網頁用量頁不抓");
Check(PerplexityUsageParser.Choose(new List<P> { new(75, true, true, false, true) }) == 25,
    "Perplexity 剩餘換算已用");
Check(PerplexityUsageParser.Choose(new List<P> { new(21, true, true, false, false), new(50, true, true, false, true) }) == null,
    "Perplexity 已用剩餘對不起來不亂猜");
Check(PerplexityUsageParser.IsUsagePage(new Uri("https://www.perplexity.ai/account/usage")), "Perplexity 用量頁准抓");
Check(!PerplexityUsageParser.IsUsagePage(new Uri("https://www.perplexity.ai/search/abc")), "Perplexity 對話頁不抓");
Check(KimiUsageParser.Choose(new List<I> { new(69.65, false, true, false, true) }) == 30.35,
    "Kimi 每月剩餘換算已用");
Check(KimiUsageParser.IsUsagePage(new Uri("https://www.kimi.com/membership/subscription?tab=quota")), "Kimi 訂閱頁准抓");
Check(GitHubCopilotUsageParser.Choose(new List<H> { new(42, false, true, false, false), new(90, false, true, true, false) }) == 42,
    "GitHub Copilot 每月已用優先於額外");
Check(GitHubCopilotUsageParser.IsUsagePage(new Uri("https://github.com/settings/copilot")), "GitHub Copilot 設定頁准抓");

// 各家獨立開關
var sw = new AppSettings();
Check(sw.IsUsageEnabled("Muse") && sw.IsUsageEnabled("Grok"), "開關預設全開");
sw.SetUsageEnabled("Grok", false);
Check(!sw.IsUsageEnabled("Grok") && sw.IsUsageEnabled("Muse"), "關一家不影響其他家");
var swOld = new AppSettings { UsageBarEnabled = false };
Check(!swOld.IsUsageEnabled("Claude"), "舊總開關關閉時未記錄的服務跟著關");
swOld.SetUsageEnabled("Claude", true);
Check(swOld.IsUsageEnabled("Claude") && !swOld.IsUsageEnabled("Grok"), "逐家記錄優先於舊總開關");
Check(UsageProviders.All.Count == 8, "設定選單八家開關");

// Gemini 模組（Gemini 交付、統合修正版）
Check(GeminiUsageParser.Choose(new List<G> { new(35, true, true, false, false), new(10, false, true, true, false) }) == 35,
    "Gemini 週用量優先於額外額度");
Check(GeminiUsageParser.Choose(new List<G> { new(80, false, true, false, true), new(20, false, true, false, false) }) == 20,
    "Gemini 剩餘量不當已用量");
Check(GeminiUsageParser.Choose(new List<G> { new(20, false, true, false, false), new(30, false, true, false, false) }) == null,
    "Gemini 多個不同候選不亂猜");
Check(GeminiUsageParser.Choose(new List<G> { new(20, false, true, false, false), new(20, true, true, false, false) }) == 20,
    "Gemini 多個候選數值一致可信");
Check(GeminiUsageParser.Choose(new List<G> { new(6, false, true, false, false), new(0, true, true, false, false) }) == 0,
    "Gemini 每週上限優先於目前用量");
Check(GeminiUsageParser.Choose(new List<G> { new(50, false, false, false, false) }) == null,
    "Gemini 無關鍵字百分比不抓");
Check(GeminiUsageParser.IsUsagePage(new Uri("https://gemini.google.com/app/settings")),
    "Gemini 設定頁是抓取範圍");
Check(!GeminiUsageParser.IsUsagePage(new Uri("https://gemini.google.com/app/abc123")),
    "Gemini 對話頁不抓");
Check(!GeminiUsageParser.IsHost(new Uri("https://one.google.com/storage")),
    "Google One 儲存空間頁不抓（不是 Gemini 用量）");
File.WriteAllText(tmp, "{\"eggs\":[{\"id\":\"muse-1\",\"name\":\"Muse\",\"color\":\"#F2994A\",\"url\":\"https://muse.ai\"}],\"layout\":\"sidebar\",\"sidebarDefaultApplied\":true}");
var oldLoaded = SettingsStore.Load(tmp, out _)!;
Check(oldLoaded.UsageBarEnabled && oldLoaded.Eggs[0].UsagePercent == null,
    "舊 settings.json 無用量欄位 = 總開關預設開且無數字");
File.Delete(tmp);

Console.WriteLine(failures == 0 ? "ALL PASS" : failures + " FAILURES");
return failures;
