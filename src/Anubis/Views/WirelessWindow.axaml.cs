using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Anubis.Core.Services;
using Anubis.ViewModels;

namespace Anubis.Views;

public partial class WirelessWindow : Window
{
    public WirelessWindow()
    {
        InitializeComponent();
        TitleText.Text = Loc.T("Wireless_Title");
        SubText.Text = Loc.T("Wireless_Sub");
        PairLabel.Text = Loc.T("Wireless_PairIp") + " + " + Loc.T("Wireless_PairCode");
        PairBtnText.Text = Loc.T("Btn_Pair");
        ConnectLabel.Text = Loc.T("Wireless_ConnectIp");
        ConnectBtnText.Text = Loc.T("Btn_Connect");
        HintText.Text = Loc.T("Wireless_Hint");
        CloseBtnText.Text = Loc.T("Btn_Close");
    }

    private void SetStatus(string text, bool ok)
    {
        StatusText.Text = text;
        StatusText.Foreground = new SolidColorBrush(Color.Parse(ok ? "#9DF0CF" : "#FFB4B4"));
    }

    private async void OnPair(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        var addr = PairAddrBox.Text?.Trim() ?? "";
        var code = PairCodeBox.Text?.Trim() ?? "";
        if (addr.Length == 0 || code.Length == 0) { SetStatus(Loc.F("Wireless_Failed", "enter address and code"), false); return; }
        PairBtn.IsEnabled = false;
        try
        {
            var (ok, msg) = await vm.Manager.PairWirelessAsync(addr, code);
            SetStatus(ok ? Loc.T("Wireless_Paired") : Loc.F("Wireless_Failed", msg), ok);
            if (ok && string.IsNullOrWhiteSpace(ConnectAddrBox.Text))
            {
                // Suggest the same IP with the common connect port placeholder removed; user fills the real port.
                var ip = addr.Split(':')[0];
                ConnectAddrBox.Text = ip + ":5555";
            }
        }
        finally { PairBtn.IsEnabled = true; }
    }

    private async void OnConnect(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        var addr = ConnectAddrBox.Text?.Trim() ?? "";
        if (addr.Length == 0) { SetStatus(Loc.F("Wireless_Failed", "enter address"), false); return; }
        ConnectBtn.IsEnabled = false;
        try
        {
            var (ok, msg) = await vm.Manager.ConnectWirelessAsync(addr);
            SetStatus(ok ? Loc.T("Wireless_Connected") : Loc.F("Wireless_Failed", msg), ok);
            if (ok)
            {
                await Task.Delay(900);
                Close();
            }
        }
        finally { ConnectBtn.IsEnabled = true; }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
