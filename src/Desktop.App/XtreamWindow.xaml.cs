using System.Windows;
using System.Net;
using System.Net.Http;
using Core.Domain;
using Infrastructure;

namespace Desktop.App;

public partial class XtreamWindow : Window
{
    string? _location;
    CancellationTokenSource? _probe;
    public bool Remember => RememberSource.IsChecked==true;
    public XtreamWindow(bool preferNative=false,bool remember=false)
    {
        InitializeComponent();
        NativeApi.IsChecked=preferNative;
        RememberSource.IsChecked=remember;
        Loaded += (_, _) => Server.Focus();
        Closed += (_, _) => { _probe?.Cancel(); Secret.Clear(); Username.Clear(); Server.Clear(); };
        Server.TextChanged += (_, _) => ResetProbe();
        Username.TextChanged += (_, _) => ResetProbe();
        Secret.PasswordChanged += (_, _) => ResetProbe();
        AllowHttp.Checked += (_, _) => ResetProbe();
        AllowHttp.Unchecked += (_, _) => ResetProbe();
    }

    public string? TakeLocation()
    {
        var result = _location;
        _location = null;
        return result;
    }

    void ResetProbe()
    {
        _probe?.Cancel();
        AccountSummary.Text="Conexão ainda não testada.";
    }

    async void OnTestConnection(object sender,RoutedEventArgs e)
    {
        if(_probe is not null) return;
        using var cancel=new CancellationTokenSource();
        _probe=cancel;
        TestConnection.IsEnabled=ImportButton.IsEnabled=false;
        Feedback.Text="";
        AccountSummary.Text="Consultando a conta Xtream…";
        try
        {
            var api=XtreamApiSource.CreateLocation(Server.Text,Username.Text,Secret.Password,AllowHttp.IsChecked==true);
            var result=await XtreamApiSource.CheckAccountAsync(api,AllowHttp.IsChecked==true,cancel.Token);
            if(!IsLoaded || cancel.IsCancellationRequested) return;
            string expiry=result.ExpiresAt?.ToLocalTime().ToString("dd/MM/yyyy HH:mm") ?? "Não informado";
            string active=result.ActiveConnections?.ToString() ?? "—";
            string max=result.MaxConnections?.ToString() ?? "—";
            AccountSummary.Text=$"Acesso: {(result.Authorized ? "autorizado" : "recusado")} · {result.Status}\nValidade: {expiry}\nConexões: {active} / {max}";
            if(result.Trial==true) AccountSummary.Text+="\nConta de teste";
        }
        catch(OperationCanceledException) when(cancel.IsCancellationRequested) { }
        catch(OperationCanceledException) { if(IsLoaded) AccountSummary.Text="Tempo limite de conexão excedido."; }
        catch(HttpRequestException ex)
        {
            if(IsLoaded) AccountSummary.Text=ex.StatusCode switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden=>"Acesso recusado pelo servidor.",
                HttpStatusCode.NotFound=>"Endpoint Xtream não encontrado.",
                _=>"Servidor indisponível ou falha de rede."
            };
        }
        catch(FormatException ex) { if(IsLoaded) AccountSummary.Text=ex.Message; }
        catch(Exception) { if(IsLoaded) AccountSummary.Text="Resposta Xtream inválida ou indisponível."; }
        finally
        {
            _probe=null;
            if(IsLoaded) TestConnection.IsEnabled=ImportButton.IsEnabled=true;
        }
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
