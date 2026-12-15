using System.Windows;
using Infrastructure;

namespace Desktop.App;

public partial class EpgSourceWindow : Window
{
    string? _source;
    public bool Remote { get; private set; }

    public bool RememberSource { get; private set; }
    public bool ForgetSource { get; private set; }
    public bool RefreshSource { get; private set; }

    public EpgSourceWindow(bool hasSaved = false)
    {
        InitializeComponent();
        Forget.Visibility = RefreshSaved.Visibility = hasSaved ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnForget(object sender, RoutedEventArgs e)
    {
        ForgetSource = true;
        DialogResult = true;
    }

    void OnRefreshSaved(object sender, RoutedEventArgs e)
    {
        RefreshSource = true;
        DialogResult = true;
    }

    public string TakeSource()
    {
        var source = _source ?? throw new InvalidOperationException();
        _source = null;
        return source;
    }

    void OnFile(object sender, RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Selecionar guia XMLTV autorizado",
            Filter = "Guia XMLTV (*.xml;*.xmltv;*.gz)|*.xml;*.xmltv;*.gz",
            CheckFileExists = true
        };
        if (picker.ShowDialog(this) != true) return;
        _source = picker.FileName;
        Remote = false;
        Address.Clear();
        DialogResult = true;
    }

    void OnAddress(object sender, RoutedEventArgs e)
    {
        var source = Address.Password.Trim();
        if (!EpgSourceLoader.IsRemote(source))
        {
            Feedback.Text = "Informe um endereço HTTP ou HTTPS válido, sem usuário/senha embutidos ou fragmento.";
            return;
        }
        _source = source;
        Remote = true;
        RememberSource = Remember.IsChecked == true;
        Address.Clear();
        DialogResult = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        Address.Clear();
        base.OnClosed(e);
    }
}
