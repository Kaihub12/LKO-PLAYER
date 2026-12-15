using System.Diagnostics;
using System.Windows;
using Infrastructure;

namespace Desktop.App;

public partial class MainWindow
{
    bool _updating;
    async void UpdateFromGithub()
    {
        if(_updating || _saving || IsWatching || _epgCancellation is not null) return;
        _updating=true;
        using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(10));
        Shell.IsEnabled=false;
        try
        {
            Status.Text="Consultando versões oficiais do GitHub…";
            var release=await GithubUpdate.FindAsync(timeout.Token);
            if(release is null) { Status.Text="Nenhuma versão oficial mais recente disponível."; return; }
            if(MessageBox.Show(this,$"Baixar e instalar LKO PLAYER {release.Version}? O aplicativo será reiniciado. O pacote tem verificação SHA-256, mas ainda não possui assinatura digital.","Atualização",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
            Status.Text="Baixando e verificando pacote oficial…";
            var exe=await Task.Run(()=>GithubUpdate.InstallAsync(release,timeout.Token),timeout.Token);
            Status.Text="Reiniciando…";
            var start=new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=System.IO.Path.GetDirectoryName(exe)!};
            start.ArgumentList.Add("--wait-for-player"); start.ArgumentList.Add(Environment.ProcessId.ToString());
            using var process=Process.Start(start) ?? throw new InvalidOperationException();
            Close();
        }
        catch(Exception) { Status.Text="Atualização não concluída. A versão anterior e a biblioteca foram mantidas."; }
        finally { _updating=false; if(IsLoaded) Shell.IsEnabled=true; }
    }
}
