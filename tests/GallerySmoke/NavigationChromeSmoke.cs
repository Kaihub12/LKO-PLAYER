using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using Desktop.App;

static partial class Program
{
    static async Task CheckNavigationChrome(MainWindow w)
    {
        var menu = (ToggleButton)w.FindName("MenuToggle");
        var drawer = (Expander)w.FindName("MoreMenu");
        var filters = (ToggleButton)w.FindName("FilterToggle");
        var options = (FrameworkElement)w.FindName("CatalogOptions");
        var favorites = (Button)w.FindName("FavoritesNav");
        var primary = new[] {"HomeNav", "LiveNav", "MoviesNav", "SeriesNav"}
            .Select(name => (Button)w.FindName(name)).ToArray();
        static void Toggle(ToggleButton b) =>
            ((IToggleProvider)new ToggleButtonAutomationPeer(b).GetPattern(PatternInterface.Toggle)!).Toggle();

        foreach (var width in new[] {680, 1366})
        {
            w.Width = width; w.Height = width == 680 ? 480 : 768;
            w.UpdateLayout();
            var bounds = w.Content as FrameworkElement ?? throw new Exception("Janela sem área útil.");
            bool Inside(FrameworkElement item)
            {
                var p = item.TranslatePoint(new Point(0,0),bounds);
                return item.IsVisible && item.ActualWidth > 0 && p.X >= -1 && p.X+item.ActualWidth <= bounds.ActualWidth+1;
            }
            if (primary.Any(b => !Inside(b) || !b.Focusable || !b.IsTabStop) || !Inside(menu))
                throw new Exception("Um destino principal saiu da janela ou não aceita foco.");
            if (drawer.IsExpanded || favorites.IsVisible || AutomationProperties.GetName(menu) != "Mais e configurações")
                throw new Exception("A navegação secundária abriu sem ação ou perdeu o nome acessível.");
            Toggle(menu);
            await Wait(() => drawer.IsExpanded && favorites.IsVisible);
            var scroll = Find<ScrollViewer>(drawer) ?? throw new Exception("Menu secundário sem rolagem.");
            var settings = (Button)w.FindName("PerformanceNav");
            settings.BringIntoView();
            await Wait(() => {
                var p = settings.TranslatePoint(new Point(0,0),scroll);
                return p.Y >= -1 && p.Y+settings.ActualHeight <= scroll.ActualHeight+1;
            });
            if (w.IsActive && (!settings.Focus() || Keyboard.FocusedElement != settings))
                throw new Exception("O menu de opções não permite foco na ação de configurações.");
            favorites.BringIntoView();
            w.UpdateLayout();
            Click(w,"FavoritesNav");
            await Wait(() => !drawer.IsExpanded && menu.IsChecked == false
                && ((TextBlock)w.FindName("PageTitle")).Text.Contains("Favorit",StringComparison.OrdinalIgnoreCase));
            Click(w,"SeriesNav");
            var gallery = (ListBox)w.FindName("SeriesCards");
            await Wait(() => gallery.IsVisible && gallery.Items.Count > 0 && FindPoster(gallery) is not null);
            if (options.IsVisible) throw new Exception("Filtros secundários abertos sem solicitação.");
            Toggle(filters);
            await Wait(() => options.IsVisible && ((Button)w.FindName("LoadArtwork")).IsVisible);
            Toggle(filters);
            await Wait(() => !options.IsVisible);
            DependencyObject? ancestor = FindPoster(gallery);
            while (ancestor is not null && ancestor is not Button) ancestor = VisualTreeHelper.GetParent(ancestor);
            if (ancestor is not Button { Name:"GalleryOpenAction" } open || !open.IsTabStop)
                throw new Exception("A capa não oferece entrada por teclado para a ficha.");
            open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var play = (Button)w.FindName("DetailPlayEpisode");
            var episodes = (ListBox)w.FindName("DetailEpisodes");
            await Wait(() => play.IsVisible && play.IsEnabled && episodes.SelectedItem is not null);
            if (((Button)w.FindName("DetailWatch")).IsVisible || !((FrameworkElement)w.FindName("SeasonLabel")).IsVisible ||
                !play.Focusable || !play.IsTabStop || !string.Equals((string?)play.Content, (string?)((Button)w.FindName("DetailWatch")).Content))
                throw new Exception("Série sem seletor de temporada ou ação única de reprodução do episódio.");
            Click(w,"DetailBack");
            await Wait(() => gallery.IsVisible);
            Click(w,"HomeNav");
            await Wait(() => ((ItemsControl)w.FindName("HomeShelves")).Items.Count > 0);
        }
        Console.WriteLine("Navegação WPF: quatro destinos, menu de teclado, filtros, ficha e episódio acessíveis em 680 e 1366 px lógicos.");
    }
}
