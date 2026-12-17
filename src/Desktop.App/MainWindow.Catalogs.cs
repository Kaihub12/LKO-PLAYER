using System.Windows;
using System.Windows.Controls;
using Infrastructure;
using Core.Domain;

namespace Desktop.App;

public partial class MainWindow
{
    enum EditorMode { Import, Rename, Delete }
    EditorMode _mode;
    bool _saving, _refreshSaved, _sectionPicker;
    MediaKind? _refreshSection;
    int _sourceView;
    CancellationTokenSource? _importCancellation;
    string? _xtreamSource;
    string ActiveName => _library.Label(_active);

    void AddCatalog(int number) =>
        Catalogs.Items.Add(new ComboBoxItem { Content = _library.Label(number), Tag = number });

    async void OnNewCatalog(object sender, RoutedEventArgs e)
    {
        if (!_saving && await ActivateCatalogAsync(null)) OpenEditor(false);
    }

    async void OnCatalog(object sender, SelectionChangedEventArgs e)
    {
        if (_saving || Catalogs.SelectedItem is not ComboBoxItem { Tag: int number } || number == _active) return;
        await ActivateCatalogAsync(number);
    }

    // Criação, seleção e restauração compartilham a abertura. A lista ativa
    // continua válida se o SQLite não conseguir abrir a nova base.
    async Task<bool> ActivateCatalogAsync(int? requested)
    {
        var saving = _saving;
        var enabled = Shell.IsEnabled;
        _saving = true;
        Shell.IsEnabled = false;
        Status.Text = "Abrindo lista…";
        try
        {
            var next = await Task.Run(() =>
            {
                int number = requested ?? checked(_library.Numbers().Max() + 1);
                return (number, store: _library.Open(number));
            });
            if (!IsLoaded) return false;
            if (requested is null) AddCatalog(next.number);
            _epgCancellation?.Cancel();
            _store = next.store;
            _active = next.number;
            Catalogs.SelectedItem = Catalogs.Items.Cast<ComboBoxItem>().First(i => (int)i.Tag == _active);
            LoadGroups();
            return true;
        }
        catch (Exception)
        {
            if (IsLoaded)
            {
                Catalogs.SelectedItem = Catalogs.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (int)i.Tag == _active);
                Status.Text = requested is null ? "Não foi possível criar uma lista." : "Não foi possível abrir a lista selecionada.";
            }
            return false;
        }
        finally
        {
            _saving = saving;
            Shell.IsEnabled = enabled;
        }
    }

    async void OnDiagnose(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        var number = _active;
        var store = _store;
        button.IsEnabled = false;
        try
        {
            var result = await Task.Run(store.Diagnose);
            if (!IsLoaded || !ReferenceEquals(store, _store) || _saving) return;
            var health = result.Healthy ? "OK" : "Falha na verificação";
            MessageBox.Show(this, $"""
                Canais: {result.Channels}
                Categorias: {result.Groups}
                Integridade do banco SQLite: {health}
                .NET: {Environment.Version}
                Sistema: {Environment.OSVersion.VersionString}
                """, $"Diagnóstico da Lista {number}", MessageBoxButton.OK,
                result.Healthy ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        catch (Exception)
        {
            if (ReferenceEquals(store, _store) && !_saving)
                Status.Text = $"Não foi possível verificar a Lista {number}.";
        }
        finally { button.IsEnabled = true; }
    }

    void OnClearHistory(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, $"Apagar o histórico e as posições salvas da Lista {_active}? Os favoritos serão mantidos.",
            "Limpar histórico", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            var count = _store.ClearHistory();
            // Impede que o vídeo em reprodução recrie a posição apagada.
            _progressKey = null;
            Refresh();
            Status.Text = count == 0 ? "Histórico já vazio." : "Histórico apagado.";
        }
        catch (Exception) { Status.Text = "Não foi possível limpar o histórico."; }
    }

    void OnRename(object sender, RoutedEventArgs e) => OpenEditor(true);
    void OnImportPanel(object sender, RoutedEventArgs e) => OpenEditor(false);

    void OpenEditor(bool rename, bool quickRefresh = false)
    {
        if (_epgCancellation is not null)
        {
            Status.Text = "Conclua ou cancele a importação EPG antes de editar a lista.";
            return;
        }
        if (_saving) return;
        _mode = rename ? EditorMode.Rename : EditorMode.Import;
        _refreshSaved = false;
        RememberCatalogSource.IsChecked = false;
        SavedSourcePanel.Visibility = rename ? Visibility.Collapsed : Visibility.Visible;
        RefreshSections.Visibility = Visibility.Collapsed;
        _sectionPicker = false;
        EntryFields.Visibility = ConfirmEdit.Visibility = RememberPanel.Visibility = ForgetSavedList.Visibility = Visibility.Visible;
        DeleteList.Visibility = rename ? Visibility.Visible : Visibility.Collapsed;
        ConfirmEdit.ClearValue(BackgroundProperty);
        Shell.IsEnabled = false;
        Editor.Visibility = Visibility.Visible;
        Browse.Visibility = Xtream.Visibility = rename ? Visibility.Collapsed : Visibility.Visible;
        _xtreamSource = null;
        EditorTitle.Text = rename ? "Gerenciar lista" : "Importar lista";
        EditorHelp.Text = rename
            ? $"Renomeie “{ActiveName}” ou exclua a lista. Use até 40 caracteres e não inclua dados de acesso."
            : $"Cole o link, escolha um arquivo M3U ou conecte via Xtream. A importação substitui os canais de “{ActiveName}” e mantém seus favoritos.";
        EditorFeedback.Text = "";
        ConfirmEdit.Content = rename ? "Salvar" : "Importar";
        Source.MaxLength = rename ? 40 : 0;
        Source.Text = rename ? _library.CustomName(_active) ?? "" : "";
        Source.Focus();
        Source.SelectAll();
        if (!rename) ShowSavedSourceState(quickRefresh);
    }

    async void ShowSavedSourceState(bool quickRefresh = false)
    {
        var store = _store;
        int view = ++_sourceView;
        bool Current() => view == _sourceView && IsLoaded && !_saving && ReferenceEquals(store,_store)
            && Editor.IsVisible && _mode == EditorMode.Import;
        RefreshSections.Visibility = Visibility.Collapsed;
        RefreshSavedList.IsEnabled = ForgetSavedList.IsEnabled = false;
        SavedSourceInfo.Text = "Consultando fonte lembrada…";
        try
        {
            var source = await Task.Run(store.ReadSavedCatalogSource);
            if (!Current()) return;
            if (source is null)
            {
                if (_sectionPicker) { CloseEditor(); Status.Text = "A fonte desta lista foi esquecida."; return; }
                SavedSourceInfo.Text = "Nenhuma fonte lembrada nesta lista.";
                return;
            }
            bool native = XtreamApiSource.IsLocation(source.Location);
            RefreshSavedList.IsEnabled = ForgetSavedList.IsEnabled = true;
            RefreshSavedList.Content = native ? "Atualizar tudo" : "Atualizar fonte lembrada";
            SavedSourceInfo.Text = $"Fonte protegida lembrada. Última atualização: {source.UpdatedAt.ToLocalTime():dd/MM/yyyy HH:mm}.";
            if (native)
            {
                RefreshSections.Visibility = Visibility.Visible;
                if (quickRefresh)
                {
                    _sectionPicker = true;
                    EntryFields.Visibility = ConfirmEdit.Visibility = RememberPanel.Visibility = ForgetSavedList.Visibility = Visibility.Collapsed;
                    EditorTitle.Text = "Atualizar lista";
                    EditorHelp.Text = "Escolha TV ao vivo, filmes, séries ou toda a lista Xtream.";
                    RefreshSavedList.Focus();
                }
            }
            else if (_sectionPicker) { CloseEditor(); Status.Text = "A fonte da lista mudou. Abra a lista novamente."; }
            else if (quickRefresh) RequestRefresh(null);
        }
        catch (Exception)
        {
            if (!Current()) return;
            SavedSourceInfo.Text = "Fonte indisponível. Você pode esquecer a fonte e importar outra.";
            ForgetSavedList.IsEnabled = true;
        }
    }

    void OnRefreshCatalogQuick(object sender,RoutedEventArgs e)
    {
        if (!_saving && _epgCancellation is null && !IsWatching) OpenEditor(false, quickRefresh:true);
    }

    void OnRefreshSavedList(object sender, RoutedEventArgs e) => RequestRefresh(null);
    void OnRefreshSection(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<MediaKind>(tag, out var kind))
            RequestRefresh(kind);
    }

    void RequestRefresh(MediaKind? section)
    {
        if (_saving || _mode != EditorMode.Import) return;
        var target = section switch
        {
            MediaKind.Live => "somente TV ao vivo", MediaKind.Movie => "somente filmes",
            MediaKind.Series => "somente séries", _ => "toda a lista"
        };
        if (MessageBox.Show(this, $"Atualizar {target} usando a fonte lembrada? Se a resposta estiver vazia ou falhar, a lista será mantida.",
            "Atualizar lista", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        _refreshSaved = true;
        _refreshSection = section;
        OnConfirmEdit(RefreshSavedList,new RoutedEventArgs());
    }

    async void OnForgetSavedList(object sender, RoutedEventArgs e)
    {
        if (_saving || _mode != EditorMode.Import) return;
        if (MessageBox.Show(this, "Remover somente a fonte lembrada? Os conteúdos, favoritos e histórico permanecem.",
            "Esquecer fonte", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        _saving = true;
        RefreshSavedList.IsEnabled = ForgetSavedList.IsEnabled = ConfirmEdit.IsEnabled = CancelEdit.IsEnabled = Browse.IsEnabled = false;
        var store = _store;
        try
        {
            await Task.Run(store.ForgetCatalogSource);
            if (IsLoaded && ReferenceEquals(store, _store)) EditorFeedback.Text = "Fonte esquecida. Catálogo mantido.";
        }
        catch (Exception) { if (IsLoaded) EditorFeedback.Text = "Não foi possível esquecer a fonte."; }
        finally
        {
            _saving = false;
            if (IsLoaded)
            {
                ConfirmEdit.IsEnabled = CancelEdit.IsEnabled = Browse.IsEnabled = true;
                ShowSavedSourceState(_sectionPicker);
            }
        }
    }

    void OnRequestDelete(object sender, RoutedEventArgs e)
    {
        if (_mode != EditorMode.Rename || _saving) return;
        _mode = EditorMode.Delete;
        SavedSourcePanel.Visibility = Visibility.Collapsed;
        EntryFields.Visibility = DeleteList.Visibility = Visibility.Collapsed;
        EditorTitle.Text = "Excluir lista?";
        EditorHelp.Text = $"Você vai apagar “{ActiveName}”, incluindo canais, programação EPG, favoritos e histórico. "
            + "O arquivo M3U original será mantido. Esta ação não pode ser desfeita."
            + (Catalogs.Items.Count == 1 ? " Uma Lista 1 vazia ficará disponível." : "");
        EditorFeedback.Text = "";
        ConfirmEdit.Content = "Excluir lista";
        ConfirmEdit.Background = System.Windows.Media.Brushes.LightCoral;
        CancelEdit.Focus();
    }

    async Task DeleteActiveAsync()
    {
        int target = _active;
        _saving = true;
        CancelEdit.IsEnabled = ConfirmEdit.IsEnabled = false;
        EditorFeedback.Text = "Excluindo lista…";
        InvalidateSearch();
        bool deleted = false;
        try
        {
            var next = await Task.Run(() => _library.Delete(target));
            deleted = true;
            if (!IsLoaded) return;
            var opened = await Task.Run(() => (store: _library.Open(next), numbers: _library.Numbers()));
            if (!IsLoaded) return;
            _store = opened.store;
            _active = next;
            Catalogs.Items.Clear();
            foreach (var number in opened.numbers) AddCatalog(number);
            Catalogs.SelectedIndex = 0;
            CloseEditor();
            LoadGroups();
            Status.Text = "Lista excluída.";
        }
        catch (Exception) when (!deleted)
        {
            EditorFeedback.Text = "Não foi possível excluir. Verifique se as listas estão acessíveis e feche outras janelas do player.";
        }
        catch (Exception)
        {
            MessageBox.Show(this, "Lista excluída. Não foi possível abrir a próxima lista. Reinicie o aplicativo.",
                "Biblioteca indisponível", MessageBoxButton.OK, MessageBoxImage.Error);
            Close();
        }
        finally
        {
            _saving = false;
            CancelEdit.IsEnabled = ConfirmEdit.IsEnabled = true;
            if (!deleted && IsLoaded) CancelEdit.Focus();
        }
    }

    void OnCancelEdit(object sender, RoutedEventArgs e)
    {
        if (_importCancellation is not null)
        {
            _importCancellation.Cancel();
            ImportPhase.Text = "Cancelando…";
            ImportPercent.Text = "";
            ImportBar.IsIndeterminate = true;
            ImportDetail.Text = "Desfazendo alterações ainda não confirmadas.";
            CancelEdit.IsEnabled = false;
            return;
        }
        if (!_saving) CloseEditor();
    }

    void CloseEditor()
    {
        ++_sourceView;
        Source.Clear();
        _xtreamSource = null;
        RememberCatalogSource.IsChecked = false;
        SavedSourcePanel.Visibility = Visibility.Collapsed;
        _refreshSaved = false;
        Shell.IsEnabled = true;
        Editor.Visibility = Visibility.Collapsed;
        Catalogs.Focus();
    }

    async void OnXtream(object sender, RoutedEventArgs e)
    {
        if (_saving || _mode != EditorMode.Import) return;
        var store=_store;
        bool empty;
        try { empty=(await Task.Run(store.Summary)).Channels==0; }
        catch(Exception) { EditorFeedback.Text="Não foi possível consultar a lista."; return; }
        if(!IsLoaded || _saving || !Editor.IsVisible || !ReferenceEquals(store,_store)) return;
        var dialog = new XtreamWindow(empty,RememberCatalogSource.IsChecked==true) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        _xtreamSource = dialog.TakeLocation();
        if (_xtreamSource is null) return;
        if(!empty && XtreamApiSource.IsLocation(_xtreamSource))
        {
            var previous=await Task.Run(store.ReadSavedCatalogSource);
            if(previous is null || !XtreamApiSource.IsLocation(previous.Location))
            {
                _xtreamSource=null;
                EditorFeedback.Text="Para mudar de M3U para API nativa, use Nova lista. A lista atual foi mantida.";
                return;
            }
        }
        RememberCatalogSource.IsChecked=dialog.Remember;
        Source.Clear();
        OnConfirmEdit(sender, e);
    }

    void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Selecionar lista de canais",
            Filter = "Listas M3U e M3U8 (*.m3u, *.m3u8)|*.m3u;*.m3u8|Todos os arquivos (*.*)|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true) return;
        if (Editor.Visibility != Visibility.Visible) OpenEditor(false);
        Source.Text = dialog.FileName;
        EditorFeedback.Text = "";
        ConfirmEdit.Focus();
    }

    async void OnConfirmEdit(object sender, RoutedEventArgs e)
    {
        if (_saving) return;
        if (_mode == EditorMode.Delete)
        {
            await DeleteActiveAsync();
            return;
        }
        if (_mode == EditorMode.Rename)
        {
            try
            {
                _library.Rename(_active, Source.Text);
                ((ComboBoxItem)Catalogs.SelectedItem).Content = ActiveName;
                CloseEditor();
                if (Home.Visibility == Visibility.Visible) ShowHome();
            }
            catch (ArgumentException) { EditorFeedback.Text = "Informe um nome com até 40 caracteres, sem endereço."; }
            catch (Exception) { EditorFeedback.Text = "Não foi possível salvar o nome."; }
            return;
        }

        var xtreamSource = _xtreamSource;
        _xtreamSource = null;
        var refresh = _refreshSaved;
        var section = refresh ? _refreshSection : null;
        _refreshSection = null;
        _refreshSaved = false;
        bool remember = refresh || RememberCatalogSource.IsChecked == true;
        _saving = true;
        SavedSourcePanel.Visibility = Visibility.Collapsed;
        Browse.IsEnabled = ConfirmEdit.IsEnabled = Source.IsEnabled = false;
        CancelEdit.Content = "Cancelar importação";
        using var cancellation = new CancellationTokenSource();
        _importCancellation = cancellation;
        EditorFeedback.Text = "";
        EntryFields.Visibility = Visibility.Collapsed;
        ConfirmEdit.Visibility = Visibility.Collapsed;
        ImportPanel.Visibility = Visibility.Visible;
        ImportPhase.Text = "Conectando à fonte…";
        ImportItems.Text = "0 itens";
        ImportBytes.Text = "";
        ImportPercent.Text = "";
        ImportDetail.Text = "Aguardando resposta ou abertura do arquivo.";
        ImportBar.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, null);
        ImportBar.Value = 0;
        ImportBar.IsIndeterminate = true;
        bool finalizing = false;
        bool IsCurrent() => ReferenceEquals(_importCancellation, cancellation) && !cancellation.IsCancellationRequested && IsLoaded;
        try
        {
            var store = _store;
            var source = refresh
                ? (await Task.Run(store.ReadSavedCatalogSource, cancellation.Token))?.Location
                    ?? throw new FormatException("Nenhuma fonte lembrada. Importe a lista novamente.")
                : xtreamSource ?? Source.Text.Trim();
            // Não preencher o campo visual com a fonte lembrada.
            if (!Core.Domain.M3uParser.IsAllowed(source) && !source.Contains("://") && !string.IsNullOrWhiteSpace(source))
            {
                try { source = System.IO.Path.GetFullPath(source); }
                catch (Exception) { throw new FormatException("Caminho local inválido."); }
            }
            // Não migrar chaves M3U de listas existentes: histórico e favoritos
            // referem-se às chaves antigas. Nessas listas o índice de capas é reparado à parte.
            if (!refresh && xtreamSource is null && remember && XtreamApiSource.TryPlaylistLocation(source) is { } nativeSource &&
                (await Task.Run(store.Summary,cancellation.Token)).Channels == 0)
            {
                source = nativeSource;
                ImportPhase.Text = "Link Xtream reconhecido; importando catálogo básico…";
            }
            // Progress captura a thread da interface. O contador é atualizado desde o primeiro item, sem fila por item.
            var progress = new Progress<long>(count =>
            {
                if (IsCurrent() && !finalizing) ImportItems.Text = CountLabel(count, "item processado", "itens processados");
            });
            var bytes = new Progress<ImportReadProgress>(read =>
            {
                if (!IsCurrent() || finalizing) return;
                ImportPhase.Text = "Importando conteúdos";
                ImportDetail.Text = "Lendo a lista e organizando os itens no banco de dados.";
                ImportBytes.Text = read.TotalBytes is > 0
                    ? $"{read.Bytes / 1048576d:N1} / {read.TotalBytes.Value / 1048576d:N1} MiB"
                    : $"{read.Bytes / 1048576d:N1} MiB";
                if (read.Percent is double percent)
                {
                    ImportBar.IsIndeterminate = false;
                    double target = Math.Min(percent, 99);
                    ImportPercent.Text = $"{target:0}% da leitura";
                    if (_performance.Animate)
                        ImportBar.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty,
                            new System.Windows.Media.Animation.DoubleAnimation(target, TimeSpan.FromMilliseconds(180)));
                    else ImportBar.Value = target;
                }
                else
                {
                    ImportPercent.Text = "";
                    ImportBar.IsIndeterminate = true;
                }
            });
            var finish = new Progress<long>(n =>
            {
                if (!IsCurrent()) return;
                finalizing = true;
                ImportItems.Text = CountLabel(n, "item processado", "itens processados");
                ImportPhase.Text = "Finalizando biblioteca";
                ImportPercent.Text = "";
                ImportBar.IsIndeterminate = true;
                ImportDetail.Text = "Preparando o índice de busca e conferindo as posições salvas.";
            });
            var phase = new Progress<string>(message =>
            {
                if (!IsCurrent() || finalizing) return;
                ImportPhase.Text = message;
                ImportDetail.Text = "Consultando a API Xtream e organizando os conteúdos.";
            });
            var count = await Task.Run(() => section is { } kind
                ? store.RefreshXtreamSectionAsync(kind,source,cancellation.Token,progress,finish,phase)
                : store.ReplaceAsync(
                    XtreamApiSource.IsLocation(source) ? XtreamApiSource.StreamAsync(source,cancellation.Token,phase:phase,deferredSeries:remember) :
                    SourceLoader.StreamAsync(source, cancellation.Token, bytes),
                cancellation.Token, progress, finish, remember ? source : null, importSource: source), cancellation.Token);
            if (!IsLoaded) return;
            CloseEditor();
            OfferArtworkAfterImport(source);
            LoadGroups();
            Status.Text = refresh ? CountLabel(count,"item atualizado.","itens atualizados.")
                : CountLabel(count,"item importado.","itens importados.");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { EditorFeedback.Text = "Importação cancelada. A lista anterior foi mantida."; }
        catch (FormatException ex) { EditorFeedback.Text = ex.Message; }
        catch (Exception ex) { EditorFeedback.Text = ImportError.Describe(ex); }
        finally
        {
            _importCancellation = null;
            ImportPanel.Visibility = Visibility.Collapsed;
            ImportBar.IsIndeterminate = false;
            ImportBar.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, null);
            EntryFields.Visibility = ConfirmEdit.Visibility = _sectionPicker ? Visibility.Collapsed : Visibility.Visible;
            CancelEdit.Content = "Cancelar";
            Browse.IsEnabled = ConfirmEdit.IsEnabled = CancelEdit.IsEnabled = Source.IsEnabled = true;
            _saving = false;
            if (IsLoaded) SchedulePosterScan();
            if (IsLoaded && Editor.Visibility == Visibility.Visible && _mode == EditorMode.Import)
            {
                SavedSourcePanel.Visibility = Visibility.Visible;
                ShowSavedSourceState(_sectionPicker);
            }
        }
    }
}
