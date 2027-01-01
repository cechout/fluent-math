using System;
using System.Collections.Generic;

namespace FluentMath.Models
{
    public enum TokenType
    {
        Number,
        Operator,
        Constant,
        BracketOpen,
        BracketClose,
        Fraction,
        SimpleFunction,
        Power,
        Root,
        Logarithm,
        Postfix,
        Answer,
        Random,
        MixedFraction,
        Recurring,
        Variable,
        LargeOperator,
        Derivative
    }


    // what a ToLatex call needs besides the token:
    // the list the caret is in, and the address of the list being rendered, built as the walk descends
    //
    // an address names one place of the caret, in 1+2/x³:
    // @2        → in the formula itself, in front of its third token, the fraction
    // 2.1@0     → in the denominator of that fraction, at its start
    // 2.1/0.1@0 → in the exponent inside that denominator, at its start
    // (a step is tokenIndex.slotIndex; the slot index has to match the order of MathInputManager.GetSlots)
    public class LatexRenderContext
    {
        public ScopeContext? ActiveScope { get; } // the list the caret is in; null draws no caret
        public bool EmitAddresses { get; } // off for the calculation line, where no caret can be placed
        public bool DisplayFractions { get; } // MathLayoutStyle.UseDisplayFractions, passed through

        private readonly string _path; // address of the list being rendered, empty at the root
        private readonly int _tokenIndex; // the token in that list whose slots come next

        public LatexRenderContext(ScopeContext? activeScope, bool emitAddresses, bool displayFractions)
            : this(activeScope, emitAddresses, displayFractions, "", 0) { }

        private LatexRenderContext(ScopeContext? activeScope, bool emitAddresses, bool displayFractions,
            string path, int tokenIndex)
        {
            ActiveScope = activeScope;
            EmitAddresses = emitAddresses;
            DisplayFractions = displayFractions;
            _path = path;
            _tokenIndex = tokenIndex;
        }

        // remembers which token of the current list is being rendered, so its slots can name themselves
        public LatexRenderContext ForToken(int tokenIndex)
        {
            return new LatexRenderContext(ActiveScope, EmitAddresses, DisplayFractions, _path, tokenIndex);
        }

        // descends into one slot of that token:
        // the formula, token 2, slot 1 → 2.1
        // list 2.1, token 0, slot 1    → 2.1/0.1
        public LatexRenderContext Slot(int slotIndex)
        {
            string step = $"{_tokenIndex}.{slotIndex}";
            string path = _path.Length == 0 ? step : $"{_path}/{step}";

            return new LatexRenderContext(ActiveScope, EmitAddresses, DisplayFractions, path, 0);
        }

        // the address of one place of the caret in the list being rendered:
        // list 2.1, place 0 → 2.1@0
        public string Address(int cursorIndex)
        {
            return $"{_path}@{cursorIndex}";
        }
    }


    // one node of the formula, which is a tree:
    // - a plain MathToken: a leaf with its own text (a digit, an operator or a bracket)
    // - a structure (FractionToken, PowerToken, ...): a branch with a token list per slot
    // - any other subclass (ConstantToken, AnsToken, ...): a leaf that knows more than its text
    //
    // ToLatex writes the LaTeX the tests read; the display draws the tokens themselves
    // (the LaTeX in the comments below leaves out the \htmlClass and the \mathord around every token)
    public class MathToken
    {
        public TokenType Type { get; set; }
        public string Value { get; set; }
        public SeededValue? Seed { get; set; } // set on the digits a shown result is carried on as

        public MathToken(TokenType type, string value = "")
        {
            Type = type;
            Value = value;
        }

        public virtual string ToLatex(LatexRenderContext context) { return Value; }
    }

    // the full value behind the digits a shown result is carried on as:
    // 1÷3 → 0.333333333333, and ×3 after it → 1, not 0.999999999999
    //
    // every digit of the run shares one;
    // the evaluator reads it while the run is exactly those digits;
    // an edit makes the run read as typed
    // (the magnitude only, since a minus is a token of its own)
    // (the exact value rides along, so √2 stays √2)
    public sealed class SeededValue
    {
        public MathValue Magnitude { get; }
        public int DigitCount { get; }

        public SeededValue(MathValue magnitude, int digitCount)
        {
            Magnitude = magnitude;
            DigitCount = digitCount;
        }
    }


    // pi and e, with their value and symbol
    public class ConstantToken : MathToken
    {
        public double NumericValue { get; }
        public ExactValue? Exact { get; } // π has one and e has none, which keeps e out of every exact form

        private readonly string _latex;

        public ConstantToken(string name) : base(TokenType.Constant, name)
        {
            switch (name)
            {
                case "pi":
                    NumericValue = Math.PI;
                    Exact = ExactValue.Pi;
                    _latex = "\\pi";
                    break;

                case "e":
                    NumericValue = Math.E;
                    _latex = "e";
                    break;

                default:
                    NumericValue = 0;
                    _latex = name;
                    break;
            }
        }

        public override string ToLatex(LatexRenderContext context) { return _latex; }
    }

    // the previous result as a token, so its full value survives, not only the twelve digits shown:
    // 1÷3, then Ans×3 → 1, not 0.999999999999
    public class AnsToken : MathToken
    {
        public AnsToken() : base(TokenType.Answer, "Ans") { }

        public override string ToLatex(LatexRenderContext context) { return "\\text{Ans}"; }
    }

    // Ran#, a new random number on every evaluation
    public class RandomToken : MathToken
    {
        public RandomToken() : base(TokenType.Random, "Ran#") { }

        public override string ToLatex(LatexRenderContext context) { return "\\text{Ran\\#}"; }
    }

    // x, the variable a calculus structure runs over; 0 anywhere else, as an empty variable on a Casio:
    // Σ(x) from 1 to 3 = 6
    // 2x               = 0
    public class VariableToken : MathToken
    {
        public VariableToken() : base(TokenType.Variable, "x") { }

        public override string ToLatex(LatexRenderContext context) { return "x"; }
    }

    // the period of a recurring decimal, drawn under a bar; only in a result:
    // 1÷3 → 0.3 with the bar over the 3
    public class RecurringToken : MathToken
    {
        public RecurringToken(string digits) : base(TokenType.Recurring, digits) { }

        public override string ToLatex(LatexRenderContext context) { return $"\\overline{{{Value}}}"; }
    }

    // a sign behind its operand: x!, the reciprocal, percent, a decimal prefix or a °′″ marker:
    // 5!    = 120
    // 5⁻¹   = 1/5
    // 50%   = 1/2
    // 5k    = 5000
    // 2°30′ = 2.5
    // (the reciprocal is a bare raised −1, as a Casio prints it)
    public class PostfixToken : MathToken
    {
        // the three °′″ markers, with the divisor of the number in front and the sign; in writing order:
        // 2°30′ = 2÷1 + 30÷60 = 2.5
        private static readonly Dictionary<string, (int Divisor, string Symbol, string Latex)> SexagesimalMarkers =
            new Dictionary<string, (int Divisor, string Symbol, string Latex)>
            {
                ["degrees"] = (1, "°", "{}^{\\circ}"),
                ["minutes"] = (60, "′", "{}'"),
                ["seconds"] = (3600, "″", "{}''")
            };

        // the decimal prefixes by name, with their power of ten and symbol;
        // a prefix binds as tightly as the ! of 5!:
        // 5k    = 5×10³ = 5000
        // 6k÷2k = 6000÷2000 = 3
        // (exa stays in, since an E never stands for the exponent here)
        private static readonly Dictionary<string, (int Exponent, string Symbol)> Prefixes =
            new Dictionary<string, (int Exponent, string Symbol)>
            {
                ["femto"] = (-15, "f"),
                ["pico"] = (-12, "p"),
                ["nano"] = (-9, "n"),
                ["micro"] = (-6, "μ"),
                ["milli"] = (-3, "m"),
                ["kilo"] = (3, "k"),
                ["mega"] = (6, "M"),
                ["giga"] = (9, "G"),
                ["tera"] = (12, "T"),
                ["peta"] = (15, "P"),
                ["exa"] = (18, "E")
            };

        private readonly string _latex;

        public string Symbol { get; } // what the display draws behind the operand (k for kilo); not read for the reciprocal

        public PostfixToken(string kind) : base(TokenType.Postfix, kind)
        {
            Symbol = kind;

            switch (kind)
            {
                case "!":
                    _latex = "!";
                    break;

                case "inv":
                    _latex = "{}^{-1}";
                    break;

                case "%":
                    _latex = "\\%";
                    break;

                default:
                    _latex = kind;

                    if (Prefixes.TryGetValue(kind, out (int Exponent, string Symbol) prefix))
                    {
                        Symbol = prefix.Symbol;
                        _latex = kind == "micro" ? "\\mu" : $"\\mathrm{{{prefix.Symbol}}}";
                    }

                    if (SexagesimalMarkers.TryGetValue(kind, out (int Divisor, string Symbol, string Latex) marker))
                    {
                        Symbol = marker.Symbol;
                        _latex = marker.Latex;
                    }
                    break;
            }
        }

        // what the number in front of a °′″ marker is divided by; null for any other postfix:
        // minutes → 60
        // %       → null
        public static int? SexagesimalDivisor(string kind)
        {
            return SexagesimalMarkers.TryGetValue(kind, out (int Divisor, string Symbol, string Latex) marker) ? marker.Divisor : null;
        }

        // the power of ten a prefix multiplies by; null for any other postfix:
        // kilo → 3
        // %    → null
        public static int? PrefixExponent(string kind)
        {
            return Prefixes.TryGetValue(kind, out (int Exponent, string Symbol) prefix) ? prefix.Exponent : null;
        }

        // the prefix that stands for a power of ten; null where there is none:
        // 3 → kilo
        // 4 → null
        public static string? PrefixFor(int exponent)
        {
            foreach (KeyValuePair<string, (int Exponent, string Symbol)> prefix in Prefixes)
            {
                if (prefix.Value.Exponent == exponent) return prefix.Key;
            }

            return null;
        }

        public override string ToLatex(LatexRenderContext context) { return _latex; }
    }

    // how a function is drawn:
    // - Named: a name in front of a pair of brackets, sin(x)
    // - Bars: the absolute value, |x|
    // - Floor: ⌊x⌋
    // - Ceiling: ⌈x⌉
    public enum FunctionShape
    {
        Named,
        Bars,
        Floor,
        Ceiling
    }

    // a function with its arguments in brackets, sin(x) or GCD(12, 18):
    // the trigonometric and hyperbolic functions, ln and the named functions of the panels
    //
    // - Value: the name the evaluator switches on (arcsin)
    // - DisplayName and IsInverse: the name as drawn (sin⁻¹)
    // (one argument or two, fixed by the name)
    // (the separator is drawn, so no comma key is needed)
    public class FunctionToken : MathToken
    {
        public IReadOnlyList<List<MathToken>> Arguments { get; }
        public List<MathToken> ParameterTokens => Arguments[0]; // the first argument, for most functions the only one

        // ToLatex and the layout both read these, so they agree on how a function is drawn
        public string DisplayName { get; } // the name in front of the bracket
        public bool IsInverse { get; } // a raised −1 stands behind the name
        public FunctionShape Shape { get; } // the name with brackets, or a pair of delimiters in its place

        // the names LaTeX has a command for; everything else goes through \operatorname:
        // sec  → \sec
        // sech → \operatorname{sech}
        private static readonly HashSet<string> LatexCommands = new HashSet<string>
        {
            "sin", "cos", "tan", "cot", "sec", "csc", "sinh", "cosh", "tanh", "coth", "ln"
        };

        public FunctionToken(string functionName) : base(TokenType.SimpleFunction, functionName)
        {
            (DisplayName, IsInverse) = NameOf(functionName);
            Shape = ShapeOf(functionName);

            List<MathToken>[] arguments = new List<MathToken>[ArgumentCount(functionName)];
            for (int index = 0; index < arguments.Length; index++) arguments[index] = new List<MathToken>();

            Arguments = arguments;
        }

        // the name as drawn, and whether a raised −1 stands behind it;
        // every function is spelled as on a Casio:
        // arcsin → sin, true
        // ranint → RanInt#, false
        // ln     → ln, false
        private static (string Name, bool Inverse) NameOf(string functionName)
        {
            return functionName switch
            {
                "arcsin" => ("sin", true),
                "arccos" => ("cos", true),
                "arctan" => ("tan", true),
                "arcsec" => ("sec", true),
                "arccsc" => ("csc", true),
                "arccot" => ("cot", true),
                "arsinh" => ("sinh", true),
                "arcosh" => ("cosh", true),
                "artanh" => ("tanh", true),
                "arsech" => ("sech", true),
                "arcsch" => ("csch", true),
                "arcoth" => ("coth", true),
                "int" => ("Int", false),
                "intg" => ("Intg", false),
                "gcd" => ("GCD", false),
                "lcm" => ("LCM", false),
                "ranint" => ("RanInt#", false),
                "rndfix" => ("RndFix", false),
                "rnd" => ("Rnd", false),
                "pol" => ("Pol", false),
                "rec" => ("Rec", false),
                _ => (functionName, false)
            };
        }

        // abs, floor and ceil are pairs of delimiters, every other function has a name:
        // abs → |x|
        // sin → sin(x)
        // (the pairs are FunctionTokens too, so the arrow keys and the delete key treat |x| like sin(x))
        private static FunctionShape ShapeOf(string functionName)
        {
            return functionName switch
            {
                "abs" => FunctionShape.Bars,
                "floor" => FunctionShape.Floor,
                "ceil" => FunctionShape.Ceiling,
                _ => FunctionShape.Named
            };
        }

        private static int ArgumentCount(string functionName)
        {
            return functionName switch
            {
                "gcd" or "lcm" or "ranint" or "rndfix" or "pol" or "rec" => 2,
                _ => 1
            };
        }

        public override string ToLatex(LatexRenderContext context)
        {
            string[] slots = new string[Arguments.Count];
            for (int index = 0; index < slots.Length; index++)
            {
                slots[index] = LatexHelper.GetSlotLatex(Arguments[index], context, index);
            }

            string innerLatex = string.Join(",", slots);

            switch (Shape)
            {
                case FunctionShape.Bars:
                    return LatexHelper.Tagged("m-func", $"\\left|{innerLatex}\\right|");

                case FunctionShape.Floor:
                    return LatexHelper.Tagged("m-func", $"\\left\\lfloor{innerLatex}\\right\\rfloor");

                case FunctionShape.Ceiling:
                    return LatexHelper.Tagged("m-func", $"\\left\\lceil{innerLatex}\\right\\rceil");
            }

            string command = LatexCommands.Contains(DisplayName)
                ? DisplayName
                : $"operatorname{{{DisplayName.Replace("#", "\\#")}}}";

            string raised = IsInverse ? "^{-1}" : "";

            return LatexHelper.Tagged("m-func", $"\\{command}{raised}({innerLatex})");
        }
    }

    // a power:
    // 10³ → {10}^{3}
    public class PowerToken : MathToken
    {
        public List<MathToken> BaseTokens { get; set; } = new List<MathToken>();
        public List<MathToken> ExponentTokens { get; } = new List<MathToken>();

        public PowerToken() : base(TokenType.Power) { }

        public override string ToLatex(LatexRenderContext context)
        {
            string baseStr = LatexHelper.GetSlotLatex(BaseTokens, context, 0);
            string expStr = LatexHelper.GetSlotLatex(ExponentTokens, context, 1);

            // puts the base in braces, since ^ raises only the single atom in front of it:
            // 10³ → {10}^{3}, not 10^{3}
            return LatexHelper.Tagged("m-pow", $"{{{baseStr}}}^{{{expStr}}}");
        }
    }

    // a root; an empty index means a plain square root, not a slot still to be filled:
    // √9 → \sqrt{9}
    // ∛8 → \sqrt[3]{8}
    public class RootToken : MathToken
    {
        public List<MathToken> IndexTokens { get; } = new List<MathToken>();
        public List<MathToken> RadicandTokens { get; } = new List<MathToken>();

        public RootToken() : base(TokenType.Root) { }

        public override string ToLatex(LatexRenderContext context)
        {
            string radStr = LatexHelper.GetSlotLatex(RadicandTokens, context, 1);

            // an empty index gets no box; a caret in it is still drawn
            string indexStr = LatexHelper.GetListLatex(IndexTokens, context.Slot(0));
            if (indexStr.Length > 0) return LatexHelper.Tagged("m-root", $"\\sqrt[{indexStr}]{{{radStr}}}");

            return LatexHelper.Tagged("m-root", $"\\sqrt{{{radStr}}}");
        }
    }

    // a logarithm:
    // log₂(8)  → \log_{2}(8)
    // log(100) → \log(100)
    public class LogarithmToken : MathToken
    {
        public List<MathToken> BaseTokens { get; } = new List<MathToken>();
        public List<MathToken> ParameterTokens { get; } = new List<MathToken>();

        public LogarithmToken() : base(TokenType.Logarithm) { }

        public override string ToLatex(LatexRenderContext context)
        {
            string paramStr = LatexHelper.GetSlotLatex(ParameterTokens, context, 1);

            // an empty base stands for 10, so its slot shows no box:
            // log(100) = 2
            string baseStr = LatexHelper.GetListLatex(BaseTokens, context.Slot(0));
            if (baseStr.Length > 0) return LatexHelper.Tagged("m-log", $"\\log_{{{baseStr}}}({paramStr})");

            return LatexHelper.Tagged("m-log", $"\\log({paramStr})");
        }
    }

    // a fraction:
    // 1/2 → \frac{1}{2}
    public class FractionToken : MathToken
    {
        public List<MathToken> NumeratorTokens { get; } = new List<MathToken>();
        public List<MathToken> DenominatorTokens { get; } = new List<MathToken>();

        public FractionToken() : base(TokenType.Fraction) { }

        public override string ToLatex(LatexRenderContext context)
        {
            string numStr = LatexHelper.GetSlotLatex(NumeratorTokens, context, 0);
            string denStr = LatexHelper.GetSlotLatex(DenominatorTokens, context, 1);

            // dfrac keeps both halves at full text size and takes the wide display clearances with it
            string command = context.DisplayFractions ? "dfrac" : "frac";

            return LatexHelper.Tagged("m-frac", $"\\{command}{{{numStr}}}{{{denStr}}}");
        }
    }

    // a mixed fraction: whole part, numerator and denominator in one token:
    // 2 1/3 = 2+1/3 = 7/3
    // 2 1/3 → {2}\frac{1}{3}
    //
    // the whole part has a slot of its own, since a number before a plain fraction reads as their product:
    // 2(1/3) = 2×1/3 = 2/3
    public class MixedFractionToken : MathToken
    {
        public List<MathToken> WholeTokens { get; } = new List<MathToken>();
        public List<MathToken> NumeratorTokens { get; } = new List<MathToken>();
        public List<MathToken> DenominatorTokens { get; } = new List<MathToken>();

        public MixedFractionToken() : base(TokenType.MixedFraction) { }

        public override string ToLatex(LatexRenderContext context)
        {
            string wholeStr = LatexHelper.GetSlotLatex(WholeTokens, context, 0);
            string numStr = LatexHelper.GetSlotLatex(NumeratorTokens, context, 1);
            string denStr = LatexHelper.GetSlotLatex(DenominatorTokens, context, 2);

            string command = context.DisplayFractions ? "dfrac" : "frac";

            return LatexHelper.Tagged("m-mixed", $"{{{wholeStr}}}\\{command}{{{numStr}}}{{{denStr}}}");
        }
    }


    // the three structures that run x from a lower bound to an upper one
    public enum LargeOperatorKind
    {
        Sum,
        Product,
        Integral
    }

    // Σ, Π and the integral: a lower bound, an upper bound, and the body x runs through:
    // Σ(x) from 1 to 3   = 1+2+3 = 6
    // Π(x) from 1 to 5   = 1×2×3×4×5 = 120
    // ∫ x dx from 0 to 1 = 1/2
    //
    // the caret walks them lower bound, upper bound, body, as drawn
    // (a deliberate difference to the Casio, which starts with the body of a Σ)
    public class LargeOperatorToken : MathToken
    {
        public LargeOperatorKind Kind { get; }

        public List<MathToken> LowerTokens { get; } = new List<MathToken>();
        public List<MathToken> UpperTokens { get; } = new List<MathToken>();
        public List<MathToken> BodyTokens { get; } = new List<MathToken>();

        public LargeOperatorToken(LargeOperatorKind kind) : base(TokenType.LargeOperator, kind.ToString())
        {
            Kind = kind;
        }

        public override string ToLatex(LatexRenderContext context)
        {
            string lowerStr = LatexHelper.GetSlotLatex(LowerTokens, context, 0);
            string upperStr = LatexHelper.GetSlotLatex(UpperTokens, context, 1);
            string bodyStr = LatexHelper.GetSlotLatex(BodyTokens, context, 2);

            if (Kind == LargeOperatorKind.Integral)
            {
                return LatexHelper.Tagged("m-int", $"\\int_{{{lowerStr}}}^{{{upperStr}}}{bodyStr}\\,dx");
            }

            string command = Kind == LargeOperatorKind.Sum ? "sum" : "prod";

            return LatexHelper.Tagged("m-series", $"\\{command}_{{x={lowerStr}}}^{{{upperStr}}}({bodyStr})");
        }
    }

    // the derivative of a function of x at one point:
    // d/dx(x²) at x=3 = 6
    // (drawn as d/dx, the function in brackets, a bar and the point at its bottom right)
    public class DerivativeToken : MathToken
    {
        public List<MathToken> FunctionTokens { get; } = new List<MathToken>();
        public List<MathToken> PointTokens { get; } = new List<MathToken>();

        public DerivativeToken() : base(TokenType.Derivative) { }

        public override string ToLatex(LatexRenderContext context)
        {
            string functionStr = LatexHelper.GetSlotLatex(FunctionTokens, context, 0);
            string pointStr = LatexHelper.GetSlotLatex(PointTokens, context, 1);

            return LatexHelper.Tagged("m-deriv", $"\\frac{{d}}{{dx}}({functionStr})\\Big|_{{x={pointStr}}}");
        }
    }


    // walks a token list and concatenates the LaTeX of every node, recursing through the ToLatex overrides
    // (the caret is drawn here, in the one list ActiveScope names)
    public static class LatexHelper
    {
        // the caret, an anchor of no size
        // (an empty slot has its height from its box, see GetSlotLatex)
        public const string CursorLatex = "\\htmlClass{cursor}{\\rule{0em}{0em}}";

        private const string EmptySlotLatex = "\\square"; // the box a Casio shows for a slot that still has to be filled

        // wraps a whole structure or an operator in a class, never a slot:
        // + → \htmlClass{m-op}{+}
        public static string Tagged(string cssClass, string latex)
        {
            return $"\\htmlClass{{{cssClass}}}{{{latex}}}";
        }

        // makes a token an ordinary atom, so LaTeX adds no spacing of its own between two tokens:
        // 7 → \mathord{7}
        public static string Atomic(string latex)
        {
            return $"\\mathord{{{latex}}}";
        }

        // an operator, tagged as one:
        // \times → \mathord{\htmlClass{m-op}{\times}}
        public static string TaggedOperator(string symbol)
        {
            return Atomic(Tagged("m-op", symbol));
        }

        public static string GetListLatex(List<MathToken> tokens, LatexRenderContext context)
        {
            ScopeContext? activeScope = context.ActiveScope;
            bool isActiveList = activeScope != null && ReferenceEquals(tokens, activeScope.Tokens);

            string latex = "";
            for (int i = 0; i < tokens.Count; i++)
            {
                if (isActiveList && i == activeScope!.CursorIndex) latex += CursorLatex;

                MathToken currentToken = tokens[i];
                string tokenLatex;

                // writes an operator as its math symbol; one without a symbol of its own stays as it is:
                // *  → \cdot
                // ÷R → \div\mathrm{R}
                // +  → +
                if (currentToken.Type == TokenType.Operator)
                {
                    string symbol = currentToken.Value switch
                    {
                        "*" => "\\cdot",
                        "/" => "\\div",
                        "÷R" => "\\div\\mathrm{R}",
                        _ => currentToken.Value
                    };

                    tokenLatex = Tagged("m-op", symbol);
                }
                else
                {
                    tokenLatex = currentToken.ToLatex(context.ForToken(i));
                }

                latex += Addressed(Atomic(tokenLatex), context, i);
            }

            if (isActiveList && activeScope!.CursorIndex >= tokens.Count) latex += CursorLatex;
            return latex;
        }

        // tags a token with the address of the place in front of it, while EmitAddresses is on:
        // 7 → \htmlData{p=@0}{7}
        private static string Addressed(string latex, LatexRenderContext context, int cursorIndex)
        {
            if (!context.EmitAddresses) return latex;

            return $"\\htmlData{{p={context.Address(cursorIndex)}}}{{{latex}}}";
        }

        // a slot of a structure;
        // an empty one shows a box, and a caret in it stands beside the box:
        // √ without a radicand → \sqrt{\square}
        public static string GetSlotLatex(List<MathToken> tokens, LatexRenderContext context, int slotIndex)
        {
            LatexRenderContext slotContext = context.Slot(slotIndex);

            string latex = GetListLatex(tokens, slotContext);
            if (tokens.Count > 0) return latex;

            // gives the box the address of the one place inside the slot
            return latex + Addressed(EmptySlotLatex, slotContext, 0);
        }
    }


    // a deep copy of a token list, for what has to outlive an edit of the formula:
    // the calculation line, a history entry, and a history entry put back into the formula
    // (the copied digits share the SeededValue of the original)
    //
    // one switch rather than a virtual per token, so a new subclass without a case throws here
    public static class MathTokenCloner
    {
        public static List<MathToken> CloneList(IReadOnlyList<MathToken> tokens)
        {
            List<MathToken> copy = new List<MathToken>(tokens.Count);
            foreach (MathToken token in tokens) copy.Add(Clone(token));

            return copy;
        }

        public static MathToken Clone(MathToken token)
        {
            switch (token)
            {
                case FractionToken fraction:
                    FractionToken fractionCopy = new FractionToken();
                    fractionCopy.NumeratorTokens.AddRange(CloneList(fraction.NumeratorTokens));
                    fractionCopy.DenominatorTokens.AddRange(CloneList(fraction.DenominatorTokens));
                    return fractionCopy;

                case MixedFractionToken mixed:
                    MixedFractionToken mixedCopy = new MixedFractionToken();
                    mixedCopy.WholeTokens.AddRange(CloneList(mixed.WholeTokens));
                    mixedCopy.NumeratorTokens.AddRange(CloneList(mixed.NumeratorTokens));
                    mixedCopy.DenominatorTokens.AddRange(CloneList(mixed.DenominatorTokens));
                    return mixedCopy;

                case PowerToken power:
                    PowerToken powerCopy = new PowerToken();
                    powerCopy.BaseTokens.AddRange(CloneList(power.BaseTokens));
                    powerCopy.ExponentTokens.AddRange(CloneList(power.ExponentTokens));
                    return powerCopy;

                case RootToken root:
                    RootToken rootCopy = new RootToken();
                    rootCopy.IndexTokens.AddRange(CloneList(root.IndexTokens));
                    rootCopy.RadicandTokens.AddRange(CloneList(root.RadicandTokens));
                    return rootCopy;

                case LogarithmToken logarithm:
                    LogarithmToken logarithmCopy = new LogarithmToken();
                    logarithmCopy.BaseTokens.AddRange(CloneList(logarithm.BaseTokens));
                    logarithmCopy.ParameterTokens.AddRange(CloneList(logarithm.ParameterTokens));
                    return logarithmCopy;

                case FunctionToken function:
                    FunctionToken functionCopy = new FunctionToken(function.Value);
                    for (int index = 0; index < function.Arguments.Count; index++)
                    {
                        functionCopy.Arguments[index].AddRange(CloneList(function.Arguments[index]));
                    }
                    return functionCopy;

                case LargeOperatorToken largeOperator:
                    LargeOperatorToken largeOperatorCopy = new LargeOperatorToken(largeOperator.Kind);
                    largeOperatorCopy.LowerTokens.AddRange(CloneList(largeOperator.LowerTokens));
                    largeOperatorCopy.UpperTokens.AddRange(CloneList(largeOperator.UpperTokens));
                    largeOperatorCopy.BodyTokens.AddRange(CloneList(largeOperator.BodyTokens));
                    return largeOperatorCopy;

                case DerivativeToken derivative:
                    DerivativeToken derivativeCopy = new DerivativeToken();
                    derivativeCopy.FunctionTokens.AddRange(CloneList(derivative.FunctionTokens));
                    derivativeCopy.PointTokens.AddRange(CloneList(derivative.PointTokens));
                    return derivativeCopy;

                // the leaves rebuild from their name, which fills their private fields
                case ConstantToken constant: return new ConstantToken(constant.Value);
                case PostfixToken postfix: return new PostfixToken(postfix.Value);
                case AnsToken: return new AnsToken();
                case RandomToken: return new RandomToken();
                case VariableToken: return new VariableToken();
                case RecurringToken recurring: return new RecurringToken(recurring.Value);
            }

            if (token.GetType() != typeof(MathToken))
            {
                throw new NotSupportedException($"no clone for {token.GetType().Name}");
            }

            return new MathToken(token.Type, token.Value) { Seed = token.Seed };
        }
    }
}
