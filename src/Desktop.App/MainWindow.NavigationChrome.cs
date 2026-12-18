using System.Windows;
using System.Windows.Controls;

namespace Desktop.App;

public partial class MainWindow
{
    // Os destinos principais fecham o menu secundário; selecionar texto ou usar a busca não muda a lista.
    void OnPrimaryNavigationClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is Button) MoreMenu.IsExpanded = false;
    }
}
