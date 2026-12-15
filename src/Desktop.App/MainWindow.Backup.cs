using System.Windows;
using Microsoft.Win32;

namespace Desktop.App;

public partial class MainWindow
{
    bool CanBackup() => !_saving && !IsWatching && _epgCancellation is null &&
        Editor.Visibility != Visibility.Visible;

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
            Catalogs.SelectedIndex = Catalogs.Items.Count-1;
            Status.Text = "Backup restaurado como nova lista. As anteriores foram mantidas.";
        }
        catch (Exception) { if (IsLoaded) Status.Text = "Não foi possível restaurar. Confira a integridade, versão e usuário Windows do backup."; }
        finally { _saving = false; if (IsLoaded) Shell.IsEnabled = true; }
    }
}
