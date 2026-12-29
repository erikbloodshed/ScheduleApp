#nullable enable

// What only MSBuild's compile of this file needs: the shared components' tests compile it for .NET, to test Of.
#if !NET
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
#endif

namespace Tinapayan.Shared.Build;

/// <summary>
/// An app's Syncfusion theme, made of the package's: the theme's own rules, as written and in its order, but for those that
/// ask for a class nothing in the app's Syncfusion packages names. Nothing on the app's screens can have such a class, so
/// they look as they do under the whole theme.
/// </summary>
public static class SyncfusionTheme
{
    /// <summary>At-rules that hold style rules of their own, and stay if one of those does.</summary>
    private static readonly string[] Groups = ["@media", "@supports", "@container", "@layer"];

    /// <summary>
    /// The theme for an app whose packages have these files, each read as Latin-1: their components' stylesheets, scripts and
    /// assemblies.
    /// </summary>
    public static string Of(string theme, IEnumerable<string> files)
    {
        var named = new HashSet<string>(files.SelectMany(WordsIn), StringComparer.Ordinal);

        return string.Join("\n", RulesOf(theme).Where(rule => Stays(rule.Head, rule.Block, named)).Select(rule => rule.Text));
    }

    /// <summary>Whether something in the app could match the rule, or it's no style rule (a font, an animation).</summary>
    private static bool Stays(string head, string? block, HashSet<string> named)
    {
        if (!IsAt(head, 0, "@"))
        {
            return CouldMatch(head, named);
        }

        // The theme's font from the internet, which the apps don't use.
        if (IsAt(head, 0, "@import"))
        {
            return head.IndexOf("//fonts.googleapis.com/", StringComparison.Ordinal) < 0;
        }

        return block is null
            || !Groups.Any(group => IsAt(head, 0, group))
            || RulesOf(block).Any(rule => Stays(rule.Head, rule.Block, named));
    }

    /// <summary>
    /// Whether one of a rule's selectors asks for named classes only. A class inside brackets may be one of several that would
    /// do, or one that has to be missing (<c>:is(.a, .b)</c>, <c>:not(.a)</c>), so it isn't asked for.
    /// </summary>
    private static bool CouldMatch(string selectors, HashSet<string> named)
    {
        var depth = 0;
        var couldMatch = true;
        for (var i = 0; i < selectors.Length; i++)
        {
            switch (selectors[i])
            {
                case '/' when IsAt(selectors, i, "/*"):
                    i = EndOfComment(selectors, i);
                    break;
                case '\\':
                    i++;
                    break;
                case '(' or '[':
                    depth++;
                    break;
                case ')' or ']':
                    depth--;
                    break;
                case '.' when depth == 0:
                    var name = NameAt(selectors, i + 1);
                    couldMatch &= name.Length == 0 || named.Contains(name);
                    break;
                case ',' when depth == 0:
                    if (couldMatch)
                    {
                        return true;
                    }

                    couldMatch = true;
                    break;
            }
        }

        return couldMatch;
    }

    private static string NameAt(string selectors, int start)
    {
        var end = start;
        while (end < selectors.Length && IsInName(selectors[end]))
        {
            end++;
        }

        return selectors.Substring(start, end - start);
    }

    /// <summary>
    /// Every word in a file, classes among them: one that's no class can only keep a rule too many. An assembly's strings are
    /// UTF-16, so there each letter has a 0 after it.
    /// </summary>
    private static IEnumerable<string> WordsIn(string file)
    {
        var i = 0;
        while (i < file.Length)
        {
            var start = i;
            var width = WidthAt(file, i);
            while (i < file.Length && IsInName(file[i]) && WidthAt(file, i) == width)
            {
                i += width;
            }

            if (i == start)
            {
                i++;
                continue;
            }

            yield return file.Substring(start, i - start).Replace("\0", "");
        }
    }

    private static int WidthAt(string file, int i) => i + 1 < file.Length && file[i + 1] == '\0' ? 2 : 1;

    private static bool IsInName(char letter) =>
        letter is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-' or '_';

    /// <summary>
    /// A stylesheet's rules, or those in an at-rule's block: what's before each one's block (a style rule's selectors), what's
    /// in the block, if it has one, and the whole rule as written. Comments between rules are left out.
    /// </summary>
    private static IEnumerable<(string Head, string? Block, string Text)> RulesOf(string css)
    {
        var start = 0;
        var open = 0;
        var depth = 0;
        for (var i = 0; i < css.Length; i++)
        {
            switch (css[i])
            {
                case '/' when IsAt(css, i, "/*"):
                    var isBetweenRules = depth == 0 && css.Substring(start, i - start).Trim().Length == 0;
                    i = EndOfComment(css, i);
                    start = isBetweenRules ? i + 1 : start;
                    break;
                case '"' or '\'':
                    i = EndOfString(css, i);
                    break;
                case '(' when i >= 3 && IsAt(css, i - 3, "url") && i + 1 < css.Length && css[i + 1] is not ('"' or '\''):
                    // Unquoted, so anything in it is the address: a font's or a picture's own data, as often as not.
                    i = EndAt(css.IndexOf(')', i), css);
                    break;
                case '\\':
                    i++;
                    break;
                case '{':
                    open = depth == 0 ? i : open;
                    depth++;
                    break;
                case '}':
                    depth--;
                    if (depth == 0)
                    {
                        yield return (css.Substring(start, open - start).Trim(), css.Substring(open + 1, i - open - 1), css.Substring(start, i + 1 - start).Trim());
                        start = i + 1;
                    }

                    break;
                case ';' when depth == 0:
                    var statement = css.Substring(start, i + 1 - start).Trim();
                    yield return (statement, null, statement);
                    start = i + 1;
                    break;
            }
        }

        if (depth != 0 || css.Substring(Math.Min(start, css.Length)).Trim().Length != 0)
        {
            throw new InvalidDataException("The theme couldn't be read to its end: a rule in it isn't closed, or one is closed twice.");
        }
    }

    private static bool IsAt(string css, int start, string text) => string.CompareOrdinal(css, start, text, 0, text.Length) == 0;

    private static int EndOfComment(string css, int start) => EndAt(css.IndexOf("*/", start + 2, StringComparison.Ordinal) + 1, css);

    private static int EndOfString(string css, int start)
    {
        var end = start + 1;
        while (end < css.Length && css[end] != css[start])
        {
            end += css[end] == '\\' ? 2 : 1;
        }

        return end;
    }

    /// <summary>Where something ends, or the stylesheet does, if it never ends.</summary>
    private static int EndAt(int found, string css) => found > 0 ? found : css.Length;
}

#if !NET
/// <summary>Writes an app's Syncfusion theme, as its build asks (SyncfusionTheme.targets).</summary>
public sealed class MakeSyncfusionTheme : Task
{
    /// <summary>The package's theme, which styles every component Syncfusion makes.</summary>
    [Required]
    public string Theme { get; set; } = "";

    /// <summary>The files of the app's Syncfusion packages that name their components' classes.</summary>
    [Required]
    public ITaskItem[] Files { get; set; } = [];

    /// <summary>The file to write.</summary>
    [Required]
    public string Output { get; set; } = "";

    public override bool Execute()
    {
        var latin1 = Encoding.GetEncoding("ISO-8859-1");
        File.WriteAllText(Output, SyncfusionTheme.Of(File.ReadAllText(Theme), Files.Select(file => File.ReadAllText(file.ItemSpec, latin1))));

        return true;
    }
}
#endif
