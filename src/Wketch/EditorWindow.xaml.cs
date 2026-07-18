using System;
using System.Collections.Generic;
using System.IO;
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

namespace Wketch;

public partial class EditorWindow : Window
{
    private enum Tool
    {
        Rectangle,
        Arrow,
        Text,
        Mosaic,
    }

    private const int AnnotationThickness = 8;
    private const int ArrowThickness = AnnotationThickness;
    private const double ArrowHeadLength = ArrowThickness * 2 * 1.2;
    private const double ArrowHeadWidth = ArrowThickness * 3 * 1.2;
    private const int MosaicBlockSize = 12;
    private const double TextFontSize = 24;
    private const double ResizeHandleSize = 14;

    private readonly System.Drawing.Bitmap _bitmap;
    private readonly string _fileNamePrefix;
    private readonly BitmapSource _baseImageSource;
    private ToggleButton[] _toolButtons = Array.Empty<ToggleButton>();
    private Button[] _colorSwatches = Array.Empty<Button>();
    private Tool _activeTool = Tool.Rectangle;
    private System.Drawing.Color _currentColor = System.Drawing.Color.FromArgb(255, 253, 6, 93);

    private Point _dragStart;
    private bool _isDragging;
    private TextBox? _activeTextBox;
    private Point _textInputPosition;

    private FrameworkElement? _selectedAnnotation;
    private readonly Dictionary<FrameworkElement, System.Windows.Shapes.Rectangle> _selectionOutlines = new();
    private readonly Stack<Action> _undoStack = new();

    public EditorWindow(System.Drawing.Bitmap bitmap, string fileNamePrefix)
    {
        InitializeComponent();
        _bitmap = bitmap;
        _fileNamePrefix = fileNamePrefix;
        _baseImageSource = ImageUtils.ToBitmapSource(_bitmap);

        MaxWidth = SystemParameters.WorkArea.Width * 0.95;
        MaxHeight = SystemParameters.WorkArea.Height * 0.95;

        _toolButtons = new[] { RectangleToolButton, ArrowToolButton, TextToolButton, MosaicToolButton };
        _colorSwatches = new[]
        {
            ColorPink, ColorRed, ColorOrange, ColorYellow, ColorGreen, ColorBlue, ColorBlack, ColorWhite, ColorMoreButton,
        };

        RectangleToolButton.IsChecked = true;
        SelectSwatch(ColorPink);
        UpdatePreviewColor();

        CapturedImage.Source = _baseImageSource;
        CapturedImage.Width = _bitmap.Width;
        CapturedImage.Height = _bitmap.Height;
        PreviewCanvas.Width = _bitmap.Width;
        PreviewCanvas.Height = _bitmap.Height;

        // ActualWidth/Height (needed to render the clipboard/save composite) aren't
        // valid until the window has gone through a layout pass.
        Loaded += (_, _) => RefreshClipboard();
        Closed += (_, _) => _bitmap.Dispose();
    }

    /// <summary>
    /// Renders the captured image together with any live annotation overlays (text,
    /// rectangles, arrows, mosaic tiles) exactly as shown on screen, for clipboard/save.
    /// </summary>
    private BitmapSource RenderComposite()
    {
        int width = (int)Math.Ceiling(ImageContainer.ActualWidth);
        int height = (int)Math.Ceiling(ImageContainer.ActualHeight);
        var rtb = new RenderTargetBitmap(Math.Max(1, width), Math.Max(1, height), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        rtb.Render(ImageContainer);
        rtb.Freeze();
        return rtb;
    }

    private void RefreshClipboard() => ImageUtils.SetClipboard(RenderComposite());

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

        if (ReferenceEquals(sender, RectangleToolButton))
        {
            _activeTool = Tool.Rectangle;
        }
        else if (ReferenceEquals(sender, ArrowToolButton))
        {
            _activeTool = Tool.Arrow;
        }
        else if (ReferenceEquals(sender, TextToolButton))
        {
            _activeTool = Tool.Text;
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
        UpdatePreviewColor();
    }

    private void OnMoreColorClick(object sender, RoutedEventArgs e)
    {
        using var dialog = new ColorDialog { Color = _currentColor, FullOpen = true };
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            _currentColor = dialog.Color;
            SelectSwatch(ColorMoreButton);
            UpdatePreviewColor();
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

    private void UpdatePreviewColor()
    {
        var brush = ColorBrush(_currentColor);
        PreviewRect.Stroke = brush;
        PreviewRect.StrokeThickness = AnnotationThickness;
        PreviewLine.Stroke = brush;
        PreviewLine.StrokeThickness = ArrowThickness;
    }

    private static System.Windows.Media.SolidColorBrush ColorBrush(System.Drawing.Color color) =>
        new(System.Windows.Media.Color.FromArgb(color.A, color.R, color.G, color.B));

    private void OnSaveClick(object sender, RoutedEventArgs e) => SaveToFile();

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        if (ctrl && (e.Key == Key.S || e.Key == Key.E))
        {
            SaveToFile();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.Z && _activeTextBox is null)
        {
            Undo();
            e.Handled = true;
        }
        else if (e.Key == Key.Delete && _activeTextBox is null && _selectedAnnotation is not null)
        {
            DeleteAnnotation(_selectedAnnotation);
            e.Handled = true;
        }
    }

    private void PushUndo(Action undo) => _undoStack.Push(undo);

    private void Undo()
    {
        if (_undoStack.Count == 0)
        {
            return;
        }

        _undoStack.Pop().Invoke();
    }

    private void SelectAnnotation(FrameworkElement? root)
    {
        if (_selectedAnnotation is not null && _selectionOutlines.TryGetValue(_selectedAnnotation, out var previousOutline))
        {
            previousOutline.Visibility = Visibility.Collapsed;
        }

        _selectedAnnotation = root;

        if (root is not null && _selectionOutlines.TryGetValue(root, out var outline))
        {
            outline.Visibility = Visibility.Visible;
        }
    }

    private void DeleteAnnotation(FrameworkElement root)
    {
        int index = PreviewCanvas.Children.IndexOf(root);
        if (index < 0)
        {
            return;
        }

        PreviewCanvas.Children.RemoveAt(index);
        if (ReferenceEquals(_selectedAnnotation, root))
        {
            _selectedAnnotation = null;
        }

        PushUndo(() =>
        {
            PreviewCanvas.Children.Insert(index, root);
            RefreshClipboard();
        });

        RefreshClipboard();
    }

    private void SaveToFile()
    {
        var dialog = new SaveFileDialog
        {
            Filter = "PNG 画像 (*.png)|*.png",
            FileName = $"{_fileNamePrefix}_{DateTime.Now:yyyyMMdd_HHmmss}.png",
        };

        if (dialog.ShowDialog() == true)
        {
            File.WriteAllBytes(dialog.FileName, ImageUtils.EncodeAsPng(RenderComposite()));
        }
    }

    private void OnCanvasMouseDown(object sender, MouseButtonEventArgs e)
    {
        // Only reached when the click lands on empty canvas: existing annotations
        // mark their own MouseLeftButtonDown as handled, so this never fires for them.
        SelectAnnotation(null);

        var position = e.GetPosition(PreviewCanvas);

        if (_activeTool == Tool.Text)
        {
            BeginTextInput(position);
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

        if (_activeTool == Tool.Arrow)
        {
            PreviewLine.X2 = current.X;
            PreviewLine.Y2 = current.Y;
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
        PreviewRect.Visibility = Visibility.Collapsed;
        PreviewLine.Visibility = Visibility.Collapsed;

        var current = e.GetPosition(PreviewCanvas);

        if (_activeTool == Tool.Arrow)
        {
            if ((current - _dragStart).Length < 4)
            {
                return;
            }

            AddArrowAnnotation(_dragStart, current, _currentColor);
        }
        else
        {
            var rect = NormalizedRect(_dragStart, current);
            if (rect.Width < 2 || rect.Height < 2)
            {
                return;
            }

            if (_activeTool == Tool.Rectangle)
            {
                AddRectangleAnnotation(rect, _currentColor);
            }
            else
            {
                AddMosaicAnnotation(rect);
            }
        }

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

    private void AddRectangleAnnotation(Rect rect, System.Drawing.Color color)
    {
        var visual = new System.Windows.Shapes.Rectangle
        {
            Stroke = ColorBrush(color),
            StrokeThickness = AnnotationThickness,
            Fill = System.Windows.Media.Brushes.Transparent,
        };
        AddAnnotation(visual, rect.Width, rect.Height, new Point(rect.X, rect.Y));
    }

    private void AddArrowAnnotation(Point start, Point end, System.Drawing.Color color)
    {
        // Computed from the exact tight bounding box of the arrow's own points (not a
        // heuristic padding guess), so Path.Stretch=Fill below is a no-op 1:1 mapping
        // at creation time — any mismatch there is what previously let Stretch=Fill
        // silently distort the shape and made the arrow look longer than dragged.
        var points = Wketch.ArrowGeometry.Compute(
            start.X, start.Y, end.X, end.Y, ArrowThickness, ArrowHeadLength, ArrowHeadWidth);
        var (minX, minY, maxX, maxY) = Wketch.ArrowGeometry.BoundingBox(points);

        Point Local(int i) => new(points[i].X - minX, points[i].Y - minY);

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

        var geometry = new System.Windows.Media.PathGeometry(new[] { shaftFigure, headFigure });
        var visual = new System.Windows.Shapes.Path
        {
            Data = geometry,
            Fill = ColorBrush(color),
            Stretch = System.Windows.Media.Stretch.Fill,
        };

        AddAnnotation(visual, maxX - minX, maxY - minY, new Point(minX, minY));
    }

    private void AddMosaicAnnotation(Rect rect)
    {
        var bounds = new System.Drawing.Rectangle(0, 0, _bitmap.Width, _bitmap.Height);
        var area = System.Drawing.Rectangle.Intersect(
            new System.Drawing.Rectangle((int)rect.X, (int)rect.Y, (int)rect.Width, (int)rect.Height),
            bounds);
        if (area.Width <= 0 || area.Height <= 0)
        {
            return;
        }

        var cropped = new CroppedBitmap(_baseImageSource, new Int32Rect(area.X, area.Y, area.Width, area.Height));
        var pixelated = new TransformedBitmap(cropped, new System.Windows.Media.ScaleTransform(1.0 / MosaicBlockSize, 1.0 / MosaicBlockSize));

        var visual = new Image { Source = pixelated, Stretch = System.Windows.Media.Stretch.Fill };
        System.Windows.Media.RenderOptions.SetBitmapScalingMode(visual, System.Windows.Media.BitmapScalingMode.NearestNeighbor);

        AddAnnotation(visual, area.Width, area.Height, new Point(area.X, area.Y));
    }

    private void AddTextAnnotation(string text, Point position, System.Drawing.Color color)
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
        AddAnnotation(viewbox, Math.Max(naturalSize.Width, 1), Math.Max(naturalSize.Height, 1), position);
    }

    /// <summary>
    /// Wraps an annotation visual so it can be dragged anywhere after the fact (an
    /// invisible layer covering its bounds) and resized via a small handle at its
    /// bottom-right corner. <paramref name="visual"/> is never baked into the
    /// captured bitmap — it stays a live overlay and is only flattened in when
    /// rendering the clipboard/save composite.
    /// </summary>
    private void AddAnnotation(FrameworkElement visual, double width, double height, Point position)
    {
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

        var selectionOutline = new System.Windows.Shapes.Rectangle
        {
            Stroke = System.Windows.Media.Brushes.DeepSkyBlue,
            StrokeThickness = 2,
            StrokeDashArray = new System.Windows.Media.DoubleCollection { 4, 2 },
            Fill = System.Windows.Media.Brushes.Transparent,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };

        var root = new Grid();
        root.Children.Add(visual);
        root.Children.Add(moveArea);
        root.Children.Add(resizeHandle);
        root.Children.Add(selectionOutline);
        _selectionOutlines[root] = selectionOutline;

        Canvas.SetLeft(root, position.X);
        Canvas.SetTop(root, position.Y);
        PreviewCanvas.Children.Add(root);
        PushUndo(() =>
        {
            PreviewCanvas.Children.Remove(root);
            if (ReferenceEquals(_selectedAnnotation, root))
            {
                _selectedAnnotation = null;
            }

            RefreshClipboard();
        });

        Point? moveDragStart = null;
        Point moveOriginalPosition = default;
        moveArea.MouseLeftButtonDown += (_, e) =>
        {
            SelectAnnotation(root);
            moveDragStart = e.GetPosition(PreviewCanvas);
            moveOriginalPosition = new Point(Canvas.GetLeft(root), Canvas.GetTop(root));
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
            Canvas.SetLeft(root, Canvas.GetLeft(root) + (current.X - start.X));
            Canvas.SetTop(root, Canvas.GetTop(root) + (current.Y - start.Y));
            moveDragStart = current;
        };
        moveArea.MouseLeftButtonUp += (_, e) =>
        {
            if (moveDragStart is null)
            {
                return;
            }

            moveDragStart = null;
            moveArea.ReleaseMouseCapture();

            var restorePosition = moveOriginalPosition;
            PushUndo(() =>
            {
                Canvas.SetLeft(root, restorePosition.X);
                Canvas.SetTop(root, restorePosition.Y);
                RefreshClipboard();
            });
            RefreshClipboard();
        };

        Point? resizeDragStart = null;
        Size resizeOriginalSize = default;
        resizeHandle.MouseLeftButtonDown += (_, e) =>
        {
            SelectAnnotation(root);
            resizeDragStart = e.GetPosition(PreviewCanvas);
            resizeOriginalSize = new Size(visual.Width, visual.Height);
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
            visual.Width = Math.Max(8, visual.Width + (current.X - start.X));
            visual.Height = Math.Max(8, visual.Height + (current.Y - start.Y));
            resizeDragStart = current;
        };
        resizeHandle.MouseLeftButtonUp += (_, e) =>
        {
            if (resizeDragStart is null)
            {
                return;
            }

            var restoreSize = resizeOriginalSize;
            PushUndo(() =>
            {
                visual.Width = restoreSize.Width;
                visual.Height = restoreSize.Height;
                RefreshClipboard();
            });

            resizeDragStart = null;
            resizeHandle.ReleaseMouseCapture();
            RefreshClipboard();
        };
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
