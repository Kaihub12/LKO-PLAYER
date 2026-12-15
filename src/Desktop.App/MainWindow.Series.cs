using System.Windows;
using Infrastructure;

namespace Desktop.App;

public partial class MainWindow
{
    void OnBrowseSeries(object sender, RoutedEventArgs e)
    {
        if (IsWatching || _saving) return;
        var store = _store;
        var group = Groups.SelectedIndex > 0 ? Groups.SelectedItem as string ?? "" : "";
        var browser = new SeriesWindow(store, Query.Text, group) { Owner = this };
        _epgDialog = true;
        try
        {
            if (browser.ShowDialog() == true && ReferenceEquals(store, _store) && browser.SelectedEpisode is { } row)
                Play(row);
        }
        finally { _epgDialog = false; }
    }
}
