using System.Windows;
using Infrastructure;

namespace Desktop.App;

public partial class MainWindow
{
    async void OnRepairSeriesArtwork(object sender,RoutedEventArgs e)
    {
        if (_saving || IsWatching) return;
        var store=_store;
        var mode=_performance;
        if (!mode.AutomaticArtwork)
        {
            Status.Text="Ative o carregamento de capas em Desempenho antes de reparar.";
            return;
        }
        if (MessageBox.Show(this,"Consultar apenas as capas de séries na fonte Xtream lembrada? A lista, episódios, favoritos e histórico serão mantidos. HTTP depende da preferência de Desempenho.",
            "Reparar capas de séries",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
        _saving=true;
        CancelArtwork();
        Shell.IsEnabled=false;
        Status.Text="Consultando índice de capas de séries…";
        using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try
        {
            var count=await Task.Run(()=>store.RefreshSeriesArtworkIndexAsync(mode.AllowHttpArtwork,true,timeout.Token),timeout.Token);
            if (!IsLoaded || !ReferenceEquals(store,_store)) return;
            PosterLoader.ClearFailures();
            _saving=false;
            if (Home.IsVisible) ShowHome(); else Refresh();
            Status.Text=count>0 ? $"{count:N0} séries associadas à capa do provedor." :
                "Nenhuma associação nova. Confira a fonte M3U Xtream lembrada, HTTP e títulos.";
        }
        catch (Exception) { if(IsLoaded) Status.Text="Não foi possível recuperar o índice de capas. A biblioteca foi mantida."; }
        finally { _saving=false; if(IsLoaded) { Shell.IsEnabled=true; SchedulePosterScan(); } }
    }
}
