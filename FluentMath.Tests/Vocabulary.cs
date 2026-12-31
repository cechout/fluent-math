using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;

namespace FluentMath.Tests
{
    // the command vocabulary:
    // the signs of the keys as data, so a test can press every key there is
    // (kept by hand as the contract; CommandVocabularyTests holds the markup and the view model against it)
    internal static class Vocabulary
    {
        public static readonly string[] Commands =
        {
            "cmd_shift",
            "cmd_nav_left", "cmd_nav_right", "cmd_nav_up", "cmd_nav_down",
            "cmd_frac", "cmd_sqrt", "cmd_root_n", "cmd_pow_2", "cmd_pow_n",
            "cmd_ln", "cmd_log", "cmd_log_b", "cmd_e", "cmd_pi", "cmd_ans",
            "cmd_sin", "cmd_cos", "cmd_tan", "cmd_asin", "cmd_acos", "cmd_atan",
            "cmd_sinh", "cmd_cosh", "cmd_tanh", "cmd_asinh", "cmd_acosh", "cmd_atanh",
            "cmd_sec", "cmd_csc", "cmd_cot", "cmd_asec", "cmd_acsc", "cmd_acot",
            "cmd_sech", "cmd_csch", "cmd_coth", "cmd_asech", "cmd_acsch", "cmd_acoth",
            "cmd_trig_inv", "cmd_trig_hyp",
            "cmd_floor", "cmd_ceil", "cmd_rand", "cmd_dms", "cmd_degrees",
            "cmd_paren_open", "cmd_paren_close",
            "cmd_fact", "cmd_inv", "cmd_percent", "cmd_abs",
            "cmd_pow_e", "cmd_exp", "cmd_frac_mixed",
            "cmd_gcd", "cmd_lcm", "cmd_div_r", "cmd_prime", "cmd_int", "cmd_intg",
            "cmd_npr", "cmd_ncr", "cmd_ranint", "cmd_rnd", "cmd_rndfix",
            "cmd_pol", "cmd_rec", "cmd_eng", "cmd_eng_back", "cmd_frac_swap", "cmd_prefix_milli", "cmd_prefix_micro", "cmd_prefix_nano", "cmd_prefix_pico", "cmd_prefix_femto",
            "cmd_prefix_kilo", "cmd_prefix_mega", "cmd_prefix_giga", "cmd_prefix_tera", "cmd_prefix_peta", "cmd_prefix_exa",
            "cmd_integral", "cmd_derivative", "cmd_sum", "cmd_product", "cmd_x",
            "cmd_memory",
            "cmd_angle_cycle", "cmd_angle_deg", "cmd_angle_rad", "cmd_angle_gra"
        };

        // handled by the view model but sent by no key
        // (the angle key sends cmd_angle_cycle)
        public static readonly string[] Parked =
        {
            "cmd_angle_deg", "cmd_angle_rad", "cmd_angle_gra"
        };

        // drawn on a key but computing nothing yet;
        // mirrors CalculatorViewModel.NotImplementedKeys
        // (a sign leaves the list when its key computes)
        public static readonly string[] NotImplemented =
        {
            "cmd_memory"
        };

        // the keys that read an operand on their left, so pressing one on a shown result carries the result on;
        // mirrors CalculatorViewModel.ContinuesFromResult
        public static readonly string[] ContinuesFromResult =
        {
            "cmd_fact", "cmd_inv", "cmd_percent", "cmd_pow_2", "cmd_pow_n", "cmd_frac", "cmd_frac_mixed", "cmd_exp",
            "cmd_prefix_milli", "cmd_prefix_micro", "cmd_prefix_nano", "cmd_prefix_pico", "cmd_prefix_femto",
            "cmd_prefix_kilo", "cmd_prefix_mega", "cmd_prefix_giga", "cmd_prefix_tera", "cmd_prefix_peta", "cmd_prefix_exa"
        };

        // the keys that stand between two operands as the arithmetic signs do, and carry a shown result on as the
        // left operand;
        // mirrors the commands in CalculatorViewModel.IsOperator
        public static readonly string[] OperatorCommands =
        {
            "cmd_npr", "cmd_ncr", "cmd_div_r"
        };

        // the view keys: they change the result form and leave the formula alone;
        // during input they evaluate first
        // (without the °′″ key, which is a view key only on a result and types a marker during input)
        // (without the S⇔D key, which has a command of its own)
        public static readonly string[] ViewKeys =
        {
            "cmd_prime", "cmd_eng", "cmd_eng_back", "cmd_frac_swap", "cmd_degrees"
        };

        // the keys that change a mode instead of the formula;
        // the input and a shown result stay exactly as they are
        public static readonly string[] ModeOnly =
        {
            "cmd_shift", "cmd_trig_inv", "cmd_trig_hyp",
            "cmd_angle_cycle", "cmd_angle_deg", "cmd_angle_rad", "cmd_angle_gra"
        };

        public static readonly string[] Navigation =
        {
            "cmd_nav_left", "cmd_nav_right", "cmd_nav_up", "cmd_nav_down"
        };

        public static readonly string[] Operators = { "+", "-", "*", "/" };

        public static readonly string[] Digits =
        {
            "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "."
        };

        // every sign a key can send through InputCommand, commands and characters alike
        public static IEnumerable<string> Everything()
        {
            foreach (string command in Commands) yield return command;
            foreach (string op in Operators) yield return op;
            foreach (string digit in Digits) yield return digit;
        }

        // every sign as a row of its own, the shape an xunit theory takes
        public static IEnumerable<object[]> EveryKey()
        {
            foreach (string key in Everything()) yield return new object[] { key };
        }


        // === source layout ===

        // the path of the markup of a page, which the tests read straight off disk
        // (CallerFilePath resolves at compile time, so no working directory is needed)
        public static string PageMarkupPath(string page)
        {
            return Path.Combine(RepositoryRoot(), "FluentMath", "Views", page + ".xaml");
        }

        private static string RepositoryRoot([CallerFilePath] string testSourcePath = "")
        {
            // this file sits in FluentMath.Tests, one level under the repository root
            string testProject = Path.GetDirectoryName(testSourcePath)!;

            return Path.GetDirectoryName(testProject)!;
        }
    }
}
