using Avalonia.Controls;
using Avalonia.Interactivity;
using Anubis.Core.Services;
using Anubis.ViewModels;

namespace Anubis.Views;

public partial class DiagnosticsView : UserControl
{
    private MainViewModel? _vm;

    public DiagnosticsView()
    {
        InitializeComponent();
        ApplyLanguage();
        DataContextChanged += (_, _) => _vm = DataContext as MainViewModel;
        _vm = DataContext as MainViewModel;
    }

    private void ApplyLanguage()
    {
        TitleText.Text = Loc.T("Diag_Title");
        SubText.Text = Loc.T("Diag_Sub");
        RefreshText.Text = Loc.T("Btn_Refresh");
        FooterHint.Text = Loc.T("Diag_Sub");
    }

    private void OnRefresh(object? sender, RoutedEventArgs e) => _vm?.RefreshDiagnostics();
}
