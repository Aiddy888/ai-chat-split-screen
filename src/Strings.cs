// 多語言字串表：繁體中文（zh-TW）/ English（en）/ 日本語（ja）。
// 不依賴 WinForms，可獨立測試。缺 key 時退回繁中，再缺就回傳 key 本身，不崩潰。
using System;
using System.Collections.Generic;
using System.Globalization;

namespace AISplitShell;

public static class L
{
    public const string ZhTw = "zh-TW";
    public const string En = "en";
    public const string Ja = "ja";
    public const string Auto = "auto";

    /// <summary>目前實際使用的語言（zh-TW / en / ja）。</summary>
    public static string Current { get; private set; } = ZhTw;

    /// <summary>依設定值切換語言；auto 時看 Windows UI 語言。</summary>
    public static void SetLanguage(string? setting) =>
        Current = Resolve(setting, CultureInfo.CurrentUICulture.Name);

    /// <summary>把設定值解析成實際語言。zh 開頭→繁中、ja 開頭→日文、其他→英文。</summary>
    public static string Resolve(string? setting, string? uiCultureName)
    {
        switch (setting)
        {
            case ZhTw: return ZhTw;
            case En: return En;
            case Ja: return Ja;
        }
        string ui = uiCultureName ?? "";
        if (ui.StartsWith("zh", StringComparison.OrdinalIgnoreCase)) return ZhTw;
        if (ui.StartsWith("ja", StringComparison.OrdinalIgnoreCase)) return Ja;
        return En;
    }

    public static string Get(string key) => GetFor(Current, key);

    public static string GetFor(string language, string key)
    {
        if (Tables.TryGetValue(language, out var table) &&
            table.TryGetValue(key, out string? value))
            return value;
        if (Tables[ZhTw].TryGetValue(key, out string? fallback))
            return fallback;
        return key;
    }

    public static string Format(string key, params object[] args)
    {
        try { return string.Format(Get(key), args); }
        catch (FormatException) { return Get(key); }
    }

    /// <summary>某語言的全部 key（測試三語完整性用）。</summary>
    public static IReadOnlyCollection<string> KeysFor(string language) =>
        Tables.TryGetValue(language, out var table)
            ? table.Keys
            : Array.Empty<string>();

    private static readonly Dictionary<string, Dictionary<string, string>> Tables = new()
    {
        [ZhTw] = new()
        {
            ["app.title"] = "AI多視窗對話分屏器",
            ["error.unexpected"] = "發生未預期的錯誤，程式會繼續跑。\n\n{0}",
            ["settings.loadFailed"] = "設定檔讀取失敗，已改用預設兩個 Muse，原檔已備份成 settings.json.corrupt-*。\n\n原因：{0}",
            ["settings.saveFailed"] = "設定存檔失敗（settings.json），這次的變更重開後可能不見。\n\n{0}",
            ["runtime.missing.title"] = "缺少 WebView2 Runtime",
            ["runtime.missing.body"] = "這台電腦找不到 Microsoft Edge WebView2 Runtime，分屏殼需要它才能顯示 Muse。\n\nWindows 11 與多數 Windows 10 已內建；若沒有，請到微軟官方頁面下載 Evergreen Bootstrapper 安裝後再開一次。\n\n要現在用預設瀏覽器開啟官方下載頁嗎？",
            ["toolbar.layout"] = "版型",
            ["toolbar.settings"] = "設定",
            ["layout.auto"] = "自動",
            ["layout.columns"] = "左右",
            ["layout.rows"] = "上下",
            ["layout.grid"] = "格狀",
            ["layout.sidebar"] = "側欄",
            ["toolbar.refreshAll"] = "⟳ 重新整理全部",
            ["toolbar.help"] = "說明",
            ["toolbar.about"] = "關於",
            ["toolbar.language"] = "語言",
            ["language.auto"] = "跟隨系統",
            ["add.title"] = "新增 AI",
            ["add.customNamePrompt"] = "這個 AI 叫什麼名字？",
            ["add.customUrlPrompt"] = "要開的網址：",
            ["add.namePrompt"] = "名字（可改成你的叫法，例如自己的叫法）：",
            ["rename.title"] = "改名",
            ["rename.prompt"] = "新的名字：",
            ["remove.title"] = "移除 AI",
            ["remove.lastOne"] = "至少要留一個 AI。想換帳號的話，在格子裡登出再登入即可。",
            ["remove.confirm"] = "確定要把「{0}」從分屏移除嗎？\n\n只會移除設定與格子，不會刪除登入資料。\n登入資料保留在：\n{1}\n\n想徹底登出／清掉這個帳號，請關閉程式後自己手動刪除上面那個資料夾。",
            ["rail.title"] = "AI 們",
            ["rail.add"] = "＋ 新增 AI",
            ["rail.footer"] = "© 2026 黑色曼陀羅＆星の喵\n{0} v{1} · MIT License",
            ["menu.captureAvatar"] = "擷取帳號頭像…",
            ["menu.manualAvatar"] = "手動設定頭像…",
            ["menu.setUrl"] = "設定網址…",
            ["menu.rename"] = "改名…",
            ["menu.remove"] = "移除這個 AI",
            ["menu.usageWatch"] = "用量長條",
            ["menu.usageClear"] = "清除用量紀錄",
            ["menu.cleanCache"] = "清理全部快取",
            ["menu.cleanCacheOne"] = "清理此帳號快取",
            ["cache.confirm"] = "清理所有帳號的網頁快取？登入狀態不會受影響。",
            ["cache.done"] = "清理完成，釋放約 {0:0} MB。",
            ["setUrl.title"] = "設定網址",
            ["setUrl.prompt"] = "這個 AI 要開的網址（例如 https://grok.com）：",
            ["avatar.chooseTitle"] = "選「{0}」的頭像圖片",
            ["avatar.filter"] = "圖片檔|*.png;*.jpg;*.jpeg;*.bmp;*.gif",
            ["avatar.setFailed"] = "頭像設定失敗：{0}",
            ["avatar.captureFailed"] = "擷取「{0}」的頭像失敗：{1}\n\n也可以右鍵左欄小框，手動設定頭像。",
            ["copyright.title"] = "關於",
            ["copyright.body"] = "{0} v{1}\n\n© 2026 黑色曼陀羅＆星の喵\n\n本程式以 MIT License 授權釋出，可自由使用、複製、修改與散布，\n惟須保留上述版權聲明與授權條款全文（見 LICENSE 檔）。\n\n本程式不隸屬於任何 AI 公司；各服務名稱與商標圖像之權利屬其各自公司，\n圖示僅供識別該服務之用。",
            ["copyright.github"] = "GitHub 發布頁面：github.com/Aiddy888/ai-chat-split-screen",
            ["common.ok"] = "確定",
            ["common.cancel"] = "取消",
            ["help.title"] = "說明",
            ["help.body"] = "{0} v{1}\n\n一窗分屏同時看好幾個 AI 對話帳號。每個帳號一個隔離的登入資料夾，互不串號。\n\n設定檔：{2}\n登入資料：{3}\\<帳號id>\\\n登出＝關閉程式後手動刪該帳號的 data 資料夾；移除帳號不會刪資料。\n\n安全邊界：本程式不讀 cookie、不存密碼、不自動核准；腳本只用在擷取頭像定位，\n以及用量長條（上方控制列「設定」可關閉）在 Muse 用量頁抓百分比數字（不讀對話、不外送）；\n不連任何伺服器、不自動更新、不開機自啟。\n登入彈窗在同一帳號的資料夾內開；一般外部連結用預設瀏覽器開。\n麥克風／攝影機／通知權限會先問你。",
            ["card.active"] = "● 使用中",
            ["card.usageLabel"] = "已使用量",
            ["card.switch"] = "點我切換",
            ["pane.home"] = "⌂ 首頁",
            ["pane.rename"] = "✎ 改名",
            ["pane.remove"] = "✕ 移除",
            ["pane.avatar"] = "📷 頭像",
            ["pane.runtimeMissing"] = "找不到 WebView2 Runtime。\n安裝微軟官方 Evergreen Runtime 後重開程式即可。",
            ["pane.initFailed"] = "這個帳號初始化失敗，登入資料沒有被動到。\n\n{0}\n\n可先確認 WebView2 Runtime 已安裝，或重開程式再試。",
            ["popup.loginTitle"] = "{0}－登入",
            ["popup.loginFailed"] = "登入彈窗開啟失敗，請再點一次登入。\n\n{0}",
            ["permission.microphone"] = "麥克風",
            ["permission.camera"] = "攝影機",
            ["permission.notifications"] = "通知",
            ["permission.title"] = "權限請求",
            ["permission.request"] = "「{0}」的網頁要求使用{1}，要允許嗎？",
            ["pane.processFailed"] = "「{0}」的網頁程序出問題了，要重新整理這一格嗎？（登入資料不受影響）",
            ["preset.title"] = "新增 AI",
            ["preset.prompt"] = "選一個 AI 服務加入左欄：",
            ["preset.add"] = "加入",
            ["preset.custom"] = "自訂網址…",
            ["avatarPicker.use"] = "使用這個頭像",
            ["avatarPicker.title"] = "擷取「{0}」的帳號頭像",
            ["avatarPicker.hint"] = "點橘色框，或在頭像上拖拉框選。\n滾輪可微調大小，方向鍵可微調位置。\n\n畫面上看不到頭像？先按取消，在網頁上打開帳號選單或側欄，再擷取一次。",
            ["core.eggsEmpty"] = "eggs 清單是空的",
            ["default.egg1"] = "Muse 一號",
            ["default.egg2"] = "Muse 二號",
        },
        [En] = new()
        {
            ["app.title"] = "AI Multi-Window Chat Splitter",
            ["error.unexpected"] = "An unexpected error occurred. The app will keep running.\n\n{0}",
            ["settings.loadFailed"] = "Failed to read the settings file, so the default two Muse accounts are being used. The original file was backed up as settings.json.corrupt-*.\n\nReason: {0}",
            ["settings.saveFailed"] = "Failed to save settings (settings.json). Changes from this session may be lost after restarting.\n\n{0}",
            ["runtime.missing.title"] = "WebView2 Runtime Missing",
            ["runtime.missing.body"] = "Microsoft Edge WebView2 Runtime was not found on this computer, and this app needs it to display the AI pages.\n\nIt is built into Windows 11 and most Windows 10 installations. If it is missing, download the Evergreen Bootstrapper from Microsoft's official page, install it, and launch the app again.\n\nOpen the official download page in your default browser now?",
            ["toolbar.layout"] = "Layout",
            ["toolbar.settings"] = "Settings",
            ["layout.auto"] = "Auto",
            ["layout.columns"] = "Side by side",
            ["layout.rows"] = "Stacked",
            ["layout.grid"] = "Grid",
            ["layout.sidebar"] = "Sidebar",
            ["toolbar.refreshAll"] = "⟳ Refresh all",
            ["toolbar.help"] = "Help",
            ["toolbar.about"] = "About",
            ["toolbar.language"] = "Language",
            ["language.auto"] = "Follow system",
            ["add.title"] = "Add AI",
            ["add.customNamePrompt"] = "What should this AI be called?",
            ["add.customUrlPrompt"] = "URL to open:",
            ["add.namePrompt"] = "Name (change it to whatever you like):",
            ["rename.title"] = "Rename",
            ["rename.prompt"] = "New name:",
            ["remove.title"] = "Remove AI",
            ["remove.lastOne"] = "Keep at least one AI. To switch accounts, log out and log back in inside the pane.",
            ["remove.confirm"] = "Remove \"{0}\" from the split view?\n\nOnly the setting and the pane are removed; login data is not deleted.\nLogin data stays at:\n{1}\n\nTo fully log out or erase this account, close the app and delete that folder yourself.",
            ["rail.title"] = "Your AIs",
            ["rail.add"] = "＋ Add AI",
            ["rail.footer"] = "© 2026 黑色曼陀羅＆星の喵\n{0} v{1} · MIT License",
            ["menu.captureAvatar"] = "Capture account avatar…",
            ["menu.manualAvatar"] = "Set avatar manually…",
            ["menu.setUrl"] = "Set URL…",
            ["menu.rename"] = "Rename…",
            ["menu.remove"] = "Remove this AI",
            ["menu.usageWatch"] = "usage bar",
            ["menu.usageClear"] = "Clear usage record",
            ["menu.cleanCache"] = "Clean all cache",
            ["menu.cleanCacheOne"] = "Clean this account's cache",
            ["cache.confirm"] = "Clean web cache for all accounts? Sign-ins are not affected.",
            ["cache.done"] = "Done. Freed about {0:0} MB.",
            ["setUrl.title"] = "Set URL",
            ["setUrl.prompt"] = "URL for this AI (for example https://grok.com):",
            ["avatar.chooseTitle"] = "Choose an avatar image for \"{0}\"",
            ["avatar.filter"] = "Image files|*.png;*.jpg;*.jpeg;*.bmp;*.gif",
            ["avatar.setFailed"] = "Failed to set the avatar: {0}",
            ["avatar.captureFailed"] = "Failed to capture the avatar for \"{0}\": {1}\n\nYou can also right-click the card in the left rail and set the avatar manually.",
            ["copyright.title"] = "About",
            ["copyright.body"] = "{0} v{1}\n\n© 2026 黑色曼陀羅＆星の喵\n\nThis program is released under the MIT License. You may freely use, copy, modify, and distribute it,\nprovided the copyright notice above and the full license text are retained (see the LICENSE file).\n\nThis program is not affiliated with any AI company. Service names and trademark images belong to their respective companies;\nthe icons are used only to identify each service.",
            ["copyright.github"] = "GitHub releases: github.com/Aiddy888/ai-chat-split-screen",
            ["common.ok"] = "OK",
            ["common.cancel"] = "Cancel",
            ["help.title"] = "Help",
            ["help.body"] = "{0} v{1}\n\nSee several AI chat accounts side by side in one window. Each account has its own isolated login folder, so sessions never mix.\n\nSettings file: {2}\nLogin data: {3}\\<account-id>\\\nTo log out, close the app and delete that account's data folder yourself; removing an account does not delete its data.\n\nSafety boundaries: this app does not read cookies, store passwords, or auto-approve anything. Scripts run only to locate an avatar while capturing, and for the usage bar (can be turned off under Settings in the top toolbar)\nto read the percentage number on the Muse usage page (no conversation content, nothing sent out).\nIt connects to no servers, does not auto-update, and does not start with Windows.\nLogin popups open inside the same account's folder; ordinary external links open in your default browser.\nMicrophone, camera, and notification permissions always ask you first.",
            ["card.active"] = "● Active",
            ["card.usageLabel"] = "Usage",
            ["card.switch"] = "Click to switch",
            ["pane.home"] = "⌂ Home",
            ["pane.rename"] = "✎ Rename",
            ["pane.remove"] = "✕ Remove",
            ["pane.avatar"] = "📷 Avatar",
            ["pane.runtimeMissing"] = "WebView2 Runtime not found.\nInstall Microsoft's official Evergreen Runtime and restart the app.",
            ["pane.initFailed"] = "This account failed to initialize; its login data was not touched.\n\n{0}\n\nCheck that the WebView2 Runtime is installed, or restart the app and try again.",
            ["popup.loginTitle"] = "{0} – Sign in",
            ["popup.loginFailed"] = "The sign-in popup failed to open. Please click sign-in again.\n\n{0}",
            ["permission.microphone"] = "microphone",
            ["permission.camera"] = "camera",
            ["permission.notifications"] = "notifications",
            ["permission.title"] = "Permission Request",
            ["permission.request"] = "The page in \"{0}\" wants to use the {1}. Allow it?",
            ["pane.processFailed"] = "The web process for \"{0}\" ran into a problem. Reload this pane? (Login data is not affected.)",
            ["preset.title"] = "Add AI",
            ["preset.prompt"] = "Choose an AI service to add to the left rail:",
            ["preset.add"] = "Add",
            ["preset.custom"] = "Custom URL…",
            ["avatarPicker.use"] = "Use this avatar",
            ["avatarPicker.title"] = "Capture the account avatar for \"{0}\"",
            ["avatarPicker.hint"] = "Click an orange box, or drag over the avatar to select it.\nUse the mouse wheel to fine-tune the size and the arrow keys to fine-tune the position.\n\nCan't see the avatar? Cancel first, open the account menu or sidebar on the page, then capture again.",
            ["core.eggsEmpty"] = "the eggs list is empty",
            ["default.egg1"] = "Muse 1",
            ["default.egg2"] = "Muse 2",
        },
        [Ja] = new()
        {
            ["app.title"] = "AIマルチウィンドウ対話スプリッター",
            ["error.unexpected"] = "予期しないエラーが発生しました。プログラムは動作を続けます。\n\n{0}",
            ["settings.loadFailed"] = "設定ファイルを読み込めなかったため、既定の Muse 2件を使用します。元のファイルは settings.json.corrupt-* としてバックアップされました。\n\n理由：{0}",
            ["settings.saveFailed"] = "設定の保存に失敗しました（settings.json）。今回の変更は再起動後に消える可能性があります。\n\n{0}",
            ["runtime.missing.title"] = "WebView2 Runtime がありません",
            ["runtime.missing.body"] = "このパソコンに Microsoft Edge WebView2 Runtime が見つかりません。AI ページを表示するために必要です。\n\nWindows 11 と多くの Windows 10 には標準で入っています。ない場合は Microsoft 公式ページから Evergreen Bootstrapper をダウンロードしてインストールし、もう一度起動してください。\n\n既定のブラウザで公式ダウンロードページを開きますか？",
            ["toolbar.layout"] = "レイアウト",
            ["toolbar.settings"] = "設定",
            ["layout.auto"] = "自動",
            ["layout.columns"] = "左右",
            ["layout.rows"] = "上下",
            ["layout.grid"] = "グリッド",
            ["layout.sidebar"] = "サイドバー",
            ["toolbar.refreshAll"] = "⟳ すべて再読み込み",
            ["toolbar.help"] = "ヘルプ",
            ["toolbar.about"] = "バージョン情報",
            ["toolbar.language"] = "言語",
            ["language.auto"] = "システムに従う",
            ["add.title"] = "AI を追加",
            ["add.customNamePrompt"] = "この AI の名前は？",
            ["add.customUrlPrompt"] = "開く URL：",
            ["add.namePrompt"] = "名前（好きな呼び方に変更できます）：",
            ["rename.title"] = "名前を変更",
            ["rename.prompt"] = "新しい名前：",
            ["remove.title"] = "AI を削除",
            ["remove.lastOne"] = "AI は最低1件残してください。アカウントを切り替える場合は、ペイン内でログアウトして再度ログインしてください。",
            ["remove.confirm"] = "「{0}」を分割表示から削除しますか？\n\n削除されるのは設定とペインだけで、ログイン情報は削除されません。\nログイン情報の場所：\n{1}\n\n完全にログアウト／消去する場合は、プログラムを閉じてからそのフォルダを手動で削除してください。",
            ["rail.title"] = "AI 一覧",
            ["rail.add"] = "＋ AI を追加",
            ["rail.footer"] = "© 2026 黑色曼陀羅＆星の喵\n{0} v{1} · MIT License",
            ["menu.captureAvatar"] = "アカウントのアバターを取得…",
            ["menu.manualAvatar"] = "アバターを手動で設定…",
            ["menu.setUrl"] = "URL を設定…",
            ["menu.rename"] = "名前を変更…",
            ["menu.remove"] = "この AI を削除",
            ["menu.usageWatch"] = "使用量バー",
            ["menu.usageClear"] = "使用量の記録を消去",
            ["menu.cleanCache"] = "全キャッシュを削除",
            ["menu.cleanCacheOne"] = "このアカウントのキャッシュを削除",
            ["cache.confirm"] = "全アカウントの Web キャッシュを削除しますか？ログイン状態には影響しません。",
            ["cache.done"] = "完了。約 {0:0} MB を解放しました。",
            ["setUrl.title"] = "URL を設定",
            ["setUrl.prompt"] = "この AI で開く URL（例：https://grok.com）：",
            ["avatar.chooseTitle"] = "「{0}」のアバター画像を選択",
            ["avatar.filter"] = "画像ファイル|*.png;*.jpg;*.jpeg;*.bmp;*.gif",
            ["avatar.setFailed"] = "アバターの設定に失敗しました：{0}",
            ["avatar.captureFailed"] = "「{0}」のアバター取得に失敗しました：{1}\n\n左欄のカードを右クリックして、手動で設定することもできます。",
            ["copyright.title"] = "バージョン情報",
            ["copyright.body"] = "{0} v{1}\n\n© 2026 黑色曼陀羅＆星の喵\n\n本プログラムは MIT License で公開されています。自由に使用・複製・改変・配布できますが、\n上記の著作権表示とライセンス全文を保持してください（LICENSE ファイル参照）。\n\n本プログラムはどの AI 企業とも関係ありません。各サービスの名称と商標画像の権利は各社に帰属し、\nアイコンはサービスの識別目的にのみ使用しています。",
            ["copyright.github"] = "GitHub リリース：github.com/Aiddy888/ai-chat-split-screen",
            ["common.ok"] = "OK",
            ["common.cancel"] = "キャンセル",
            ["help.title"] = "ヘルプ",
            ["help.body"] = "{0} v{1}\n\n1つのウィンドウで複数の AI チャットアカウントを並べて表示します。各アカウントは分離されたログインフォルダを持ち、セッションが混ざることはありません。\n\n設定ファイル：{2}\nログイン情報：{3}\\<アカウントid>\\\nログアウトするには、プログラムを閉じてからそのアカウントの data フォルダを手動で削除してください。アカウントを削除してもデータは消えません。\n\n安全上の境界：本プログラムは cookie を読み取らず、パスワードを保存せず、自動承認も行いません。スクリプトはアバター取得時の位置特定と、使用量バー（上部ツールバーの「設定」でオフにできます）が\nMuse 使用量ページのパーセント数字を読むためだけに実行します（会話内容は読まず、外部送信なし）。\nサーバーへ接続せず、自動更新も Windows 起動時の自動実行も行いません。\nログイン用ポップアップは同じアカウントのフォルダ内で開き、通常の外部リンクは既定のブラウザで開きます。\nマイク／カメラ／通知の権限は必ず先に確認します。",
            ["card.active"] = "● 使用中",
            ["card.usageLabel"] = "使用済み",
            ["card.switch"] = "クリックで切替",
            ["pane.home"] = "⌂ ホーム",
            ["pane.rename"] = "✎ 名前変更",
            ["pane.remove"] = "✕ 削除",
            ["pane.avatar"] = "📷 アバター",
            ["pane.runtimeMissing"] = "WebView2 Runtime が見つかりません。\nMicrosoft 公式の Evergreen Runtime をインストールして、プログラムを再起動してください。",
            ["pane.initFailed"] = "このアカウントの初期化に失敗しました。ログイン情報には触れていません。\n\n{0}\n\nWebView2 Runtime がインストールされているか確認するか、プログラムを再起動して再度お試しください。",
            ["popup.loginTitle"] = "{0}－ログイン",
            ["popup.loginFailed"] = "ログイン用ポップアップを開けませんでした。もう一度ログインをクリックしてください。\n\n{0}",
            ["permission.microphone"] = "マイク",
            ["permission.camera"] = "カメラ",
            ["permission.notifications"] = "通知",
            ["permission.title"] = "権限のリクエスト",
            ["permission.request"] = "「{0}」のページが{1}の使用を求めています。許可しますか？",
            ["pane.processFailed"] = "「{0}」のウェブプロセスに問題が発生しました。このペインを再読み込みしますか？（ログイン情報には影響しません）",
            ["preset.title"] = "AI を追加",
            ["preset.prompt"] = "左欄に追加する AI サービスを選択してください：",
            ["preset.add"] = "追加",
            ["preset.custom"] = "カスタム URL…",
            ["avatarPicker.use"] = "このアバターを使う",
            ["avatarPicker.title"] = "「{0}」のアカウントアバターを取得",
            ["avatarPicker.hint"] = "オレンジの枠をクリックするか、アバターの上をドラッグして選択してください。\nマウスホイールでサイズ、方向キーで位置を微調整できます。\n\nアバターが見えない場合は、一度キャンセルしてページ上でアカウントメニューやサイドバーを開いてから、もう一度取得してください。",
            ["core.eggsEmpty"] = "eggs リストが空です",
            ["default.egg1"] = "Muse 1号",
            ["default.egg2"] = "Muse 2号",
        },
    };
}
