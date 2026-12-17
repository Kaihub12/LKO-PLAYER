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
        PosterLoader.Configure(_settingsFolder, _performance);
        Motion.Enabled = _performance.Animate;
        ArtworkSetup.Visibility = !_performance.AutomaticArtwork || !_performance.AllowHttpArtwork ? Visibility.Visible : Visibility.Collapsed;
        ArtworkSetupText.Text = !_performance.AutomaticArtwork ? "Capas automáticas desativadas. Configure para carregar as imagens fornecidas pela lista." :
            "Capas HTTPS ativadas. Se seu provedor usa HTTP, habilite essa opção somente se confiar na fonte.";
        PerformanceNav.Content = _performance.Economy ? "Desempenho · Eco" : "Desempenho";
        ImportBar.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, null);
        ImportBar.Style = (Style)FindResource(_performance.Animate ? "ImportProgressBar" : "EconomyImportProgressBar");
    }

    void OfferArtworkAfterImport(string source)
    {
        bool httpSource = Uri.TryCreate(source,UriKind.Absolute,out var uri) && uri.Scheme == Uri.UriSchemeHttp;
        if (_performance.AutomaticArtwork && (!httpSource || _performance.AllowHttpArtwork)) return;
        var prompt = httpSource
            ? "Carregar automaticamente capas e logos das listas, incluindo imagens HTTP sem criptografia? Use somente fontes confiáveis. Você pode desativar em Desempenho."
            : "Carregar automaticamente capas e logos HTTPS fornecidos pelas listas? Você pode desativar em Desempenho.";
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LKO_TMDB_READ_TOKEN")))
            prompt += "\n\nCom seu token TMDB configurado, filmes sem capa poderão consultar o TMDB pelo ID fornecido.";
        if (MessageBox.Show(this,prompt,"Capas e logos",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var next = _performance with { AutomaticArtwork=true, AllowHttpArtwork=_performance.AllowHttpArtwork || httpSource };
        try { PerformanceSettings.Save(_settingsFolder,next); }
        catch (Exception) { return; }
        _performance=next;
        PosterLoader.ClearFailures();
        XtreamApiSource.ClearMovieInfoFailures();
        ApplyPerformanceMode();
    }

    void OnPerformanceSettings(object sender, RoutedEventArgs e)
    {
        if (_saving) return;
        var dialog = new PerformanceWindow(_performance, PosterLoader.CacheBytes, PosterLoader.DiskBytes, _publishedReleaseStatus, _releaseCheckFailed) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        if (dialog.RollbackRequested is { } previous) { UpdateFromGithub(rollback: previous); return; }
        if(dialog.UpdateRequested) { UpdateFromGithub(); return; }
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

        bool changed = next.Economy != _performance.Economy || next.AutomaticArtwork != _performance.AutomaticArtwork || next.AllowHttpArtwork != _performance.AllowHttpArtwork;
        bool playbackChanged = next.Playback != _performance.Playback;
        bool cleared = true;
        if (changed || dialog.ClearCache)
        {
            CancelArtwork();
            cleared = PosterLoader.ClearCache(dialog.ClearCache);
            ClearPosterGallery();
        }
        _performance = next;
        ApplyPerformanceMode();
        if (changed || dialog.ClearCache)
        {
            if (DetailsPage.Visibility == Visibility.Visible) OnDetailBack(sender,e);
            else if (Home.Visibility == Visibility.Visible) ShowHome();
            else if (Browser.Visibility == Visibility.Visible) Refresh();
        }
        Status.Text = !cleared ? "Preferência salva, mas não foi possível limpar todo o cache." :
            playbackChanged ? "Configurações salvas. Buffer e decoder valem na próxima reprodução." :
            _performance.Economy ? "Modo econômico ativado." : "Modo normal ativado.";
    }
}
