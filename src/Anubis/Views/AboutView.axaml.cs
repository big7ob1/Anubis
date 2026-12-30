using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Anubis.Core.Services;
using Anubis.Services;

namespace Anubis.Views;

public partial class AboutView : UserControl
{
    public AboutView()
    {
        InitializeComponent();
        AppTitle.Text = Loc.T("App_Title");
        AppSubtitle.Text = Loc.T("App_Subtitle");
        DescText.Text = Loc.T("About_Desc");
        VersionLabel.Text = Loc.T("About_Version");
        LicenseLabel.Text = Loc.T("About_License");
        ComponentsLabel.Text = Loc.T("About_Components");
        LinksLabel.Text = Loc.T("About_Links");
        RepoText.Text = Loc.T("About_Repo");
        FooterText.Text = Loc.T("About_Footer");
    }

    private void OnOpenRepo(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (OperatingSystem.IsWindows())
                Process.Start(new ProcessStartInfo(AppInfo.RepoUrl) { UseShellExecute = true });
        }
        catch { }
    }
}
