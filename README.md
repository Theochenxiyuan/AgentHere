# AgentHere

**AgentHere** 是一个面向 Windows 11 的文件资源管理器右键集成与轻量悬浮 Prompt 发射器。在资源管理器中右键文件、文件夹或空白处点击 **Ask Agent Here**，即可带着当前路径与选中项上下文，快速唤起常用的 AI 编程 CLI 或桌面客户端。

---

## 核心特性

- **Windows 11 原生右键集成**：通过 C++ `IExplorerCommand` COM 扩展与 Sparse Package 注册，在文件、文件夹及目录空白处直接显示 **Ask Agent Here** 菜单项，并通过命名管道将上下文秒级送达后台常驻实例。
- **多 Agent 支持**：内置多种终端 CLI 与桌面客户端预设，支持在设置中启用/禁用、调整排序、覆盖路径、追加参数及配置常用模型，也可通过 `custom-targets.json` 扩展自定义目标。
- **`/` 快捷模板系统**：输入 `/` 自动弹出命令联想，支持 `{{files}}`、`{{cwd}}`、`{{input}}` 占位符；内置 `/summarize`、`/explain`、`/refactor`、`/debug` 四个模板，支持增删改排与恢复默认。
- **多模式与模型切换**：支持针对 CLI 切换交互 / 单次执行模式（如 `Interactive`、`Print`、`TUI`、`Mini`、`Run`、`Exec`），并支持从本地服务或 CLI 同步可用模型列表。
- **Windows Terminal 策略控制**：支持新建标签页（`new-tab`）、新建窗口（`new-window`）或当前窗口分屏（`split-pane`），以及非交互任务结束后的终端保留策略（始终保留 / 仅出错时保留 / 自动关闭）。
- **双主题与双语**：内置深色 / 浅色双套视觉主题（支持跟随 Windows 深浅色切换），支持简体中文与英文界面（默认跟随系统）。

---

## 内置支持的 Agent

### 终端 CLI（通过 Windows Terminal + `AgentHere.Shim` 启动）

| Agent | 默认命令 | 支持启动模式 |
| --- | --- | --- |
| **Pi** | `pi` | `Interactive`、`Print` (`pi --print`) |
| **OpenCode CLI** | `opencode` | `TUI`、`Mini` (`opencode mini`)、`Run` (`opencode run`) |
| **Codex CLI** | `codex` | `Interactive`、`Exec` (`codex exec`) |
| **Claude Code** | `claude` | `Interactive`、`Print` (`claude -p`) |
| **Antigravity CLI** | `agy` | `Interactive` (`--prompt-interactive`)、`Print` (`--print`) |
| **OMP** | `omp` | `Interactive`、`Print` (`omp --print`) |

### 桌面客户端

| Agent | 协议 / 可执行文件 | 交互方式 |
| --- | --- | --- |
| **OpenCode Desktop** | `opencode://` / `OpenCode.exe` | API 会话直发 |
| **OpenChamber** | `openchamber://` / `OpenChamber.exe` | API 会话直发 |
| **ChatGPT (Codex)** | `codex://` / `ChatGPT.exe` | DeepLink 打开并预填内容（不自动发送） |
| **Claude Desktop** | `claude://` / `claude-desktop.exe` | DeepLink 打开并预填内容（不自动发送） |

---

## 快捷键

### 发射框

| 快捷键 | 作用 |
| --- | --- |
| `Enter` | 发送任务 / 单次运行（仅预填或剪贴板目标为打开） |
| `Ctrl + Enter` | 直接打开 Agent（附带上下文复制到剪贴板或预填） |
| `Shift + Enter` | 输入框内换行 |
| `Tab` / `Shift + Tab` | 切换 Agent（模板弹层打开时 `Enter` / `Tab` 选中当前模板） |
| `↑` / `↓` | 在 `/` 模板联想列表中上下选择 |
| `Alt + L` | 切换当前 CLI 的启动模式 |
| `Alt + M` | 切换常用模型 |
| `Esc` | 依次关闭下拉弹层 → 关闭模板面板 → 隐藏发射框 |

### 设置窗口

- `Ctrl + S`：保存当前编辑中的 Agent 配置或快捷模板
- `Esc`：取消编辑或关闭弹窗

---

## 环境要求

- **操作系统**：Windows 11（`10.0.22000.0` 及以上，x64）
- **系统设置**：开启 Windows **开发者模式**（或允许旁加载应用），用于注册未签名的 Sparse Package 开发包
- **开发工具**：
  - [.NET 10 SDK](https://dotnet.microsoft.com/)
  - Visual Studio / Build Tools（需安装 **x64 C++ 生成工具**，用于编译 `AgentHere.ExplorerCommand`）
  - Windows Terminal (`wt.exe`)（用于启动终端 CLI 目标）

---

## 构建与安装

### 1. 完整构建

在项目根目录执行：

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Configuration Release
```

该脚本会还原并编译 `.NET` 解决方案（`AgentHere.slnx`）、使用 MSBuild 编译 C++ COM 扩展 `AgentHere.ExplorerCommand.dll`、生成 `.ico` 图标，并运行单元测试（可加 `-SkipTests` 跳过测试）。

### 2. 注册资源管理器右键菜单

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\install-explorer-integration.ps1 -Configuration Release
```

该脚本会自动构建（可通过 `-NoBuild` 跳过）、将产物整理到 `artifacts\explorer-integration\Release`，并注册 Sparse Package（`Package.appxmanifest`）。

> [!NOTE]
> 如果注册后右键菜单没有立即出现，请重启 **Windows 资源管理器（explorer.exe）** 或注销后重新登录。

### 3. 仅修改 .NET / UI 时的快速热更新

如果未改动 C++ 扩展、清单或图标，可以直接重新编译 `.NET` 并替换 `artifacts\explorer-integration\Release` 中的程序文件后后台拉起：

```powershell
dotnet build AgentHere.slnx --configuration Release
Get-Process -Name 'AgentHere.Desktop' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 250
Copy-Item -Path 'src\AgentHere.Desktop\bin\Release\net10.0-windows10.0.22000.0\*' -Destination 'artifacts\explorer-integration\Release' -Recurse -Force
Start-Process -FilePath '.\artifacts\explorer-integration\Release\AgentHere.Desktop.exe' -ArgumentList '--background'
```

### 4. 运行单元测试

```powershell
dotnet build AgentHere.slnx --configuration Release
dotnet test AgentHere.slnx --configuration Release --no-build
```

### 5. 卸载右键集成

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\uninstall-explorer-integration.ps1
```

卸载后如需彻底释放壳层扩展 DLL，可重启资源管理器或注销重登。

### 6. 打包正式安装程序（Self-Contained + Sparse MSIX + Inno Setup）

如果本机已安装 [Inno Setup 6](https://jrsoftware.org/isdl.php)（`winget install JRSoftware.InnoSetup`），可直接生成面向普通用户的 `.exe` 安装向导：

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\package-release.ps1 -Version 1.0.0
```

产出位于 `artifacts\release\AgentHere-Setup-1.0.0-win-x64.exe`；推送 `v*` 标签（如 `git tag v1.0.0 && git push origin v1.0.0`）时，GitHub Actions 也会自动构建并发布到 Releases。

---

## 项目结构

```text
explorer-ai-launcher/
├── AgentHere.slnx                    # .NET 10 解决方案
├── Directory.Build.props             # 全局 C# 编译配置（Nullable、WarningsAsErrors）
├── scripts/
│   ├── build.ps1                     # 全量构建脚本（.NET + C++ + 图标 + 测试）
│   ├── install-explorer-integration.ps1   # Sparse Package 打包与注册脚本
│   ├── uninstall-explorer-integration.ps1 # 卸载右键集成脚本
│   └── new-launcher-icon.ps1         # 图标生成脚本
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
- **错误日志目录**：`%LOCALAPPDATA%\AgentHere\logs\`
- **临时启动载荷**：`%TEMP%\AgentHere\payloads\`

> [!TIP]
> 手动编辑 `%APPDATA%\AgentHere\` 下的 JSON 文件后，可在设置页 **通用设置 → 配置文件** 中点击 **从磁盘重读** 立即生效。
