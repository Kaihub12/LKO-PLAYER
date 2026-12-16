using System.Diagnostics;
using System.Windows;

namespace Desktop.App;
public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        bool warned = false;
        DispatcherUnhandledException += (_, args) =>
        {
            // Falha isolada de um evento não derruba o player. Antes da janela abrir, segue o fluxo normal.
            if (MainWindow is null || !MainWindow.IsLoaded || args.Exception is OutOfMemoryException) return;
            args.Handled = true;
            if (warned) return;
            warned = true;
            MessageBox.Show("Uma ação não pôde ser concluída. Se algo parecer incorreto, reinicie o LKO PLAYER.", "LKO PLAYER");
        };
        try
        {
            // Compatibilidade com o reinício solicitado pela versão 0.23.
            if (e.Args is ["--wait-for-player", var id] && int.TryParse(id, out var pid))
            {
                try
                {
                    using var old = Process.GetProcessById(pid);
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                    await old.WaitForExitAsync(timeout.Token);
                }
                catch (ArgumentException) { }
            }

            var window = await Desktop.App.MainWindow.CreateAsync();
            MainWindow = window;
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            window.Show();
            window.CheckForUpdatesOnStartup();
        }
        catch (Exception)
        {
            MessageBox.Show("Não foi possível iniciar o LKO PLAYER. Verifique se há outra instância aberta e se a pasta de dados está acessível.", "LKO PLAYER");
            Shutdown(1);
        }
    }
}
