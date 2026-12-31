using System;
using FluentMath.Models;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;
using Windows.UI.Core;

namespace FluentMath.Views
{
    // the keyboard router:
    // hands the physical keyboard and the clipboard to the page the frame shows
    //
    // - order: the window root sees every key first, so Enter calculates even with a key of the keypad focused
    // - a text box or an open combo box: keeps its keys
    // - focus tabbed into the navigation pane: Enter, Escape and the arrows stay there; characters, Backspace,
    //   Delete and the Ctrl keys still go to the page
    // - a held key: types once and shows its key pressed until it comes up; its repeats are dropped
    public sealed class KeyboardRouter
    {
        private readonly Frame _frame;

        private VirtualKey _lastDown; // the key the next character is typed with
        private (IKeyboardPage Page, VirtualKey Key)? _held; // the key held down, and the page that shows it pressed

        public KeyboardRouter(UIElement root, Frame frame)
        {
            _frame = frame;

            root.PreviewKeyDown += Root_PreviewKeyDown;
            root.PreviewKeyUp += Root_PreviewKeyUp;
            root.CharacterReceived += Root_CharacterReceived;
        }

        private IKeyboardPage? Page => _frame.Content as IKeyboardPage;


        // === keys ===

        // a key went down: Ctrl letters and the keys without a character go to the page
        private void Root_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
        {
            bool repeat = e.KeyStatus.WasKeyDown;
            if (!repeat) _lastDown = e.Key;

            if (Page is not IKeyboardPage page || IsTyping(sender)) return;

            DependencyObject? focused = FocusedElement(sender);
            bool inPage = IsForPage(focused);

            // Space presses a button only where the Tab key put the focus, never one a click left it on
            // (a dead ^ that waits for the Space is lost with it; ^ followed by a digit still types both)
            if (e.Key == VirtualKey.Space && !IsKeyboardFocused(focused))
            {
                e.Handled = true;
                return;
            }

            // Ctrl letters, but not with Alt, since AltGr arrives as Ctrl+Alt and types a character
            if (IsDown(VirtualKey.Control) && !IsDown(VirtualKey.Menu))
            {
                if (e.Key == VirtualKey.C) { if (!repeat) Copy(page); }
                else if (e.Key == VirtualKey.V) { if (!repeat) Paste(page); }
                else if (e.Key == VirtualKey.H && page.HasHistory) { if (!repeat) page.ToggleHistory(); }
                else if (e.Key >= VirtualKey.A && e.Key <= VirtualKey.Z
                    && KeyMap.ForControlLetter((char)e.Key, page.KeyPad) is string letterSign) Press(page, letterSign, e.Key, repeat);
                else return;

                e.Handled = true;
                return;
            }

            string? sign = e.Key switch
            {
                VirtualKey.Back => KeyMap.Backspace,
                VirtualKey.Delete => KeyMap.Clear,
                VirtualKey.Enter when inPage => KeyMap.Calculate,
                VirtualKey.Escape when inPage => KeyMap.Clear,
                VirtualKey.Left when inPage => KeyMap.Left,
                VirtualKey.Right when inPage => KeyMap.Right,
                VirtualKey.Up when inPage => KeyMap.Up,
                VirtualKey.Down when inPage => KeyMap.Down,
                _ => null
            };
            if (sign == null) return;

            // Enter does nothing on a converter page, but is taken, so it never clicks a focused key
            if (page.KeyPad != PadKind.Converter || sign != KeyMap.Calculate) Press(page, sign, e.Key, repeat);
            e.Handled = true;
        }

        // a key came up: its key on the keypad shows released
        private void Root_PreviewKeyUp(object sender, KeyRoutedEventArgs e)
        {
            if (_held is { Key: VirtualKey key } && key == e.Key) ReleaseHeld();
        }

        // a character was typed: the page types its sign
        // (a Ctrl letter arrives as a control character and is left out)
        private void Root_CharacterReceived(UIElement sender, CharacterReceivedRoutedEventArgs e)
        {
            if (Page is not IKeyboardPage page || IsTyping(sender) || e.Character < ' ') return;

            string? sign = KeyMap.ForCharacter(e.Character, page.KeyPad);
            if (sign == null) return;

            Press(page, sign, _lastDown, e.KeyStatus.WasKeyDown);
            e.Handled = true;
        }

        // types a sign on the page and holds its key;
        // a repeat does nothing, but its caller marks it handled, so it reaches no focused button
        private void Press(IKeyboardPage page, string sign, VirtualKey key, bool repeat)
        {
            if (repeat) return;

            ReleaseHeld();
            page.Press(sign);
            _held = (page, key);
        }

        // shows the held key released
        // (MainWindow calls it when the window is deactivated, which then never sees the key come up)
        public void ReleaseHeld()
        {
            _held?.Page.Release();
            _held = null;
        }

        private static bool IsDown(VirtualKey key)
        {
            return InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);
        }


        // === focus ===

        private static DependencyObject? FocusedElement(object sender)
        {
            return sender is UIElement { XamlRoot: XamlRoot root } ? FocusManager.GetFocusedElement(root) as DependencyObject : null;
        }

        // whether the focus is in a text box or an open combo box, which keeps its keys
        private static bool IsTyping(object sender)
        {
            return FocusedElement(sender) switch
            {
                TextBox or PasswordBox or RichEditBox or AutoSuggestBox => true,
                ComboBox box => box.IsDropDownOpen,
                _ => false
            };
        }

        // whether Enter, Escape and the arrows go to the page:
        // - no focus at all: yes (the window opens without one)
        // - focus in the frame: yes
        // - focus outside, left by a click: yes (a clicked navigation entry, or the hamburger button)
        // - focus outside, put there by the Tab key: no
        private bool IsForPage(DependencyObject? element)
        {
            if (element == null || IsInFrame(element)) return true;

            return !IsKeyboardFocused(element);
        }

        private static bool IsKeyboardFocused(DependencyObject? element)
        {
            return element is Control { FocusState: FocusState.Keyboard };
        }

        private bool IsInFrame(DependencyObject element)
        {
            for (DependencyObject? node = element; node != null; node = VisualTreeHelper.GetParent(node))
            {
                if (node == _frame) return true;
            }
            return false;
        }


        // === clipboard ===

        // "Copy" and "Paste" of the right click menu (see ClipboardMenu)
        public void CopyFromPage()
        {
            if (Page is IKeyboardPage page) Copy(page);
        }

        public void PasteIntoPage()
        {
            if (Page is IKeyboardPage page) Paste(page);
        }

        public bool CanCopy => Page?.CopyText() != null;

        public static bool CanPaste
        {
            get
            {
                try { return Clipboard.GetContent().Contains(StandardDataFormats.Text); }
                catch (Exception) { return false; } // another app holds the clipboard for a moment
            }
        }

        private static void Copy(IKeyboardPage page)
        {
            if (page.CopyText() is not string text) return;

            DataPackage package = new DataPackage();
            package.SetText(text);

            try { Clipboard.SetContent(package); }
            catch (Exception) { } // another app holds the clipboard; the copy is lost
        }

        private static async void Paste(IKeyboardPage page)
        {
            try
            {
                DataPackageView content = Clipboard.GetContent();
                if (!content.Contains(StandardDataFormats.Text)) return;

                string text = await content.GetTextAsync();
                page.Paste(text);
            }
            catch (Exception) { } // another app holds the clipboard, or it changed while it was read
        }
    }
}
