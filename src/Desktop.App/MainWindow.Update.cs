using System.Diagnostics;
using System.Windows;
using Infrastructure;

namespace Desktop.App;

public partial class MainWindow
{
    bool _updating;
    bool CanUpdate => IsLoaded && !_saving && !IsWatching && _epgCancellation is null && IsActive && IsEnabled;

    internal void CheckForUpdatesOnStartup()
    {
        if (_performance.CheckForUpdates) UpdateFromGithub(automatic: true);
    }

    async void UpdateFromGithub(bool automatic = false)
    {
        if (_updating || (!automatic && !CanUpdate)) return;
        _updating = true;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        void Cancel(object? sender, EventArgs args) => timeout.Cancel();
        Closed += Cancel;
        Process? candidate = null;
        bool installing = false, activated = false;
        try
        {
            if (automatic) await Task.Delay(4000, timeout.Token);
            if (!CanUpdate || (automatic && !_performance.CheckForUpdates)) return;
            if (!automatic) Status.Text = "Consultando versões oficiais do GitHub…";
            var release = await GithubUpdate.FindAsync(timeout.Token);
            if (!CanUpdate || (automatic && !_performance.CheckForUpdates)) return;
            if (release is null)
            {
                if (!automatic) Status.Text = "Nenhuma versão oficial mais recente disponível.";
                return;
            }
            if (MessageBox.Show(this, $"Instalar LKO PLAYER {release.Version} e reiniciar? O ZIP será comparado ao build aprovado no GitHub. Sem assinatura Authenticode.",
                "Atualização", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                Status.Text = $"LKO PLAYER {release.Version} disponível em Desempenho.";
                return;
            }
            if (!CanUpdate) return;
            installing = true;
            Shell.IsEnabled = false;
            StopSeriesSync();
            _epgTimer.Stop();
            CancelArtwork();
            Status.Text = "Baixando e verificando o pacote oficial…";
            var update = await Task.Run(() => GithubUpdate.PrepareAsync(release, timeout.Token), timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            Status.Text = "Aguardando a nova janela…";
            candidate = Process.Start(new ProcessStartInfo(update.Executable)
            {
                UseShellExecute = false, WorkingDirectory = System.IO.Path.GetDirectoryName(update.Executable)!
            }) ?? throw new InvalidOperationException();
            using var startup = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
            startup.CancelAfter(TimeSpan.FromSeconds(45));
            for (int ready = 0; ready < 2;)
            {
                await Task.Delay(250, startup.Token);
                candidate.Refresh();
                if (candidate.HasExited) throw new InvalidOperationException();
                bool responsive = await Task.Run(() => candidate.MainWindowTitle == "LKO PLAYER" && candidate.Responding, startup.Token);
                ready = responsive ? ready + 1 : 0;
            }
            startup.Token.ThrowIfCancellationRequested();
            bool shortcut = await Task.Run(() => GithubUpdate.Activate(update), startup.Token);
            activated = true;
            if (!shortcut) MessageBox.Show("Versão instalada. Não foi possível atualizar o atalho da área de trabalho.", "LKO PLAYER");
            Close();
        }
        catch (Exception)
        {
            if (!activated && candidate is not null)
            {
                try { candidate.CloseMainWindow(); } catch (InvalidOperationException) { }
            }
            if (IsLoaded && (!automatic || installing))
                Status.Text = "Não foi possível confirmar a atualização. Verifique a rede e a publicação oficial no GitHub.";
        }
        finally
        {
            Closed -= Cancel;
            candidate?.Dispose();
            _updating = false;
            if (installing && !activated && IsLoaded)
            {
                Shell.IsEnabled = true;
                _epgTimer.Start();
                StartSeriesSync();
            }
        }
    }
}
