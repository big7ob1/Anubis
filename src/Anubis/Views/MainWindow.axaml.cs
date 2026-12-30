using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Anubis.Core.Services;
using Anubis.ViewModels;

namespace Anubis.Views;

public partial class MainWindow : Window
{
    private MainViewModel? _vm;

    public MainWindow()
    {
        InitializeComponent();
        Closing += OnWindowClosing;
        Closed += OnWindowClosed;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm != null)
        {
            _vm.PageChanged -= ShowPage;
            _vm.LanguageChanged -= OnLanguageChanged;
            _vm.PropertyChanged -= OnVmPropertyChanged;
        }
        _vm = DataContext as MainViewModel;
        if (_vm != null)
        {
            _vm.PageChanged += ShowPage;
            _vm.LanguageChanged += OnLanguageChanged;
            _vm.PropertyChanged += OnVmPropertyChanged;
            UpdateChrome();
            ShowPage(_vm.CurrentPage);
        }
    }

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(MainViewModel.PrimaryIsDanger))
            UpdateChrome();
    }

    private void OnLanguageChanged()
    {
        UpdateChrome();
        if (_vm != null) ShowPage(_vm.CurrentPage);
    }

    private void UpdateChrome()
    {
        if (_vm == null) return;
        var rtl = Loc.IsRtl;
        RootGrid.FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        TopBar.FlowDirection = RootGrid.FlowDirection;
        Title = Loc.T("App_Title") + " · Anubis";

        PrimaryBtn.Classes.Set("danger", _vm.PrimaryIsDanger);
        PrimaryBtn.Classes.Set("gold", _vm.PrimaryIsConnect);
        PrimaryIcon.Stroke = new SolidColorBrush(Color.Parse(_vm.PrimaryIsDanger ? "#FFD6D6" : "#1B1305"));
        PrimaryText.Foreground = new SolidColorBrush(Color.Parse(_vm.PrimaryIsDanger ? "#FFE9E9" : "#1B1305"));
    }

    private void ShowPage(string page)
    {
        if (_vm == null) return;
        UserControl view = page switch
        {
            "diagnostics" => new DiagnosticsView(),
            "logs" => new LogsView(),
            "settings" => new SettingsView(),
            "help" => new HelpView(),
            "about" => new AboutView(),
            _ => new HomeView()
        };
        view.DataContext = _vm;
        PageHost.Content = view;
    }

    // ---------------------------------------------------------------- window events

    private void OnTopBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            return;
        }
        if (WindowState == WindowState.Maximized)
        {
            // Let the system handle moving a maximized window only if truly dragged.
            return;
        }
        BeginMoveDrag(e);
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (App.ReallyExit) return;
        if (_vm != null && _vm.Settings.MinimizeToTray && App.TrayReady)
        {
            e.Cancel = true;
            Hide();
        }
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        if (!App.ReallyExit)
        {
            App.ReallyExit = true;
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d)
                d.Shutdown(0);
        }
    }

    private void OnMinClick(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaxClick(object? sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
    private void OnGearClick(object? sender, RoutedEventArgs e) => _vm?.Navigate("settings");

    private void OnPrimaryClick(object? sender, RoutedEventArgs e)
    {
        if (_vm != null) _ = _vm.PrimaryActionAsync();
    }

    private void OnNavDiagnostics(object? sender, RoutedEventArgs e) => _vm?.Navigate("diagnostics");
    private void OnNavLogs(object? sender, RoutedEventArgs e) => _vm?.Navigate("logs");
    private void OnNavSettings(object? sender, RoutedEventArgs e) => _vm?.Navigate("settings");
    private void OnNavHelp(object? sender, RoutedEventArgs e) => _vm?.Navigate("help");
    private void OnNavAbout(object? sender, RoutedEventArgs e) => _vm?.Navigate("about");
}
