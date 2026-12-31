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
    // the history list:
    // the history entries of one calculator, newest first, each with its formula over its result
    //
    // - click on a history entry: types its result in at the caret
    // - right click on a history entry: offers "Delete" for that one
    // - clear-button: deletes every history entry
    public sealed partial class HistoryPanel : UserControl
    {
        // --- entry lines ---
        // in px
        private const double FormulaFontSize = 14;
        private const double ResultFontSize = 22;

        private CalculatorViewModel? _viewModel;

        // the right click menu, one for all history entries; it reads its history entry from the item it opens on
        private readonly MenuFlyout _entryMenu;

        // the result of a history entry was typed in; HistoryHost closes the history sheet then
        public event EventHandler? EntryRecalled;


        // === constructor ===

        public HistoryPanel()
        {
            this.InitializeComponent();

            _entryMenu = CreateEntryMenu();
        }


        // === binding ===

        // the calculator whose history shows; set once by HistoryHost
        // (never unsubscribed, since the page, the panel and the view model live as long as each other)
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

        // shows the empty text while there are no history entries, else the clear-button
        private void ShowEmptyState()
        {
            bool empty = _viewModel == null || _viewModel.History.Entries.Count == 0;

            EmptyText.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            ClearButton.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        }

        // draws every history entry again, for a changed decimal mark or digit grouping
        public void Redraw()
        {
            EntryList.ItemsSource = null;
            EntryList.ItemsSource = _viewModel?.History.Entries;
        }


        // === entries ===

        // history list: a history entry comes on screen
        // fills its two lines, which no binding can reach, and names it for Narrator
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

        // draws tokens into one line of a history entry, in the number format of the settings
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

        // history entry: a click types its result in at the caret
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
            // problem: a menu in a popup window of its own shows the busy cursor until the mouse moves
            // https://github.com/microsoft/microsoft-ui-xaml/issues/8829
            // https://github.com/microsoft/microsoft-ui-xaml/issues/12516
            // fix: the menu stays inside the app window, so it gets no popup window; its one item always fits
            // (Windows App SDK 2.7.2)
            var menu = new MenuFlyout { ShouldConstrainToRootBounds = true };
            menu.Items.Add(delete);
            return menu;
        }

        // "Delete" in the right click menu: deletes the history entry the menu opened on
        private void DeleteEntry_Click(object sender, RoutedEventArgs e)
        {
            if (_entryMenu.Target is not ListViewItem item) return;
            if (EntryList.ItemFromContainer(item) is not HistoryEntry entry) return;

            _viewModel?.History.Remove(entry);
        }

        // clear-button: deletes every history entry
        private void ClearButton_Click(object sender, RoutedEventArgs e)
        {
            _viewModel?.History.Clear();
        }
    }
}
