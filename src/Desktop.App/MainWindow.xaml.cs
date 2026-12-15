using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Core.Domain;
using Infrastructure;
using Playback.LibVlc;
namespace Desktop.App;

sealed class Dpapi : ISecretProtector
{
    public byte[] Protect(string t) => ProtectedData.Protect(Encoding.UTF8.GetBytes(t), null, DataProtectionScope.CurrentUser);
    public string Unprotect(byte[] d) => Encoding.UTF8.GetString(ProtectedData.Unprotect(d, null, DataProtectionScope.CurrentUser));
}

public partial class MainWindow : Window
{
    const string AllGroups = "Todas as categorias";
    readonly CatalogLibrary _library;
    ChannelStore _store;
    int _active = 1;
    readonly LibVlcEngine _engine = new();
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    int _limit = 200, _seq;
    bool _ready, _full;

    public MainWindow()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IptvDesktop");
        Directory.CreateDirectory(folder);
        _library = new CatalogLibrary(folder, new Dpapi());
        _store = _library.Open(1);
        InitializeComponent();
        _sleep.Tick += (_, _) =>
        {
            _sleep.Stop();
            SleepMenu.SelectedIndex = 0;
            ShowHome();
            Status.Text = "Temporizador encerrado.";
        };
        _timer.Tick += (_, _) => { _timer.Stop(); _limit = 200; Refresh(); };
        _engine.StateChanged += s => Status.Text = s switch
        {
            PlaybackState.Opening => "Abrindo…",
            PlaybackState.Playing => "Reproduzindo",
            PlaybackState.Paused => "Pausado",
            PlaybackState.Reconnecting => "Conexão interrompida. Reconectando…",
            PlaybackState.Error => "Não foi possível reproduzir (servidor, acesso ou formato).",
            _ => ""
        };
        Loaded += (_, _) => Video.MediaPlayer = _engine.Player;
        Closed += (_, _) => { _sleep.Stop(); Video.MediaPlayer = null; _engine.Dispose(); };
        PreviewKeyDown += OnKey;
        foreach (var n in _library.Numbers()) AddCatalog(n);
        Catalogs.SelectedIndex = 0;
        LoadGroups();
    }

    void AddCatalog(int number) =>
        Catalogs.Items.Add(new ComboBoxItem { Content = _library.Label(number), Tag = number });

    void OnRename(object sender, RoutedEventArgs e)
    {
        var name = Microsoft.VisualBasic.Interaction.InputBox(
            "Nome local de até 40 caracteres. Não inclua dados de acesso.", $"Renomear lista {_active}");
        if (name.Length == 0) return;
        try
        {
            _library.Rename(_active, name);
            ((ComboBoxItem)Catalogs.SelectedItem).Content = _library.Label(_active);
            HomeTitle.Text = _library.Label(_active);
        }
        catch (ArgumentException) { Status.Text = "Informe um nome de até 40 caracteres, sem endereço."; }
        catch (Exception) { Status.Text = "Não foi possível salvar o nome."; }
    }

    void OnNewCatalog(object sender, RoutedEventArgs e)
    {
        var number = _library.Numbers().Max() + 1;
        AddCatalog(number);
        Catalogs.SelectedIndex = Catalogs.Items.Count - 1;
        if (_active != number) Catalogs.Items.RemoveAt(Catalogs.Items.Count - 1);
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
        ShowHome();
        _store = next;
        _active = number;
        Source.Clear();
        Query.Clear();
        _timer.Stop();
        OnlyRecent.IsChecked = OnlyFavorites.IsChecked = false;
        Status.Text = $"Lista {number} selecionada.";
        LoadGroups(groups);
    }

    void LoadGroups(List<string>? groups = null)
    {
        _ready = false;
        List.ItemsSource = null;
        _limit = 200;
        Groups.ItemsSource = (groups ?? _store.Groups()).Prepend(AllGroups).ToList();
        Groups.SelectedIndex = 0;
        HomeTitle.Text = _library.Label(_active);
        _ready = true;
        Refresh();
    }

    // A consulta roda fora da thread da interface; só o resultado mais recente é exibido.
    async void Refresh()
    {
        if (!_ready) return;
        var seq = ++_seq;
        var store = _store;
        var (text, limit) = (Query.Text, _limit);
        var group = Groups.SelectedItem as string is { } g && g != AllGroups ? g : "";
        var alphabetical = Alphabetical.IsChecked == true;
        var (fav, recent) = (OnlyFavorites.IsChecked == true, OnlyRecent.IsChecked == true);
        try
        {
            var rows = await Task.Run(() => store.Search(text, group, fav, limit, recent, alphabetical));
            if (seq != _seq) return;
            List.ItemsSource = rows;
            var filter = recent && fav ? "Favoritos recentes" : recent ? "Recentes" : fav ? "Favoritos" : "Canais";
            HomeInfo.Text = $"{filter}  ·  {rows.Count} exibidos  ·  {Groups.Items.Count - 1} categorias na lista";
            HomeHint.Text = rows.Count > 0
                ? "Dê dois cliques em um canal à esquerda para assistir. Use Ctrl+K para pesquisar."
                : fav || recent || group.Length > 0 || text.Length > 0
                    ? "Nenhum resultado. Selecione Canais para limpar os filtros."
                    : "Escolha um arquivo ou cole a URL à esquerda e confirme a importação.";
        }
        catch (Exception ex) { if (seq == _seq) Status.Text = $"Falha na pesquisa ({ex.GetType().Name})."; }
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
            Status.Text = count == 0 ? "Histórico já vazio." : "Histórico apagado.";
            Refresh();
        }
        catch (Exception) { Status.Text = "Não foi possível limpar o histórico."; }
    }

    void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Selecionar lista de canais",
            Filter = "Listas M3U e M3U8 (*.m3u, *.m3u8)|*.m3u;*.m3u8|Todos os arquivos (*.*)|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) == true) Source.Text = dialog.FileName;
    }

    async void OnImport(object sender, RoutedEventArgs e)
    {
        Home.IsEnabled = Browse.IsEnabled = Import.IsEnabled = Catalogs.IsEnabled = NewCatalog.IsEnabled = Source.IsEnabled = List.IsEnabled = false;
        Status.Text = "Importando…";
        try
        {
            var channels = await SourceLoader.LoadAsync(Source.Text.Trim());
            await Task.Run(() => _store.Replace(channels));
            Source.Clear();
            LoadGroups();
            Status.Text = $"{channels.Count} itens importados.";
        }
        // A mensagem não repete a URL, que pode conter credenciais.
        catch (FormatException ex) { Status.Text = ex.Message; }
        catch (Exception ex) { Status.Text = ImportError.Describe(ex); }
        finally { Home.IsEnabled = Browse.IsEnabled = Import.IsEnabled = Catalogs.IsEnabled = NewCatalog.IsEnabled = Source.IsEnabled = List.IsEnabled = true; }
    }

    void OnShortcut(object sender, RoutedEventArgs e)
    {
        var tag = ((Button)sender).Tag as string;
        _ready = false;
        Query.Clear();
        _timer.Stop();
        Groups.SelectedIndex = 0;
        OnlyRecent.IsChecked = tag == "recent";
        OnlyFavorites.IsChecked = tag == "favorites";
        _limit = 200;
        _ready = true;
        Refresh();
        List.Focus();
    }

    void ShowHome()
    {
        _engine.Stop();
        if (_full) FullScreen(false);
        Video.Visibility = Visibility.Hidden;
        ControlsBar.Visibility = Visibility.Collapsed;
        Home.Visibility = Visibility.Visible;
        Refresh();
    }

    void Play()
    {
        if (List.SelectedItem is not ChannelRow row) return;
        var source = new Uri(_store.Url(row.Id));
        Home.Visibility = Visibility.Collapsed;
        Video.Visibility = Visibility.Visible;
        if (!_full) ControlsBar.Visibility = Visibility.Visible;
        _engine.Open(source);
        _store.RecordPlayed(row.Key);
    }

    void OnPlay(object s, MouseButtonEventArgs e) => Play();
    void OnListKey(object s, KeyEventArgs e) { if (e.Key == Key.Enter) Play(); }
    void OnFilter(object s, RoutedEventArgs e)
    {
        if (s == Query) { _timer.Stop(); _timer.Start(); return; }
        _limit = 200; Refresh();
    }
    void OnMore(object s, RoutedEventArgs e) { _limit += 200; Refresh(); }
    void OnFavorite(object s, RoutedEventArgs e)
    {
        if (List.SelectedItem is ChannelRow row) { _store.ToggleFavorite(row.Key); Refresh(); }
    }

    readonly DispatcherTimer _sleep = new();

    void OnSleep(object sender, SelectionChangedEventArgs e)
    {
        _sleep.Stop();
        if (((ComboBox)sender).SelectedItem is ComboBoxItem item &&
            int.TryParse(item.Tag as string, out var minutes) && minutes > 0)
        {
            _sleep.Interval = TimeSpan.FromMinutes(minutes);
            _sleep.Start();
        }
    }

    void OnRewind(object sender, RoutedEventArgs e) => Seek(-10000);
    void OnForward(object sender, RoutedEventArgs e) => Seek(10000);

    void Seek(int offset)
    {
        var player = _engine.Player;
        var length = player.Length;
        var current = player.Time;
        if (!player.IsSeekable || length <= 0 || current < 0)
        {
            Status.Text = "Este conteúdo não permite saltos neste momento.";
            return;
        }
        var target = Math.Clamp(current + offset, 0L, length - 1);
        player.Time = target;
        Status.Text = $"Posição solicitada: {TimeSpan.FromMilliseconds(target):g}";
    }

    void OnPause(object sender, RoutedEventArgs e) => _engine.TogglePause();
    void OnStop(object sender, RoutedEventArgs e) => ShowHome();
    void OnMute(object sender, RoutedEventArgs e) => _engine.Mute = !_engine.Mute;
    void OnQuieter(object sender, RoutedEventArgs e) => _engine.Volume -= 5;
    void OnLouder(object sender, RoutedEventArgs e) => _engine.Volume += 5;
    void OnFull(object sender, RoutedEventArgs e) => FullScreen(true);

    void FullScreen(bool on)
    {
        if (Home.Visibility == Visibility.Visible || on == _full) return;
        _full = on;
        ControlsBar.Visibility = Side.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        SideColumn.Width = new GridLength(on ? 0 : 340);
        WindowState = WindowState.Normal;
        WindowStyle = on ? WindowStyle.None : WindowStyle.SingleBorderWindow;
        if (on) WindowState = WindowState.Maximized;
    }

    void OnKey(object s, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.K && Keyboard.Modifiers == ModifierKeys.Control) { FullScreen(false); Query.Focus(); }
        else if (key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Alt) FullScreen(!_full);
        else if (key == Key.Escape && _full) FullScreen(false);
        else if (Keyboard.FocusedElement is TextBox or ComboBox or ComboBoxItem or Button or CheckBox) return;
        else if (key == Key.Space) _engine.TogglePause();
        else if (key == Key.F) FullScreen(!_full);
        else if (key == Key.M) _engine.Mute = !_engine.Mute;
        else if (key is Key.Up or Key.Down && Keyboard.FocusedElement is not ListBoxItem) _engine.Volume += key == Key.Up ? 5 : -5;
        else return;
        e.Handled = true;
    }
}
