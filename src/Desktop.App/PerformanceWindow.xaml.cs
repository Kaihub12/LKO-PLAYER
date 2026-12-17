using System.Windows;
using Core.Domain;
using Infrastructure;

namespace Desktop.App;

public partial class PerformanceWindow : Window
{
    public PerformanceMode SelectedMode => new(Economy.IsChecked == true,
        BufferMode.SelectedIndex switch { 0 => 500, 2 => 3000, _ => 1500 },
        DecoderMode.SelectedIndex == 1, AutoArtwork.IsChecked == true, HttpArtwork.IsChecked == true, AutoNext.IsChecked == true, AutoUpdate.IsChecked == true);
    public bool ClearCache => Clear.IsChecked == true;
    readonly Infrastructure.PreparedUpdate? _previous = Infrastructure.GithubUpdate.PreviousInstallation();
    public Infrastructure.PreparedUpdate? RollbackRequested { get; private set; }
    public bool UpdateRequested { get; private set; }

    public PerformanceWindow(PerformanceMode current, long cacheBytes, long? diskBytes,
        GithubReleaseStatus? published, bool releaseCheckFailed)
    {
        InitializeComponent();
        UpdateVersion.Text = "Versão em uso: " + GithubUpdate.CurrentVersion;
        UpdatePublished.Text = published is null
            ? releaseCheckFailed ? "Não foi possível conferir a publicação nesta sessão." : "Pacotes do GitHub ainda não consultados nesta sessão."
            : published.LatestPackage is { } latest ? $"Último pacote oficial encontrado: {latest.Version} (ZIP e SHA-256)."
            : "Nenhum pacote oficial completo encontrado no GitHub.";
        if (published?.IncompleteRelease is Version pending)
            UpdatePublished.Text += $"\nA release {pending} ainda não tem ZIP e SHA-256 disponíveis.";

        if (_previous is not null)
        {
            RestoreVersion.Content = "Voltar à versão " + _previous.Key.Split('-')[0];
            RestoreVersion.Visibility = Visibility.Visible;
        }
        AutoNext.IsChecked = current.AutoNextEpisode;
        AutoUpdate.IsChecked = current.CheckForUpdates;
        AutoArtwork.IsChecked = current.AutomaticArtwork;
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LKO_TMDB_READ_TOKEN")))
            TmdbCredit.Visibility = Visibility.Visible;
        HttpArtwork.IsChecked = current.AllowHttpArtwork;
        ArtworkDiagnostics.Text = PosterLoader.Diagnostics;
        Economy.IsChecked = current.Economy;
        Normal.IsChecked = !current.Economy;
        BufferMode.SelectedIndex = current.Playback.NetworkBufferMs switch { 500 => 0, 3000 => 2, _ => 1 };
        DecoderMode.SelectedIndex = current.SoftwareDecoding ? 1 : 0;
        CacheInfo.Text = $"RAM: {cacheBytes / 1048576d:N1} MiB (estimado) · Disco: " +
            (diskBytes is long bytes ? $"{bytes / 1000000d:N1} MB" : "indisponível");
    }

    void OnSave(object sender, RoutedEventArgs e) => DialogResult = true;
    void OnRestoreVersion(object sender, RoutedEventArgs e) { RollbackRequested = _previous; DialogResult = true; }
    void OnUpdate(object sender,RoutedEventArgs e) { UpdateRequested=true; DialogResult=true; }
}
