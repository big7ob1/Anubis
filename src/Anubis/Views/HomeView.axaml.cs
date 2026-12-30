using Avalonia.Controls;
using Avalonia.Interactivity;
using Anubis.Core.Services;
using Anubis.ViewModels;

namespace Anubis.Views;

public partial class HomeView : UserControl
{
    private MainViewModel? _vm;

    public HomeView()
    {
        InitializeComponent();
        ApplyLanguage();
        DataContextChanged += (_, _) => _vm = DataContext as MainViewModel;
        _vm = DataContext as MainViewModel;
    }

    private void ApplyLanguage()
    {
        DeviceHeader.Text = Loc.T("Card_Device");
        VpnTagText.Text = Loc.T("Tag_VpnOn");
        WirelessTagText.Text = Loc.T("Tag_Wireless");
        PickHint.Text = Loc.T("Err_SelectDevice");
        InfoTitleText.Text = Loc.T("Info_Title");
        InfoDeviceLabel.Text = Loc.T("Info_Device");
        InfoDataLabel.Text = Loc.T("Info_Data");
        InfoPortLabel.Text = Loc.T("Info_Port");
        EventsTitleText.Text = Loc.T("Events_Title");
        NoEventsText.Text = Loc.T("Event_NoEvents");
        TimerLabel.Text = Loc.T("Timer_Label");
        Step1Text.Text = Loc.T("Step1");
        Step2Text.Text = Loc.T("Step2");
        Step3Text.Text = Loc.T("Step3");
        SpeedDownLabel.Text = Loc.T("Speed_Download");
        SpeedUpLabel.Text = Loc.T("Speed_Upload");
        ChartTitleText.Text = Loc.T("Chart_Title");
        LegendDownText.Text = Loc.T("Chart_Download");
        LegendUpText.Text = Loc.T("Chart_Upload");
        ChartEmptyText.Text = Loc.T("Chart_Empty");
        NowLabel.Text = Loc.T("Chart_Now");
        ChecksTitleText.Text = Loc.T("Checks_Title");
        WirelessBtnText.Text = Loc.T("Btn_Wireless");
    }

    private async void OnWirelessClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_vm == null) return;
        var owner = TopLevel.GetTopLevel(this) as Window;
        var dialog = new WirelessWindow { DataContext = _vm };
        if (owner != null) await dialog.ShowDialog(owner);
        else dialog.Show();
    }

    private void OnPickDevice(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { CommandParameter: string serial } && _vm != null)
            _ = _vm.SelectDeviceAsync(serial);
    }
}
