using System;
using System.Numerics;

namespace FluentMath.Models
{
    // what went wrong:
    // - Syntax: the formula does not parse (2+×3)
    // - DivideByZero: 1÷0
    // - Domain: the formula has no real result (√−1, ln(0))
    // - Overflow: the result is too large for a double (200!)
    // - Argument: bounds the wrong way round or not whole (RanInt#(6,1))
    // - TimeOut: a Σ, a Π, an integral or a derivative that ran out of work before its result was good enough
    // (DivideByZero, Domain and Overflow all show as "Math ERROR", see ResultFormatter.ErrorToText)
    public enum EvaluationError
    {
        None,
        Syntax,
        DivideByZero,
        Domain,
        Overflow,
        Argument,
        TimeOut
    }


    // the unit the trigonometric functions read; degrees by default, as on a Casio:
    // sin(90)  = 1 in degrees
    // sin(π÷2) = 1 in radians
    // sin(100) = 1 in gradians
    public enum AngleMode
    {
        Degrees,
        Radians,
        Gradians
    }


    // the result form, the shape a result is shown in:
    // - Decimal: 2.33333333333
    // - Improper: 7/3
    // - Mixed: 2 1/3
    // - Recurring: 2.3 with the bar over the 3
    // - PrimeFactors: 2³×3²×5 for 360 (FACT key)
    // - Engineering: 12.345×10³ for 12345 (ENG key)
    // - Sexagesimal: 2°30′0″ for 2.5 (°′″ key)
    //
    // the S⇔D key cycles the exact form (Improper or Mixed), Recurring and Decimal;
    // SHIFT S⇔D swaps Improper and Mixed
    // (a form with roots or π is drawn alike as Improper and as Mixed)
    public enum AnswerForm
    {
        Decimal,
        Improper,
        Mixed,
        Recurring,
        PrimeFactors,
        Engineering,
        Sexagesimal
    }


    // one value, or the pair a Casio shows for a division with remainder and for Pol and Rec:
    // 17÷R5    → Q=3, R=2
    // Pol(3,4) → r=5, θ=53.1301023542
    //
    // a pair needs ÷R as the last operation of the formula, or Pol or Rec as the whole formula;
    // anywhere else, and in Ans, only its first value counts:
    // 1+Pol(3,4) → 6
    public enum ResultKind
    {
        Single,
        QuotientRemainder,
        Polar,
        Rectangular
    }


    // a number as the evaluator carries it: the double, and the exact value while every step was exact
    //
    // with an exact value the double is read off it, so both say the same:
    // √2×√2       = 2, not 2.0000000000000004
    // 1÷(√2×√2−2) → Math ERROR
    // (a plain double converts without an exact value; a constant is made exact on purpose, see Whole)
    public readonly struct MathValue
    {
        public double Value { get; }
        public ExactValue? Exact { get; }
        public bool IsSexagesimal { get; } // an angle in °′″; every operator below drops it but the sign (−2°30′)

        public MathValue(double value, ExactValue? exact = null) : this(value, exact, false) { }

        private MathValue(double value, ExactValue? exact, bool sexagesimal)
        {
            Value = exact != null ? exact.ToDouble() : value;
            Exact = exact;
            IsSexagesimal = sexagesimal;
        }

        public MathValue AsSexagesimal(bool sexagesimal) => new MathValue(Value, Exact, sexagesimal);

        // a whole number with its exact value;
        // from 2⁵³ up it gets none, since a double skips whole numbers there:
        // 3   → 3, exact
        // 2⁵³ → 2⁵³, only a double
        public static MathValue Whole(double value)
        {
            if (Math.Abs(value) >= 9007199254740992) return new MathValue(value);

            return new MathValue(value, ExactValue.FromInteger(new BigInteger(value)));
        }

        public static implicit operator MathValue(double value) => new MathValue(value);

        public static MathValue operator +(MathValue left, MathValue right)
        {
            return new MathValue(left.Value + right.Value, ExactValue.Add(left.Exact, right.Exact));
        }

        public static MathValue operator -(MathValue left, MathValue right)
        {
            return new MathValue(left.Value - right.Value, ExactValue.Subtract(left.Exact, right.Exact));
        }

        public static MathValue operator -(MathValue value)
        {
            return new MathValue(-value.Value, ExactValue.Negate(value.Exact), value.IsSexagesimal);
        }

        public static MathValue operator *(MathValue left, MathValue right)
        {
            return new MathValue(left.Value * right.Value, ExactValue.Multiply(left.Exact, right.Exact));
        }

        // the caller has ruled out a zero divisor
        public static MathValue operator /(MathValue left, MathValue right)
        {
            return new MathValue(left.Value / right.Value, ExactValue.Divide(left.Exact, right.Exact));
        }
    }


    // the outcome of one evaluation; check IsSuccess first, a failure carries no value
    // (not an exception; half-typed input is the normal state here)
    public readonly struct EvaluationResult
    {
        public bool IsSuccess { get; }
        public EvaluationError Error { get; }
        public ResultKind Kind { get; }

        public MathValue FirstValue { get; } // the single value or the first of a pair, which is also what Ans takes
        public MathValue SecondValue { get; } // the remainder, the angle or y; 0 for a single value

        public double Value => FirstValue.Value;
        public double Second => SecondValue.Value;

        private EvaluationResult(bool isSuccess, MathValue value, EvaluationError error, ResultKind kind, MathValue second)
        {
            IsSuccess = isSuccess;
            FirstValue = value;
            Error = error;
            Kind = kind;
            SecondValue = second;
        }

        public static EvaluationResult Success(MathValue value)
        {
            return new EvaluationResult(true, value, EvaluationError.None, ResultKind.Single, 0);
        }

        public static EvaluationResult Pair(ResultKind kind, MathValue first, MathValue second)
        {
            return new EvaluationResult(true, first, EvaluationError.None, kind, second);
        }

        public static EvaluationResult Failure(EvaluationError error)
        {
            return new EvaluationResult(false, 0, error, ResultKind.Single, 0);
        }
    }
}
