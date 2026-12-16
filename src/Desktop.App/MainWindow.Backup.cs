using System.Windows;
using Microsoft.Win32;

namespace Desktop.App;

public partial class MainWindow
{
    bool CanBackup() => !_saving && !IsWatching && _epgCancellation is null &&
        Editor.Visibility != Visibility.Visible;

    async void OnBackupLibrary(object sender,RoutedEventArgs e)
    {
        if(!CanBackup()) return;
        var dialog=new SaveFileDialog { Title="Backup completo",Filter="Biblioteca LKO (*.lkolib)|*.lkolib",
            DefaultExt=".lkolib",AddExtension=true,FileName=$"LKO-biblioteca-{DateTime.Now:yyyyMMdd-HHmmss}.lkolib" };
        if(dialog.ShowDialog(this)!=true || !CanBackup()) return;
        _saving=true; Shell.IsEnabled=false; CancelArtwork();
        Status.Text="Criando backup de todas as listas…";
        try
        {
            await Task.Run(()=>_library.BackupAll(dialog.FileName));
            if(IsLoaded) Status.Text="Backup completo criado. Guarde em local privado.";
        }
        catch(Exception) { if(IsLoaded) Status.Text="Falha no backup completo. Verifique espaço e destino novo."; }
        finally { _saving=false; if(IsLoaded) { Shell.IsEnabled=true; SchedulePosterScan(); } }
    }

    async void OnRestoreLibrary(object sender,RoutedEventArgs e)
    {
        if(!CanBackup()) return;
        var dialog=new OpenFileDialog {Title="Restaurar biblioteca própria",Filter="Biblioteca LKO (*.lkolib)|*.lkolib",CheckFileExists=true};
        if(dialog.ShowDialog(this)!=true || !CanBackup()) return;
        if(MessageBox.Show(this,"Restaurar todas as listas como novas, sem substituir as atuais? Use apenas arquivo próprio do mesmo usuário Windows.",
            "Restaurar biblioteca",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
        _saving=true; Shell.IsEnabled=false; CancelArtwork();
        Status.Text="Validando todas as listas…";
        try
        {
            var result=await Task.Run(()=>_library.RestoreAllAsNew(dialog.FileName));
            if(!IsLoaded) return;
            foreach(int number in result.Numbers) AddCatalog(number);
            if (!await ActivateCatalogAsync(result.Numbers[^1])) return;
            Status.Text=$"{result.Numbers.Count} listas restauradas. Originais preservadas.";
            if(MessageBox.Show(this,"Aplicar também as preferências de desempenho do backup? As permissões atuais de rede serão mantidas.",
                "Restaurar preferências",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)
            {
                try
                {
                    var mode=result.Preferences with {AutomaticArtwork=_performance.AutomaticArtwork,AllowHttpArtwork=_performance.AllowHttpArtwork};
                    Infrastructure.PerformanceSettings.Save(_settingsFolder,mode);
                    CancelArtwork(); PosterLoader.ClearCache(false); ClearPosterGallery();
                    _performance=mode; ApplyPerformanceMode(); ShowHome();
                }
                catch(Exception) { Status.Text="Listas restauradas; não foi possível aplicar as preferências."; }
            }
        }
        catch(Exception) { if(IsLoaded) Status.Text="Falha na restauração. Confira o arquivo, espaço e usuário Windows."; }
        finally { _saving=false; if(IsLoaded) { Shell.IsEnabled=true; SchedulePosterScan(); } }
    }

    async void OnBackupList(object sender,RoutedEventArgs e)
    {
        if (!CanBackup()) return;
        var dialog = new SaveFileDialog
        {
            Title = "Backup da lista ativa", Filter = "Backup LKO (*.lkobak)|*.lkobak",
            DefaultExt = ".lkobak", AddExtension = true, OverwritePrompt = true,
            FileName = $"LKO-lista-{_active}-{DateTime.Now:yyyyMMdd-HHmmss}.lkobak"
        };
        if (dialog.ShowDialog(this) != true || !CanBackup()) return;
        var number = _active;
        _saving = true; Shell.IsEnabled = false;
        Status.Text = "Criando backup local…";
        try
        {
            await Task.Run(() => _library.Backup(number,dialog.FileName));
            if (IsLoaded) Status.Text = "Backup criado. Guarde em local privado; a restauração usa o mesmo usuário Windows.";
        }
        catch (Exception) { if (IsLoaded) Status.Text = "Não foi possível criar o backup. Escolha um arquivo novo fora da pasta de dados."; }
        finally { _saving = false; if (IsLoaded) Shell.IsEnabled = true; }
    }

    async void OnRestoreList(object sender,RoutedEventArgs e)
    {
        if (!CanBackup()) return;
        var dialog = new OpenFileDialog
        {
            Title = "Restaurar backup próprio", Filter = "Backup LKO (*.lkobak)|*.lkobak",
            CheckFileExists = true, Multiselect = false
        };
        if (dialog.ShowDialog(this) != true || !CanBackup()) return;
        if (MessageBox.Show(this,"Restaurar um backup próprio e confiável como nova lista? Nenhuma lista existente será substituída. A proteção das fontes depende do mesmo usuário Windows.",
            "Restaurar lista",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No) != MessageBoxResult.Yes) return;
        if (!CanBackup()) return;
        _saving = true; Shell.IsEnabled = false;
        Status.Text = "Validando backup…";
        try
        {
            var number = await Task.Run(() => _library.RestoreAsNew(dialog.FileName));
            if (!IsLoaded) return;
            AddCatalog(number);
            if (!await ActivateCatalogAsync(number)) return;
            Status.Text = "Backup restaurado como nova lista. As anteriores foram mantidas.";
        }
        catch (Exception) { if (IsLoaded) Status.Text = "Não foi possível restaurar. Confira a integridade, versão e usuário Windows do backup."; }
        finally { _saving = false; if (IsLoaded) Shell.IsEnabled = true; }
    }
}
