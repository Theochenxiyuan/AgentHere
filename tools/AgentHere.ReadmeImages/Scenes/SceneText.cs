using AgentHere.Core.Config;

namespace AgentHere.ReadmeImages.Scenes;

public sealed record ExplorerRow(string Name, string Modified, string Type, string Size, bool IsFolder, bool IsSelected = false);

/// <summary>Sample workspace and per-language copy for the README scenes.</summary>
public sealed record SceneText
{
    public const string WorkspaceDirectory = @"D:\Shop\product-shoot";
    public const string WorkspaceName = "product-shoot";
    public const string ParentFolderName = "Shop";
    public const string ExportsFolderName = "exports";
    public const string TerminalTitle = "Claude Code — " + WorkspaceName;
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
    public required string StatusSelection { get; init; }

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

    public required IReadOnlyList<string> TerminalSteps { get; init; }
    public required string TerminalSummary { get; init; }
    public required string TerminalCompletion { get; init; }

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
            new("exports", "12/4/2026 6:12 PM", "File folder", "", IsFolder: true),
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
        StatusItems = "10 items",
        StatusSelection = "3 items selected  13.3 MB",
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
        TerminalSteps =
        [
            "Read bag-front.jpg, bag-side.jpg, bag-top.jpg",
            "Resize to 1600 px wide and convert to WebP",
            @"Write exports\bag-front.webp",
            @"Write exports\bag-side.webp",
            @"Write exports\bag-top.webp",
        ],
        TerminalSummary = "Done. Saved 3 WebP photos (1600 px wide) to exports.",
        TerminalCompletion = "[AgentHere] Completed (exit code 0). Press any key to close...",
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
            new("exports", "2026/12/4 18:12", "文件夹", "", IsFolder: true),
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
        StatusItems = "10 个项目",
        StatusSelection = "已选择 3 个项目  13.3 MB",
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
        TerminalSteps =
        [
            "读取 bag-front.jpg、bag-side.jpg、bag-top.jpg",
            "缩放到 1600 像素宽并转换为 WebP",
            @"写入 exports\bag-front.webp",
            @"写入 exports\bag-side.webp",
            @"写入 exports\bag-top.webp",
        ],
        TerminalSummary = "完成。3 张照片已转为 WebP（1600 像素宽），保存在 exports 文件夹。",
        TerminalCompletion = "[AgentHere] 执行完成（退出码 0），按任意键关闭…",
    };

    public static readonly IReadOnlyList<SceneText> All = [English, Chinese];
}
