using FluentMath.Models;
using FluentMath.Models.Layout;
using FluentMath.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;

namespace FluentMath.Controls
{
    // the history of one calculator:
    // every successful calculation, the formula small over the result, newest first; a click types the
    // result in at the caret, a right click deletes one entry, the clear key empties the list
    public sealed partial class HistoryPanel : UserControl
    {
        // --- entry lines ---
        // in px; the formula as the calculation line draws it, the result one step larger
        private const double FormulaFontSize = 14;
        private const double ResultFontSize = 22;

        private CalculatorViewModel? _viewModel;

        // the right click menu of an entry, one for all of them; it reads its entry from the item it opens on
        private readonly MenuFlyout _entryMenu;

        // the result of an entry was typed in; the page closes a sheet that covers the pad
        public event EventHandler? EntryRecalled;


        // === constructor ===

        public HistoryPanel()
        {
            this.InitializeComponent();

            _entryMenu = CreateEntryMenu();
        }


        // === binding ===

        // set once by the page; (never unsubscribed, the page, panel and ViewModel live together)
        public CalculatorViewModel ViewModel
        {
            get => _viewModel!;
            set
            {
                _viewModel = value;
                EntryList.ItemsSource = value.History.Entries;
                value.History.Entries.CollectionChanged += Entries_CollectionChanged;
                ShowEmptyState();
            }
        }

        private void Entries_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            ShowEmptyState();
        }

        private void ShowEmptyState()
        {
            bool empty = _viewModel == null || _viewModel.History.Entries.Count == 0;

            EmptyText.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            ClearButton.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        }

        // the decimal mark and the digit groups come from the settings, so a way back draws them again
        public void Redraw()
        {
            EntryList.ItemsSource = null;
            EntryList.ItemsSource = _viewModel?.History.Entries;
        }


        // === entries ===

        // the two lines of an entry cannot be bound to, so they are filled as the container comes up
        private void EntryList_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue || args.Item is not HistoryEntry entry) return;
            if (args.ItemContainer.ContentTemplateRoot is not StackPanel lines) return;

            args.ItemContainer.ContextFlyout = _entryMenu;

            Fill(lines.Children[0], entry.ShownFormula, FormulaFontSize);
            Fill(lines.Children[1], entry.Result, ResultFontSize);

            AutomationProperties.SetName(args.ItemContainer,
                FormulaSpeech.Speak(entry.ShownFormula, App.Settings.DecimalMarkText) + " equals "
                + FormulaSpeech.Speak(entry.Result, App.Settings.DecimalMarkText));
        }

        private static void Fill(UIElement line, IReadOnlyList<MathToken> tokens, double fontSize)
        {
            if (line is not Viewbox { Child: MathPanel panel }) return;

            MathLayoutStyle style = MathLayoutStyle.ForHistoryLine();
            style.FontSizePx = fontSize;
            style.DecimalMark = App.Settings.DecimalMarkText;
            style.GroupDigits = App.Settings.GroupDigits;

            panel.LayoutStyle = style;
            panel.Show(tokens);
        }

        private void EntryList_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is not HistoryEntry entry || _viewModel == null) return;

            _viewModel.InsertFromHistory(entry);
            EntryRecalled?.Invoke(this, EventArgs.Empty);
        }

        private MenuFlyout CreateEntryMenu()
        {
            var delete = new MenuFlyoutItem
            {
                Text = "Delete",
                Icon = new FontIcon { Glyph = "\uE74D" }
            };
            delete.Click += DeleteEntry_Click;

            // --- workaround: busy cursor over a windowed flyout ---
            // a menu WinUI hosts in a popup window of its own shows the busy cursor until the mouse moves
            // (microsoft-ui-xaml #8829, #12516, open; Windows App SDK 2.7.2); kept inside the app window it
            // gets no popup window, and one item always fits
            var menu = new MenuFlyout { ShouldConstrainToRootBounds = true };
            menu.Items.Add(delete);
            return menu;
        }

        private void DeleteEntry_Click(object sender, RoutedEventArgs e)
        {
            if (_entryMenu.Target is not ListViewItem item) return;
            if (EntryList.ItemFromContainer(item) is not HistoryEntry entry) return;

            _viewModel?.History.Remove(entry);
        }

        private void ClearButton_Click(object sender, RoutedEventArgs e)
        {
            _viewModel?.History.Clear();
        }
    }
}
