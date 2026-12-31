using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace FluentMath.Models
{
    // the formula as plain text:
    // what the display shows, written on one line for the clipboard
    //
    // a slot of more than one piece goes in brackets, so the text reads as the display does
    // (what PasteReader reads pastes back in: numbers, arithmetic signs, brackets, ^, √, !, % and π)
    // (a named function is text only)
    public static class FormulaText
    {
        // an empty slot, the box of the display
        private const string EmptySlot = "□";

        public static string Write(IReadOnlyList<MathToken> tokens, string decimalMark)
        {
            Writer writer = new Writer(decimalMark);
            return writer.List(tokens);
        }

        private sealed class Writer
        {
            private readonly string _mark;
            private readonly string _separator; // between two arguments; never the decimal mark

            public Writer(string decimalMark)
            {
                _mark = decimalMark;
                _separator = decimalMark == "," ? "; " : ", ";
            }

            public string List(IReadOnlyList<MathToken> tokens)
            {
                StringBuilder text = new StringBuilder();

                foreach (MathToken token in tokens)
                {
                    // puts a fraction among other pieces in brackets, so its slash does not read into its neighbours
                    string piece = Token(token);
                    if (token is FractionToken && tokens.Count > 1) piece = "(" + piece + ")";

                    text.Append(piece);
                }

                return text.ToString();
            }

            // a slot as one piece: bare when it is one already, bracketed when it is several
            private string Slot(IReadOnlyList<MathToken> tokens)
            {
                if (tokens.Count == 0) return EmptySlot;

                string text = List(tokens);
                return IsOnePiece(tokens) ? text : "(" + text + ")";
            }

            private static bool IsOnePiece(IReadOnlyList<MathToken> tokens)
            {
                if (tokens.All(token => token.Type == TokenType.Number || token.Type == TokenType.Recurring)) return true;
                if (tokens.Count != 1) return false;

                return tokens[0].Type is TokenType.Constant or TokenType.Answer or TokenType.Random
                    or TokenType.Variable or TokenType.SimpleFunction or TokenType.Logarithm;
            }

            private string Token(MathToken token)
            {
                switch (token)
                {
                    case ConstantToken constant:
                        return constant.Value == "pi" ? "π" : constant.Value;

                    case AnsToken:
                        return "Ans";

                    case RandomToken:
                        return "Ran#";

                    case VariableToken:
                        return "x";

                    case RecurringToken recurring:
                        // the bar over the repeating digits, as a combining overline on each
                        return string.Concat(recurring.Value.Select(digit => digit + "\u0305"));

                    case PostfixToken postfix:
                        return postfix.Value == "inv" ? "⁻¹" : postfix.Symbol;

                    case FunctionToken function:
                        return Function(function);

                    case PowerToken power:
                        return Slot(power.BaseTokens) + "^" + Slot(power.ExponentTokens);

                    case RootToken root:
                        if (root.IndexTokens.Count == 0) return "√" + Slot(root.RadicandTokens);
                        return "root(" + List(root.IndexTokens) + _separator + List(root.RadicandTokens) + ")";

                    case LogarithmToken logarithm:
                        string logBase = logarithm.BaseTokens.Count == 0 ? "" : "_" + Slot(logarithm.BaseTokens);
                        return "log" + logBase + "(" + Argument(logarithm.ParameterTokens) + ")";

                    case FractionToken fraction:
                        return Slot(fraction.NumeratorTokens) + "/" + Slot(fraction.DenominatorTokens);

                    case MixedFractionToken mixed:
                        return "(" + Slot(mixed.WholeTokens) + "+" + Slot(mixed.NumeratorTokens) + "/"
                            + Slot(mixed.DenominatorTokens) + ")";

                    case LargeOperatorToken large:
                        return LargeOperator(large);

                    case DerivativeToken derivative:
                        return "d/dx(" + Argument(derivative.FunctionTokens) + ")|x=" + Slot(derivative.PointTokens);
                }

                return token.Type switch
                {
                    TokenType.Number => token.Value == "." ? _mark : token.Value,
                    TokenType.Operator => Operator(token.Value),
                    _ => token.Value // the brackets
                };
            }

            private static string Operator(string sign)
            {
                return sign switch
                {
                    "*" => "×",
                    "/" => "÷",
                    _ => sign // + and -, ÷R, and the P and C of nPr and nCr
                };
            }

            private string Function(FunctionToken function)
            {
                string arguments = string.Join(_separator, function.Arguments.Select(Argument));

                return function.Shape switch
                {
                    FunctionShape.Bars => "|" + arguments + "|",
                    FunctionShape.Floor => "⌊" + arguments + "⌋",
                    FunctionShape.Ceiling => "⌈" + arguments + "⌉",
                    _ => function.DisplayName + (function.IsInverse ? "⁻¹" : "") + "(" + arguments + ")"
                };
            }

            private string LargeOperator(LargeOperatorToken large)
            {
                string range = Argument(large.LowerTokens) + ".." + Argument(large.UpperTokens);
                string body = Argument(large.BodyTokens);

                return large.Kind switch
                {
                    LargeOperatorKind.Sum => "Σ[x=" + range + "](" + body + ")",
                    LargeOperatorKind.Product => "Π[x=" + range + "](" + body + ")",
                    _ => "∫[" + range + "](" + body + ")dx"
                };
            }

            // a slot the caller writes brackets or bars around, so it gets none of its own
            private string Argument(List<MathToken> tokens)
            {
                return tokens.Count == 0 ? EmptySlot : List(tokens);
            }
        }
    }
}
