# Claude Buddy

A little Claude guy that shows what Claude Code is doing, **plus every slash command one tap away and your plan usage at a glance.** On the **Touch Bar** if your Mac has one, **at the top of your screen** on every other Mac, and **above the taskbar on Windows** (beta).

Works with Claude Code in **Terminal**, in editors like **VS Code**, and in the **Claude desktop app**.

**On Windows?** [⬇ Download the beta](https://github.com/SyedAliAsghar-512/claude-buddy/releases/download/windows-v0.2.0-beta/ClaudeBuddy.exe) and see [Windows (beta)](#windows-beta) below.

<img width="1085" alt="Claude Buddy on a real Touch Bar: the mascot at work, with the Status, / and Stats buttons on the right" src="docs/images/touchbar-status.png" />

<img width="700" alt="Claude Buddy at the top of the screen on a Mac without a Touch Bar, opened" src="docs/images/island-open.png" />

> **Formerly Touchbar Claude+** (repo `touchbar-claude`). Old GitHub links, `git clone` and `git pull` still work: GitHub forwards them here.
>
> Built on [Touchbar Claude](https://github.com/nokzon/touchbar-claude) by [Janelle Tan](https://github.com/nokzon) (MIT). The mascot, its animations and the session tracking are hers.

**Website:** https://syedaliasghar-512.github.io/claude-buddy/

<br>

## Which Macs? (๑•̀ㅂ•́)و✧

Every Mac with macOS 12 Monterey or later, Intel or Apple silicon. Where Claude Buddy shows up depends on your Mac:

| Your Mac | Where Claude Buddy lives |
|---|---|
| **MacBook Pro with a Touch Bar** (13", 15" and 16", 2016–2022) | On the **Touch Bar**, with a mascot in the Control Strip. Prefer it on screen? Menu bar icon → **Show at top of screen instead** |
| **MacBook with a notch** (MacBook Pro 14" and 16" from 2021, MacBook Air from 2022) | **Around the notch**: the mascot on its left, the status on its right |
| **Any other Mac** (MacBook Air up to 2020, MacBook, iMac, Mac mini, Mac Studio, Mac Pro) | A **black pill at the top centre** of the screen: mascot, what Claude is doing, and for how long |

With an external display, it sits on the screen with the notch if your MacBook is open, otherwise on the one with the menu bar.

Tested on a 15" MacBook Pro (2018) with macOS 15, both on the Touch Bar and at the top of the screen. The notch layout uses macOS's own notch measurements; if it looks off on your Mac, please [open an issue](https://github.com/SyedAliAsghar-512/claude-buddy/issues).

<br>

## Windows (beta)

<img width="580" alt="Claude Buddy on Windows: the pill above the taskbar, open, showing Thinking, Running a command for 2 minutes" src="docs/images/windows-open.png" />

The same buddy, as a small pill **just above the taskbar** (or hanging from the top of the screen, if you prefer):

- **Closed**, it shows the mascot, what Claude is doing and for how long. **Hover or click** to open it.
- **Open**, it has the same three pages as the Mac: **Status** (with **✓ Yes / ✕ No** while Claude asks for permission), **/ Commands** (click one and it's typed into Claude) and **Stats** (plan usage, context, today's tokens, prompts and sessions).
- **Drag it anywhere.** It remembers the spot and opens towards the middle of the screen. Tray icon → Position puts it back above the taskbar.
- **It opens by itself** when Claude needs you (pulsing amber) and for a moment when Claude is done, with a **Windows notification** for each.
- **It never takes your keyboard**, and it shows up only while Claude is running (the Claude CLI or the Claude app).
- **It checks for updates** once a day and asks before updating.
- **Right-click the tray icon** for options: position, run commands right away, notifications, start at login, previews, updates, connect or disconnect Claude Code, uninstall.

<img width="560" alt="Claude Buddy on Windows, open on the Commands page" src="docs/images/windows-commands.png" />
<img width="560" alt="Claude Buddy on Windows, open on the Stats page" src="docs/images/windows-stats.png" />

<img width="470" alt="Claude Buddy on Windows when Claude needs you: amber, Needs you, Claude is asking for permission" src="docs/images/windows-waiting.png" />

### Install on Windows

You need **Windows 10 or 11 (64-bit)** and [Claude Code](https://docs.claude.com/en/docs/claude-code/setup).

1. **[Download ClaudeBuddy.exe](https://github.com/SyedAliAsghar-512/claude-buddy/releases/download/windows-v0.2.0-beta/ClaudeBuddy.exe)** (about 70 MB, no .NET install needed).
2. Open it. Windows may say **"Windows protected your PC"**, because the beta isn't code-signed yet: click **More info → Run anyway**.
3. Click **Yes** to install. It copies itself to `%LOCALAPPDATA%\ClaudeBuddy`, connects to Claude Code (it adds hooks to `%USERPROFILE%\.claude\settings.json`, with a backup saved next to it) and starts when you log in.
4. Start a new Claude Code session and look above your taskbar.

Claude Buddy checks GitHub for a new version once a day; when there is one you get a notification and **Update to …** in the tray menu, and it downloads, checks and restarts after you say yes. (On 0.1.0, which can't update itself yet, download the new `ClaudeBuddy.exe` once and open it: it replaces the old one.) To remove it, right-click the tray icon → **Uninstall Claude Buddy…** (your other Claude Code settings stay as they are).

### What's in the beta

| | Windows beta | Mac |
|---|:---:|:---:|
| Live status and the mascot's animations | ✓ | ✓ |
| Opens by itself when Claude needs you | ✓ | ✓ |
| Notifications | ✓ | sounds |
| Comes and goes with Claude | ✓ | ✓ |
| Commands and Stats pages, ✓ Yes / ✕ No | ✓ | ✓ |
| Checks for updates | ✓ | ✓ |
| Drag it anywhere | ✓ | – |

It's tested on Windows 11 / Windows Server 2025 with simulated Claude Code sessions (see the [test script](windows/tests/test.ps1)). It hasn't been used much with real Claude Code sessions yet, so please [open an issue](https://github.com/SyedAliAsghar-512/claude-buddy/issues) if something looks off. A screenshot helps a lot.

Building it yourself: `dotnet publish windows/ClaudeBuddy/ClaudeBuddy.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true` (works on Windows, a Mac or Linux with the .NET 9 SDK).

<br>

## At the top of the screen ✦

<img width="280" alt="Claude Buddy closed: the mascot, Stewing, 10m" src="docs/images/island-closed.png" />

- **Closed**, it's a small pill: the mascot, what Claude is doing and how long it's been at it (`!` when Claude needs you, `✓` when it's done).
- **Hover or click** it to open the same pages the Touch Bar has.
- **It opens by itself** while Claude asks for permission, so ✓ Yes / ✕ No are right there, and for a few seconds when Claude finishes.
- **It never takes your keyboard.** Clicking it leaves you where you were, so slash commands are typed into Claude, not into Claude Buddy.

<br>

## The pages

Three buttons on the right switch pages:

| Button | Page | What it does |
|:---:|---|---|
| mascot | **Status** | The animated mascot: Ready, Building, Needs you, Done. While Claude asks for permission: **✓ Yes / ✕ No** |
| **/** | **Commands** | Every slash command in a scrollable row. Tap one to type it into Claude |
| 📊 | **Stats** | 5-hour and weekly plan usage, context used, and today's tokens, prompts and sessions |

#### / Commands

<img width="540" alt="The commands page: /compact, /clear, /context, /usage, /model, /rewind, /resume" src="docs/images/page-commands.png" />

- **All your commands:** Claude Code's built-ins (`/compact`, `/clear`, `/context`, `/usage`, `/model`, `/rewind`...), your own commands from `~/.claude/commands`, your skills from `~/.claude/skills` (synced claude.ai skills too), the project's `.claude/commands` and `.claude/skills`, and the skills of every plugin you have turned on.
- **Colour-coded:** white for built-ins, gold for the project's, coral for yours, blue for plugins.
- **Tap to type:** it brings the app running Claude to the front (Terminal, iTerm, VS Code or the Claude app) and types the command. You press Return. Prefer it to run straight away? Menu bar icon → **Run slash commands right away**.
- **The right list for where you are:** where there's no terminal (the Claude app, the VS Code panel), terminal-only commands (`/config`, `/hooks`, `/permissions`...) are left out.

#### 📊 Stats

<img width="540" alt="The stats page: 5 hours 3%, week 23%, context 234k/1M, 11.6M tokens today, 4 prompts" src="docs/images/page-stats.png" />

- **5 HOURS / WEEK:** how much of your plan you've used, with a bar that turns yellow then red, and when each limit resets (↻).
- **CONTEXT:** how full the current session's context window is.
- **TOKENS TODAY · PROMPTS · SESSIONS:** totals since midnight across every session.

Plan usage is shared by your whole account, so it shows even when you work in the Claude app. Usage limits only exist for Claude subscriptions, not API keys.

#### ✓ Yes / ✕ No

When Claude asks for permission, the Status page shows **✓ Yes** and **✕ No**. They bring that session to the front and press **Return** (Yes) or **Esc** (No), exactly as if you'd answered it yourself.

<br>

## Comes and goes with Claude

Claude Buddy shows up when you open the Claude desktop app or start `claude` in a terminal or editor. A few seconds after they've all closed, it goes away completely: the bar or the pill, the Control Strip mascot and the menu bar icon. While it's away it sleeps at about 0.1% CPU, only to notice when Claude starts again.

Want it there all the time? Menu bar icon → turn off **Only while Claude is running**.

<br>

## What the mascot does (╭ರ_•́)

#### Ready

<img width="1085" height="30" alt="Ready" src="https://github.com/user-attachments/assets/058f16f5-76c1-4f45-9292-b77e7c42cda8" />

#### Building

<img width="1085" height="30" alt="Building" src="https://github.com/user-attachments/assets/f3cc5c26-6fd3-4e77-859f-e0691de239e5" />

#### Needs you

<img width="1085" height="30" alt="Needs you" src="https://github.com/user-attachments/assets/0b59dc49-53f1-4e6f-96f6-c5e7075de15d" />

#### Done

<img width="1085" height="30" alt="Done" src="https://github.com/user-attachments/assets/a2861c89-4eed-4410-bb4d-6cda91e292b5" />

It also has its own animation for reading, writing, running commands, searching, browsing and subagents, takes a coffee break on long jobs, celebrates a `git push`, commit or passing tests, and sleeps at night. Menu bar icon → **Preview animation** shows them all.

- **Tap** the mascot to jump back to your Claude session.
- **Hold** it for details: model and effort, context, usage, project and branch.

<br>

## Install („• ֊ •„)

You need macOS 12 or later and the Xcode Command Line Tools (`xcode-select --install`) or Xcode.

```bash
git clone https://github.com/SyedAliAsghar-512/claude-buddy.git
```

```bash
cd claude-buddy
```

```bash
./install.sh --login
```

This builds Claude Buddy, copies it to `/Applications`, adds the Claude Code hooks to `~/.claude/settings.json` (a backup is saved next to it as `settings.json.claudebar-backup`), and starts it, now and every time you log in. From then on it appears whenever Claude is running. Leave off `--login` to start it yourself.

Sessions you already had open in Terminal pick up the status line when you restart them.

### Allow typing commands (one time)

The first time you tap a command or ✓ Yes / ✕ No, macOS asks to let Claude Buddy control your computer. Open **System Settings → Privacy & Security → Accessibility**, turn on **Claude Buddy**, then tap again. It only ever types what you tapped, and only once the app running Claude is in front.

If you have an Apple Development certificate (any Xcode sign-in gives you one), the build is signed with it, so you only allow it once. Without one, run `./make-signing-cert.sh` once before `./install.sh`: it creates a local self-signed certificate ("Touchbar Claude Local") so the permission survives rebuilds too.

### Already have a status line?

The installer leaves your status line in place, so the context limit and usage won't show. To get both, add this near the top of your status line script:

```bash
input=$(cat)
[ -x "$HOME/.claude/claudebar/claudebar-statusline.sh" ] && printf '%s' "$input" | "$HOME/.claude/claudebar/claudebar-statusline.sh"
```

If your script already has a line like `input=$(cat)`, add only the second line below it, using your own variable name. Thanks to [@TheIrrelevant](https://github.com/TheIrrelevant) for the tip!

<br>

## Everyday use (๑'ᵕ'๑)⸝*

- **Start it:** just open Claude. With `--login` it's already waiting. Without it, open **Claude Buddy** from Applications, Launchpad or Spotlight.
- **Touch Bar or top of screen:** menu bar icon → **Show at top of screen instead** (Touch Bar Macs only; the others always use the top of the screen)
- **Run commands without pressing Return:** menu bar icon → Run slash commands right away
- **Sounds:** menu bar icon → Sound when Claude needs you / finishes
- **Stop it:** menu bar icon → Quit Claude Buddy
- **After changing the code:** `./install.sh --login` rebuilds and restarts it

<br>

## Updating 〜⁠(⁠꒪⁠꒳⁠꒪⁠)⁠〜

```bash
cd claude-buddy && git pull && ./install.sh --login
```

Installed it as Touchbar Claude+? Your folder is still called `touchbar-claude`, and `git pull` there still works:

```bash
cd touchbar-claude && git pull && ./install.sh --login
```

That installs Claude Buddy and removes the old Touchbar Claude app. Your settings and the Accessibility permission carry over.

Or let Claude Buddy do it: once a day it checks GitHub, and when there's a new version you get a **dot on its menu bar icon** and **Update Claude Buddy…** in its menu. It pulls, rebuilds and restarts after you confirm. Check by hand with **Check for Updates…**, or switch it off with **Check for updates automatically**.

To hear about new versions, click **Watch → Custom → Releases** at the top of the GitHub page.

<br>

## Uninstall (•́ ᴖ •̀)

```bash
./install.sh --uninstall
```

This removes the app, the hooks, the status line, the login item and the app's files in `~/.claude/claudebar`. You can also turn Claude Buddy off in Privacy & Security → Accessibility.

<br>

## How it works

- `hooks/claudebar-hook.sh` runs on Claude Code's hooks and writes each session's state to `~/.claude/claudebar/sessions`. It also records the app hosting the session and the project's own slash commands.
- `hooks/claudebar-statusline.sh` saves what Claude Code gives status lines (plan usage, context window) to `~/.claude/claudebar/status`. It prints nothing.
- The app (`Sources/`) reads those files, the session transcripts in `~/.claude/projects` and the Claude app's own session files. Its only network use is checking GitHub for updates once a day, which you can switch off.

| File | What's in it |
|---|---|
| `Sources/main.swift` | Touch Bar setup, pages, session tracking, menu bar |
| `Sources/Island.swift` | The top-of-screen pill for Macs without a Touch Bar |
| `Sources/Mascot.swift` | The mascot and its animations |
| `Sources/Details.swift` | Long-press details and usage limits |
| `Sources/Commands.swift` | Slash command list and typing them into Claude |
| `Sources/Stats.swift` | Plan usage, today's totals and the Stats page |
| `Sources/Desktop.swift` | The Claude app's sessions and plan usage, Yes / No |
| `Sources/Updater.swift` | Checking for updates and updating (git pull + install.sh) |
| `Sources/Presence.swift` | Notices when the Claude app or Claude Code starts and quits |
| `windows/ClaudeBuddy/` | The Windows app (C#, WPF): `Hook.cs`, `StatusModel.cs`, `Pill.cs`, `TrayApp.cs`, `Commands.cs`, `Stats.cs`, `Updater.cs`, `Setup.cs` |
| `windows/tools/export-sprites.sh` | Renders the Mac mascot's animations into sprite sheets for Windows |

<br>

## License

Original [Touchbar Claude](https://github.com/nokzon/touchbar-claude) made by [Janelle Tan](https://github.com/nokzon). Claude Buddy by [@SyedAliAsghar-512](https://github.com/SyedAliAsghar-512), with contributions from [@ismoil3](https://github.com/ismoil3) and [@alandany47](https://github.com/alandany47). Released under the [MIT License](LICENSE).

If you share or build on this, please keep the copyright notice and link back to both.
