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
        var picker = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Selecionar guia XMLTV autorizado",
            Filter = "Guia XMLTV (*.xml;*.xmltv;*.gz)|*.xml;*.xmltv;*.gz",
            CheckFileExists = true
        };
        if (picker.ShowDialog(this) != true) return;
        var store = _store;
        var active = _active;
        if (MessageBox.Show(this, $"Substituir a programação EPG de “{ActiveName}” pelo arquivo escolhido? A lista de canais será mantida.",
            "Importar EPG", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        using var cancellation = new CancellationTokenSource();
        _epgCancellation = cancellation;
        EpgImport.Content = "Cancelar EPG";
        Status.Text = "Importando programação…";
        try
        {
            var result = await Task.Run(() =>
            {
                using var file = File.OpenRead(picker.FileName);
                if (file.Length > 50L * 1024 * 1024) throw new FormatException("Arquivo acima do limite de 50 MB.");
                int first = file.ReadByte(), second = file.ReadByte();
                file.Position = 0;
                var guide = XmlTvParser.Parse(file, gzip: first == 0x1f && second == 0x8b,
                    cancellationToken: cancellation.Token);
                return store.ReplaceEpg(guide, DateTimeOffset.UtcNow, cancellation.Token);
            });
            if (!IsLoaded || _active != active || !ReferenceEquals(store, _store)) return;
            Status.Text = $"{result.Programmes:N0} programas importados.";
            MessageBox.Show(this, $"Canais no guia: {result.Channels:N0}\nProgramas: {result.Programmes:N0}\nRegistros inválidos: {result.Skipped:N0}\nFora do período: {result.OutsideWindow:N0}",
                "Guia importado", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (OperationCanceledException)
        {
            if (IsLoaded && ReferenceEquals(store, _store)) Status.Text = "Importação EPG cancelada.";
        }
        catch (Exception)
        {
            if (IsLoaded && ReferenceEquals(store, _store))
                Status.Text = "Não foi possível importar o guia. Confira o formato, o tamanho e as datas. O guia anterior foi preservado.";
        }
        finally
        {
            _epgCancellation = null;
            if (IsLoaded) EpgImport.Content = "Importar EPG";
        }
    }

    async void OnEpgInfo(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ChannelRow row } button) return;
        var store = _store;
        button.IsEnabled = false;
        try
        {
            var lookup = await Task.Run(() => store.LookupEpg(row.TvgId, row.Name, DateTimeOffset.UtcNow));
            if (!IsLoaded || !ReferenceEquals(store, _store)) return;
            var text = !lookup.HasGuide ? "Importe um arquivo XMLTV pelo menu Importar EPG."
                : lookup.Match.Status == EpgMatchStatus.Ambiguous ? "Há mais de uma associação possível. Revise os identificadores do guia."
                : lookup.Match.Status == EpgMatchStatus.NotFound ? "Não foi encontrada programação para este canal."
                : "AGORA\n" + FormatProgrammes(lookup.Schedule.Current) + "\n\nA SEGUIR\n" + FormatProgrammes(lookup.Schedule.Next);
            MessageBox.Show(this, text, "Programação — " + row.Name, MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception)
        {
            if (IsLoaded && ReferenceEquals(store, _store)) Status.Text = "Não foi possível consultar a programação.";
        }
        finally { button.IsEnabled = true; }
    }

    static string FormatProgrammes(IReadOnlyList<EpgProgramme> programmes)
    {
        if (programmes.Count == 0) return "Sem informações.";
        var lines = programmes.Take(5).Select(p =>
            $"{p.StartsUtc.ToLocalTime():dd/MM HH:mm} – {p.EndsUtc.ToLocalTime():dd/MM HH:mm} | {p.Title}");
        return string.Join("\n", lines) + (programmes.Count > 5 ? $"\n+ {programmes.Count - 5} registros sobrepostos" : "");
    }
}
