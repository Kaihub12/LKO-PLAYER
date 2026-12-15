using System.Windows;
using Core.Domain;

namespace Desktop.App;

public partial class PerformanceWindow : Window
{
    public PerformanceMode SelectedMode => new(Economy.IsChecked == true);
    public bool ClearCache => Clear.IsChecked == true;

    public PerformanceWindow(PerformanceMode current, long cacheBytes, long? diskBytes)
    {
        InitializeComponent();
        Economy.IsChecked = current.Economy;
        Normal.IsChecked = !current.Economy;
        CacheInfo.Text = $"RAM: {cacheBytes / 1048576d:N1} MiB (estimado) · Disco: " +
            (diskBytes is long bytes ? $"{bytes / 1000000d:N1} MB" : "indisponível");
    }

    void OnSave(object sender, RoutedEventArgs e) => DialogResult = true;
}
