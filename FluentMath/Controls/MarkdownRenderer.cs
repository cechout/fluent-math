using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Windows.UI;
using Windows.UI.Text;

namespace FluentMath.Controls
{
    // the markdown renderer:
    // draws the release notes, the markdown body of a GitHub release, into a panel
    //
    // - supported: headings, lists, quotes, callouts, bold, italic, inline code, links and images
    // - everything else shows as plain text instead of disappearing
    // - the target is a Panel, since a callout needs a Border for its bar and a RichTextBlock only takes paragraphs
    public static class MarkdownRenderer
    {
        // === layout constants ===

        // --- text sizes and spacing ---
        // in px
        // (smaller than on a full page, since the release history is narrow)
        private const double H1FontSize = 20;
        private const double H2FontSize = 17;
        private const double H3FontSize = 15;
        private const double HeadingTopMargin = 16; // 0 for the first block
        private const double HeadingBottomMargin = 5;
        private const double ParagraphBottomMargin = 9;
        private const double ListItemBottomMargin = 3;

        // the gap between a list and the paragraph after it; the list items themselves stand close
        private const double ParagraphTopMarginAfterList = 18;

        // the least line height; a heading keeps its taller lines
        // (see NewTextBlock)
        private const double BodyLineHeight = 22;
        private const double BulletIndent = 16; // left inset of a list item and of a quote
        private const double BulletHang = -11; // pulls the marker of a list item back to the left
        private const double InlineImageMaxWidth = 420;

        // --- callout ---
        // in px
        private const double AlertRuleThickness = 3; // the bar at the left
        private const double AlertInset = 14; // between the bar and the text


        // === callout colors ===

        // by the kind of the callout; the GitHub Primer colors github.com uses, one pair for light and dark
        private static readonly Dictionary<string, (Color Light, Color Dark)> AlertColors = new(StringComparer.OrdinalIgnoreCase)
        {
            ["NOTE"] = (Rgb(0x09, 0x69, 0xDA), Rgb(0x44, 0x93, 0xF8)),
            ["TIP"] = (Rgb(0x1A, 0x7F, 0x37), Rgb(0x3F, 0xB9, 0x50)),
            ["IMPORTANT"] = (Rgb(0x82, 0x50, 0xDF), Rgb(0xA3, 0x71, 0xF7)),
            ["WARNING"] = (Rgb(0x9A, 0x67, 0x00), Rgb(0xD2, 0x99, 0x22)),
            ["CAUTION"] = (Rgb(0xCF, 0x22, 0x2E), Rgb(0xF8, 0x51, 0x49)),
        };

        private static Color Rgb(byte r, byte g, byte b) => Color.FromArgb(0xFF, r, g, b);


        // === dropped sections ===

        // the sections DropSections leaves out;
        // part of the heading is enough, in any case, so an emoji in front of it does not matter:
        // "## Installation guide" → left out
        private static readonly string[] DroppedSections = { "Installation" };


        // === patterns ===

        private static readonly Regex HeadingPattern = new(@"^(#{1,6})\s+(.*)$", RegexOptions.Compiled);
        private static readonly Regex BulletPattern = new(@"^\s*[-*+]\s+(.*)$", RegexOptions.Compiled);
        private static readonly Regex NumberedPattern = new(@"^\s*(\d+)[.)]\s+(.*)$", RegexOptions.Compiled);
        private static readonly Regex RulePattern = new(@"^\s*([-*_])\1{2,}\s*$", RegexOptions.Compiled);

        private static readonly Regex QuotePattern = new(@"^\s*>\s?(.*)$", RegexOptions.Compiled);

        // the first line of a callout, e.g. "[!IMPORTANT]", which stands inside a quote
        private static readonly Regex AlertPattern = new(
            @"^\[!(NOTE|TIP|IMPORTANT|WARNING|CAUTION)\]\s*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // every inline form in one pattern, in the order they are tried:
        // - bold stands before italic, so "**bold**" is not read as italic
        // - an image stands before a link, so no "!" is left over
        // - emphasis with underscores is left out, since it would break names like Some_Name_Here
        //
        // "![text](https://...)" → image
        // "[text](https://...)"  → link
        // "**text**"             → bold
        // "`text`"               → inline code
        // "https://..."          → link with the address as its text
        // "*text*"               → italic
        private static readonly Regex InlinePattern = new(
            @"(?<image>!\[(?<imageAlt>[^\]]*)\]\((?<imageUrl>[^\s)]+)\))" +
            @"|(?<link>\[(?<linkText>[^\]]+)\]\((?<linkUrl>[^\s)]+)\))" +
            @"|(?<bold>\*\*(?<boldText>.+?)\*\*)" +
            @"|(?<code>`(?<codeText>[^`]+)`)" +
            @"|(?<url>https?://[^\s<>""]+)" +
            @"|(?<italic>\*(?<italicText>[^*\s][^*]*?)\*)",
            RegexOptions.Compiled);

        // an image as markdown or as the html GitHub writes for a pasted one:
        // "![text](https://...)"
        // "<img src="https://..." />"
        private static readonly Regex StandaloneImagePattern = new(
            @"!\[[^\]]*\]\((?<imageUrl>[^\s)]+)\)" +
            @"|<img[^>]*?\ssrc\s*=\s*[""'](?<imageUrl>[^""']+)[""'][^>]*>",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex HtmlImagePattern = new(@"<img[^>]*>", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex EmptyHeadingPattern = new(@"^\s*#{1,6}\s*$", RegexOptions.Compiled); // hashes without a text, e.g. "##"

        // the changelog line, which ends a release body:
        // "**Full Changelog**: https://..."
        private static readonly Regex ChangelogLinkPattern = new(@"^\s*\*\*Full Changelog\*\*", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // the address inside the changelog line (see ExtractChangelogLink)
        private static readonly Regex UrlPattern = new(@"https?://[^\s<>""]+", RegexOptions.Compiled);


        // === public api ===

        // takes the first image out of the body and returns the rest;
        // imageUrl is the address of that image, null without one;
        // every other html image is removed as well
        // (the release page shows the banner that ships with the app in its place)
        public static string ExtractLeadingImage(string markdown, out string? imageUrl)
        {
            imageUrl = null;
            if (string.IsNullOrWhiteSpace(markdown)) return markdown;

            var match = StandaloneImagePattern.Match(markdown);
            if (!match.Success) return markdown;

            imageUrl = match.Groups["imageUrl"].Value;
            string rest = markdown.Remove(match.Index, match.Length);

            // removes the other html images, which would show as raw tags
            return HtmlImagePattern.Replace(rest, "");
        }

        // takes the DroppedSections out of the body;
        // a dropped section ends at the next heading of any level or at the changelog line
        public static string DropSections(string markdown)
        {
            if (string.IsNullOrWhiteSpace(markdown)) return markdown;

            var lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var kept = new List<string>();
            bool dropping = false;

            foreach (string line in lines)
            {
                var heading = HeadingPattern.Match(line);

                if (heading.Success)
                {
                    string title = heading.Groups[2].Value;
                    dropping = DroppedSections.Any(name => title.Contains(name, StringComparison.OrdinalIgnoreCase));
                    if (dropping) continue;
                }
                else if (dropping && ChangelogLinkPattern.IsMatch(line))
                {
                    dropping = false;
                }

                if (!dropping) kept.Add(line);
            }

            return string.Join("\n", kept);
        }

        // takes the changelog line out of the body and returns the rest;
        // url is the address in that line, null without one
        // (the release page shows the changelog line as a row of its own)
        public static string ExtractChangelogLink(string markdown, out string? url)
        {
            url = null;
            if (string.IsNullOrWhiteSpace(markdown)) return markdown;

            var lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var kept = new List<string>();

            foreach (string line in lines)
            {
                if (url == null && ChangelogLinkPattern.IsMatch(line))
                {
                    string found = UrlPattern.Match(line).Value;

                    // without an address the line stays in the body
                    if (found.Length > 0)
                    {
                        url = found;
                        continue;
                    }
                }

                kept.Add(line);
            }

            return string.Join("\n", kept);
        }

        // clears target and draws markdown into it
        public static void Render(Panel target, string markdown)
        {
            if (target == null) return;

            target.Children.Clear();
            if (string.IsNullOrWhiteSpace(markdown)) return;

            // reads ActualTheme of the target, since the app sets its theme on an element, not on the application
            bool isDark = target.ActualTheme == ElementTheme.Dark;

            var lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var writer = new BlockWriter(target);

            // the plain lines of the paragraph being collected; lines that follow each other are one paragraph
            var pending = new List<string>();

            void FlushPending()
            {
                if (pending.Count == 0) return;

                double topMargin = writer.LastBlockWasListItem ? ParagraphTopMarginAfterList : 0;

                var paragraph = new Paragraph { Margin = new Thickness(0, topMargin, 0, ParagraphBottomMargin) };
                AppendInlines(paragraph, string.Join(" ", pending));
                writer.Add(paragraph);

                pending.Clear();
            }

            foreach (string raw in lines)
            {
                string line = raw.TrimEnd();

                // a blank line, a rule or an empty heading ends the paragraph and an open callout;
                // none of the three is drawn
                if (string.IsNullOrWhiteSpace(line) || RulePattern.IsMatch(line) || EmptyHeadingPattern.IsMatch(line))
                {
                    FlushPending();
                    writer.EndAlert();
                    continue;
                }

                var quote = QuotePattern.Match(line);
                if (quote.Success)
                {
                    FlushPending();

                    string inner = quote.Groups[1].Value.Trim();
                    var alert = AlertPattern.Match(inner);

                    if (alert.Success) writer.BeginAlert(alert.Groups[1].Value, isDark);
                    else if (inner.Length > 0) writer.Add(BuildQuote(inner, writer.IsInAlert));

                    continue;
                }

                // the first line outside the quote ends the callout
                writer.EndAlert();

                var heading = HeadingPattern.Match(line);
                if (heading.Success)
                {
                    FlushPending();
                    writer.Add(BuildHeading(heading.Groups[1].Value.Length, heading.Groups[2].Value, writer.IsFirstBlock));
                    continue;
                }

                var numbered = NumberedPattern.Match(line);
                if (numbered.Success)
                {
                    FlushPending();
                    writer.Add(BuildListItem($"{numbered.Groups[1].Value}.", numbered.Groups[2].Value), isListItem: true);
                    continue;
                }

                var bullet = BulletPattern.Match(line);
                if (bullet.Success)
                {
                    FlushPending();
                    writer.Add(BuildListItem("•", bullet.Groups[1].Value), isListItem: true);
                    continue;
                }

                pending.Add(line.Trim());
            }

            FlushPending();
            writer.EndAlert();
        }


        // === block writer ===

        // the block writer:
        // adds the blocks to the target, in one RichTextBlock as long as no callout comes between them
        //
        // - BeginAlert: opens a callout, a Border with a RichTextBlock of its own; the next blocks go into that one
        // - EndAlert: closes it; the next block starts a new RichTextBlock under the callout
        private sealed class BlockWriter
        {
            private readonly Panel _target;
            private RichTextBlock? _current;
            private bool _inAlert;
            private bool _anyBlockWritten;
            private bool _lastWasListItem;

            public BlockWriter(Panel target) => _target = target;

            public bool IsInAlert => _inAlert;

            public bool IsFirstBlock => !_anyBlockWritten; // nothing is drawn yet; a first heading has no gap above it
            public bool LastBlockWasListItem => _lastWasListItem; // the paragraph after a list item brings the gap to the list

            public void Add(Block block, bool isListItem = false)
            {
                _current ??= StartTextBlock();
                _current.Blocks.Add(block);
                _anyBlockWritten = true;
                _lastWasListItem = isListItem;
            }

            public void BeginAlert(string kind, bool isDark)
            {
                if (_inAlert) return;

                _inAlert = true;

                Color color = AlertColors.TryGetValue(kind, out var pair)
                    ? (isDark ? pair.Dark : pair.Light)
                    : AlertColors["IMPORTANT"].Light;

                var brush = new SolidColorBrush(color);
                var body = NewTextBlock();

                var label = new TextBlock
                {
                    Text = Title(kind),
                    FontWeight = FontWeights.SemiBold,
                    Foreground = brush,
                    Margin = new Thickness(0, 0, 0, 4)
                };

                var stack = new StackPanel();
                stack.Children.Add(label);
                stack.Children.Add(body);

                // draws the bar as the left border, so it is as tall as the callout
                _target.Children.Add(new Border
                {
                    BorderBrush = brush,
                    BorderThickness = new Thickness(AlertRuleThickness, 0, 0, 0),
                    Padding = new Thickness(AlertInset, 2, 0, 2),
                    Margin = new Thickness(0, 8, 0, 8),
                    Child = stack
                });

                // every block until EndAlert goes into the callout
                _current = body;
                _anyBlockWritten = true;
                _lastWasListItem = false;
            }

            public void EndAlert()
            {
                if (!_inAlert) return;

                _inAlert = false;
                _current = null;
            }

            private RichTextBlock StartTextBlock()
            {
                var block = NewTextBlock();
                _target.Children.Add(block);

                return block;
            }

            // MaxHeight makes LineHeight the least height of a line, so a heading still gets the room it needs
            private static RichTextBlock NewTextBlock() => new RichTextBlock
            {
                IsTextSelectionEnabled = true,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = BodyLineHeight,
                LineStackingStrategy = LineStackingStrategy.MaxHeight
            };

            private static string Title(string kind) =>
                kind.Length == 0 ? kind : char.ToUpperInvariant(kind[0]) + kind.Substring(1).ToLowerInvariant();
        }


        // === block builders ===

        private static Paragraph BuildHeading(int level, string text, bool isFirstBlock)
        {
            double fontSize = level switch
            {
                1 => H1FontSize,
                2 => H2FontSize,
                _ => H3FontSize
            };

            // a heading that comes first has no gap above it
            var paragraph = new Paragraph
            {
                FontSize = fontSize,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, isFirstBlock ? 0 : HeadingTopMargin, 0, HeadingBottomMargin)
            };

            AppendInlines(paragraph, text);
            return paragraph;
        }

        // one line of a quote:
        // - in a callout: neither inset nor dimmed, since the bar of the callout sets it off already
        // - outside of one: inset like a list item, in the secondary text color
        private static Paragraph BuildQuote(string text, bool isInAlert)
        {
            var paragraph = new Paragraph
            {
                Margin = new Thickness(isInAlert ? 0 : BulletIndent, 0, 0, ListItemBottomMargin)
            };

            if (!isInAlert)
            {
                var brush = ThemeBrush("TextFillColorSecondaryBrush");
                if (brush != null) paragraph.Foreground = brush;
            }

            AppendInlines(paragraph, text);
            return paragraph;
        }

        // a brush of the application theme, null for an unknown key;
        // that theme is fixed at process start, so the brush does not follow a theme switch of the app
        // (only a quote outside a callout uses it)
        private static Brush? ThemeBrush(string key) =>
            Application.Current.Resources.TryGetValue(key, out object value) ? value as Brush : null;

        // a list item with a hanging indent: a wrapped line starts under its text, not under its marker
        private static Paragraph BuildListItem(string marker, string text)
        {
            var paragraph = new Paragraph
            {
                Margin = new Thickness(BulletIndent, 0, 0, ListItemBottomMargin),
                TextIndent = BulletHang
            };

            paragraph.Inlines.Add(new Run { Text = $"{marker}  " });
            AppendInlines(paragraph, text);

            return paragraph;
        }


        // === inline parsing ===

        private static void AppendInlines(Paragraph paragraph, string text)
        {
            int position = 0;

            foreach (Match match in InlinePattern.Matches(text))
            {
                if (match.Index > position)
                {
                    paragraph.Inlines.Add(new Run { Text = text.Substring(position, match.Index - position) });
                }

                paragraph.Inlines.Add(BuildInline(match));
                position = match.Index + match.Length;
            }

            if (position < text.Length)
            {
                paragraph.Inlines.Add(new Run { Text = text.Substring(position) });
            }
        }

        private static Inline BuildInline(Match match)
        {
            if (match.Groups["image"].Success)
            {
                return BuildImage(match.Groups["imageUrl"].Value);
            }

            if (match.Groups["link"].Success)
            {
                return BuildHyperlink(match.Groups["linkText"].Value, match.Groups["linkUrl"].Value);
            }

            if (match.Groups["url"].Success)
            {
                // cuts punctuation off the end of the address, which belongs to the sentence around it:
                // "https://github.com." → "https://github.com"
                string url = match.Groups["url"].Value.TrimEnd('.', ',', ';', ':', ')');
                return BuildHyperlink(url, url);
            }

            if (match.Groups["bold"].Success)
            {
                return new Run { Text = match.Groups["boldText"].Value, FontWeight = FontWeights.SemiBold };
            }

            if (match.Groups["code"].Success)
            {
                return new Run
                {
                    Text = match.Groups["codeText"].Value,
                    FontFamily = new FontFamily("Cascadia Mono, Consolas, Courier New")
                };
            }

            return new Run { Text = match.Groups["italicText"].Value, FontStyle = FontStyle.Italic };
        }

        // an image inside the release notes; empty for a malformed address
        // (it is loaded from its address, so it stays blank offline)
        private static Inline BuildImage(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                return new Run { Text = "" };
            }

            var image = new Image
            {
                Source = new BitmapImage(uri),
                Stretch = Stretch.Uniform,
                MaxWidth = InlineImageMaxWidth,
                Margin = new Thickness(0, 4, 0, 4)
            };

            return new InlineUIContainer { Child = image };
        }

        // a link; a malformed address leaves its plain text instead of failing the whole release notes
        private static Inline BuildHyperlink(string text, string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                return new Run { Text = text };
            }

            var hyperlink = new Hyperlink { NavigateUri = uri };
            hyperlink.Inlines.Add(new Run { Text = text });

            return hyperlink;
        }
    }
}
