using System.Windows;
using Core.Domain;
using Infrastructure;

namespace Desktop.App;

public partial class XtreamWindow : Window
{
    string? _location;
    public XtreamWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => Server.Focus();
        Closed += (_, _) => { Secret.Clear(); Username.Clear(); Server.Clear(); };
    }

    public string? TakeLocation()
    {
        var result = _location;
        _location = null;
        return result;
    }

    void OnImport(object sender, RoutedEventArgs e)
    {
        try
        {
            _location = NativeApi.IsChecked == true
                ? XtreamApiSource.CreateLocation(Server.Text, Username.Text, Secret.Password, AllowHttp.IsChecked == true)
                : XtreamPlaylist.Create(Server.Text, Username.Text, Secret.Password, AllowHttp.IsChecked == true);
            DialogResult = true;
        }
        catch (FormatException ex) { Feedback.Text = ex.Message; }
        catch (Exception) { Feedback.Text = "Não foi possível preparar a fonte."; }
    }
}
