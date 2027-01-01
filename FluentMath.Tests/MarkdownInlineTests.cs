using System.Linq;
using System.Text.RegularExpressions;
using FluentMath.Controls;
using Xunit;

namespace FluentMath.Tests
{
    // the inline forms of the release notes: what a pattern takes, since everything beside it is drawn as plain text
    public class MarkdownInlineTests
    {
        // punctuation behind an address belongs to the sentence, so it stays out of the link and is drawn behind it
        [Theory]
        [InlineData("see https://github.com.", "https://github.com")]
        [InlineData("see https://github.com, then", "https://github.com")]
        [InlineData("(see https://github.com).", "https://github.com")]
        [InlineData("https://github.com; https://a.b:", "https://github.com", "https://a.b")]
        [InlineData("https://github.com/a/b?x=1.5#c", "https://github.com/a/b?x=1.5#c")]
        [InlineData("https://github.com/compare/v2.3.0...v2.4.0", "https://github.com/compare/v2.3.0...v2.4.0")]
        [InlineData("https://github.com/", "https://github.com/")]
        [InlineData("only https:// here")]
        public void AnAddressEndsBeforeThePunctuation(string text, params string[] addresses)
        {
            Assert.Equal(addresses, MarkdownInline.Pattern.Matches(text).Select(m => m.Value));
        }

        [Theory]
        [InlineData("[text](https://a.b).", "link", "[text](https://a.b)")]
        [InlineData("![text](https://a.b/c.png),", "image", "![text](https://a.b/c.png)")]
        [InlineData("**bold**.", "bold", "**bold**")]
        [InlineData("`code`.", "code", "`code`")]
        [InlineData("*italic*.", "italic", "*italic*")]
        public void EveryOtherFormIsTakenWhole(string text, string form, string taken)
        {
            Match match = Assert.Single(MarkdownInline.Pattern.Matches(text).AsEnumerable());
            Assert.True(match.Groups[form].Success);
            Assert.Equal(taken, match.Value);
        }
    }
}
