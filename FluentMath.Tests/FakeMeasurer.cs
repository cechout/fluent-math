using FluentMath.Models.Layout;

namespace FluentMath.Tests
{
    // a measurer without a font: every character as wide as the font size,
    // three quarters of it above the baseline and one quarter below;
    // every expected number is a short multiplication that way:
    // "12" at 10 px → width 2 × 10 = 20, ascent 7.5, descent 2.5
    internal sealed class FakeMeasurer : ITextMeasurer
    {
        public TextMetrics Measure(string text, double fontSizePx)
        {
            return new TextMetrics(text.Length * fontSizePx, fontSizePx * 0.75, fontSizePx * 0.25);
        }
    }
}
