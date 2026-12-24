using System.Windows;
using System.Windows.Controls;

namespace BlatmetroBrowser;

public partial class SettingsView : UserControl
{
    private bool? _compact;

    public SettingsView()
    {
        InitializeComponent();
        Sections.SelectionChanged += (_, _) => ShowSection();
        ToUpdates.Click += (_, _) => Sections.SelectedIndex = 7;
        SizeChanged += (_, _) =>
        {
            Startup.Width = Home.Width = LanguageDisplay.Width = Math.Clamp(ActualWidth * .24, 200, 306);
            var compact = ActualHeight < 605;
            Body.Margin = ActualWidth < 1050 ? new Thickness(14, 12, 14, 4)
                : new Thickness(44, compact ? 9 : 18, 30, 4);
            if (compact == _compact) return;
            _compact = compact;
            var padding = compact ? 6 : 12;
            Resources["CardPadding"] = new Thickness(17, padding, 17, padding);
            Resources["CardSpacing"] = new Thickness(0, 0, 0, compact ? 6 : 8);
            Resources["SectionHeight"] = compact ? 43d : 50d;
            Sidebar.Margin = compact ? new Thickness(0, 12, 0, 10) : new Thickness(0, 20, 0, 30);
            Brand.Margin = new Thickness(17, 1, 0, compact ? 12 : 25);
            HeadingDivider.Margin = compact ? new Thickness(0, 7, 0, 7) : new Thickness(0, 18, 0, 14);
            SectionTitle.Margin = new Thickness(0, 0, 0, compact ? 7 : 16);
            var gap = compact ? 5 : 9;
            ToggleDivider.Margin = new Thickness(-17, gap, -17, gap);
        };
        ShowSection();
    }

    private void ShowSection()
    {
        for (var i = 0; i < Cards.Children.Count; i++)
            Cards.Children[i].Visibility = i == Sections.SelectedIndex ? Visibility.Visible : Visibility.Collapsed;
        Scroller.ScrollToTop();
    }
}
