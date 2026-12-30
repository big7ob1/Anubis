using Avalonia.Controls;
using Avalonia.Interactivity;
using Anubis.Core.Services;
using Anubis.ViewModels;

namespace Anubis.Views;

public partial class LogsView : UserControl
{
    private MainViewModel? _vm;

    public LogsView()
    {
        InitializeComponent();
        ApplyLanguage();
        DataContextChanged += (_, _) => _vm = DataContext as MainViewModel;
        _vm = DataContext as MainViewModel;
    }

    private void ApplyLanguage()
    {
        TitleText.Text = Loc.T("Logs_Title");
        SubText.Text = Loc.T("Logs_Sub");
        ExportText.Text = Loc.T("Btn_ExportLog");
        EmptyText.Text = Loc.T("Logs_Empty");
    }

    private void OnExport(object? sender, RoutedEventArgs e) => _vm?.ExportLog();
}
