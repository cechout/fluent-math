using Microsoft.UI.Xaml.Controls;

namespace FluentMath.Views
{
    // the right click menu of the display and of the amount lines:
    // "Copy" and "Paste", which do the same as Ctrl+C and Ctrl+V (see KeyboardRouter)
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
            // problem: a menu in a popup window of its own shows the busy cursor until the mouse moves
            // https://github.com/microsoft/microsoft-ui-xaml/issues/8829
            // https://github.com/microsoft/microsoft-ui-xaml/issues/12516
            // fix: the menu stays inside the app window, so it gets no popup window; its two items always fit
            // (Windows App SDK 2.7.2)
            MenuFlyout menu = new MenuFlyout { ShouldConstrainToRootBounds = true };
            menu.Items.Add(copy);
            menu.Items.Add(paste);

            // enables "Copy" and "Paste" as the menu opens, when it is known what there is to copy and to paste
            menu.Opening += (_, _) =>
            {
                copy.IsEnabled = MainWindow.Instance.Keyboard.CanCopy;
                paste.IsEnabled = KeyboardRouter.CanPaste;
            };

            return menu;
        }
    }
}
