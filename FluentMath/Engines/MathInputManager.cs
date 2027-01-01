using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FluentMath.Models;

namespace FluentMath.Engines
{
    // the input engine:
    // owns the formula, a tree of tokens, and the caret in it, and is the only class that changes either
    //
    // - caret: a stack of ScopeContext, from the root list down to the slot being typed into
    // - arrow keys: move the caret through the formula and its slots (see Move)
    // - plain keys: the Add methods type their token at the caret
    // - structures: the Start methods insert a structure and open the slot that is filled next
    // - Backspace: deletes one token, or dissolves a structure into the contents of its slots
    // - results: the Seed methods type a shown result in as the new formula
    //
    // nothing typed is refused, corrected or rearranged, however broken the formula gets;
    // MathEvaluator judges the formula on =, and a broken one is a Syntax ERROR the arrow keys walk back into
    public class MathInputManager
    {
        // === fields ===

        private readonly List<MathToken> _rootTokens = new List<MathToken>();
        private readonly Stack<ScopeContext> _scopeStack = new Stack<ScopeContext>();

        private readonly ScopeContext _rootContext; // the outermost scope; ResetToRoot and Clear push this instance again

        private ScopeContext CurrentContext => _scopeStack.Peek(); // the token list being written into, with its role and its caret


        // === constructor ===

        public MathInputManager()
        {
            _rootContext = new ScopeContext(_rootTokens, parentToken: null, ScopeRole.Root);
            ResetToRoot();
        }

        // takes the caret out of every slot to the end of the formula; the formula stays as typed
        private void ResetToRoot()
        {
            _scopeStack.Clear();
            _scopeStack.Push(_rootContext);
            _rootContext.CursorIndex = _rootTokens.Count;
        }


        // === caret movement ===

        // moves the caret one step:
        // - Left, Right: past the next token, or into it when it is a structure
        // - Left, Right at the edge of a slot: into the neighbouring slot, or out of the structure
        // - Up, Down: between two slots drawn above each other
        //
        // the step can end in front of a power or a mixed fraction,
        // which is the same spot on screen as the start of its first slot;
        // the call after the step moves the caret into that slot (| is the caret):
        // |2³, then 1 → 12³, not 1×2³
        public void Move(NavDirection direction)
        {
            MoveOnce(direction);

            EnterTokensThatBeginWithTheirFirstSlot();
        }

        private void MoveOnce(NavDirection direction)
        {
            var ctx = CurrentContext;

            // 1. moves within the current scope
            if (direction == NavDirection.Left)
            {
                // a structure on the left is entered, any other token stepped over
                if (ctx.CursorIndex > 0)
                {
                    MathToken tokenLeftOfCursor = ctx.Tokens[ctx.CursorIndex - 1];
                    if (TryEnterTokenFromRight(tokenLeftOfCursor)) return;

                    ctx.CursorIndex--;
                    return;
                }
                // the caret is at the start of the scope: step 2 leaves it
            }
            else if (direction == NavDirection.Right)
            {
                if (ctx.CursorIndex < ctx.Tokens.Count)
                {
                    MathToken tokenRightOfCursor = ctx.Tokens[ctx.CursorIndex];
                    if (TryEnterTokenFromLeft(tokenRightOfCursor)) return;

                    ctx.CursorIndex++;
                    return;
                }
                // the caret is at the end of the scope: step 2 leaves it
            }

            // 2. at an edge of the scope, or on Up and Down: moves between the slots of the structure
            if (ctx.Role == ScopeRole.Root) return; // the root scope has nowhere to exit to

            HandleSlotNavigation(direction, ctx);
        }

        // Left with the token on the left of the caret:
        // opens the last slot of the token, the caret at its end;
        // false for a token without slots, which the caret steps over
        private bool TryEnterTokenFromRight(MathToken token)
        {
            List<TokenSlot> slots = GetSlots(token);
            if (slots.Count == 0) return false;

            PushScope(slots[slots.Count - 1], token, atEnd: true);
            return true;
        }

        // Right with the token on the right of the caret:
        // opens the first slot of the token, the caret at its start;
        // false for a token without slots, which the caret steps over
        private bool TryEnterTokenFromLeft(MathToken token)
        {
            List<TokenSlot> slots = GetSlots(token);
            if (slots.Count == 0) return false;

            PushScope(slots[0], token, atEnd: false);
            return true;
        }

        // whether the token draws nothing in front of its first slot, as a power and a mixed fraction do;
        // the place before such a token and the first place inside it are one spot on screen
        // (MathLayoutEngine.BuildPower and BuildMixedFraction draw them that way and change together with this method)
        private static bool BeginsWithItsFirstSlot(MathToken token)
        {
            return token is PowerToken || token is MixedFractionToken;
        }

        // moves a caret in front of a power or a mixed fraction into its first slot,
        // so a digit typed there joins the number on screen:
        // |2³, then 1 → 12³
        // (repeats, since the first slot can begin with another power or mixed fraction)
        private void EnterTokensThatBeginWithTheirFirstSlot()
        {
            while (true)
            {
                var ctx = CurrentContext;
                if (ctx.CursorIndex >= ctx.Tokens.Count) return;

                MathToken token = ctx.Tokens[ctx.CursorIndex];
                if (!BeginsWithItsFirstSlot(token)) return;
                if (!TryEnterTokenFromLeft(token)) return;
            }
        }

        // an arrow key at the edge of a slot, or Up and Down anywhere in one:
        // - Left, Right: the caret goes into the neighbouring slot, or out of the structure when there is none
        // - Up, Down: the caret goes into the slot drawn above or below (see TrySwitchVerticalSlot)
        //
        // the neighbouring slot comes first, so Left and Right alone reach a root index,
        // a log base or the far half of a fraction
        private void HandleSlotNavigation(NavDirection direction, ScopeContext context)
        {
            if (direction == NavDirection.Left)
            {
                if (TryMoveToNeighbourSlot(context, next: false)) return;

                _scopeStack.Pop();
                PositionCursorAtParentToken(context.ParentToken, before: true);

                // in front of a power or a mixed fraction the caret is still on the spot it just left,
                // so it moves one step further
                if (BeginsWithItsFirstSlot(context.ParentToken)) MoveOnce(NavDirection.Left);
                return;
            }

            if (direction == NavDirection.Right)
            {
                if (TryMoveToNeighbourSlot(context, next: true)) return;

                _scopeStack.Pop();
                PositionCursorAtParentToken(context.ParentToken, before: false);
                return;
            }

            TrySwitchVerticalSlot(direction, context);
        }

        // moves the caret between the two slots of a structure that are drawn above each other:
        // - Up: from the lower slot to the end of the upper one
        // - Down: from the upper slot to the start of the lower one
        // (in any other slot the caret stays where it is)
        //
        // which slot is the upper one differs per structure:
        // an exponent is above its base and a root index above its radicand, but a log base is below its argument
        private void TrySwitchVerticalSlot(NavDirection direction, ScopeContext context)
        {
            ScopeRole upper;
            ScopeRole lower;

            switch (context.ParentToken)
            {
                // the whole part of a mixed fraction has nothing above or below it
                case FractionToken:
                case MixedFractionToken:
                    upper = ScopeRole.Numerator;
                    lower = ScopeRole.Denominator;
                    break;

                case PowerToken:
                    upper = ScopeRole.Exponent;
                    lower = ScopeRole.PowerBase;
                    break;

                case RootToken:
                    upper = ScopeRole.RootIndex;
                    lower = ScopeRole.RootRadicand;
                    break;

                case LogarithmToken:
                    upper = ScopeRole.LogParameter;
                    lower = ScopeRole.LogBase;
                    break;

                // the body of Σ, Π and the integral stands beside both bounds and has nothing above or below it
                case LargeOperatorToken:
                    upper = ScopeRole.UpperBound;
                    lower = ScopeRole.LowerBound;
                    break;

                case DerivativeToken:
                    upper = ScopeRole.CalculusBody;
                    lower = ScopeRole.DerivativePoint;
                    break;

                default:
                    return; // a function argument stands alone, so Up and Down do nothing there
            }

            ScopeRole target;
            if (direction == NavDirection.Up && context.Role == lower) { target = upper; }
            else if (direction == NavDirection.Down && context.Role == upper) { target = lower; }
            else { return; }

            TokenSlot? slot = GetSlots(context.ParentToken).Find(candidate => candidate.Role == target);
            if (slot == null) return;

            SwitchToSlot(slot, context.ParentToken, atEnd: direction == NavDirection.Up);
        }


        // === slots ===

        // the slots of a structure in reading order; empty for a token without slots
        // (every walk over slots reads this list, MathEvaluator included)
        // (the place in the list is the slot index of a click address;
        // MathToken and MathLayoutEngine write that index as a fixed number, so a new order changes all three)
        internal static List<TokenSlot> GetSlots(MathToken token)
        {
            switch (token)
            {
                case FractionToken fraction:
                    return new List<TokenSlot>
                    {
                        new TokenSlot(fraction.NumeratorTokens, ScopeRole.Numerator),
                        new TokenSlot(fraction.DenominatorTokens, ScopeRole.Denominator)
                    };

                case MixedFractionToken mixed:
                    return new List<TokenSlot>
                    {
                        new TokenSlot(mixed.WholeTokens, ScopeRole.WholePart),
                        new TokenSlot(mixed.NumeratorTokens, ScopeRole.Numerator),
                        new TokenSlot(mixed.DenominatorTokens, ScopeRole.Denominator)
                    };

                case PowerToken power:
                    return new List<TokenSlot>
                    {
                        new TokenSlot(power.BaseTokens, ScopeRole.PowerBase),
                        new TokenSlot(power.ExponentTokens, ScopeRole.Exponent)
                    };

                case RootToken root:
                    return new List<TokenSlot>
                    {
                        new TokenSlot(root.IndexTokens, ScopeRole.RootIndex),
                        new TokenSlot(root.RadicandTokens, ScopeRole.RootRadicand)
                    };

                case LogarithmToken logarithm:
                    return new List<TokenSlot>
                    {
                        new TokenSlot(logarithm.BaseTokens, ScopeRole.LogBase),
                        new TokenSlot(logarithm.ParameterTokens, ScopeRole.LogParameter)
                    };

                // one slot per argument, side by side;
                // Left and Right walk them, Up and Down have nothing to cross
                case FunctionToken function:
                    List<TokenSlot> arguments = new List<TokenSlot>();
                    foreach (List<MathToken> argument in function.Arguments)
                    {
                        arguments.Add(new TokenSlot(argument, ScopeRole.FunctionParameter));
                    }
                    return arguments;

                case LargeOperatorToken largeOperator:
                    return new List<TokenSlot>
                    {
                        new TokenSlot(largeOperator.LowerTokens, ScopeRole.LowerBound),
                        new TokenSlot(largeOperator.UpperTokens, ScopeRole.UpperBound),
                        new TokenSlot(largeOperator.BodyTokens, ScopeRole.CalculusBody)
                    };

                case DerivativeToken derivative:
                    return new List<TokenSlot>
                    {
                        new TokenSlot(derivative.FunctionTokens, ScopeRole.CalculusBody),
                        new TokenSlot(derivative.PointTokens, ScopeRole.DerivativePoint)
                    };
            }

            return new List<TokenSlot>();
        }

        // the slot next to the one the caret is in;
        // null when there is none on that side, so the caret has to leave the structure
        private static TokenSlot? GetNeighbourSlot(ScopeContext context, bool next)
        {
            if (context.ParentToken == null) return null;

            List<TokenSlot> slots = GetSlots(context.ParentToken);
            int index = slots.FindIndex(slot => ReferenceEquals(slot.Tokens, context.Tokens));
            if (index < 0) return null;

            int neighbourIndex = next ? index + 1 : index - 1;
            if (neighbourIndex < 0 || neighbourIndex >= slots.Count) return null;

            return slots[neighbourIndex];
        }

        // moves the caret into the neighbouring slot, at the end it arrives from; false when there is none
        //
        // an empty slot is not skipped:
        // the empty index of a square root and the empty base of a log are drawn only while the caret is in them,
        // so no click lands there and the arrow keys are the only way in
        private bool TryMoveToNeighbourSlot(ScopeContext context, bool next)
        {
            TokenSlot? neighbour = GetNeighbourSlot(context, next);
            if (neighbour == null || context.ParentToken == null) return false;

            SwitchToSlot(neighbour, context.ParentToken, atEnd: !next);
            return true;
        }

        // opens a slot as the scope being typed into, with the caret at its end or at its start
        private void PushScope(TokenSlot slot, MathToken parentToken, bool atEnd)
        {
            var context = new ScopeContext(slot.Tokens, parentToken, slot.Role);
            if (atEnd) context.CursorIndex = slot.Tokens.Count;

            _scopeStack.Push(context);
        }

        // swaps the slot being typed into for another slot of the same structure
        private void SwitchToSlot(TokenSlot slot, MathToken parentToken, bool atEnd)
        {
            _scopeStack.Pop();
            PushScope(slot, parentToken, atEnd);
        }

        // puts the caret directly before or directly after the structure whose slot was just closed,
        // so the caret comes out on the side it was heading to
        private void PositionCursorAtParentToken(MathToken parentToken, bool before)
        {
            var parentCtx = CurrentContext;
            int parentTokenIndex = parentCtx.Tokens.IndexOf(parentToken);
            if (parentTokenIndex == -1) return; // safety, a scope always sits in its parents list

            if (before)
            {
                parentCtx.CursorIndex = parentTokenIndex;
            }
            else
            {
                parentCtx.CursorIndex = parentTokenIndex + 1;
            }
        }


        // === plain input ===

        // types a digit or the decimal point as a token of its own, so the caret can stand between any two;
        // the evaluator reads a run of them as one value:
        // 1 . 5 → 1.5
        public void AddNumber(string digit)
        {
            var ctx = CurrentContext;

            ctx.Tokens.Insert(ctx.CursorIndex, new MathToken(TokenType.Number, digit));
            ctx.CursorIndex++;
        }

        // types an operator at the caret, whatever stands beside it
        public void AddOperator(string op)
        {
            var ctx = CurrentContext;

            ctx.Tokens.Insert(ctx.CursorIndex, new MathToken(TokenType.Operator, op));
            ctx.CursorIndex++;
        }

        // inserts the value of a history entry at the caret and puts the caret behind it;
        // a value of more than one operand goes in brackets when the list already holds something:
        // 1+√2 behind 2×          → 2×(1+√2)
        // 5 behind 2×             → 2×5
        // 1+√2 into an empty list → 1+√2
        public void InsertValue(IEnumerable<MathToken> tokens)
        {
            var ctx = CurrentContext;
            List<MathToken> value = new List<MathToken>(tokens);

            if (ctx.Tokens.Count > 0 && FindOperandStart(value, value.Count) != 0)
            {
                value.Insert(0, new MathToken(TokenType.BracketOpen, "("));
                value.Add(new MathToken(TokenType.BracketClose, ")"));
            }

            ctx.Tokens.InsertRange(ctx.CursorIndex, value);
            ctx.CursorIndex += value.Count;
        }

        public void AddConstant(string name)
        {
            var ctx = CurrentContext;

            ctx.Tokens.Insert(ctx.CursorIndex, new ConstantToken(name));
            ctx.CursorIndex++;
        }

        public void AddAns()
        {
            var ctx = CurrentContext;

            ctx.Tokens.Insert(ctx.CursorIndex, new AnsToken());
            ctx.CursorIndex++;
        }

        public void AddRandom()
        {
            var ctx = CurrentContext;

            ctx.Tokens.Insert(ctx.CursorIndex, new RandomToken());
            ctx.CursorIndex++;
        }

        public void AddVariable()
        {
            var ctx = CurrentContext;

            ctx.Tokens.Insert(ctx.CursorIndex, new VariableToken());
            ctx.CursorIndex++;
        }

        public void AddPostfix(string kind)
        {
            var ctx = CurrentContext;

            ctx.Tokens.Insert(ctx.CursorIndex, new PostfixToken(kind));
            ctx.CursorIndex++;
        }

        // °′″ key:
        // types the marker the number left of the caret needs, one key for all three as on a Casio:
        // - a number behind a degrees marker: minutes
        // - a number behind a minutes marker: seconds
        // - anything else: degrees
        //
        // 2 °′″ 30 °′″ 15 °′″ → 2°30′15″
        // 39 °′″              → 39°
        // 0 °′″ 39 °′″        → 0°39′
        public void AddSexagesimalMarker()
        {
            var ctx = CurrentContext;

            int start = ctx.CursorIndex;
            while (start > 0 && ctx.Tokens[start - 1].Type == TokenType.Number) start--;

            string kind = "degrees";
            if (start < ctx.CursorIndex && start > 0 && ctx.Tokens[start - 1] is PostfixToken marker)
            {
                if (marker.Value == "degrees") kind = "minutes";
                else if (marker.Value == "minutes") kind = "seconds";
            }

            AddPostfix(kind);
        }

        // types a bracket as a plain token, not as a structure with a slot, the way a pocket calculator does;
        // the evaluator pairs the brackets up
        public void AddBracket(bool open)
        {
            var ctx = CurrentContext;

            MathToken bracket;
            if (open) { bracket = new MathToken(TokenType.BracketOpen, "("); }
            else { bracket = new MathToken(TokenType.BracketClose, ")"); }

            ctx.Tokens.Insert(ctx.CursorIndex, bracket);
            ctx.CursorIndex++;
        }


        // === structured input ===

        // every Start method inserts its structure at the caret and opens the slot that is filled next
        // (the caret of the list around the structure is left behind the structure)

        public void StartPower()
        {
            var ctx = CurrentContext;
            var powerToken = new PowerToken();

            // lifts the operand on the left into the base:
            // 1+23, then 4 → 1+23⁴
            // (without an operand the base stays an empty slot)
            MoveOperandIntoSlot(ctx, powerToken.BaseTokens);

            ctx.Tokens.Insert(ctx.CursorIndex, powerToken);
            ctx.CursorIndex++;

            _scopeStack.Push(new ScopeContext(powerToken.ExponentTokens, powerToken, ScopeRole.Exponent));
        }

        // e to the x key:
        // inserts a power of e and opens its exponent;
        // the operand on the left stays where it is, since the key brings its own base:
        // 2, then 3 → 2e³
        public void StartPowerOfE()
        {
            var ctx = CurrentContext;
            var powerToken = new PowerToken();

            powerToken.BaseTokens.Add(new ConstantToken("e"));

            ctx.Tokens.Insert(ctx.CursorIndex, powerToken);
            ctx.CursorIndex++;

            _scopeStack.Push(new ScopeContext(powerToken.ExponentTokens, powerToken, ScopeRole.Exponent));
        }

        // the index of the opening bracket that pairs with the closing one at closeIndex; -1 when it was never typed:
        // 5×(1+2), closeIndex 6 → 2
        // 1+2), closeIndex 3    → -1
        private static int FindMatchingBracketOpen(List<MathToken> tokens, int closeIndex)
        {
            int depth = 0;

            for (int i = closeIndex; i >= 0; i--)
            {
                if (tokens[i].Type == TokenType.BracketClose)
                {
                    depth++;
                }
                else if (tokens[i].Type == TokenType.BracketOpen)
                {
                    depth--;
                    if (depth == 0) return i;
                }
            }

            return -1;
        }

        // the index where the operand left of cursorIndex begins; cursorIndex itself when there is none
        // - the operand reaches back to the nearest operator, unmatched bracket or the start of the list
        // - a bracket group counts as one piece of the operand
        //
        // the operand at the end:
        // 1+23     → 23
        // 5+2(1+4) → 2(1+4)
        // 5+       → none
        private static int FindOperandStart(List<MathToken> tokens, int cursorIndex)
        {
            int start = cursorIndex;

            while (start > 0)
            {
                MathToken token = tokens[start - 1];

                if (token.Type == TokenType.Operator || token.Type == TokenType.BracketOpen) break;

                if (token.Type == TokenType.BracketClose)
                {
                    // an unmatched closing bracket stops the search rather than eating the whole list
                    int groupStart = FindMatchingBracketOpen(tokens, start - 1);
                    if (groupStart < 0) break;

                    start = groupStart;
                    continue;
                }

                start--;
            }

            return start;
        }

        // moves the operand left of the caret into a slot of the structure about to be inserted;
        // false when there is no operand
        private static bool MoveOperandIntoSlot(ScopeContext context, List<MathToken> slot)
        {
            int start = FindOperandStart(context.Tokens, context.CursorIndex);
            int length = context.CursorIndex - start;
            if (length == 0) return false;

            slot.AddRange(context.Tokens.GetRange(start, length));
            context.Tokens.RemoveRange(start, length);
            context.CursorIndex = start; // where the lifted operand began

            return true;
        }

        // inserts a root and opens one of its slots:
        // - customIndex: the index, for an nth root
        // - else: the radicand, for a square root
        public void StartRoot(bool customIndex)
        {
            var ctx = CurrentContext;
            var rootToken = new RootToken();

            ctx.Tokens.Insert(ctx.CursorIndex, rootToken);
            ctx.CursorIndex++;

            if (customIndex)
            {
                _scopeStack.Push(new ScopeContext(rootToken.IndexTokens, rootToken, ScopeRole.RootIndex));
            }
            else
            {
                _scopeStack.Push(new ScopeContext(rootToken.RadicandTokens, rootToken, ScopeRole.RootRadicand));
            }
        }

        // EXP key:
        // types ×10 and a power on the 10, the tokens the keys for times, 1, 0 and power would type:
        // 3 EXP 5 → 3×10⁵
        public void StartScientific()
        {
            var ctx = CurrentContext;

            ctx.Tokens.Insert(ctx.CursorIndex, new MathToken(TokenType.Operator, "*"));
            ctx.CursorIndex++;
            ctx.Tokens.Insert(ctx.CursorIndex, new MathToken(TokenType.Number, "1"));
            ctx.CursorIndex++;
            ctx.Tokens.Insert(ctx.CursorIndex, new MathToken(TokenType.Number, "0"));
            ctx.CursorIndex++;

            // lifts the 10 just typed into the base, as StartPower lifts a 10 typed by hand
            StartPower();
        }

        // inserts a named function (sin, ln, gcd, abs) and opens its first argument
        // (FunctionToken decides from the name how many arguments there are and how the function is drawn)
        public void StartFunction(string name)
        {
            var ctx = CurrentContext;
            var funcToken = new FunctionToken(name);

            ctx.Tokens.Insert(ctx.CursorIndex, funcToken);
            ctx.CursorIndex++;

            _scopeStack.Push(new ScopeContext(funcToken.ParameterTokens, funcToken, ScopeRole.FunctionParameter));
        }

        // fraction key:
        // - an operand on the left: becomes the numerator, and the denominator opens, as on a Casio
        // - no operand on the left: the numerator opens
        //
        // 5+45, then 9 → 5+(45/9), not (5+45)/9
        public void StartFraction()
        {
            var ctx = CurrentContext;
            var fracToken = new FractionToken();

            bool captured = MoveOperandIntoSlot(ctx, fracToken.NumeratorTokens);

            ctx.Tokens.Insert(ctx.CursorIndex, fracToken);
            ctx.CursorIndex++;

            if (captured)
            {
                _scopeStack.Push(new ScopeContext(fracToken.DenominatorTokens, fracToken, ScopeRole.Denominator));
                return;
            }

            _scopeStack.Push(new ScopeContext(fracToken.NumeratorTokens, fracToken, ScopeRole.Numerator));
        }

        // mixed fraction key:
        // - an operand on the left: becomes the whole part, and the numerator opens
        // - no operand on the left: the whole part opens
        //
        // a minus in front of the operand stays outside:
        // −2, then 1 and 3 → −(2 1/3), not (−2) 1/3
        public void StartMixedFraction()
        {
            var ctx = CurrentContext;
            var mixedToken = new MixedFractionToken();

            bool captured = MoveOperandIntoSlot(ctx, mixedToken.WholeTokens);

            ctx.Tokens.Insert(ctx.CursorIndex, mixedToken);
            ctx.CursorIndex++;

            if (captured)
            {
                _scopeStack.Push(new ScopeContext(mixedToken.NumeratorTokens, mixedToken, ScopeRole.Numerator));
                return;
            }

            _scopeStack.Push(new ScopeContext(mixedToken.WholeTokens, mixedToken, ScopeRole.WholePart));
        }

        // inserts Σ, Π or the integral and opens the lower bound, its first slot;
        // the operand on the left stays where it is, since none of the three reads one:
        // 2, then the Σ key → 2Σ
        public void StartLargeOperator(LargeOperatorKind kind)
        {
            var ctx = CurrentContext;
            var largeOperator = new LargeOperatorToken(kind);

            ctx.Tokens.Insert(ctx.CursorIndex, largeOperator);
            ctx.CursorIndex++;

            _scopeStack.Push(new ScopeContext(largeOperator.LowerTokens, largeOperator, ScopeRole.LowerBound));
        }

        // inserts the derivative and opens its function; the point is the slot after it
        public void StartDerivative()
        {
            var ctx = CurrentContext;
            var derivative = new DerivativeToken();

            ctx.Tokens.Insert(ctx.CursorIndex, derivative);
            ctx.CursorIndex++;

            _scopeStack.Push(new ScopeContext(derivative.FunctionTokens, derivative, ScopeRole.CalculusBody));
        }

        // inserts a logarithm and opens one of its slots:
        // - customBase: the base, for a log to a chosen base
        // - else: the argument, for the common logarithm
        public void StartLogarithm(bool customBase)
        {
            var ctx = CurrentContext;
            var logToken = new LogarithmToken();

            ctx.Tokens.Insert(ctx.CursorIndex, logToken);
            ctx.CursorIndex++;

            if (customBase)
            {
                _scopeStack.Push(new ScopeContext(logToken.BaseTokens, logToken, ScopeRole.LogBase));
            }
            else
            {
                _scopeStack.Push(new ScopeContext(logToken.ParameterTokens, logToken, ScopeRole.LogParameter));
            }
        }


        // === editing ===

        // delete key:
        // - a token left of the caret: goes, a structure as a whole
        // - the start of a slot: the structure goes and the contents of its slots stay
        // - the start of the formula: nothing happens
        //
        // two numbers can run together when a structure goes, as on a Casio (| is the caret):
        // 2sin(|30) → 2|30
        public void Backspace()
        {
            var ctx = CurrentContext;

            if (ctx.CursorIndex == 0 && ctx.Role != ScopeRole.Root && ctx.ParentToken != null)
            {
                DissolveStructure(ctx.ParentToken, ctx.Tokens);

                // the contents can begin with a power or a mixed fraction, whose first slot takes the caret:
                // √(2³) without its root, then 1 → 12³
                EnterTokensThatBeginWithTheirFirstSlot();
                return;
            }

            if (ctx.CursorIndex == 0) return;

            // a digit, an operator or a whole structure is one token each
            ctx.Tokens.RemoveAt(ctx.CursorIndex - 1);
            ctx.CursorIndex--;
        }

        // takes the structure out and puts the contents of all its slots in its place:
        // 5⁷                       → 57
        // 5 with an empty exponent → 5
        private void DissolveStructure(MathToken structureToken, List<MathToken> leavingSlot)
        {
            _scopeStack.Pop();

            var parentCtx = CurrentContext;
            int tokenIndex = parentCtx.Tokens.IndexOf(structureToken);
            if (tokenIndex == -1) return; // safety, a scope always sits in its parents list

            List<MathToken> salvaged = SalvagedTokens(structureToken, leavingSlot, out int cursorOffset);

            parentCtx.Tokens.RemoveAt(tokenIndex);
            parentCtx.Tokens.InsertRange(tokenIndex, salvaged);
            parentCtx.CursorIndex = tokenIndex + cursorOffset;
        }

        // the contents of every slot of a dissolved structure, in reading order;
        // cursorOffset is how many tokens stand before the contents of leavingSlot, which is where the caret lands:
        // 5⁷, left from the exponent → 57, cursorOffset 1
        // 5⁷, left from the base     → 57, cursorOffset 0
        private static List<MathToken> SalvagedTokens(MathToken structureToken, List<MathToken> leavingSlot,
            out int cursorOffset)
        {
            var salvaged = new List<MathToken>();

            cursorOffset = 0;
            bool reachedLeavingSlot = false;

            foreach (TokenSlot slot in GetSlots(structureToken))
            {
                if (ReferenceEquals(slot.Tokens, leavingSlot)) reachedLeavingSlot = true;
                if (!reachedLeavingSlot) cursorOffset += slot.Tokens.Count;

                salvaged.AddRange(slot.Tokens);
            }

            return salvaged;
        }

        // puts the caret at the address of a click;
        // false for an address that is malformed or names a token or a slot the formula does not have
        //
        // an address like 2.0/5.1@3:
        // - 2.0 and 5.1: one step into a slot each, tokenIndex.slotIndex
        // - 3: the place of the caret in the last slot; a place past its end counts as its end
        //
        // 2.1@0 in 3×10⁵ → in front of the 5
        public bool SetCursorPosition(string address)
        {
            if (string.IsNullOrEmpty(address)) return false;

            int separator = address.IndexOf('@');
            if (separator < 0) return false;

            if (!TryParseIndex(address.Substring(separator + 1), out int cursorIndex)) return false;

            // collects the scopes beside the live stack, which is replaced only once every step resolved
            // (_rootContext is the live one, so its caret is kept aside until then)
            int rootCursorIndex = _rootContext.CursorIndex;
            var scopes = new List<ScopeContext> { _rootContext };
            List<MathToken> tokens = _rootTokens;

            string path = address.Substring(0, separator);
            if (path.Length > 0)
            {
                foreach (string step in path.Split('/'))
                {
                    string[] parts = step.Split('.');
                    if (parts.Length != 2) return false;

                    if (!TryParseIndex(parts[0], out int tokenIndex)) return false;
                    if (!TryParseIndex(parts[1], out int slotIndex)) return false;
                    if (tokenIndex >= tokens.Count) return false;

                    MathToken owner = tokens[tokenIndex];
                    List<TokenSlot> slots = GetSlots(owner);
                    if (slotIndex >= slots.Count) return false;

                    // the caret of the list being left stays in front of the structure, as when Right enters it
                    if (scopes.Count == 1) rootCursorIndex = tokenIndex;
                    else scopes[scopes.Count - 1].CursorIndex = tokenIndex;

                    TokenSlot slot = slots[slotIndex];
                    scopes.Add(new ScopeContext(slot.Tokens, owner, slot.Role));
                    tokens = slot.Tokens;
                }
            }

            if (cursorIndex > tokens.Count) cursorIndex = tokens.Count;

            _rootContext.CursorIndex = rootCursorIndex;

            _scopeStack.Clear();
            foreach (ScopeContext scope in scopes)
            {
                _scopeStack.Push(scope);
            }

            CurrentContext.CursorIndex = cursorIndex;

            // an address in front of a power or a mixed fraction moves on into its first slot
            EnterTokensThatBeginWithTheirFirstSlot();

            return true;
        }

        // reads one number of an address; false for text that is no number and for a negative one
        // (in the invariant culture, since the address is written by code)
        private static bool TryParseIndex(string text, out int value)
        {
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) return false;

            return value >= 0;
        }

        public void Clear()
        {
            _rootTokens.Clear();
            _scopeStack.Clear();
            _scopeStack.Push(_rootContext);
            _rootContext.CursorIndex = 0;
        }

        // puts a shown result in place of the formula, as digits that are editable one by one;
        // the digits carry fullValue until one of them is edited (see SeededValue):
        // 1÷3 → 0.333333333333, and ×3 after it → 1
        public void SeedWithValue(string numberText, MathValue? fullValue = null)
        {
            Clear();

            FillWithDigits(_rootTokens, numberText);
            _rootContext.CursorIndex = _rootTokens.Count;

            if (fullValue is MathValue value) CarryFullValue(value);
        }

        // gives every digit of the seeded result the one full value they stand for
        // (its magnitude only, since a minus is a token of its own)
        private void CarryFullValue(MathValue value)
        {
            List<MathToken> digits = _rootTokens.FindAll(token => token.Type == TokenType.Number);
            SeededValue seed = new SeededValue(new MathValue(Math.Abs(value.Value), ExactValue.Abs(value.Exact)), digits.Count);
            foreach (MathToken digit in digits) digit.Seed = seed;
        }

        // puts a result shown as a fraction in place of the formula, as a FractionToken
        public void SeedWithFraction(long numerator, long denominator)
        {
            Clear();

            var fraction = new FractionToken();
            FillWithDigits(fraction.NumeratorTokens, numerator.ToString(CultureInfo.InvariantCulture));
            FillWithDigits(fraction.DenominatorTokens, denominator.ToString(CultureInfo.InvariantCulture));

            _rootTokens.Add(fraction);
            _rootContext.CursorIndex = _rootTokens.Count;
        }

        // puts a result shown as a mixed fraction in place of the formula, as a MixedFractionToken;
        // the minus stands inside the whole part, so x² squares the negative number:
        // −2 1/3, then x² → (−2 1/3)² = 49/9
        public void SeedWithMixedFraction(long whole, long numerator, long denominator)
        {
            Clear();

            var mixed = new MixedFractionToken();
            FillWithDigits(mixed.WholeTokens, whole.ToString(CultureInfo.InvariantCulture));
            FillWithDigits(mixed.NumeratorTokens, numerator.ToString(CultureInfo.InvariantCulture));
            FillWithDigits(mixed.DenominatorTokens, denominator.ToString(CultureInfo.InvariantCulture));

            _rootTokens.Add(mixed);
            _rootContext.CursorIndex = _rootTokens.Count;
        }

        // puts a result given as tokens in place of the formula: prime factors, an exact form or an angle
        // (fullValue is for the angle, whose seconds are rounded)
        public void SeedWithTokens(IEnumerable<MathToken> tokens, MathValue? fullValue = null)
        {
            Clear();

            _rootTokens.AddRange(tokens);
            _rootContext.CursorIndex = _rootTokens.Count;

            if (fullValue is MathValue value) CarryFullValue(value);
        }

        // puts a result shown over a power of ten in place of the formula, in the tokens the EXP key types:
        // "1.5" and 12 → 1.5×10¹²
        // (the digits carry the full mantissa; the power is exact as it stands)
        public void SeedWithScientific(string mantissaText, MathValue fullMantissa, int exponent)
        {
            SeedWithValue(mantissaText, fullMantissa);

            var power = new PowerToken();
            FillWithDigits(power.BaseTokens, "10");
            FillWithDigits(power.ExponentTokens, exponent.ToString(CultureInfo.InvariantCulture));

            _rootTokens.Add(new MathToken(TokenType.Operator, "*"));
            _rootTokens.Add(power);
            _rootContext.CursorIndex = _rootTokens.Count;
        }

        // puts a result shown with a decimal prefix in place of the formula, as the engineering result form writes it:
        // "1.234" and "kilo" → 1.234k
        // (the digits carry the full mantissa)
        public void SeedWithPrefix(string mantissaText, MathValue fullMantissa, string prefix)
        {
            SeedWithValue(mantissaText, fullMantissa);

            _rootTokens.Add(new PostfixToken(prefix));
            _rootContext.CursorIndex = _rootTokens.Count;
        }

        // puts a seeded result of more than one operand in brackets, as a Casio squares Ans:
        // −5, then x²   → (−5)² = 25, not −(5²)
        // 1+√2, then x² → (1+√2)²
        // 5, then x²    → 5²
        public void EncloseIfCompound()
        {
            if (FindOperandStart(_rootTokens, _rootTokens.Count) == 0) return;

            _rootTokens.Insert(0, new MathToken(TokenType.BracketOpen, "("));
            _rootTokens.Add(new MathToken(TokenType.BracketClose, ")"));
            _rootContext.CursorIndex = _rootTokens.Count;
        }

        // adds one token per character, as typing the number would;
        // a minus becomes the operator:
        // "-12" → − 1 2
        private static void FillWithDigits(List<MathToken> tokens, string numberText)
        {
            foreach (char character in numberText)
            {
                if (character == '-')
                {
                    tokens.Add(new MathToken(TokenType.Operator, "-"));
                    continue;
                }

                tokens.Add(new MathToken(TokenType.Number, character.ToString()));
            }
        }


        // === output ===

        // the formula, for the evaluator and the display
        // (the live list, read-only, so this class stays the only one that changes it)
        public IReadOnlyList<MathToken> RootTokens => _rootTokens;

        // the list the caret is in and its place there
        // (the list is matched by reference, which tells two empty slots apart)
        public IReadOnlyList<MathToken> ActiveTokens => CurrentContext.Tokens;
        public int ActiveCursorIndex => CurrentContext.CursorIndex;

        // the formula as LaTeX; "0" while it is empty
        // (only the tests read it; the display draws the tokens)
        public string GetLatexString(bool withCursor = true, bool withAddresses = false,
            bool displayFractions = false)
        {
            ScopeContext? activeScope = null;
            if (withCursor) activeScope = CurrentContext;

            if (_rootTokens.Count == 0)
            {
                if (withCursor) return "0" + LatexHelper.CursorLatex;
                return "0";
            }

            var context = new LatexRenderContext(activeScope, withAddresses, displayFractions);
            return LatexHelper.GetListLatex(_rootTokens, context);
        }
    }
}
