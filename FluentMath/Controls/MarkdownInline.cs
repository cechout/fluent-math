using System.Text.RegularExpressions;

namespace FluentMath.Controls
{
    // the inline forms of markdown, for MarkdownRenderer
    // (apart from MarkdownRenderer, which draws them and needs WinUI, so the tests can read them)
    internal static class MarkdownInline
    {
        // every inline form in one pattern, in the order they are tried:
        // - bold stands before italic, so "**bold**" is not read as italic
        // - an image stands before a link, so no "!" is left over
        // - emphasis with underscores is left out, since it would break names like Some_Name_Here
        //
        // "![text](https://...)" → image
        // "[text](https://...)"  → link
        // "**text**"             → bold
        // "`text`"               → inline code
        // "https://..."          → link with the address as its text; punctuation at its end stays plain text
        // "*text*"               → italic
        public static readonly Regex Pattern = new(
            @"(?<image>!\[(?<imageAlt>[^\]]*)\]\((?<imageUrl>[^\s)]+)\))" +
            @"|(?<link>\[(?<linkText>[^\]]+)\]\((?<linkUrl>[^\s)]+)\))" +
            @"|(?<bold>\*\*(?<boldText>.+?)\*\*)" +
            @"|(?<code>`(?<codeText>[^`]+)`)" +
            @"|(?<url>https?://[^\s<>""]*[^\s<>"".,;:)])" +
            @"|(?<italic>\*(?<italicText>[^*\s][^*]*?)\*)",
            RegexOptions.Compiled);
    }
}
