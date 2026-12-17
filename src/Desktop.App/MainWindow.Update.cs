using System.Diagnostics;
using System.Windows;
using Infrastructure;

namespace Desktop.App;

public partial class MainWindow
{
    bool _updating;
    GithubReleaseStatus? _publishedReleaseStatus;
    bool _releaseCheckFailed;
    readonly UpdateStartupCheck _startupUpdateCheck = new();
    CancellationTokenSource? _updateCancellation;

    void OnCancelUpdate(object sender, RoutedEventArgs e)
    {
        CancelUpdate.IsEnabled = false;
        _updateCancellation?.Cancel();
    }

    bool CanUpdate => IsLoaded && !_saving && !IsWatching && _epgCancellation is null && IsActive && IsEnabled;

    internal async void CheckForUpdatesOnStartup()
    {
        if (!_performance.CheckForUpdates || !await _startupUpdateCheck.WaitAsync()) return;
        if (CanUpdate && _performance.CheckForUpdates) UpdateFromGithub(automatic: true);
    }

    async void UpdateFromGithub(bool automatic = false, PreparedUpdate? rollback = null)
    {
        if (_updating || !CanUpdate)
        {
            if (!automatic) Status.Text = _updating ? "Já existe uma verificação em andamento." : "Conclua a operação atual antes de atualizar.";
            return;
        }
        if (!automatic) _startupUpdateCheck.Skip();
        _updating = true;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        void Cancel(object? sender, EventArgs args) => timeout.Cancel();
        Closed += Cancel;
        Process? candidate = null;
        bool installing = false, activated = false;
        try
        {
            if (automatic && !_performance.CheckForUpdates) return;
            GithubRelease? release = null;
            string question;
            if (rollback is null)
            {
                Version running = GithubUpdate.CurrentVersion;
                if (!automatic) Status.Text = $"Em uso: {running} · Conferindo os ZIPs publicados no GitHub…";
                GithubReleaseStatus published;
                try
                {
                    published = await GithubUpdate.CheckPublishedAsync(timeout.Token);
                    _publishedReleaseStatus = published;
                    _releaseCheckFailed = false;
                }
                catch
                {
                    _publishedReleaseStatus = null;
                    _releaseCheckFailed = true;
                    throw;
                }
                if (!CanUpdate || (automatic && !_performance.CheckForUpdates)) return;
                release = published.UpdateFor(running);
                if (release is null)
                {
                    if (!automatic)
                        Status.Text = published.IncompleteRelease is Version pending && pending>=running
                            ? $"Em uso: {running} · O pacote oficial de {pending} ainda não está completo no GitHub."
                            : $"Em uso: {running} · Não há pacote oficial mais recente no GitHub.";
                    return;
                }
                question = $"Versão em uso: {running}.\nPacote publicado: {release.Version}.\n\nInstalar e reiniciar? O ZIP será comparado ao build aprovado no GitHub. Sem assinatura Authenticode.";
            }
            else
                question = $"Voltar à versão {rollback.Key.Split('-')[0]} e reiniciar? As listas e preferências ficarão no computador.";
            if (MessageBox.Show(this, question, "Atualização", MessageBoxButton.YesNo, MessageBoxImage.Question,
                MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                Status.Text = release is null ? "Retorno cancelado."
                    : $"Em uso: {GithubUpdate.CurrentVersion} · Pacote oficial disponível: {release.Version}. Nada foi instalado.";
                return;
            }
            if (!CanUpdate) return;
            installing = true;
            Shell.IsEnabled = false;
            StopSeriesSync();
            _epgTimer.Stop();
            CancelArtwork();
            _updateCancellation = timeout;
            UpdateOverlay.Visibility = Visibility.Visible;
            UpdatePhase.Text = rollback is null ? "Conferindo a origem do ZIP no GitHub…" : "Verificando os arquivos da versão anterior…";
            CancelUpdate.IsEnabled = true;
            CancelUpdate.Focus();
            var progress = new Progress<UpdateDownloadProgress>(download =>
            {
                if (_updateCancellation != timeout || timeout.IsCancellationRequested) return;
                string received = $"{download.BytesReceived / 1048576d:N1} MiB";
                UpdatePhase.Text = download.IsVerifying ? "Conferindo SHA-256 e extraindo os arquivos…"
                    : download.TotalBytes is long total
                    ? $"Baixando o pacote oficial · {Math.Floor(download.BytesReceived * 100d / total):N0}% · {received} de {total / 1048576d:N1} MiB"
                    : $"Baixando o pacote oficial · {received}";
            });
            var update = rollback is null
                ? await Task.Run(() => GithubUpdate.PrepareAsync(release!, timeout.Token, progress), timeout.Token)
                : await Task.Run(() => GithubUpdate.PrepareRollback(rollback, timeout.Token), timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            _updateCancellation = null;
            CancelUpdate.IsEnabled = false;
            UpdatePhase.Text = "Aguardando a nova janela…";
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
        catch (OperationCanceledException) when (candidate is null && !CancelUpdate.IsEnabled && IsLoaded)
        {
            Status.Text = "Operação cancelada. A instalação atual foi mantida.";
        }
        catch (Exception)
        {
            if (!activated && candidate is not null)
            {
                try { candidate.CloseMainWindow(); } catch (Exception) { }
            }
            if (IsLoaded && (!automatic || installing))
                Status.Text = rollback is not null ? "Não foi possível validar ou abrir a versão anterior. A instalação atual foi mantida."
                    : _releaseCheckFailed ? $"Em uso: {GithubUpdate.CurrentVersion} · Não consegui consultar os pacotes do GitHub."
                    : "Não foi possível confirmar a atualização. A versão em uso foi mantida.";
        }
        finally
        {
            Closed -= Cancel;
            candidate?.Dispose();
            _updateCancellation = null;
            _updating = false;
            if (installing && !activated && IsLoaded)
            {
                UpdateOverlay.Visibility = Visibility.Collapsed;
                Shell.IsEnabled = true;
                _epgTimer.Start();
                StartSeriesSync();
            }
        }
    }
}
