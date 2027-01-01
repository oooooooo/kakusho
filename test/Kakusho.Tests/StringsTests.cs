using System.Reflection;
using System.Text.RegularExpressions;
using Kakusho;

namespace Kakusho.Tests;

public class StringsTests
{
    private static readonly Regex Japanese = new(@"[\p{IsHiragana}\p{IsKatakana}\p{IsCJKUnifiedIdeographs}]");

    /// <summary>
    /// Every string property, plus every string-returning method called with a
    /// placeholder argument, so a newly added entry is covered without listing it here.
    /// </summary>
    private static IEnumerable<(string Name, string Value)> AllStrings()
    {
        foreach (var member in typeof(Strings).GetMembers(BindingFlags.Public | BindingFlags.Static))
        {
            switch (member)
            {
                case PropertyInfo { PropertyType: var t } property when t == typeof(string):
                    yield return (property.Name, (string)property.GetValue(null)!);
                    break;
                case MethodInfo { ReturnType: var r, IsSpecialName: false } method when r == typeof(string):
                    var args = method.GetParameters().Select(_ => (object)"x").ToArray();
                    yield return (method.Name, (string)method.Invoke(null, args)!);
                    break;
            }
        }
    }

    private static List<(string Name, string Value)> Collect(bool japanese)
    {
        var original = Strings.UseJapanese;
        try
        {
            Strings.UseJapanese = japanese;
            return AllStrings().ToList();
        }
        finally
        {
            Strings.UseJapanese = original;
        }
    }

    [Fact]
    public void EnglishStringsContainNoJapanese()
    {
        var offenders = Collect(japanese: false).Where(s => Japanese.IsMatch(s.Value)).ToList();

        Assert.True(offenders.Count == 0, string.Join(", ", offenders.Select(s => $"{s.Name}=\"{s.Value}\"")));
    }

    [Fact]
    public void NoStringIsEmptyInEitherLanguage()
    {
        var empty = Collect(japanese: false).Concat(Collect(japanese: true))
            .Where(s => string.IsNullOrWhiteSpace(s.Value))
            .Select(s => s.Name)
            .ToList();

        Assert.Empty(empty);
    }

    [Fact]
    public void SettingsTitleShowsTheAppVersion()
    {
        var version = typeof(Strings).Assembly.GetName().Version!.ToString(fieldCount: 3);

        Assert.Equal($"Kakusho {version} - 設定", Collect(japanese: true).Single(s => s.Name == nameof(Strings.SettingsTitle)).Value);
        Assert.Equal($"Kakusho {version} - Settings", Collect(japanese: false).Single(s => s.Name == nameof(Strings.SettingsTitle)).Value);
    }

    [Fact]
    public void JapaneseCaptureLabelsMatchWhatTheReadmeDescribes()
    {
        var japanese = Collect(japanese: true).ToDictionary(s => s.Name, s => s.Value);

        Assert.Equal("今すぐキャプチャ", japanese[nameof(Strings.CaptureNow)]);
        Assert.Equal("5秒後にキャプチャ", japanese[nameof(Strings.CaptureDelayed)]);
    }
}
