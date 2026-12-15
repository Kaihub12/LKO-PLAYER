using System.Windows;
using System.Windows.Controls;
using Core.Domain;
using Infrastructure;

namespace Desktop.App;

public partial class EpgWindow : Window
{
    const int PageSize = 100;
    readonly ChannelStore _store;
    readonly ChannelRow _channel;
    DateTimeOffset _start;
    int _offset;
    int _sequence;
    bool _closed;
    bool _hasMore;
    bool _busy;

    public EpgWindow(ChannelStore store, ChannelRow channel)
    {
        _store = store;
        _channel = channel;
        _start = Anchor(DateTimeOffset.UtcNow);
        InitializeComponent();
        ChannelTitle.Text = channel.Name;
        Loaded += (_, _) => Refresh();
        Closed += (_, _) => { _closed = true; ++_sequence; };
    }

    // A janela avança em tempo real (UTC); a apresentação usa o fuso local,
    // com deslocamento explícito para distinguir horários repetidos no horário de verão.
    static DateTimeOffset Anchor(DateTimeOffset now)
    {
        var utc = now.UtcDateTime;
        return new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour, 0, 0, TimeSpan.Zero);
    }
    static string Local(DateTimeOffset instant) => instant.ToLocalTime().ToString("dd/MM HH:mm zzz");

    void OnEarlier(object sender, RoutedEventArgs e) => Move(-6);
    void OnLater(object sender, RoutedEventArgs e) => Move(6);
    void Move(int hours)
    {
        _start = _start.AddHours(hours);
        _offset = 0;
        Refresh();
    }
    void OnNow(object sender, RoutedEventArgs e)
    {
        _start = Anchor(DateTimeOffset.UtcNow);
        _offset = 0;
        Refresh();
    }
    void OnPreviousPage(object sender, RoutedEventArgs e)
    {
        if (_busy || _offset == 0) return;
        _offset -= PageSize;
        Refresh();
    }
    void OnNextPage(object sender, RoutedEventArgs e)
    {
        if (_busy || !_hasMore) return;
        _offset += PageSize;
        Refresh();
    }

    void OnProgramme(object sender, SelectionChangedEventArgs e)
    {
        Description.Text = Schedule.SelectedItem is ProgrammeRow row
            ? (string.IsNullOrWhiteSpace(row.Description) ? "Sem descrição fornecida." : row.Description)
            : "";
    }

    async void Refresh()
    {
        var seq = ++_sequence;
        var start = _start;
        var offset = _offset;
        var now = DateTimeOffset.UtcNow;
        var end = start.AddHours(6);
        _busy = true;
        _hasMore = false;
        PreviousPage.IsEnabled = NextPage.IsEnabled = false;
        Earlier.IsEnabled = start > Anchor(now).AddHours(-24);
        Later.IsEnabled = end < Anchor(now).AddDays(7);
        Period.Text = $"{Local(start)} — {Local(end)}";
        Feedback.Text = "Carregando…";
        NowNext.Text = "";
        Schedule.ItemsSource = null;
        Description.Text = "";
        try
        {
            var (page, lookup) = await Task.Run(() =>
                (_store.ReadEpgPage(_channel.TvgId, _channel.Name, start, end, offset, PageSize),
                 _store.LookupEpg(_channel.TvgId, _channel.Name, now)));
            if (_closed || seq != _sequence) return;
            if (!page.HasGuide)
                Feedback.Text = "Importe um arquivo XMLTV para esta lista.";
            else if (page.Match.Status == EpgMatchStatus.Ambiguous)
                Feedback.Text = "Vínculo ambíguo. Revise os identificadores do guia.";
            else if (page.Match.Status != EpgMatchStatus.Matched)
                Feedback.Text = "Canal sem associação no guia.";
            else
            {
                NowNext.Text = $"Agora: {Titles(lookup.Schedule.Current)}\nA seguir: {Titles(lookup.Schedule.Next)}";
                Schedule.ItemsSource = page.Programmes.Select(p =>
                    new ProgrammeRow(Local(p.StartsUtc), Local(p.EndsUtc), p.Title, p.Description)).ToArray();
                Feedback.Text = page.Programmes.Count == 0 ? "Sem programação neste período."
                    : $"{offset + 1:N0}–{offset + page.Programmes.Count:N0} programas";
                _hasMore = page.HasMore;
            }
        }
        catch (Exception)
        {
            if (!_closed && seq == _sequence) Feedback.Text = "Não foi possível consultar a programação.";
        }
        finally
        {
            if (!_closed && seq == _sequence)
            {
                _busy = false;
                PreviousPage.IsEnabled = offset > 0;
                NextPage.IsEnabled = _hasMore;
            }
        }
    }

    static string Titles(IReadOnlyList<EpgProgramme> programmes) => programmes.Count == 0
        ? "Sem informações" : string.Join(" / ", programmes.Take(3).Select(p => p.Title))
            + (programmes.Count > 3 ? $" (+{programmes.Count - 3})" : "");
    public sealed record ProgrammeRow(string Start, string End, string Title, string Description);
}
