using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Collections.Generic;
using System.Linq;

namespace FluentMath.Views
{
    // the small key labels:
    // shrinks every key label of a keypad while the keypad is shorter than a threshold
    internal sealed class SmallKeyLabels
    {
        private readonly Panel _keypad;
        private readonly double _belowHeight;
        private readonly double _scale;

        private bool _isSmall;

        // every key label with its size from the markup; collected on the first switch
        private List<(DependencyObject Label, DependencyProperty Property, double Size)>? _labels;

        // starts watching a keypad: below belowHeight (in px) its key labels take scale of their size
        // (the SizeChanged handler of the keypad keeps the instance alive)
        public static void Attach(Panel keypad, double belowHeight, double scale)
        {
            _ = new SmallKeyLabels(keypad, belowHeight, scale);
        }

        private SmallKeyLabels(Panel keypad, double belowHeight, double scale)
        {
            _keypad = keypad;
            _belowHeight = belowHeight;
            _scale = scale;

            _keypad.SizeChanged += Keypad_SizeChanged;
        }

        // keypad: its size changed, so the key labels switch when the threshold was crossed
        // (the height comes from its row, not from its keys, so a switch never triggers the next one)
        private void Keypad_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            bool small = e.NewSize.Height < _belowHeight;
            if (small == _isSmall) return;

            _isSmall = small;
            _labels ??= CollectLabels();

            double scale = small ? _scale : 1;
            foreach ((DependencyObject label, DependencyProperty property, double size) in _labels)
            {
                label.SetValue(property, size * scale);
            }
        }

        // every text and glyph on the keys, also those inside a panel, as on the fraction key
        private List<(DependencyObject Label, DependencyProperty Property, double Size)> CollectLabels()
        {
            var labels = new List<(DependencyObject Label, DependencyProperty Property, double Size)>();

            foreach (Button key in _keypad.Children.OfType<Button>())
            {
                CollectLabels(key.Content, labels);
            }

            return labels;
        }

        private static void CollectLabels(object content, List<(DependencyObject Label, DependencyProperty Property, double Size)> labels)
        {
            switch (content)
            {
                case TextBlock text:
                    labels.Add((text, TextBlock.FontSizeProperty, text.FontSize));
                    break;

                case FontIcon icon:
                    labels.Add((icon, FontIcon.FontSizeProperty, icon.FontSize));
                    break;

                case Panel panel:
                    foreach (UIElement child in panel.Children)
                    {
                        CollectLabels(child, labels);
                    }
                    break;
            }
        }
    }
}
