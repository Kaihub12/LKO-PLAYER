using Desktop.App;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

static partial class Program
{
    // Windows real da CI, janela principal e handlers dos mesmos botões usados na galeria.
    static async Task CheckGalleryReturn(MainWindow w)
    {
        var cards = (ListBox)w.FindName("SeriesCards");
        var groups = (ComboBox)w.FindName("Groups");
        var query = (TextBox)w.FindName("Query");
        var page = (TextBlock)w.FindName("SeriesPageLabel");
        var catalogs = (ComboBox)w.FindName("Catalogs");
        w.Width = 910;
        w.Height = 640;
        Click(w, "MoviesNav");
        groups.SelectedItem = "Filmes";
        query.Text = "Filme";
        await Wait(() => page.Text == "Página 1" && ((Button)w.FindName("SeriesNext")).IsEnabled && cards.Items.Count > 0);
        Click(w, "SeriesNext");
        await Wait(() => page.Text == "Página 2" && cards.Items.Count > 2);
        var scroll = Find<ScrollViewer>(cards) ?? throw new Exception("Galeria sem área de rolagem.");
        var row = (VodCard[])cards.Items[cards.Items.Count / 2];
        string key = row[0].Movie!.Key;
        cards.ScrollIntoView(row);
        cards.UpdateLayout();
        Button? Locate(DependencyObject parent)
        {
            if (parent is Button { Name: "GalleryInfoAction", DataContext: VodCard c } b && c.Movie?.Key == key) return b;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
                if (Locate(VisualTreeHelper.GetChild(parent, i)) is { } hit) return hit;
            return null;
        }
        await Wait(() => Locate(cards)?.IsVisible == true && scroll.VerticalOffset > 0);
        var origin = Locate(cards)!;
        origin.BringIntoView();
        origin.Focus();
        await Wait(() => scroll.VerticalOffset > 0);
        double offset = scroll.VerticalOffset;
        origin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Wait(() => ((Button)w.FindName("DetailBack")).IsVisible);
        Click(w, "DetailBack");
        await Wait(() => FocusManager.GetFocusedElement(w) is Button { Name: "GalleryInfoAction", DataContext: VodCard c }
            && c.Movie?.Key == key && cards.IsVisible);
        if (page.Text != "Página 2" || query.Text != "Filme" || groups.SelectedItem as string != "Filmes" ||
            Math.Abs(scroll.VerticalOffset - offset) > 2)
            throw new InvalidOperationException("Voltar não preservou página, consulta, categoria ou ponto da galeria.");

        Locate(cards)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Wait(() => ((Button)w.FindName("DetailBack")).IsVisible);
        catalogs.SelectedIndex = 1;
        await Wait(() => ((FrameworkElement)w.FindName("FirstSteps")).IsVisible && groups.Items.Count == 1);
        if (cards.IsVisible || query.Text.Length != 0 || ((Button)w.FindName("DetailBack")).IsVisible)
            throw new InvalidOperationException("A nova lista herdou a navegação da anterior.");
        catalogs.SelectedIndex = 0;
        await Wait(() => ((ItemsControl)w.FindName("HomeShelves")).Items.Count > 0 && groups.IsEnabled);
        Console.WriteLine("Voltar de detalhes restaura filme, foco, consulta, categoria, página e rolagem sem cruzar listas.");
    }
}
