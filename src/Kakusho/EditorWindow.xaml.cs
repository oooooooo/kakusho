using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Point = System.Windows.Point;
using Rect = System.Windows.Rect;
using Size = System.Windows.Size;
using Keyboard = System.Windows.Input.Keyboard;
using ModifierKeys = System.Windows.Input.ModifierKeys;
using Key = System.Windows.Input.Key;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using MouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;
using MouseButtonState = System.Windows.Input.MouseButtonState;
using ColorDialog = System.Windows.Forms.ColorDialog;

namespace Kakusho;

public partial class EditorWindow : Window
{
    private enum Tool
    {
        Select,
        Rectangle,
        Ellipse,
        Arrow,
        Freehand,
        Text,
        Stamp,
        Mosaic,
    }

    /// <summary>
    /// Named "StrokeStyle" (not "DashStyle") to avoid colliding with WPF's own
    /// <see cref="System.Windows.Media.DashStyle"/> class. Arrows are excluded: their
    /// shaft/head are a single filled <c>Path</c> geometry, not a stroked line, so
    /// there's no <c>Stroke</c>/<c>StrokeDashArray</c> to apply this to without a
    /// much larger rework of <c>ArrowGeometry</c>.
    /// </summary>
    private enum StrokeStyle
    {
        Solid,
        Dotted,
        Dashed,
    }

    private sealed record RectanglePayload(Rect Rect, System.Drawing.Color Color, double Thickness, StrokeStyle Style);
    private sealed record EllipsePayload(Rect Rect, System.Drawing.Color Color, double Thickness, StrokeStyle Style);
    private sealed record ArrowPayload(Point Start, Point End, System.Drawing.Color Color, double Thickness);
    private sealed record FreehandPayload(IReadOnlyList<Point> Points, System.Drawing.Color Color, double Thickness, StrokeStyle Style);
    private sealed record TextPayload(string Text, Point Position, System.Drawing.Color Color);
    private sealed record StampPayload(int Number, Point Position, System.Drawing.Color Color);
    private sealed record MosaicPayload(Rect Rect);

    private const double DefaultThickness = 8;
    private const int MosaicBlockSize = 12;
    private const double TextFontSize = 48;
    private const double StampDiameter = 40;
    private const double StampFontSize = 20;
    private const double ResizeHandleSize = 14;
    private const double PasteOffset = 24;

    // Filters oversampled MouseMove jitter out of a freehand stroke before smoothing.
    // Tuned by feel: small enough to preserve detail, large enough to smooth jitter.
    private const double FreehandSimplifyDistance = 3;

    // Segoe UI Semibold reads as a plain, professional weight rather than the
    // rounder/bolder "badge" look of a bare Bold FontWeight on the default family.
    private static readonly System.Windows.Media.FontFamily StampFontFamily = new("Segoe UI Semibold");

    private static double ArrowHeadLengthFor(double thickness) => thickness * 2 * 1.2;

    private static double ArrowHeadWidthFor(double thickness) => thickness * 3 * 1.2;

    /// <summary>
    /// WPF's StrokeDashArray units are multiples of the stroke's own thickness, so
    /// these patterns scale automatically with whatever thickness is selected.
    /// Dotted uses a round <c>StrokeDashCap</c> so short dashes render as circular
    /// dots instead of little rectangles.
    /// </summary>
    private static void ApplyStrokeStyle(System.Windows.Shapes.Shape shape, StrokeStyle style)
    {
        switch (style)
        {
            case StrokeStyle.Dotted:
                // A zero-length dash with a round cap renders as a circular dot —
                // the standard WPF idiom for a dotted stroke.
                shape.StrokeDashArray = new System.Windows.Media.DoubleCollection { 0, 2 };
                shape.StrokeDashCap = System.Windows.Media.PenLineCap.Round;
                break;

            case StrokeStyle.Dashed:
                shape.StrokeDashArray = new System.Windows.Media.DoubleCollection { 3, 2 };
                shape.StrokeDashCap = System.Windows.Media.PenLineCap.Flat;
                break;

            default:
                shape.StrokeDashArray = null;
                shape.StrokeDashCap = System.Windows.Media.PenLineCap.Flat;
                break;
        }
    }

    /// <summary>
    /// Converts <see cref="FreehandGeometry.Smooth"/>'s pure-math segment list into an
    /// actual WPF <see cref="System.Windows.Media.PathGeometry"/>. This WPF-facing
    /// conversion step is deliberately kept separate from (and thin over) the pure
    /// geometry math, mirroring how <c>AddArrowAnnotation</c>'s <c>Rebuild()</c>
    /// converts <see cref="ArrowGeometry.Compute"/>'s output into real Path data.
    /// </summary>
    private static System.Windows.Media.PathGeometry BuildFreehandGeometry(GeometryPoint[] points)
    {
        var segments = FreehandGeometry.Smooth(points);
        var figure = new System.Windows.Media.PathFigure(
            ToWpfPoint(points[0]),
            segments.Select(ToWpfSegment),
            false);
        return new System.Windows.Media.PathGeometry(new[] { figure });
    }

    private static Point ToWpfPoint(GeometryPoint p) => new(p.X, p.Y);

    private static System.Windows.Media.PathSegment ToWpfSegment(FreehandGeometry.Segment segment) =>
        segment.Control is { } control
            ? new System.Windows.Media.QuadraticBezierSegment(ToWpfPoint(control), ToWpfPoint(segment.End), true)
            : new System.Windows.Media.LineSegment(ToWpfPoint(segment.End), true);

    private readonly System.Drawing.Bitmap _bitmap;
    private readonly string _fileNamePrefix;
    private readonly string _saveFolder;
    private readonly string _autoSaveFilePath;
    private readonly BitmapSource _baseImageSource;
    private ToggleButton[] _toolButtons = Array.Empty<ToggleButton>();
    private Button[] _colorSwatches = Array.Empty<Button>();
    private Button[] _thicknessButtons = Array.Empty<Button>();
    private Button[] _lineStyleButtons = Array.Empty<Button>();
    private Tool _activeTool = Tool.Rectangle;
    private System.Drawing.Color _currentColor = System.Drawing.Color.FromArgb(255, 253, 6, 93);
    private double _currentThickness = DefaultThickness;
    private StrokeStyle _currentStrokeStyle = StrokeStyle.Solid;

    private Point _dragStart;
    private bool _isDragging;
    private readonly List<Point> _freehandRawPoints = new();
    private TextBox? _activeTextBox;
    private Point _textInputPosition;

    private readonly HashSet<FrameworkElement> _selectedAnnotations = new();
    private readonly Dictionary<FrameworkElement, FrameworkElement> _selectionOutlines = new();
    private readonly Dictionary<FrameworkElement, FrameworkElement> _resizeHandles = new();

    // Auto-save paths claimed by editors that are still open. A brand-new editor
    // hasn't written its file yet (that happens on Loaded), so File.Exists alone
    // can't stop a second editor from picking the same path.
    private static readonly HashSet<string> ReservedAutoSavePaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<FrameworkElement, object> _annotationPayloads = new();
    private readonly Dictionary<FrameworkElement, Action<double>> _arrowThicknessSetters = new();
    private List<object>? _annotationClipboard;
    private readonly PasteCascade _pasteCascade = new();
    private readonly Stack<(Action Undo, Action Redo)> _undoStack = new();
    private readonly Stack<(Action Undo, Action Redo)> _redoStack = new();

    public EditorWindow(System.Drawing.Bitmap bitmap, string fileNamePrefix, string saveFolder)
    {
        InitializeComponent();
        _bitmap = bitmap;
        _fileNamePrefix = fileNamePrefix;
        _saveFolder = saveFolder;
        _autoSaveFilePath = CaptureFilePath.Build(
            saveFolder, fileNamePrefix, DateTime.Now,
            path => File.Exists(path) || ReservedAutoSavePaths.Contains(path));
        ReservedAutoSavePaths.Add(_autoSaveFilePath);
        _baseImageSource = ImageUtils.ToBitmapSource(_bitmap);

        MaxWidth = SystemParameters.WorkArea.Width * 0.95;
        MaxHeight = SystemParameters.WorkArea.Height * 0.95;

        _toolButtons = new[]
        {
            SelectToolButton, RectangleToolButton, EllipseToolButton, ArrowToolButton, FreehandToolButton,
            TextToolButton, StampToolButton, MosaicToolButton,
        };
        _colorSwatches = new[]
        {
            ColorPink, ColorRed, ColorOrange, ColorYellow, ColorGreen, ColorBlue, ColorBlack, ColorWhite, ColorMoreButton,
        };
        _thicknessButtons = new[] { ThicknessThin, ThicknessMedium, ThicknessThick };
        _lineStyleButtons = new[] { LineStyleSolid, LineStyleDotted, LineStyleDashed };

        RectangleToolButton.IsChecked = true;
        SelectSwatch(ColorPink);
        SelectThicknessButton(ThicknessMedium);
        SelectLineStyleButton(LineStyleSolid);
        UpdatePreviewStyle();

        CapturedImage.Source = _baseImageSource;
        CapturedImage.Width = _bitmap.Width;
        CapturedImage.Height = _bitmap.Height;
        PreviewCanvas.Width = _bitmap.Width;
        PreviewCanvas.Height = _bitmap.Height;

        // RenderComposite renders ImageContainer at its laid-out size. Inside the
        // ScrollViewer it would otherwise stretch to the viewport, so any capture
        // narrower than the editor window (its toolbar alone is ~1000px) came out
        // padded to the window's width.
        ImageContainer.Width = _bitmap.Width;
        ImageContainer.Height = _bitmap.Height;

        // ActualWidth/Height (needed to render the clipboard/save composite) aren't
        // valid until the window has gone through a layout pass.
        Loaded += (_, _) => RefreshClipboard();
        Closed += (_, _) =>
        {
            _bitmap.Dispose();
            ReservedAutoSavePaths.Remove(_autoSaveFilePath);
        };
    }

    /// <summary>
    /// Renders the captured image together with any live annotation overlays (text,
    /// rectangles, arrows, mosaic tiles) exactly as shown on screen, for clipboard/save.
    /// </summary>
    private BitmapSource RenderComposite()
    {
        // The resize handles and selection outlines live inside the same visual tree
        // as the annotations, so without this they'd be baked into every saved or
        // copied image. Hidden (not Collapsed) keeps each annotation's layout intact.
        var editorChrome = _resizeHandles.Values.Concat(_selectionOutlines.Values)
            .Select(element => (Element: element, Visibility: element.Visibility))
            .ToList();
        foreach (var (element, _) in editorChrome)
        {
            element.Visibility = Visibility.Hidden;
        }

        try
        {
            return RenderImageContainer();
        }
        finally
        {
            foreach (var (element, visibility) in editorChrome)
            {
                element.Visibility = visibility;
            }
        }
    }

    private BitmapSource RenderImageContainer()
    {
        // RenderTargetBitmap.Render draws whatever was last laid out and doesn't run
        // layout itself. Every caller renders right after adding or changing an
        // annotation in the same event, so without this the newest edit is missing
        // from the clipboard/auto-save — e.g. a fresh mosaic leaves the original
        // pixels in what the user pastes, while the screen shows them hidden.
        ImageContainer.UpdateLayout();

        int width = (int)Math.Ceiling(ImageContainer.ActualWidth);
        int height = (int)Math.Ceiling(ImageContainer.ActualHeight);
        var rtb = new RenderTargetBitmap(Math.Max(1, width), Math.Max(1, height), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        rtb.Render(ImageContainer);
        rtb.Freeze();
        return rtb;
    }

    private void RefreshClipboard()
    {
        var result = ImageUtils.SetClipboard(RenderComposite(), _autoSaveFilePath);
        ShowSaveResult(result.SaveError);
        CopyErrorBar.Visibility = result.Copied ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnCopyAgainClick(object sender, RoutedEventArgs e) => RefreshClipboard();

    /// <summary>
    /// The README tells users there's no need to save, so a failed auto-save must not
    /// be silent: they'd close the editor and only later find the file missing or
    /// stale. The bar stays up until a later save succeeds.
    /// </summary>
    private void ShowSaveResult(string? saveError)
    {
        if (saveError is null)
        {
            SaveErrorBar.Visibility = Visibility.Collapsed;
            return;
        }

        SaveErrorText.Text = Strings.AutoSaveFailed(_autoSaveFilePath, saveError);
        SaveErrorBar.Visibility = Visibility.Visible;
    }

    private void OnToolButtonClick(object sender, RoutedEventArgs e)
    {
        if (_activeTextBox is not null)
        {
            CommitTextInput();
        }

        foreach (var button in _toolButtons)
        {
            button.IsChecked = ReferenceEquals(button, sender);
        }

        if (ReferenceEquals(sender, SelectToolButton))
        {
            _activeTool = Tool.Select;
        }
        else if (ReferenceEquals(sender, RectangleToolButton))
        {
            _activeTool = Tool.Rectangle;
        }
        else if (ReferenceEquals(sender, EllipseToolButton))
        {
            _activeTool = Tool.Ellipse;
        }
        else if (ReferenceEquals(sender, ArrowToolButton))
        {
            _activeTool = Tool.Arrow;
        }
        else if (ReferenceEquals(sender, FreehandToolButton))
        {
            _activeTool = Tool.Freehand;
        }
        else if (ReferenceEquals(sender, TextToolButton))
        {
            _activeTool = Tool.Text;
        }
        else if (ReferenceEquals(sender, StampToolButton))
        {
            _activeTool = Tool.Stamp;
        }
        else if (ReferenceEquals(sender, MosaicToolButton))
        {
            _activeTool = Tool.Mosaic;
        }
    }

    private void OnColorSwatchClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string hex } button)
        {
            return;
        }

        _currentColor = System.Drawing.ColorTranslator.FromHtml(hex);
        SelectSwatch(button);
        UpdatePreviewStyle();
        RecolorSelectedAnnotations(_currentColor);
    }

    private void OnMoreColorClick(object sender, RoutedEventArgs e)
    {
        using var dialog = new ColorDialog { Color = _currentColor, FullOpen = true };
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            _currentColor = dialog.Color;
            SelectSwatch(ColorMoreButton);
            UpdatePreviewStyle();
            RecolorSelectedAnnotations(_currentColor);
        }
    }

    /// <summary>
    /// If any annotations are currently selected, clicking a color swatch recolors
    /// them immediately instead of only affecting annotations drawn from now on.
    /// Mosaic annotations have no color concept and are left alone.
    /// </summary>
    private void RecolorSelectedAnnotations(System.Drawing.Color color)
    {
        if (_selectedAnnotations.Count == 0)
        {
            return;
        }

        var previousColors = new Dictionary<FrameworkElement, System.Drawing.Color>();
        foreach (var root in _selectedAnnotations)
        {
            if (_annotationPayloads.TryGetValue(root, out var payload) && TryGetColor(payload, out var oldColor))
            {
                previousColors[root] = oldColor;
                RecolorAnnotation(root, color);
            }
        }

        if (previousColors.Count == 0)
        {
            return;
        }

        PushUndo(
            undo: () =>
            {
                foreach (var (root, oldColor) in previousColors)
                {
                    RecolorAnnotation(root, oldColor);
                }

                RefreshClipboard();
            },
            redo: () =>
            {
                foreach (var root in previousColors.Keys)
                {
                    RecolorAnnotation(root, color);
                }

                RefreshClipboard();
            });

        RefreshClipboard();
    }

    private void RecolorAnnotation(FrameworkElement root, System.Drawing.Color color)
    {
        if (root is not Grid grid || grid.Children.Count == 0 || !_annotationPayloads.TryGetValue(root, out var payload))
        {
            return;
        }

        var brush = ColorBrush(color);
        var visual = grid.Children[0];

        switch (payload)
        {
            case RectanglePayload r:
                if (visual is System.Windows.Shapes.Rectangle rectVisual)
                {
                    rectVisual.Stroke = brush;
                }

                _annotationPayloads[root] = r with { Color = color };
                break;

            case EllipsePayload el:
                if (visual is System.Windows.Shapes.Ellipse ellipseVisual)
                {
                    ellipseVisual.Stroke = brush;
                }

                _annotationPayloads[root] = el with { Color = color };
                break;

            case ArrowPayload a:
                if (visual is System.Windows.Shapes.Path arrowPath)
                {
                    arrowPath.Fill = brush;
                }

                _annotationPayloads[root] = a with { Color = color };
                break;

            case FreehandPayload f:
                if (visual is Viewbox { Child: System.Windows.Shapes.Path freehandPath })
                {
                    freehandPath.Stroke = brush;
                }

                _annotationPayloads[root] = f with { Color = color };
                break;

            case TextPayload t:
                if (visual is Viewbox { Child: TextBlock textBlock })
                {
                    textBlock.Foreground = brush;
                }

                _annotationPayloads[root] = t with { Color = color };
                break;

            case StampPayload s:
                if (visual is Viewbox { Child: Grid { Children: [System.Windows.Shapes.Ellipse stampEllipse, ..] } })
                {
                    stampEllipse.Fill = brush;
                }

                _annotationPayloads[root] = s with { Color = color };
                break;
        }
    }

    private static bool TryGetColor(object payload, out System.Drawing.Color color)
    {
        switch (payload)
        {
            case RectanglePayload r:
                color = r.Color;
                return true;
            case EllipsePayload el:
                color = el.Color;
                return true;
            case ArrowPayload a:
                color = a.Color;
                return true;
            case FreehandPayload f:
                color = f.Color;
                return true;
            case TextPayload t:
                color = t.Color;
                return true;
            case StampPayload s:
                color = s.Color;
                return true;
            default:
                color = default;
                return false;
        }
    }

    private void SelectSwatch(Button selected)
    {
        foreach (var swatch in _colorSwatches)
        {
            swatch.BorderThickness = new Thickness(1);
            swatch.BorderBrush = System.Windows.Media.Brushes.Black;
        }

        selected.BorderThickness = new Thickness(3);
        selected.BorderBrush = System.Windows.Media.Brushes.DeepSkyBlue;
    }

    private void OnThicknessButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tagText } button ||
            !double.TryParse(tagText, NumberStyles.Float, CultureInfo.InvariantCulture, out var thickness))
        {
            return;
        }

        _currentThickness = thickness;
        SelectThicknessButton(button);
        UpdatePreviewStyle();
        RethicknessSelectedAnnotations(thickness);
    }

    private void SelectThicknessButton(Button selected)
    {
        foreach (var button in _thicknessButtons)
        {
            button.BorderThickness = new Thickness(1);
            button.BorderBrush = System.Windows.Media.Brushes.Black;
        }

        selected.BorderThickness = new Thickness(3);
        selected.BorderBrush = System.Windows.Media.Brushes.DeepSkyBlue;
    }

    /// <summary>
    /// Mirrors <see cref="RecolorSelectedAnnotations"/>: if any annotations are
    /// selected, clicking a thickness swatch restyles them immediately. Text/Mosaic/
    /// Stamp have no stroke-thickness concept and are left alone.
    /// </summary>
    private void RethicknessSelectedAnnotations(double thickness)
    {
        if (_selectedAnnotations.Count == 0)
        {
            return;
        }

        var previousThicknesses = new Dictionary<FrameworkElement, double>();
        foreach (var root in _selectedAnnotations)
        {
            if (_annotationPayloads.TryGetValue(root, out var payload) && TryGetThickness(payload, out var oldThickness))
            {
                previousThicknesses[root] = oldThickness;
                ApplyThickness(root, thickness);
            }
        }

        if (previousThicknesses.Count == 0)
        {
            return;
        }

        PushUndo(
            undo: () =>
            {
                foreach (var (root, oldThickness) in previousThicknesses)
                {
                    ApplyThickness(root, oldThickness);
                }

                RefreshClipboard();
            },
            redo: () =>
            {
                foreach (var root in previousThicknesses.Keys)
                {
                    ApplyThickness(root, thickness);
                }

                RefreshClipboard();
            });

        RefreshClipboard();
    }

    /// <summary>
    /// Rectangle/Ellipse only need their Stroke updated. Arrow geometry (shaft/head
    /// size) is derived from thickness, so it goes through the rebuild delegate an
    /// arrow registers in <see cref="_arrowThicknessSetters"/> at creation time
    /// instead of a simple property set.
    /// </summary>
    private void ApplyThickness(FrameworkElement root, double thickness)
    {
        if (root is not Grid grid || grid.Children.Count == 0 || !_annotationPayloads.TryGetValue(root, out var payload))
        {
            return;
        }

        var visual = grid.Children[0];

        switch (payload)
        {
            case RectanglePayload r:
                if (visual is System.Windows.Shapes.Rectangle rectVisual)
                {
                    rectVisual.StrokeThickness = thickness;
                }

                _annotationPayloads[root] = r with { Thickness = thickness };
                break;

            case EllipsePayload el:
                if (visual is System.Windows.Shapes.Ellipse ellipseVisual)
                {
                    ellipseVisual.StrokeThickness = thickness;
                }

                _annotationPayloads[root] = el with { Thickness = thickness };
                break;

            case ArrowPayload a:
                if (_arrowThicknessSetters.TryGetValue(root, out var setThickness))
                {
                    setThickness(thickness);
                }

                _annotationPayloads[root] = a with { Thickness = thickness };
                break;

            case FreehandPayload f:
                if (visual is Viewbox { Child: System.Windows.Shapes.Path freehandPath })
                {
                    freehandPath.StrokeThickness = thickness;
                }

                _annotationPayloads[root] = f with { Thickness = thickness };
                break;
        }
    }

    private static bool TryGetThickness(object payload, out double thickness)
    {
        switch (payload)
        {
            case RectanglePayload r:
                thickness = r.Thickness;
                return true;
            case EllipsePayload el:
                thickness = el.Thickness;
                return true;
            case ArrowPayload a:
                thickness = a.Thickness;
                return true;
            case FreehandPayload f:
                thickness = f.Thickness;
                return true;
            default:
                thickness = default;
                return false;
        }
    }

    private void OnLineStyleButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tagText } button || !Enum.TryParse<StrokeStyle>(tagText, out var style))
        {
            return;
        }

        _currentStrokeStyle = style;
        SelectLineStyleButton(button);
        UpdatePreviewStyle();
        RestyleSelectedAnnotations(style);
    }

    private void SelectLineStyleButton(Button selected)
    {
        foreach (var button in _lineStyleButtons)
        {
            button.BorderThickness = new Thickness(1);
            button.BorderBrush = System.Windows.Media.Brushes.Black;
        }

        selected.BorderThickness = new Thickness(3);
        selected.BorderBrush = System.Windows.Media.Brushes.DeepSkyBlue;
    }

    /// <summary>
    /// Mirrors <see cref="RecolorSelectedAnnotations"/>/<see cref="RethicknessSelectedAnnotations"/>.
    /// Rectangle/Ellipse/Freehand have a line style to change; Arrow is a filled shape
    /// (see <see cref="StrokeStyle"/>) and is left alone, same as Text/Mosaic/Stamp.
    /// </summary>
    private void RestyleSelectedAnnotations(StrokeStyle style)
    {
        if (_selectedAnnotations.Count == 0)
        {
            return;
        }

        var previousStyles = new Dictionary<FrameworkElement, StrokeStyle>();
        foreach (var root in _selectedAnnotations)
        {
            if (_annotationPayloads.TryGetValue(root, out var payload) && TryGetLineStyle(payload, out var oldStyle))
            {
                previousStyles[root] = oldStyle;
                ApplyLineStyle(root, style);
            }
        }

        if (previousStyles.Count == 0)
        {
            return;
        }

        PushUndo(
            undo: () =>
            {
                foreach (var (root, oldStyle) in previousStyles)
                {
                    ApplyLineStyle(root, oldStyle);
                }

                RefreshClipboard();
            },
            redo: () =>
            {
                foreach (var root in previousStyles.Keys)
                {
                    ApplyLineStyle(root, style);
                }

                RefreshClipboard();
            });

        RefreshClipboard();
    }

    private void ApplyLineStyle(FrameworkElement root, StrokeStyle style)
    {
        if (root is not Grid grid || grid.Children.Count == 0 || !_annotationPayloads.TryGetValue(root, out var payload))
        {
            return;
        }

        var visual = grid.Children[0];

        switch (payload)
        {
            case RectanglePayload r:
                if (visual is System.Windows.Shapes.Rectangle rectVisual)
                {
                    ApplyStrokeStyle(rectVisual, style);
                }

                _annotationPayloads[root] = r with { Style = style };
                break;

            case EllipsePayload el:
                if (visual is System.Windows.Shapes.Ellipse ellipseVisual)
                {
                    ApplyStrokeStyle(ellipseVisual, style);
                }

                _annotationPayloads[root] = el with { Style = style };
                break;

            case FreehandPayload f:
                if (visual is Viewbox { Child: System.Windows.Shapes.Path freehandPath })
                {
                    ApplyStrokeStyle(freehandPath, style);
                }

                _annotationPayloads[root] = f with { Style = style };
                break;
        }
    }

    private static bool TryGetLineStyle(object payload, out StrokeStyle style)
    {
        switch (payload)
        {
            case RectanglePayload r:
                style = r.Style;
                return true;
            case EllipsePayload el:
                style = el.Style;
                return true;
            case FreehandPayload f:
                style = f.Style;
                return true;
            default:
                style = default;
                return false;
        }
    }

    private void UpdatePreviewStyle()
    {
        var brush = ColorBrush(_currentColor);
        PreviewRect.Stroke = brush;
        PreviewRect.StrokeThickness = _currentThickness;
        ApplyStrokeStyle(PreviewRect, _currentStrokeStyle);
        PreviewEllipse.Stroke = brush;
        PreviewEllipse.StrokeThickness = _currentThickness;
        ApplyStrokeStyle(PreviewEllipse, _currentStrokeStyle);
        PreviewLine.Stroke = brush;
        PreviewLine.StrokeThickness = _currentThickness;
        PreviewFreehand.Stroke = brush;
        PreviewFreehand.StrokeThickness = _currentThickness;
        ApplyStrokeStyle(PreviewFreehand, _currentStrokeStyle);
    }

    private static System.Windows.Media.SolidColorBrush ColorBrush(System.Drawing.Color color) =>
        new(System.Windows.Media.Color.FromArgb(color.A, color.R, color.G, color.B));

    private void OnSaveClick(object sender, RoutedEventArgs e) => OverwriteSave();

    private void OnSaveAsClick(object sender, RoutedEventArgs e) => SaveToFile();

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
        bool textBoxActive = _activeTextBox is not null;

        if (ctrl && e.Key == Key.S)
        {
            OverwriteSave();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.E)
        {
            SaveToFile();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.Z && !shift && !textBoxActive)
        {
            Undo();
            e.Handled = true;
        }
        else if (ctrl && (e.Key == Key.Y || (e.Key == Key.Z && shift)) && !textBoxActive)
        {
            // Ctrl+Y is the Windows-standard redo shortcut; Ctrl+Shift+Z covers the
            // convention many web/Mac apps use instead.
            Redo();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.C && !textBoxActive && _selectedAnnotations.Count > 0)
        {
            CopySelectedAnnotations();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.X && !textBoxActive && _selectedAnnotations.Count > 0)
        {
            CutSelectedAnnotations();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.V && !textBoxActive)
        {
            PasteAnnotations();
            e.Handled = true;
        }
        else if ((e.Key == Key.Delete || e.Key == Key.Back) && !textBoxActive && _selectedAnnotations.Count > 0)
        {
            DeleteSelectedAnnotations();
            e.Handled = true;
        }
    }

    /// <summary>
    /// Registers a reversible action just performed. <paramref name="redo"/> must
    /// reproduce the exact same end state <paramref name="undo"/> reverses from —
    /// it's what re-applies the action if the user undoes and then redoes it.
    /// Any new action clears the redo stack, matching standard editor behavior:
    /// redo history is only valid for a straight-line undo you haven't diverged from.
    /// </summary>
    private void PushUndo(Action undo, Action redo)
    {
        _undoStack.Push((undo, redo));
        _redoStack.Clear();
    }

    private void Undo()
    {
        if (_undoStack.Count == 0)
        {
            return;
        }

        var entry = _undoStack.Pop();
        entry.Undo();
        _redoStack.Push(entry);
    }

    private void Redo()
    {
        if (_redoStack.Count == 0)
        {
            return;
        }

        var entry = _redoStack.Pop();
        entry.Redo();
        _undoStack.Push(entry);
    }

    private void ClearSelection()
    {
        foreach (var root in _selectedAnnotations)
        {
            if (_selectionOutlines.TryGetValue(root, out var outline))
            {
                outline.Visibility = Visibility.Collapsed;
            }
        }

        _selectedAnnotations.Clear();
    }

    private void SelectOnly(FrameworkElement root)
    {
        ClearSelection();
        AddToSelection(root);
    }

    private void AddToSelection(FrameworkElement root)
    {
        if (_selectedAnnotations.Add(root) && _selectionOutlines.TryGetValue(root, out var outline))
        {
            outline.Visibility = Visibility.Visible;
        }
    }

    private void RemoveFromSelection(FrameworkElement root)
    {
        if (_selectedAnnotations.Remove(root) && _selectionOutlines.TryGetValue(root, out var outline))
        {
            outline.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>
    /// Selects every annotation whose bounds intersect <paramref name="marquee"/> —
    /// used after a rubber-band drag with the select tool.
    /// </summary>
    private void SelectWithinMarquee(Rect marquee)
    {
        foreach (var root in PreviewCanvas.Children.OfType<FrameworkElement>())
        {
            if (!_annotationPayloads.ContainsKey(root))
            {
                continue;
            }

            // root (the Grid wrapper AddAnnotation creates) never gets an explicit
            // Width/Height — it auto-sizes to its visual child — so root.Width/Height
            // is always NaN. Use the post-layout ActualWidth/Height instead.
            var bounds = new Rect(Canvas.GetLeft(root), Canvas.GetTop(root), root.ActualWidth, root.ActualHeight);
            if (marquee.IntersectsWith(bounds))
            {
                AddToSelection(root);
            }
        }
    }

    private void DeleteSelectedAnnotations()
    {
        if (_selectedAnnotations.Count == 0)
        {
            return;
        }

        var restoreEntries = new List<(FrameworkElement Root, int Index)>();
        foreach (var root in _selectedAnnotations.ToList())
        {
            int index = PreviewCanvas.Children.IndexOf(root);
            if (index < 0)
            {
                continue;
            }

            restoreEntries.Add((root, index));
            PreviewCanvas.Children.RemoveAt(index);
        }

        _selectedAnnotations.Clear();

        PushUndo(
            undo: () =>
            {
                foreach (var (root, index) in restoreEntries.OrderBy(entry => entry.Index))
                {
                    PreviewCanvas.Children.Insert(Math.Min(index, PreviewCanvas.Children.Count), root);
                }

                RefreshClipboard();
            },
            redo: () =>
            {
                foreach (var (root, _) in restoreEntries)
                {
                    PreviewCanvas.Children.Remove(root);
                    _selectedAnnotations.Remove(root);
                }

                RefreshClipboard();
            });

        RefreshClipboard();
    }

    private void CopySelectedAnnotations()
    {
        var payloads = _selectedAnnotations
            .Select(root => _annotationPayloads.TryGetValue(root, out var payload) ? payload : null)
            .Where(payload => payload is not null)
            .Select(payload => payload!)
            .ToList();

        if (payloads.Count == 0)
        {
            return;
        }

        _annotationClipboard = payloads;
        _pasteCascade.Reset();
    }

    private void CutSelectedAnnotations()
    {
        if (_selectedAnnotations.Count == 0)
        {
            return;
        }

        CopySelectedAnnotations();
        DeleteSelectedAnnotations();
    }

    private void PasteAnnotations()
    {
        if (_annotationClipboard is not { Count: > 0 } payloads)
        {
            return;
        }

        double offset = _pasteCascade.NextOffset(PasteOffset);
        ClearSelection();

        foreach (var payload in payloads)
        {
            FrameworkElement? pasted = payload switch
            {
                RectanglePayload r => AddRectangleAnnotation(Offset(r.Rect, offset), r.Color, r.Thickness, r.Style),
                EllipsePayload el => AddEllipseAnnotation(Offset(el.Rect, offset), el.Color, el.Thickness, el.Style),
                ArrowPayload a => AddArrowAnnotation(
                    new Point(a.Start.X + offset, a.Start.Y + offset),
                    new Point(a.End.X + offset, a.End.Y + offset),
                    a.Color,
                    a.Thickness),
                FreehandPayload f => AddFreehandAnnotation(
                    f.Points.Select(p => new Point(p.X + offset, p.Y + offset)).ToList(),
                    f.Color,
                    f.Thickness,
                    f.Style),
                TextPayload t => AddTextAnnotation(t.Text, new Point(t.Position.X + offset, t.Position.Y + offset), t.Color),
                StampPayload s => AddStampAnnotation(s.Number, new Point(s.Position.X + offset, s.Position.Y + offset), s.Color),
                MosaicPayload m => AddMosaicAnnotation(Offset(m.Rect, offset)),
                _ => null,
            };

            if (pasted is not null)
            {
                AddToSelection(pasted);
            }
        }

        RefreshClipboard();
    }

    private static Rect Offset(Rect rect, double delta) => new(rect.X + delta, rect.Y + delta, rect.Width, rect.Height);

    /// <summary>
    /// Silently (re)writes the composite to <see cref="_autoSaveFilePath"/> — the same
    /// path <see cref="RefreshClipboard"/> already keeps in sync after every edit, so
    /// this mostly just gives Ctrl+S/the toolbar save icon a definite, user-triggered
    /// "yes, it's saved" moment rather than relying entirely on the implicit auto-save.
    /// </summary>
    private void OverwriteSave()
    {
        ImageUtils.TryWritePng(ImageUtils.EncodeAsPng(RenderComposite()), _autoSaveFilePath, out var error);
        ShowSaveResult(error);
    }

    /// <summary>"Save As": always prompts for a destination, unlike <see cref="OverwriteSave"/>.</summary>
    private void SaveToFile()
    {
        var dialog = new SaveFileDialog
        {
            Filter = Strings.PngFilter,
            FileName = $"{_fileNamePrefix}_{DateTime.Now:yyyyMMdd_HHmmss}.png",
        };

        if (dialog.ShowDialog() == true
            && !ImageUtils.TryWritePng(ImageUtils.EncodeAsPng(RenderComposite()), dialog.FileName, out var error))
        {
            System.Windows.MessageBox.Show(
                this, Strings.SaveAsFailed(dialog.FileName, error!), "Kakusho",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnLoadClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = Strings.ImageFilter,
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        // Loading via a path can leave the file locked by GDI+ for the bitmap's
        // lifetime; reading through a stream and cloning detaches it immediately.
        using var stream = new FileStream(dialog.FileName, FileMode.Open, FileAccess.Read);
        using var loaded = new System.Drawing.Bitmap(stream);
        var bitmap = new System.Drawing.Bitmap(loaded);

        var editor = new EditorWindow(bitmap, Path.GetFileNameWithoutExtension(dialog.FileName), _saveFolder);
        editor.Show();
    }

    private void OnFileExitClick(object sender, RoutedEventArgs e) => Close();

    /// <summary>
    /// Greys out Edit-menu items that would currently no-op, mirroring what the
    /// equivalent keyboard shortcuts already guard against (see <see cref="OnPreviewKeyDown"/>).
    /// </summary>
    private void OnEditMenuOpened(object sender, RoutedEventArgs e)
    {
        bool hasSelection = _selectedAnnotations.Count > 0;
        UndoMenuItem.IsEnabled = _undoStack.Count > 0;
        RedoMenuItem.IsEnabled = _redoStack.Count > 0;
        CutMenuItem.IsEnabled = hasSelection;
        CopyMenuItem.IsEnabled = hasSelection;
        PasteMenuItem.IsEnabled = _annotationClipboard is { Count: > 0 };
        DeleteMenuItem.IsEnabled = hasSelection;
    }

    private void OnUndoMenuClick(object sender, RoutedEventArgs e) => Undo();

    private void OnRedoMenuClick(object sender, RoutedEventArgs e) => Redo();

    private void OnCutMenuClick(object sender, RoutedEventArgs e) => CutSelectedAnnotations();

    private void OnCopyMenuClick(object sender, RoutedEventArgs e) => CopySelectedAnnotations();

    private void OnPasteMenuClick(object sender, RoutedEventArgs e) => PasteAnnotations();

    private void OnDeleteMenuClick(object sender, RoutedEventArgs e) => DeleteSelectedAnnotations();

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        if (System.Windows.Application.Current is not App app || app.HotkeyCoordinator is not { } coordinator)
        {
            return;
        }

        var window = new SettingsWindow(coordinator);
        window.Show();
    }

    private void OnCanvasMouseDown(object sender, MouseButtonEventArgs e)
    {
        // Only reached when the click lands on empty canvas: existing annotations
        // mark their own MouseLeftButtonDown as handled, so this never fires for them.
        // Shift keeps the existing selection so a shift+marquee-drag adds to it,
        // mirroring shift+click on an individual annotation.
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != ModifierKeys.Shift)
        {
            ClearSelection();
        }

        var position = e.GetPosition(PreviewCanvas);

        // Select and Mosaic both start by dragging out an area rather than drawing a
        // colored shape, so they share the neutral dashed marquee visual instead of
        // PreviewRect (which is styled to match the rectangle-annotation tool).
        if (_activeTool is Tool.Select or Tool.Mosaic)
        {
            _dragStart = position;
            _isDragging = true;
            PreviewCanvas.CaptureMouse();
            Canvas.SetLeft(SelectionMarquee, position.X);
            Canvas.SetTop(SelectionMarquee, position.Y);
            SelectionMarquee.Width = 0;
            SelectionMarquee.Height = 0;
            SelectionMarquee.Visibility = Visibility.Visible;
            return;
        }

        if (_activeTool == Tool.Text)
        {
            BeginTextInput(position);
            return;
        }

        if (_activeTool == Tool.Stamp)
        {
            PlaceStamp(position);
            return;
        }

        if (_activeTool == Tool.Freehand)
        {
            _freehandRawPoints.Clear();
            _freehandRawPoints.Add(position);
            _isDragging = true;
            PreviewCanvas.CaptureMouse();
            PreviewFreehand.Data = null;
            PreviewFreehand.Visibility = Visibility.Visible;
            return;
        }

        _dragStart = position;
        _isDragging = true;
        PreviewCanvas.CaptureMouse();

        if (_activeTool == Tool.Arrow)
        {
            PreviewLine.X1 = PreviewLine.X2 = position.X;
            PreviewLine.Y1 = PreviewLine.Y2 = position.Y;
            PreviewLine.Visibility = Visibility.Visible;
        }
        else if (_activeTool == Tool.Ellipse)
        {
            PreviewEllipse.Visibility = Visibility.Visible;
        }
        else
        {
            PreviewRect.Visibility = Visibility.Visible;
        }
    }

    private void OnCanvasMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging)
        {
            return;
        }

        var current = e.GetPosition(PreviewCanvas);

        if (_activeTool is Tool.Select or Tool.Mosaic)
        {
            var marqueeRect = NormalizedRect(_dragStart, current);
            Canvas.SetLeft(SelectionMarquee, marqueeRect.X);
            Canvas.SetTop(SelectionMarquee, marqueeRect.Y);
            SelectionMarquee.Width = marqueeRect.Width;
            SelectionMarquee.Height = marqueeRect.Height;
            return;
        }

        if (_activeTool == Tool.Arrow)
        {
            PreviewLine.X2 = current.X;
            PreviewLine.Y2 = current.Y;
            return;
        }

        if (_activeTool == Tool.Freehand)
        {
            _freehandRawPoints.Add(current);
            var raw = _freehandRawPoints.Select(p => new GeometryPoint(p.X, p.Y)).ToArray();
            var simplified = FreehandGeometry.Simplify(raw, FreehandSimplifyDistance);
            PreviewFreehand.Data = simplified.Length >= 2 ? BuildFreehandGeometry(simplified) : null;
            return;
        }

        if (_activeTool == Tool.Ellipse)
        {
            var ellipseRect = NormalizedRect(_dragStart, current);
            Canvas.SetLeft(PreviewEllipse, ellipseRect.X);
            Canvas.SetTop(PreviewEllipse, ellipseRect.Y);
            PreviewEllipse.Width = ellipseRect.Width;
            PreviewEllipse.Height = ellipseRect.Height;
            return;
        }

        var rect = NormalizedRect(_dragStart, current);
        Canvas.SetLeft(PreviewRect, rect.X);
        Canvas.SetTop(PreviewRect, rect.Y);
        PreviewRect.Width = rect.Width;
        PreviewRect.Height = rect.Height;
    }

    private void OnCanvasMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging)
        {
            return;
        }

        _isDragging = false;
        PreviewCanvas.ReleaseMouseCapture();

        var current = e.GetPosition(PreviewCanvas);

        if (_activeTool is Tool.Select or Tool.Mosaic)
        {
            SelectionMarquee.Visibility = Visibility.Collapsed;
            var marqueeRect = NormalizedRect(_dragStart, current);

            if (_activeTool == Tool.Select)
            {
                SelectWithinMarquee(marqueeRect);
                return;
            }

            if (marqueeRect.Width < 2 || marqueeRect.Height < 2)
            {
                return;
            }

            AddMosaicAnnotation(marqueeRect);
            RefreshClipboard();
            return;
        }

        PreviewRect.Visibility = Visibility.Collapsed;
        PreviewLine.Visibility = Visibility.Collapsed;
        PreviewEllipse.Visibility = Visibility.Collapsed;
        PreviewFreehand.Visibility = Visibility.Collapsed;
        PreviewFreehand.Data = null;

        if (_activeTool == Tool.Arrow)
        {
            if ((current - _dragStart).Length < 4)
            {
                return;
            }

            AddArrowAnnotation(_dragStart, current, _currentColor, _currentThickness);
        }
        else if (_activeTool == Tool.Freehand)
        {
            var raw = _freehandRawPoints.Select(p => new GeometryPoint(p.X, p.Y)).ToArray();
            var simplified = FreehandGeometry.Simplify(raw, FreehandSimplifyDistance);
            _freehandRawPoints.Clear();

            if (simplified.Length < 2)
            {
                return;
            }

            var (minX, minY, maxX, maxY) = FreehandGeometry.BoundingBox(simplified);
            if (maxX - minX < 2 && maxY - minY < 2)
            {
                // A near-motionless click still yields >=2 simplified points (the
                // first/last raw point are always kept), but drawing an
                // effectively-invisible stroke isn't useful — mirrors Rectangle/
                // Ellipse's own "too small to bother" guard below.
                return;
            }

            AddFreehandAnnotation(simplified.Select(ToWpfPoint).ToList(), _currentColor, _currentThickness, _currentStrokeStyle);
        }
        else if (_activeTool == Tool.Ellipse)
        {
            var rect = NormalizedRect(_dragStart, current);
            if (rect.Width < 2 || rect.Height < 2)
            {
                return;
            }

            AddEllipseAnnotation(rect, _currentColor, _currentThickness, _currentStrokeStyle);
        }
        else
        {
            var rect = NormalizedRect(_dragStart, current);
            if (rect.Width < 2 || rect.Height < 2)
            {
                return;
            }

            AddRectangleAnnotation(rect, _currentColor, _currentThickness, _currentStrokeStyle);
        }

        RefreshClipboard();
    }

    /// <summary>
    /// The next stamp's number is derived from the highest number currently on the
    /// canvas, not a separate counter — this makes numbering self-correcting across
    /// undo/redo/delete without any extra state to keep in sync with the undo stack.
    /// </summary>
    private void PlaceStamp(Point position)
    {
        int nextNumber = 1 + PreviewCanvas.Children
            .OfType<FrameworkElement>()
            .Select(root => _annotationPayloads.TryGetValue(root, out var payload) ? payload : null)
            .OfType<StampPayload>()
            .Select(s => s.Number)
            .DefaultIfEmpty(0)
            .Max();

        AddStampAnnotation(nextNumber, position, _currentColor);
        RefreshClipboard();
    }

    private void BeginTextInput(Point position)
    {
        if (_activeTextBox is not null)
        {
            return;
        }

        var textBox = new TextBox
        {
            MinWidth = 80,
            FontSize = TextFontSize,
            FontWeight = FontWeights.Bold,
            Foreground = ColorBrush(_currentColor),
            Background = System.Windows.Media.Brushes.Transparent,
            BorderBrush = System.Windows.Media.Brushes.Gray,
            BorderThickness = new Thickness(1),
        };
        Canvas.SetLeft(textBox, position.X);
        Canvas.SetTop(textBox, position.Y - 4);

        _activeTextBox = textBox;
        _textInputPosition = position;

        textBox.LostKeyboardFocus += OnTextBoxLostFocus;
        textBox.PreviewKeyDown += OnTextBoxPreviewKeyDown;

        // A newly added element isn't focusable until it's actually part of the
        // visual tree with layout completed, so calling Focus() immediately after
        // Add() here would silently no-op; wait for Loaded instead.
        textBox.Loaded += (_, _) =>
        {
            textBox.Focus();
            Keyboard.Focus(textBox);
        };
        PreviewCanvas.Children.Add(textBox);
    }

    private void OnTextBoxPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitTextInput();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            RemoveActiveTextBox();
            e.Handled = true;
        }
    }

    private void OnTextBoxLostFocus(object sender, RoutedEventArgs e) => CommitTextInput();

    private void CommitTextInput()
    {
        if (_activeTextBox is null)
        {
            return;
        }

        string text = _activeTextBox.Text;
        var position = _textInputPosition;
        RemoveActiveTextBox();

        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        AddTextAnnotation(text, position, _currentColor);
        RefreshClipboard();
    }

    private void RemoveActiveTextBox()
    {
        if (_activeTextBox is null)
        {
            return;
        }

        var textBox = _activeTextBox;
        _activeTextBox = null;
        textBox.LostKeyboardFocus -= OnTextBoxLostFocus;
        textBox.PreviewKeyDown -= OnTextBoxPreviewKeyDown;
        PreviewCanvas.Children.Remove(textBox);
    }

    private FrameworkElement AddRectangleAnnotation(Rect rect, System.Drawing.Color color, double thickness, StrokeStyle style)
    {
        var visual = new System.Windows.Shapes.Rectangle
        {
            Stroke = ColorBrush(color),
            StrokeThickness = thickness,
            Fill = System.Windows.Media.Brushes.Transparent,
        };
        ApplyStrokeStyle(visual, style);
        var root = AddAnnotation(visual, rect.Width, rect.Height, new Point(rect.X, rect.Y));
        _annotationPayloads[root] = new RectanglePayload(rect, color, thickness, style);
        return root;
    }

    private FrameworkElement AddEllipseAnnotation(Rect rect, System.Drawing.Color color, double thickness, StrokeStyle style)
    {
        var visual = new System.Windows.Shapes.Ellipse
        {
            Stroke = ColorBrush(color),
            StrokeThickness = thickness,
            Fill = System.Windows.Media.Brushes.Transparent,
        };
        ApplyStrokeStyle(visual, style);
        var root = AddAnnotation(visual, rect.Width, rect.Height, new Point(rect.X, rect.Y));
        _annotationPayloads[root] = new EllipsePayload(rect, color, thickness, style);
        return root;
    }

    /// <summary>
    /// Unlike the other annotation types, an arrow's resize handle doesn't scale its
    /// bounding box (that would also scale the shaft/head thickness); it instead
    /// moves the tip (<c>currentEnd</c>) and rebuilds the geometry from scratch each
    /// time. Thickness changes go through the same rebuild via <c>currentThickness</c>
    /// (registered in <see cref="_arrowThicknessSetters"/>), so head length/width stay
    /// proportional to whatever thickness is currently set rather than a fixed constant.
    /// </summary>
    private FrameworkElement AddArrowAnnotation(Point start, Point end, System.Drawing.Color color, double thickness)
    {
        var path = new System.Windows.Shapes.Path
        {
            Fill = ColorBrush(color),
            Stretch = System.Windows.Media.Stretch.None,
        };

        var currentEnd = end;
        var currentThickness = thickness;
        Grid? root = null;

        (double Width, double Height, Point Position) Rebuild()
        {
            var headLength = ArrowHeadLengthFor(currentThickness);
            var headWidth = ArrowHeadWidthFor(currentThickness);
            var points = ArrowGeometry.Compute(start.X, start.Y, currentEnd.X, currentEnd.Y, currentThickness, headLength, headWidth);
            double pad = (Math.Max(currentThickness, headWidth) / 2.0) + 2;

            // Deliberately not the tight bounding box of `points`: that box's
            // extremes flip between the shaft's and the head's corners as the arrow
            // is shortened or reoriented, which made the container jump position
            // mid-drag. Bounds derived only from start/currentEnd change smoothly.
            var (originX, originY, width, height) = ArrowGeometry.StableBounds(start.X, start.Y, currentEnd.X, currentEnd.Y, pad);

            Point Local(int i) => new(points[i].X - originX, points[i].Y - originY);

            var shaftFigure = new System.Windows.Media.PathFigure(
                Local(0),
                new System.Windows.Media.PathSegment[]
                {
                    new System.Windows.Media.LineSegment(Local(1), true),
                    new System.Windows.Media.LineSegment(Local(2), true),
                    new System.Windows.Media.LineSegment(Local(3), true),
                },
                true);

            var headFigure = new System.Windows.Media.PathFigure(
                Local(ArrowGeometry.TipIndex),
                new System.Windows.Media.PathSegment[]
                {
                    new System.Windows.Media.LineSegment(Local(5), true),
                    new System.Windows.Media.LineSegment(Local(6), true),
                },
                true);

            path.Data = new System.Windows.Media.PathGeometry(new[] { shaftFigure, headFigure });
            path.Width = width;
            path.Height = height;
            return (width, height, new Point(originX, originY));
        }

        var (initialWidth, initialHeight, initialPosition) = Rebuild();

        root = (Grid)AddAnnotation(
            path, initialWidth, initialHeight, initialPosition,
            onResizeDrag: (dx, dy) =>
            {
                currentEnd = new Point(currentEnd.X + dx, currentEnd.Y + dy);
                var (_, _, pos) = Rebuild();
                Canvas.SetLeft(root!, pos.X);
                Canvas.SetTop(root!, pos.Y);
            },
            captureResizeSnapshot: () => currentEnd,
            restoreResizeSnapshot: snapshot =>
            {
                currentEnd = (Point)snapshot!;
                var (_, _, pos) = Rebuild();
                Canvas.SetLeft(root!, pos.X);
                Canvas.SetTop(root!, pos.Y);
            });

        _arrowThicknessSetters[root] = t =>
        {
            currentThickness = t;
            var (_, _, pos) = Rebuild();
            Canvas.SetLeft(root!, pos.X);
            Canvas.SetTop(root!, pos.Y);
        };

        _annotationPayloads[root] = new ArrowPayload(start, end, color, thickness);
        return root;
    }

    /// <summary>
    /// Unlike Arrow, a freehand stroke's <c>Path.Data</c> never depends on thickness —
    /// it's baked once from the traced points and just gets a plain
    /// Stroke/StrokeThickness applied afterward. So it's wrapped in a
    /// <c>Viewbox{Stretch=Fill}</c> like Text/Stamp: the resize handle proportionally
    /// scales the whole traced shape, and no custom resize/thickness closures are
    /// needed at all.
    /// </summary>
    private FrameworkElement AddFreehandAnnotation(IReadOnlyList<Point> points, System.Drawing.Color color, double thickness, StrokeStyle style)
    {
        var geometryPoints = points.Select(p => new GeometryPoint(p.X, p.Y)).ToArray();
        var (minX, minY, maxX, maxY) = FreehandGeometry.BoundingBox(geometryPoints);
        var origin = new Point(minX, minY);
        double width = Math.Max(maxX - minX, 1);
        double height = Math.Max(maxY - minY, 1);
        var localPoints = geometryPoints.Select(p => new GeometryPoint(p.X - minX, p.Y - minY)).ToArray();

        var path = new System.Windows.Shapes.Path
        {
            Stroke = ColorBrush(color),
            StrokeThickness = thickness,
            Fill = System.Windows.Media.Brushes.Transparent,
            StrokeStartLineCap = System.Windows.Media.PenLineCap.Round,
            StrokeEndLineCap = System.Windows.Media.PenLineCap.Round,
            StrokeLineJoin = System.Windows.Media.PenLineJoin.Round,
            Stretch = System.Windows.Media.Stretch.None,
            Data = BuildFreehandGeometry(localPoints),
        };
        ApplyStrokeStyle(path, style);

        var viewbox = new Viewbox { Child = path, Stretch = System.Windows.Media.Stretch.Fill };
        var root = AddAnnotation(viewbox, width, height, origin);
        _annotationPayloads[root] = new FreehandPayload(points, color, thickness, style);
        return root;
    }

    private FrameworkElement? AddMosaicAnnotation(Rect rect)
    {
        var bounds = new System.Drawing.Rectangle(0, 0, _bitmap.Width, _bitmap.Height);
        var area = System.Drawing.Rectangle.Intersect(
            new System.Drawing.Rectangle((int)rect.X, (int)rect.Y, (int)rect.Width, (int)rect.Height),
            bounds);
        if (area.Width <= 0 || area.Height <= 0)
        {
            return null;
        }

        var cropped = new CroppedBitmap(_baseImageSource, new Int32Rect(area.X, area.Y, area.Width, area.Height));
        var pixelated = new TransformedBitmap(cropped, new System.Windows.Media.ScaleTransform(1.0 / MosaicBlockSize, 1.0 / MosaicBlockSize));

        var visual = new Image { Source = pixelated, Stretch = System.Windows.Media.Stretch.Fill };
        System.Windows.Media.RenderOptions.SetBitmapScalingMode(visual, System.Windows.Media.BitmapScalingMode.NearestNeighbor);

        var root = AddAnnotation(visual, area.Width, area.Height, new Point(area.X, area.Y));
        _annotationPayloads[root] = new MosaicPayload(new Rect(area.X, area.Y, area.Width, area.Height));
        return root;
    }

    private FrameworkElement AddTextAnnotation(string text, Point position, System.Drawing.Color color)
    {
        var textBlock = new TextBlock
        {
            Text = text,
            FontWeight = FontWeights.Bold,
            FontSize = TextFontSize,
            Foreground = ColorBrush(color),
        };
        textBlock.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var naturalSize = textBlock.DesiredSize;

        var viewbox = new Viewbox { Child = textBlock, Stretch = System.Windows.Media.Stretch.Fill };
        var root = AddAnnotation(viewbox, Math.Max(naturalSize.Width, 1), Math.Max(naturalSize.Height, 1), position);
        _annotationPayloads[root] = new TextPayload(text, position, color);
        return root;
    }

    /// <summary>
    /// <paramref name="position"/> is the click point the stamp is centered on (unlike
    /// Text/Rectangle/etc., which treat their position as a top-left corner) — wrapped
    /// in a Viewbox like Text so the number label scales along with a resize.
    /// </summary>
    private FrameworkElement AddStampAnnotation(int number, Point position, System.Drawing.Color color)
    {
        var circle = new System.Windows.Shapes.Ellipse { Fill = ColorBrush(color) };
        var label = new TextBlock
        {
            Text = number.ToString(CultureInfo.InvariantCulture),
            FontFamily = StampFontFamily,
            FontWeight = FontWeights.Normal,
            FontSize = StampFontSize,
            Foreground = System.Windows.Media.Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var content = new Grid();
        content.Children.Add(circle);
        content.Children.Add(label);

        var viewbox = new Viewbox { Child = content, Stretch = System.Windows.Media.Stretch.Fill };
        var topLeft = new Point(position.X - (StampDiameter / 2), position.Y - (StampDiameter / 2));
        var root = AddAnnotation(viewbox, StampDiameter, StampDiameter, topLeft);
        _annotationPayloads[root] = new StampPayload(number, position, color);
        return root;
    }

    /// <summary>
    /// Wraps an annotation visual so it can be dragged anywhere after the fact (an
    /// invisible layer covering its bounds) and resized via a small handle at its
    /// bottom-right corner. <paramref name="visual"/> is never baked into the
    /// captured bitmap — it stays a live overlay and is only flattened in when
    /// rendering the clipboard/save composite.
    ///
    /// If this annotation is part of the current multi-selection when a drag on its
    /// move-area starts, every other selected annotation moves along with it.
    ///
    /// By default resizing adjusts <paramref name="visual"/>'s Width/Height directly,
    /// and undo/redo snapshot that same Size. Pass <paramref name="onResizeDrag"/>
    /// (plus <paramref name="captureResizeSnapshot"/>/<paramref name="restoreResizeSnapshot"/>)
    /// to override that — used by arrows, whose shaft/head thickness must not scale
    /// with the bounding box; there the snapshot is the arrow's end point instead of a Size.
    /// <paramref name="captureResizeSnapshot"/> is called once when a resize drag starts
    /// and once when it ends, so <paramref name="restoreResizeSnapshot"/> can put either
    /// endpoint back — the same pair of snapshots backs both undo and redo.
    /// </summary>
    private FrameworkElement AddAnnotation(
        FrameworkElement visual, double width, double height, Point position,
        Action<double, double>? onResizeDrag = null,
        Func<object>? captureResizeSnapshot = null,
        Action<object>? restoreResizeSnapshot = null)
    {
        Func<object> captureSnapshot = captureResizeSnapshot ?? (() => new Size(visual.Width, visual.Height));
        Action<object> restoreSnapshot = restoreResizeSnapshot ?? (snapshot =>
        {
            var size = (Size)snapshot;
            visual.Width = size.Width;
            visual.Height = size.Height;
        });

        visual.Width = width;
        visual.Height = height;

        var moveArea = new Border
        {
            Background = System.Windows.Media.Brushes.Transparent,
            Cursor = System.Windows.Input.Cursors.SizeAll,
        };

        var resizeHandle = new Border
        {
            Width = ResizeHandleSize,
            Height = ResizeHandleSize,
            Background = System.Windows.Media.Brushes.DeepSkyBlue,
            BorderBrush = System.Windows.Media.Brushes.White,
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Cursor = System.Windows.Input.Cursors.SizeNWSE,
        };

        // A single fixed stroke color can end up low-contrast against an annotation
        // of a similar color (e.g. blue against green was hard to spot), so the
        // selection indicator is "marching ants": two dashed rectangles, black and
        // white, with offset dash phases so they interleave — visible against any
        // background color.
        var selectionOutlineBack = new System.Windows.Shapes.Rectangle
        {
            Stroke = System.Windows.Media.Brushes.Black,
            StrokeThickness = 2,
            StrokeDashArray = new System.Windows.Media.DoubleCollection { 4, 4 },
            Fill = System.Windows.Media.Brushes.Transparent,
            IsHitTestVisible = false,
        };
        var selectionOutlineFront = new System.Windows.Shapes.Rectangle
        {
            Stroke = System.Windows.Media.Brushes.White,
            StrokeThickness = 2,
            StrokeDashArray = new System.Windows.Media.DoubleCollection { 4, 4 },
            StrokeDashOffset = 4,
            Fill = System.Windows.Media.Brushes.Transparent,
            IsHitTestVisible = false,
        };
        var selectionOutline = new Grid { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        selectionOutline.Children.Add(selectionOutlineBack);
        selectionOutline.Children.Add(selectionOutlineFront);

        var root = new Grid();
        root.Children.Add(visual);
        root.Children.Add(moveArea);
        root.Children.Add(resizeHandle);
        root.Children.Add(selectionOutline);
        _selectionOutlines[root] = selectionOutline;
        _resizeHandles[root] = resizeHandle;

        Canvas.SetLeft(root, position.X);
        Canvas.SetTop(root, position.Y);
        PreviewCanvas.Children.Add(root);
        PushUndo(
            undo: () =>
            {
                PreviewCanvas.Children.Remove(root);
                _selectedAnnotations.Remove(root);
                RefreshClipboard();
            },
            redo: () =>
            {
                PreviewCanvas.Children.Add(root);
                RefreshClipboard();
            });

        Point? moveDragStart = null;
        var moveOriginalPositions = new Dictionary<FrameworkElement, Point>();
        moveArea.MouseLeftButtonDown += (_, e) =>
        {
            if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
            {
                // Shift+click only builds up the selection; it doesn't also start a
                // drag, since that would move the group on the same click used to
                // pick it.
                if (_selectedAnnotations.Contains(root))
                {
                    RemoveFromSelection(root);
                }
                else
                {
                    AddToSelection(root);
                }

                e.Handled = true;
                return;
            }

            if (!_selectedAnnotations.Contains(root))
            {
                SelectOnly(root);
            }

            moveDragStart = e.GetPosition(PreviewCanvas);
            moveOriginalPositions.Clear();
            foreach (var selected in _selectedAnnotations)
            {
                moveOriginalPositions[selected] = new Point(Canvas.GetLeft(selected), Canvas.GetTop(selected));
            }

            moveArea.CaptureMouse();
            e.Handled = true;
        };
        moveArea.MouseMove += (_, e) =>
        {
            if (moveDragStart is not { } start || e.LeftButton != MouseButtonState.Pressed)
            {
                return;
            }

            var current = e.GetPosition(PreviewCanvas);
            double totalDx = current.X - start.X;
            double totalDy = current.Y - start.Y;
            foreach (var (selected, original) in moveOriginalPositions)
            {
                Canvas.SetLeft(selected, original.X + totalDx);
                Canvas.SetTop(selected, original.Y + totalDy);
            }
        };
        moveArea.MouseLeftButtonUp += (_, e) =>
        {
            if (moveDragStart is null)
            {
                return;
            }

            moveDragStart = null;
            moveArea.ReleaseMouseCapture();

            var restorePositions = new Dictionary<FrameworkElement, Point>(moveOriginalPositions);
            var finalPositions = restorePositions.Keys.ToDictionary(
                selected => selected,
                selected => new Point(Canvas.GetLeft(selected), Canvas.GetTop(selected)));
            PushUndo(
                undo: () =>
                {
                    foreach (var (selected, original) in restorePositions)
                    {
                        Canvas.SetLeft(selected, original.X);
                        Canvas.SetTop(selected, original.Y);
                    }

                    RefreshClipboard();
                },
                redo: () =>
                {
                    foreach (var (selected, final) in finalPositions)
                    {
                        Canvas.SetLeft(selected, final.X);
                        Canvas.SetTop(selected, final.Y);
                    }

                    RefreshClipboard();
                });
            RefreshClipboard();
        };

        Point? resizeDragStart = null;
        object? resizeBeforeSnapshot = null;
        resizeHandle.MouseLeftButtonDown += (_, e) =>
        {
            if (!_selectedAnnotations.Contains(root))
            {
                SelectOnly(root);
            }

            resizeDragStart = e.GetPosition(PreviewCanvas);
            resizeBeforeSnapshot = captureSnapshot();
            resizeHandle.CaptureMouse();
            e.Handled = true;
        };
        resizeHandle.MouseMove += (_, e) =>
        {
            if (resizeDragStart is not { } start || e.LeftButton != MouseButtonState.Pressed)
            {
                return;
            }

            var current = e.GetPosition(PreviewCanvas);
            double dx = current.X - start.X;
            double dy = current.Y - start.Y;

            if (onResizeDrag is not null)
            {
                onResizeDrag(dx, dy);
            }
            else
            {
                visual.Width = Math.Max(8, visual.Width + dx);
                visual.Height = Math.Max(8, visual.Height + dy);
            }

            resizeDragStart = current;
        };
        resizeHandle.MouseLeftButtonUp += (_, e) =>
        {
            if (resizeDragStart is null)
            {
                return;
            }

            var before = resizeBeforeSnapshot!;
            var after = captureSnapshot();
            PushUndo(
                undo: () =>
                {
                    restoreSnapshot(before);
                    RefreshClipboard();
                },
                redo: () =>
                {
                    restoreSnapshot(after);
                    RefreshClipboard();
                });

            resizeDragStart = null;
            resizeHandle.ReleaseMouseCapture();
            RefreshClipboard();
        };

        return root;
    }

    private static Rect NormalizedRect(Point a, Point b)
    {
        double x = Math.Min(a.X, b.X);
        double y = Math.Min(a.Y, b.Y);
        double w = Math.Abs(a.X - b.X);
        double h = Math.Abs(a.Y - b.Y);
        return new Rect(x, y, w, h);
    }
}
