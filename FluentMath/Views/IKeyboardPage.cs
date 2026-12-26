using FluentMath.Models;

namespace FluentMath.Views
{
    // a page the keyboard types into; MainWindow routes the keys, the page knows its pad
    public interface IKeyboardPage
    {
        PadKind KeyPad { get; }

        // a sign from KeyMap, typed and shown pressed on its pad key until Release
        void Press(string sign);

        // the key of the last Press came up
        void Release();

        // null when there is nothing to copy
        string? CopyText();

        // false when the page cannot type the text
        bool Paste(string text);

        // Ctrl+H, on a page that shows a history right now
        bool HasHistory => false;
        void ToggleHistory() { }
    }
}
