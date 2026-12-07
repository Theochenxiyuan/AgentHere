using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using System.Windows.Threading;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using WpfBorder = System.Windows.Controls.Border;
using WpfButton = System.Windows.Controls.Button;
using WpfFontFamily = System.Windows.Media.FontFamily;
using WpfInline = System.Windows.Documents.Inline;
using WpfList = System.Windows.Documents.List;
using WpfListItem = System.Windows.Documents.ListItem;
using WpfOrientation = System.Windows.Controls.Orientation;
using WpfTable = System.Windows.Documents.Table;
using WpfTableCell = System.Windows.Documents.TableCell;
using WpfTableColumn = System.Windows.Documents.TableColumn;
using WpfTableRow = System.Windows.Documents.TableRow;
using WpfTableRowGroup = System.Windows.Documents.TableRowGroup;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace AgentHere.Desktop.UI.Launcher.Controls;

/// <summary>
/// Converts Markdown output into a theme-aware WPF <see cref="FlowDocument"/> using OC-2 DynamicResource tokens.
/// </summary>
internal static class MarkdownFlowDocumentRenderer
{
    private static readonly WpfFontFamily BodyFont = new("Segoe UI, Microsoft YaHei UI");
    private static readonly WpfFontFamily MonoFont = new("Cascadia Mono, Consolas, Microsoft YaHei UI");
    private static readonly TimeSpan CodeCopiedFeedbackDuration = TimeSpan.FromSeconds(1.2);

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables()
        .UseEmphasisExtras()
        .UseAutoLinks()
        .UseTaskLists()
        .UseSoftlineBreakAsHardlineBreak()
        .Build();

    /// <param name="pathLinker">Turns path-like inline code and link targets into clickable workspace files; null disables it.</param>
    public static FlowDocument Render(string markdown, UIElement? scrollTarget = null, WorkspacePathLinker? pathLinker = null)
    {
        var document = new FlowDocument
        {
            PagePadding = new Thickness(0),
            FontFamily = BodyFont,
            FontSize = 13,
            LineHeight = 20.5,
            TextAlignment = TextAlignment.Left,
            IsOptimalParagraphEnabled = false,
            IsHyphenationEnabled = false,
        };
        document.SetResourceReference(TextElement.ForegroundProperty, "TextPrimary");

        if (string.IsNullOrWhiteSpace(markdown))
        {
            return document;
        }

        var parsed = Markdown.Parse(markdown, Pipeline);
        AddBlocks(document.Blocks, parsed, new RenderContext(scrollTarget, pathLinker), isTopLevel: true);
        TrimLastBlockBottomMargin(document.Blocks);
        return document;
    }

    private static void AddBlocks(
        BlockCollection target,
        ContainerBlock container,
        RenderContext context,
        bool isTopLevel)
    {
        var isFirst = true;
        foreach (var block in container)
        {
            var wpfBlock = ConvertBlock(block, context, isFirst && isTopLevel);
            if (wpfBlock is not null)
            {
                target.Add(wpfBlock);
                isFirst = false;
            }
        }
    }

    private static System.Windows.Documents.Block? ConvertBlock(
        Markdig.Syntax.Block block,
        RenderContext context,
        bool isFirstTopLevel)
    {
        switch (block)
        {
            case HeadingBlock heading:
                return CreateHeading(heading, isFirstTopLevel, context);

            case ParagraphBlock paragraph:
                return CreateParagraph(paragraph, context);

            case FencedCodeBlock fencedCode:
                return CreateCodeBlock(ExtractLeafBlockText(fencedCode), fencedCode.Info, context);

            case CodeBlock indentedCode:
                return CreateCodeBlock(ExtractLeafBlockText(indentedCode), language: null, context);

            case ListBlock listBlock:
                return CreateList(listBlock, context);

            case QuoteBlock quoteBlock:
                return CreateQuote(quoteBlock, context);

            case ThematicBreakBlock:
                return CreateThematicBreak();

            case Markdig.Extensions.Tables.Table mdTable:
                return CreateTable(mdTable, context);

            case HtmlBlock htmlBlock:
                return CreateFallbackParagraph(ExtractLeafBlockText(htmlBlock));

            case ContainerBlock otherContainer:
            {
                var section = new Section { Margin = new Thickness(0) };
                AddBlocks(section.Blocks, otherContainer, context, isTopLevel: false);
                return section.Blocks.Count > 0 ? section : null;
            }

            default:
                return null;
        }
    }

    private static Paragraph CreateHeading(HeadingBlock heading, bool isFirstTopLevel, RenderContext context)
    {
        var (fontSize, topMargin, bottomMargin, muted) = heading.Level switch
        {
            1 => (16.5, 10d, 6d, false),
            2 => (15d, 9d, 5d, false),
            3 => (13.5, 8d, 4d, false),
            _ => (13d, 6d, 3d, true),
        };

        var paragraph = new Paragraph
        {
            FontSize = fontSize,
            FontWeight = FontWeights.SemiBold,
            LineHeight = fontSize + 7,
            Margin = new Thickness(0, isFirstTopLevel ? 0 : topMargin, 0, bottomMargin),
        };
        paragraph.SetResourceReference(TextElement.ForegroundProperty, muted ? "TextSecondary" : "TextPrimary");
        AddInlines(paragraph.Inlines, heading.Inline, context);
        return paragraph;
    }

    private static Paragraph CreateParagraph(ParagraphBlock block, RenderContext context)
    {
        var paragraph = new Paragraph
        {
            Margin = new Thickness(0, 0, 0, 8),
        };
        AddInlines(paragraph.Inlines, block.Inline, context);
        return paragraph;
    }

    private static Paragraph? CreateFallbackParagraph(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        var paragraph = new Paragraph(new Run(trimmed))
        {
            Margin = new Thickness(0, 0, 0, 8),
        };
        paragraph.SetResourceReference(TextElement.ForegroundProperty, "TextSecondary");
        return paragraph;
    }

    private static BlockUIContainer CreateCodeBlock(string code, string? language, RenderContext context)
    {
        var cleanCode = code.TrimEnd('\r', '\n');
        var langLabel = string.IsNullOrWhiteSpace(language)
            ? null
            : language.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();

        var card = new WpfBorder
        {
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 2, 0, 8),
        };
        card.SetResourceReference(WpfBorder.BackgroundProperty, "BgSidebar");
        card.SetResourceReference(WpfBorder.BorderBrushProperty, "BorderSubtle");

        var stack = new StackPanel { Orientation = WpfOrientation.Vertical };

        // Compact header bar with optional language tag and per-block Copy button
        var header = new Grid { Margin = new Thickness(10, 5, 6, 4) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var langText = new TextBlock
        {
            Text = langLabel ?? string.Empty,
            FontFamily = MonoFont,
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
        };
        langText.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
        Grid.SetColumn(langText, 0);
        header.Children.Add(langText);

        var copyButton = CreateCodeCopyButton(cleanCode);
        Grid.SetColumn(copyButton, 1);
        header.Children.Add(copyButton);

        var headerDivider = new WpfBorder { Height = 1 };
        headerDivider.SetResourceReference(WpfBorder.BackgroundProperty, "DividerBrush");

        var codeBox = new WpfTextBox
        {
            Text = cleanCode,
            IsReadOnly = true,
            IsReadOnlyCaretVisible = false,
            Background = System.Windows.Media.Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(10, 7, 10, 8),
            FontFamily = MonoFont,
            FontSize = 12,
            TextWrapping = TextWrapping.NoWrap,
            AcceptsReturn = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            FocusVisualStyle = null,
        };
        codeBox.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "TextPrimary");
        codeBox.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.SelectionBrushProperty, "SelectionBrush");

        if (context.WheelScrollTarget is { } wheelScrollTarget)
        {
            codeBox.PreviewMouseWheel += (_, args) =>
            {
                if (args.Handled)
                {
                    return;
                }

                args.Handled = true;
                var forwarded = new MouseWheelEventArgs(args.MouseDevice, args.Timestamp, args.Delta)
                {
                    RoutedEvent = UIElement.MouseWheelEvent,
                    Source = codeBox,
                };
                wheelScrollTarget.RaiseEvent(forwarded);
            };
        }

        stack.Children.Add(header);
        stack.Children.Add(headerDivider);
        stack.Children.Add(codeBox);
        card.Child = stack;

        return new BlockUIContainer(card)
        {
            Margin = new Thickness(0),
        };
    }

    private static WpfButton CreateCodeCopyButton(string code)
    {
        var label = new TextBlock
        {
            Text = Loc.Get("Str_Inline_Btn_Copy"),
            FontFamily = BodyFont,
            FontSize = 11,
            FontWeight = FontWeights.Medium,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var button = new WpfButton
        {
            Content = label,
            Focusable = false,
            Cursor = System.Windows.Input.Cursors.Hand,
            Padding = new Thickness(7, 2, 7, 2.5),
            BorderThickness = new Thickness(1),
            Background = System.Windows.Media.Brushes.Transparent,
            BorderBrush = System.Windows.Media.Brushes.Transparent,
        };
        button.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "TextSecondary");

        if (System.Windows.Application.Current?.TryFindResource("SecondaryButtonStyle") is Style secondaryStyle)
        {
            button.Style = secondaryStyle;
        }

        var resetTimer = new DispatcherTimer { Interval = CodeCopiedFeedbackDuration };
        resetTimer.Tick += (_, _) =>
        {
            resetTimer.Stop();
            label.Text = Loc.Get("Str_Inline_Btn_Copy");
        };

        button.Click += (_, _) =>
        {
            if (ClipboardTextWriter.TrySetText(code))
            {
                label.Text = Loc.Get("Str_Inline_Btn_Copied");
                resetTimer.Stop();
                resetTimer.Start();
            }
        };

        return button;
    }

    private static WpfList CreateList(ListBlock listBlock, RenderContext context)
    {
        var list = new WpfList
        {
            Margin = new Thickness(0, 0, 0, 8),
            Padding = new Thickness(20, 0, 0, 0),
            MarkerStyle = listBlock.IsOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
        };

        if (listBlock.IsOrdered &&
            int.TryParse(listBlock.OrderedStart, out var startIndex) &&
            startIndex > 0)
        {
            list.StartIndex = startIndex;
        }

        foreach (var item in listBlock.OfType<ListItemBlock>())
        {
            var wpfItem = new WpfListItem { Margin = new Thickness(0, 0, 0, 3) };
            AddBlocks(wpfItem.Blocks, item, context, isTopLevel: false);
            TrimLastBlockBottomMargin(wpfItem.Blocks);
            list.ListItems.Add(wpfItem);
        }

        return list;
    }

    private static Section CreateQuote(QuoteBlock quoteBlock, RenderContext context)
    {
        var section = new Section
        {
            Margin = new Thickness(0, 2, 0, 8),
            Padding = new Thickness(10, 2, 0, 2),
            BorderThickness = new Thickness(2.5, 0, 0, 0),
        };
        section.SetResourceReference(System.Windows.Documents.Block.BorderBrushProperty, "BorderStrong");
        section.SetResourceReference(TextElement.ForegroundProperty, "TextSecondary");
        AddBlocks(section.Blocks, quoteBlock, context, isTopLevel: false);
        TrimLastBlockBottomMargin(section.Blocks);
        return section;
    }

    private static BlockUIContainer CreateThematicBreak()
    {
        var line = new WpfBorder
        {
            Height = 1,
            Margin = new Thickness(0, 6, 0, 10),
        };
        line.SetResourceReference(WpfBorder.BackgroundProperty, "DividerBrush");
        return new BlockUIContainer(line) { Margin = new Thickness(0) };
    }

    private static WpfTable CreateTable(Markdig.Extensions.Tables.Table mdTable, RenderContext context)
    {
        var wpfTable = new WpfTable
        {
            CellSpacing = 0,
            Margin = new Thickness(0, 2, 0, 8),
            BorderThickness = new Thickness(1),
        };
        wpfTable.SetResourceReference(System.Windows.Documents.Block.BorderBrushProperty, "BorderSubtle");

        var columnCount = mdTable.ColumnDefinitions.Count;
        for (var i = 0; i < columnCount; i++)
        {
            wpfTable.Columns.Add(new WpfTableColumn());
        }

        var rowGroup = new WpfTableRowGroup();
        foreach (var mdRow in mdTable.OfType<Markdig.Extensions.Tables.TableRow>())
        {
            var wpfRow = new WpfTableRow();
            if (mdRow.IsHeader)
            {
                wpfRow.FontWeight = FontWeights.SemiBold;
                wpfRow.SetResourceReference(TextElement.BackgroundProperty, "BgSidebar");
            }

            var colIndex = 0;
            foreach (var mdCell in mdRow.OfType<Markdig.Extensions.Tables.TableCell>())
            {
                var wpfCell = new WpfTableCell
                {
                    Padding = new Thickness(8, 5, 8, 5),
                    BorderThickness = new Thickness(0, 0, 0, 1),
                };
                wpfCell.SetResourceReference(WpfTableCell.BorderBrushProperty, "BorderSubtle");

                var alignment = colIndex < mdTable.ColumnDefinitions.Count
                    ? mdTable.ColumnDefinitions[colIndex].Alignment switch
                    {
                        TableColumnAlign.Center => TextAlignment.Center,
                        TableColumnAlign.Right => TextAlignment.Right,
                        _ => TextAlignment.Left,
                    }
                    : TextAlignment.Left;

                foreach (var childBlock in mdCell)
                {
                    if (childBlock is ParagraphBlock paragraphBlock)
                    {
                        var p = new Paragraph
                        {
                            Margin = new Thickness(0),
                            TextAlignment = alignment,
                        };
                        AddInlines(p.Inlines, paragraphBlock.Inline, context);
                        wpfCell.Blocks.Add(p);
                    }
                }

                if (wpfCell.Blocks.Count == 0)
                {
                    wpfCell.Blocks.Add(new Paragraph { Margin = new Thickness(0) });
                }

                wpfRow.Cells.Add(wpfCell);
                colIndex++;
            }

            rowGroup.Rows.Add(wpfRow);
        }

        wpfTable.RowGroups.Add(rowGroup);
        return wpfTable;
    }

    private static void AddInlines(InlineCollection target, ContainerInline? container, RenderContext context)
    {
        if (container is null)
        {
            return;
        }

        for (var current = container.FirstChild; current is not null; current = current.NextSibling)
        {
            switch (current)
            {
                case LiteralInline literal:
                    target.Add(new Run(literal.Content.ToString()));
                    break;

                case CodeInline codeInline:
                    target.Add(CreateCodeInline(codeInline.Content, context));
                    break;

                case EmphasisInline emphasis:
                    target.Add(CreateEmphasis(emphasis, context));
                    break;

                case LineBreakInline lineBreak:
                    target.Add(lineBreak.IsHard ? new LineBreak() : new Run(" "));
                    break;

                case LinkInline link:
                    AddLink(target, link, context);
                    break;

                case AutolinkInline autolink:
                    target.Add(CreateHyperlink(autolink.Url, new Run(autolink.Url), context));
                    break;

                case TaskList taskList:
                {
                    var marker = new Run(taskList.Checked ? "☑ " : "☐ ");
                    marker.SetResourceReference(TextElement.ForegroundProperty, taskList.Checked ? "SuccessFg" : "TextMuted");
                    target.Add(marker);
                    break;
                }

                case HtmlEntityInline entity:
                    target.Add(new Run(entity.Transcoded.ToString()));
                    break;

                case HtmlInline html:
                    target.Add(new Run(html.Tag));
                    break;

                case ContainerInline nested:
                    AddInlines(target, nested, context);
                    break;
            }
        }
    }

    private static Span CreateInlineCode(string content)
    {
        var span = new Span(new Run(content))
        {
            FontFamily = MonoFont,
            FontSize = 12,
        };
        span.SetResourceReference(TextElement.ForegroundProperty, "TextCode");
        span.SetResourceReference(TextElement.BackgroundProperty, "BgCodeBadge");
        return span;
    }

    private static Span CreateEmphasis(EmphasisInline emphasis, RenderContext context)
    {
        var span = new Span();
        if (emphasis.DelimiterChar == '~' && emphasis.DelimiterCount == 2)
        {
            span.TextDecorations = TextDecorations.Strikethrough;
            span.SetResourceReference(TextElement.ForegroundProperty, "TextSecondary");
        }
        else if (emphasis.DelimiterCount >= 2)
        {
            span.FontWeight = FontWeights.SemiBold;
        }
        else
        {
            span.FontStyle = FontStyles.Italic;
        }

        AddInlines(span.Inlines, emphasis, context);
        return span;
    }

    private static void AddLink(InlineCollection target, LinkInline link, RenderContext context)
    {
        if (link.IsImage)
        {
            var alt = ExtractPlainInlineText(link);
            var placeholder = new Run(string.IsNullOrWhiteSpace(alt) ? "[image]" : $"[{alt}]");
            placeholder.SetResourceReference(TextElement.ForegroundProperty, "TextMuted");
            target.Add(placeholder);
            return;
        }

        if (Uri.TryCreate(link.Url, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            var hyperlink = new Hyperlink
            {
                NavigateUri = uri,
                ToolTip = link.Url,
                TextDecorations = TextDecorations.Underline,
            };
            hyperlink.SetResourceReference(TextElement.ForegroundProperty, "TextCode");
            hyperlink.RequestNavigate += OnHyperlinkNavigate;
            AddInlines(hyperlink.Inlines, link, context.InsideLink());
            if (hyperlink.Inlines.Count == 0)
            {
                hyperlink.Inlines.Add(new Run(link.Url ?? string.Empty));
            }

            target.Add(hyperlink);
            return;
        }

        if (context.PathLinker?.ResolveLinkTarget(link.Url) is { } localPath)
        {
            var localLink = CreateLocalPathLink(localPath, content: null);
            AddInlines(localLink.Inlines, link, context.InsideLink());
            if (localLink.Inlines.Count == 0)
            {
                localLink.Inlines.Add(new Run(link.Url ?? string.Empty));
            }

            target.Add(localLink);
            return;
        }

        AddInlines(target, link, context);
    }

    private static WpfInline CreateCodeInline(string content, RenderContext context)
    {
        var code = CreateInlineCode(content);
        return context.PathLinker?.ResolveCodeText(content) is { } localPath
            ? CreateLocalPathLink(localPath, code)
            : code;
    }

    private static Hyperlink CreateLocalPathLink(ResolvedLocalPath localPath, WpfInline? content)
    {
        var hyperlink = content is null ? new Hyperlink() : new Hyperlink(content);
        hyperlink.ToolTip = localPath.FullPath;
        hyperlink.Cursor = System.Windows.Input.Cursors.Hand;
        hyperlink.TextDecorations = TextDecorations.Underline;
        hyperlink.SetResourceReference(TextElement.ForegroundProperty, "TextCode");
        hyperlink.Click += (_, args) =>
        {
            args.Handled = true;
            LocalPathOpener.Open(localPath.FullPath);
        };
        return hyperlink;
    }

    private static WpfInline CreateHyperlink(string url, WpfInline content, RenderContext context)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return context.PathLinker?.ResolveLinkTarget(url) is { } localPath
                ? CreateLocalPathLink(localPath, content)
                : content;
        }

        var hyperlink = new Hyperlink(content)
        {
            NavigateUri = uri,
            ToolTip = url,
            TextDecorations = TextDecorations.Underline,
        };
        hyperlink.SetResourceReference(TextElement.ForegroundProperty, "TextCode");
        hyperlink.RequestNavigate += OnHyperlinkNavigate;
        return hyperlink;
    }

    private static void OnHyperlinkNavigate(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        if (e.Uri is null || (e.Uri.Scheme != Uri.UriSchemeHttp && e.Uri.Scheme != Uri.UriSchemeHttps))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // Ignore shell open errors for external links.
        }
    }

    private static string ExtractLeafBlockText(LeafBlock block) =>
        block.Lines.ToString();

    private static string ExtractPlainInlineText(ContainerInline container)
    {
        var sb = new System.Text.StringBuilder();
        for (var current = container.FirstChild; current is not null; current = current.NextSibling)
        {
            switch (current)
            {
                case LiteralInline literal:
                    sb.Append(literal.Content.ToString());
                    break;
                case CodeInline code:
                    sb.Append(code.Content);
                    break;
                case ContainerInline nested:
                    sb.Append(ExtractPlainInlineText(nested));
                    break;
            }
        }

        return sb.ToString();
    }

    private sealed record RenderContext(UIElement? WheelScrollTarget, WorkspacePathLinker? PathLinker)
    {
        /// <summary>WPF rejects a Hyperlink nested in another, so link text never gets path links of its own.</summary>
        public RenderContext InsideLink() => PathLinker is null ? this : this with { PathLinker = null };
    }

    private static void TrimLastBlockBottomMargin(BlockCollection blocks)
    {
        if (blocks.LastBlock is { } last)
        {
            last.Margin = new Thickness(last.Margin.Left, last.Margin.Top, last.Margin.Right, 0);
        }
    }
}
