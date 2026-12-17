using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Infrastructure;

namespace Desktop.App;

public partial class MainWindow
{
    // Um único retorno, apenas em memória e vinculado à sessão da fonte. A busca é
    // refeita normalmente: favoritos removidos ou séries que terminaram de carregar
    // não devem reaparecer só porque estavam na página antiga.
    sealed record DetailOrigin(ChannelStore Store, string Action, string? MovieKey,
        string? Series, string Group, double Offset, double ShelfOffset);
    DetailOrigin? _detailOrigin;

    DetailOrigin? CaptureDetailOrigin(Button? action, VodCard card)
    {
        if (!Browser.IsVisible || action is null || _timer.IsEnabled) return null;
        bool shelf = action.Name == "PendingSeriesAction";
        if (!shelf && action.Name is not ("GalleryInfoAction" or "GalleryOpenAction")) return null;
        return new(_store, action.Name, card.Movie?.Key, card.Series?.Title, card.Group,
            FindScroll(shelf ? List : SeriesCards)?.VerticalOffset ?? 0,
            shelf ? FindScroll(PendingSection)?.HorizontalOffset ?? 0 : 0);
    }

    void RestoreDetailOrigin(DetailOrigin origin, int seq)
    {
        if (!IsLoaded || IsWatching || !Browser.IsVisible || _seq != seq ||
            !ReferenceEquals(_store, origin.Store)) return;
        bool shelf = origin.Action == "PendingSeriesAction";
        var list = shelf ? List : SeriesCards;
        if (!list.IsVisible) return;
        if (!shelf) RebuildPosterRows();
        list.UpdateLayout();
        var scroll = FindScroll(list);
        scroll?.ScrollToVerticalOffset(origin.Offset);
        if (shelf) FindScroll(PendingSection)?.ScrollToHorizontalOffset(origin.ShelfOffset);
        Browser.UpdateLayout();

        bool Matches(VodCard c) => origin.MovieKey is not null
            ? c.Movie?.Key == origin.MovieKey
            : origin.Series is not null && c.Series?.Title == origin.Series && c.Group == origin.Group;
        DependencyObject root = shelf ? PendingMatches : SeriesCards;
        Button? ActionForOrigin(DependencyObject parent)
        {
            if (parent is Button b && b.Name == origin.Action && b.DataContext is VodCard c && Matches(c)) return b;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
                if (ActionForOrigin(VisualTreeHelper.GetChild(parent, i)) is { } hit) return hit;
            return null;
        }
        var target = ActionForOrigin(root);
        if (target is null && !shelf)
        {
            // Ao redimensionar a janela, o item pode estar em outra linha virtual.
            var row = SeriesCards.Items.OfType<VodCard[]>().FirstOrDefault(items => items.Any(Matches));
            if (row is not null)
            {
                SeriesCards.ScrollIntoView(row);
                SeriesCards.UpdateLayout();
                target = ActionForOrigin(root);
            }
        }
        // Se a janela não estiver ativa, restaurar apenas o foco lógico.
        // Se o item saiu do filtro, não focar um título homônimo.
        UIElement next = target?.IsVisible == true ? target : Query;
        System.Windows.Input.FocusManager.SetFocusedElement(this, next);
        if (IsActive) next.Focus();
    }
}
