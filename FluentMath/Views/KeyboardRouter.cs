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
    // the physical keyboard and the clipboard, for whichever page the frame shows:
    // the window root sees every key first, so Enter evaluates even with a pad button focused
    //
    // it stays out of text boxes and open combo boxes; with the focus tabbed into the navigation pane, only
    // characters, Backspace, Delete and the clipboard keys go to the page, the rest stays the panes
    //
    // a held key types once and shows its pad key pressed until it comes up; the repeats of the keyboard are dropped
    public sealed class KeyboardRouter
    {
        private readonly Frame _frame;

        private VirtualKey _lastDown; // the key a character that follows was typed with
        private (IKeyboardPage Page, VirtualKey Key)? _held; // the press whose pad key is shown down

        public KeyboardRouter(UIElement root, Frame frame)
        {
            _frame = frame;

            root.PreviewKeyDown += Root_PreviewKeyDown;
            root.PreviewKeyUp += Root_PreviewKeyUp;
            root.CharacterReceived += Root_CharacterReceived;
        }

        private IKeyboardPage? Page => _frame.Content as IKeyboardPage;


        // === keys ===

        private void Root_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
        {
            bool repeat = e.KeyStatus.WasKeyDown;
            if (!repeat) _lastDown = e.Key;

            if (Page is not IKeyboardPage page || IsTyping(sender)) return;

            DependencyObject? focused = FocusedElement(sender);
            bool inPage = IsForPage(focused);

            // Space presses a button only where the Tab key put the focus, never the one a click left it on
            // (a dead ^ waiting for the Space is lost with it; ^ followed by the digit still types both)
            if (e.Key == VirtualKey.Space && !IsKeyboardFocused(focused))
            {
                e.Handled = true;
                return;
            }

            // Ctrl letters, unless Alt is down too; an AltGr character is Ctrl+Alt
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

            // Enter of the converter has nothing to do, and still must not click a focused key
            if (page.KeyPad != PadKind.Converter || sign != KeyMap.Calculate) Press(page, sign, e.Key, repeat);
            e.Handled = true;
        }

        private void Root_PreviewKeyUp(object sender, KeyRoutedEventArgs e)
        {
            if (_held is { Key: VirtualKey key } && key == e.Key) ReleaseHeld();
        }

        // Ctrl letters arrive here as control characters and are left out
        private void Root_CharacterReceived(UIElement sender, CharacterReceivedRoutedEventArgs e)
        {
            if (Page is not IKeyboardPage page || IsTyping(sender) || e.Character < ' ') return;

            string? sign = KeyMap.ForCharacter(e.Character, page.KeyPad);
            if (sign == null) return;

            Press(page, sign, _lastDown, e.KeyStatus.WasKeyDown);
            e.Handled = true;
        }

        // a repeat is taken and dropped, so it reaches no focused button either
        private void Press(IKeyboardPage page, string sign, VirtualKey key, bool repeat)
        {
            if (repeat) return;

            ReleaseHeld();
            page.Press(sign);
            _held = (page, key);
        }

        // also when the window loses the keyboard, which then never sees the key come up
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

        private static bool IsTyping(object sender)
        {
            return FocusedElement(sender) switch
            {
                TextBox or PasswordBox or RichEditBox or AutoSuggestBox => true,
                ComboBox box => box.IsDropDownOpen,
                _ => false
            };
        }

        // whether Enter, Escape and the arrows go to the page: with the focus in the frame, with none at all
        // (the way the window opens), or with a focus outside it that a click left rather than the Tab key
        // (the clicked navigation item, or the menu button a closed pane hands its focus back to)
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

        // the right-click menus call these too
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
                catch (Exception) { return false; } // the clipboard is held by another app for a moment
            }
        }

        private static void Copy(IKeyboardPage page)
        {
            if (page.CopyText() is not string text) return;

            DataPackage package = new DataPackage();
            package.SetText(text);

            try { Clipboard.SetContent(package); }
            catch (Exception) { } // the clipboard is held by another app; the copy is lost, as in Notepad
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
            catch (Exception) { } // the clipboard is held by another app, or changed while it was read
        }
    }
}
