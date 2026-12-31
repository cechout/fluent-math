using FluentMath.Models;

namespace FluentMath.Views
{
    // a page the keyboard types into
    // (KeyboardRouter hands it the keys, the page knows its keypad)
    public interface IKeyboardPage
    {
        PadKind KeyPad { get; }

        // types a sign from KeyMap and shows its key pressed until Release
        void Press(string sign);

        // the key of the last Press came up
        void Release();

        // the text for the clipboard; null when there is nothing to copy
        string? CopyText();

        // types a pasted text; false when the page has no keys for it
        bool Paste(string text);

        // whether the page can show a history right now; Ctrl+H toggles it then
        bool HasHistory => false;
        void ToggleHistory() { }
    }
}
