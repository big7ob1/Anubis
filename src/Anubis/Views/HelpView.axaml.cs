using Avalonia.Controls;
using Anubis.Core.Services;

namespace Anubis.Views;

public partial class HelpView : UserControl
{
    public HelpView()
    {
        InitializeComponent();
        TitleText.Text = Loc.T("Help_Title");
        IntroText.Text = Loc.T("Help_Intro");
        Step1Title.Text = Loc.T("Help_Step1_T");
        Step1Desc.Text = Loc.T("Help_Step1_D");
        Step2Title.Text = Loc.T("Help_Step2_T");
        Step2Desc.Text = Loc.T("Help_Step2_D");
        Step3Title.Text = Loc.T("Help_Step3_T");
        Step3Desc.Text = Loc.T("Help_Step3_D");
        NotesTitle.Text = Loc.T("Help_Notes_T");
        NotesDesc.Text = Loc.T("Help_Notes_D");
    }
}
