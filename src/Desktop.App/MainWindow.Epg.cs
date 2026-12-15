using System.IO;
using System.Windows;
using System.Windows.Controls;
using Core.Domain;
using Infrastructure;

namespace Desktop.App;

public partial class MainWindow
{
    CancellationTokenSource? _epgCancellation;

    async void OnImportEpg(object sender, RoutedEventArgs e)
    {
        if (_epgCancellation is not null)
        {
            _epgCancellation.Cancel();
            return;
        }
        var picker = new EpgSourceWindow { Owner = this };
        if (picker.ShowDialog() != true) return;
        var source = picker.TakeSource();
        var remote = picker.Remote;
        var store = _store;
        var active = _active;
        if (MessageBox.Show(this, $"Substituir a programação EPG de “{ActiveName}” pela fonte escolhida? A lista de canais será mantida.",
            "Importar EPG", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        using var cancellation = new CancellationTokenSource();
        _epgCancellation = cancellation;
        EpgImport.Content = "Cancelar EPG";
        Status.Text = "Importando programação…";
        try
        {
            var guide = remote
                ? await EpgSourceLoader.LoadUrlAsync(source, cancellation.Token)
                : await EpgSourceLoader.LoadFileAsync(source, cancellation.Token);
            var result = await Task.Run(() => store.ReplaceEpg(guide, DateTimeOffset.UtcNow, cancellation.Token));
            if (!IsLoaded || _active != active || !ReferenceEquals(store, _store)) return;
            Status.Text = $"{result.Programmes:N0} programas importados.";
            MessageBox.Show(this, $"Canais no guia: {result.Channels:N0}\nProgramas: {result.Programmes:N0}\nRegistros inválidos: {result.Skipped:N0}\nFora do período: {result.OutsideWindow:N0}",
                "Guia importado", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            if (IsLoaded && ReferenceEquals(store, _store)) Status.Text = "Importação EPG cancelada.";
        }
        catch (Exception error)
        {
            if (IsLoaded && ReferenceEquals(store, _store))
                Status.Text = EpgSourceLoader.Describe(error) + " O guia anterior foi preservado.";
        }
        finally
        {
            _epgCancellation = null;
            if (IsLoaded) EpgImport.Content = "Importar EPG";
        }
    }

    void OnEpgInfo(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ChannelRow row }) return;
        if (_epgCancellation is not null)
        {
            Status.Text = "Conclua ou cancele a importação do EPG antes de abrir a grade.";
            return;
        }
        new EpgWindow(_store, row) { Owner = this }.ShowDialog();
    }
}
