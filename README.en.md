# AI Multi-Window Chat Splitter v0.8.0

[繁體中文](README.md) | English | [日本語](README.ja.md)

Split one window to watch multiple AI chat accounts at the same time.
It does not move conversations or hand over any memory — purely multiple accounts in one window, with no cross-contamination, no need to open extra browsers, and no logging in and out to switch accounts.
Keep several GPT / Grok (or other) accounts in the same window and switch between them.
Built-in sign-in presets for mainstream large language models: Muse, ChatGPT, Claude, Gemini, Grok, DeepSeek, Copilot, Perplexity, Meta AI, Kimi, Qwen, and Doubao. Custom URLs are also supported.
Inclusion principle: only services directly connected to their own models; no pure proxy or aggregator platforms.

Each account sits in a small card in the left rail; click a card to switch the large chat pane on the right. Rail avatars default to each model's trademark image and standard color (official site icons, used only to identify the service; trademarks belong to their respective companies), and you can also capture your account avatar or set one manually.
Multiple accounts, each with a completely isolated login folder, signed in at the same time without sessions mixing.

A minimal split-screen tool, not an official program of any AI company.
![AI Multi-Window Chat Splitter screenshot](screenshot.png)

## Getting started

1. Extract the zip somewhere you can find it (for example `D:\AIChatSplitter\`).
   **Do not put it in Program Files** — the program writes settings and login data next to itself.
2. Double-click `AISplitShell.exe`.
3. On first launch, Windows SmartScreen will warn you (see below). Click "More info → Run anyway".
4. The starting layout is small cards on the left plus a large pane on the right, with two Muse accounts by default. Click a card on the left to switch, and sign in to each account separately; right-click a card to rename it.
   Sign-in popups open inside the same account's folder, so the login state returns only to that account.

Requirements: Windows 10/11 x64. No separate .NET install needed (it is bundled).
Requires the Microsoft Edge WebView2 Runtime (built into Windows 11 and most Windows 10 installations;
if it is missing, the program prompts you and can open Microsoft's official download page — install the Evergreen version).

## How to use

- **Layout**: switch on the toolbar between Auto / Side by side / Stacked / Grid / Sidebar.
  Auto rules: 1 account full-screen, 2 side by side, 3 with a large left pane and two stacked on the right, 4 in a grid, 5 or more in a grid.
- **Sidebar layout** (default): small cards for each account are stacked in the left rail; click a card and the large pane on the right switches to that account's chat. Accounts you are not viewing stay signed in in the background without interruption.
- The rail width can be adjusted by dragging the divider (200–420px); double-click to reset to the default width. The selected account and rail width are remembered. When accounts exceed one screen, a scrollbar appears in the middle section of the rail and you can scroll with the mouse wheel; "＋ Add AI" stays fixed at the bottom of the rail, always within reach.
- **Add AI**: "＋ Add AI" at the bottom of the left rail. Choose a preset service (or a custom URL), rename it to whatever you like, and sign in to the new account in the new pane.
- **Remove AI**: right-click a card and choose "Remove this AI". A confirmation dialog asks whether to delete the login data as well; at least one account must remain.
- **Per-pane toolbar**: color dot + account name, ◀ Back, ▶ Forward, ⟳ Reload, ⌂ Home, ✎ Rename, ✕ Remove, 📷 Avatar. Button colors use each company's brand color.
- **Avatars**: each service's trademark image is shown by default. After signing in, click "📷 Avatar" or right-click a card and choose "Capture account avatar…" to click or drag-select your avatar on a frozen screenshot. You can also "Set avatar manually"; avatars are stored in the `avatars` folder next to the program.
- **Draggable divider**: with two accounts side by side (or the left pane in the three-account auto layout), drag the middle divider to adjust the width (15%–85%); double-click to return to an even split.
- **Refresh all**: a toolbar button that reloads every pane at once.
- **Language**: the toolbar "Language" menu switches the interface between Traditional Chinese, English, and Japanese, effective immediately without restarting. It follows the Windows system language by default, and your choice is remembered.
- **Help / About**: the last two toolbar buttons. "About" shows copyright information, and the GitHub URL is a clickable link straight to the releases page.
- Window size, position, layout, and divider ratio are remembered for the next launch.
- Ordinary external links clicked inside a pane open in your default browser and never pollute that account's login;
  sign-in flows (Meta, Google, etc.) open in a popup inside the pane's own account.
- When a page requests microphone / camera / notifications, a dialog asks you first; all other permissions are denied.
- File downloads use WebView2's default behavior (saved to the system Downloads folder).

## Where data lives, and how to log out

Everything sits next to the exe. Portable, no registry writes:

```
AIChatSplitter\
  AISplitShell.exe
  settings.json          ← settings (account names, colors, layout, window position, language)
  data\
    muse-1\              ← first account's login data (cookies etc., managed by WebView2)
    muse-2\              ← second account's login data
    ai-xxxxxxxx\         ← accounts added later
  avatars\               ← captured / manually set avatars
```

- **Log out of an account**: close the program and manually delete the `data\<account-id>\` folder. That pane will be signed out next time.
- **Remove AI** only removes the setting and the pane; the confirmation dialog lets you delete the login data too.
- **Backup**: copy the whole folder (it includes login states — treat it like a password and do not send it to anyone).
- If settings.json is corrupted, the program automatically backs it up as `settings.json.corrupt-*` and falls back to defaults instead of crashing.

## SmartScreen unsigned-app warning

This exe has no commercial code-signing certificate, so on first run
Windows SmartScreen may show "Windows protected your PC".
This is the normal prompt for unsigned programs and does not mean it is a virus; still, only run it if you trust the source.
After confirming the zip came from the official releases page, click "More info → Run anyway".
The same exe will not prompt again afterwards.

Verify the hash (PowerShell, inside the extracted folder):

```powershell
Get-FileHash .\AISplitShell.exe -Algorithm SHA256
```

## Safety boundaries (what this program does not do)

The source code explicitly has none of these features:

- Does not read cookies, store passwords, or store 2FA codes
- Does not auto-approve any approval cards (payments, deletions, and sending are always pressed by you)
- Runs a locator script only while capturing an account avatar (it checks page element styles and attributes and returns only bounding-box coordinates), then crops a screenshot; it does not modify page content or send out any data
- Connects to no servers, does not auto-update, does not start with Windows
- No proxy / VPN, no MCP / API gateway
- No telemetry, no cloud sync

Login data is managed by Microsoft WebView2 in a separate folder per account; the program itself never touches its contents.

## Known limitations

- Only the side-by-side divider and the sidebar width are draggable; stacked and grid layouts distribute space automatically.
- Each pane is a WebView2 (Edge core) process group, so more accounts means more memory;
  idle accounts can have their panes removed first (data is kept).
- If a sign-in flow pops up an unexpected third-party domain that gets handed to the default browser, so the login never returns to the pane,
  report what was on screen and it will be added to the sign-in list in a later version.

## Source code and building

Tech: .NET 10 LTS + WinForms + the official Microsoft.Web.WebView2 NuGet package (pinned to 1.0.4443.33),
the only third-party package. WebView2 uses the Edge Runtime built into Windows; Chromium is not bundled.

Build it yourself on Windows: install the .NET 10 SDK and run `build.bat`; output lands in `publish\win-x64\`.
See `CHANGELOG.md` for the update history.

## License

© 2026 黑色曼陀羅＆星の喵

MIT License, see `LICENSE`. This program is an unofficial tool and is not affiliated with any AI company;
service names and trademark images belong to their respective companies, and icons are used only to identify each service.
Please follow each AI service's terms of use when using it.
