using Microsoft.UI.Xaml.Controls;

namespace FluentMath.Views
{
    // the right-click menu of a display: Copy and Paste, through the same router as Ctrl+C and Ctrl+V
    public static class ClipboardMenu
    {
        public static MenuFlyout Create()
        {
            MenuFlyoutItem copy = new MenuFlyoutItem
            {
                Text = "Copy",
                Icon = new FontIcon { Glyph = "\uE8C8" },
                KeyboardAcceleratorTextOverride = "Ctrl+C"
            };
            MenuFlyoutItem paste = new MenuFlyoutItem
            {
                Text = "Paste",
                Icon = new FontIcon { Glyph = "\uE77F" },
                KeyboardAcceleratorTextOverride = "Ctrl+V"
            };

            copy.Click += (_, _) => MainWindow.Instance.Keyboard.CopyFromPage();
            paste.Click += (_, _) => MainWindow.Instance.Keyboard.PasteIntoPage();

            // --- workaround: busy cursor over a windowed flyout ---
            // a menu WinUI hosts in a popup window of its own shows the busy cursor until the mouse moves
            // (microsoft-ui-xaml #8829, #12516, open; Windows App SDK 2.7.2); kept inside the app window it
            // gets no popup window, and two items always fit
            MenuFlyout menu = new MenuFlyout { ShouldConstrainToRootBounds = true };
            menu.Items.Add(copy);
            menu.Items.Add(paste);

            // what there is to copy and paste is only known when the menu opens
            menu.Opening += (_, _) =>
            {
                copy.IsEnabled = MainWindow.Instance.Keyboard.CanCopy;
                paste.IsEnabled = KeyboardRouter.CanPaste;
            };

            return menu;
        }
    }
}
