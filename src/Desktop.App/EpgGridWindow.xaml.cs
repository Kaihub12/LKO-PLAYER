using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Core.Domain;
using Infrastructure;

namespace Desktop.App;

public partial class EpgGridWindow : Window
{
    const double LabelWidth = 190, TimeWidth = 720, LaneHeight = 38;
    readonly ChannelStore _store;
    DateTimeOffset _start = Anchor(DateTimeOffset.UtcNow);
    int _offset, _sequence;
    bool _closed, _more, _busy;
    CancellationTokenSource? _query;
    string _text = "", _group = "";
    bool _favorites;
    public ChannelRow? SelectedChannel { get; private set; }

    public EpgGridWindow(ChannelStore store, string label)
    {
        _store = store;
        InitializeComponent();
        Heading.Text = "Guia de TV — " + label;
        Category.ItemsSource = new[] { "Todas as categorias" };
        Category.SelectedIndex = 0;
        Loaded += async (_, _) =>
        {
            try
            {
                var groups = await Task.Run(_store.EpgGroups);
                if (_closed) return;
                Category.ItemsSource = groups.Prepend("Todas as categorias").ToList();
                Category.SelectedIndex = 0;
            }
            catch (Exception) { if (!_closed) Feedback.Text = "Categorias indisponíveis."; }
            if (!_closed) Refresh();
        };
        Closed += (_, _) => { _closed = true; ++_sequence; _query?.Cancel(); };
    }

    static DateTimeOffset Anchor(DateTimeOffset now)
    {
        var u = now.UtcDateTime;
        return new(u.Year, u.Month, u.Day, u.Hour, 0, 0, TimeSpan.Zero);
    }
    static string Local(DateTimeOffset value) => value.ToLocalTime().ToString("dd/MM HH:mm zzz");
    void OnSearchKey(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) OnFilter(sender, e); }
    void OnFilter(object sender, RoutedEventArgs e)
    {
        _text = SearchText.Text.Trim();
        _group = Category.SelectedIndex > 0 ? Category.SelectedItem as string ?? "" : "";
        _favorites = Favorites.IsChecked == true;
        _offset = 0;
        Refresh();
    }
    void OnEarlier(object sender, RoutedEventArgs e) { _start = _start.AddHours(-3); Refresh(); }
    void OnLater(object sender, RoutedEventArgs e) { _start = _start.AddHours(3); Refresh(); }
    void OnNow(object sender, RoutedEventArgs e) { _start = Anchor(DateTimeOffset.UtcNow); Refresh(); }
    void OnPrevious(object sender, RoutedEventArgs e)
    {
        if (_busy || _offset == 0) return;
        _offset -= ChannelStore.EpgGridPageSize;
        Refresh();
    }
    void OnNext(object sender, RoutedEventArgs e)
    {
        if (_busy || !_more) return;
        _offset += ChannelStore.EpgGridPageSize;
        Refresh();
    }

    async void Refresh()
    {
        var seq = ++_sequence;
        _query?.Cancel();
        using var cancellation = new CancellationTokenSource();
        _query = cancellation;
        var start = _start;
        var end = start.AddHours(3);
        var offset = _offset;
        var text = _text;
        var group = _group;
        var favorites = _favorites;
        _busy = true;
        _more = false;
        PreviousPage.IsEnabled = NextPage.IsEnabled = false;
        var anchor = Anchor(DateTimeOffset.UtcNow);
        Earlier.IsEnabled = start > anchor.AddHours(-24);
        Later.IsEnabled = end < anchor.AddDays(7);
        Period.Text = $"{Local(start)} — {Local(end)}";
        Feedback.Text = "Carregando…";
        Timeline.Children.Clear();
        Details.Text = "";
        try
        {
            var result = await Task.Run(() => _store.ReadEpgGrid(text, group, favorites,
                start, end, offset, cancellation.Token), cancellation.Token);
            if (_closed || seq != _sequence) return;
            DrawHeader(start);
            foreach (var row in result.Channels) DrawChannel(row, start, end);
            _more = result.HasMore;
            Feedback.Text = !result.HasGuide ? "Importe um guia XMLTV para esta lista."
                : result.Channels.Count == 0 ? "Nenhum canal encontrado."
                : $"Canais {offset + 1:N0}–{offset + result.Channels.Count:N0}";
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            if (!_closed && seq == _sequence) Feedback.Text = "Não foi possível carregar o guia.";
        }
        finally
        {
            if (!_closed && seq == _sequence)
            {
                _query = null;
                _busy = false;
                PreviousPage.IsEnabled = offset > 0;
                NextPage.IsEnabled = _more;
            }
        }
    }

    static Brush BrushOf(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
    static TextBlock Label(string value) => new()
    {
        Text = value, Foreground = BrushOf("#F5F3FF"), TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center
    };

    void DrawHeader(DateTimeOffset start)
    {
        var row = new DockPanel { Width = LabelWidth + TimeWidth, Height = 34 };
        var label = Label("CANAL");
        label.Width = LabelWidth;
        DockPanel.SetDock(label, Dock.Left);
        row.Children.Add(label);
        var clock = new Canvas { Width = TimeWidth, Height = 34 };
        for (int i = 0; i < 6; i++)
        {
            var time = Label(start.AddMinutes(i * 30).ToLocalTime().ToString("HH:mm"));
            Canvas.SetLeft(time, i * TimeWidth / 6 + 3);
            Canvas.SetTop(time, 9);
            clock.Children.Add(time);
        }
        row.Children.Add(clock);
        Timeline.Children.Add(row);
    }

    void DrawChannel(EpgGridChannel row, DateTimeOffset start, DateTimeOffset end)
    {
        var blocks = EpgTimeline.Layout(row.Programmes, start, end);
        var height = Math.Max(1, blocks.Select(b => b.Lane + 1).DefaultIfEmpty(0).Max()) * LaneHeight + 4;
        var panel = new DockPanel { Width = LabelWidth + TimeWidth, Height = height, Margin = new(0,0,0,2) };
        var channel = new Button
        {
            Content=Label("▶  "+row.Channel.Label), Width=LabelWidth, ToolTip="Assistir: "+row.Channel.Name,
            Padding=new(6,0,8,0), HorizontalContentAlignment=HorizontalAlignment.Stretch,
            Style=(Style)FindResource("Ghost")
        };
        System.Windows.Automation.AutomationProperties.SetName(channel,"Assistir "+row.Channel.Name);
        channel.Click += (_,_) => { SelectedChannel=row.Channel; DialogResult=true; };
        DockPanel.SetDock(channel, Dock.Left);
        panel.Children.Add(channel);
        var canvas = new Canvas { Width = TimeWidth, Height = height, Background = BrushOf("#1C1429"), ClipToBounds = true };
        if (blocks.Count == 0)
        {
            var empty = Label(row.Match.Status == EpgMatchStatus.Ambiguous ? "Associação ambígua"
                : row.Match.Status != EpgMatchStatus.Matched ? "Sem associação" : "Sem programação no período");
            Canvas.SetLeft(empty, 8);
            Canvas.SetTop(empty, 10);
            canvas.Children.Add(empty);
        }
        foreach (var block in blocks)
        {
            var p = block.Programme;
            var title = Label(p.Title);
            var button = new Button
            {
                Content = title, Width = Math.Max(0.5, block.Width * TimeWidth - 1),
                Height = LaneHeight - 3, Padding = new(3,0,3,0), MinWidth = 0,
                Background = BrushOf(p.StartsUtc <= DateTimeOffset.UtcNow && p.EndsUtc > DateTimeOffset.UtcNow ? "#4C327A" : "#241A33"),
                ToolTip = $"{p.Title}\n{Local(p.StartsUtc)} — {Local(p.EndsUtc)}"
            };
            System.Windows.Automation.AutomationProperties.SetName(button, $"{row.Channel.Name}: {p.Title}, {Local(p.StartsUtc)}");
            button.Click += (_, _) => Details.Text = $"{row.Channel.Name} · {p.Title}\n{Local(p.StartsUtc)} — {Local(p.EndsUtc)}\n"
                + (string.IsNullOrWhiteSpace(p.Description) ? "Sem descrição fornecida." : p.Description);
            Canvas.SetLeft(button, block.Left * TimeWidth);
            Canvas.SetTop(button, block.Lane * LaneHeight + 2);
            canvas.Children.Add(button);
        }
        if (row.Truncated) channel.ToolTip = row.Channel.Name + " — limite de 50 programas na grade; use o EPG individual para consultar os demais.";
        panel.Children.Add(canvas);
        Timeline.Children.Add(panel);
    }
}
