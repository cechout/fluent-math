using FluentMath.Models;

namespace FluentMath.Views
{
    // a page the keyboard types into; MainWindow routes the keys, the page knows its pad
    public interface IKeyboardPage
    {
        PadKind KeyPad { get; }

        // a sign from KeyMap, typed and shown on its pad key
        void Press(string sign);

        // null when there is nothing to copy
        string? CopyText();

        // false when the page cannot type the text
        bool Paste(string text);
    }
}
