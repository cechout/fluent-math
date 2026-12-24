using System.Collections.Generic;

namespace FluentMath.Models
{
    // which pad a page has; a page only types what its own pad can type
    public enum PadKind
    {
        Standard,
        Scientific,
        Converter
    }

    // the physical keyboard and the clipboard:
    // a typed character, a Ctrl letter or a pasted text in, the signs of the pad keys out
    //
    // the letters are those of the Windows Calculator; the signs are the CommandParameters of the pad, plus
    // the three keys that have a command of their own
    public static class KeyMap
    {
        // the keys with a command of their own rather than an InputCommand parameter
        public const string Calculate = "=";
        public const string Backspace = "cmd_backspace";
        public const string Clear = "cmd_clear";

        // the arrows, as the caret bar sends them
        public const string Left = "cmd_nav_left";
        public const string Right = "cmd_nav_right";
        public const string Up = "cmd_nav_up";
        public const string Down = "cmd_nav_down";


        // === typed keys ===

        // both marks type the decimal point, so the numpad works in every region
        public static string? ForCharacter(char c, PadKind pad)
        {
            if (char.IsAsciiDigit(c)) return c.ToString();
            if (c == '.' || c == ',') return ".";
            if (pad == PadKind.Converter) return null;

            // the slash is the fraction where the pad has one in the stack, the division sign elsewhere;
            // ÷ and : stay the division on both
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

        // a letter pressed with Ctrl, given in upper case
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

        // the signs that type the text, or null when a piece of it is not on the pad
        // (a converter takes one plain number; a calculator reads plain notation, see PasteReader)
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

            foreach (char c in text)
            {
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

        // plain notation: numbers, the four signs, brackets, and the few marks a text editor can write
        //
        // ^ and √ take a number or a bracketed group, typed into their slot without the brackets and left with
        // Right; 1.5E-3 is the EXP key; letters are shortcuts, never text, so sin is refused
        private sealed class PasteReader
        {
            private readonly string _text;
            private readonly PadKind _pad;
            private readonly List<string> _signs = new List<string>();
            private int _index;

            // the marks a text can carry beyond numbers and the slot builders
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

            // up to the end, or up to the closing bracket of a group, which is left for the caller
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

                    // an unclosed bracket is as fine as one typed and never closed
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

                // a pasted slash divides on every pad, the text gives no fraction its slots
                string? sign = c == '/' ? "/" : ForCharacter(c, _pad);
                if (sign == null) return false;

                _index++;
                _signs.Add(sign);
                return true;
            }

            // one decimal point per number; an E with a signed integer behind it is the EXP key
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

                if (_index < _text.Length && _text[_index] == 'E') return ReadExponent();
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

            // the key that opens the slot, the operand inside it, and Right out of it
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
