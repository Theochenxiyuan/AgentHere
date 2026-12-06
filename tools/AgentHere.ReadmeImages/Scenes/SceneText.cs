using AgentHere.Core.Config;

namespace AgentHere.ReadmeImages.Scenes;

public sealed record ExplorerRow(
    string Name,
    string Modified,
    string Type,
    string Size,
    bool IsFolder,
    bool IsSelected = false,
    bool IsCreatedByAgent = false);

/// <summary>Sample workspace and per-language copy for the README scenes.</summary>
public sealed record SceneText
{
    public const string WorkspaceDirectory = @"D:\Shop\product-shoot";
    public const string WorkspaceName = "product-shoot";
    public const string ParentFolderName = "Shop";
    public const string ExportsFolderName = "exports";
    public const string TerminalTitle = "π - product-shoot";
    private const string RightClickedFileName = "bag-side.jpg";

    public static readonly IReadOnlyList<string> HeroSelectedPaths =
    [
        WorkspaceDirectory + @"\bag-front.jpg",
        WorkspaceDirectory + @"\bag-side.jpg",
        WorkspaceDirectory + @"\bag-top.jpg",
    ];

    public static readonly IReadOnlyList<string> TemplatesSelectedPaths =
    [
        WorkspaceDirectory + @"\sneaker-front.jpg",
    ];

    public static readonly IReadOnlyList<string> InlineOutputSelectedPaths =
    [
        WorkspaceDirectory + @"\export-webp.ps1",
    ];

    public required string Language { get; init; }
    public required string FileSuffix { get; init; }
    public required string HeroPrompt { get; init; }
    public IReadOnlyList<PromptTemplate> Templates => DefaultConfigFactory.CreateDefaultTemplates(Language);

    public string TabTitle => WorkspaceName;
    public string ParentFolderLabel => ParentFolderName;
    public string FolderLabel => WorkspaceName;
    public required string DriveLabel { get; init; }
    public required string SearchPlaceholder { get; init; }
    public required string NewLabel { get; init; }
    public required string SortLabel { get; init; }
    public required string ViewLabel { get; init; }

    public required string HomeLabel { get; init; }
    public required string GalleryLabel { get; init; }
    public required string DesktopLabel { get; init; }
    public required string DownloadsLabel { get; init; }
    public required string DocumentsLabel { get; init; }
    public required string PicturesLabel { get; init; }
    public required string MusicLabel { get; init; }
    public required string VideosLabel { get; init; }
    public required string ThisPcLabel { get; init; }
    public required string DetailsLabel { get; init; }

    public required string NameHeader { get; init; }
    public required string ModifiedHeader { get; init; }
    public required string TypeHeader { get; init; }
    public required string SizeHeader { get; init; }
    public required IReadOnlyList<ExplorerRow> Rows { get; init; }
    public required string StatusItems { get; init; }
    public required string StatusItemsWithExports { get; init; }
    public required string StatusSelection { get; init; }
    public required string StatusSingleSelection { get; init; }

    public required string ActionCut { get; init; }
    public required string ActionCopy { get; init; }
    public required string ActionRename { get; init; }
    public required string ActionShare { get; init; }
    public required string ActionDelete { get; init; }
    public required string MenuAddToFavorites { get; init; }
    public required string MenuRotateRight { get; init; }
    public required string MenuCompress { get; init; }
    public required string MenuCopyAsPath { get; init; }
    public required string MenuProperties { get; init; }
    public string MenuAskAgentHere => "Ask Agent Here";
    public required string MenuEditWithPaint { get; init; }
    public required string MenuShowMoreOptions { get; init; }

    public required string ExportsSearchPlaceholder { get; init; }
    public required IReadOnlyList<ExplorerRow> ExportsRows { get; init; }
    public required string ExportsStatusItems { get; init; }

    /// <summary>Status text shown while Pi is working in interactive mode.</summary>
    public required string TerminalWorking { get; init; }

    /// <summary>The agent's reply in the interactive Pi terminal session.</summary>
    public required IReadOnlyList<string> TerminalReply { get; init; }

    public required string InlineOutputPrompt { get; init; }
    public required string InlineOutputMarkdown { get; init; }

    public int RightClickedRowIndex => Rows.ToList().FindIndex(row => row.Name == RightClickedFileName);

    public static readonly SceneText English = new()
    {
        Language = "en-US",
        FileSuffix = "en",
        HeroPrompt = "Resize these photos to 1600 px wide, convert them to WebP, and save them in exports.",
        DriveLabel = "Local Disk (D:)",
        SearchPlaceholder = "Search product-shoot",
        NewLabel = "New",
        SortLabel = "Sort",
        ViewLabel = "View",
        HomeLabel = "Home",
        GalleryLabel = "Gallery",
        DesktopLabel = "Desktop",
        DownloadsLabel = "Downloads",
        DocumentsLabel = "Documents",
        PicturesLabel = "Pictures",
        MusicLabel = "Music",
        VideosLabel = "Videos",
        ThisPcLabel = "This PC",
        DetailsLabel = "Details",
        NameHeader = "Name",
        ModifiedHeader = "Date modified",
        TypeHeader = "Type",
        SizeHeader = "Size",
        Rows =
        [
            new("exports", "12/4/2026 6:12 PM", "File folder", "", IsFolder: true, IsCreatedByAgent: true),
            new("raw", "12/2/2026 3:47 PM", "File folder", "", IsFolder: true),
            new("bag-front.jpg", "12/2/2026 3:51 PM", "JPG File", "4,812 KB", IsFolder: false, IsSelected: true),
            new("bag-side.jpg", "12/2/2026 3:52 PM", "JPG File", "4,506 KB", IsFolder: false, IsSelected: true),
            new("bag-top.jpg", "12/2/2026 3:54 PM", "JPG File", "4,377 KB", IsFolder: false, IsSelected: true),
            new("shot-list.txt", "12/1/2026 10:20 AM", "Text Document", "1 KB", IsFolder: false),
            new("sneaker-back.jpg", "12/2/2026 4:08 PM", "JPG File", "5,104 KB", IsFolder: false),
            new("sneaker-front.jpg", "12/2/2026 4:05 PM", "JPG File", "5,233 KB", IsFolder: false),
            new("sneaker-side.jpg", "12/2/2026 4:06 PM", "JPG File", "4,958 KB", IsFolder: false),
            new("sneaker-top.jpg", "12/2/2026 4:10 PM", "JPG File", "4,689 KB", IsFolder: false),
        ],
        StatusItems = "9 items",
        StatusItemsWithExports = "10 items",
        StatusSelection = "3 items selected  13.3 MB",
        StatusSingleSelection = "1 item selected",
        ActionCut = "Cut",
        ActionCopy = "Copy",
        ActionRename = "Rename",
        ActionShare = "Share",
        ActionDelete = "Delete",
        MenuAddToFavorites = "Add to Favorites",
        MenuRotateRight = "Rotate right",
        MenuCompress = "Compress to...",
        MenuCopyAsPath = "Copy as path",
        MenuProperties = "Properties",
        MenuEditWithPaint = "Edit with Paint",
        MenuShowMoreOptions = "Show more options",
        ExportsSearchPlaceholder = "Search exports",
        ExportsRows =
        [
            new("bag-front.webp", "12/4/2026 6:12 PM", "WEBP File", "412 KB", IsFolder: false),
            new("bag-side.webp", "12/4/2026 6:12 PM", "WEBP File", "388 KB", IsFolder: false),
            new("bag-top.webp", "12/4/2026 6:12 PM", "WEBP File", "371 KB", IsFolder: false),
        ],
        ExportsStatusItems = "3 items",
        TerminalWorking = "Working...",
        TerminalReply =
        [
            "Resized all 3 photos to 1600 px wide and saved them as WebP in `exports`:",
            "",
            "- `exports/bag-front.webp` (412 KB)",
            "- `exports/bag-side.webp` (388 KB)",
            "- `exports/bag-top.webp` (371 KB)",
        ],
        InlineOutputPrompt = "Explain what export-webp.ps1 does and what command it runs.",
        InlineOutputMarkdown = """
            `export-webp.ps1` batch-converts `.jpg` files in this folder into 1600 px wide WebP images and saves them in `exports`.

            - **Input**: every `*.jpg` passed from File Explorer (or all in the folder)
            - **Resize**: limits width to `1600px` while keeping aspect ratio, quality `84`
            - **Output**: writes to `exports\<name>.webp` without modifying originals

            ```powershell
            magick "$file" -resize "1600x>" -quality 84 "exports\$base.webp"
            ```
            """,
    };

    public static readonly SceneText Chinese = new()
    {
        Language = "zh-CN",
        FileSuffix = "zh",
        HeroPrompt = "把这几张照片缩放到 1600 像素宽，转成 WebP 格式，保存到 exports 文件夹。",
        DriveLabel = "本地磁盘 (D:)",
        SearchPlaceholder = "在 product-shoot 中搜索",
        NewLabel = "新建",
        SortLabel = "排序",
        ViewLabel = "查看",
        HomeLabel = "主文件夹",
        GalleryLabel = "图库",
        DesktopLabel = "桌面",
        DownloadsLabel = "下载",
        DocumentsLabel = "文档",
        PicturesLabel = "图片",
        MusicLabel = "音乐",
        VideosLabel = "视频",
        ThisPcLabel = "此电脑",
        DetailsLabel = "详细信息",
        NameHeader = "名称",
        ModifiedHeader = "修改日期",
        TypeHeader = "类型",
        SizeHeader = "大小",
        Rows =
        [
            new("exports", "2026/12/4 18:12", "文件夹", "", IsFolder: true, IsCreatedByAgent: true),
            new("raw", "2026/12/2 15:47", "文件夹", "", IsFolder: true),
            new("bag-front.jpg", "2026/12/2 15:51", "JPG 文件", "4,812 KB", IsFolder: false, IsSelected: true),
            new("bag-side.jpg", "2026/12/2 15:52", "JPG 文件", "4,506 KB", IsFolder: false, IsSelected: true),
            new("bag-top.jpg", "2026/12/2 15:54", "JPG 文件", "4,377 KB", IsFolder: false, IsSelected: true),
            new("shot-list.txt", "2026/12/1 10:20", "文本文档", "1 KB", IsFolder: false),
            new("sneaker-back.jpg", "2026/12/2 16:08", "JPG 文件", "5,104 KB", IsFolder: false),
            new("sneaker-front.jpg", "2026/12/2 16:05", "JPG 文件", "5,233 KB", IsFolder: false),
            new("sneaker-side.jpg", "2026/12/2 16:06", "JPG 文件", "4,958 KB", IsFolder: false),
            new("sneaker-top.jpg", "2026/12/2 16:10", "JPG 文件", "4,689 KB", IsFolder: false),
        ],
        StatusItems = "9 个项目",
        StatusItemsWithExports = "10 个项目",
        StatusSelection = "已选择 3 个项目  13.3 MB",
        StatusSingleSelection = "已选择 1 个项目",
        ActionCut = "剪切",
        ActionCopy = "复制",
        ActionRename = "重命名",
        ActionShare = "共享",
        ActionDelete = "删除",
        MenuAddToFavorites = "添加到收藏夹",
        MenuRotateRight = "向右旋转",
        MenuCompress = "压缩到...",
        MenuCopyAsPath = "复制文件地址",
        MenuProperties = "属性",
        MenuEditWithPaint = "使用画图编辑",
        MenuShowMoreOptions = "显示更多选项",
        ExportsSearchPlaceholder = "在 exports 中搜索",
        ExportsRows =
        [
            new("bag-front.webp", "2026/12/4 18:12", "WEBP 文件", "412 KB", IsFolder: false),
            new("bag-side.webp", "2026/12/4 18:12", "WEBP 文件", "388 KB", IsFolder: false),
            new("bag-top.webp", "2026/12/4 18:12", "WEBP 文件", "371 KB", IsFolder: false),
        ],
        ExportsStatusItems = "3 个项目",
        TerminalWorking = "正在处理…",
        TerminalReply =
        [
            "已将 3 张照片缩放到 1600 像素宽并转为 WebP，保存在 `exports` 中：",
            "",
            "- `exports/bag-front.webp`（412 KB）",
            "- `exports/bag-side.webp`（388 KB）",
            "- `exports/bag-top.webp`（371 KB）",
        ],
        InlineOutputPrompt = "解释一下 export-webp.ps1 做了什么，以及实际执行了什么命令。",
        InlineOutputMarkdown = """
            `export-webp.ps1` 会把当前目录下的 `.jpg` 批量缩放为 1600 像素宽的 WebP 图片，并保存到 `exports` 目录。

            - **输入范围**：处理资源管理器选中的 `*.jpg`（未选中时扫描当前文件夹）
            - **缩放参数**：宽度限制为 `1600px` 并保持原比例，压缩质量 `84`
            - **输出方式**：保存为 `exports\<文件名>.webp`，不会修改原图

            ```powershell
            magick "$file" -resize "1600x>" -quality 84 "exports\$base.webp"
            ```
            """,
    };

    public static readonly IReadOnlyList<SceneText> All = [English, Chinese];
}
