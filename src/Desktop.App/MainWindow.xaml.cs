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
    readonly ChannelStore _store;
    readonly LibVlcEngine _engine = new();
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    int _limit = 200, _seq;
    bool _ready, _full;

    public MainWindow()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IptvDesktop");
        Directory.CreateDirectory(folder);
        _store = new ChannelStore(Path.Combine(folder, "catalogo.db"), new Dpapi());
        InitializeComponent();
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
        Closed += (_, _) => { Video.MediaPlayer = null; _engine.Dispose(); };
        PreviewKeyDown += OnKey;
        LoadGroups();
    }

    void LoadGroups()
    {
        _ready = false;
        Groups.ItemsSource = _store.Groups().Prepend(AllGroups).ToList();
        Groups.SelectedIndex = 0;
        _ready = true;
        Refresh();
    }

    // A consulta roda fora da thread da interface; só o resultado mais recente é exibido.
    async void Refresh()
    {
        if (!_ready) return;
        var seq = ++_seq;
        var (text, limit) = (Query.Text, _limit);
        var group = Groups.SelectedItem as string is { } g && g != AllGroups ? g : "";
        var (fav, recent) = (OnlyFavorites.IsChecked == true, OnlyRecent.IsChecked == true);
        try
        {
            var rows = await Task.Run(() => _store.Search(text, group, fav, limit, recent));
            if (seq == _seq) List.ItemsSource = rows;
        }
        catch (Exception ex) { if (seq == _seq) Status.Text = $"Falha na pesquisa ({ex.GetType().Name})."; }
    }

    async void OnImport(object sender, RoutedEventArgs e)
    {
        Import.IsEnabled = false;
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
        catch (Exception ex) { Status.Text = $"Falha ao importar ({ex.GetType().Name}). O catálogo anterior foi mantido."; }
        finally { Import.IsEnabled = true; }
    }

    void Play()
    {
        if (List.SelectedItem is not ChannelRow row) return;
        _engine.Open(new Uri(_store.Url(row.Id)));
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

    void FullScreen(bool on)
    {
        _full = on;
        Side.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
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
        else if (Keyboard.FocusedElement is TextBox or ComboBox or ComboBoxItem or Button or CheckBox) return;
        else if (key == Key.Space) _engine.TogglePause();
        else if (key == Key.F) FullScreen(!_full);
        else if (key == Key.Escape && _full) FullScreen(false);
        else if (key == Key.M) _engine.Mute = !_engine.Mute;
        else if (key is Key.Up or Key.Down && Keyboard.FocusedElement is not ListBoxItem) _engine.Volume += key == Key.Up ? 5 : -5;
        else return;
        e.Handled = true;
    }
}
