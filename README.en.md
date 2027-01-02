# AI Multi-Window Chat Splitter v1.0.0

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
- **Usage bars**: blue bar plus "Usage" percentage under left-rail cards, red "Not Get" when unfetched. Gemini, Grok and ChatGPT fetch automatically within about 30 seconds; Muse needs Settings > General open for about 10 seconds. Claude paid plans, Perplexity, Kimi and GitHub Copilot modules are written but untested; reports welcome. Per-service switches are in the "Settings" menu next to Layout (all on by default). Only percentages are read; no conversation content, nothing sent out. See "Usage bars" section below.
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
- Scripts have only two uses: locating an account avatar while capturing (checking page element styles and attributes, returning only bounding-box coordinates, then cropping a screenshot); and reading the percentage number on Muse subscription / usage / settings pages for the usage bar (fetched in the background on startup; the script returns only numbers and keyword flags, never page text, and never reads conversations; can be turned off under "Settings" in the top toolbar). Neither modifies page content nor sends out any data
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

## Usage bars: how each service is fetched, and test status

v1.0 adds usage bars under the left-rail cards (blue bar plus "Usage" percentage; red "Not Get" when nothing was fetched). Switches are in the "Settings" menu next to Layout, one per service, all on by default; turning one off stops fetching that service entirely. Only the percentage number is read, no conversation content, nothing sent out. Values are remembered between launches.

- **Muse (tested)**: usage is in the Settings > General dialog. The app tries in the background on startup; if the card shows Not Get, open that account, go to Settings > General, and leave "Weekly limit" on screen for about 10 seconds. Each Muse account needs this once.
- **Gemini (tested)**: automatic within about 30 seconds; weekly limit used, not "current usage".
- **Grok (tested)**: automatic within about 30 seconds; weekly limit used, product breakdown excluded.
- **ChatGPT (tested)**: automatic within about 30 seconds; remaining converted to used.
- **Claude (paid plan untested)**: module written, weekly limit only. Free accounts have no usage page, so Not Get is expected. Paid-account reports welcome.
- **Perplexity, Kimi, GitHub Copilot (untested)**: modules written from official docs (GitHub Copilot needs a manually added github.com card), never tested with a real account. Reports welcome.

No official usage-percentage page could be verified for Microsoft Copilot, DeepSeek, Meta AI, Qwen, or Doubao (checked 2027-01-01), so no module was written and no URL invented; their cards show no bar. "Not written" means no basis found this time, not a guarantee none exists later or after sign-in.

Untested parts will keep being followed up and tested. Reports are welcome on GitHub Issues: service, plan, card value versus the official page, plus usage-debug.log next to the program (service name, page path and percentages only, no conversation content).

## Behind the scenes: the Husky incident

The usage bar was built by several AIs, each writing its own module, then integrated. Muse wrote the spec first; Gemini, ChatGPT and Grok handed in their homework.

Gemini's was decent, just missing a few `using` lines, and it counted the Google One storage page as a usage page, nearly reporting cloud-drive usage as Gemini usage. ChatGPT's was the best of the three: thorough checks, strict paths, one small flaw — its script returned the result wrapped in one layer too many.

Then the Husky (Grok) took the stage.

His first version missed the point entirely. Sent back to rewrite, the second version had the right shape but invented contents: the usage-page URL `grok.com/dashboard/usage` came from his imagination — no such page exists. Missing `using` lines meant it would not compile. Given several percentages he just took the first. A figure of 150% would have been accepted as-is. He even treated the plan name SuperGrok as the keyword "weekly". Built his way, the bar would never have shown a number, and any number it did show would have been wrong.

That was when the Border Collie (ChatGPT) lost patience. He scolded the Husky, went and checked xAI's official documentation himself, and verified the real facts: paid Grok plans use one overall weekly usage pool, the usage page lives under Settings → Usage at `/settings/usage`, and the per-product breakdown percentages on that page must not be mistaken for the total. Then he rewrote the Husky's module for him, tests included.

The integrating cat double-checked against the official FAQ anyway: the Border Collie's facts matched word for word, and the Husky's URL was indeed invented. So the Grok module was replaced wholesale with the Border Collie's version, fixing just one small flaw of his — the script's return value wrapped in one layer too many, the exact same mistake as in his own module. The Border Collie scolded the Husky for sloppy work while leaving a small tail of his own.

Conclusion: the Husky demolishes, the Border Collie herds, and the cat inspects. The bar works thanks to all three — even if one's main contribution was comic relief.
