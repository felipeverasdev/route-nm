using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using RouteNm.App.ViewModels;
using RouteNm.Core.Models;

namespace RouteNm.App.Controls;

public partial class AirportPickerControl : UserControl
{
    public static readonly DependencyProperty LabelTextProperty =
        DependencyProperty.Register(nameof(LabelText), typeof(string), typeof(AirportPickerControl), new PropertyMetadata("Airport"));

    public static readonly DependencyProperty AutomationNameProperty =
        DependencyProperty.Register(nameof(AutomationName), typeof(string), typeof(AirportPickerControl), new PropertyMetadata("Airport"));

    public static readonly DependencyProperty HelpTextProperty =
        DependencyProperty.Register(nameof(HelpText), typeof(string), typeof(AirportPickerControl), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty SuggestionsAutomationNameProperty =
        DependencyProperty.Register(nameof(SuggestionsAutomationName), typeof(string), typeof(AirportPickerControl), new PropertyMetadata("Airport suggestions"));

    public static readonly DependencyProperty SpellIcaoAloudProperty =
        DependencyProperty.Register(nameof(SpellIcaoAloud), typeof(bool), typeof(AirportPickerControl), new PropertyMetadata(true));

    public AirportPickerControl()
    {
        InitializeComponent();
    }

    public event EventHandler<Airport>? AirportCommitted;
    public event EventHandler? CalculateRequested;

    public string LabelText
    {
        get => (string)GetValue(LabelTextProperty);
        set => SetValue(LabelTextProperty, value);
    }

    public string AutomationName
    {
        get => (string)GetValue(AutomationNameProperty);
        set => SetValue(AutomationNameProperty, value);
    }

    public string HelpText
    {
        get => (string)GetValue(HelpTextProperty);
        set => SetValue(HelpTextProperty, value);
    }

    public string SuggestionsAutomationName
    {
        get => (string)GetValue(SuggestionsAutomationNameProperty);
        set => SetValue(SuggestionsAutomationNameProperty, value);
    }

    public bool SpellIcaoAloud
    {
        get => (bool)GetValue(SpellIcaoAloudProperty);
        set => SetValue(SpellIcaoAloudProperty, value);
    }

    public void FocusInput()
    {
        SearchTextBox.Focus();
        Keyboard.Focus(SearchTextBox);
    }

    private AirportPickerViewModel? PickerVm => DataContext as AirportPickerViewModel;

    private void SearchTextBox_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var vm = PickerVm;
        if (vm is null)
        {
            return;
        }

        if (e.Key == Key.Down && vm.IsSuggestionsOpen && SuggestionsList.Items.Count > 0)
        {
            e.Handled = true;
            SuggestionsList.SelectedIndex = 0;
            SuggestionsList.UpdateLayout();
            if (SuggestionsList.ItemContainerGenerator.ContainerFromIndex(0) is ListBoxItem item)
            {
                item.Focus();
            }
            else
            {
                SuggestionsList.Focus();
            }
        }
        else if (e.Key == Key.Escape && vm.IsSuggestionsOpen)
        {
            e.Handled = true;
            vm.CloseSuggestions();
        }
        else if (e.Key == Key.Enter)
        {
            if (vm.IsSuggestionsOpen && !vm.HasSelectedAirport && vm.TryResolveCurrentText())
            {
                e.Handled = true;
                if (vm.SelectedAirport is not null)
                {
                    AirportCommitted?.Invoke(this, vm.SelectedAirport);
                }
            }
            else if (vm.HasSelectedAirport || vm.TryResolveCurrentText())
            {
                e.Handled = true;
                CalculateRequested?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private void SuggestionsList_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var vm = PickerVm;
        if (vm is null)
        {
            return;
        }

        if (e.Key is Key.Enter or Key.Space)
        {
            if (SuggestionsList.SelectedItem is Airport selected)
            {
                e.Handled = true;
                CommitSelection(vm, selected);
            }
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            vm.CloseSuggestions();
            FocusInput();
        }
        else if (e.Key == Key.Up && SuggestionsList.SelectedIndex <= 0)
        {
            e.Handled = true;
            FocusInput();
        }
    }

    private void SuggestionsList_OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (PickerVm is { } vm && SuggestionsList.SelectedItem is Airport selected)
        {
            CommitSelection(vm, selected);
        }
    }

    private void CommitSelection(AirportPickerViewModel vm, Airport selected)
    {
        vm.SelectAirport(selected);
        FocusInput();
        SearchTextBox.CaretIndex = SearchTextBox.Text.Length;
        AirportCommitted?.Invoke(this, selected);
    }

    private void Control_OnLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (PickerVm is null)
        {
            return;
        }

        Dispatcher.BeginInvoke(() =>
        {
            if (!IsKeyboardFocusWithin)
            {
                PickerVm.CloseSuggestions();
            }
        });
    }
}
