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
        if (MessageBox.Show(this,"Consultar capas e metadados de séries na fonte Xtream? Se não foi lembrada, usar a mesma origem e credencial já presentes nos links de episódios compatíveis, sem salvar uma nova fonte? A lista, episódios, favoritos e histórico serão mantidos. HTTP depende da preferência de Desempenho.",
            "Reparar capas de séries",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
        _saving=true;
        CancelArtwork();
        Shell.IsEnabled=false;
        Status.Text="Consultando índice de capas de séries…";
        using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try
        {
            var count=await Task.Run(()=>store.RefreshSeriesArtworkIndexAsync(mode.AllowHttpArtwork,true,timeout.Token,recoverFromEpisodes:true),timeout.Token);
            if (!IsLoaded || !ReferenceEquals(store,_store)) return;
            PosterLoader.ClearFailures();
            _saving=false;
            if (Home.IsVisible) ShowHome(); else Refresh();
            var report=store.LastSeriesArtworkReport;
            Status.Text=$"{report.Covers:N0} capas associadas · {report.Remote:N0} séries na API.";
            MessageBox.Show(this,$"{report.Status}\nSéries recebidas: {report.Remote:N0}\nSéries locais verificadas: {report.Local:N0}\nAssociações: {report.Matched:N0}\nEndereços de capa: {report.Covers:N0}\n\nO carregamento das imagens ocorre ao navegar.","Diagnóstico das capas de séries",MessageBoxButton.OK,MessageBoxImage.Information);
        }
        catch (Exception ex) { if(IsLoaded) { Status.Text="Não foi possível recuperar o índice de capas. A biblioteca foi mantida."; MessageBox.Show(this, "Falha na consulta: "+ex.GetType().Name+". Nenhuma credencial ou URL exibida.", "Diagnóstico das capas", MessageBoxButton.OK,MessageBoxImage.Warning); } }
        finally { _saving=false; if(IsLoaded) { Shell.IsEnabled=true; SchedulePosterScan(); } }
    }
}
