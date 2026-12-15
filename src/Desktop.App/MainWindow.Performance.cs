using System.Windows;
using Core.Domain;
using Infrastructure;

namespace Desktop.App;

public partial class MainWindow
{
    readonly string _settingsFolder;
    PerformanceMode _performance = new(false);

    void ApplyPerformanceMode()
    {
        PosterLoader.SetBudget(_performance.ArtworkCacheBytes);
        PerformanceNav.Content = _performance.Economy ? "Desempenho · Eco" : "Desempenho";
        ImportBar.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, null);
        ImportBar.Style = (Style)FindResource(_performance.Animate ? "ImportProgressBar" : "EconomyImportProgressBar");
    }

    void OnPerformanceSettings(object sender, RoutedEventArgs e)
    {
        if (_saving) return;
        var dialog = new PerformanceWindow(_performance, PosterLoader.CacheBytes) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        var next = dialog.SelectedMode;
        try
        {
            PerformanceSettings.Save(_settingsFolder, next);
        }
        catch (Exception)
        {
            Status.Text = "Não foi possível salvar a configuração de desempenho.";
            return;
        }

        bool changed = next != _performance;
        if (changed || dialog.ClearCache)
        {
            CancelArtwork();
            PosterLoader.ClearCache();
            SeriesCards.ItemsSource = null;
        }
        _performance = next;
        ApplyPerformanceMode();
        if ((changed || dialog.ClearCache) && Browser.Visibility == Visibility.Visible)
            Refresh();
        Status.Text = _performance.Economy ? "Modo econômico ativado." : "Modo normal ativado.";
    }
}
