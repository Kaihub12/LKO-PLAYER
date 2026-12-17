using System.Windows;
using System.Windows.Controls;
using Core.Domain;
using Infrastructure;

namespace Desktop.App;

public partial class MainWindow
{
    VodCard? _detailCard;
    ChannelStore? _detailStore;
    ChannelRow? _detailRow;
    CancellationTokenSource? _detailArtwork, _detailInfoCancellation, _detailMetadataCancellation;
    int _detailSeq, _episodeSeq, _detailOffset;
    bool _detailFromHome, _detailMore, _detailBusy, _updatingDetailSeasons;

    bool DetailCurrent(int seq) => seq == _detailSeq && IsLoaded &&
        DetailsPage.Visibility == Visibility.Visible && ReferenceEquals(_detailStore,_store);

    void CloseDetailsPage()
    {
        if (DetailsPage is null || DetailsPage.Visibility != Visibility.Visible) return;
        ++_detailSeq; ++_episodeSeq;
        _detailArtwork?.Cancel(); _detailArtwork = null;
        _detailInfoCancellation?.Cancel(); _detailInfoCancellation = null;
        _detailMetadataCancellation?.Cancel(); _detailMetadataCancellation = null;
        _detailCard = null; _detailStore = null; _detailRow = null;
        _detailOrigin = null;
        DetailsPage.Visibility = Visibility.Collapsed;
        DetailCover.Source = null;
        ClearSelectedVisuals();
        DetailSeason.ItemsSource = DetailEpisodes.ItemsSource = null;
        _detailBusy = false;
    }

    async void OpenDetailsPage(VodCard card, Button? origin = null)
    {
        if (_saving || IsWatching) return;
        bool fromHome = Home.Visibility == Visibility.Visible;
        var bookmark = CaptureDetailOrigin(origin, card);
        CloseDetailsPage();
        _detailOrigin = bookmark;
        CancelArtwork();
        InvalidateSearch();
        _detailFromHome = fromHome;
        _detailCard = card; _detailStore = _store; _detailRow = null;
        int seq = ++_detailSeq;
        var store = _store;
        Home.Visibility = Browser.Visibility = Visibility.Collapsed;
        DetailsPage.Visibility = Visibility.Visible;
        DetailsPage.ScrollToTop();
        PageTitle.Text = "Detalhes";
        DetailCover.Source = card.Artwork;
        DetailRefreshMetadata.IsEnabled = true;
        DetailSeriesSynopsis.Text = "";
        DetailSeriesSynopsis.Visibility = card.Series is null ? Visibility.Collapsed : Visibility.Visible;
        DetailType.Text = card.KindLabel;
        DetailTitle.Text = card.Title;
        DetailInfo.Text = card.Group;
        DetailSynopsis.Text = card.Series is null ? "Consultando detalhes…" : "";
        DetailFeedback.Text = "";
        DetailWatch.IsEnabled = false;
        DetailWatch.Content = "Assistir";
        ShowSeriesResume(null);
        DetailPosition.Text = "";
        DetailProgress.Visibility = Visibility.Collapsed;
        DetailSeries.Visibility = card.Series is null ? Visibility.Collapsed : Visibility.Visible;
        DetailPrev.IsEnabled = DetailNext.IsEnabled = false;
        DetailSeason.ItemsSource = DetailEpisodes.ItemsSource = null;
        _detailOffset = 0; _detailMore = false;
        DetailFavorite.IsEnabled = true;
        SetDetailFavoriteLabel();
        DetailBack.Focus();
        _ = LoadDetailCover(store,card,seq);
        try
        {
            if (card.Series is { } title)
            {
                DetailInfo.Text = string.Join(" · ",new[]{title.Group,$"{title.Seasons} temporada(s)",$"{title.Episodes} episódio(s)"}.Where(x=>x.Length>0));
                DetailFeedback.Text = "Consultando temporadas da série…";
                using var seriesCancel = new CancellationTokenSource();
                _detailInfoCancellation = seriesCancel;
                try
                {
                    bool updated = false;
                    await foreach (var snapshot in store.ReadSeriesDetailsAsync(title,seriesCancel.Token))
                    {
                        if (!DetailCurrent(seq)) return;
                        ApplySeriesDetails(title,snapshot,updated);
                        updated = true;
                    }
                }
                finally { if (ReferenceEquals(_detailInfoCancellation,seriesCancel)) _detailInfoCancellation = null; }
            }
            else if (card.Movie is { } row)
            {
                var details = await Task.Run(() => store.ReadDetails(row));
                if (!DetailCurrent(seq)) return;
                if (details is null) { DetailFeedback.Text = "Conteúdo não está mais disponível."; return; }
                _detailRow = details.Channel;
                RenderDetailMetadata(details);
                if (_performance.AutomaticArtwork && row.Kind == MediaKind.Movie && (details.Metadata.Synopsis.Length==0 || details.Metadata.Year is null))
                    _ = EnrichDetail(store,details,seq);
            }
        }
        catch (Exception)
        {
            if (DetailCurrent(seq))
            {
                if (card.Series is null) DetailSynopsis.Text = "";
                DetailFeedback.Text = "Não foi possível consultar os detalhes.";
            }
        }
    }

    void ApplySeriesDetails(SeriesTitle title, SeriesDetailSnapshot snapshot, bool refreshed)
    {
        DetailSeriesSynopsis.Text = snapshot.Metadata?.Synopsis ?? "";
        var seasons = snapshot.Seasons;
        if (_detailStore is { } resumeStore) _ = RefreshSeriesResume(resumeStore,title,_detailSeq);
        var state = snapshot.Status switch
        {
            SeriesDetailStatus.Ambiguous => "Há séries com o mesmo título e grupo na fonte. Não combinamos episódios de IDs diferentes.",
            SeriesDetailStatus.Partial => "A fonte enviou episódios com dados incompletos. Exibindo os episódios disponíveis.",
            SeriesDetailStatus.Updating => "Buscando novos episódios…",
            SeriesDetailStatus.Incomplete => seasons.Count > 0 ? "Fonte indisponível ou incompleta. Exibindo episódios salvos." :
                "Não foi possível consultar episódios na fonte.",
            _ => ""
        };
        DetailInfo.Text = string.Join(" · ",new[]{title.Group,$"{seasons.Count} temporada(s)",state}.Where(x=>x.Length>0));
        if (seasons.Count == 0)
        {
            if (DetailSeason.ItemsSource is not null)
            {
                ++_episodeSeq;
                DetailSeason.ItemsSource = DetailEpisodes.ItemsSource = null;
                DetailWatch.IsEnabled = DetailPrev.IsEnabled = DetailNext.IsEnabled = false;
                _detailRow = null;
                _detailBusy = _detailMore = false;
            }
            DetailFeedback.Text = snapshot.Status == SeriesDetailStatus.Updating ? "Consultando temporadas da série…" :
                snapshot.Status == SeriesDetailStatus.Incomplete ? "Volte e reabra a série para tentar novamente." :
                snapshot.Status == SeriesDetailStatus.Ambiguous ? "Os títulos precisam ser diferenciados na fonte para consultar esta série." :
                "Nenhum episódio disponível.";
            return;
        }

        int? previous = DetailSeason.SelectedItem is int season ? season : null;
        if (DetailSeason.ItemsSource is not IEnumerable<int> shown || !shown.SequenceEqual(seasons))
        {
            _updatingDetailSeasons = true;
            try
            {
                DetailSeason.ItemsSource = seasons;
                DetailSeason.SelectedItem = previous is int old && seasons.Contains(old) ? old : seasons[0];
            }
            finally { _updatingDetailSeasons = false; }
        }
        if (DetailSeason.SelectedItem is not int selected) return;
        if (selected != previous)
        {
            _detailOffset = 0;
            LoadDetailEpisodes();
        }
        else if (refreshed && snapshot.Status is (SeriesDetailStatus.Ready or SeriesDetailStatus.Partial))
            LoadDetailEpisodes(preserveSelection:true);
    }

    async Task LoadDetailCover(ChannelStore store,VodCard card,int seq)
    {
        if (card.Artwork is not null) return;
        using var cancel = new CancellationTokenSource();
        _detailArtwork = cancel;
        var mode = _performance;
        try
        {
            var cover = await Task.Run(async () =>
            {
                return await LoadCardArtwork(store,card,mode,mode.AutomaticArtwork,cancel.Token,priority:ArtworkPriority.Selected).ConfigureAwait(false);
            },cancel.Token);
            if (DetailCurrent(seq) && !cancel.IsCancellationRequested) TrySetAutomaticDetailCover(card,DetailCover,cover);
        }
        catch (Exception) { }
        finally { if (ReferenceEquals(_detailArtwork,cancel)) _detailArtwork = null; }
    }

    // A atualização manual tem precedência. O carregamento iniciado ao abrir
    // a tela pode terminar depois, inclusive sem bitmap, na mesma sequência.
    internal static void TrySetAutomaticDetailCover(VodCard card,Image image,System.Windows.Media.ImageSource? cover)
    {
        if (cover is null || card.Artwork is not null) return;
        image.Source = cover;
        card.Artwork = cover;
    }

    async Task EnrichDetail(ChannelStore store,ContentDetails local,int seq)
    {
        using var cancel = new CancellationTokenSource();
        _detailInfoCancellation = cancel;
        bool http = _performance.AllowHttpArtwork;
        try
        {
            var info = await Task.Run(()=>store.ProviderMovieInfoAsync(local.Channel,http,cancel.Token),cancel.Token);
            if (info is null || !DetailCurrent(seq) || cancel.IsCancellationRequested) return;
            var merged = new ContentMetadata(local.Metadata.Synopsis.Length>0 ? local.Metadata.Synopsis : info.Metadata.Synopsis,
                local.Metadata.Year ?? info.Metadata.Year);
            RenderDetailMetadata(new ContentDetails(local.Channel,merged));
        }
        catch (Exception) { }
        finally { if (ReferenceEquals(_detailInfoCancellation,cancel)) _detailInfoCancellation = null; }
    }

    async void OnDetailRefreshMetadata(object sender,RoutedEventArgs e)
    {
        if (_detailStore is not { } store || _detailCard is not { } card || _detailMetadataCancellation is not null) return;
        var mode=_performance;
        if (!mode.AutomaticArtwork)
        {
            DetailFeedback.Text="Ative as capas automáticas em Desempenho para consultar metadados do provedor.";
            return;
        }
        int seq=_detailSeq;
        using var cancel=new CancellationTokenSource(TimeSpan.FromMinutes(3));
        _detailMetadataCancellation=cancel;
        DetailRefreshMetadata.IsEnabled=false;
        DetailFeedback.Text="Atualizando metadados da fonte…";
        try
        {
            if (card.Series is { } title)
            {
                var repair=await Task.Run(()=>store.RepairSeriesVisualsAsync(title,mode.AllowHttpArtwork,cancel.Token),cancel.Token);
                if (!DetailCurrent(seq)) return;
                if (!repair.Identified)
                {
                    DetailFeedback.Text="Sem vínculo Xtream nativo único. Para listas antigas, use Reparar capas de séries em configurações.";
                    return;
                }
                var metadata=await Task.Run(()=>store.ReadSeriesMetadata(title),cancel.Token);
                if (!DetailCurrent(seq)) return;
                DetailSeriesSynopsis.Text=metadata?.Synopsis ?? "";
                PosterLoader.ClearFailures();
                if (repair.Poster is { } poster)
                {
                    var cover=await Task.Run(()=>PosterLoader.LoadAsync(poster,cancel.Token,ChannelStore.ArtworkIdentity(title),
                        mode.ArtworkMaxDimension,true,priority:ArtworkPriority.Selected),cancel.Token);
                    if (!DetailCurrent(seq)) return;
                    if (cover is not null) { DetailCover.Source=cover; card.Artwork=cover; }
                }
                if (DetailEpisodes.SelectedItem is EpisodeRow selected)
                {
                    int epSeq=_episodeSeq;
                    var detail=await Task.Run(()=>store.ReadDetails(selected.Channel),cancel.Token);
                    if (!DetailCurrent(seq)) return;
                    if (epSeq==_episodeSeq && detail?.Visuals is { } visuals)
                    {
                        ClearSelectedVisuals();
                        _=LoadSelectedVisuals(visuals,seq,epSeq);
                    }
                }
                DetailFeedback.Text=$"Consulta desta série concluída. Imagens de {repair.Episodes} episódio(s) localizadas; biblioteca mantida.";
            }
            else if (card.Movie is { Kind:MediaKind.Movie } row)
            {
                var info=await Task.Run(()=>store.ProviderMovieInfoAsync(row,mode.AllowHttpArtwork,cancel.Token,force:true),cancel.Token);
                if (!DetailCurrent(seq)) return;
                if (info is null) { DetailFeedback.Text="Metadados indisponíveis na fonte."; return; }
                var details=await Task.Run(()=>store.ReadDetails(row),cancel.Token);
                if (!DetailCurrent(seq)) return;
                if (details is not null) { _detailRow=details.Channel; RenderDetailMetadata(details); }
                PosterLoader.ClearFailures();
                foreach(var candidate in info.ArtworkCandidates)
                {
                    var cover=await Task.Run(()=>PosterLoader.LoadAsync(candidate,cancel.Token,ChannelStore.ArtworkIdentity(row),
                        mode.ArtworkMaxDimension,true,priority:ArtworkPriority.Selected),cancel.Token);
                    if (!DetailCurrent(seq)) return;
                    if (cover is null || !await Task.Run(()=>store.SaveMovieArtwork(row,info,candidate,cancel.Token),cancel.Token)) continue;
                    if (!DetailCurrent(seq)) return;
                    DetailCover.Source=cover; card.Artwork=cover; break;
                }
                DetailFeedback.Text="Metadados consultados; catálogo e histórico mantidos.";
            }
            else DetailFeedback.Text="Atualização de metadados disponível para filmes e séries.";
        }
        catch (Exception) { if (DetailCurrent(seq)) DetailFeedback.Text="Não foi possível atualizar os metadados."; }
        finally
        {
            if (ReferenceEquals(_detailMetadataCancellation,cancel)) _detailMetadataCancellation=null;
            if (DetailCurrent(seq)) DetailRefreshMetadata.IsEnabled=true;
        }
    }

    void RenderDetailMetadata(ContentDetails details)
    {
        var row = details.Channel;
        DetailSynopsis.Text = details.Metadata.Synopsis.Length == 0 ?
            "A fonte não fornece uma sinopse para este conteúdo." : details.Metadata.Synopsis;
        if (_detailCard?.Series is null)
            DetailInfo.Text = string.Join(" · ",new[]{row.Group,details.Metadata.Year?.ToString() ?? ""}.Where(x=>x.Length>0));
        var progress = row.Progress;
        DetailPosition.Text = progress is null ? "" : "Posição salva: " + progress.TimeLabel;
        DetailProgress.Visibility = progress is null ? Visibility.Collapsed : Visibility.Visible;
        DetailProgress.Value = progress?.Fraction ?? 0;
        DetailWatch.Content = progress is null ? (_detailCard?.Series is null ? "Assistir" : "Assistir episódio") : "Continuar";
        DetailWatch.IsEnabled = true;
    }

    void OnDetailSeason(object sender,SelectionChangedEventArgs e)
    {
        if (_updatingDetailSeasons || DetailEpisodes is null || _detailCard?.Series is null) return;
        _detailOffset = 0;
        LoadDetailEpisodes();
    }
    void OnDetailPrev(object sender,RoutedEventArgs e)
    { if (!_detailBusy && _detailOffset > 0) { _detailOffset -= ChannelStore.EpisodePageSize; LoadDetailEpisodes(); } }
    void OnDetailNext(object sender,RoutedEventArgs e)
    { if (!_detailBusy && _detailMore) { _detailOffset += ChannelStore.EpisodePageSize; LoadDetailEpisodes(); } }

    async void LoadDetailEpisodes(bool preserveSelection = false)
    {
        if (_detailStore is not { } store || _detailCard?.Series is not { } title ||
            DetailSeason.SelectedItem is not int season) return;
        string? previousKey = preserveSelection && DetailEpisodes.SelectedItem is EpisodeRow episode ? episode.Channel.Key : null;
        int seq = _detailSeq, episodeSeq = ++_episodeSeq, offset = _detailOffset;
        _detailBusy = true; _detailRow = null;
        DetailWatch.IsEnabled = DetailPrev.IsEnabled = DetailNext.IsEnabled = false;
        DetailEpisodes.ItemsSource = null;
        // SelectionChanged may increment the sequence; capture it after clearing the list.
        episodeSeq = _episodeSeq;
        DetailFeedback.Text = "Carregando episódios…";
        try
        {
            var page = await Task.Run(() => store.ReadEpisodes(title,season,offset));
            if (!DetailCurrent(seq) || episodeSeq != _episodeSeq) return;
            _detailMore = page.HasMore;
            DetailEpisodes.ItemsSource = page.Episodes;
            DetailFeedback.Text = page.Episodes.Count == 0 ? "Nenhum episódio nesta temporada." :
                $"Temporada {season} · {offset+1}–{offset+page.Episodes.Count}";
            _detailBusy = false;
            DetailPrev.IsEnabled = offset > 0;
            DetailNext.IsEnabled = _detailMore;
            if (page.Episodes.Count > 0)
            {
                var previous = previousKey is null ? null : page.Episodes.FirstOrDefault(row => row.Channel.Key == previousKey);
                DetailEpisodes.SelectedItem = previous ?? page.Episodes[0];
            }
        }
        catch (Exception)
        {
            if (DetailCurrent(seq) && episodeSeq == _episodeSeq)
            { _detailBusy = false; DetailFeedback.Text = "Não foi possível carregar episódios."; }
        }
    }

    async void OnDetailEpisode(object sender,SelectionChangedEventArgs e)
    {
        if (DetailWatch is null || _detailStore is not { } store) return;
        int seq = _detailSeq, episodeSeq = ++_episodeSeq;
        ClearSelectedVisuals();
        _detailRow = null; DetailWatch.IsEnabled = false;
        DetailProgress.Visibility = Visibility.Collapsed;
        DetailPosition.Text = "";
        if (DetailEpisodes.SelectedItem is not EpisodeRow episode) return;
        DetailSynopsis.Text = "Consultando detalhes do episódio…";
        try
        {
            var details = await Task.Run(() => store.ReadDetails(episode.Channel));
            if (!DetailCurrent(seq) || episodeSeq != _episodeSeq) return;
            if (details is null) { DetailSynopsis.Text = "Episódio indisponível."; return; }
            _detailRow = details.Channel;
            RenderDetailMetadata(details);
            if (details.Visuals is { } visuals) _ = LoadSelectedVisuals(visuals,seq,episodeSeq);
        }
        catch (Exception)
        { if (DetailCurrent(seq) && episodeSeq == _episodeSeq) DetailSynopsis.Text = "Não foi possível consultar este episódio."; }
    }

    void SetDetailFavoriteLabel()
    {
        DetailFavorite.Content = _detailCard?.IsFavorite == true ? "Remover da minha lista" : "Adicionar à minha lista";
    }

    async void OnDetailFavorite(object sender,RoutedEventArgs e)
    {
        if (_detailStore is not { } store || _detailCard is not { } card) return;
        int seq = _detailSeq; bool desired = !card.IsFavorite;
        DetailFavorite.IsEnabled = false;
        try
        {
            bool saved = await Task.Run(() =>
            {
                if (card.Series is { } title) return store.SetSeriesFavorite(title,desired);
                if (card.Movie is { } row) { store.ToggleFavorite(row.Key); return true; }
                return false;
            });
            if (DetailCurrent(seq) && saved) { card.IsFavorite = desired; SetDetailFavoriteLabel(); }
        }
        catch (Exception) { if (DetailCurrent(seq)) DetailFeedback.Text = "Não foi possível salvar o favorito."; }
        finally { if (DetailCurrent(seq)) DetailFavorite.IsEnabled = true; }
    }

    void OnDetailBack(object sender,RoutedEventArgs e)
    {
        if (DetailsPage.Visibility != Visibility.Visible) return;
        bool home = _detailFromHome;
        var bookmark = _detailOrigin;
        CloseDetailsPage();
        if (home) ShowHome(); else Refresh(bookmark);
    }

    void OnDetailWatch(object sender,RoutedEventArgs e)
    {
        if (_detailRow is not { } row || !ReferenceEquals(_detailStore,_store)) return;
        PlayDetailRow(row);
    }

    void PlayDetailRow(ChannelRow row)
    {
        CloseDetailsPage();
        Play(row); Refresh();
    }
}
