using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Anubis.Core.Services;
using Anubis.Services;
using Anubis.ViewModels;
using Anubis.Views;

namespace Anubis;

public partial class App : Application
{
    public static string[] StartupArgs = Array.Empty<string>();
    public static string? DemoMode;
    public static bool TrayReady;
    public static bool ReallyExit;
    public static MainViewModel? Vm;
    public static MainWindow? MainWin;
    private TrayIcon? _tray;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var args = StartupArgs;
            var screenshot = GetArg(args, "--screenshot");
            var page = GetArg(args, "--page");
            var lang = GetArg(args, "--lang");
            DemoMode = GetArg(args, "--demo");
            bool minimized = args.Contains("--minimized") || screenshot != null;

            var store = new SettingsStore();
            if (lang is "en" or "ar") store.Settings.Language = lang;
            Loc.SetLanguage(store.Settings.Language);

            var tools = ToolResolver.Resolve(out _);
            var runner = new ProcessRunner();
            var manager = new ConnectionManager(tools ?? ToolResolver.Empty, runner, store.Settings);
            var updateService = new UpdateService();
            Vm = new MainViewModel(manager, store, updateService);
            MainWin = new MainWindow { DataContext = Vm };
            desktop.MainWindow = MainWin;

            Vm.SettingsVM.UpdateReadyToApply += () =>
            {
                Task.Run(async () => { await Task.Delay(700); Dispatcher.UIThread.Post(ExitApp); });
            };
            _ = Vm.StartAsync();
            try { SetupTray(); } catch (Exception ex) { try { Console.Error.WriteLine("tray: " + ex.Message); } catch { } }

            if (!string.IsNullOrEmpty(page)) Vm.Navigate(page!);

            desktop.Exit += (_, _) =>
            {
                try { Vm?.Manager.DisposeAsync().AsTask().Wait(4000); } catch { }
            };

            if (screenshot != null)
            {
                MainWin.Opened += async (_, _) =>
                {
                    await Task.Delay(2800);
                    try
                    {
                        var w = (int)Math.Ceiling(MainWin.Bounds.Width);
                        var h = (int)Math.Ceiling(MainWin.Bounds.Height);
                        using var rtb = new RenderTargetBitmap(new PixelSize(w, h), new Vector(96, 96));
                        rtb.Render(MainWin);
                        rtb.Save(screenshot);
                    }
                    catch (Exception ex) { Console.Error.WriteLine(ex); }
                    await Task.Delay(250);
                    ExitApp();
                };
            }
            else if (minimized)
            {
                MainWin.Opened += (_, _) => { try { MainWin.Hide(); } catch { } };
            }
        }
        base.OnFrameworkInitializationCompleted();
    }

    private static string? GetArg(string[] args, string name)
    {
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == name && i + 1 < args.Length) return args[i + 1];
            if (args[i].StartsWith(name + "=", StringComparison.Ordinal)) return args[i][(name.Length + 1)..];
        }
        return null;
    }

    private void SetupTray()
    {
        if (Design.IsDesignMode) return;
        using var iconStream = AssetLoader.Open(new Uri("avares://Anubis/Assets/anubis.ico"));
        var tray = new TrayIcon
        {
            Icon = new WindowIcon(iconStream),
            ToolTipText = "Anubis",
            IsVisible = true
        };

        var openItem = new NativeMenuItem("Anubis");
        openItem.Click += (_, _) => ShowMain();
        var toggleItem = new NativeMenuItem("Connect / Disconnect");
        toggleItem.Click += (_, _) => { if (Vm != null) _ = Vm.PrimaryActionAsync(); };
        var exitItem = new NativeMenuItem("Exit");
        exitItem.Click += (_, _) => ExitApp();
        var menu = new NativeMenu();
        menu.Items.Add(openItem);
        menu.Items.Add(toggleItem);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(exitItem);
        tray.Menu = menu;
        tray.Clicked += (_, _) => ShowMain();

        var icons = new TrayIcons { tray };
        TrayIcon.SetIcons(this, icons);
        _tray = tray;
        TrayReady = true;
    }

    public static void ShowMain()
    {
        var win = MainWin ?? (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow as MainWindow;
        if (win == null) return;
        if (!win.IsVisible) win.Show();
        if (win.WindowState == WindowState.Minimized) win.WindowState = WindowState.Normal;
        win.Activate();
    }

    public static void ExitApp()
    {
        ReallyExit = true;
        try
        {
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d)
            {
                try { d.MainWindow?.Close(); } catch { }
                d.Shutdown(0);
            }
        }
        catch { }
    }
}
