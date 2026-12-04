#nullable enable
using System;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace TazUOLauncher;

/// <summary>
/// Fetches the wiki's Patch Notes page as markdown for the news panel. Reads the page's public source view, which the
/// wiki's guest page rules open for this page only.
/// </summary>
internal static partial class PatchNotes
{
    /// <summary>Longest markdown shown; past it, whole sections are dropped and the reader is sent to the wiki.</summary>
    private const int MAX_LENGTH = 15000;

    private const string SECTION_START = "\n## ";
    private const string TOP_SECTION_START = "\n# ";
    private const string TITLE = "# Patch Notes\n\n";

    /// <summary>Names the launcher to the wiki and its proxy, which may refuse requests with no user agent.</summary>
    private static readonly string USER_AGENT = $"ParadiseUOLauncher/{LauncherVersion.GetLauncherVersion().ToHumanReable(false)}";
    private const string FRONT_MATTER_FENCE = "---";

    /// <summary>
    /// Fetches the newest patch notes as markdown. Never throws: on any failure it returns a short message that links
    /// to the wiki instead.
    /// </summary>
    /// <returns>Markdown for the news panel.</returns>
    public static async Task<string> GetMarkdownAsync()
    {
        try
        {
            using var client = new HttpClient();
            client.DefaultRequestHeaders.UserAgent.ParseAdd(USER_AGENT);
            string page = await client.GetStringAsync(CONSTANTS.PATCH_NOTES_SOURCE_URL);

            string? source = ExtractSource(page);
            if (string.IsNullOrWhiteSpace(source))
                return UnavailableMessage();

            return TITLE + Truncate(PlainText(DatedSections(StripFrontMatter(source))));
        }
        catch (Exception e)
        {
            Console.WriteLine(e);
            return UnavailableMessage();
        }
    }

    /// <summary>
    /// Pulls the markdown out of the source view, where Wiki.js prints it HTML-escaped in the
    /// <c>&lt;code v-pre&gt;</c> element inside <c>&lt;page-source&gt;</c>.
    /// </summary>
    private static string? ExtractSource(string page)
    {
        Match source = SourceCode().Match(page);
        if (!source.Success)
            return null;

        // Tags go first, then entities, so markup written in the notes themselves survives.
        string text = HtmlTag().Replace(source.Groups["body"].Value, string.Empty);
        return WebUtility.HtmlDecode(text).Replace("\r\n", "\n").Trim();
    }

    private static string StripFrontMatter(string markdown)
    {
        if (!markdown.StartsWith(FRONT_MATTER_FENCE, StringComparison.Ordinal))
            return markdown;

        int end = markdown.IndexOf("\n" + FRONT_MATTER_FENCE, FRONT_MATTER_FENCE.Length, StringComparison.Ordinal);
        return end < 0 ? markdown : markdown[(end + FRONT_MATTER_FENCE.Length + 1)..].TrimStart();
    }

    /// <summary>
    /// Keeps only the dated sections. The page's own title and intro, and later top-level sections like the archive
    /// list, are about the wiki page and mean nothing in the launcher.
    /// </summary>
    private static string DatedSections(string markdown)
    {
        int start = markdown.IndexOf(SECTION_START, StringComparison.Ordinal);
        if (start < 0)
            return markdown;

        string sections = markdown[(start + 1)..];
        int end = sections.IndexOf(TOP_SECTION_START, StringComparison.Ordinal);
        return end < 0 ? sections : sections[..end].TrimEnd();
    }

    /// <summary>Turns wiki links and inline code into their plain text; the panel shows notes, not a web page.</summary>
    private static string PlainText(string markdown)
    {
        string unlinked = MarkdownLink().Replace(markdown, "${text}");
        return InlineCode().Replace(unlinked, "${text}");
    }

    /// <summary>Cuts at a section boundary rather than mid-list, so the panel never shows a broken half entry.</summary>
    private static string Truncate(string markdown)
    {
        if (markdown.Length <= MAX_LENGTH)
            return markdown;

        int cut = markdown.LastIndexOf(SECTION_START, MAX_LENGTH, StringComparison.Ordinal);
        if (cut <= 0)
            cut = MAX_LENGTH;

        return markdown[..cut] + $"\n\nOlder patch notes are on the [wiki]({CONSTANTS.PATCH_NOTES_URL}).";
    }

    private static string UnavailableMessage()
    {
        return $"Unable to load the patch notes. Read them on the [wiki]({CONSTANTS.PATCH_NOTES_URL}).";
    }

    [GeneratedRegex("<page-source[^>]*>\\s*<code[^>]*>(?<body>.*?)</code>", RegexOptions.Singleline)]
    private static partial Regex SourceCode();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex HtmlTag();

    [GeneratedRegex(@"\[(?<text>[^\]]*)\]\([^)]*\)")]
    private static partial Regex MarkdownLink();

    [GeneratedRegex("`(?<text>[^`]*)`")]
    private static partial Regex InlineCode();
}
