# AgentHere

[English](README.md) | **简体中文** | [官网](https://theochenxiyuan.github.io/AgentHere/)

**AgentHere** 是一个面向 Windows 10 / Windows 11 的文件资源管理器右键集成与轻量悬浮 Prompt 发射器。在资源管理器中右键文件、文件夹或空白处点击 **Ask Agent Here**（或通过全局快捷键随时呼出），即可带着当前路径与选中项上下文，快速唤起你本机已安装的 AI 编程 CLI 或桌面客户端。

它本身是一个轻量发射器，**不内置模型、也不需要额外订阅**；适合把手边的文件杂活交给能用命令行干活的 agent：把一张原图导出成几个不同尺寸、给一批图片调整颜色、按规则重命名文件、压缩或转码一批视频。

![在资源管理器中右键三张产品照片，点击 Ask Agent Here，让 Pi 把它们缩放并转成 WebP，终端里显示回复，文件夹中出现 exports](assets/readme/hero-zh.webp)

---

## 核心特性

- **原生右键与全局快速呼出**：基于 C++ `IExplorerCommand` COM 扩展，在 Windows 11 默认接入新版一级右键菜单，在 Windows 10 自动降级为传统右键菜单（支持在 Windows 11 设置页手动切换样式），完整支持多选文件、自定义菜单名与命名管道秒级唤起；也可通过**全局快捷键**（默认 `Alt + Space`，可自动读取前台窗口选中文本、资源管理器或桌面中选中的文件，并支持收藏目录、默认目录，以及不在任何项目里时使用的草稿区）、系统托盘、开始菜单、资源管理器 **发送到** 菜单或 `agenthere` 命令行别名随时呼出。
- **多 Agent 支持**：内置多种终端 CLI 与桌面客户端预设，支持在设置中启用/禁用、调整排序、覆盖路径、追加参数及配置常用模型，也可通过 `custom-targets.json` 扩展自定义目标。
- **拖放上下文、剪贴板图片与 `/` 快捷模板**：支持直接拖放文件或文件夹追加上下文，图片附件悬停可预览缩略图；刚复制的**剪贴板图片**会在呼出发射框时以悬浮气泡提示（支持悬停预览、点击或按 `Ctrl+V` 附加，或按时间窗自动附加），粘贴超长文本自动折叠为胶囊；输入 `/` 自动弹出命令联想，支持 `{{files}}`、`{{cwd}}`、`{{input}}` 占位符，内置 6 个模板（`/resize`、`/convert`、`/rename`、`/compress`、`/script`、`/explain`），并支持自定义、填写参数、按附件推荐和导入导出（见[快捷模板](#快捷模板)）。
- **多模式与模型切换**：支持针对 CLI 切换交互 / 单次执行模式（如 `Interactive`、`Print`、`TUI`、`Mini`、`Run`、`Exec`），支持从本地服务或 CLI 同步可用模型列表（OpenCode、Pi、OMP、Antigravity、Codex、Devin、Droid、Grok Build），并为 Claude Code 提供官方常用模型别名预设选择。
- **单次模式内联回显与多轮追问**：`Print`、`Run`、`Exec` 等单次 CLI 模式默认在发射框内直接运行并实时回显结果，自动按 Markdown 渲染（支持标题、列表、表格与可一键复制的代码块卡片），结果中提到的工作目录内文件路径可直接点击打开，无需额外弹出终端窗口；完成后可一键复制结果、**连续附带上下文多轮追问**，或随时改在终端中运行（可在设置中关闭）。
- **Prompt 历史与默认指令**：发射框支持 `↑` / `↓` 回溯历史输入与快速展开最近记录，启动失败自动保留原草稿；设置页提供独立「历史记录」视图（支持搜索、按目录/Agent 筛选、重发、重新编辑与存为模板），并可在「输入与提示词」中配置自动追加的默认指令。
- **多终端支持**：支持 **常规终端**（Windows Terminal、WezTerm、Alacritty、Tabby、系统控制台 `conhost`，均支持自定义程序路径）与 **智能体终端**（Herdr 支持同目录新标签 / 新建 Space 策略，以及 Kero、Tern）；支持 Windows Terminal 窗口策略（`new-tab`、`new-window`、`split-pane`）及非交互任务结束后的终端保留策略（始终保留 / 仅出错时保留 / 自动关闭）。
- **外观、语言与弹出位置**：内置深色 / 浅色双套视觉主题（支持跟随 Windows 深浅色切换）、90%–150% 全局界面缩放、简体中文与英文界面（默认跟随系统），右键与快速启动可分别设置 4 种发射框弹出位置（当前屏幕居中、鼠标上方、鼠标下方、主屏幕居中）以及关闭失焦自动隐藏。
- **首次引导、环境体检与自动更新**：首次启动提供 3 步引导并自动扫描本机已安装的 Agent、终端与集成状态，设置页随时支持「本机环境体检」、右键注册一键修复与重启资源管理器、查看日志目录与一键复制脱敏诊断信息；支持自动检查 GitHub Release 新版本，在应用内校验并静默安装重启。

---

## 快捷模板

输入 `/` 打开模板列表，按 `↑` / `↓` 选择，按 `Enter` 套用。适合当前附件的模板排在前面。

![附上一张照片后输入 /，列表最前面是 /resize、/convert 和 /compress](assets/readme/templates-zh.png)

带参数的模板会在输入框上方显示参数栏。例如选择 `/resize` 后，先填尺寸，再在输入框里补充其他要求。

![选中 /resize 后，在参数栏填入尺寸 1280 × 720，下方补充说明](assets/readme/template-params-zh.png)

在「设置 → 快捷模板 (/)」里可以修改内置模板，也可以新建自己的模板。

- **参数**：在模板正文里，`{{尺寸}}` 是必填项，`{{备注?}}` 是选填项，`{{格式:PNG}}` 带默认值，`{{画质:接近原图|均衡|最小体积}}` 提供选项。
- **推荐条件**：可选择图片、视频、音频、文档、代码或文件夹，也可填写 `.psd, .ai` 等扩展名，各项可组合使用。每个附件都符合条件，并且达到最少附件数时，模板才会排到前面。例如批量处理类模板可以选「任意附件」，最少附件数设为 2。继续输入文字后，优先匹配触发词和标题。模板列表下方可以关闭附件排序。
- **导入与导出**：「导出」可复制分享片段，或把选中的模板保存为 JSON 文件。分享前请检查正文里手写的路径和私密信息。「导入」可从剪贴板或文件读取模板，预览后再确认。相同模板会自动跳过。同名模板可跳过、覆盖或保留两者，保留两者时会生成 `/review-2` 这样的新触发词。

---

## 支持的 Agent 与终端

### 终端 CLI（通过常规终端 + `AgentHere.Shim` 或智能体终端启动）

| Agent | 默认命令 | 支持启动模式 |
| --- | --- | --- |
| **Pi** | `pi` | `Interactive`、`Print` (`pi --print`) |
| **OpenCode CLI** | `opencode` | `TUI`、`Mini` (`opencode mini`)、`Run` (`opencode run`) |
| **Codex CLI** | `codex` | `Interactive`、`Exec` (`codex exec --skip-git-repo-check`) |
| **Claude Code** | `claude` | `Interactive`、`Print` (`claude -p`) |
| **Antigravity CLI** | `agy` | `Interactive` (`--prompt-interactive`)、`Print` (`--print`) |
| **OMP** | `omp` | `Interactive`、`Print` (`omp --print`) |
| **Devin CLI** | `devin` | `Interactive`、`Print` (`devin --print`) |
| **Factory Droid** | `droid` | `Interactive`、`Exec` (`droid exec`，默认只读) |
| **Grok Build**（原 Cursor CLI） | `grok` | `Interactive`、`Print` (`grok -p`，自动批准工具调用) |

### 桌面客户端

| Agent | 协议 / 可执行文件 | 交互方式 |
| --- | --- | --- |
| **OpenCode Desktop** | `opencode://` / `opencode-desktop.exe` / `OpenCode.exe` | API 会话直发 |
| **OpenChamber** | `openchamber://` / `OpenChamber.exe` | API 会话直发 |
| **ChatGPT (Codex)** | `codex://` / `ChatGPT.exe` | DeepLink 打开并预填内容（不自动发送） |
| **Claude Desktop** | `claude://` / `claude-desktop.exe` | DeepLink 打开并预填内容（不自动发送） |

### 终端

- **常规终端**（均可在设置中自定义程序路径）：
  - **Windows Terminal**（`wt.exe`）：支持 `新标签页`、`新窗口`、`分屏窗格` 窗口策略
  - **WezTerm**、**Alacritty**、**Tabby**
  - **系统控制台**（`conhost`）
- **智能体终端**（均可在设置中自定义程序路径）：
  - **Herdr**（`herdr-app.exe`）：支持 `同目录 Space 新建标签页` 与 `新建 Space` 策略
  - **Kero**（`Kero.exe` / `kero.exe`）
  - **Tern**（`tern.exe`）

---

## 推荐搭配

- **快速命令行**：单次文件任务推荐使用 `Pi`（`Print` 模式）、`OpenCode`（`Run`）或 `Claude Code`（`Print`）直接内联回显 Markdown 结果；多轮交互推荐使用 `Windows Terminal` + `Interactive` 模式。
- **桌面客户端**：**OpenCode Desktop**，会话按标签页平铺组织，适合处理临时文件夹任务，对一键发送支持最好，且有免费模型可用，免去配置麻烦。
- **语音输入**：搭配 [Hex](https://github.com/anomalyco/hex) 或 `Win + H` 等全局听写工具，唤起发射框后直接口述需求并回车发送。

![单次 Print 模式直接在发射框内渲染 Markdown 结果，支持附带再问与一键复制](assets/readme/inline-output-zh.png)

---

## 快捷键

在「设置 → 快捷键」中可开启全局呼出，并修改呼出键和下表中的三个切换键。切换键加 `Shift` 即反向切换（如 `Alt + T` → `Alt + Shift + T`）；若切换键本身已含 `Shift`，则没有反向切换。也可用 `agenthere --open-settings=shortcuts` 或 `agenthere --open-settings=hotkeys` 直达。按下组合键或输入键名后，点击「保存」即可生效。切换键必须包含 `Alt` 或 `Ctrl`。其他程序已占用的组合仍可保存，但按键可能被拦截。

选中文本和文件的捕获选项仍在「呼出与启动」页。

### 发射框

| 默认快捷键 | 作用 |
| --- | --- |
| `Alt + Space` | 在任意应用中呼出或收起发射框（需开启） |
| `Alt + T` / `Alt + Shift + T` | 下一个 / 上一个 Agent |
| `Alt + L` / `Alt + Shift + L` | 当前 CLI 的下一个 / 上一个启动模式 |
| `Alt + M` / `Alt + Shift + M` | 下一个 / 上一个模型 |
| `Enter` | 发送任务 / 单次运行（仅预填或剪贴板目标为打开） |
| `Ctrl + Enter` | 直接打开 Agent；开启单次结果回显时改在终端中运行 |
| `Shift + Enter` | 输入框内换行 |
| `Tab` / `Shift + Tab` | 联想列表展开时按 `Tab` 或 `Enter` 选中模板。选中后用 `Tab` 正向、`Shift + Tab` 反向切换参数和输入框 |
| `↑` / `↓` | 在 `/` 模板联想列表中上下选择；未展开模板时回溯最近 Prompt 历史 |
| `Ctrl + V` / `Shift + Insert` | 粘贴文本或附加文件、图片 |
| 结果视图中的 `Enter` | 复制已完成的结果；运行失败时转到终端重试 |
| `Ctrl + Shift + C` | 复制当前内联回显结果 |
| `Esc` | 依次关闭下拉菜单或模板联想、移除当前模板、隐藏发射框 |

### 设置窗口

- `Ctrl + S`：结束快捷键录制或编辑表单后，保存当前页的修改
- `Esc`：取消快捷键录制、关闭弹窗或关闭设置窗口

## 命令行

`agenthere` 命令会打开发射框，并可预先填好内容。按 `Enter` 之前不会发送任何内容。

```powershell
agenthere [路径...] [--dir <文件夹>] [--files <路径...>] [--prompt <文本>] [--target <Agent>] [--template <触发词>]
```

| 参数 | 作用 |
| --- | --- |
| `路径...` / `--files <路径...>` | 挂入文件或文件夹。只给一个文件夹时，它会作为工作目录打开。相对路径按当前目录解析。 |
| `--dir <文件夹>`（或 `--cwd`） | 工作目录。未指定时，若当前目录包含所有附件则使用当前目录，否则使用附件共同的上级目录。 |
| `--prompt <文本>` | 填入输入框的内容。 |
| `--target <Agent>` | 仅本次使用的 Agent，可写 ID（`claude`、`codex`、`opencode`、`pi` 等）或显示名称。 |
| `--template <触发词>` | 要套用的 `/` 模板，可带或不带斜杠（`review` 或 `/review`）。 |

示例：

```powershell
agenthere src\app.ts --template review --target claude
agenthere --dir D:\repo --files D:\logs\build.log --prompt "为什么构建失败？"
```

其他工具也可以调用同一命令：在 Directory Opus、Total Commander、OneCommander 或 AutoHotkey 中把动作设为 `agenthere --files <选中的文件>` 即可。也可以在设置页「通用」（或安装时）开启 **发送到 → AgentHere**。

注意：`agenthere.cmd`（右键菜单未以稀疏包注册时使用）经由 `cmd.exe` 转发参数，`%` 和不成对的引号可能被改写；复杂的提示词可直接调用 `AgentHere.Desktop.exe`。在 Git Bash 中模板请省略开头的斜杠，因为 MSYS 会把 `/review` 改写成路径。

---

## 环境要求

- **操作系统**：Windows 10（2004 / `10.0.19041.0` 及以上）或 Windows 11，x64
- **终端环境**（用于启动终端 CLI 目标，任选其一）：Windows Terminal (`wt.exe`)、WezTerm、Alacritty、Tabby、Herdr、Kero、Tern，或系统自带控制台 (`conhost`)
- **从源码构建与本地开发注册额外要求**：
  - [.NET 10 SDK](https://dotnet.microsoft.com/)
  - Visual Studio / Build Tools（需安装 **x64 C++ 生成工具**，用于编译 `AgentHere.ExplorerCommand`）
  - 开启 Windows **开发者模式**（或允许旁加载应用），用于注册未签名的 Sparse Package 开发包

---

## 安装与构建

### 直接安装（推荐）

前往 [GitHub Releases](https://github.com/Theochenxiyuan/AgentHere/releases) 下载最新的 `AgentHere-Setup-<version>-win-x64.exe` 安装向导并运行。安装程序会自动导入包签名证书，并默认勾选注册文件资源管理器右键菜单（如仅需全局快捷键与 `agenthere` 命令行，可在安装选项中取消勾选，也可随时在设置页「通用」中注册或解除注册）；另有一个默认不勾选的选项，可把 **发送到 → AgentHere** 加入资源管理器；首次启动时会出现 3 步引导并扫描本机已安装的 Agent 与终端，开箱即可启用。

> [!NOTE]
> **关于 Windows SmartScreen 与管理员权限提示**：为了在 Windows 11 上接入原生一级右键菜单，安装程序需要管理员权限将 Sparse Package 的开源自签名证书导入本机并注册壳层扩展。由于未使用商业 EV 代码签名证书，首次运行安装包时 Windows SmartScreen 可能会提示「Windows 已保护你的电脑」，点击 **更多信息 → 仍要运行** 即可继续。所有正式安装包均由公开的 [GitHub Actions 工作流](.github/workflows/release.yml) 自动构建，并在 Release 中附带 `SHA256SUMS.txt` 供核对校验。

从 1.1.0 起支持应用内更新：设置页 **关于 → 关于与重置** 或托盘菜单出现新版本时，可直接「下载并安装」。安装包会先核对 Release 中 `SHA256SUMS.txt` 的校验值和签名证书指纹，校验不通过时改为在浏览器中下载。1.0.x 需要手动下载安装一次 1.1.0。

### 从源码构建与开发

#### 1. 完整构建

在项目根目录执行：

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Configuration Release
```

该脚本会还原并编译 `.NET` 解决方案（`AgentHere.slnx`）、使用 MSBuild 编译 C++ COM 扩展 `AgentHere.ExplorerCommand.dll`、生成 `.ico` 图标，并运行单元测试（可加 `-SkipTests` 跳过测试）。

#### 2. 注册资源管理器右键菜单

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\install-explorer-integration.ps1 -Configuration Release
```

该脚本会自动构建（可通过 `-NoBuild` 跳过）、将产物整理到 `artifacts\explorer-integration\Release`，并注册 Sparse Package（`Package.appxmanifest`）。

> [!NOTE]
> 如果注册后右键菜单没有立即出现，可在设置页 **通用 → 资源管理器右键菜单** 中点击 **重启资源管理器**，或手动重启 `explorer.exe` / 注销重登。

#### 3. 仅修改 .NET / UI 时的快速热更新

如果未改动 C++ 扩展、清单或图标，可以直接重新编译 `.NET` 并替换 `artifacts\explorer-integration\Release` 中的程序文件后后台拉起：

```powershell
dotnet build AgentHere.slnx --configuration Release
Get-Process -Name 'AgentHere.Desktop' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 250
Copy-Item -Path 'src\AgentHere.Desktop\bin\Release\net10.0-windows10.0.19041.0\*' -Destination 'artifacts\explorer-integration\Release' -Recurse -Force
Start-Process -FilePath '.\artifacts\explorer-integration\Release\AgentHere.Desktop.exe' -ArgumentList '--background'
```

#### 4. 运行单元测试

```powershell
dotnet build AgentHere.slnx --configuration Release
dotnet test AgentHere.slnx --configuration Release --no-build
```

#### 5. 卸载右键集成

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\uninstall-explorer-integration.ps1
```

卸载后如需彻底释放壳层扩展 DLL，可重启资源管理器或注销重登。

#### 6. 打包正式安装程序（Self-Contained + Sparse MSIX + Inno Setup）

如果本机已安装 [Inno Setup 6](https://jrsoftware.org/isdl.php)（`winget install JRSoftware.InnoSetup`），可直接生成面向普通用户的 `.exe` 安装向导：

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\package-release.ps1 -Version 1.0.0
```

产出位于 `artifacts\release\AgentHere-Setup-1.0.0-win-x64.exe` 与 `SHA256SUMS.txt`。传入 `-CertificatePfxPath` / `-CertificatePassword` 时使用固定签名证书，否则本地构建临时生成自签名证书（用后删除）。安装包与 MSIX 使用同一证书签名，证书指纹会写入程序，用于应用内更新时核对安装包。

推送 `v*` 标签（如 `git tag v1.0.0 && git push origin v1.0.0`）时，GitHub Actions 会自动构建并发布到 Releases。发布前需要在仓库中配置 Secret `SIGNING_PFX_BASE64`（PFX 的 Base64）与 `SIGNING_PFX_PASSWORD`，缺少时标签发布直接失败；更换证书时，可通过 Repository Variable `UPDATE_SIGNER_THUMBPRINTS` 额外信任新证书指纹。

---

## 项目结构

```text
explorer-ai-launcher/
├── .github/workflows/
│   ├── ci.yml                        # CI 构建与单元测试工作流
│   ├── release.yml                   # Tag 触发的正式安装包构建与发布工作流
│   └── website.yml                   # 构建官网并部署到 GitHub Pages
├── website/                          # 中英文 Astro 产品官网
├── AgentHere.slnx                    # .NET 10 解决方案
├── assets/readme/                    # README 示意图
├── Directory.Build.props             # 全局 C# 编译配置（Nullable、WarningsAsErrors）
├── scripts/
│   ├── build.ps1                     # 全量构建脚本（.NET + C++ + 图标 + 测试）
│   ├── install-explorer-integration.ps1   # Sparse Package 打包与注册脚本
│   ├── uninstall-explorer-integration.ps1 # 卸载右键集成脚本
│   ├── package-release.ps1           # 正式发布打包脚本（Self-Contained + MSIX + Inno Setup）
│   ├── new-launcher-icon.ps1         # 图标生成脚本
│   └── installer/AgentHere.iss       # Inno Setup 安装向导脚本
├── src/
│   ├── AgentHere.Core/               # 核心库：激活协议、配置读写、模板渲染、命令与终端启动构建
│   ├── AgentHere.Desktop/            # WPF + WinForms 托盘主程序、悬浮发射框与设置窗口
│   ├── AgentHere.Shim/               # CLI 启动垫片（读取临时 payload 并执行目标 CLI）
│   ├── AgentHere.ExplorerCommand/    # 原生 C++ x64 IExplorerCommand COM Shell 扩展
│   └── AgentHere.Packaging/          # Windows 11 Sparse Package 清单（Package.appxmanifest）
└── tests/
    └── AgentHere.Core.Tests/         # xUnit 单元测试
```

---

## 配置文件与本地路径

- **用户配置目录**：`%APPDATA%\AgentHere\`
  - `settings.json`：通用偏好、主题、语言、终端策略与内置预设覆盖配置
  - `templates.json`：`/` 快捷模板定义
  - `custom-targets.json`：可选自定义 Agent 列表（会在发射框列表末尾加载）
- **日志与本地状态目录**：`%LOCALAPPDATA%\AgentHere\`
  - `logs\`：运行与异常日志
  - `settings-window-state.json`：设置窗口尺寸与位置状态
  - `recent-directories.json`：最近使用的工作目录列表
  - `prompt-history.json`：最近 Prompt 历史记录
  - `prompt-history-outputs\`：保存的单次模式结果（仅在历史记录页开启「保存单次模式结果」后生成）
  - `update-state.json`：上次检查更新的时间与已跳过的版本
  - `onboarding-state.json`：首次启动引导完成状态
- **剪贴板粘贴图片与超长文本**：默认保存在 `<当前工作目录>\.agenthere\images\` 与 `<当前工作目录>\.agenthere\texts\`（隐藏目录并自带 `.gitignore`；也可在设置中改为 `%TEMP%\AgentHere\`，超过 7 天自动清理，历史记录仍在使用的文件除外）
- **草稿区**：`%USERPROFILE%\AgentHere\`，快速启动时没有资源管理器目录、也没有默认目录时使用（首次使用时创建，不会自动清理）
- **「发送到」快捷方式**：`%APPDATA%\Microsoft\Windows\SendTo\AgentHere.lnk`（在开启 **发送到 → AgentHere** 时生成）
- **临时启动载荷**：`%TEMP%\AgentHere\payloads\`
- **更新安装包下载目录**：`%TEMP%\AgentHere\updates\`

> [!TIP]
> 手动编辑 `%APPDATA%\AgentHere\` 下的 JSON 文件后，可在设置页 **关于 → 数据与诊断** 中点击 **从磁盘重读** 立即生效。

---

## 许可证

本项目基于 [MIT 许可证](LICENSE) 开源。
