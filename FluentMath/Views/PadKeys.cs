using System;
using System.Collections.Generic;
using System.Windows.Input;
using FluentMath.Models;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace FluentMath.Views
{
    // the pad keys of a page by their sign, so a typed key shows the pressed state on its button
    //
    // a button sends its CommandParameter, or one of the commands handed in; a key in a closed panel is not
    // in the tree and types without a flash
    public sealed class PadKeys
    {
        // --- flash ---
        private const int KeyFlashDuration = 100; // in ms

        private readonly FrameworkElement _root;
        private readonly IReadOnlyDictionary<ICommand, string> _commandSigns;
        private List<(Button Button, string Sign)>? _keys; // found on the first press, the pads never change

        public PadKeys(FrameworkElement root, IReadOnlyDictionary<ICommand, string> commandSigns)
        {
            _root = root;
            _commandSigns = commandSigns;
        }

        // the visible button of the sign; a shift layer holds two buttons in one cell, one collapsed
        public void Flash(string sign)
        {
            _keys ??= FindKeys();

            foreach ((Button button, string key) in _keys)
            {
                if (key != sign || !button.IsEnabled || button.ActualWidth == 0) continue;

                VisualStateManager.GoToState(button, "Pressed", false);

                DispatcherQueueTimer timer = button.DispatcherQueue.CreateTimer();
                timer.Interval = TimeSpan.FromMilliseconds(KeyFlashDuration);
                timer.IsRepeating = false;
                timer.Tick += (_, _) => VisualStateManager.GoToState(button, "Normal", true);
                timer.Start();
                return;
            }
        }

        private List<(Button, string)> FindKeys()
        {
            List<(Button, string)> keys = new List<(Button, string)>();
            Collect(_root, keys);
            return keys;
        }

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

        private string? SignOf(Button button)
        {
            if (button.Command == null) return null;
            if (_commandSigns.TryGetValue(button.Command, out string? sign)) return sign;

            return button.CommandParameter as string;
        }

        // the three command keys every calculator pad has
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
