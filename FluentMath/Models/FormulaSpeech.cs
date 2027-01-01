using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace FluentMath.Models
{
    // the spoken formula:
    // puts a formula and a move of the caret into words for a screen reader
    //
    // - a slot of one piece: spoken bare
    // - a slot of several pieces: closed with "end ...", so the listener hears where the slot stops
    // - a structure with more behind it: closed with a comma
    //
    // √9      → "square root of 9"
    // √(9+16) → "square root of 9 plus 16, end root"
    // (1/2)+3 → "1 over 2, plus 3"
    public static class FormulaSpeech
    {
        private const string EmptySlot = "empty";

        public static string Speak(IReadOnlyList<MathToken> tokens, string decimalMark)
        {
            if (tokens.Count == 0) return "0";

            Speaker speaker = new Speaker(decimalMark);
            return speaker.List(tokens);
        }


        // === caret ===

        // what to say when the caret moved from one token list to another; null when there is nothing to tell:
        // from the numerator of 1/2 down → "in the denominator"
        // out of 1/2 to the right        → "after the fraction"
        // (from is null after a result)
        // (the lists are compared by reference, which tells two empty slots apart)
        public static string? CaretMove(IReadOnlyList<MathToken> root, IReadOnlyList<MathToken>? from,
            IReadOnlyList<MathToken> to, int index)
        {
            if (ReferenceEquals(from, to)) return null;

            // out of a slot: where the caret stands against the structure it left
            if (from != null && Path(to, from) is MathToken left)
            {
                int position = IndexOf(to, left);
                if (index == position + 1) return "after the " + KindOf(left);
                if (index == position) return "before the " + KindOf(left);
            }

            // into a slot: the name of the slot
            // (the root list of the formula is no slot, so a caret there says nothing)
            if (Owner(root, to) is not (MathToken owner, int slot)) return null;
            return SlotPhrase(owner, slot);
        }

        // the token of the list outer whose slots hold the list inner, at any depth; null without one
        private static MathToken? Path(IReadOnlyList<MathToken> outer, IReadOnlyList<MathToken> inner)
        {
            foreach (MathToken token in outer)
            {
                foreach ((List<MathToken> slot, _) in Slots(token))
                {
                    if (ReferenceEquals(slot, inner) || Path(slot, inner) != null) return token;
                }
            }
            return null;
        }

        private static (MathToken, int)? Owner(IReadOnlyList<MathToken> tokens, IReadOnlyList<MathToken> list)
        {
            foreach (MathToken token in tokens)
            {
                List<(List<MathToken> Tokens, string Name)> slots = Slots(token);
                for (int index = 0; index < slots.Count; index++)
                {
                    if (ReferenceEquals(slots[index].Tokens, list)) return (token, index);
                    if (Owner(slots[index].Tokens, list) is (MathToken, int) found) return found;
                }
            }
            return null;
        }

        private static int IndexOf(IReadOnlyList<MathToken> tokens, MathToken token)
        {
            for (int index = 0; index < tokens.Count; index++)
            {
                if (ReferenceEquals(tokens[index], token)) return index;
            }
            return -1;
        }

        private static string SlotPhrase(MathToken owner, int slot)
        {
            if (owner is RootToken && slot == 1) return "under the root";
            if (owner is FunctionToken function)
            {
                string name = FunctionName(function);
                return function.Arguments.Count == 1 ? $"in the {name}" : $"in argument {slot + 1} of the {name}";
            }

            return "in the " + Slots(owner)[slot].Name;
        }

        // the slots of a token in the order the input manager walks them, each with its spoken name
        private static List<(List<MathToken> Tokens, string Name)> Slots(MathToken token)
        {
            return token switch
            {
                FractionToken fraction => new() { (fraction.NumeratorTokens, "numerator"), (fraction.DenominatorTokens, "denominator") },
                MixedFractionToken mixed => new()
                {
                    (mixed.WholeTokens, "whole part"), (mixed.NumeratorTokens, "numerator"), (mixed.DenominatorTokens, "denominator")
                },
                PowerToken power => new() { (power.BaseTokens, "base"), (power.ExponentTokens, "exponent") },
                RootToken root => new() { (root.IndexTokens, "root index"), (root.RadicandTokens, "radicand") },
                LogarithmToken log => new() { (log.BaseTokens, "logarithm base"), (log.ParameterTokens, "logarithm") },
                FunctionToken function => function.Arguments.Select(argument => (argument, "argument")).ToList(),
                LargeOperatorToken large => new()
                {
                    (large.LowerTokens, "lower bound"), (large.UpperTokens, "upper bound"), (large.BodyTokens, "body")
                },
                DerivativeToken derivative => new() { (derivative.FunctionTokens, "function"), (derivative.PointTokens, "point") },
                _ => new()
            };
        }

        private static string KindOf(MathToken token)
        {
            return token switch
            {
                FractionToken => "fraction",
                MixedFractionToken => "mixed fraction",
                PowerToken => "power",
                RootToken => "root",
                LogarithmToken => "logarithm",
                FunctionToken function => FunctionName(function),
                LargeOperatorToken { Kind: LargeOperatorKind.Sum } => "sum",
                LargeOperatorToken { Kind: LargeOperatorKind.Product } => "product",
                LargeOperatorToken => "integral",
                DerivativeToken => "derivative",
                _ => "structure"
            };
        }

        // the name the evaluator knows a function by, as words
        private static string FunctionName(FunctionToken function)
        {
            return function.Value switch
            {
                "sin" => "sine",
                "cos" => "cosine",
                "tan" => "tangent",
                "sec" => "secant",
                "csc" => "cosecant",
                "cot" => "cotangent",
                "arcsin" => "inverse sine",
                "arccos" => "inverse cosine",
                "arctan" => "inverse tangent",
                "arcsec" => "inverse secant",
                "arccsc" => "inverse cosecant",
                "arccot" => "inverse cotangent",
                "sinh" => "hyperbolic sine",
                "cosh" => "hyperbolic cosine",
                "tanh" => "hyperbolic tangent",
                "sech" => "hyperbolic secant",
                "csch" => "hyperbolic cosecant",
                "coth" => "hyperbolic cotangent",
                "arsinh" => "inverse hyperbolic sine",
                "arcosh" => "inverse hyperbolic cosine",
                "artanh" => "inverse hyperbolic tangent",
                "arsech" => "inverse hyperbolic secant",
                "arcsch" => "inverse hyperbolic cosecant",
                "arcoth" => "inverse hyperbolic cotangent",
                "ln" => "natural logarithm",
                "abs" => "absolute value",
                "floor" => "floor",
                "ceil" => "ceiling",
                "int" => "integer part",
                "intg" => "greatest integer",
                "gcd" => "greatest common divisor",
                "lcm" => "least common multiple",
                "ranint" => "random integer",
                "rndfix" => "rounding to places",
                "rnd" => "rounding",
                "pol" => "polar coordinates",
                "rec" => "rectangular coordinates",
                _ => function.DisplayName
            };
        }


        // === the words ===

        private sealed class Speaker
        {
            private readonly string _mark;

            public Speaker(string decimalMark)
            {
                _mark = decimalMark;
            }

            // the tokens in words, joined by spaces; a run of digits is one number:
            // 12+3 → "12 plus 3"
            public string List(IReadOnlyList<MathToken> tokens)
            {
                List<string> words = new List<string>();
                StringBuilder number = new StringBuilder();

                for (int index = 0; index < tokens.Count; index++)
                {
                    MathToken token = tokens[index];
                    if (token.Type == TokenType.Number)
                    {
                        number.Append(token.Value == "." ? _mark : token.Value);
                        continue;
                    }

                    // joins a period to the digits in front of it, set off where some of them do not repeat:
                    // 2.3 with the bar over the 3  → "2.3 recurring"
                    // 0.16 with the bar over the 6 → "0.1, 6 recurring"
                    if (token is RecurringToken && number.Length > 0)
                    {
                        bool repeatsFromTheMark = number.ToString().EndsWith(_mark);
                        words.Add(number + (repeatsFromTheMark ? "" : ", ") + Token(token));
                        number.Clear();
                        continue;
                    }

                    if (number.Length > 0)
                    {
                        words.Add(number.ToString());
                        number.Clear();
                    }

                    string word = Token(token);
                    if (IsStructure(token) && index < tokens.Count - 1) word += ",";
                    words.Add(word);
                }

                if (number.Length > 0) words.Add(number.ToString());
                return string.Join(" ", words);
            }

            // a slot as a phrase: bare when it is one piece, closed with "end ..." when it is several:
            // 3 in an exponent   → "3"
            // 1+3 in an exponent → "1 plus 3, end power"
            private string Slot(IReadOnlyList<MathToken> tokens, string end)
            {
                if (tokens.Count == 0) return EmptySlot;

                string words = List(tokens);
                return IsOnePiece(tokens) ? words : words + ", end " + end;
            }

            private static bool IsOnePiece(IReadOnlyList<MathToken> tokens)
            {
                if (tokens.All(token => token.Type == TokenType.Number || token.Type == TokenType.Recurring)) return true;
                if (tokens.Count != 1) return false;

                return tokens[0].Type is TokenType.Constant or TokenType.Answer or TokenType.Random or TokenType.Variable;
            }

            private static bool IsStructure(MathToken token)
            {
                return token is FractionToken or MixedFractionToken or PowerToken or RootToken or LogarithmToken
                    or FunctionToken or LargeOperatorToken or DerivativeToken;
            }

            private string Token(MathToken token)
            {
                switch (token)
                {
                    case ConstantToken constant:
                        return constant.Value == "pi" ? "pi" : "e";

                    case AnsToken:
                        return "answer";

                    case RandomToken:
                        return "random number";

                    case VariableToken:
                        return "x";

                    case RecurringToken recurring:
                        return recurring.Value + " recurring";

                    case PostfixToken postfix:
                        return Postfix(postfix);

                    case FunctionToken function:
                        string name = FunctionName(function);
                        string arguments = string.Join(" and ", function.Arguments.Select(argument => Slot(argument, name)));
                        return name + " of " + arguments;

                    case PowerToken power:
                        string powerBase = Slot(power.BaseTokens, "base");
                        string exponent = power.ExponentTokens.Count == 1 && power.ExponentTokens[0].Value == "2"
                            ? "squared"
                            : power.ExponentTokens.Count == 1 && power.ExponentTokens[0].Value == "3"
                                ? "cubed"
                                : "to the power of " + Slot(power.ExponentTokens, "power");
                        return powerBase + " " + exponent;

                    case RootToken root:
                        string radicand = Slot(root.RadicandTokens, "root");
                        if (root.IndexTokens.Count == 0) return "square root of " + radicand;
                        if (root.IndexTokens.Count == 1 && root.IndexTokens[0].Value == "3") return "cube root of " + radicand;
                        return "root " + Slot(root.IndexTokens, "index") + " of " + radicand;

                    case LogarithmToken log:
                        string logBase = log.BaseTokens.Count == 0 ? "" : " base " + Slot(log.BaseTokens, "base");
                        return "log" + logBase + " of " + Slot(log.ParameterTokens, "log");

                    case FractionToken fraction:
                        if (IsOnePiece(fraction.NumeratorTokens) && IsOnePiece(fraction.DenominatorTokens))
                            return Slot(fraction.NumeratorTokens, "") + " over " + Slot(fraction.DenominatorTokens, "");
                        return "fraction " + Slot(fraction.NumeratorTokens, "numerator") + " over "
                            + Slot(fraction.DenominatorTokens, "fraction");

                    case MixedFractionToken mixed:
                        return Slot(mixed.WholeTokens, "whole part") + " and " + Slot(mixed.NumeratorTokens, "numerator")
                            + " over " + Slot(mixed.DenominatorTokens, "fraction");

                    case LargeOperatorToken large:
                        string range = Slot(large.LowerTokens, "lower bound") + " to " + Slot(large.UpperTokens, "upper bound");
                        string body = Slot(large.BodyTokens, KindOf(large));
                        return large.Kind == LargeOperatorKind.Integral
                            ? "integral from " + range + " of " + body + " d x"
                            : KindOf(large) + " for x from " + range + " of " + body;

                    case DerivativeToken derivative:
                        return "derivative of " + Slot(derivative.FunctionTokens, "function") + " at x equals "
                            + Slot(derivative.PointTokens, "derivative");
                }

                return token.Type switch
                {
                    TokenType.Operator => Operator(token.Value),
                    TokenType.BracketOpen => "open bracket",
                    TokenType.BracketClose => "close bracket",
                    _ => token.Value
                };
            }

            private static string Operator(string sign)
            {
                return sign switch
                {
                    "+" => "plus",
                    "-" => "minus",
                    "*" => "times",
                    "/" => "divided by",
                    "÷R" => "divided with remainder by",
                    "P" => "permute",
                    "C" => "choose",
                    _ => sign
                };
            }

            private static string Postfix(PostfixToken postfix)
            {
                return postfix.Value switch
                {
                    "!" => "factorial",
                    "inv" => "inverse",
                    "%" => "percent",
                    _ => postfix.Value // the prefixes and the angle markers by their name: kilo, degrees
                };
            }
        }
    }
}
