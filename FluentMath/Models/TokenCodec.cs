using System;
using System.Collections.Generic;

namespace FluentMath.Models
{
    // one token as plain data:
    // the shape a token tree is saved in
    // (Slots holds the child lists in the order of TokenCodec.SlotsOf; null for a leaf)
    public class TokenData
    {
        public TokenType Type { get; set; }
        public string Value { get; set; } = "";
        public List<List<TokenData>>? Slots { get; set; }
    }

    // the token codec:
    // turns a token tree into plain data and back, for what is saved to disk
    //
    // a leaf is built again from its name, as MathTokenCloner does:
    // 1/2 → Fraction with the slots (Number "1") and (Number "2")
    //
    // the full value behind a seeded result is not saved, so a saved formula reads as the digits it shows
    // (see SeededValue):
    // 0.333333333333 from 1÷3, then ×3 → 1, and 0.999999999999 once it was saved and loaded
    public static class TokenCodec
    {
        public static List<TokenData> ToData(IReadOnlyList<MathToken> tokens)
        {
            List<TokenData> data = new List<TokenData>(tokens.Count);
            foreach (MathToken token in tokens) data.Add(ToData(token));

            return data;
        }

        // null without data, or when one token cannot be built from it, in a file edited by hand or from a newer build:
        // - an unknown token type or an unknown large operator
        // - a number of slots the token does not have
        public static List<MathToken>? FromData(IReadOnlyList<TokenData>? data)
        {
            if (data == null) return null;

            List<MathToken> tokens = new List<MathToken>(data.Count);
            foreach (TokenData item in data)
            {
                MathToken? token = FromData(item);
                if (token == null) return null;

                tokens.Add(token);
            }

            return tokens;
        }

        private static TokenData ToData(MathToken token)
        {
            List<List<MathToken>> slots = SlotsOf(token);

            return new TokenData
            {
                Type = token.Type,
                Value = token.Value ?? "",
                Slots = slots.Count == 0 ? null : slots.ConvertAll(slot => ToData(slot))
            };
        }

        private static MathToken? FromData(TokenData data)
        {
            MathToken? token;
            try
            {
                token = Create(data);
            }
            catch (Exception)
            {
                // data its token cannot be built from
                return null;
            }

            if (token == null) return null;

            List<List<MathToken>> slots = SlotsOf(token);
            int saved = data.Slots?.Count ?? 0;
            if (saved != slots.Count) return null;

            for (int index = 0; index < saved; index++)
            {
                List<MathToken>? children = FromData(data.Slots![index]);
                if (children == null) return null;

                slots[index].AddRange(children);
            }

            return token;
        }

        private static MathToken? Create(TokenData data)
        {
            string value = data.Value ?? "";

            return data.Type switch
            {
                TokenType.Number or TokenType.Operator or TokenType.BracketOpen or TokenType.BracketClose
                    => new MathToken(data.Type, value),
                TokenType.Constant => new ConstantToken(value),
                TokenType.Answer => new AnsToken(),
                TokenType.Random => new RandomToken(),
                TokenType.Variable => new VariableToken(),
                TokenType.Recurring => new RecurringToken(value),
                TokenType.Postfix => new PostfixToken(value),
                TokenType.SimpleFunction => new FunctionToken(value),
                TokenType.Power => new PowerToken(),
                TokenType.Root => new RootToken(),
                TokenType.Logarithm => new LogarithmToken(),
                TokenType.Fraction => new FractionToken(),
                TokenType.MixedFraction => new MixedFractionToken(),
                TokenType.LargeOperator => Enum.TryParse(value, out LargeOperatorKind kind) ? new LargeOperatorToken(kind) : null,
                TokenType.Derivative => new DerivativeToken(),
                _ => null
            };
        }

        // the child lists of a token, in the order they are written and read back
        private static List<List<MathToken>> SlotsOf(MathToken token)
        {
            return token switch
            {
                FractionToken fraction => new() { fraction.NumeratorTokens, fraction.DenominatorTokens },
                MixedFractionToken mixed => new() { mixed.WholeTokens, mixed.NumeratorTokens, mixed.DenominatorTokens },
                PowerToken power => new() { power.BaseTokens, power.ExponentTokens },
                RootToken root => new() { root.IndexTokens, root.RadicandTokens },
                LogarithmToken logarithm => new() { logarithm.BaseTokens, logarithm.ParameterTokens },
                FunctionToken function => new(function.Arguments),
                LargeOperatorToken largeOperator => new() { largeOperator.LowerTokens, largeOperator.UpperTokens, largeOperator.BodyTokens },
                DerivativeToken derivative => new() { derivative.FunctionTokens, derivative.PointTokens },
                _ => new()
            };
        }
    }
}
