using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Anubis.Core.Services;
using Anubis.ViewModels;

namespace Anubis.Views;

public partial class SettingsView : UserControl
{
    private MainViewModel? _vm;

    public SettingsView()
    {
        InitializeComponent();
        ApplyLanguage();
        DataContextChanged += (_, _) => OnVmChanged();
        OnVmChanged();
    }

    private void OnVmChanged()
    {
        _vm = DataContext as MainViewModel;
    }

    private void ApplyLanguage()
    {
        TitleText.Text = Loc.T("Settings_Title");
        GeneralHeading.Text = Loc.T("Settings_General");
        AdvancedHeading.Text = Loc.T("Settings_Advanced");
        UpdatesHeading.Text = Loc.T("Settings_Updates");
    }

    private async void OnCheckUpdates(object? sender, RoutedEventArgs e)
    {
        if (_vm != null) await _vm.SettingsVM.CheckForUpdatesAsync(userInitiated: true);
    }

    private async void OnInstallUpdate(object? sender, RoutedEventArgs e)
    {
        if (_vm != null) await _vm.SettingsVM.InstallUpdateAsync();
    }

    private void OnOpenRelease(object? sender, RoutedEventArgs e) => _vm?.SettingsVM.OpenReleasePage();
}
