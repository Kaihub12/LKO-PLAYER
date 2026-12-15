using System.Windows;
using Core.Domain;

namespace Desktop.App;

public partial class PerformanceWindow : Window
{
    public PerformanceMode SelectedMode => new(Economy.IsChecked == true);
    public bool ClearCache => Clear.IsChecked == true;

    public PerformanceWindow(PerformanceMode current, long cacheBytes)
    {
        InitializeComponent();
        Economy.IsChecked = current.Economy;
        Normal.IsChecked = !current.Economy;
        CacheInfo.Text = $"Cache em memória: {cacheBytes / 1048576d:N1} MiB (estimado)";
    }

    void OnSave(object sender, RoutedEventArgs e) => DialogResult = true;
}
