export type Language = 'zh' | 'en';

export const repo = 'https://github.com/Theochenxiyuan/AgentHere';
export const base = import.meta.env.BASE_URL;
export const download = repo + '/releases/latest';

export const scenes = [
  {
    file: '01-hero',
    zh: [
      '右键启动',
      '在资源管理器中选中三张照片，右键选择 Ask Agent Here。发射框会自动带上当前文件夹和选中的照片。',
    ],
    en: [
      'Right-click to launch',
      'Select three photos in File Explorer, right-click, and choose Ask Agent Here. The launcher opens with the current folder and all three photos attached.',
    ],
  },
  {
    file: '02-agents',
    zh: [
      '切换 Agent',
      '指令写好后，按 Alt + T 切换 Agent。选中 Claude Code 后，按 Alt + L 切换运行模式，按 Alt + M 切换模型。',
    ],
    en: [
      'Switch agents',
      'Press Alt + T to switch agents without retyping your prompt. With Claude Code selected, use Alt + L to change modes and Alt + M to change models.',
    ],
  },
  {
    file: '03-templates',
    zh: [
      '快捷模板',
      '输入 /，适合附件的模板排在前面。选中 /compress，写好要求，再选画质。模板还能导出分享。',
    ],
    en: [
      'Use templates',
      'Type / and templates that suit your attachments come first. Pick /compress, add your instructions, then choose the quality. You can also export templates to share them.',
    ],
  },
  {
    file: '04-quick-launch',
    zh: [
      '快捷键呼出',
      '在记事本里选中几行文字，按 Alt + Space 呼出发射框。选中的文字会自动附上，省去复制粘贴。',
    ],
    en: [
      'Launch by hotkey',
      'Select a few lines in Notepad and press Alt + Space. The launcher opens with the selected text already attached.',
    ],
  },
  {
    file: '05-context',
    zh: [
      '拖放与粘贴',
      '刚截的报错图会出现在发射框上方，点一下就能附上。再拖入视频和字幕文件，粘贴日志。长文本会自动折叠。',
    ],
    en: [
      'Drag and paste',
      'The screenshot you just took pops up above the launcher. Click to attach it, drag in the video and subtitles, then paste the log. Long text collapses into a compact attachment.',
    ],
  },
  {
    file: '06-inline',
    zh: [
      '带着结果追问',
      '在发射框里直接查看 Agent 列出的大文件。点击「附带再问」，就能带着这份清单继续提问。',
    ],
    en: [
      'Follow up',
      'Review the list of large files as it appears in the launcher. Start a follow-up with the list already attached.',
    ],
  },
];

export const faq = {
  zh: [
    [
      'AgentHere 是免费的吗？',
      'AgentHere 采用 MIT 许可证，免费开源，无需额外订阅。你使用的 Agent 或模型服务可能单独收费。',
    ],
    [
      '使用前需要安装什么？',
      '需要 Windows 10 2004 或更高版本，或 Windows 11，均为 x64。请先安装并配置至少一个支持的 Agent，首次启动时 AgentHere 会扫描本机环境。',
    ],
    [
      '文件会被上传吗？',
      'AgentHere 会把当前目录、选中文件的路径和你的指令交给所选 Agent。它可能读取文件并将内容发送给模型服务。处理敏感文件前，请检查该 Agent 的权限和数据政策。',
    ],
    [
      '为什么安装时会有 Windows 提示？',
      '注册资源管理器右键菜单需要管理员权限和本机证书。首次运行也可能触发 SmartScreen。请从官方 GitHub Releases 下载安装包，核对同一版本的 SHA256SUMS.txt。',
    ],
    [
      '可以只用快捷键，或卸载右键菜单吗？',
      '可以。安装时取消勾选右键菜单，或在设置的「通用」页解除注册。要移除整个应用，请在 Windows 设置的应用列表里卸载 AgentHere。',
    ],
  ],
  en: [
    [
      'Is AgentHere free?',
      'AgentHere is free and open source under the MIT license. Your agent or model provider may charge separately.',
    ],
    [
      'What do I need to get started?',
      'Use Windows 10 version 2004 or later, or Windows 11, on x64. Install and configure at least one supported agent. AgentHere scans for local tools on first launch.',
    ],
    [
      'Are my files uploaded?',
      'AgentHere passes the folder, selected paths, and your prompt to your chosen agent. That agent may read files and send content to its model provider. Check its permissions and data policy before working with sensitive files.',
    ],
    [
      'Why does Windows show a warning?',
      'Explorer integration requires administrator access and a local certificate. SmartScreen may also appear on first run. Download the installer from the official GitHub release and verify it against the accompanying SHA256SUMS.txt.',
    ],
    [
      'Can I use just the hotkey or remove the menu?',
      'Yes. Deselect Explorer integration in the installer or unregister it under General in Settings. To remove the whole app, uninstall AgentHere from Apps in Windows Settings.',
    ],
  ],
};
