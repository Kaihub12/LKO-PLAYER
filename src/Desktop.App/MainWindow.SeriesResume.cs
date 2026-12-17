using System.Windows;
using Infrastructure;

namespace Desktop.App;

public partial class MainWindow
{
    EpisodeRow? _seriesResume;
    int _resumeRead;

    void ShowSeriesResume(EpisodeRow? row)
    {
        _seriesResume=row;
        DetailResumeSeries.Visibility=row is null ? Visibility.Collapsed : Visibility.Visible;
        DetailResumeSeries.IsEnabled=row is not null;
        if (row?.Channel.Progress is { } progress)
            DetailResumeSeries.Content=$"Continuar T{row.Season:D2} E{row.Episode:D2} · {progress.TimeLabel}";
    }

    async Task RefreshSeriesResume(ChannelStore store,SeriesTitle title,int seq)
    {
        int request=++_resumeRead;
        EpisodeRow? row;
        try { row=await Task.Run(()=>store.ReadSeriesResume(title)); }
        catch (Exception) { row=null; } // Consultar a posição é opcional; não bloquear a seleção manual.
        if (request==_resumeRead && DetailCurrent(seq)) ShowSeriesResume(row);
    }

    async void OnResumeSeries(object sender,RoutedEventArgs e)
    {
        if (_seriesResume is not { } shown || _detailStore is not { } store ||
            _detailCard?.Series is not { } title || !ReferenceEquals(store,_store)) return;
        int seq=_detailSeq;
        DetailResumeSeries.IsEnabled=false;
        try
        {
            var current=await Task.Run(()=>store.ReadSeriesResume(title));
            if (!DetailCurrent(seq)) return;
            // Uma atualização em outra janela pode mudar o último episódio. Não
            // iniciar outra mídia silenciosamente no lugar da indicada no botão.
            if (current is null || current.Channel.Key!=shown.Channel.Key ||
                current.Season!=shown.Season || current.Episode!=shown.Episode ||
                current.Channel.Name!=shown.Channel.Name)
            {
                ShowSeriesResume(current);
                DetailFeedback.Text="A posição disponível mudou. Confira o episódio antes de continuar.";
                return;
            }
            PlayDetailRow(current.Channel);
        }
        catch (Exception)
        {
            if (DetailCurrent(seq)) DetailFeedback.Text="Não foi possível consultar a posição salva da série.";
        }
        finally { if (DetailCurrent(seq)) DetailResumeSeries.IsEnabled=_seriesResume is not null; }
    }
}
