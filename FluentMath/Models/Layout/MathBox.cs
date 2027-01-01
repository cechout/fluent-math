using System;
using System.Collections.Generic;

namespace FluentMath.Models.Layout
{
    // the layout result for one piece of a formula:
    // a width and the two reaches around the baseline, so a row lines up a fraction, a root and a digit on one baseline
    // (in px)
    public abstract class MathBox
    {
        // === measured ===

        public double Width { get; protected set; }
        public double Ascent { get; protected set; }
        public double Descent { get; protected set; }

        public double Height => Ascent + Descent;

        public double Raise { get; internal set; } // how far this box rides above the baseline of its row; negative drops it (a logarithm base)
        public double LeadingGap { get; internal set; } // space the row leaves in front of this box
        public double TrailingGap { get; internal set; } // space the row leaves behind this box
        public string CursorAddress { get; internal set; } // the place of the caret right in front of this box; null on a box that is no token


        // === placed ===

        // filled in by Place, in the space of the whole formula, not of the parent

        public double X { get; private set; }
        public double Baseline { get; private set; }

        public double Top => Baseline - Ascent;
        public double Bottom => Baseline + Descent;

        // takes the raise off the row baseline, so everything downstream reads Baseline and ignores Raise:
        // row baseline 20, raise 5 → Baseline 15, since y grows downward
        public virtual void Place(double x, double baseline)
        {
            X = x;
            Baseline = baseline - Raise;
        }
    }


    // a run of glyphs measured and drawn as one piece, so a number is spaced evenly
    // (it keeps the tokens it covers for the caret and the hit test)
    public sealed class TextRunBox : MathBox
    {
        public string Text { get; }
        public double FontSize { get; }
        public IReadOnlyList<MathToken> Tokens { get; }

        // one address per token, so a click between two digits lands between them:
        // 12 → @0, @1
        public IReadOnlyList<string> TokenAddresses { get; internal set; }

        // where each token begins in the run, measured, the same numbers the caret is placed at:
        // 12 → 0, the width of the 1
        // (set together with the addresses)
        public IReadOnlyList<double> TokenOffsets { get; internal set; }

        public TextRunBox(string text, double fontSize, TextMetrics metrics, IReadOnlyList<MathToken> tokens)
        {
            Text = text;
            FontSize = fontSize;
            Tokens = tokens;

            Width = metrics.Width;
            Ascent = metrics.Ascent;
            Descent = metrics.Descent;
        }
    }


    // a left to right sequence sharing one baseline
    // (a power, a logarithm and a function are rows too; an exponent is a raised child, a log base a lowered one)
    public sealed class RowBox : MathBox
    {
        public IReadOnlyList<MathBox> Children { get; }

        // the place after the last token, which no child stands in front of:
        // 12 → @2
        // (null on a row that is no token list, as the row of a power)
        public string EndAddress { get; internal set; }
        public double FontSize { get; internal set; } // the font size a caret in this row is sized by; only on a row with an EndAddress

        public RowBox(IReadOnlyList<MathBox> children)
        {
            Children = children;

            foreach (MathBox child in children)
            {
                Width += child.LeadingGap + child.Width + child.TrailingGap;

                // a raised child reaches that much higher and hangs that much less low:
                // ascent 8, descent 2, raise 1 → 9 up, 1 down
                Ascent = Math.Max(Ascent, child.Ascent + child.Raise);
                Descent = Math.Max(Descent, child.Descent - child.Raise);
            }
        }

        // an empty row stands as tall as the text that would fill it
        public static RowBox Empty(TextMetrics strut)
        {
            RowBox row = new RowBox(new List<MathBox>());
            row.Ascent = strut.Ascent;
            row.Descent = strut.Descent;
            return row;
        }

        public override void Place(double x, double baseline)
        {
            base.Place(x, baseline);

            double pen = X;
            foreach (MathBox child in Children)
            {
                pen += child.LeadingGap;
                child.Place(pen, Baseline);
                pen += child.Width + child.TrailingGap;
            }
        }
    }


    // a numerator over a denominator, the bar on the math axis, level with the operators beside it
    public sealed class FractionBox : MathBox
    {
        public MathBox Numerator { get; }
        public MathBox Denominator { get; }

        public double BarThickness { get; }
        public double BarAxis { get; }  // above the baseline, to the centre of the bar

        private readonly double _numeratorGap;
        private readonly double _denominatorGap;

        public FractionBox(MathBox numerator, MathBox denominator, double barThickness, double barAxis,
            double numeratorGap, double denominatorGap, double sidePadding)
        {
            Numerator = numerator;
            Denominator = denominator;
            BarThickness = barThickness;
            BarAxis = barAxis;

            _numeratorGap = numeratorGap;
            _denominatorGap = denominatorGap;

            double half = barThickness / 2;

            Width = Math.Max(numerator.Width, denominator.Width) + sidePadding * 2;

            // up: the axis, half the bar, the gap, the numerator
            // down: the gap and the denominator, less the room between the baseline and the lower edge of the bar
            Ascent = barAxis + half + numeratorGap + numerator.Height;
            Descent = denominatorGap + denominator.Height - (barAxis - half);
        }

        public double BarTop => Baseline - BarAxis - BarThickness / 2; // where the bar is drawn, once the box has been placed

        public override void Place(double x, double baseline)
        {
            base.Place(x, baseline);

            double half = BarThickness / 2;
            double centre = X + Width / 2;

            // the baseline of the numerator stands its own descent and the gap above the bar;
            // the baseline of the denominator stands its own ascent and the gap below it
            Numerator.Place(centre - Numerator.Width / 2,
                Baseline - BarAxis - half - _numeratorGap - Numerator.Descent);

            Denominator.Place(centre - Denominator.Width / 2,
                Baseline - BarAxis + half + _denominatorGap + Denominator.Ascent);
        }
    }


    // a root sign with its radicand and an optional index
    // (drawn rather than set from a glyph, so it scales to whatever it encloses)
    public sealed class RootBox : MathBox
    {
        public MathBox Index { get; }  // null without an index
        public MathBox Radicand { get; }

        public double HookWidth { get; }
        public double RuleThickness { get; }   // the bar over the radicand
        public double HookThickness { get; }   // the sign in front of it

        // the reach of the sign alone, around the baseline
        public double SignAscent { get; } // less than Ascent where the index or the box of the radicand reaches higher
        public double SignDescent { get; } // less than Descent where the radicand reaches lower

        public double IndexWidth => Index?.Width ?? 0;

        private readonly double _indexRaise;
        private readonly double _leadingPad;

        public RootBox(MathBox index, MathBox radicand, double hookWidth, double ruleThickness,
            double hookThickness, double verticalGap, double signDescent, double indexRaise,
            double leadingPad, double trailingPad)
        {
            Index = index;
            Radicand = radicand;
            HookWidth = hookWidth;
            RuleThickness = ruleThickness;
            HookThickness = hookThickness;

            // the bar is what stands on top, so it is the bar that sets how high the sign reaches
            SignAscent = radicand.Ascent + verticalGap + ruleThickness;
            SignDescent = signDescent;

            // the bar runs from the sign to the right edge, over both pads
            _leadingPad = leadingPad;
            Width = IndexWidth + hookWidth + leadingPad + radicand.Width + trailingPad;
            Descent = Math.Max(radicand.Descent, signDescent);

            // at least as high as the radicand, though the bar is pulled down into the room above its digits;
            // an index standing higher sets the height
            double indexTop = index == null ? 0 : SignAscent * indexRaise + index.Height;
            Ascent = Math.Max(Math.Max(SignAscent, radicand.Ascent), indexTop);

            _indexRaise = indexRaise;
        }

        public double RuleTop => Baseline - SignAscent; // the bar over the radicand, once the box has been placed

        public override void Place(double x, double baseline)
        {
            base.Place(x, baseline);

            Index?.Place(X, Baseline - SignAscent * _indexRaise - Index.Descent);
            Radicand.Place(X + IndexWidth + HookWidth + _leadingPad, Baseline);
        }
    }


    // boxes above each other rather than side by side:
    // the bounds of Σ and Π with the sign between them, and the two bounds of ∫ beside its sign
    // (the engine sets LeadingGap and Raise of each child; this box only adds them up)
    public sealed class StackBox : MathBox
    {
        public IReadOnlyList<MathBox> Children { get; }

        public StackBox(IReadOnlyList<MathBox> children)
        {
            Children = children;

            foreach (MathBox child in children)
            {
                Width = Math.Max(Width, child.LeadingGap + child.Width + child.TrailingGap);
                Ascent = Math.Max(Ascent, child.Ascent + child.Raise);
                Descent = Math.Max(Descent, child.Descent - child.Raise);
            }
        }

        public override void Place(double x, double baseline)
        {
            base.Place(x, baseline);

            foreach (MathBox child in Children)
            {
                child.Place(X + child.LeadingGap, Baseline);
            }
        }
    }


    // a bar over the period of a recurring decimal, drawn like the rule of a root to span exactly its digits
    public sealed class OverlineBox : MathBox
    {
        public MathBox Content { get; }
        public double BarThickness { get; }

        private readonly double _gap;

        public OverlineBox(MathBox content, double barThickness, double gap)
        {
            Content = content;
            BarThickness = barThickness;
            _gap = gap;

            Width = content.Width;
            Descent = content.Descent;
            Ascent = Math.Max(content.Ascent, content.Ascent + gap + barThickness);
        }

        public double BarTop => Baseline - Content.Ascent - _gap - BarThickness; // where the bar is drawn, once the box has been placed

        public override void Place(double x, double baseline)
        {
            base.Place(x, baseline);

            Content.Place(X, Baseline);
        }
    }


    // the shapes of a delimiter: ( ) | ⌊ ⌋ ⌈ ⌉
    public enum DelimiterKind
    {
        ParenthesisOpen,
        ParenthesisClose,
        Bar,
        FloorOpen,
        FloorClose,
        CeilingOpen,
        CeilingClose
    }

    // a bracket or a bar that takes its height from what it stands beside
    public sealed class DelimiterBox : MathBox
    {
        public DelimiterKind Kind { get; }
        public double Thickness { get; }

        public DelimiterBox(DelimiterKind kind, double width, double ascent, double descent, double thickness)
        {
            Kind = kind;
            Thickness = thickness;
            Width = width;
            Ascent = ascent;
            Descent = descent;
        }

        // a typed bracket gets its reach once the row knows what stands between it and its partner
        // (a function delimiter is built around finished content and needs none of this)
        internal void Stretch(double ascent, double descent)
        {
            Ascent = ascent;
            Descent = descent;
        }
    }


    // what an empty slot draws, so it can be seen and a caret can stand in it
    public sealed class PlaceholderBox : MathBox
    {
        public double Side { get; }
        public double Thickness { get; }

        public double FontSize { get; internal set; } // the font size a caret in it is sized by, as on a row

        private readonly double _squareRaise;

        // takes the reaches of the text that would fill the slot, so a fraction does not jump on the first digit
        public PlaceholderBox(double side, double thickness, double squareRaise, TextMetrics strut)
        {
            Side = side;
            Thickness = thickness;
            _squareRaise = squareRaise;

            Width = side;
            Ascent = strut.Ascent;
            Descent = strut.Descent;
        }

        // where the square is drawn: its middle squareRaise above the baseline, where the middle of a digit is
        public double SquareTop => Baseline - _squareRaise - Side / 2;
    }
}
