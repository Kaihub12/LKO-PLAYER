using System.Windows;
using System.Windows.Media;
using Infrastructure;

namespace Desktop.App;

public partial class ContentDetailsWindow : Window
{
    public ContentDetailsWindow(ContentDetails details, ImageSource? cover)
    {
        InitializeComponent();
        var row = details.Channel;
        Heading.Text = row.Name;
        Cover.Source = cover;
        Info.Text = string.Join(" · ", new[] { "Filme", row.Group,
            details.Metadata.Year?.ToString() ?? "", row.Favorite ? "Favorito" : "" }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
        Synopsis.Text = details.Metadata.Synopsis.Length == 0
            ? "A lista não fornece uma sinopse para este conteúdo." : details.Metadata.Synopsis;
        if (row.Progress is { } progress)
        {
            Position.Text = "Posição salva: " + progress.TimeLabel;
            PositionBar.Value = progress.Fraction;
            PositionBar.Visibility = Visibility.Visible;
            Watch.Content = "Continuar";
        }
        else Position.Text = "Sem posição salva.";
    }
    void OnWatch(object sender, RoutedEventArgs e) => DialogResult = true;
}
