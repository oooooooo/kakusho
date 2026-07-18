using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Point = System.Windows.Point;
using Rect = System.Windows.Rect;
using Rectangle = System.Drawing.Rectangle;
using Keyboard = System.Windows.Input.Keyboard;
using ModifierKeys = System.Windows.Input.ModifierKeys;
using Key = System.Windows.Input.Key;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using MouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;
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
    private const int ArrowThickness = AnnotationThickness * 2;
    private const float ArrowHeadSize = 12f;
    private const int MosaicBlockSize = 12;
    private const double TextFontSize = 24;

    private readonly System.Drawing.Bitmap _bitmap;
    private readonly string _fileNamePrefix;
    private ToggleButton[] _toolButtons = Array.Empty<ToggleButton>();
    private Button[] _colorSwatches = Array.Empty<Button>();
    private Tool _activeTool = Tool.Rectangle;
    private System.Drawing.Color _currentColor = System.Drawing.Color.FromArgb(255, 253, 6, 93);

    private Point _dragStart;
    private bool _isDragging;
    private TextBox? _activeTextBox;
    private Point _textInputPosition;

    public EditorWindow(System.Drawing.Bitmap bitmap, string fileNamePrefix)
    {
        InitializeComponent();
        _bitmap = bitmap;
        _fileNamePrefix = fileNamePrefix;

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

        RefreshImage();

        // ActualWidth/Height (needed to render the clipboard/save composite) aren't
        // valid until the window has gone through a layout pass.
        Loaded += (_, _) => RefreshClipboard();
        Closed += (_, _) => _bitmap.Dispose();
    }

    private void RefreshImage()
    {
        CapturedImage.Source = ImageUtils.ToBitmapSource(_bitmap);
        CapturedImage.Width = _bitmap.Width;
        CapturedImage.Height = _bitmap.Height;
        PreviewCanvas.Width = _bitmap.Width;
        PreviewCanvas.Height = _bitmap.Height;
    }

    /// <summary>
    /// Renders the captured image together with any live annotation overlays (e.g.
    /// movable/resizable text) exactly as shown on screen, for clipboard/save.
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
        var brush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(
            _currentColor.A, _currentColor.R, _currentColor.G, _currentColor.B));
        PreviewRect.Stroke = brush;
        PreviewRect.StrokeThickness = AnnotationThickness;
        PreviewLine.Stroke = brush;
        PreviewLine.StrokeThickness = ArrowThickness;
    }

    private void OnSaveClick(object sender, RoutedEventArgs e) => SaveToFile();

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        if (ctrl && (e.Key == Key.S || e.Key == Key.E))
        {
            SaveToFile();
            e.Handled = true;
        }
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
            double dx = current.X - _dragStart.X;
            double dy = current.Y - _dragStart.Y;
            if (Math.Sqrt(dx * dx + dy * dy) < 4)
            {
                return;
            }

            ImageUtils.DrawArrow(
                _bitmap,
                new System.Drawing.PointF((float)_dragStart.X, (float)_dragStart.Y),
                new System.Drawing.PointF((float)current.X, (float)current.Y),
                _currentColor,
                ArrowThickness,
                ArrowHeadSize);
        }
        else
        {
            var rect = NormalizedRect(_dragStart, current);
            if (rect.Width < 2 || rect.Height < 2)
            {
                return;
            }

            var area = new Rectangle((int)rect.X, (int)rect.Y, (int)rect.Width, (int)rect.Height);
            if (_activeTool == Tool.Rectangle)
            {
                ImageUtils.DrawRectangle(_bitmap, area, _currentColor, AnnotationThickness);
            }
            else
            {
                ImageUtils.ApplyMosaic(_bitmap, area, MosaicBlockSize);
            }
        }

        RefreshImage();
        RefreshClipboard();
    }

    private void BeginTextInput(Point position)
    {
        if (_activeTextBox is not null)
        {
            return;
        }

        var brush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(
            _currentColor.A, _currentColor.R, _currentColor.G, _currentColor.B));

        var textBox = new TextBox
        {
            MinWidth = 80,
            FontSize = TextFontSize,
            FontWeight = FontWeights.Bold,
            Foreground = brush,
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

    /// <summary>
    /// A committed text annotation stays live (not baked into the bitmap) so it can
    /// be dragged (via the transparent Thumb covering it) or resized (via the small
    /// corner Thumb, which scales it through a LayoutTransform) at any time after.
    /// </summary>
    private void AddTextAnnotation(string text, Point position, System.Drawing.Color color)
    {
        var brush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(
            color.A, color.R, color.G, color.B));

        var textBlock = new TextBlock
        {
            Text = text,
            FontWeight = FontWeights.Bold,
            FontSize = TextFontSize,
            Foreground = brush,
            IsHitTestVisible = false,
        };

        var scaleTransform = new System.Windows.Media.ScaleTransform(1.0, 1.0);
        textBlock.LayoutTransform = scaleTransform;

        var moveThumb = new Thumb
        {
            Background = System.Windows.Media.Brushes.Transparent,
            Cursor = System.Windows.Input.Cursors.SizeAll,
        };

        var resizeThumb = new Thumb
        {
            Width = 12,
            Height = 12,
            Background = System.Windows.Media.Brushes.DeepSkyBlue,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Cursor = System.Windows.Input.Cursors.SizeNWSE,
        };

        var root = new Grid();
        root.Children.Add(moveThumb);
        root.Children.Add(textBlock);
        root.Children.Add(resizeThumb);

        Canvas.SetLeft(root, position.X);
        Canvas.SetTop(root, position.Y);
        PreviewCanvas.Children.Add(root);

        moveThumb.DragDelta += (_, args) =>
        {
            Canvas.SetLeft(root, Canvas.GetLeft(root) + args.HorizontalChange);
            Canvas.SetTop(root, Canvas.GetTop(root) + args.VerticalChange);
        };
        moveThumb.DragCompleted += (_, _) => RefreshClipboard();

        resizeThumb.DragDelta += (_, args) =>
        {
            double factor = 1.0 + ((args.HorizontalChange + args.VerticalChange) / 2.0 / 100.0);
            double newScale = Math.Clamp(scaleTransform.ScaleX * factor, 0.3, 8.0);
            scaleTransform.ScaleX = newScale;
            scaleTransform.ScaleY = newScale;
        };
        resizeThumb.DragCompleted += (_, _) => RefreshClipboard();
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
