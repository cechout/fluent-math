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

            MenuFlyout menu = new MenuFlyout();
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
