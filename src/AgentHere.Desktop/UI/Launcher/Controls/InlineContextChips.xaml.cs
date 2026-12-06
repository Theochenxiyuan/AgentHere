using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.UI.Launcher.Controls;

/// <summary>
/// Read-only attachment chips above the inline result's prompt quote. Uses the compose capsule labels and icons,
/// and folds chips that do not fit on one line into a trailing "+N" chip.
/// </summary>
public partial class InlineContextChips : System.Windows.Controls.UserControl
{
    private const int ImageToolTipDecodeWidth = 320;

    private readonly List<(FrameworkElement Chip, string Label)> _chips = [];
    private readonly Border _overflowChip;
    private readonly TextBlock _overflowText;
    private IReadOnlyList<InlineContextItem> _items = [];

    public InlineContextChips()
    {
        InitializeComponent();
        _overflowText = new TextBlock
        {
            Style = (Style)FindResource("EchoChipTextStyle"),
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI, Microsoft YaHei UI"),
        };
        _overflowChip = new Border
        {
            Style = (Style)FindResource("EchoChipBorderStyle"),
            Child = _overflowText,
            Visibility = Visibility.Collapsed,
        };
        SizeChanged += (_, e) =>
        {
            if (e.WidthChanged)
            {
                UpdateOverflow();
            }
        };
    }

    internal bool HasItems => _chips.Count > 0;

    internal void SetItems(IReadOnlyList<InlineContextItem> items)
    {
        _items = items;
        Rebuild();
    }

    /// <summary>Rebuilds the labels in the current UI language.</summary>
    internal void RefreshLocalizedText() => Rebuild();

    private void Rebuild()
    {
        ChipsPanel.Children.Clear();
        _chips.Clear();
        foreach (var item in _items)
        {
            var label = FormatLabel(item);
            var chip = CreateChip(item, label);
            _chips.Add((chip, label));
            ChipsPanel.Children.Add(chip);
        }

        ChipsPanel.Children.Add(_overflowChip);
        Visibility = _chips.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateOverflow();
    }

    private void UpdateOverflow()
    {
        var available = ActualWidth;
        if (_chips.Count == 0 || available <= 0)
        {
            return;
        }

        var infinite = new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity);
        var widths = new double[_chips.Count];
        for (var i = 0; i < _chips.Count; i++)
        {
            // Collapsed elements measure as zero, so every chip is shown before it is measured.
            _chips[i].Chip.Visibility = Visibility.Visible;
            _chips[i].Chip.Measure(infinite);
            widths[i] = _chips[i].Chip.DesiredSize.Width;
        }

        var shown = _chips.Count;
        if (widths.Sum() > available)
        {
            shown = 1;
            var used = widths[0];
            for (var i = 1; i < widths.Length; i++)
            {
                var hiddenAfter = widths.Length - i - 1;
                var reserve = hiddenAfter > 0 ? MeasureOverflow(hiddenAfter, infinite) : 0;
                if (used + widths[i] + reserve > available)
                {
                    break;
                }

                used += widths[i];
                shown++;
            }
        }

        for (var i = shown; i < _chips.Count; i++)
        {
            _chips[i].Chip.Visibility = Visibility.Collapsed;
        }

        var hidden = _chips.Count - shown;
        _overflowText.Text = $"+{hidden}";
        _overflowChip.ToolTip = hidden > 0
            ? CreateTextToolTip(string.Join("\n", _chips.Skip(shown).Select(c => c.Label)))
            : null;
        _overflowChip.Visibility = hidden > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private double MeasureOverflow(int hiddenCount, System.Windows.Size constraint)
    {
        _overflowText.Text = $"+{hiddenCount}";
        _overflowChip.Visibility = Visibility.Visible;
        _overflowChip.Measure(constraint);
        return _overflowChip.DesiredSize.Width;
    }

    private static string FormatLabel(InlineContextItem item) => item.Kind switch
    {
        InlineContextKind.SelectedText => Loc.Format("Str_Launcher_SelectedTextCapsuleLabel", item.LineCount, item.CharCount),
        InlineContextKind.Image => Loc.Format("Str_Launcher_PastedImageCapsuleLabel", item.Number),
        InlineContextKind.PastedText => Loc.Format("Str_Launcher_PastedTextCapsuleLabel", item.Number, item.LineCount),
        _ => item.DisplayPath,
    };

    private Border CreateChip(InlineContextItem item, string label)
    {
        var icon = new System.Windows.Shapes.Path
        {
            Style = (Style)FindResource("EchoChipIconStyle"),
            Data = (Geometry)FindResource(item.Kind switch
            {
                InlineContextKind.Directory => "CapsuleIconFolder",
                InlineContextKind.SelectedText => "CapsuleIconSelectedText",
                InlineContextKind.Image => "CapsuleIconImage",
                InlineContextKind.PastedText => "CapsuleIconPastedText",
                _ => "CapsuleIconFile",
            }),
        };
        var text = new TextBlock
        {
            Style = (Style)FindResource("EchoChipTextStyle"),
            Text = label,
        };
        if (item.Kind == InlineContextKind.SelectedText)
        {
            icon.SetResourceReference(Shape.StrokeProperty, "TextCode");
            text.SetResourceReference(TextBlock.ForegroundProperty, "TextCode");
        }

        var content = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        content.Children.Add(icon);
        content.Children.Add(text);
        return new Border
        {
            Style = (Style)FindResource("EchoChipBorderStyle"),
            Child = content,
            ToolTip = CreateChipToolTip(item),
        };
    }

    private object? CreateChipToolTip(InlineContextItem item)
    {
        var detail = item.Kind is InlineContextKind.SelectedText or InlineContextKind.PastedText
            ? item.PreviewText
            : item.FullPath;
        if (item.Kind != InlineContextKind.Image || item.FullPath is null)
        {
            return string.IsNullOrWhiteSpace(detail) ? null : CreateTextToolTip(detail);
        }

        var panel = new StackPanel();
        if (TryLoadThumbnail(item.FullPath) is { } thumbnail)
        {
            panel.Children.Add(new System.Windows.Controls.Image
            {
                Source = thumbnail,
                MaxWidth = ImageToolTipDecodeWidth,
                MaxHeight = 240,
                Margin = new Thickness(0, 0, 0, 5),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                Stretch = Stretch.Uniform,
            });
        }

        panel.Children.Add(new TextBlock { Style = (Style)FindResource("EchoChipToolTipTextStyle"), Text = item.FullPath });
        return new System.Windows.Controls.ToolTip { Content = panel, MaxWidth = 460 };
    }

    private System.Windows.Controls.ToolTip CreateTextToolTip(string text) => new()
    {
        MaxWidth = 460,
        Content = new TextBlock { Style = (Style)FindResource("EchoChipToolTipTextStyle"), Text = text },
    };

    private static BitmapImage? TryLoadThumbnail(string path)
    {
        try
        {
            using var stream = new MemoryStream(File.ReadAllBytes(path));
            var pixelWidth = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0].PixelWidth;
            stream.Position = 0;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = Math.Min(pixelWidth, ImageToolTipDecodeWidth);
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception exception) when (exception is IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or FileFormatException)
        {
            return null;
        }
    }
}
