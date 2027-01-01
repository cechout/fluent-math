using System.Collections.Generic;
using System.Windows.Input;
using FluentMath.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace FluentMath.Views
{
    // the keys of a page by their sign:
    // shows the key of a sign pressed while it is held on the keyboard
    //
    // - sign of a key: its CommandParameter, or the sign handed in for its command
    // - key in a closed panel: not in the visual tree, so it types without showing pressed
    public sealed class PadKeys
    {
        private readonly FrameworkElement _root;
        private readonly IReadOnlyDictionary<ICommand, string> _commandSigns;
        private List<(Button Button, string Sign)>? _keys; // found on the first press; the keys of a page never change
        private Button? _held; // the key shown pressed until Release

        public PadKeys(FrameworkElement root, IReadOnlyDictionary<ICommand, string> commandSigns)
        {
            _root = root;
            _commandSigns = commandSigns;
        }

        // shows the key of a sign pressed
        // (two keys can share a cell, one per shift layer; the collapsed one has no width and is passed over)
        public void Hold(string sign)
        {
            Release();
            _keys ??= FindKeys();

            foreach ((Button button, string key) in _keys)
            {
                if (key != sign || !button.IsEnabled || button.ActualWidth == 0) continue;

                VisualStateManager.GoToState(button, "Pressed", false);
                _held = button;
                return;
            }
        }

        public void Release()
        {
            if (_held == null) return;

            VisualStateManager.GoToState(_held, "Normal", true);
            _held = null;
        }

        private List<(Button, string)> FindKeys()
        {
            List<(Button, string)> keys = new List<(Button, string)>();
            Collect(_root, keys);
            return keys;
        }

        // adds every key under parent that has a sign
        private void Collect(DependencyObject parent, List<(Button, string)> keys)
        {
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);

                if (child is Button button && SignOf(button) is string sign)
                {
                    keys.Add((button, sign));
                    continue;
                }
                Collect(child, keys);
            }
        }

        // the sign of a key; null for a button without a command or without a text to send:
        // number key 7 → "7"
        // equals key   → "="
        private string? SignOf(Button button)
        {
            if (button.Command == null) return null;
            if (_commandSigns.TryGetValue(button.Command, out string? sign)) return sign;

            return button.CommandParameter as string;
        }

        // the signs of the equals key, the delete key and the clear key, which send no CommandParameter
        public static Dictionary<ICommand, string> CalculatorCommands(ICommand calculate, ICommand backspace, ICommand clear)
        {
            return new Dictionary<ICommand, string>
            {
                [calculate] = KeyMap.Calculate,
                [backspace] = KeyMap.Backspace,
                [clear] = KeyMap.Clear
            };
        }
    }
}
