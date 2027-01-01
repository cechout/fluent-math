using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using FluentMath.Models;

namespace FluentMath.Engines
{
    // the evaluator:
    // calculates a formula by recursive descent straight over its token lists;
    // a structure is one atom, which evaluates its own slots as formulas of their own (see EvaluateSlot)
    //
    // the grammar, from the loosest to the tightest:
    //   expression  := term (+ or −, term)*
    //   term        := combination (× or ÷ or ÷R, combination)*
    //   combination := product (nPr or nCr, product)*
    //   product     := unary (no sign between, postfix)*
    //   unary       := sign* postfix
    //   postfix     := atom (!, x⁻¹, %, a decimal prefix or a °′″ marker)*
    //   atom        := number | constant | Ans | Ran# | x | bracket group | fraction | mixed fraction
    //                  | power | root | function | logarithm | Σ | Π | integral | derivative
    //
    // - exact value: every value carries one for as long as every step was exact (see MathValue)
    // - angle: a value in °′″ stays one where the result is an angle again, as on a Casio (2°30′+1°15′, 2°30′×2)
    // - x: the variable of Σ, Π, the integral and the derivative; 0 anywhere else
    // - failure: sets _error, and every level returns
    public class MathEvaluator
    {
        // === fields ===

        public AngleMode AngleMode { get; set; } // settable, so one evaluator follows the mode the user picks
        private EvaluationError _error; // the first failure; every loop checks it, so the parse stops early
        public MathValue LastAnswer { get; set; } // what Ans stands for, with its exact value (after √2: Ans+√2 = 2√2)
        public Random RandomSource { get; set; } = new Random(); // for Ran# and RanInt#; settable, so a test can seed it
        public NumberFormat NumberFormat { get; set; } = NumberFormat.Default; // the number format of the display, which Rnd rounds to

        // --- the second value of a pair ---
        private MathValue? _topLevelRemainder; // set while ÷R is the last operation of the formula (2×17÷R5 → Q=6, R=4)
        private MathValue _coordinateSecond; // θ of the last Pol, y of the last Rec

        // --- trigonometric results ---
        private const double TrigNoisePerRadian = 1e-14; // a sin or cos below this, per radian of the angle, counts as 0
        private const double MaxTrigNoise = 1e-9; // the most that counts as 0, however large the angle is (first cut)
        private const int TrigDigits = 15; // significant digits a trigonometric result is kept to

        // --- whole numbers ---
        private const int WholeNumberDigits = 15; // the digits a Casio computes with; a value is judged whole at them
        private const double WholeNumberLimit = 1e15; // from here up a double does not hold every whole number

        // --- calculus ---
        private MathValue _variable = MathValue.Whole(0); // x inside a calculus structure, 0 outside (they cannot nest)
        private const int MaxCalculusEvaluations = 100000; // how often one structure may evaluate its body; more is a Time Out
        private const double IntegralTolerance = 1e-11; // relative; the integral is refined down to it
        private const double IntegralNoise = 1e-12; // for a body that cancels itself out, relative to the integral of its absolute value
        private const double DerivativeTolerance = 1e-9; // relative; the derivative has to settle down to it
        private const double DerivativeNoise = 1e-13; // relative to a difference quotient; a slope below it counts as 0
        private const double RiddersShrink = 1.4; // each step of the derivative is this much smaller than the one before
        private const int RiddersSteps = 10; // the most steps from one starting step


        // === constructor ===

        public MathEvaluator(AngleMode angleMode = AngleMode.Degrees)
        {
            AngleMode = angleMode;
        }


        // === entry point ===

        // the result of a formula, or the error it ends in:
        // 2+3   → 5
        // 17÷R5 → Q=3, R=2
        // 1÷0   → Math ERROR
        // (an empty formula is 0, as the display shows it)
        public EvaluationResult Evaluate(IReadOnlyList<MathToken> tokens)
        {
            _error = EvaluationError.None;
            _topLevelRemainder = null;
            _variable = MathValue.Whole(0);

            if (tokens.Count == 0) return EvaluationResult.Success(MathValue.Whole(0));

            int position = 0;
            MathValue value = ParseExpression(tokens, ref position, topLevel: true);

            if (_error != EvaluationError.None) return EvaluationResult.Failure(_error);

            // a token left over is a Syntax ERROR:
            // 2) → Syntax ERROR
            if (position < tokens.Count) return EvaluationResult.Failure(EvaluationError.Syntax);

            if (double.IsNaN(value.Value)) return EvaluationResult.Failure(EvaluationError.Domain);
            if (double.IsInfinity(value.Value)) return EvaluationResult.Failure(EvaluationError.Overflow);

            // Pol and Rec give both their values only as the whole formula, as on a Casio:
            // Pol(3,4)   → r=5, θ=53.1301023542
            // 1+Pol(3,4) → 6
            if (tokens.Count == 1 && tokens[0] is FunctionToken { Value: "pol" or "rec" } coordinates)
            {
                ResultKind kind = coordinates.Value == "pol" ? ResultKind.Polar : ResultKind.Rectangular;
                return EvaluationResult.Pair(kind, value, _coordinateSecond);
            }

            if (_topLevelRemainder is MathValue remainder)
            {
                return EvaluationResult.Pair(ResultKind.QuotientRemainder, value, remainder);
            }

            return EvaluationResult.Success(value);
        }


        // === grammar ===

        // expression: adds and subtracts terms
        // (topLevel is set for the formula itself, the one level where ÷R gives its remainder)
        private MathValue ParseExpression(IReadOnlyList<MathToken> tokens, ref int position, bool topLevel = false)
        {
            MathValue value = ParseTerm(tokens, ref position, topLevel);

            while (_error == EvaluationError.None && position < tokens.Count)
            {
                MathToken token = tokens[position];
                if (token.Type != TokenType.Operator) break;
                if (token.Value != "+" && token.Value != "-") break;

                // drops the remainder, since the result is a sum:
                // 10+17÷R6 → 12, not Q=2, R=5
                if (topLevel) _topLevelRemainder = null;

                position++;
                MathValue right = ParseTerm(tokens, ref position);
                bool sexagesimal = value.IsSexagesimal && right.IsSexagesimal;

                if (token.Value == "+") { value += right; }
                else { value -= right; }

                value = value.AsSexagesimal(sexagesimal);
            }

            return value;
        }

        // term: multiplies and divides, from left to right:
        // 12÷2×3 = (12÷2)×3 = 18
        private MathValue ParseTerm(IReadOnlyList<MathToken> tokens, ref int position, bool topLevel = false)
        {
            MathValue value = ParseCombination(tokens, ref position);

            while (_error == EvaluationError.None && position < tokens.Count)
            {
                MathToken token = tokens[position];
                if (token.Type != TokenType.Operator) break;
                if (token.Value != "*" && token.Value != "/" && token.Value != "÷R") break;

                position++;
                MathValue right = ParseCombination(tokens, ref position);
                if (_error != EvaluationError.None) return 0;

                // drops the remainder of an earlier ÷R, since only the last operation gives one:
                // 17÷R5×2 → 6
                if (topLevel) _topLevelRemainder = null;

                if (token.Value == "*")
                {
                    value = (value * right).AsSexagesimal(value.IsSexagesimal != right.IsSexagesimal);
                }
                else if (token.Value == "/")
                {
                    if (right.Value == 0) return Fail(EvaluationError.DivideByZero);
                    value = (value / right).AsSexagesimal(value.IsSexagesimal && !right.IsSexagesimal);
                }
                else
                {
                    value = DivideWithRemainder(value, right, topLevel);
                }
            }

            return value;
        }

        // divides with remainder, which gives a pair as the last operation and only the quotient inside a formula:
        // 17÷R5    → Q=3, R=2
        // 10+17÷R6 → 12
        //
        // a negative or broken operand makes it a plain division, as on a Casio:
        // −17÷R5 = −17/5
        private MathValue DivideWithRemainder(MathValue dividend, MathValue divisor, bool topLevel)
        {
            if (divisor.Value == 0) return Fail(EvaluationError.DivideByZero);

            if (!TryWholeNumber(dividend.Value, out double wholeDividend) || !TryWholeNumber(divisor.Value, out double wholeDivisor)
                || wholeDividend < 0 || wholeDivisor <= 0)
            {
                return dividend / divisor;
            }

            long a = (long)wholeDividend;
            long b = (long)wholeDivisor;

            if (topLevel) _topLevelRemainder = MathValue.Whole(a % b);
            return MathValue.Whole(a / b);
        }

        // combination: nPr and nCr bind tighter than × and ÷ and looser than a product without a sign, as on a Casio:
        // 12÷4C2 = 12÷(4C2) = 2
        // −5C2   = (−5)C2 → Math ERROR
        private MathValue ParseCombination(IReadOnlyList<MathToken> tokens, ref int position)
        {
            MathValue value = ParseProduct(tokens, ref position);

            while (_error == EvaluationError.None && position < tokens.Count)
            {
                MathToken token = tokens[position];
                if (!IsCombinationOperator(token)) break;

                position++;
                MathValue right = ParseProduct(tokens, ref position);
                if (_error != EvaluationError.None) return 0;

                value = token.Value == "P" ? Permutations(value, right) : Combinations(value, right);
            }

            return value;
        }

        private static bool IsCombinationOperator(MathToken token)
        {
            return token.Type == TokenType.Operator && (token.Value == "P" || token.Value == "C");
        }

        // product: a product without a sign binds tighter than × and ÷, as on a Casio:
        // 6÷2(1+2) = 6÷(2(1+2)) = 1
        // 1÷2π     = 1÷(2π), not (1÷2)×π
        private MathValue ParseProduct(IReadOnlyList<MathToken> tokens, ref int position)
        {
            MathValue value = ParseUnary(tokens, ref position);

            // reads every further factor through ParsePostfix, so a postfix key belongs to its own factor:
            // 2(3)! = 2×(3!) = 12
            while (_error == EvaluationError.None && position < tokens.Count && StartsAtom(tokens[position]))
            {
                MathValue factor = ParsePostfix(tokens, ref position);
                value = (value * factor).AsSexagesimal(value.IsSexagesimal != factor.IsSexagesimal);
            }

            return value;
        }

        // unary: a leading minus is a sign, not a subtraction:
        // −3+5 = 2
        // 2×−3 = −6
        // −−3  = 3
        private MathValue ParseUnary(IReadOnlyList<MathToken> tokens, ref int position)
        {
            if (position < tokens.Count && tokens[position].Type == TokenType.Operator)
            {
                string op = tokens[position].Value;

                if (op == "-")
                {
                    position++;
                    return -ParseUnary(tokens, ref position);
                }
                if (op == "+")
                {
                    position++;
                    return ParseUnary(tokens, ref position);
                }
            }

            return ParsePostfix(tokens, ref position);
        }

        // postfix: a postfix key binds tighter than a sign in front of it:
        // −5! = −(5!) = −120, not (−5)!
        private MathValue ParsePostfix(IReadOnlyList<MathToken> tokens, ref int position)
        {
            int start = position;
            MathValue value = ParseAtom(tokens, ref position);

            while (_error == EvaluationError.None && position < tokens.Count)
            {
                MathToken token = tokens[position];
                if (token.Type != TokenType.Postfix) break;

                position++;
                value = ApplyPostfix(token.Value, value);

                if (PostfixToken.SexagesimalDivisor(token.Value) is int divisor)
                {
                    value = ContinueSexagesimal(tokens, start, ref position, value, divisor);
                }
            }

            return value;
        }

        // atom: one number, one structure or one bracket group;
        // a Syntax ERROR when none begins here
        private MathValue ParseAtom(IReadOnlyList<MathToken> tokens, ref int position)
        {
            if (position >= tokens.Count) return Fail(EvaluationError.Syntax);

            MathToken token = tokens[position];

            // one token is the whole atom, since a structure holds its operands in its slots
            switch (token)
            {
                case FractionToken fraction:
                    position++;
                    return EvaluateFraction(fraction);

                case MixedFractionToken mixed:
                    position++;
                    return EvaluateMixedFraction(mixed);

                case PowerToken power:
                    position++;
                    return EvaluatePower(power);

                case RootToken root:
                    position++;
                    return EvaluateRoot(root);

                case LogarithmToken logarithm:
                    position++;
                    return EvaluateLogarithm(logarithm);

                case FunctionToken function:
                    position++;
                    return EvaluateFunction(function);

                case LargeOperatorToken largeOperator:
                    position++;
                    return EvaluateLargeOperator(largeOperator);

                case DerivativeToken derivative:
                    position++;
                    return EvaluateDerivative(derivative);

                case VariableToken:
                    position++;
                    return _variable;

                case ConstantToken constant:
                    position++;
                    return new MathValue(constant.NumericValue, constant.Exact);

                case AnsToken:
                    position++;
                    return LastAnswer;

                // Ran#: three decimals from 0.000 to 0.999, as on a Casio
                case RandomToken:
                    position++;
                    long thousandths = (long)Math.Floor(RandomSource.NextDouble() * 1000);
                    return new MathValue(thousandths / 1000.0, ExactValue.FromRational(new Rational(thousandths, 1000)));
            }

            if (token.Type == TokenType.Number)
            {
                // reads a run of digit tokens as one number:
                // 4 5 → 45, not 4×5
                int start = position;
                var literal = new StringBuilder();
                while (position < tokens.Count && tokens[position].Type == TokenType.Number)
                {
                    literal.Append(tokens[position].Value);
                    position++;
                }

                // digits carried on from a result stand for its full value until one of them is edited:
                // 1÷7 → 0.142857142857, and ×7 after it → 1, not 0.999999999999
                if (IsSeededRun(tokens, start, position)) return tokens[start].Seed!.Magnitude;

                if (!double.TryParse(literal.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
                {
                    return Fail(EvaluationError.Syntax); // a lone decimal point
                }

                // a typed number is exact as it stands:
                // 0.1 = 1/10, not the nearest double
                return new MathValue(number, ExactValue.FromDecimal(literal.ToString()));
            }

            if (token.Type == TokenType.BracketOpen)
            {
                position++;
                MathValue inner = ParseExpression(tokens, ref position);
                if (_error != EvaluationError.None) return 0;

                // an open bracket is closed by =, as on a calculator:
                // 2×(3+4 → 2×(3+4) = 14
                if (position < tokens.Count && tokens[position].Type == TokenType.BracketClose) position++;

                return inner;
            }

            return Fail(EvaluationError.Syntax);
        }

        // whether the run of digits is exactly the one a result was carried on as
        private static bool IsSeededRun(IReadOnlyList<MathToken> tokens, int start, int end)
        {
            SeededValue? seed = tokens[start].Seed;
            if (seed == null || end - start != seed.DigitCount) return false;

            for (int index = start; index < end; index++)
            {
                if (!ReferenceEquals(tokens[index].Seed, seed)) return false;
            }

            return true;
        }

        // whether an atom begins with the token, which makes it a further factor of a product without a sign
        private static bool StartsAtom(MathToken token)
        {
            if (token.Type == TokenType.Number) return true;
            if (token.Type == TokenType.Constant) return true;
            if (token.Type == TokenType.BracketOpen) return true;

            return token is FractionToken
                || token is MixedFractionToken
                || token is PowerToken
                || token is RootToken
                || token is FunctionToken
                || token is LogarithmToken
                || token is AnsToken
                || token is RandomToken
                || token is VariableToken
                || token is LargeOperatorToken
                || token is DerivativeToken;
        }


        // === implied brackets ===

        // a copy of the formula for the calculation line, with the implied brackets of a divisor written out:
        // 6÷2(1+2) → 6÷(2(1+2))
        // 12÷4C2   → 12÷(4C2)
        // (the tokens handed in stay as typed)
        // (follows ParseCombination and ParseProduct; a change there belongs here too)
        public static List<MathToken> CloneWithImpliedBrackets(IReadOnlyList<MathToken> tokens)
        {
            List<MathToken> copy = MathTokenCloner.CloneList(tokens);
            InsertImpliedBrackets(copy);

            return copy;
        }

        // puts the brackets into the tokens themselves, those of every slot first
        private static void InsertImpliedBrackets(List<MathToken> tokens)
        {
            foreach (MathToken token in tokens)
            {
                foreach (TokenSlot slot in MathInputManager.GetSlots(token)) InsertImpliedBrackets(slot.Tokens);
            }

            for (int index = 0; index < tokens.Count; index++)
            {
                if (tokens[index].Type != TokenType.Operator) continue;
                if (tokens[index].Value != "/" && tokens[index].Value != "÷R") continue;

                int start = index + 1;
                int end = OperandEnd(tokens, start, out int factors, out int unclosed);
                if (factors < 2) continue;

                // closes a bracket left open inside the operand first, so the new pair meets each other:
                // 6÷2(1+2 → 6÷(2(1+2))
                for (int count = 0; count <= unclosed; count++)
                {
                    tokens.Insert(end, new MathToken(TokenType.BracketClose, ")"));
                }

                tokens.Insert(start, new MathToken(TokenType.BracketOpen, "("));
            }
        }

        // the position behind the operand that begins at start:
        // - factors: how many it has, nPr and nCr counted as one more
        // - unclosed: how many of its brackets are left open
        // 2(1+2)+4 → behind the bracket, 2 factors
        // (a sign belongs to the factor behind it, as in ParseUnary)
        private static int OperandEnd(List<MathToken> tokens, int start, out int factors, out int unclosed)
        {
            int position = start;
            factors = 0;
            unclosed = 0;

            while (true)
            {
                while (position < tokens.Count && IsSign(tokens[position])) position++;

                while (position < tokens.Count && StartsAtom(tokens[position]))
                {
                    position = AtomEnd(tokens, position, ref unclosed);
                    position = PostfixEnd(tokens, position);

                    factors++;
                }

                if (position >= tokens.Count || !IsCombinationOperator(tokens[position])) return position;
                position++;
            }
        }

        private static bool IsSign(MathToken token)
        {
            return token.Type == TokenType.Operator && (token.Value == "+" || token.Value == "-");
        }

        // the position behind one atom, as ParseAtom reads it:
        // - digits: behind the whole run
        // - bracket: behind its closing one, or the end of the list when it is left open
        // - structure: behind its one token
        private static int AtomEnd(List<MathToken> tokens, int position, ref int unclosed)
        {
            if (tokens[position].Type == TokenType.Number)
            {
                while (position < tokens.Count && tokens[position].Type == TokenType.Number) position++;
                return position;
            }

            if (tokens[position].Type != TokenType.BracketOpen) return position + 1;

            int depth = 0;
            for (int index = position; index < tokens.Count; index++)
            {
                if (tokens[index].Type == TokenType.BracketOpen) depth++;
                if (tokens[index].Type != TokenType.BracketClose) continue;

                depth--;
                if (depth == 0) return index + 1;
            }

            unclosed += depth;
            return tokens.Count;
        }

        // the position behind the postfix keys of an atom, as ParsePostfix reads them:
        // 2°30′×2 → behind the ′
        private static int PostfixEnd(List<MathToken> tokens, int position)
        {
            while (position < tokens.Count && tokens[position].Type == TokenType.Postfix)
            {
                int? divisor = PostfixToken.SexagesimalDivisor(tokens[position].Value);
                position++;

                while (divisor is int current)
                {
                    int end = SexagesimalPartEnd(tokens, position, current);
                    if (end < 0) break;

                    divisor = PostfixToken.SexagesimalDivisor(tokens[end - 1].Value);
                    position = end;
                }
            }

            return position;
        }


        // === sexagesimal ===

        // adds the minutes and seconds behind a °′″ marker to its angle:
        // 2°30′ = 2+30/60 = 2.5, not 2×30
        // (digits carried on from a result stand for its full value, see IsSeededGroup)
        private MathValue ContinueSexagesimal(IReadOnlyList<MathToken> tokens, int start, ref int position,
            MathValue value, int divisor)
        {
            while (_error == EvaluationError.None)
            {
                int end = SexagesimalPartEnd(tokens, position, divisor);
                if (end < 0) break;

                MathValue part = ParseAtom(tokens, ref position);
                divisor = PostfixToken.SexagesimalDivisor(tokens[position].Value)!.Value;
                position = end;

                value += part / MathValue.Whole(divisor);
            }

            if (IsSeededGroup(tokens, start, position)) value = tokens[start].Seed!.Magnitude;

            return value.AsSexagesimal(true);
        }

        // the position behind a run of digits with a marker of a smaller unit than divisor; −1 without one:
        // 2°30′ → behind the ′
        // 2°30° → −1
        private static int SexagesimalPartEnd(IReadOnlyList<MathToken> tokens, int position, int divisor)
        {
            int end = position;
            while (end < tokens.Count && tokens[end].Type == TokenType.Number) end++;

            if (end == position || end >= tokens.Count) return -1;
            if (tokens[end].Type != TokenType.Postfix || PostfixToken.SexagesimalDivisor(tokens[end].Value) is not int next) return -1;

            return next > divisor ? end + 1 : -1;
        }

        // whether the digits of the group are exactly the ones a result was carried on as
        // (the markers between them carry no seed)
        private static bool IsSeededGroup(IReadOnlyList<MathToken> tokens, int start, int end)
        {
            SeededValue? seed = tokens[start].Seed;
            if (seed == null) return false;

            int digits = 0;
            for (int index = start; index < end; index++)
            {
                if (tokens[index].Type != TokenType.Number) continue;
                if (!ReferenceEquals(tokens[index].Seed, seed)) return false;

                digits++;
            }

            return digits == seed.DigitCount;
        }


        // === postfix ===

        // the value with one postfix key applied
        private MathValue ApplyPostfix(string kind, MathValue value)
        {
            switch (kind)
            {
                case "!":
                    return Factorial(value);

                case "inv":
                    if (value.Value == 0) return Fail(EvaluationError.DivideByZero);
                    return MathValue.Whole(1) / value;

                // a plain division by a hundred, as on a Casio, not the add-on percent of a business calculator:
                // 200+10% = 200.1, not 220
                case "%":
                    return value / MathValue.Whole(100);
            }

            // a decimal prefix multiplies or divides by its power of ten:
            // 5k = 5×1000
            // 5µ = 5÷1000000
            // (a division gives the nearest double, where 5×0.000001 comes out as 0.0000049999999999999996)
            if (PostfixToken.PrefixExponent(kind) is int exponent)
            {
                MathValue scale = new MathValue(Math.Pow(10, Math.Abs(exponent)),
                    ExactValue.FromInteger(BigInteger.Pow(10, Math.Abs(exponent))));

                return exponent < 0 ? value / scale : value * scale;
            }

            // 30′ = 30÷60 = 0.5
            // 36″ = 36÷3600 = 0.01
            if (PostfixToken.SexagesimalDivisor(kind) is int divisor) return value / MathValue.Whole(divisor);

            return Fail(EvaluationError.Syntax);
        }

        // the factorial of a whole number from 0 to 170:
        // 5!   = 120
        // 171! → Math ERROR, past the range of a double
        // 2.5! → Math ERROR
        private MathValue Factorial(MathValue value)
        {
            double count = value.Value;
            if (count < 0 || count != Math.Floor(count)) return Fail(EvaluationError.Domain);
            if (count > 170) return Fail(EvaluationError.Overflow);

            double result = 1;
            BigInteger exact = BigInteger.One;
            for (int factor = 2; factor <= (int)count; factor++)
            {
                result *= factor;
                exact *= factor;
            }

            return new MathValue(result, ExactValue.FromInteger(exact));
        }


        // === structured tokens ===

        // evaluates one slot as a formula of its own; an empty slot is a Syntax ERROR
        // (the index of a root and the base of a logarithm have a default, which their callers take instead)
        private MathValue EvaluateSlot(List<MathToken> tokens)
        {
            if (tokens.Count == 0) return Fail(EvaluationError.Syntax);

            int position = 0;
            MathValue value = ParseExpression(tokens, ref position);

            if (_error == EvaluationError.None && position < tokens.Count) return Fail(EvaluationError.Syntax);

            // no value to go on with, and none a whole number can be made of:
            // sinh(1000)−sinh(1000) → Math ERROR, infinity minus infinity
            if (double.IsNaN(value.Value)) return Fail(EvaluationError.Domain);

            return value;
        }

        private MathValue EvaluateFraction(FractionToken fraction)
        {
            MathValue numerator = EvaluateSlot(fraction.NumeratorTokens);
            MathValue denominator = EvaluateSlot(fraction.DenominatorTokens);
            if (_error != EvaluationError.None) return 0;

            if (denominator.Value == 0) return Fail(EvaluationError.DivideByZero);
            return numerator / denominator;
        }

        // adds the sizes of the three parts and multiplies their signs, as on a Casio:
        // 1 and −1/2 = −(1+1/2) = −3/2
        // (a part that is not whole is a Syntax ERROR)
        private MathValue EvaluateMixedFraction(MixedFractionToken mixed)
        {
            MathValue wholeValue = EvaluateSlot(mixed.WholeTokens);
            MathValue numeratorValue = EvaluateSlot(mixed.NumeratorTokens);
            MathValue denominatorValue = EvaluateSlot(mixed.DenominatorTokens);
            if (_error != EvaluationError.None) return 0;

            if (!TryWholeNumber(wholeValue.Value, out double whole)
                || !TryWholeNumber(numeratorValue.Value, out double numerator)
                || !TryWholeNumber(denominatorValue.Value, out double denominator))
            {
                return Fail(EvaluationError.Syntax);
            }

            if (denominator == 0) return Fail(EvaluationError.DivideByZero);

            double magnitude = Math.Abs(whole) + Math.Abs(numerator) / Math.Abs(denominator);
            bool negative = (whole < 0) ^ (numerator < 0) ^ (denominator < 0);

            BigInteger bottom = new BigInteger(Math.Abs(denominator));
            Rational exact = new Rational(new BigInteger(Math.Abs(whole)) * bottom + new BigInteger(Math.Abs(numerator)), bottom);

            return negative
                ? new MathValue(-magnitude, ExactValue.FromRational(-exact))
                : new MathValue(magnitude, ExactValue.FromRational(exact));
        }

        private MathValue EvaluatePower(PowerToken power)
        {
            MathValue baseValue = EvaluateSlot(power.BaseTokens);
            MathValue exponent = EvaluateSlot(power.ExponentTokens);
            if (_error != EvaluationError.None) return 0;

            // 0⁰ → Math ERROR, as on a Casio
            // 0⁻¹ → Math ERROR
            if (baseValue.Value == 0 && exponent.Value <= 0) return Fail(EvaluationError.Domain);

            double result = Math.Pow(baseValue.Value, exponent.Value);
            if (double.IsNaN(result)) return Fail(EvaluationError.Domain); // a negative base with a broken exponent: (−8)^0.5

            // exact for a whole exponent only:
            // (√2)³ = 2√2
            // 2^0.5 = 1.41421356237, without an exact value
            return new MathValue(result, ExactValue.Power(baseValue.Exact, exponent.Exact));
        }

        private MathValue EvaluateRoot(RootToken root)
        {
            // an empty index is a square root, as it is drawn
            MathValue index = MathValue.Whole(2);
            if (root.IndexTokens.Count > 0) index = EvaluateSlot(root.IndexTokens);

            MathValue radicand = EvaluateSlot(root.RadicandTokens);
            if (_error != EvaluationError.None) return 0;

            if (index.Value == 0) return Fail(EvaluationError.Domain);

            ExactValue? exact = ExactValue.Root(radicand.Exact, index.Exact);

            // a negative radicand has a root for an odd whole index only:
            // ³√(−8) = −2
            // √(−4)  → Math ERROR
            // (Math.Pow gives NaN for it, so the root is taken without the sign)
            if (radicand.Value < 0)
            {
                bool oddWholeIndex = index.Value == Math.Floor(index.Value) && Math.Abs(index.Value % 2) == 1;
                if (!oddWholeIndex) return Fail(EvaluationError.Domain);

                return new MathValue(-Math.Pow(-radicand.Value, 1.0 / index.Value), exact);
            }

            return new MathValue(Math.Pow(radicand.Value, 1.0 / index.Value), exact);
        }

        private MathValue EvaluateLogarithm(LogarithmToken logarithm)
        {
            // an empty base is 10:
            // log(100) = 2
            MathValue logBase = 10;
            if (logarithm.BaseTokens.Count > 0) logBase = EvaluateSlot(logarithm.BaseTokens);

            MathValue parameter = EvaluateSlot(logarithm.ParameterTokens);
            if (_error != EvaluationError.None) return 0;

            if (parameter.Value <= 0 || logBase.Value <= 0 || logBase.Value == 1) return Fail(EvaluationError.Domain);
            return Math.Log(parameter.Value) / Math.Log(logBase.Value);
        }

        // evaluates the arguments and applies the function to them;
        // a Math ERROR outside of its domain
        private MathValue EvaluateFunction(FunctionToken function)
        {
            MathValue[] arguments = new MathValue[function.Arguments.Count];
            for (int index = 0; index < arguments.Length; index++)
            {
                arguments[index] = EvaluateSlot(function.Arguments[index]);
            }

            if (_error != EvaluationError.None) return 0;

            MathValue argument = arguments[0];
            double parameter = argument.Value;

            switch (function.Value)
            {
                case "sin":
                case "cos":
                case "tan":
                case "sec":
                case "csc":
                case "cot":
                    return Trigonometric(function.Value, argument);

                // an inverse function finds its argument among the exact values of the 15° steps:
                // sin⁻¹(0.5) = 30, or π/6 in radians
                case "arcsin":
                    if (parameter < -1 || parameter > 1) return Fail(EvaluationError.Domain);
                    return new MathValue(FromRadians(Math.Asin(parameter)), ExactAngle(SineSteps(argument.Exact)));

                case "arccos":
                    if (parameter < -1 || parameter > 1) return Fail(EvaluationError.Domain);
                    return new MathValue(FromRadians(Math.Acos(parameter)), ExactAngle(Complement(SineSteps(argument.Exact))));

                case "arctan":
                    return new MathValue(FromRadians(Math.Atan(parameter)), ExactAngle(TangentSteps(argument.Exact)));

                // a reciprocal is taken back first:
                // sec⁻¹(2) = cos⁻¹(1/2) = 60
                // csc⁻¹(2) = sin⁻¹(1/2) = 30
                // (cot⁻¹ is 90° − tan⁻¹ instead, which runs from 0° to 180° without a jump at 0: cot⁻¹(−1) = 135)
                case "arcsec":
                    if (Math.Abs(parameter) < 1) return Fail(EvaluationError.Domain);
                    return new MathValue(FromRadians(Math.Acos(1 / parameter)),
                        ExactAngle(Complement(SineSteps(Reciprocal(argument.Exact)))));

                case "arccsc":
                    if (Math.Abs(parameter) < 1) return Fail(EvaluationError.Domain);
                    return new MathValue(FromRadians(Math.Asin(1 / parameter)), ExactAngle(SineSteps(Reciprocal(argument.Exact))));

                case "arccot":
                    return new MathValue(FromRadians(Math.PI / 2 - Math.Atan(parameter)),
                        ExactAngle(Complement(TangentSteps(argument.Exact))));

                case "ln":
                    if (parameter <= 0) return Fail(EvaluationError.Domain);
                    return Math.Log(parameter);

                // the hyperbolic functions take a plain number, not an angle, so the angle unit does not change them
                case "sinh":
                    return Math.Sinh(parameter);

                case "cosh":
                    return Math.Cosh(parameter);

                case "tanh":
                    return Math.Tanh(parameter);

                case "arsinh":
                    return Math.Asinh(parameter);

                case "arcosh":
                    if (parameter < 1) return Fail(EvaluationError.Domain);
                    return Math.Acosh(parameter);

                case "artanh":
                    if (parameter <= -1 || parameter >= 1) return Fail(EvaluationError.Domain);
                    return Math.Atanh(parameter);

                case "sech":
                    return 1 / Math.Cosh(parameter);

                case "csch":
                    if (parameter == 0) return Fail(EvaluationError.Domain);
                    return 1 / Math.Sinh(parameter);

                case "coth":
                    if (parameter == 0) return Fail(EvaluationError.Domain);
                    return 1 / Math.Tanh(parameter);

                case "arsech":
                    if (parameter <= 0 || parameter > 1) return Fail(EvaluationError.Domain);
                    return Math.Acosh(1 / parameter);

                case "arcsch":
                    if (parameter == 0) return Fail(EvaluationError.Domain);
                    return Math.Asinh(1 / parameter);

                case "arcoth":
                    if (Math.Abs(parameter) <= 1) return Fail(EvaluationError.Domain);
                    return Math.Atanh(1 / parameter);

                case "abs":
                    return new MathValue(Math.Abs(parameter), ExactValue.Abs(argument.Exact));

                // floor and Intg round down, ceil rounds up, Int cuts the decimals off:
                // Intg(−2.5) = −3
                // ceil(−2.5) = −2
                // Int(−2.5)  = −2
                // (floor is the key of the Windows Calculator, Intg the one of a Casio)
                case "floor":
                case "intg":
                    return MathValue.Whole(Math.Floor(AtCasioPrecision(parameter)));

                case "ceil":
                    return MathValue.Whole(Math.Ceiling(AtCasioPrecision(parameter)));

                case "int":
                    return MathValue.Whole(Math.Truncate(AtCasioPrecision(parameter)));

                case "gcd":
                    return GreatestCommonDivisor(arguments[0].Value, arguments[1].Value);

                case "lcm":
                    return LeastCommonMultiple(arguments[0].Value, arguments[1].Value);

                case "ranint":
                    return RandomInteger(arguments[0].Value, arguments[1].Value);

                case "rndfix":
                    return RoundToDecimals(arguments[0].Value, arguments[1].Value);

                // the value as the display writes it, exact from there on, as on a Casio:
                // Rnd(1÷3)   = 0.33 in Fix 2
                // Rnd(1÷3)×3 = 0.99 in Fix 2
                case "rnd":
                    WrittenDecimal written = ResultFormatter.Write(parameter, NumberFormat);
                    return new MathValue(written.Value, ExactValue.FromDecimal(written.Digits, written.Exponent ?? 0));

                case "pol":
                    return Polar(arguments[0], arguments[1]);

                case "rec":
                    return Rectangular(arguments[0], arguments[1]);
            }

            return Fail(EvaluationError.Syntax);
        }


        // === coordinates ===

        // r of the point (x, y), with θ left in _coordinateSecond:
        // Pol(1,1)  → r=√2, θ=45
        // Pol(−1,0) → r=1, θ=180
        // Pol(0,0)  → Math ERROR
        private MathValue Polar(MathValue x, MathValue y)
        {
            if (x.Value == 0 && y.Value == 0) return Fail(EvaluationError.Domain);

            // takes a negative zero as 0, which would turn θ=180 into −180 otherwise
            _coordinateSecond = new MathValue(FromRadians(Math.Atan2(y.Value == 0 ? 0 : y.Value, x.Value)),
                ExactAngle(DirectionSteps(x.Exact, y.Exact)));

            ExactValue? squares = ExactValue.Add(ExactValue.Multiply(x.Exact, x.Exact), ExactValue.Multiply(y.Exact, y.Exact));
            return new MathValue(double.Hypot(x.Value, y.Value), ExactValue.SquareRoot(squares));
        }

        // x of the point at the distance r and the angle θ, with y left in _coordinateSecond:
        // Rec(1,90) → x=0, y=1
        // (through Trigonometric, so the noise of a cosine of 90° does not show)
        private MathValue Rectangular(MathValue r, MathValue angle)
        {
            MathValue x = r * Trigonometric("cos", angle);
            _coordinateSecond = r * Trigonometric("sin", angle);

            return x;
        }


        // === calculus ===

        // evaluates Σ, Π or an integral;
        // a Syntax ERROR with another calculus structure inside, in a bound or in the body, as on a Casio
        private MathValue EvaluateLargeOperator(LargeOperatorToken largeOperator)
        {
            if (ContainsCalculus(largeOperator)) return Fail(EvaluationError.Syntax);

            MathValue lower = EvaluateSlot(largeOperator.LowerTokens);
            MathValue upper = EvaluateSlot(largeOperator.UpperTokens);
            if (_error != EvaluationError.None) return 0;

            if (largeOperator.Kind == LargeOperatorKind.Integral)
            {
                return Integrate(largeOperator.BodyTokens, lower.Value, upper.Value);
            }

            return Series(largeOperator.BodyTokens, lower, upper, product: largeOperator.Kind == LargeOperatorKind.Product);
        }

        // whether a slot holds a Σ, a Π, an integral or a derivative, at any depth
        private static bool ContainsCalculus(MathToken token)
        {
            foreach (TokenSlot slot in MathInputManager.GetSlots(token))
            {
                foreach (MathToken inner in slot.Tokens)
                {
                    if (inner is LargeOperatorToken || inner is DerivativeToken || ContainsCalculus(inner)) return true;
                }
            }

            return false;
        }

        // evaluates the body with x standing for the value handed in
        private MathValue EvaluateBodyAt(List<MathToken> body, MathValue x)
        {
            MathValue outer = _variable;
            _variable = x;

            MathValue value = EvaluateSlot(body);

            _variable = outer;
            return value;
        }

        // lets x run through every whole number from the lower to the upper bound and adds or multiplies the terms:
        // Σ(1÷x), x=1 to 3 → 1+1/2+1/3 = 11/6
        // Π(x), x=1 to 4   → 24
        // Σ(x), x=3 to 1   → Argument ERROR
        // (more terms than MaxCalculusEvaluations are a Time Out)
        private MathValue Series(List<MathToken> body, MathValue lower, MathValue upper, bool product)
        {
            if (!TryWholeNumber(lower.Value, out double from) || !TryWholeNumber(upper.Value, out double to) || from > to)
            {
                return Fail(EvaluationError.Argument);
            }

            if (to - from >= MaxCalculusEvaluations) return Fail(EvaluationError.TimeOut);

            MathValue total = MathValue.Whole(product ? 1 : 0);

            for (double x = from; x <= to; x++)
            {
                MathValue term = EvaluateBodyAt(body, MathValue.Whole(x));
                if (_error != EvaluationError.None) return 0;

                total = product ? total * term : total + term;

                // stops past the range of a double, which no further term brings it back from
                if (!double.IsFinite(total.Value)) return total;
            }

            return total;
        }


        // --- integral ---

        // the Gauss-Kronrod rule of QUADPACK on −1 to 1, 15 Kronrod points with 7 Gauss points among them:
        // - KronrodNodes, KronrodWeights: from the outermost node to the middle, 0
        // - GaussWeights: of the nodes 1, 3 and 5 and of the middle
        // (the nodes of the negative side are the same with a minus)
        private static readonly double[] KronrodNodes =
        {
            0.991455371120812639206854697526329, 0.949107912342758524526189684047851,
            0.864864423359769072789712788640926, 0.741531185599394439863864773280788,
            0.586087235467691130294144845693013, 0.405845151377397166906606412076961,
            0.207784955007898467600689403773245, 0
        };

        private static readonly double[] KronrodWeights =
        {
            0.022935322010529224963732008058970, 0.063092092629978553290700663189204,
            0.104790010322250183839876322541518, 0.140653259715525918745189590510238,
            0.169004726639267902826583426598550, 0.190350578064785409913256402421014,
            0.204432940075298892414161999234649, 0.209482141084727828012999174891714
        };

        private static readonly double[] GaussWeights =
        {
            0.129484966168869693270611432679082, 0.279705391489276667901467771423780,
            0.381830050505118944950369775488975, 0.417959183673469387755102040816327
        };

        private const int KronrodPoints = 15;
        private const double MachineEpsilon = 2.220446049250313e-16; // the gap between 1 and the next double

        // the integral of the body:
        // halves the piece that may be furthest off until the sum is good enough, as QUADPACK does
        // - good enough: an error below IntegralTolerance of the value or IntegralNoise of the integral of |body|
        // - a value below its own error: 0
        // - too many evaluations, or a piece too small to halve: a Time Out
        // ∫(x²), 0 to 3 → 9
        // (a double only, without an exact value)
        private MathValue Integrate(List<MathToken> body, double from, double to)
        {
            var pieces = new List<(double From, double To, double Value, double Error, double Magnitude)>
            {
                IntegratePiece(body, from, to)
            };

            if (_error != EvaluationError.None) return 0;

            // hands on a value out of range, which Evaluate reports
            if (!double.IsFinite(pieces[0].Value)) return pieces[0].Value;

            int evaluations = KronrodPoints;

            while (true)
            {
                double value = 0;
                double error = 0;
                double magnitude = 0;
                int worst = 0;

                for (int index = 0; index < pieces.Count; index++)
                {
                    value += pieces[index].Value;
                    error += pieces[index].Error;
                    magnitude += pieces[index].Magnitude;

                    if (pieces[index].Error > pieces[worst].Error) worst = index;
                }

                if (error <= Math.Max(IntegralTolerance * Math.Abs(value), IntegralNoise * magnitude))
                {
                    return Math.Abs(value) <= error ? 0 : value;
                }

                if (evaluations + 2 * KronrodPoints > MaxCalculusEvaluations) return Fail(EvaluationError.TimeOut);

                var piece = pieces[worst];
                double middle = (piece.From + piece.To) / 2;
                if (middle == piece.From || middle == piece.To) return Fail(EvaluationError.TimeOut);

                var left = IntegratePiece(body, piece.From, middle);
                var right = IntegratePiece(body, middle, piece.To);
                if (_error != EvaluationError.None) return 0;

                if (!double.IsFinite(left.Value + right.Value)) return Fail(EvaluationError.TimeOut);

                evaluations += 2 * KronrodPoints;
                pieces[worst] = left;
                pieces.Add(right);
            }
        }

        // the integral over one piece and how far it may be off:
        // - value: the Kronrod sum
        // - error: its difference to the Gauss sum, scaled by the spread of the values as in QUADPACK,
        //   and never below the rounding in the sum
        // - magnitude: the integral of |body|
        private (double From, double To, double Value, double Error, double Magnitude) IntegratePiece(
            List<MathToken> body, double from, double to)
        {
            double centre = (from + to) / 2;
            double half = (to - from) / 2;

            double centreValue = Integrand(body, centre);
            double gauss = centreValue * GaussWeights[3];
            double kronrod = centreValue * KronrodWeights[7];
            double magnitude = Math.Abs(kronrod);

            double[] below = new double[7];
            double[] above = new double[7];

            for (int node = 0; node < 7; node++)
            {
                double offset = half * KronrodNodes[node];
                below[node] = Integrand(body, centre - offset);
                above[node] = Integrand(body, centre + offset);

                double pair = below[node] + above[node];
                kronrod += KronrodWeights[node] * pair;
                magnitude += KronrodWeights[node] * (Math.Abs(below[node]) + Math.Abs(above[node]));

                if (node % 2 == 1) gauss += GaussWeights[node / 2] * pair;
            }

            double mean = kronrod / 2;
            double spread = KronrodWeights[7] * Math.Abs(centreValue - mean);
            for (int node = 0; node < 7; node++)
            {
                spread += KronrodWeights[node] * (Math.Abs(below[node] - mean) + Math.Abs(above[node] - mean));
            }

            double width = Math.Abs(half);
            spread *= width;
            magnitude *= width;

            double error = Math.Abs((kronrod - gauss) * half);
            if (spread != 0 && error != 0) error = spread * Math.Min(1, Math.Pow(200 * error / spread, 1.5));

            error = Math.Max(error, 50 * MachineEpsilon * magnitude);

            return (from, to, kronrod * half, error, magnitude);
        }

        private double Integrand(List<MathToken> body, double x)
        {
            return EvaluateBodyAt(body, new MathValue(x)).Value;
        }


        // --- derivative ---

        // the derivative of the function at a point:
        // tries up to three starting steps and takes the first that settles
        // - first step: scaled to the point
        // - further steps: fixed, for a function that has no value one step away or turns fast
        // d/dx(x²), x=3  → 6
        // d/dx(1÷x), x=0 → Math ERROR, since the function has no value there
        // (a Time Out when no step settles)
        private MathValue EvaluateDerivative(DerivativeToken derivative)
        {
            if (ContainsCalculus(derivative)) return Fail(EvaluationError.Syntax);

            MathValue point = EvaluateSlot(derivative.PointTokens);
            if (_error != EvaluationError.None) return 0;

            double x = point.Value;
            double atPoint = EvaluateBodyAt(derivative.FunctionTokens, point).Value;
            if (_error != EvaluationError.None) return 0;

            if (!double.IsFinite(x) || !double.IsFinite(atPoint)) return Fail(EvaluationError.Overflow);

            double scale = Math.Max(1, Math.Abs(x));
            double[] steps = scale == 1 ? new[] { 0.1, 1e-3, 1e-5 } : new[] { 0.1 * scale, 0.1, 1e-3 };

            EvaluationError sampleError = EvaluationError.None;
            bool sampled = false;

            foreach (double step in steps)
            {
                if (!TryRidders(derivative.FunctionTokens, x, step, out double slope, out double error, out double first))
                {
                    if (sampleError == EvaluationError.None) sampleError = _error;
                    _error = EvaluationError.None;
                    continue;
                }

                sampled = true;

                // the rounding in a difference quotient, which a slope of 0 comes out as
                double noise = DerivativeNoise * Math.Max(Math.Abs(first), Math.Abs(atPoint) / step);
                if (error > Math.Max(DerivativeTolerance * Math.Abs(slope), noise)) continue;

                return Math.Abs(slope) <= Math.Max(error, noise) ? 0 : slope;
            }

            return Fail(sampled ? EvaluationError.TimeOut : sampleError);
        }

        // the method of Ridders:
        // central differences at a shrinking step, extrapolated to a step of 0 in a Neville tableau
        // - slope: the entry that differs least from its neighbours
        // - error: that difference
        // - first: the plain difference quotient at the starting step
        // (stops once the rounding makes it worse again)
        // (false when the function has no value at a sample)
        private bool TryRidders(List<MathToken> function, double x, double step,
            out double slope, out double error, out double first)
        {
            double[,] table = new double[RiddersSteps, RiddersSteps];
            slope = 0;
            error = double.MaxValue;

            double h = step;
            first = CentralDifference(function, x, h);
            if (_error != EvaluationError.None) return false;

            table[0, 0] = first;

            for (int column = 1; column < RiddersSteps; column++)
            {
                h /= RiddersShrink;
                table[0, column] = CentralDifference(function, x, h);
                if (_error != EvaluationError.None) return false;

                double factor = RiddersShrink * RiddersShrink;
                for (int order = 1; order <= column; order++)
                {
                    table[order, column] = (table[order - 1, column] * factor - table[order - 1, column - 1]) / (factor - 1);
                    factor *= RiddersShrink * RiddersShrink;

                    double change = Math.Max(Math.Abs(table[order, column] - table[order - 1, column]),
                        Math.Abs(table[order, column] - table[order - 1, column - 1]));

                    if (change > error) continue;

                    error = change;
                    slope = table[order, column];
                }

                if (Math.Abs(table[column, column] - table[column - 1, column - 1]) >= 2 * error) break;
            }

            return true;
        }

        // the slope between the two points h away from x;
        // divides by the distance the two points really have, since x+h and x−h are rounded
        private double CentralDifference(List<MathToken> function, double x, double h)
        {
            double above = x + h;
            double below = x - h;

            double rise = EvaluateBodyAt(function, new MathValue(above)).Value
                - EvaluateBodyAt(function, new MathValue(below)).Value;

            return rise / (above - below);
        }


        // === whole numbers ===

        // the value rounded to the fifteen digits a Casio computes with:
        // 2.9999999999999996 → 3
        private static double AtCasioPrecision(double value)
        {
            return ResultFormatter.RoundToSignificantDigits(value, WholeNumberDigits);
        }

        // whether a value is whole at AtCasioPrecision and below WholeNumberLimit
        private static bool TryWholeNumber(double value, out double whole)
        {
            whole = AtCasioPrecision(value);

            return Math.Abs(whole) < WholeNumberLimit && whole == Math.Floor(whole);
        }

        // the greatest common divisor of two whole numbers; the sign does not count, as on a Casio:
        // GCD(−12,18) = 6
        private MathValue GreatestCommonDivisor(double first, double second)
        {
            if (!TryWholeNumber(first, out double a) || !TryWholeNumber(second, out double b))
            {
                return Fail(EvaluationError.Domain);
            }

            return MathValue.Whole(Gcd((long)Math.Abs(a), (long)Math.Abs(b)));
        }

        // the least common multiple of two whole numbers:
        // LCM(4,6) = 12
        // LCM(0,5) = 0, as on a Casio
        private MathValue LeastCommonMultiple(double first, double second)
        {
            if (!TryWholeNumber(first, out double a) || !TryWholeNumber(second, out double b))
            {
                return Fail(EvaluationError.Domain);
            }

            long x = (long)Math.Abs(a);
            long y = (long)Math.Abs(b);
            if (x == 0 || y == 0) return MathValue.Whole(0);

            return MathValue.Whole((double)(x / Gcd(x, y)) * y);
        }

        private static long Gcd(long a, long b)
        {
            while (b != 0) (a, b) = (b, a % b);

            return a;
        }

        // whether n and r can be counted, both whole with 0 ≤ r ≤ n; anything else is a Math ERROR:
        // 5C2 → 10
        // 5C6 → Math ERROR
        private static bool TryCountPair(double n, double r, out double count, out double chosen)
        {
            bool whole = TryWholeNumber(n, out count) & TryWholeNumber(r, out chosen);

            return whole && count >= 0 && chosen >= 0 && chosen <= count;
        }

        // nPr = n×(n−1)×...×(n−r+1):
        // 5P2 = 5×4 = 20
        // (stops at the first overflow, so a large n does not keep it running)
        private MathValue Permutations(MathValue n, MathValue r)
        {
            if (!TryCountPair(n.Value, r.Value, out double count, out double chosen)) return Fail(EvaluationError.Domain);

            double result = 1;
            BigInteger exact = BigInteger.One;

            for (double factor = count; factor > count - chosen; factor--)
            {
                result *= factor;
                if (double.IsInfinity(result)) return Fail(EvaluationError.Overflow);

                exact *= new BigInteger(factor);
            }

            return new MathValue(result, ExactValue.FromInteger(exact));
        }

        // nCr, from the smaller of r and n−r, one factor at a time:
        // 5C3 = 5C2 = 4×5÷2 = 10
        // (every step is a count itself and therefore whole, so no division leaves a rest)
        private MathValue Combinations(MathValue n, MathValue r)
        {
            if (!TryCountPair(n.Value, r.Value, out double count, out double chosen)) return Fail(EvaluationError.Domain);

            double smaller = Math.Min(chosen, count - chosen);
            double result = 1;
            BigInteger exact = BigInteger.One;

            for (double step = 1; step <= smaller; step++)
            {
                result = result * (count - smaller + step) / step;
                if (double.IsInfinity(result)) return Fail(EvaluationError.Overflow);

                exact = exact * new BigInteger(count - smaller + step) / new BigInteger(step);
            }

            return new MathValue(result, ExactValue.FromInteger(exact));
        }

        // a random whole number from low to high, both included:
        // RanInt#(1,6) → 1, 2, 3, 4, 5 or 6
        // RanInt#(6,1) → Argument ERROR, as on a Casio
        private MathValue RandomInteger(double low, double high)
        {
            if (!TryWholeNumber(low, out double from) || !TryWholeNumber(high, out double to) || from >= to)
            {
                return Fail(EvaluationError.Argument);
            }

            return MathValue.Whole(RandomSource.NextInt64((long)from, (long)to + 1));
        }

        // rounds to 0 to 9 decimals, from the fifteen digits a Casio holds:
        // RndFix(2.675,2) = 2.68, not the 2.67 of the nearest double
        private MathValue RoundToDecimals(double value, double decimals)
        {
            if (!TryWholeNumber(decimals, out double places) || places < 0 || places > 9)
            {
                return Fail(EvaluationError.Argument);
            }

            if (Math.Abs(value) >= WholeNumberLimit) return value; // no decimals left to round

            decimal exact = decimal.Parse(value.ToString("G15", CultureInfo.InvariantCulture),
                NumberStyles.Float, CultureInfo.InvariantCulture);

            decimal rounded = Math.Round(exact, (int)places, MidpointRounding.AwayFromZero);
            return new MathValue((double)rounded, ExactValue.FromDecimal(rounded.ToString(CultureInfo.InvariantCulture)));
        }


        // === angles ===

        // 180° or 200 gradians
        // (radians never ask, see ToRadians and FromRadians)
        private double HalfTurn()
        {
            if (AngleMode == AngleMode.Gradians) return 200.0;

            return 180.0;
        }

        // 180° → π
        // (radians stay as they are, so an angle near the top of the double range does not overflow)
        private double ToRadians(double angle)
        {
            if (AngleMode == AngleMode.Radians) return angle;

            return angle * Math.PI / HalfTurn();
        }

        // the angle less its whole turns, which a double does without rounding, so a large angle converts exactly:
        // 390° → 30°
        // (radians stay as they are, since a turn of 2π is no exact double)
        private double WithinOneTurn(double angle)
        {
            if (AngleMode == AngleMode.Radians) return angle;

            return Math.IEEERemainder(angle, 2 * HalfTurn());
        }

        private double FromRadians(double angle)
        {
            if (AngleMode == AngleMode.Radians) return angle;

            return angle * HalfTurn() / Math.PI;
        }

        // one of the six trigonometric functions:
        // cos(30) = √3/2, the exact value of a multiple of 15°
        // sin(18) = 0.309016994375
        // tan(90) → Math ERROR
        private MathValue Trigonometric(string name, MathValue angle)
        {
            double radians = ToRadians(WithinOneTurn(angle.Value));
            double sine = CleanTrigResult(Math.Sin(radians), radians);
            double cosine = CleanTrigResult(Math.Cos(radians), radians);

            int? steps = AngleSteps(angle.Exact);
            ExactValue? exactSine = ExactSine(steps);
            ExactValue? exactCosine = ExactSine(steps + 6);
            ExactValue one = ExactValue.FromInteger(1);

            switch (name)
            {
                case "sin": return new MathValue(sine, exactSine);
                case "cos": return new MathValue(cosine, exactCosine);
                case "tan": return TrigRatio(sine, cosine, radians, exactSine, exactCosine);
                case "sec": return TrigRatio(1, cosine, radians, one, exactCosine);
                case "csc": return TrigRatio(1, sine, radians, one, exactSine);
            }

            return TrigRatio(cosine, sine, radians, exactCosine, exactSine);
        }

        // the quotient of a sine and a cosine; a Math ERROR where the denominator is 0;
        // exact values decide alone where both are known, since at 10²² degrees the doubles are only noise
        private MathValue TrigRatio(double numerator, double denominator, double radians,
            ExactValue? exactNumerator, ExactValue? exactDenominator)
        {
            if (exactDenominator != null)
            {
                if (exactDenominator.IsZero) return Fail(EvaluationError.Domain);
                return new MathValue(numerator / denominator, ExactValue.Divide(exactNumerator, exactDenominator));
            }

            if (denominator == 0) return Fail(EvaluationError.Domain);

            return CleanTrigResult(numerator / denominator, radians);
        }

        // takes the noise of the angle conversion out of a sine or cosine:
        // sin(180) → 0, not 1.2×10⁻¹⁶
        // sin(30)  → 0.5, not 0.49999999999999994
        // (the noise grows with the angle, but only up to MaxTrigNoise: sin(10¹⁴) in radians = −0.209..., not 0)
        private static double CleanTrigResult(double value, double radians)
        {
            if (Math.Abs(value) <= Math.Min(Math.Abs(radians) * TrigNoisePerRadian, MaxTrigNoise)) return 0;

            return ResultFormatter.RoundToSignificantDigits(value, TrigDigits);
        }


        // === exact angles ===

        // an angle is counted in steps of 15°, 6 to a quarter turn and 24 to a turn;
        // a Casio knows the exact values of these angles and of no other

        // sin 0°, 15°, 30°, 45°, 60°, 75° and 90°: 0, (√6−√2)/4, 1/2, √2/2, √3/2, (√6+√2)/4, 1
        // (the sine of every other step is one of these or its negative)
        private static readonly ExactValue[] QuarterSines = BuildQuarterSines();

        private static ExactValue[] BuildQuarterSines()
        {
            ExactValue root2 = ExactValue.SquareRoot(ExactValue.FromInteger(2))!;
            ExactValue root3 = ExactValue.SquareRoot(ExactValue.FromInteger(3))!;
            ExactValue root6 = ExactValue.SquareRoot(ExactValue.FromInteger(6))!;
            ExactValue half = ExactValue.FromRational(new Rational(1, 2));
            ExactValue quarter = ExactValue.FromRational(new Rational(1, 4));

            return new[]
            {
                ExactValue.Zero,
                ExactValue.Multiply(ExactValue.Subtract(root6, root2), quarter)!,
                half,
                ExactValue.Multiply(root2, half)!,
                ExactValue.Multiply(root3, half)!,
                ExactValue.Multiply(ExactValue.Add(root6, root2), quarter)!,
                ExactValue.FromInteger(1)
            };
        }

        // the angle in steps of 15°, within one turn; null without an exact value or between two steps:
        // 30°  → 2
        // 390° → 2
        // π/4  → 3 in radians
        // 20°  → null
        // (in radians only 0 and a rational multiple of π can be a step)
        private int? AngleSteps(ExactValue? angle)
        {
            if (angle == null) return null;
            if (angle.IsZero) return 0;

            Rational steps;
            if (AngleMode == AngleMode.Radians)
            {
                if (!angle.TimesPi) return null;
                steps = angle.Terms[0].Coefficient * new Rational(12, 1);
            }
            else
            {
                if (!angle.TryGetRational(out Rational value)) return null;

                // 15° = 50/3 gradians
                steps = AngleMode == AngleMode.Gradians
                    ? value * new Rational(3, 50)
                    : value * new Rational(1, 15);
            }

            if (!steps.IsInteger) return null;

            return (int)((steps.Numerator % 24 + 24) % 24);
        }

        // the exact sine of a number of steps, from the quarter turn of QuarterSines:
        // sin 150° = sin 30°
        // sin 210° = −sin 30°
        private static ExactValue? ExactSine(int? steps)
        {
            if (steps is not int step) return null;

            step = (step % 24 + 24) % 24;
            if (step <= 6) return QuarterSines[step];
            if (step <= 12) return QuarterSines[12 - step];
            if (step <= 18) return ExactValue.Negate(QuarterSines[step - 12]);

            return ExactValue.Negate(QuarterSines[24 - step]);
        }

        // the steps from −90° to 90° whose sine is the value; null for a value that is none of them:
        // 1/2 → 2, that is 30°
        private static int? SineSteps(ExactValue? value)
        {
            if (value == null) return null;

            for (int step = -6; step <= 6; step++)
            {
                if (value.Equals(ExactSine(step))) return step;
            }

            return null;
        }

        // the steps from −75° to 75° whose tangent is the value; null for a value that is none of them:
        // 1 → 3, that is 45°
        private static int? TangentSteps(ExactValue? value)
        {
            if (value == null) return null;

            for (int step = -5; step <= 5; step++)
            {
                if (value.Equals(ExactValue.Divide(ExactSine(step), ExactSine(step + 6)))) return step;
            }

            return null;
        }

        // 90° minus the angle, in steps, which turns sin⁻¹ into cos⁻¹ and tan⁻¹ into cot⁻¹
        private static int? Complement(int? steps)
        {
            return 6 - steps;
        }

        private static ExactValue? Reciprocal(ExactValue? value)
        {
            return ExactValue.Divide(ExactValue.FromInteger(1), value);
        }

        // the direction of the point (x, y) in steps, from −180° to 180°; null between two steps:
        // (1, 1)  → 3, that is 45°
        // (−1, 1) → 9, that is 135°
        //
        // the tangent alone gives the same for (1, −1) and (−1, 1), so a point left of the axis is turned by 180°
        private static int? DirectionSteps(ExactValue? x, ExactValue? y)
        {
            if (x == null || y == null) return null;
            if (x.IsZero) return y.Sign > 0 ? 6 : -6;

            int? steps = TangentSteps(ExactValue.Divide(y, x));
            if (steps is not int step || x.Sign > 0) return steps;

            return y.Sign >= 0 ? step + 12 : step - 12;
        }

        // a number of steps as an exact angle in the angle unit:
        // 2 → 30°, π/6 or 100/3 gradians
        private ExactValue? ExactAngle(int? steps)
        {
            if (steps is not int step) return null;

            return AngleMode switch
            {
                AngleMode.Radians => ExactValue.Multiply(ExactValue.Pi, ExactValue.FromRational(new Rational(step, 12))),
                AngleMode.Gradians => ExactValue.FromRational(new Rational(step * 50, 3)),
                _ => ExactValue.FromInteger(step * 15)
            };
        }


        // === failure ===

        // records the first failure; returns 0, so a caller can return the call itself
        private double Fail(EvaluationError error)
        {
            if (_error == EvaluationError.None) _error = error;
            return 0;
        }
    }
}
