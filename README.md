# AgentHere

**English** | [简体中文](README.zh-CN.md)

**AgentHere** adds an **Ask Agent Here** command to the Windows 10 / Windows 11 File Explorer context menu, plus a lightweight floating prompt launcher. Right-click a file, a folder, or empty space, and AgentHere opens your favorite AI coding CLI or desktop app with the current folder and selected items already attached as context.

It is built for handing quick file chores to an agent that works through the command line: export an image at several sizes, adjust the colors of a batch of photos, rename files by a rule, or compress and transcode a batch of videos.

![Right-click three product photos in File Explorer, choose Ask Agent Here, ask Pi in interactive mode to resize them and convert them to WebP, and watch the exports folder appear as the agent replies](assets/readme/hero-en.webp)

---

## Features

- **Native Windows 10 / 11 context menu**: A C++ `IExplorerCommand` COM extension appears in the modern top-level context menu on Windows 11 and falls back to the classic context menu on Windows 10 (you can also switch menu styles on Windows 11 in Settings). It supports multi-selection, a custom menu title, and near-instant activation over a named pipe. Settings includes an integration status check, one-click repair, and an Explorer restart button.
- **Many agents**: Built-in presets for terminal CLIs and desktop apps. Enable, disable, reorder, override paths, append arguments, and configure favorite models in Settings, or add your own targets with `custom-targets.json`.
- **Drag-and-drop context and `/` templates**: Drop files or folders onto the launcher to attach them. Type `/` to bring up template suggestions with `{{files}}`, `{{cwd}}`, and `{{input}}` placeholders. Six templates ship by default: four for everyday file chores (`/resize`, `/convert`, `/rename`, `/compress`), `/script` for writing a reusable script, and `/explain` for finding out what a script or config file does, and you can add, edit, delete, reorder, or restore them.
- **Launch modes and models**: Switch CLIs between interactive and one-shot modes (such as `Interactive`, `Print`, `TUI`, `Mini`, `Run`, `Exec`). Sync available models from a local server or CLI (OpenCode, Pi, OMP, Antigravity, Codex, Devin, Droid, Grok Build), and pick from preset official model aliases for Claude Code.
- **Inline one-shot output**: One-shot CLI modes (`Print`, `Run`, `Exec`) run directly inside the launcher and stream the reply as rendered Markdown (headings, lists, tables, and copyable code cards) without opening a terminal window. File paths in the reply that point into the working folder open with a click. Copy the result, carry it into a follow-up prompt, or switch the run to a terminal anytime (can be toggled off in Settings).
- **Standard and agentic terminals**: Supports **standard terminals** (Windows Terminal, WezTerm, Alacritty, Tabby, and the system console `conhost`, each with a custom program path) and **agentic terminals** (Herdr, with a new tab in the same folder or a new Space, Kero, and Tern). Choose a Windows Terminal window policy (`new-tab`, `new-window`, `split-pane`) and whether to keep the terminal open after a one-shot task (always, only on error, or close automatically).
- **Appearance, language, and placement**: Dark and light themes (optionally following Windows), 90%–150% UI scale, and Simplified Chinese and English UI (follows the system by default). The context menu and quick launch each have 4 launcher positions (center of current screen, above the cursor, below the cursor, center of primary screen), and auto-hide on focus loss can be turned off.
- **Diagnostics and updates**: Open the log folder, copy redacted diagnostic info, or restore default settings in one click. AgentHere can check GitHub Releases for new versions, then download, verify, and install them in the app and restart automatically.

![Type / in the launcher to pick a template, such as /resize or /rename](assets/readme/templates-en.png)

---

## Supported Agents & Terminals

### Terminal CLIs (launched through a standard terminal + `AgentHere.Shim`, or an agentic terminal)

| Agent | Default command | Launch modes |
| --- | --- | --- |
| **Pi** | `pi` | `Interactive`, `Print` (`pi --print`) |
| **OpenCode CLI** | `opencode` | `TUI`, `Mini` (`opencode mini`), `Run` (`opencode run`) |
| **Codex CLI** | `codex` | `Interactive`, `Exec` (`codex exec`) |
| **Claude Code** | `claude` | `Interactive`, `Print` (`claude -p`) |
| **Antigravity CLI** | `agy` | `Interactive` (`--prompt-interactive`), `Print` (`--print`) |
| **OMP** | `omp` | `Interactive`, `Print` (`omp --print`) |
| **Devin CLI** | `devin` | `Interactive`, `Print` (`devin --print`) |
| **Factory Droid** | `droid` | `Interactive`, `Exec` (`droid exec`, read-only by default) |
| **Grok Build** (formerly Cursor CLI) | `grok` | `Interactive`, `Print` (`grok -p`, auto-approves tool calls) |

### Desktop apps

| Agent | Protocol / executable | How the prompt is delivered |
| --- | --- | --- |
| **OpenCode Desktop** | `opencode://` / `OpenCode.exe` | Sent directly to a session through the API |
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

### Launcher

| Shortcut | Action |
| --- | --- |
| `Enter` | Send the task / run once (opens the agent for prefill-only or clipboard targets) |
| `Ctrl + Enter` | Open the agent directly (context is copied to the clipboard or prefilled) |
| `Shift + Enter` | New line in the prompt box |
| `Tab` / `Shift + Tab` | Switch agents (while the template list is open, `Enter` / `Tab` picks the current template) |
| `↑` / `↓` | Move through the `/` template suggestions |
| `Alt + L` | Switch the launch mode of the current CLI |
| `Alt + M` | Switch between favorite models |
| `Ctrl + Shift + C` | Copy the current inline output |
| `Esc` | Close the open dropdown → close the template list → hide the launcher |

### Settings window

- `Ctrl + S`: Save the agent configuration or template being edited
- `Esc`: Cancel editing or close the dialog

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

Download the latest `AgentHere-Setup-<version>-win-x64.exe` from [GitHub Releases](https://github.com/Theochenxiyuan/AgentHere/releases) and run it. The installer imports the package signing certificate and registers the File Explorer context menu for you.

Starting with 1.1.0, AgentHere updates itself: when a new version shows up in **General → About & Reset** in Settings or in the tray menu, choose **Download and Install**. The installer is checked against the `SHA256SUMS.txt` checksum and signing certificate thumbprint from the release; if verification fails, AgentHere opens the download in your browser instead. Version 1.0.x needs a one-time manual install of 1.1.0.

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
> If the context menu entry does not appear right away, click **Restart Explorer** under **General → Context menu integration** in Settings, or restart `explorer.exe` / sign out and back in.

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

#### 6. Regenerate the README images

The README images are rendered offscreen by `tools/AgentHere.ReadmeImages` (using `ffmpeg` with `libwebp_anim` to encode the animated hero WebP). The launcher is the real WPF UI filled with made-up sample data, and File Explorer, its context menu, and the terminal are mockups; nothing is read from your files or settings. Regenerate them after changing the launcher UI:

```powershell
dotnet build tools\AgentHere.ReadmeImages\AgentHere.ReadmeImages.csproj --configuration Release
.\tools\AgentHere.ReadmeImages\bin\Release\net10.0-windows10.0.19041.0\AgentHere.ReadmeImages.exe --out assets\readme
```

To get an MP4 version of the hero animation for sharing (needs `ffmpeg` with `libx264`), add `--video` and write it outside `assets\readme`, for example `--out artifacts\readme-video --video`.

#### 7. Package the release installer (self-contained + sparse MSIX + Inno Setup)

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
│   └── release.yml                   # Tag-triggered release installer build and publish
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
├── tests/
│   └── AgentHere.Core.Tests/         # xUnit unit tests
└── tools/
    └── AgentHere.ReadmeImages/       # Offscreen renderer for the README images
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
  - `update-state.json`: last update check time and skipped version
- **Temporary launch payloads**: `%TEMP%\AgentHere\payloads\`
- **Downloaded update installers**: `%TEMP%\AgentHere\updates\`

> [!TIP]
> After editing the JSON files in `%APPDATA%\AgentHere\` by hand, click **Reload** under **General → Configuration files** in Settings to apply them right away.

---

## License

AgentHere is released under the [MIT License](LICENSE).
