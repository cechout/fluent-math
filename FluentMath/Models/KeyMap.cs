using System.Collections.Generic;
using System.Globalization;

namespace FluentMath.Models
{
    // which keys a page has; a page only types what its own keys can type
    public enum PadKind
    {
        Standard,
        Scientific,
        Converter
    }

    // the key map of the physical keyboard and the clipboard:
    // turns what is typed or pasted into the signs of the keys of a page
    //
    // - ForCharacter: a typed character
    // - ForControlLetter: a letter with Ctrl
    // - ForPaste: a pasted text
    //
    // the letters are those of the Windows Calculator;
    // a sign is the CommandParameter of its key, or Calculate, Backspace or Clear
    public static class KeyMap
    {
        // the equals key, the delete key and the clear key
        // (each has a command of its own rather than a parameter of InputCommand)
        public const string Calculate = "=";
        public const string Backspace = "cmd_backspace";
        public const string Clear = "cmd_clear";

        // the arrow keys, as the caret bar sends them
        public const string Left = "cmd_nav_left";
        public const string Right = "cmd_nav_right";
        public const string Up = "cmd_nav_up";
        public const string Down = "cmd_nav_down";


        // === typed keys ===

        // the sign a typed character presses; null when the page has no key for it:
        // "√" → "cmd_sqrt"
        // "," → ".", so the numpad works in every region
        // "q" → "cmd_pow_2"; null on a converter page
        public static string? ForCharacter(char c, PadKind pad)
        {
            if (char.IsAsciiDigit(c)) return c.ToString();
            if (c == '.' || c == ',') return ".";
            if (pad == PadKind.Converter) return null;

            // the slash is the fraction key on the Scientific page and the division on the Standard page;
            // ÷ and : divide on both pages
            if (c == '/') return pad == PadKind.Scientific ? "cmd_frac" : "/";

            string? sign = c switch
            {
                '+' => "+",
                '-' or '−' => "-",
                '*' or '×' => "*",
                '÷' or ':' => "/",
                '(' => "cmd_paren_open",
                ')' => "cmd_paren_close",
                '=' => Calculate,
                '@' or '√' => "cmd_sqrt",
                'q' or '²' => "cmd_pow_2",
                _ => null
            };
            if (sign != null || pad != PadKind.Scientific) return sign;

            return c switch
            {
                '^' or 'y' => "cmd_pow_n",
                '!' => "cmd_fact",
                '%' => "cmd_percent",
                'p' or 'π' => "cmd_pi",
                'e' => "cmd_e",
                'x' => "cmd_exp",
                'm' => "cmd_dms",
                'r' => "cmd_inv",
                'l' => "cmd_log",
                'n' => "cmd_ln",
                's' => "cmd_sin",
                'o' => "cmd_cos",
                't' => "cmd_tan",
                'S' => "cmd_asin",
                'O' => "cmd_acos",
                'T' => "cmd_atan",
                _ => null
            };
        }

        // the sign a letter types with Ctrl, letter in upper case; null when the page has no key for it
        public static string? ForControlLetter(char letter, PadKind pad)
        {
            if (pad != PadKind.Scientific) return null;

            return letter switch
            {
                'S' => "cmd_sinh",
                'O' => "cmd_cosh",
                'T' => "cmd_tanh",
                'N' => "cmd_pow_e",
                'Y' => "cmd_root_n",
                _ => null
            };
        }


        // === pasted text ===

        // the signs that type the text; null for an empty text, or when the page has no key for a piece of it
        // - a converter page: takes one plain number
        // - a calculator page: reads plain notation (see PasteReader)
        //
        // "1,5" on a converter page    → 1 . 5
        // "1,5e-3" on a converter page → 1 . 5 e-3, the exponent as one sign
        // "1.5 km" on a converter page → null
        // "1 + 2" on a calculator page → 1 + 2
        public static List<string>? ForPaste(string text, PadKind pad)
        {
            if (pad == PadKind.Converter) return ForPastedNumber(text.Trim());

            PasteReader reader = new PasteReader(text, pad);
            return reader.Read();
        }

        private static List<string>? ForPastedNumber(string text)
        {
            List<string> signs = new List<string>();
            bool hasMark = false;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if ((c == 'e' || c == 'E') && signs.Exists(s => s != "."))
                {
                    string? exponent = ExponentSign(text.Substring(i + 1));
                    if (exponent == null) return null;

                    signs.Add(exponent);

                    // refuses a number past the range of a double
                    return double.IsFinite(double.Parse(string.Concat(signs), CultureInfo.InvariantCulture)) ? signs : null;
                }

                string? sign = ForCharacter(c, PadKind.Converter);
                if (sign == null) return null;

                if (sign == ".")
                {
                    if (hasMark) return null;
                    hasMark = true;
                }
                signs.Add(sign);
            }

            return signs.Exists(s => s != ".") ? signs : null;
        }

        // the text behind the e of a number as one sign; null when it is no whole number:
        // "-9" → "e-9"
        // "+3" → "e3"
        private static string? ExponentSign(string text)
        {
            string digits = text.TrimStart('+', '-', '−');
            if (text.Length - digits.Length > 1 || digits.Length == 0) return null;

            foreach (char c in digits)
            {
                if (!char.IsAsciiDigit(c)) return null;
            }

            bool isNegative = text[0] == '-' || text[0] == '−';
            return (isNegative ? "e-" : "e") + digits;
        }

        // the reader of a text pasted on a calculator page:
        // turns plain notation into signs: numbers, + - * /, brackets, and the few marks a text editor can write
        //
        // - ^ and √: take a number, π or a bracketed group into their slot, without the brackets, and leave with Right
        // - e or E between two numbers: the EXP key
        // - any other letter: refuses the text, since letters are shortcuts and never text
        //
        // "2^3"     → 2 cmd_pow_n 3 cmd_nav_right
        // "√(9+16)" → cmd_sqrt 9 + 1 6 cmd_nav_right
        // "1.5E-3"  → 1 . 5 cmd_exp - 3 cmd_nav_right
        // "sin(30)" → null
        private sealed class PasteReader
        {
            private readonly string _text;
            private readonly PadKind _pad;
            private readonly List<string> _signs = new List<string>();
            private int _index;

            // the marks that type one sign each
            // (a number, ^, √ and an opening bracket are read before them, see ReadItem)
            private const string PlainMarks = "+-−*×/÷:()²!%π";

            public PasteReader(string text, PadKind pad)
            {
                _text = text;
                _pad = pad;
            }

            public List<string>? Read()
            {
                if (!ReadSequence(inGroup: false)) return null;

                return _signs.Count > 0 ? _signs : null;
            }

            // reads up to the end of the text, or in a group up to its closing bracket, which is left for the caller;
            // false when the page cannot type a piece
            private bool ReadSequence(bool inGroup)
            {
                while (true)
                {
                    SkipSpace();
                    if (_index >= _text.Length) return true;

                    char c = _text[_index];
                    if (inGroup && c == ')') return true;

                    if (!ReadItem(c)) return false;
                }
            }

            private bool ReadItem(char c)
            {
                if (char.IsAsciiDigit(c) || c == '.' || c == ',') return ReadNumber();

                if (c == '^') return _pad == PadKind.Scientific && ReadSlot("cmd_pow_n");
                if (c == '√') return ReadSlot("cmd_sqrt");

                if (c == '(')
                {
                    _index++;
                    _signs.Add("cmd_paren_open");
                    if (!ReadSequence(inGroup: true)) return false;

                    // an unclosed bracket is as fine as one typed and never closed:
                    // "2(1+2" → 2 cmd_paren_open 1 + 2
                    if (_index < _text.Length)
                    {
                        _index++;
                        _signs.Add("cmd_paren_close");
                    }
                    return true;
                }

                return ReadMark(c);
            }

            private bool ReadMark(char c)
            {
                if (PlainMarks.IndexOf(c) < 0) return false;

                // a pasted slash divides on both calculator pages, since a text gives a fraction no slots:
                // "1/2" → 1 / 2, not 1 cmd_frac 2
                string? sign = c == '/' ? "/" : ForCharacter(c, _pad);
                if (sign == null) return false;

                _index++;
                _signs.Add(sign);
                return true;
            }

            // reads one number, with one decimal mark at most:
            // "1,5"   → 1 . 5
            // "1.2.3" → false
            // (an e or E right behind the number is the EXP key, see ReadExponent)
            private bool ReadNumber()
            {
                bool hasMark = false;

                while (_index < _text.Length)
                {
                    char c = _text[_index];

                    if (char.IsAsciiDigit(c)) _signs.Add(c.ToString());
                    else if (c == '.' || c == ',')
                    {
                        if (hasMark) return false;
                        hasMark = true;
                        _signs.Add(".");
                    }
                    else break;

                    _index++;
                }

                if (_index < _text.Length && (_text[_index] == 'e' || _text[_index] == 'E')) return ReadExponent();
                return true;
            }

            private bool ReadExponent()
            {
                if (_pad != PadKind.Scientific) return false;

                _index++;
                _signs.Add("cmd_exp");

                if (_index < _text.Length && (_text[_index] == '-' || _text[_index] == '−'))
                {
                    _signs.Add("-");
                    _index++;
                }
                else if (_index < _text.Length && _text[_index] == '+') _index++;

                int start = _index;
                while (_index < _text.Length && char.IsAsciiDigit(_text[_index]))
                {
                    _signs.Add(_text[_index].ToString());
                    _index++;
                }
                if (_index == start) return false;

                _signs.Add(Right);
                return true;
            }

            // types the key that opens a slot, the operand inside the slot, and Right out of it;
            // false without an operand, or for a bracket that is never closed:
            // "√9+1"   → cmd_sqrt 9 cmd_nav_right, and +1 stays outside
            // "√(9+16" → false
            private bool ReadSlot(string key)
            {
                _index++;
                _signs.Add(key);
                SkipSpace();
                if (_index >= _text.Length) return false;

                char c = _text[_index];
                if (c == '(')
                {
                    _index++;
                    if (!ReadSequence(inGroup: true) || _index >= _text.Length) return false;
                    _index++;
                }
                else if (c == '-' || c == '−')
                {
                    _index++;
                    _signs.Add("-");
                    if (!ReadOperand()) return false;
                }
                else if (!ReadOperand()) return false;

                _signs.Add(Right);
                return true;
            }

            private bool ReadOperand()
            {
                if (_index >= _text.Length) return false;

                char c = _text[_index];
                if (char.IsAsciiDigit(c) || c == '.' || c == ',') return ReadNumber();
                if (c == 'π') return ReadMark(c);
                return false;
            }

            private void SkipSpace()
            {
                while (_index < _text.Length && char.IsWhiteSpace(_text[_index])) _index++;
            }
        }
    }
}
