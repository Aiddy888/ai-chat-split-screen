// 純邏輯小測試：版型計算、設定讀寫、id 消毒、連結分類。無測試框架依賴。
using System;
using System.Collections.Generic;
using System.IO;
using EggSplitShell;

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

Console.WriteLine(failures == 0 ? "ALL PASS" : failures + " FAILURES");
return failures;
