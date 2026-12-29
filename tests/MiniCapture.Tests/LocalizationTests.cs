using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using MiniCapture;
using MiniCapture.Resources;
using static TestSupport;

internal static class LocalizationTests
{
    // The product name is the same in every language; everything else people see or hear has to come from the string tables.
    private static readonly string[] ProductNames = ["minicapture", "minicapture Viewer"];

    internal static void VisibleTexts_AreNotWrittenIntoTheSource()
    {
        const string properties = @"(?:AutomationProperties\.(?:Name|HelpText|ItemStatus)|ToolTip|Content|Text|Header|Title)";
        var found = new List<string>();
        foreach (var path in SourceFiles("*.xaml"))
        {
            var xaml = Regex.Replace(File.ReadAllText(path), "<!--.*?-->", string.Empty, RegexOptions.Singleline);
            var values = Regex.Matches(xaml, $@"\s{properties}=""([^""]*)""")
                .Concat(Regex.Matches(xaml, $@"Property=""{properties}""\s+Value=""([^""]*)"""))
                .Concat(Regex.Matches(xaml, @">([^<>]+)</"))
                .Select(match => System.Net.WebUtility.HtmlDecode(match.Groups[1].Value).Trim())
                .Where(value => !value.StartsWith('{'));
            found.AddRange(values.Where(IsWording).Select(value => $"{Path.GetFileName(path)}: {value}"));
        }

        foreach (var path in SourceFiles("*.cs"))
        {
            var code = Regex.Replace(File.ReadAllText(path), @"^\s*//.*$", string.Empty, RegexOptions.Multiline);
            var values = Regex.Matches(code, @"\.Set(?:Name|HelpText|ItemStatus)\([^;]*;|\b(?:ToolTip|Content|Text|Header|Title)\s*=(?![=>])[^;,}]*[;,}]")
                .SelectMany(statement => Regex.Matches(statement.Value, @"""([^""]*)"""))
                .Select(match => Regex.Replace(match.Groups[1].Value, @"\{[^}]*\}?", string.Empty).Trim(' ', '-'));
            found.AddRange(values.Where(IsWording).Select(value => $"{Path.GetFileName(path)}: {value}"));
        }

        AssertTrue(found.Count == 0, "texts that never change with the language: " + string.Join(" | ", found));
    }

    internal static void StringTables_HaveTheSameTextsInEveryLanguage()
    {
        var resources = new ResourceManager("MiniCapture.Resources.Strings", typeof(Strings).Assembly);
        HashSet<string> Keys(CultureInfo culture) => resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)!
            .Cast<System.Collections.DictionaryEntry>()
            .Where(entry => !string.IsNullOrWhiteSpace((string?)entry.Value))
            .Select(entry => (string)entry.Key)
            .ToHashSet();

        var korean = Keys(CultureInfo.InvariantCulture);
        var used = typeof(Strings).GetProperties().Where(property => property.PropertyType == typeof(string)).Select(property => property.Name);
        AssertTrue(!used.Except(korean).Any(), "texts without a table entry: " + string.Join(", ", used.Except(korean)));
        foreach (var language in new[] { AppLanguage.English, AppLanguage.Japanese, AppLanguage.ChineseSimplified })
        {
            var keys = Keys(LocalizationService.GetCultureInfo(language));
            AssertTrue(korean.SetEquals(keys), $"{language} differs: " + string.Join(", ", korean.Except(keys).Concat(keys.Except(korean))));
        }
    }

    private static bool IsWording(string value) => Regex.IsMatch(value, @"\p{L}{3,}") && !ProductNames.Contains(value);

    private static IEnumerable<string> SourceFiles(string pattern, [CallerFilePath] string thisFile = "")
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", "src", "MiniCapture"));
        return Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories)
            .Where(path => !Regex.IsMatch(Path.GetRelativePath(root, path), @"^(bin|obj)[\\/]"));
    }
}
