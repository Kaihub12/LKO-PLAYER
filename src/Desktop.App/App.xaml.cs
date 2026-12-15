using System.Diagnostics;
using System.Windows;

namespace Desktop.App;
public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode=ShutdownMode.OnExplicitShutdown;
        if(e.Args.Length==2 && e.Args[0]=="--wait-for-player" && int.TryParse(e.Args[1],out var pid))
        {
            try
            {
                using var old=Process.GetProcessById(pid);
                using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(30));
                await old.WaitForExitAsync(timeout.Token);
            }
            catch(ArgumentException) { }
            catch(Exception) { MessageBox.Show("Feche a versão anterior e abra o novo atalho.","LKO PLAYER"); Shutdown(1); return; }
        }
        ShutdownMode=ShutdownMode.OnMainWindowClose;
        MainWindow=new MainWindow();
        MainWindow.Show();
    }
}
