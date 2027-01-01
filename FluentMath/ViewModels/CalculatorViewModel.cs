using FluentMath.Engines;
using FluentMath.Models;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace FluentMath.ViewModels
{
    // the calculator view model:
    // the one translator between the keys of both calculator pages and the input engine
    //
    // - keys: every key sends its CommandParameter through InputCommand, and AddToTextBox turns it into a call of
    //   MathInputManager, a switch of a layer or a mode, or a switch of the result form
    // - equals key: evaluates the formula with MathEvaluator and shows the result in its first result form
    // - display: the formula, the caret and the result are published as tokens after every key
    // - history: every successful = is added to History
    //
    // a new key is a XAML change plus one arm in the switch of AddToTextBox
    public class CalculatorViewModel : INotifyPropertyChanged
    {
        // === fields ===

        private readonly MathInputManager _inputManager = new MathInputManager();
        private readonly MathEvaluator _evaluator = new MathEvaluator();

        // the settings of the settings page;
        // handed in and read at every use, never copied, so a change there counts at once
        private readonly CalculatorSettings _settings;

        private bool _isShowingResult; // the input line shows a result; the next key drops it or carries it on

        // the result form of the shown result;
        // the S⇔D key cycles it, every = starts at the result form of the settings (see FirstAnswerForm)
        private AnswerForm _answerForm;

        // a fraction shows mixed rather than improper (2 1/3 rather than 7/3);
        // SHIFT S⇔D swaps it, every = starts at the fraction form of the settings
        private bool _mixedFraction;

        // the shown result, both values of a pair included
        // (LastAnswer of the evaluator keeps only its first value)
        private EvaluationResult _result;

        private int _engineeringExponent; // the power of ten the engineering result form writes the result over

        // every successful =, newest first;
        // shared with the caller, which saves it
        public CalculationHistory History { get; }


        // === display ===

        // the input line as LaTeX
        // (only the tests read it; the display draws InputTokens)
        private string _inputAndResultText = "0";
        public string InputAndResultText
        {
            get => _inputAndResultText;
            set
            {
                if (_inputAndResultText != value)
                {
                    _inputAndResultText = value;
                    OnPropertyChanged();
                }
            }
        }

        // the calculation line as tokens, the snapshot CalculationText holds as LaTeX
        // (a copy, since the input manager clears its root list in place when the next calculation starts)
        private IReadOnlyList<MathToken> _calculationTokens = new List<MathToken>();
        public IReadOnlyList<MathToken> CalculationTokens
        {
            get => _calculationTokens;
            set
            {
                _calculationTokens = value;
                OnPropertyChanged();
            }
        }

        // the input line as tokens, and where the caret stands in it:
        // - while typing: the live formula and its caret
        // - a result: the result tokens and no caret
        // - an error: no tokens and no caret, the error text instead
        // (CaretTokens is matched by list identity, which tells two empty slots apart)
        private IReadOnlyList<MathToken> _inputTokens = new List<MathToken>();
        public IReadOnlyList<MathToken> InputTokens => _inputTokens;

        public IReadOnlyList<MathToken> CaretTokens { get; private set; }
        public int CaretIndex { get; private set; }
        public string InputErrorText { get; private set; }

        private void PublishInputDisplay(IReadOnlyList<MathToken> tokens,
            IReadOnlyList<MathToken> caretTokens, int caretIndex, string errorText)
        {
            _inputTokens = tokens;
            CaretTokens = caretTokens;
            CaretIndex = caretIndex;
            InputErrorText = errorText;

            // raises InputTokens every time, also for the same list:
            // while typing, the list stays the same object and only its contents move
            OnPropertyChanged(nameof(InputTokens));
        }

        // the calculation line as LaTeX
        // (only the tests read it; the display draws CalculationTokens)
        private string _calculationText = "";
        public string CalculationText
        {
            get => _calculationText;
            set
            {
                if (_calculationText != value)
                {
                    _calculationText = value;
                    OnPropertyChanged();
                }
            }
        }


        // === angle key ===

        // the angle unit, held by the settings;
        // the angle key sets it here, and its key label follows it
        public AngleMode CurrentAngleMode
        {
            get => _settings.AngleMode;
            set
            {
                if (_settings.AngleMode == value) return;

                _settings.AngleMode = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(AngleModeLabel));
            }
        }

        // the key label of the angle key: the three letters a Casio prints for the angle unit
        public string AngleModeLabel
        {
            get
            {
                if (CurrentAngleMode == AngleMode.Radians) return "RAD";
                if (CurrentAngleMode == AngleMode.Gradians) return "GRA";

                return "DEG";
            }
        }

        // sets the angle unit from the sign of a key:
        // the angle key sends cmd_angle_cycle;
        // the three direct signs stay for the tests that press them
        private void SetAngleMode(string sign)
        {
            if (sign == "cmd_angle_cycle") { CurrentAngleMode = NextAngleMode(CurrentAngleMode); }
            else if (sign == "cmd_angle_rad") { CurrentAngleMode = AngleMode.Radians; }
            else if (sign == "cmd_angle_gra") { CurrentAngleMode = AngleMode.Gradians; }
            else { CurrentAngleMode = AngleMode.Degrees; }
        }

        // the angle unit after current: degrees, radians, gradians and round again, in the setup order of a Casio
        private static AngleMode NextAngleMode(AngleMode current)
        {
            if (current == AngleMode.Degrees) return AngleMode.Radians;
            if (current == AngleMode.Radians) return AngleMode.Gradians;

            return AngleMode.Degrees;
        }


        // === shift layer ===

        // every key with a second function is two buttons in one cell, one per layer;
        // IsNormalLayer and IsShiftLayer show one of the two
        // (plain bools, which x:Bind converts, so the view model stays free of WinUI and testable)
        private bool _isShiftLayer;

        public bool IsNormalLayer => !_isShiftLayer;

        public bool IsShiftLayer => _isShiftLayer;


        // === trig panel ===

        // --- latches ---
        // the inverse latch and the hyperbolic latch pick which of the four grids of the trig panel is up,
        // as the shift key picks a layer
        private bool _isTrigInverseLatched;      // sin becomes sin⁻¹
        private bool _isTrigHyperbolicLatched;   // sin becomes sinh

        public bool IsTrigInverseLatched => _isTrigInverseLatched;

        public bool IsTrigInverseUnlatched => !_isTrigInverseLatched;

        public bool IsTrigHyperbolicLatched => _isTrigHyperbolicLatched;

        public bool IsTrigHyperbolicUnlatched => !_isTrigHyperbolicLatched;

        // --- which grid is up ---
        // one property per grid, since a function binding does not reliably re-evaluate on its second argument
        public bool ShowTrigPlain => !_isTrigInverseLatched && !_isTrigHyperbolicLatched;

        public bool ShowTrigInverse => _isTrigInverseLatched && !_isTrigHyperbolicLatched;

        public bool ShowTrigHyperbolic => !_isTrigInverseLatched && _isTrigHyperbolicLatched;

        public bool ShowTrigInverseHyperbolic => _isTrigInverseLatched && _isTrigHyperbolicLatched;

        // drops both latches;
        // called when the trig panel closes, so it opens on its plain grid the next time
        public void ResetTrigLatches()
        {
            if (!_isTrigInverseLatched && !_isTrigHyperbolicLatched) return;

            _isTrigInverseLatched = false;
            _isTrigHyperbolicLatched = false;

            PublishTrigLayers();
        }

        private void ToggleTrigLatch(string sign)
        {
            if (sign == "cmd_trig_inv") { _isTrigInverseLatched = !_isTrigInverseLatched; }
            else { _isTrigHyperbolicLatched = !_isTrigHyperbolicLatched; }

            PublishTrigLayers();
        }

        private void PublishTrigLayers()
        {
            OnPropertyChanged(nameof(IsTrigInverseLatched));
            OnPropertyChanged(nameof(IsTrigInverseUnlatched));
            OnPropertyChanged(nameof(IsTrigHyperbolicLatched));
            OnPropertyChanged(nameof(IsTrigHyperbolicUnlatched));

            OnPropertyChanged(nameof(ShowTrigPlain));
            OnPropertyChanged(nameof(ShowTrigInverse));
            OnPropertyChanged(nameof(ShowTrigHyperbolic));
            OnPropertyChanged(nameof(ShowTrigInverseHyperbolic));
        }


        // === commands ===

        public ICommand InputCommand { get; }
        public ICommand CalculateCommand { get; }
        public ICommand ClearCommand { get; }
        public ICommand BackspaceCommand { get; }
        public ICommand ToggleAnswerFormCommand { get; }


        // === constructor ===

        // settings of its own at their defaults, for a caller without shared ones
        public CalculatorViewModel() : this(new CalculatorSettings()) { }

        // a history of its own for a caller that does not keep one
        public CalculatorViewModel(CalculatorSettings settings) : this(settings, new CalculationHistory()) { }

        public CalculatorViewModel(CalculatorSettings settings, CalculationHistory history)
        {
            _settings = settings;
            History = history;

            InputCommand = new RelayCommand<string>(AddToTextBox);
            CalculateCommand = new RelayCommand<object>(_ => CalculateResult());
            ClearCommand = new RelayCommand<object>(_ => ClearAll());
            BackspaceCommand = new RelayCommand<object>(_ => Backspace());
            ToggleAnswerFormCommand = new RelayCommand<object>(_ => ToggleAnswerForm());

            // publishes the empty formula, so the input line shows its 0 and the caret before the first key
            PublishInput();
        }


        // === input handling ===

        // types the sign of a key:
        // an edit of the formula, or a switch of the shift layer, a latch, the angle unit or the result form
        //
        // three kinds of sign:
        // - a "cmd_" keyword: anything structural
        // - a bare operator: + - * /
        // - a digit or the decimal point
        // (a key of a panel sends its sign the same way as a key of the keypad)
        private void AddToTextBox(string sign)
        {
            // the shift key only swaps the layer and touches neither the formula nor a shown result
            if (sign == "cmd_shift")
            {
                ToggleShift();
                return;
            }

            // the inverse latch and the hyperbolic latch only swap the grid of the trig panel, as the shift key does
            if (sign == "cmd_trig_inv" || sign == "cmd_trig_hyp")
            {
                ToggleTrigLatch(sign);
                return;
            }

            // the angle key only switches the angle unit, a mode rather than an input
            if (sign.StartsWith("cmd_angle_"))
            {
                SetAngleMode(sign);
                return;
            }

            // --- revisit: keys drawn before they compute ---
            // the memory-button waits on the variable store;
            // a key of NotImplementedKeys returns here, since the fall-through would clear a shown result to a bare 0
            // trigger: the branch that implements one takes it out of NotImplementedKeys and Vocabulary.NotImplemented
            if (NotImplementedKeys.Contains(sign)) return;

            // a view key changes the result form and leaves the formula alone, like the three kinds of key above
            if (sign == "cmd_prime")
            {
                ShowPrimeFactors();
                return;
            }

            if (sign == "cmd_eng" || sign == "cmd_eng_back")
            {
                ShowEngineering(towardsSmallerPowers: sign == "cmd_eng");
                return;
            }

            if (sign == "cmd_frac_swap")
            {
                SwapFractionForm();
                return;
            }

            if (sign == "cmd_degrees")
            {
                ShowDecimalDegrees();
                return;
            }

            // the °′″ key is a view key only on a shown result;
            // during input it types a °′″ marker (below)
            if (sign == "cmd_dms" && _isShowingResult)
            {
                ToggleSexagesimal();
                return;
            }

            if (_isShowingResult) BeginInputAfterResult(sign);

            // an empty formula gets the 0 it shows typed in, so a key that reads an operand finds it standing there:
            // - a key that continues from a result, except the mixed fraction, whose empty template is the point
            // - the °′″ key, whose marker stands behind the 0
            //
            // x²         → 0²
            // °′″ 39 °′″ → 0°39′
            // (only at the root; an empty slot shows a box, not a 0)
            if (((ContinuesFromResult(sign) && sign != "cmd_frac_mixed") || sign == "cmd_dms")
                && _inputManager.RootTokens.Count == 0)
            {
                _inputManager.AddNumber("0");
            }

            if (sign.StartsWith("cmd_"))
            {
                switch (sign)
                {
                    case "cmd_nav_left":
                        _inputManager.Move(NavDirection.Left);
                        break;
                    case "cmd_nav_right":
                        _inputManager.Move(NavDirection.Right);
                        break;
                    case "cmd_nav_up":
                        _inputManager.Move(NavDirection.Up);
                        break;
                    case "cmd_nav_down":
                        _inputManager.Move(NavDirection.Down);
                        break;

                    case "cmd_sqrt":
                        _inputManager.StartRoot(customIndex: false);
                        break;

                    case "cmd_root_n":
                        _inputManager.StartRoot(customIndex: true);
                        break;

                    case "cmd_pow_n":
                        _inputManager.StartPower();
                        break;

                    // x²: a power with the 2 typed in;
                    // the step to the right leaves the exponent, so typing goes on after the power:
                    // 5 x² + 1 → 5²+1
                    case "cmd_pow_2":
                        _inputManager.StartPower();
                        _inputManager.AddNumber("2");
                        _inputManager.Move(NavDirection.Right);
                        break;

                    case "cmd_ans":
                        _inputManager.AddAns();
                        break;

                    case "cmd_exp":
                        _inputManager.StartScientific();
                        break;

                    case "cmd_fact":
                        _inputManager.AddPostfix("!");
                        break;

                    case "cmd_inv":
                        _inputManager.AddPostfix("inv");
                        break;

                    case "cmd_percent":
                        _inputManager.AddPostfix("%");
                        break;

                    case "cmd_dms":
                        _inputManager.AddSexagesimalMarker();
                        break;

                    case "cmd_sin":
                        _inputManager.StartFunction("sin");
                        break;

                    case "cmd_cos":
                        _inputManager.StartFunction("cos");
                        break;

                    case "cmd_tan":
                        _inputManager.StartFunction("tan");
                        break;

                    case "cmd_asin":
                        _inputManager.StartFunction("arcsin");
                        break;

                    case "cmd_acos":
                        _inputManager.StartFunction("arccos");
                        break;

                    case "cmd_atan":
                        _inputManager.StartFunction("arctan");
                        break;

                    case "cmd_sinh":
                        _inputManager.StartFunction("sinh");
                        break;

                    case "cmd_cosh":
                        _inputManager.StartFunction("cosh");
                        break;

                    case "cmd_tanh":
                        _inputManager.StartFunction("tanh");
                        break;

                    case "cmd_asinh":
                        _inputManager.StartFunction("arsinh");
                        break;

                    case "cmd_acosh":
                        _inputManager.StartFunction("arcosh");
                        break;

                    case "cmd_atanh":
                        _inputManager.StartFunction("artanh");
                        break;

                    case "cmd_sec":
                        _inputManager.StartFunction("sec");
                        break;

                    case "cmd_csc":
                        _inputManager.StartFunction("csc");
                        break;

                    case "cmd_cot":
                        _inputManager.StartFunction("cot");
                        break;

                    case "cmd_asec":
                        _inputManager.StartFunction("arcsec");
                        break;

                    case "cmd_acsc":
                        _inputManager.StartFunction("arccsc");
                        break;

                    case "cmd_acot":
                        _inputManager.StartFunction("arccot");
                        break;

                    case "cmd_sech":
                        _inputManager.StartFunction("sech");
                        break;

                    case "cmd_csch":
                        _inputManager.StartFunction("csch");
                        break;

                    case "cmd_coth":
                        _inputManager.StartFunction("coth");
                        break;

                    case "cmd_asech":
                        _inputManager.StartFunction("arsech");
                        break;

                    case "cmd_acsch":
                        _inputManager.StartFunction("arcsch");
                        break;

                    case "cmd_acoth":
                        _inputManager.StartFunction("arcoth");
                        break;

                    case "cmd_abs":
                        _inputManager.StartFunction("abs");
                        break;

                    case "cmd_floor":
                        _inputManager.StartFunction("floor");
                        break;

                    case "cmd_ceil":
                        _inputManager.StartFunction("ceil");
                        break;

                    case "cmd_int":
                        _inputManager.StartFunction("int");
                        break;

                    case "cmd_intg":
                        _inputManager.StartFunction("intg");
                        break;

                    // the functions of two arguments open in their first argument;
                    // the right arrow key walks on into the second
                    case "cmd_gcd":
                        _inputManager.StartFunction("gcd");
                        break;

                    case "cmd_lcm":
                        _inputManager.StartFunction("lcm");
                        break;

                    case "cmd_ranint":
                        _inputManager.StartFunction("ranint");
                        break;

                    case "cmd_rndfix":
                        _inputManager.StartFunction("rndfix");
                        break;

                    case "cmd_rnd":
                        _inputManager.StartFunction("rnd");
                        break;

                    case "cmd_rand":
                        _inputManager.AddRandom();
                        break;

                    // nPr stands between n and r as an operator, written with the letter a Casio uses:
                    // 5 nPr 2 → 5P2
                    // (nCr further down likewise)
                    case "cmd_npr":
                        _inputManager.AddOperator("P");
                        break;

                    case "cmd_div_r":
                        _inputManager.AddOperator("÷R");
                        break;

                    case "cmd_pol":
                        _inputManager.StartFunction("pol");
                        break;

                    case "cmd_rec":
                        _inputManager.StartFunction("rec");
                        break;

                    case "cmd_ncr":
                        _inputManager.AddOperator("C");
                        break;

                    // the calculus structures open in their first slot;
                    // x is the variable they run over (cmd_x)
                    case "cmd_integral":
                        _inputManager.StartLargeOperator(LargeOperatorKind.Integral);
                        break;

                    case "cmd_derivative":
                        _inputManager.StartDerivative();
                        break;

                    case "cmd_sum":
                        _inputManager.StartLargeOperator(LargeOperatorKind.Sum);
                        break;

                    case "cmd_product":
                        _inputManager.StartLargeOperator(LargeOperatorKind.Product);
                        break;

                    case "cmd_x":
                        _inputManager.AddVariable();
                        break;

                    // the eleven decimal prefixes, each a postfix under the name its key carries
                    default:
                        if (sign.StartsWith(PrefixCommand))
                        {
                            _inputManager.AddPostfix(sign.Substring(PrefixCommand.Length));
                        }
                        break;

                    case "cmd_pi":
                        _inputManager.AddConstant("pi");
                        break;

                    case "cmd_e":
                        _inputManager.AddConstant("e");
                        break;

                    case "cmd_paren_open":
                        _inputManager.AddBracket(open: true);
                        break;

                    case "cmd_paren_close":
                        _inputManager.AddBracket(open: false);
                        break;

                    case "cmd_frac":
                        _inputManager.StartFraction();
                        break;

                    case "cmd_frac_mixed":
                        _inputManager.StartMixedFraction();
                        break;

                    case "cmd_pow_e":
                        _inputManager.StartPowerOfE();
                        break;

                    // log is the common logarithm, as on an FX-991;
                    // a chosen base is a key of its own
                    case "cmd_log":
                        _inputManager.StartLogarithm(customBase: false);
                        break;

                    case "cmd_log_b":
                        _inputManager.StartLogarithm(customBase: true);
                        break;

                    case "cmd_ln":
                        _inputManager.StartFunction("ln");
                        break;
                }
            }
            else if (IsOperator(sign))
            {
                _inputManager.AddOperator(sign);
            }
            else
            {
                _inputManager.AddNumber(sign);
            }

            // republishes the display after every key, since the input engine has no change notification
            PublishInput();
        }

        // set by the display from its layout style;
        // the input engine knows no display
        public bool UseDisplayFractions { get; set; }

        // the key label of the decimal key: the decimal mark of the settings
        // (the decimal key types a dot either way)
        public string DecimalMarkLabel => _settings.DecimalMarkText;

        // raises every key label that follows a setting: the angle key and the decimal key;
        // a cached page calls it on its way back, since the settings page writes the settings directly
        public void RefreshSettingLabels()
        {
            OnPropertyChanged(nameof(CurrentAngleMode));
            OnPropertyChanged(nameof(AngleModeLabel));
            OnPropertyChanged(nameof(DecimalMarkLabel));
        }

        // publishes the formula and its caret to the input line;
        //
        // only the LaTeX of the input line asks for addresses, since it is the only line a click places the caret in
        private void PublishInput()
        {
            InputAndResultText = _inputManager.GetLatexString(withCursor: true, withAddresses: true,
                displayFractions: UseDisplayFractions);

            // an empty formula shows a 0 with the caret behind it, so the display is never blank
            if (_inputManager.RootTokens.Count == 0)
            {
                List<MathToken> zero = new List<MathToken> { new MathToken(TokenType.Number, "0") };
                PublishInputDisplay(zero, zero, 1, null);
                return;
            }

            PublishInputDisplay(_inputManager.RootTokens,
                _inputManager.ActiveTokens, _inputManager.ActiveCursorIndex, null);
        }

        // whether a click in the input line can place the caret;
        // the drawn 0 of an empty formula holds one position only
        public bool CanPlaceCursor => _inputManager.RootTokens.Count > 0;

        // a click in the input line:
        // the caret moves to the address of the click;
        // an address the input manager cannot use changes nothing
        public void PlaceCursor(string address)
        {
            if (!CanPlaceCursor) return;

            // types a shown result in as the formula first, since the address was worked out against the result
            // (a seed shaped unlike the drawing keeps the caret where the seed left it)
            bool seeded = false;
            if (_isShowingResult)
            {
                SeedWithShownResult();
                seeded = true;
            }

            if (!_inputManager.SetCursorPosition(address) && !seeded) return;

            // clicking into the formula is editing it, the same way an arrow key after = is
            _isShowingResult = false;
            PublishInput();
        }

        // the first key after a result:
        // - an operator, or a key that continues from a result: carries the result on
        // - an arrow key: edits the formula that was evaluated
        // - any other key: starts over
        //
        // after 2+3 = 5:
        // +    → 5+
        // x²   → 5²
        // left → 2+3
        // 7    → 7
        private void BeginInputAfterResult(string sign)
        {
            _isShowingResult = false;

            if (sign.StartsWith("cmd_nav_")) return; // the tree still holds the formula that was evaluated

            if (IsOperator(sign) || ContinuesFromResult(sign))
            {
                SeedWithShownResult();
                if (TakesTheOperandBefore(sign)) _inputManager.EncloseIfCompound();
                return;
            }

            _inputManager.Clear();
        }

        // the keys that take the operand on their left as a whole, so a compound result goes in brackets;
        // not EXP, which acts as a times sign:
        // −5, then x²    → (−5)²
        // −5, then nCr   → (−5)C
        // −5, then EXP 3 → −5×10³
        private static bool TakesTheOperandBefore(string sign)
        {
            return (ContinuesFromResult(sign) && sign != "cmd_exp") || sign == "cmd_npr" || sign == "cmd_ncr";
        }

        // types the shown result in as the new formula, exactly as the input line shows it, not as an Ans token:
        // - a pair: its first value (Q=3, R=2 → 3)
        // - prime factors: the product of prime powers (2³×3²×5)
        // - °′″: the angle with real markers (2°30′0″)
        // - a fraction, also behind a recurring decimal: the fraction, improper or mixed (7/3, 2 1/3)
        // - another exact form: real roots and π (2√2)
        // - a decimal: the written digits, with the full value behind them (0.333333333333)
        // - a power of ten or a prefix: the digits over the power or the prefix, with the full value behind them
        //   (12.345×10³, 12.345k)
        private void SeedWithShownResult() => SeedWithShownResult(_inputManager);

        // types the shown result into target;
        // a second input manager gives the value a history entry inserts
        private void SeedWithShownResult(MathInputManager target)
        {
            MathValue value = _result.FirstValue;

            if (_answerForm == AnswerForm.PrimeFactors && ResultFormatter.TryPrimeFactors(value.Value, out var factors))
            {
                target.SeedWithTokens(ResultFormatter.PrimeFactorTokens(factors));
                return;
            }

            List<MathToken>? angle = _answerForm == AnswerForm.Sexagesimal
                ? ResultFormatter.SexagesimalTokens(value.Value, asInput: true)
                : null;

            if (angle != null)
            {
                target.SeedWithTokens(angle, value);
                return;
            }

            AnswerForm form = _answerForm == AnswerForm.Recurring ? ExactForm() : _answerForm;

            if (form == AnswerForm.Improper || form == AnswerForm.Mixed)
            {
                if (ResultFormatter.TryFraction(value, out long numerator, out long denominator))
                {
                    if (form == AnswerForm.Mixed && Math.Abs(numerator) > denominator)
                    {
                        target.SeedWithMixedFraction(numerator / denominator,
                            Math.Abs(numerator % denominator), denominator);
                        return;
                    }

                    target.SeedWithFraction(numerator, denominator);
                    return;
                }

                List<MathToken>? exact = ResultFormatter.ExactFormTokens(value, asInput: true);
                if (exact != null)
                {
                    target.SeedWithTokens(exact);
                    return;
                }
            }

            WrittenDecimal written = _answerForm == AnswerForm.Engineering
                ? ResultFormatter.Engineering(value.Value, _engineeringExponent, _settings.NumberFormat, _settings.UsePrefixes)
                : ResultFormatter.Write(value.Value, _settings.NumberFormat);

            if (written.Exponent is not int exponent)
            {
                target.SeedWithValue(written.Digits, value);
                return;
            }

            // the digits stand for the value over the power of ten, so they carry that value
            MathValue power = new MathValue(Math.Pow(10, exponent),
                ExactValue.Power(ExactValue.FromInteger(10), ExactValue.FromInteger(exponent)));
            MathValue mantissa = value / power;

            if (written.Prefix != null) target.SeedWithPrefix(written.Digits, mantissa, written.Prefix);
            else target.SeedWithScientific(written.Digits, mantissa, exponent);
        }

        // the keys that read an operand on their left;
        // on a shown result they carry it on, as on a Casio:
        // 5 = x² → 5²
        // 5 = !  → 5!
        // (a key missing here clears the result to a bare 0)
        // (CommandVocabularyTests presses every key on a result)
        private static bool ContinuesFromResult(string sign)
        {
            return sign == "cmd_fact"
                || sign == "cmd_inv"
                || sign == "cmd_percent"
                || sign == "cmd_pow_2"
                || sign == "cmd_pow_n"
                || sign == "cmd_frac"
                || sign == "cmd_frac_mixed"
                || sign == "cmd_exp"
                || sign.StartsWith(PrefixCommand);
        }

        private const string PrefixCommand = "cmd_prefix_"; // the sign of every decimal prefix key starts with it, e.g. "cmd_prefix_kilo"

        // whether the sign stands between two operands: the arithmetic signs, nPr, nCr and the division with remainder
        private static bool IsOperator(string sign)
        {
            return sign == "+" || sign == "-" || sign == "*" || sign == "/"
                || sign == "cmd_npr" || sign == "cmd_ncr" || sign == "cmd_div_r";
        }

        // the keys drawn but computing nothing
        // (see the revisit tag in AddToTextBox)
        private static readonly HashSet<string> NotImplementedKeys = new HashSet<string>
        {
            "cmd_memory"
        };

        private void ToggleShift()
        {
            _isShiftLayer = !_isShiftLayer;

            OnPropertyChanged(nameof(IsNormalLayer));
            OnPropertyChanged(nameof(IsShiftLayer));
        }

        // =: evaluates the formula and shows the result in its first result form, or the error;
        // false on an error (a view key pressed during input reads it)
        //
        // the formula stays in the tree, so a Math ERROR can be corrected rather than retyped
        private bool CalculateResult()
        {
            // the calculation line shows the formula as read, with brackets around a product that binds
            // tighter than the division before it:
            // 6÷2(1+2) → 6÷(2(1+2))=
            List<MathToken> asRead = MathEvaluator.CloneWithImpliedBrackets(_inputManager.RootTokens);

            string readLatex = asRead.Count == 0
                ? "0"
                : LatexHelper.GetListLatex(asRead, new LatexRenderContext(null, false, UseDisplayFractions));

            CalculationText = readLatex + "=";
            CalculationTokens = asRead;

            _evaluator.AngleMode = _settings.AngleMode;
            _evaluator.NumberFormat = _settings.NumberFormat;

            EvaluationResult result = _evaluator.Evaluate(_inputManager.RootTokens);
            if (!result.IsSuccess)
            {
                ShowError(result.Error);
                return false;
            }

            _evaluator.LastAnswer = result.FirstValue;
            _result = result;
            _mixedFraction = _settings.MixedFirst;
            _answerForm = FirstAnswerForm();
            PublishResult();
            _isShowingResult = true;

            // adds the formula as typed and the result as it stands now to the history,
            // as copies the next key cannot reach
            // (= on an empty formula is no calculation worth keeping)
            if (_inputManager.RootTokens.Count > 0)
            {
                // the value as the next key would carry the result on, the full value behind the digits
                MathInputManager value = new MathInputManager();
                SeedWithShownResult(value);

                History.Add(new HistoryEntry(MathTokenCloner.CloneList(_inputManager.RootTokens),
                    MathTokenCloner.CloneList(_inputTokens), value.RootTokens));
            }

            return true;
        }

        private void PublishResult()
        {
            NumberFormat format = _settings.NumberFormat;
            List<MathToken> tokens;

            if (_answerForm == AnswerForm.Engineering)
            {
                WrittenDecimal written = ResultFormatter.Engineering(_result.Value, _engineeringExponent,
                    format, _settings.UsePrefixes);

                InputAndResultText = ResultFormatter.ToLatex(written);
                tokens = ResultFormatter.ToTokens(written);
            }
            else
            {
                InputAndResultText = ResultFormatter.ToLatex(_result, _answerForm, UseDisplayFractions, format);
                tokens = ResultFormatter.ToTokens(_result, _answerForm, UseDisplayFractions, format);
            }

            PublishInputDisplay(tokens, null, 0, null);
        }

        // shows the error text in the input line;
        // the formula stays in the tree, so the arrow keys go back into the formula that failed
        private void ShowError(EvaluationError error)
        {
            _isShowingResult = false;

            InputAndResultText = ResultFormatter.ErrorToLatex(error);
            PublishInputDisplay(new List<MathToken>(), null, 0, ResultFormatter.ErrorToText(error));
        }

        // FACT key:
        // shows the result as a product of prime powers;
        // pressed again, it shows the decimal:
        // 360 → 2³×3²×5 → 360
        //
        // a result without prime factors is a Math ERROR:
        // 2.5 → Math ERROR
        // (during input it evaluates first)
        // (a pair uses its first value)
        private void ShowPrimeFactors()
        {
            if (!_isShowingResult && !CalculateResult()) return;

            if (_answerForm == AnswerForm.PrimeFactors)
            {
                _answerForm = AnswerForm.Decimal;
                PublishResult();
                return;
            }

            if (!ResultFormatter.TryPrimeFactors(_result.Value, out _))
            {
                ShowError(EvaluationError.Domain);
                return;
            }

            _result = EvaluationResult.Success(_result.FirstValue);
            _answerForm = AnswerForm.PrimeFactors;
            PublishResult();
        }

        // ENG key and SHIFT ENG:
        // shows the result over a power of ten that is a multiple of three
        // - the first ENG: one to three digits before the point
        // - the first SHIFT ENG: the next power up
        // - every press after: three powers further, until the mantissa would need a power itself
        //
        // 12345, ENG, ENG             → 12.345×10³ → 12345×10⁰
        // 12345, SHIFT ENG, SHIFT ENG → 0.012345×10⁶ → 0.000012345×10⁹
        // (during input it evaluates first)
        // (a pair uses its first value)
        private void ShowEngineering(bool towardsSmallerPowers)
        {
            if (!_isShowingResult && !CalculateResult()) return;

            double value = _result.Value;

            if (_answerForm != AnswerForm.Engineering)
            {
                int standard = ResultFormatter.EngineeringExponent(value);
                int first = towardsSmallerPowers ? standard : standard + 3;

                _engineeringExponent = ResultFormatter.CanWriteEngineering(value, first) ? first : standard;
                _result = EvaluationResult.Success(_result.FirstValue);
                _answerForm = AnswerForm.Engineering;
                PublishResult();
                return;
            }

            int next = _engineeringExponent + (towardsSmallerPowers ? -3 : 3);
            if (!ResultFormatter.CanWriteEngineering(value, next)) return;

            _engineeringExponent = next;
            PublishResult();
        }

        // °′″ key on a result:
        // switches the result between degrees, minutes and seconds and the decimal:
        // 2.5 → 2°30′0″ → 2.5
        // (a pair uses its first value)
        // (a value past the largest angle the form writes stays as it is)
        private void ToggleSexagesimal()
        {
            if (_answerForm == AnswerForm.Sexagesimal)
            {
                _answerForm = AnswerForm.Decimal;
                PublishResult();
                return;
            }

            if (!ResultFormatter.HasSexagesimalForm(_result.Value)) return;

            _result = EvaluationResult.Success(_result.FirstValue);
            _answerForm = AnswerForm.Sexagesimal;
            PublishResult();
        }

        // deg key:
        // shows the result in decimal degrees, from any result form:
        // 2°30′0″ → 2.5
        // (during input it evaluates first)
        private void ShowDecimalDegrees()
        {
            if (!_isShowingResult && !CalculateResult()) return;

            _answerForm = AnswerForm.Decimal;
            PublishResult();
        }

        // S⇔D key:
        // cycles the result through exact form, recurring decimal and decimal;
        // a form the result lacks is skipped:
        // 7/3 → 2.3̅ → 2.33333333333 → 7/3
        // 2√2 → 2.82842712475 → 2√2
        // (a pair switches both values together)
        // (a result of a logarithm or of e has only the fraction the numeric search finds)
        // (during input it evaluates first)
        private void ToggleAnswerForm()
        {
            if (!_isShowingResult && !CalculateResult()) return;

            AnswerForm[] cycle = { ExactForm(), AnswerForm.Recurring, AnswerForm.Decimal };
            int at = _answerForm == AnswerForm.Improper || _answerForm == AnswerForm.Mixed
                ? 0
                : Array.IndexOf(cycle, _answerForm);

            // every other result form goes to the decimal, where the cycle starts over
            if (at < 0)
            {
                _answerForm = AnswerForm.Decimal;
                PublishResult();
                return;
            }

            for (int step = 1; step < cycle.Length; step++)
            {
                AnswerForm next = cycle[(at + step) % cycle.Length];
                if (!HasForm(next)) continue;

                _answerForm = next;
                PublishResult();
                return;
            }
        }

        // SHIFT S⇔D, a b/c ⇔ d/c on a Casio:
        // swaps the fraction between improper and mixed, from any result form:
        // 7/3 → 2 1/3 → 7/3
        // (a proper fraction has no mixed form and shows as it is)
        // (a result without a fraction stays in its result form)
        // (during input it evaluates first)
        private void SwapFractionForm()
        {
            if (!_isShowingResult && !CalculateResult()) return;
            if (!HasForm(ResultFormatter.HasFractionForm)) return;

            _mixedFraction = !_mixedFraction;
            _answerForm = ExactForm();
            PublishResult();
        }

        // the exact form in the chosen fraction form;
        // improper where the result has no mixed form:
        // 7/3, mixed chosen → 2 1/3
        // 2/3, mixed chosen → 2/3
        private AnswerForm ExactForm()
        {
            return _mixedFraction && HasForm(AnswerForm.Mixed) ? AnswerForm.Mixed : AnswerForm.Improper;
        }

        // the result form a new result opens in:
        // 1. an angle the °′″ form can write: °′″ (2°30′ → 2°30′0″)
        // 2. with ExactFirst set and an exact form there: the exact form (1÷4 → 1/4)
        // 3. else: the decimal (1÷4 → 0.25 without ExactFirst)
        private AnswerForm FirstAnswerForm()
        {
            if (_result.Kind == ResultKind.Single && _result.FirstValue.IsSexagesimal
                && ResultFormatter.HasSexagesimalForm(_result.Value))
            {
                return AnswerForm.Sexagesimal;
            }

            if (!_settings.ExactFirst || !HasForm(AnswerForm.Improper)) return AnswerForm.Decimal;

            return ExactForm();
        }

        private bool HasForm(AnswerForm form)
        {
            if (form == AnswerForm.Improper) return HasForm(ResultFormatter.HasExactForm);
            if (form == AnswerForm.Mixed) return HasForm(ResultFormatter.HasMixedForm);
            if (form == AnswerForm.Recurring) return _settings.RecurringDecimals && HasForm(ResultFormatter.HasRecurringForm);

            return form == AnswerForm.Decimal;
        }

        private bool HasForm(Func<MathValue, bool> hasForm)
        {
            if (hasForm(_result.FirstValue)) return true;

            return _result.Kind != ResultKind.Single && hasForm(_result.SecondValue);
        }

        private void ClearAll()
        {
            _isShowingResult = false;
            _inputManager.Clear();
            PublishInput();
            CalculationText = "";
            CalculationTokens = new List<MathToken>();
        }

        private void Backspace()
        {
            // the delete key on a result goes back to editing the formula behind it
            _isShowingResult = false;

            _inputManager.Backspace();
            PublishInput();
        }


        // === history ===

        // types the result of a history entry in where the caret is;
        // on a shown result it starts over, like a digit
        public void InsertFromHistory(HistoryEntry entry)
        {
            if (_isShowingResult) BeginInputAfterResult("0");

            _inputManager.InsertValue(MathTokenCloner.CloneList(entry.Value));
            PublishInput();
        }


        // === keyboard and clipboard ===

        // a key typed on the keyboard, as a sign from KeyMap:
        // types it as its key on the keypad would;
        // the equals key, the delete key and the clear key go to the commands of their own
        public void Press(string sign)
        {
            switch (sign)
            {
                case KeyMap.Calculate:
                    CalculateResult();
                    break;

                case KeyMap.Backspace:
                    Backspace();
                    break;

                case KeyMap.Clear:
                    ClearAll();
                    break;

                default:
                    AddToTextBox(sign);
                    break;
            }
        }

        // types the text at the caret, or changes nothing when a piece of it is not on the pad
        public bool Paste(string text, PadKind pad)
        {
            List<string>? signs = KeyMap.ForPaste(text, pad);
            if (signs == null) return false;

            foreach (string sign in signs) Press(sign);
            return true;
        }

        // the text a copy takes, what the input line shows; null while the formula is empty:
        // - a result: its decimal in the precision and the decimal mark of the settings, E before a power of ten
        // - else: the formula as text, also the one an error left
        //
        // 1/3 as the result    → 0.333333333333
        // 2×10¹⁵ as the result → 2E15
        // Q=3, R=2             → 3
        // 1÷0 after its error  → 1÷0
        // (a fraction, a root or an angle gives its decimal)
        public string? CopyText()
        {
            if (!_isShowingResult)
            {
                IReadOnlyList<MathToken> tokens = _inputManager.RootTokens;
                return tokens.Count > 0 ? FormulaText.Write(tokens, _settings.DecimalMarkText) : null;
            }

            WrittenDecimal written = ResultFormatter.Write(_result.FirstValue.Value, _settings.NumberFormat);
            string digits = written.Digits.Replace(".", _settings.DecimalMarkText);

            return written.Exponent is int exponent
                ? digits + "E" + exponent.ToString(CultureInfo.InvariantCulture)
                : digits;
        }


        // === property changed ===

        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
