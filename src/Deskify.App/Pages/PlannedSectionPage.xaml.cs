using Deskify.Modules;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Deskify.Pages;

public sealed partial class PlannedSectionPage : Page
{
    public PlannedSectionPage() => InitializeComponent();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        if (e.Parameter is not ModulePage page) return;
        Header.Bind(page);
        Icon.Glyph = page.Section.Glyph;
        StageText.Text = $"Not built yet · coming in development stage {page.PlannedStage}";
        FeatureList.ItemsSource = page.Features ?? [];
    }
}
