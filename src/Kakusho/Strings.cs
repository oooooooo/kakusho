using System.Globalization;
using System.Reflection;

namespace Kakusho;

/// <summary>
/// Every user-visible string, in English and Japanese. Japanese is used when the
/// Windows display language is Japanese, English otherwise.
///
/// A plain class rather than .resx resources: the SDK's command-line build
/// doesn't generate the strongly typed resource class (only Visual Studio's
/// designer does), and with two languages and a few dozen strings, keeping each
/// pair side by side is easier to review than two parallel XML files. XAML binds
/// to these with <c>{x:Static local:Strings.Name}</c>.
/// </summary>
public static class Strings
{
    /// <summary>
    /// Read once at startup from the Windows display language. Settable so tests
    /// can check both languages without changing the machine's culture.
    /// </summary>
    public static bool UseJapanese { get; set; } = DetectJapanese();

    /// <summary>
    /// <c>KAKUSHO_UI_LANGUAGE=en</c> or <c>ja</c> overrides the display language, so
    /// a developer can check the other language's layout without switching Windows
    /// itself to it.
    /// </summary>
    private static bool DetectJapanese() =>
        System.Environment.GetEnvironmentVariable("KAKUSHO_UI_LANGUAGE")?.ToLowerInvariant() switch
        {
            "en" => false,
            "ja" => true,
            _ => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ja",
        };

    // Builds from a git checkout append "+<commit hash>", which users don't need.
    private static readonly string Version = typeof(Strings).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    private static string T(string english, string japanese) => UseJapanese ? japanese : english;

    // App-level notifications
    public static string AlreadyRunning => T(
        "Kakusho is already running. Use its icon in the notification area.",
        "Kakusho はすでに起動しています。タスクトレイのアイコンから操作してください。");

    public static string HotkeyConflictAtStartup => T(
        "Some shortcuts couldn't be registered because other apps already use them. You can change them from Settings in the tray menu.",
        "一部のショートカットキーが他のアプリと競合したため登録できませんでした。トレイメニューの「設定」から変更できます。");

    public static string UnhandledError(string message) => T(
        $"An error occurred, but Kakusho is still running: {message}",
        $"エラーが発生しましたが、アプリは動作を続けます: {message}");

    // Capture actions (tray menu items and settings labels)
    public static string CaptureNow => T("Capture now", "今すぐキャプチャ");

    public static string CaptureDelayed => T("Capture in 5 seconds", "5秒後にキャプチャ");

    public static string SettingsMenuItem => T("Settings...", "設定...");

    public static string Exit => T("Exit", "終了");

    // Settings window
    public static string SettingsTitle => T($"Kakusho {Version} - Settings", $"Kakusho {Version} - 設定");

    public static string ShortcutsHeading => T("Shortcuts", "ショートカットキー");

    public static string ShortcutsHint => T(
        "Click a box, then press the key combination to assign (it must include Ctrl, Alt, or Win).",
        "ボックスをクリックしてから、割り当てたいキーの組み合わせを押してください(Ctrl・Alt・Win のいずれかを含める必要があります)。");

    public static string SaveFolderHeading => T("Save folder", "保存先フォルダ");

    public static string Browse => T("Browse...", "参照...");

    public static string SaveFolderHint => T(
        "Captures are saved to this folder automatically on every edit. This file is also what gets pasted when an app accepts a file from the clipboard.",
        "キャプチャした画像は編集のたびにこのフォルダへ自動保存され、クリップボードへのファイル貼り付け(パス貼り付け)にも使われます。");

    public static string Ok => "OK";

    public static string Cancel => T("Cancel", "キャンセル");

    public static string PressKeys => T("Press a key combination...", "キーを押してください...");

    public static string ModifierRequired => T(
        "Include Ctrl, Alt, or Win. Shift alone isn't enough, since it would take over ordinary typing.",
        "Ctrl・Alt・Win のいずれかを含めてください。Shift だけでは、通常の文字入力を奪ってしまうため使えません");

    public static string KeyUsedBy(string actionName) => T(
        $"That combination is already used by \"{actionName}\".",
        $"そのキーは「{actionName}」で使用中です");

    public static string KeyUsedByOtherApp => T(
        "That combination is used by another app.",
        "そのキーは他のアプリで使用されているため使えません");

    public static string SameKeyForBoth => T(
        $"\"{CaptureNow}\" and \"{CaptureDelayed}\" can't use the same combination.",
        $"「{CaptureNow}」と「{CaptureDelayed}」に同じキーは割り当てられません");

    public static string KeyTakenOnApply(string actionName) => T(
        $"The combination for \"{actionName}\" is used by another app and couldn't be registered.",
        $"「{actionName}」のキーは他のアプリで使用されているため登録できませんでした");

    public static string SettingsSaveFailed(string message) => T(
        $"The settings are in effect, but couldn't be saved to the settings file: {message}",
        $"設定は反映されましたが、設定ファイルに保存できませんでした: {message}");

    // Editor menu (underscore marks the access key)
    public static string FileMenu => T("_File", "ファイル(_F)");

    public static string SaveMenuItem => T("_Save", "上書き保存(_S)");

    public static string SaveAsMenuItem => T("Save _As...", "名前を付けて保存...(_A)");

    public static string OpenMenuItem => T("_Open...", "読み込み...(_O)");

    public static string CloseMenuItem => T("_Close", "終了(_X)");

    public static string EditMenu => T("_Edit", "編集(_E)");

    public static string UndoMenuItem => T("_Undo", "元に戻す(_U)");

    public static string RedoMenuItem => T("_Redo", "やり直し(_R)");

    public static string CutMenuItem => T("Cu_t", "切り取り(_T)");

    public static string CopyMenuItem => T("_Copy", "コピー(_C)");

    public static string PasteMenuItem => T("_Paste", "貼り付け(_P)");

    public static string DeleteMenuItem => T("_Delete", "削除(_D)");

    // Editor toolbar tooltips
    public static string SelectTool => T("Select", "範囲選択");

    public static string RectangleTool => T("Rectangle", "四角");

    public static string EllipseTool => T("Ellipse", "楕円");

    public static string ArrowTool => T("Arrow", "矢印");

    public static string FreehandTool => T("Freehand", "フリーハンド");

    public static string TextTool => T("Text", "文字");

    /// <summary>The text tool's icon: a Latin letter plus one from the UI language.</summary>
    public static string TextToolGlyph => T("Aa", "Aあ");

    public static string StampTool => T("Numbered stamp", "番号スタンプ");

    public static string MosaicTool => T("Mosaic", "モザイク");

    public static string MoreColors => T("More colors", "その他の色");

    public static string Thin => T("Thin", "細");

    public static string Medium => T("Medium", "中");

    public static string Thick => T("Thick", "太");

    public static string Solid => T("Solid", "実線");

    public static string Dotted => T("Dotted", "点線");

    public static string Dashed => T("Dashed", "破線");

    public static string SaveTooltip => T("Save (Ctrl+S)", "保存 (Ctrl+S)");

    public static string SettingsTooltip => T("Settings", "設定");

    // Copying
    public static string CopyFailed => T(
        "Another app is using the clipboard, so the latest image wasn't copied.",
        "ほかのアプリがクリップボードを使っているため、最新の画像をコピーできませんでした。");

    public static string CopyAgain => T("Copy image", "画像をコピー");

    // Saving
    public static string AutoSaveFailed(string path, string reason) => T(
        $"Couldn't save to {path}: {reason} The file doesn't have the latest image. Change the save folder in Settings, or use Save As.",
        $"{path} に保存できませんでした: {reason} ファイルは最新の画像に更新されていません。設定で保存先を変えるか、「名前を付けて保存」を使ってください。");

    public static string SaveAsFailed(string path, string reason) => T(
        $"Couldn't save to {path}: {reason}",
        $"{path} に保存できませんでした: {reason}");

    // File dialogs
    public static string PngFilter => T("PNG image (*.png)|*.png", "PNG 画像 (*.png)|*.png");

    public static string ImageFilter => T(
        "Image files (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp",
        "画像ファイル (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp");
}
