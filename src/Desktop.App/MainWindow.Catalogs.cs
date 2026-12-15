using System.Windows;
using System.Windows.Controls;
using Infrastructure;

namespace Desktop.App;

public partial class MainWindow
{
    bool _renaming, _saving;
    string ActiveName => _library.Label(_active);

    void AddCatalog(int number) =>
        Catalogs.Items.Add(new ComboBoxItem { Content = _library.Label(number), Tag = number });

    void OnNewCatalog(object sender, RoutedEventArgs e)
    {
        int number;
        try { number = checked(_library.Numbers().Max() + 1); }
        catch (Exception) { Status.Text = "Não foi possível criar uma lista."; return; }
        AddCatalog(number);
        Catalogs.SelectedIndex = Catalogs.Items.Count - 1;
        if (_active != number) Catalogs.Items.RemoveAt(Catalogs.Items.Count - 1);
        else OpenEditor(false);
    }

    void OnCatalog(object sender, SelectionChangedEventArgs e)
    {
        if (Catalogs.SelectedItem is not ComboBoxItem { Tag: int number } || number == _active) return;
        ChannelStore next;
        List<string> groups;
        try
        {
            next = _library.Open(number);
            groups = next.Groups();
        }
        catch (Exception)
        {
            Catalogs.SelectedItem = Catalogs.Items.Cast<ComboBoxItem>().First(i => (int)i.Tag == _active);
            Status.Text = "Não foi possível abrir a lista selecionada.";
            return;
        }
        _store = next;
        _active = number;
        LoadGroups(groups);
    }

    async void OnDiagnose(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        var number = _active;
        var store = _store;
        button.IsEnabled = false;
        try
        {
            var result = await Task.Run(store.Diagnose);
            if (!IsLoaded) return;
            var health = result.Healthy ? "OK" : "Falha na verificação";
            MessageBox.Show(this, $"""
                Canais: {result.Channels}
                Categorias: {result.Groups}
                Integridade do banco SQLite: {health}
                .NET: {Environment.Version}
                Sistema: {Environment.OSVersion.VersionString}
                """, $"Diagnóstico da Lista {number}", MessageBoxButton.OK,
                result.Healthy ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        catch (Exception) { Status.Text = $"Não foi possível verificar a Lista {number}."; }
        finally { button.IsEnabled = true; }
    }

    void OnClearHistory(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, $"Apagar o histórico da Lista {_active}? Os favoritos serão mantidos.",
            "Limpar histórico", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            var count = _store.ClearHistory();
            Refresh();
            Status.Text = count == 0 ? "Histórico já vazio." : "Histórico apagado.";
        }
        catch (Exception) { Status.Text = "Não foi possível limpar o histórico."; }
    }

    void OnRename(object sender, RoutedEventArgs e) => OpenEditor(true);
    void OnImportPanel(object sender, RoutedEventArgs e) => OpenEditor(false);

    void OpenEditor(bool rename)
    {
        _renaming = rename;
        Shell.IsEnabled = false;
        Editor.Visibility = Visibility.Visible;
        Browse.Visibility = rename ? Visibility.Collapsed : Visibility.Visible;
        EditorTitle.Text = rename ? "Renomear lista" : "Importar lista";
        EditorHelp.Text = rename
            ? "Escolha um nome local com até 40 caracteres. Não inclua dados de acesso."
            : $"Cole o link ou escolha um arquivo M3U. A importação substitui os canais de “{ActiveName}” e mantém seus favoritos.";
        EditorFeedback.Text = "";
        ConfirmEdit.Content = rename ? "Salvar" : "Importar";
        Source.MaxLength = rename ? 40 : 0;
        Source.Clear();
        Source.Focus();
    }

    void OnCancelEdit(object sender, RoutedEventArgs e) => CloseEditor();

    void CloseEditor()
    {
        Source.Clear();
        Shell.IsEnabled = true;
        Editor.Visibility = Visibility.Collapsed;
        Catalogs.Focus();
    }

    void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Selecionar lista de canais",
            Filter = "Listas M3U e M3U8 (*.m3u, *.m3u8)|*.m3u;*.m3u8|Todos os arquivos (*.*)|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true) return;
        if (Editor.Visibility != Visibility.Visible) OpenEditor(false);
        Source.Text = dialog.FileName;
        EditorFeedback.Text = "";
        ConfirmEdit.Focus();
    }

    async void OnConfirmEdit(object sender, RoutedEventArgs e)
    {
        if (_saving) return;
        if (_renaming)
        {
            try
            {
                _library.Rename(_active, Source.Text);
                ((ComboBoxItem)Catalogs.SelectedItem).Content = ActiveName;
                CloseEditor();
                if (Home.Visibility == Visibility.Visible) ShowHome();
            }
            catch (ArgumentException) { EditorFeedback.Text = "Informe um nome com até 40 caracteres, sem endereço."; }
            catch (Exception) { EditorFeedback.Text = "Não foi possível salvar o nome."; }
            return;
        }

        _saving = true;
        Browse.IsEnabled = ConfirmEdit.IsEnabled = CancelEdit.IsEnabled = Source.IsEnabled = false;
        EditorFeedback.Text = "Importando canais…";
        try
        {
            var channels = await SourceLoader.LoadAsync(Source.Text.Trim());
            var store = _store;
            await Task.Run(() => store.Replace(channels));
            if (!IsLoaded) return;
            CloseEditor();
            LoadGroups();
            Status.Text = CountLabel(channels.Count, "canal importado.", "canais importados.");
        }
        catch (FormatException ex) { EditorFeedback.Text = ex.Message; }
        catch (Exception ex) { EditorFeedback.Text = ImportError.Describe(ex); }
        finally
        {
            Browse.IsEnabled = ConfirmEdit.IsEnabled = CancelEdit.IsEnabled = Source.IsEnabled = true;
            _saving = false;
        }
    }
}
