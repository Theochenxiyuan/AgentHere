# AgentHere

**English** | [简体中文](README.zh-CN.md) | [Website](https://theochenxiyuan.github.io/AgentHere/en/)

**AgentHere** adds an **Ask Agent Here** command to the Windows 10 / Windows 11 File Explorer context menu, plus a lightweight floating prompt launcher. Right-click a file, a folder, or empty space—or press the global hotkey from anywhere—and AgentHere opens an AI coding CLI or desktop app already installed on your machine with the current folder and selected items attached as context.

It is purely a local launcher with **no built-in models or extra subscription**, built for handing quick file chores to an agent that works through the command line: export an image at several sizes, adjust the colors of a batch of photos, rename files by a rule, or compress and transcode a batch of videos.

![Right-click three product photos in File Explorer, choose Ask Agent Here, and ask Pi to resize them and convert them to WebP. The reply shows in a terminal and an exports folder appears](assets/readme/hero-en.webp)

---

## Features

- **Native context menu and global quick launch**: A C++ `IExplorerCommand` COM extension appears in the modern top-level context menu on Windows 11 and falls back to the classic context menu on Windows 10 (you can also switch menu styles on Windows 11 in Settings). It supports multi-selection, a custom menu title, and near-instant activation over a named pipe. You can also summon the launcher anywhere via the **global hotkey** (default `Alt + Space`, with optional capture of selected text or of the files selected in File Explorer or on the desktop, plus favorite folders, a default folder, and a Scratch folder for quick tasks outside any project), the system tray, Start Menu, the File Explorer **Send to** menu, or the `agenthere` CLI alias.
- **Many agents**: Built-in presets for terminal CLIs and desktop apps. Enable, disable, reorder, override paths, append arguments, and configure favorite models in Settings, or add your own targets with `custom-targets.json`.
- **Drag-and-drop context, clipboard images, and `/` templates**: Drop files or folders onto the launcher to attach them, with hover thumbnails for images. **Freshly copied clipboard images** appear in a floating suggestion bubble above the launcher (hover to preview, click or press `Ctrl+V` to attach, or auto-attach within a configurable time window), and long pasted text collapses into neat capsules. Type `/` to bring up template suggestions with `{{files}}`, `{{cwd}}`, and `{{input}}` placeholders—six templates ship by default (`/resize`, `/convert`, `/rename`, `/compress`, `/script`, `/explain`). You can customize them, add fields, suggest them by attachment type, and import or export them (see [Templates](#templates)).
- **Launch modes and models**: Switch CLIs between interactive and one-shot modes (such as `Interactive`, `Print`, `TUI`, `Mini`, `Run`, `Exec`). Sync available models from a local server or CLI (OpenCode, Pi, OMP, Antigravity, Codex, Devin, Droid, Grok Build), and pick from preset official model aliases for Claude Code.
- **Inline one-shot output and multi-turn follow-ups**: One-shot CLI modes (`Print`, `Run`, `Exec`) run directly inside the launcher and stream the reply as rendered Markdown (headings, lists, tables, and copyable code cards) without opening a terminal window. File paths in the reply that point into the working folder open with a click. Copy the result, continue with **multi-turn follow-ups**, or switch the run to a terminal anytime (can be toggled off in Settings).
- **Prompt history and default instructions**: Press `↑` / `↓` in the launcher to cycle through recent prompts, browse recent entries at the top, and automatically recover failed drafts. A dedicated **History** page in Settings supports search, folder/agent filters, resending, editing, and saving as templates, while **Input & Prompt** lets you append custom default instructions automatically.
- **Standard and agentic terminals**: Supports **standard terminals** (Windows Terminal, WezTerm, Alacritty, Tabby, and the system console `conhost`, each with a custom program path) and **agentic terminals** (Herdr, with a new tab in the same folder or a new Space, Kero, and Tern). Choose a Windows Terminal window policy (`new-tab`, `new-window`, `split-pane`) and whether to keep the terminal open after a one-shot task (always, only on error, or close automatically).
- **Appearance, language, and placement**: Dark and light themes (optionally following Windows), 90%–150% UI scale, and Simplified Chinese and English UI (follows the system by default). The context menu and quick launch each have 4 launcher positions (center of current screen, above the cursor, below the cursor, center of primary screen), and auto-hide on focus loss can be turned off.
- **Onboarding, environment check, and auto-updates**: First launch walks through a 3-step guide that detects installed agents, terminals, and integration status. Re-run **Check Environment**, repair context-menu registration, restart Explorer, open logs, or copy redacted diagnostics anytime in Settings. AgentHere checks GitHub Releases for updates and verifies, installs, and restarts in-app.

---

## Templates

Type `/` to open the template list, move with `↑` / `↓`, and press `Enter` to apply one. Templates that suit the current attachments come first.

![With a photo attached, typing / lists /resize, /convert, and /compress first](assets/readme/templates-en.png)

If a template has fields, they appear above the prompt box. For example, pick `/resize`, enter the size, then add any other instructions in the prompt box.

![After picking /resize, the size field reads 1280 × 720 with extra instructions below](assets/readme/template-params-en.png)

Go to **Settings → Templates (/)** to edit the built-in templates or create your own.

- **Fields**: In the template body, `{{size}}` is a required field, `{{note?}}` is optional, `{{format:PNG}}` has a default value, and `{{quality:Near original|Balanced|Smallest}}` offers a list of choices.
- **Suggest for**: Choose images, videos, audio, documents, code, or folders, and combine them with custom extensions such as `.psd, .ai`. A template moves to the top only when every attachment matches and the minimum count is met. For batch tasks, select **Any attachment** and set the minimum to 2. As you keep typing, trigger and title matches take priority. You can turn off attachment sorting below the template list.
- **Import and export**: Use **Export** to copy the selected templates or save them as a JSON file. Check the template text for private details or paths before sharing. Use **Import** to read templates from the clipboard or a file and preview them first. Identical templates are skipped. For matching triggers, skip, overwrite, or keep both. Keeping both assigns a new trigger such as `/review-2`.

---

## Supported Agents & Terminals

### Terminal CLIs (launched through a standard terminal + `AgentHere.Shim`, or an agentic terminal)

| Agent | Default command | Launch modes |
| --- | --- | --- |
| **Pi** | `pi` | `Interactive`, `Print` (`pi --print`) |
| **OpenCode CLI** | `opencode` | `TUI`, `Mini` (`opencode mini`), `Run` (`opencode run`) |
| **Codex CLI** | `codex` | `Interactive`, `Exec` (`codex exec --skip-git-repo-check`) |
| **Claude Code** | `claude` | `Interactive`, `Print` (`claude -p`) |
| **Antigravity CLI** | `agy` | `Interactive` (`--prompt-interactive`), `Print` (`--print`) |
| **OMP** | `omp` | `Interactive`, `Print` (`omp --print`) |
| **Devin CLI** | `devin` | `Interactive`, `Print` (`devin --print`) |
| **Factory Droid** | `droid` | `Interactive`, `Exec` (`droid exec`, read-only by default) |
| **Grok Build** (formerly Cursor CLI) | `grok` | `Interactive`, `Print` (`grok -p`, auto-approves tool calls) |

### Desktop apps

| Agent | Protocol / executable | How the prompt is delivered |
| --- | --- | --- |
| **OpenCode Desktop** | `opencode://` / `opencode-desktop.exe` / `OpenCode.exe` | Sent directly to a session through the API |
| **OpenChamber** | `openchamber://` / `OpenChamber.exe` | Sent directly to a session through the API |
| **ChatGPT (Codex)** | `codex://` / `ChatGPT.exe` | Opened by deep link with the prompt prefilled (not sent automatically) |
| **Claude Desktop** | `claude://` / `claude-desktop.exe` | Opened by deep link with the prompt prefilled (not sent automatically) |

### Terminals

- **Standard terminals** (each supports a custom executable path in Settings):
  - **Windows Terminal** (`wt.exe`): supports `New tab`, `New window`, and `Split pane` window policies
  - **WezTerm**, **Alacritty**, **Tabby**
  - **System console** (`conhost`)
- **Agentic terminals** (each supports a custom executable path in Settings):
  - **Herdr** (`herdr-app.exe`): supports `Reuse space tab` (new tab in a matching folder space) and `New space`
  - **Kero** (`Kero.exe` / `kero.exe`)
  - **Tern** (`tern.exe`)

---

## Recommended Setup

- **Fast CLI**: `Pi` (`Print` mode), `OpenCode` (`Run`), or `Claude Code` (`Print`) for quick one-shot file tasks with inline Markdown output, or `Interactive` mode in `Windows Terminal` for multi-turn sessions.
- **Desktop app**: **OpenCode Desktop**, which arranges sessions like browser tabs for ad-hoc folders, offers the best support for one-click send, and includes free models out of the box with no extra setup.
- **Voice input**: Pair with a global dictation tool such as [Hex](https://github.com/anomalyco/hex) or `Win + H` to speak your prompt directly into the launcher and press `Enter`.

![One-shot Print mode renders the agent's Markdown reply right inside the launcher, with Follow Up and Copy Result actions](assets/readme/inline-output-en.png)

---

## Keyboard Shortcuts

Open **Settings → Shortcuts** with `agenthere --open-settings=shortcuts` (or `--open-settings=hotkeys`). You can enable the global shortcut and change it along with the three launcher switching shortcuts below. Each switching shortcut goes back when you add `Shift` (for example `Alt + T` → `Alt + Shift + T`); a switching shortcut that already uses `Shift` has no reverse. Press a combination or type its name, then click **Save**. Switching shortcuts must include `Alt` or `Ctrl`. If another app has registered the same shortcut, you can still save it, but that app may intercept it.

Selected text and file capture options remain under **Activation**.

### Launcher

| Default shortcut | Action |
| --- | --- |
| `Alt + Space` | Show or hide the launcher from any app (when enabled) |
| `Alt + T` / `Alt + Shift + T` | Next / previous agent |
| `Alt + L` / `Alt + Shift + L` | Next / previous launch mode for the current CLI |
| `Alt + M` / `Alt + Shift + M` | Next / previous model |
| `Enter` | Send the task / run once (opens the agent for prefill-only or clipboard targets) |
| `Ctrl + Enter` | Open the agent directly, or run in a terminal instead of showing inline output |
| `Shift + Enter` | New line in the prompt box |
| `Tab` / `Shift + Tab` | Press `Tab` or `Enter` to pick the highlighted template. Use `Tab` to move forward through its fields and the prompt box, or `Shift + Tab` to move back |
| `↑` / `↓` | Move through the `/` template suggestions, or browse recent prompt history when the list is closed |
| `Ctrl + V` / `Shift + Insert` | Paste text or attach files and images |
| `Enter` in the result view | Copy the completed result or retry in a terminal after failure |
| `Ctrl + Shift + C` | Copy the current inline output |
| `Esc` | Close the dropdown or suggestions, remove the active template, then hide the launcher on successive presses |

### Settings window

- `Ctrl + S`: Save changes on the current page after recording a shortcut or editing a form
- `Esc`: Cancel shortcut recording, dismiss a dialog, or close Settings

## Command Line

The `agenthere` command opens the launcher and can fill it in. Nothing is sent until you press `Enter`.

```powershell
agenthere [path...] [--dir <folder>] [--files <path...>] [--prompt <text>] [--target <agent>] [--template <trigger>]
```

| Option | Effect |
| --- | --- |
| `path...` / `--files <path...>` | Attach files or folders. A single folder opens as the working folder instead. Relative paths resolve against the current folder. |
| `--dir <folder>` (or `--cwd`) | Working folder. Without it, the current folder is used when it contains the attachments, otherwise their shared parent folder. |
| `--prompt <text>` | Text for the prompt box. |
| `--target <agent>` | Agent for this launch only, by id (`claude`, `codex`, `opencode`, `pi`...) or display name. |
| `--template <trigger>` | `/` template to apply, with or without the slash (`review` or `/review`). |

Examples:

```powershell
agenthere src\app.ts --template review --target claude
agenthere --dir D:\repo --files D:\logs\build.log --prompt "Why does the build fail?"
```

Other tools can call the same command: point a Directory Opus, Total Commander, OneCommander, or AutoHotkey action at `agenthere --files <selected files>`. You can also turn on **Send to → AgentHere** under **General** in Settings (or during installation).

Notes: `agenthere.cmd` (used when the context menu is not registered as a sparse package) passes arguments through `cmd.exe`, which can alter `%` and unbalanced quotes; call `AgentHere.Desktop.exe` directly for complex prompts. In Git Bash, write templates without the leading slash, since MSYS rewrites `/review` into a path.

---

## Requirements

- **OS**: Windows 10 (2004 / `10.0.19041.0` or later) or Windows 11, x64
- **Terminal** (for terminal CLI targets, any one of): Windows Terminal (`wt.exe`), WezTerm, Alacritty, Tabby, Herdr, Kero, Tern, or the built-in system console (`conhost`)
- **Additional requirements for building from source and local development registration**:
  - [.NET 10 SDK](https://dotnet.microsoft.com/)
  - Visual Studio / Build Tools with the **x64 C++ build tools** (to compile `AgentHere.ExplorerCommand`)
  - Windows **Developer Mode** (or sideloading allowed), to register the unsigned development sparse package

---

## Install and Build

### Install (recommended)

Download the latest `AgentHere-Setup-<version>-win-x64.exe` from [GitHub Releases](https://github.com/Theochenxiyuan/AgentHere/releases) and run it. The installer imports the package signing certificate and offers an optional (checked by default) task to register the File Explorer context menu—uncheck it if you only need the global hotkey and `agenthere` command, or register/unregister anytime under **General** in Settings. A separate task, unchecked by default, adds **Send to → AgentHere** to File Explorer. On first launch, a 3-step onboarding wizard scans your installed agents and terminals so you can enable them right away.

> [!NOTE]
> **Windows SmartScreen and administrator prompt**: To register the Windows 11 native top-level context menu via a Sparse Package, the installer requests administrator privileges and installs an open-source self-signed package certificate. Because the installer is not signed with a commercial EV code-signing certificate, Windows SmartScreen may show *"Windows protected your PC"*—choose **More info → Run anyway** to proceed. All official installers are built transparently by [GitHub Actions](.github/workflows/release.yml) and published alongside `SHA256SUMS.txt` for verification.

Starting with 1.1.0, AgentHere updates itself: when a new version shows up in **About → About & Reset** in Settings or in the tray menu, choose **Download and Install**. The installer is checked against the `SHA256SUMS.txt` checksum and signing certificate thumbprint from the release; if verification fails, AgentHere opens the download in your browser instead. Version 1.0.x needs a one-time manual install of 1.1.0.

### Build from source

#### 1. Full build

From the repository root:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Configuration Release
```

This restores and builds the .NET solution (`AgentHere.slnx`), builds the C++ COM extension `AgentHere.ExplorerCommand.dll` with MSBuild, generates the `.ico` icon, and runs the unit tests (add `-SkipTests` to skip them).

#### 2. Register the File Explorer context menu

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\install-explorer-integration.ps1 -Configuration Release
```

The script builds the project (skip with `-NoBuild`), stages the output in `artifacts\explorer-integration\Release`, and registers the sparse package (`Package.appxmanifest`).

> [!NOTE]
> If the context menu entry does not appear right away, click **Restart Explorer** under **General → File Explorer Context Menu** in Settings, or restart `explorer.exe` / sign out and back in.

#### 3. Quick hot update for .NET / UI-only changes

If you did not change the C++ extension, the manifest, or the icon, rebuild .NET, replace the program files in `artifacts\explorer-integration\Release`, and start it in the background:

```powershell
dotnet build AgentHere.slnx --configuration Release
Get-Process -Name 'AgentHere.Desktop' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 250
Copy-Item -Path 'src\AgentHere.Desktop\bin\Release\net10.0-windows10.0.19041.0\*' -Destination 'artifacts\explorer-integration\Release' -Recurse -Force
Start-Process -FilePath '.\artifacts\explorer-integration\Release\AgentHere.Desktop.exe' -ArgumentList '--background'
```

#### 4. Run unit tests

```powershell
dotnet build AgentHere.slnx --configuration Release
dotnet test AgentHere.slnx --configuration Release --no-build
```

#### 5. Uninstall the context menu integration

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\uninstall-explorer-integration.ps1
```

To fully release the shell extension DLL afterwards, restart File Explorer or sign out and back in.

#### 6. Package the release installer (self-contained + sparse MSIX + Inno Setup)

With [Inno Setup 6](https://jrsoftware.org/isdl.php) installed (`winget install JRSoftware.InnoSetup`), build the end-user `.exe` installer:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\package-release.ps1 -Version 1.0.0
```

The output is `artifacts\release\AgentHere-Setup-1.0.0-win-x64.exe` plus `SHA256SUMS.txt`. Pass `-CertificatePfxPath` / `-CertificatePassword` to sign with a fixed certificate; otherwise a local build creates a temporary self-signed certificate and deletes it afterwards. The installer and the MSIX are signed with the same certificate, and its thumbprint is embedded in the app so in-app updates can verify the installer.

Pushing a `v*` tag (for example `git tag v1.0.0 && git push origin v1.0.0`) makes GitHub Actions build and publish a release. Configure the repository secrets `SIGNING_PFX_BASE64` (the PFX in Base64) and `SIGNING_PFX_PASSWORD` first; tag releases fail without them. When rotating certificates, trust additional thumbprints with the repository variable `UPDATE_SIGNER_THUMBPRINTS`.

---

## Project Structure

```text
explorer-ai-launcher/
├── .github/workflows/
│   ├── ci.yml                        # CI build and unit tests
│   ├── release.yml                   # Tag-triggered release installer build and publish
│   └── website.yml                   # Build and deploy the website to GitHub Pages
├── website/                          # Bilingual Astro landing page
├── AgentHere.slnx                    # .NET 10 solution
├── assets/readme/                    # README images
├── Directory.Build.props             # Global C# build settings (Nullable, WarningsAsErrors)
├── scripts/
│   ├── build.ps1                     # Full build (.NET + C++ + icon + tests)
│   ├── install-explorer-integration.ps1   # Sparse package staging and registration
│   ├── uninstall-explorer-integration.ps1 # Context menu integration removal
│   ├── package-release.ps1           # Release packaging (self-contained + MSIX + Inno Setup)
│   ├── new-launcher-icon.ps1         # Icon generation
│   └── installer/AgentHere.iss       # Inno Setup installer script
├── src/
│   ├── AgentHere.Core/               # Core library: activation protocol, config, templates, command and terminal launch building
│   ├── AgentHere.Desktop/            # WPF + WinForms tray app, floating launcher, and settings window
│   ├── AgentHere.Shim/               # CLI launch shim (reads the temporary payload and runs the target CLI)
│   ├── AgentHere.ExplorerCommand/    # Native C++ x64 IExplorerCommand COM shell extension
│   └── AgentHere.Packaging/          # Windows 11 sparse package manifest (Package.appxmanifest)
└── tests/
    └── AgentHere.Core.Tests/         # xUnit unit tests
```

---

## Configuration Files and Local Paths

- **User config folder**: `%APPDATA%\AgentHere\`
  - `settings.json`: general preferences, theme, language, terminal policy, and built-in preset overrides
  - `templates.json`: `/` template definitions
  - `custom-targets.json`: optional custom agents (loaded at the end of the launcher list)
- **Logs and local state**: `%LOCALAPPDATA%\AgentHere\`
  - `logs\`: runtime and error logs
  - `settings-window-state.json`: settings window size and position
  - `recent-directories.json`: recently used working folders
  - `prompt-history.json`: recent prompt history
  - `prompt-history-outputs\`: saved one-shot results (only when **Save one-shot results** is on in the History page)
  - `update-state.json`: last update check time and skipped version
  - `onboarding-state.json`: first-run onboarding completion state
- **Pasted clipboard images and long text**: Saved under `<working folder>\.agenthere\images\` and `<working folder>\.agenthere\texts\` by default (hidden folder with its own `.gitignore`, configurable to `%TEMP%\AgentHere\`, auto-pruned after 7 days unless a history entry still uses them)
- **Scratch folder**: `%USERPROFILE%\AgentHere\`, used by quick launch when there is no File Explorer folder and no default folder (created on first use, never cleaned automatically)
- **Send to shortcut**: `%APPDATA%\Microsoft\Windows\SendTo\AgentHere.lnk` (present while **Send to → AgentHere** is enabled)
- **Temporary launch payloads**: `%TEMP%\AgentHere\payloads\`
- **Downloaded update installers**: `%TEMP%\AgentHere\updates\`

> [!TIP]
> After editing the JSON files in `%APPDATA%\AgentHere\` by hand, click **Reload** under **About → Data & Diagnostics** in Settings to apply them right away.

---

## License

AgentHere is released under the [MIT License](LICENSE).
