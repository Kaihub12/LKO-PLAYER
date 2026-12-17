using System.Text;
using Core.Domain;
using Infrastructure;
using Microsoft.Data.Sqlite;
using Xunit;

public sealed class EpgStoreTests : IDisposable
{
    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string text) => Encoding.UTF8.GetBytes(text);
        public string Unprotect(byte[] data) => Encoding.UTF8.GetString(data);
    }
    readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    CatalogLibrary Library => new(_folder.FullName, new Protector());
    static readonly DateTimeOffset Now = new(2026, 12, 15, 15, 30, 0, TimeSpan.Zero);
    const string Xml = """
        <tv>
          <channel id="a"><display-name>Canal Ação</display-name></channel>
          <channel id="b"><display-name>Nome</display-name></channel>
          <channel id="c"><display-name>Nome</display-name></channel>
          <channel id="dup"><display-name>Duplicado</display-name></channel><channel id="dup"/>
          <programme channel="a" start="20261215150000" stop="20261215160000"><title>Agora</title></programme>
          <programme channel="a" start="20261215160000" stop="20261215170000"><title>Depois</title></programme>
          <programme channel="a" start="20261210000000" stop="20261210010000"><title>Antigo</title></programme>
          <programme channel="a" start="20261225000000" stop="20261225010000"><title>Futuro</title></programme>
        </tv>
        """;
    static EpgGuide Guide(string xml = Xml)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return XmlTvParser.Parse(stream);
    }
    public void Dispose() => _folder.Delete(true);

    [Theory]
    [InlineData(true, "nenhum no período aceito")]
    [InlineData(false, "não trouxe programas utilizáveis")]
    public void Diagnostica_conteudo_do_guia_sem_perder_guia_canais_ou_favoritos(bool outside, string expected)
    {
        var store = Library.Open(1);
        store.Replace([new Channel("k", "Nome", "TV", "", "a", MediaKind.Live)]);
        store.ToggleFavorite("k");
        store.ReplaceEpg(Guide(), Now);
        var invalid = outside
            ? Xml.Replace("202612", "202512")
            : Xml.Replace("programme channel=", "programme missing-channel=");
        var error = Assert.Throws<FormatException>(() => store.ReplaceEpg(Guide(invalid), Now));
        Assert.Contains(expected, EpgSourceLoader.Describe(error));
        var reopened = Library.Open(1);
        Assert.Equal("Agora", Assert.Single(reopened.LookupEpg("a", "Nome", Now).Schedule.Current).Title);
        Assert.Equal("k", Assert.Single(reopened.Search("Nome", "", true, 10)).Key);
    }

    [Fact]
    public void Preserva_id_m3u_sem_mudar_chave_historica_e_reabre()
    {
        var store = Library.Open(1);
        var channels = M3uParser.Parse(new StringReader("#EXTM3U\n#EXTINF:-1 tvg-id=\"a\" group-title=\"TV\",Nome\nhttps://example.test/a"));
        var channel = Assert.Single(channels);
        Assert.Equal("a|Nome|TV", channel.Key);
        Assert.Equal("a", channel.TvgId);
        store.Replace(channels);
        store.RecordPlayed(channel.Key);
        var reopened = Library.Open(1);
        Assert.Equal("a", Assert.Single(reopened.Search("", "", false, 10)).TvgId);
        Assert.Equal("a", reopened.Summary().LastPlayed?.TvgId);
    }

    [Fact]
    public void Retem_janela_e_consulta_apos_reabrir_sem_misturar_listas()
    {
        var store = Library.Open(1);
        store.ReplaceEpg(Guide(), Now);
        var reopened = Library.Open(1);
        var result = reopened.LookupEpg("a", "Nome", Now);
        Assert.True(result.HasGuide);
        Assert.Equal("Agora", Assert.Single(result.Schedule.Current).Title);
        Assert.Equal("Depois", Assert.Single(result.Schedule.Next).Title);
        Assert.Empty(reopened.LookupEpg("a", "", Now.AddDays(8)).Schedule.Next);
        Assert.False(Library.Open(2).LookupEpg("a", "", Now).HasGuide);
        Assert.Equal(new EpgImportResult(5, 2, 0, 2), reopened.ReplaceEpg(Guide(), Now));
    }

    [Fact]
    public void Nomes_ambiguos_e_ids_duplicados_nao_escolhem_arbitrariamente()
    {
        var store = Library.Open(1);
        store.ReplaceEpg(Guide(), Now);
        Assert.Equal(EpgMatchStatus.Ambiguous, store.LookupEpg(null, "Nome", Now).Match.Status);
        Assert.Equal(EpgMatchStatus.Ambiguous, store.LookupEpg("dup", null, Now).Match.Status);
        Assert.Equal(EpgMatchStatus.Ambiguous, store.LookupEpg(null, "Duplicado", Now).Match.Status);
        Assert.Equal(new EpgMatch(EpgMatchStatus.Matched, "a"), store.LookupEpg(null, " CANAL  ACAO ", Now).Match);
        Assert.Equal(EpgMatchStatus.NotFound, store.LookupEpg("errado", "Canal Ação", Now).Match.Status);
    }

    [Fact]
    public void Importacao_vazia_cancelada_e_falha_sql_preservam_guia()
    {
        var store = Library.Open(1);
        store.ReplaceEpg(Guide(), Now);
        Assert.Throws<FormatException>(() => store.ReplaceEpg(Guide("<tv/>"), Now));
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => store.ReplaceEpg(Guide(), Now, cancel.Token));
        using (var db = new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource = Path.Combine(_folder.FullName, "catalogo.db"), Pooling = false }.ToString()))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "CREATE TRIGGER fail_insert BEFORE INSERT ON epg_programmes BEGIN SELECT RAISE(ABORT, 'teste'); END";
            command.ExecuteNonQuery();
        }
        Assert.Throws<SqliteException>(() => store.ReplaceEpg(Guide(Xml.Replace("Agora", "Novo")), Now));
        Assert.Equal("Agora", Assert.Single(store.LookupEpg("a", "", Now).Schedule.Current).Title);
    }

    [Fact]
    public void Migra_v2_preservando_catalogo_favoritos_historico_e_progresso()
    {
        using (var db = new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource = Path.Combine(_folder.FullName, "catalogo.db"), Pooling = false }.ToString()))
        {
            db.Open();
            using var c = db.CreateCommand();
            c.CommandText = """
                CREATE TABLE channels(id INTEGER PRIMARY KEY, key TEXT, name TEXT, grp TEXT, url BLOB);
                CREATE TABLE favorites(key TEXT PRIMARY KEY);
                CREATE TABLE history(key TEXT PRIMARY KEY, played_at INTEGER);
                CREATE TABLE progress(key TEXT PRIMARY KEY, position_ms INTEGER, duration_ms INTEGER);
                CREATE VIRTUAL TABLE search USING fts5(name,grp);
                INSERT INTO channels VALUES(1,'a','Canal Ação','TV',X'61');
                INSERT INTO search(rowid,name,grp) VALUES(1,'Canal Ação','TV');
                INSERT INTO favorites VALUES('a');
                INSERT INTO history VALUES('a',1);
                INSERT INTO progress VALUES('a',10000,60000);
                PRAGMA user_version=2;
                """;
            c.ExecuteNonQuery();
        }
        var store = Library.Open(1);
        var row = Assert.Single(store.Search("Canal", "", true, 10, recents: true));
        Assert.Equal("", row.TvgId);
        Assert.Equal(new PlaybackProgress(10000,60000), row.Progress);
        Assert.Equal("a", store.Url(row.Id));
        store.ReplaceEpg(Guide(), Now);
        Assert.Equal("Agora", Assert.Single(store.LookupEpg(row.TvgId, row.Name, Now).Schedule.Current).Title);
        Assert.Equal(row, Library.Open(1).Summary().LastPlayed);
    }

    [Fact]
    public void Excluir_lista_apaga_seu_guia_e_mantem_o_da_outra()
    {
        var one = Library.Open(1);
        var two = Library.Open(2);
        one.ReplaceEpg(Guide(), Now);
        two.ReplaceEpg(Guide(Xml.Replace("Agora", "Outro")), Now);
        Assert.Equal(2, Library.Delete(1));
        Assert.Equal("Outro", Assert.Single(Library.Open(2).LookupEpg("a", "", Now).Schedule.Current).Title);
        Assert.False(Library.Open(1).LookupEpg("a", "", Now).HasGuide);
    }

    [Fact]
    public void Grade_inclui_programa_em_andamento_e_exclui_limites_exatos()
    {
        var store = Library.Open(1);
        store.ReplaceEpg(Guide(), Now);
        var page = store.ReadEpgPage("a", "", Now, Now.AddMinutes(30));
        Assert.Equal("Agora", Assert.Single(page.Programmes).Title);
        Assert.False(page.HasMore);
        var after = store.ReadEpgPage("a", "", Now.AddMinutes(30), Now.AddHours(2));
        Assert.Equal("Depois", Assert.Single(after.Programmes).Title);
        Assert.Empty(store.ReadEpgPage("a", "", Now.AddHours(2), Now.AddHours(3)).Programmes);
    }

    [Fact]
    public void Grade_pagina_ordenada_sem_perder_registros_e_preserva_ambiguidades()
    {
        var store = Library.Open(1);
        var xml = Xml.Replace("</tv>", """
            <programme channel="a" start="20261215150000" stop="20261215160000"><title>A</title></programme>
            <programme channel="a" start="20261215150000" stop="20261215160000"><title>Z</title></programme>
            </tv>
            """);
        store.ReplaceEpg(Guide(xml), Now);
        var first = store.ReadEpgPage("", "CANAL ACAO", Now, Now.AddHours(2), limit: 2);
        Assert.Equal(new[] { "A", "Agora" }, first.Programmes.Select(p => p.Title));
        Assert.True(first.HasMore);
        var second = store.ReadEpgPage("a", "", Now, Now.AddHours(2), offset: 2, limit: 2);
        Assert.Equal(new[] { "Z", "Depois" }, second.Programmes.Select(p => p.Title));
        Assert.False(second.HasMore);
        var ambiguous = store.ReadEpgPage("", "Nome", Now, Now.AddHours(1));
        Assert.True(ambiguous.HasGuide);
        Assert.Equal(EpgMatchStatus.Ambiguous, ambiguous.Match.Status);
        Assert.Empty(ambiguous.Programmes);
        Assert.False(Library.Open(2).ReadEpgPage("a", "", Now, Now.AddHours(1)).HasGuide);
    }

    [Fact]
    public void Grade_valida_limites_da_consulta()
    {
        var store = Library.Open(1);
        Assert.Throws<ArgumentOutOfRangeException>(() => store.ReadEpgPage("a", "", Now, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => store.ReadEpgPage("a", "", Now, Now.AddDays(2)));
        Assert.Throws<ArgumentOutOfRangeException>(() => store.ReadEpgPage("a", "", Now, Now.AddHours(1), offset: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => store.ReadEpgPage("a", "", Now, Now.AddHours(1), limit: 101));
    }

    [Fact]
    public void Grade_multicanal_filtra_pagina_e_mantem_vinculos()
    {
        var store = Library.Open(1);
        store.Replace(Enumerable.Range(1, 22).Select(i => new Channel($"k{i}", $"Canal {i}", "TV", "", "a"))
            .Append(new Channel("amb", "Nome", "TV", ""))
            .Append(new Channel("out", "Outro", "Filmes", "", "a")));
        store.ReplaceEpg(Guide(), Now);
        var first = store.ReadEpgGrid("", "TV", false, Now, Now.AddHours(2));
        Assert.True(first.HasGuide);
        Assert.True(first.HasMore);
        Assert.Equal(20, first.Channels.Count);
        Assert.All(first.Channels, c => Assert.Equal(2, c.Programmes.Count));
        var second = store.ReadEpgGrid("", "TV", false, Now, Now.AddHours(2), offset: 20);
        Assert.False(second.HasMore);
        Assert.Equal(3, second.Channels.Count);
        Assert.Equal(EpgMatchStatus.Ambiguous, second.Channels[2].Match.Status);
        Assert.Empty(second.Channels[2].Programmes);
        store.ToggleFavorite("k2");
        Assert.Equal("k2", Assert.Single(store.ReadEpgGrid("Canal", "", true, Now, Now.AddHours(2)).Channels).Channel.Key);
        Assert.False(Library.Open(2).ReadEpgGrid("", "", false, Now, Now.AddHours(1)).HasGuide);
    }

    [Fact]
    public void Guia_exclui_vod_mesmo_quando_tem_tvg_id()
    {
        var store=Library.Open(1);
        store.Replace([new("tv","Canal","TV","","a",MediaKind.Live),
            new("movie","Filme","Filmes","","a",MediaKind.Movie),
            new("episode","Série S01E01","Séries","","a",MediaKind.Series)]);
        store.ReplaceEpg(Guide(),Now);
        Assert.Equal(new[]{"TV"},store.EpgGroups());
        Assert.Equal("tv",Assert.Single(store.ReadEpgGrid("","",false,Now,Now.AddHours(2)).Channels).Channel.Key);
        Assert.Empty(store.ReadEpgGrid("","Filmes",false,Now,Now.AddHours(2)).Channels);
    }

    [Fact]
    public void Grade_multicanal_limita_programas_por_canal_e_respeita_cancelamento()
    {
        var store = Library.Open(1);
        store.Replace([new("a", "Canal Ação", "TV", "", "a")]);
        var programmes = string.Concat(Enumerable.Range(0, 55).Select(i =>
            $"<programme channel=\"a\" start=\"20261215150000\" stop=\"20261215160000\"><title>P{i:D2}</title></programme>"));
        store.ReplaceEpg(Guide(Xml.Replace("</tv>", programmes + "</tv>")), Now);
        var row = Assert.Single(store.ReadEpgGrid("", "", false, Now, Now.AddHours(1)).Channels);
        Assert.True(row.Truncated);
        Assert.Equal(50, row.Programmes.Count);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => store.ReadEpgGrid("", "", false, Now, Now.AddHours(1), token: cancel.Token));
        Assert.Throws<ArgumentOutOfRangeException>(() => store.ReadEpgGrid("", "", false, Now, Now.AddHours(7)));
    }

    [Fact]
    public void Linha_do_tempo_recorta_intervalo_e_separa_sobreposicoes()
    {
        EpgProgramme P(string name, int start, int end) =>
            new("a", Now.AddMinutes(start), Now.AddMinutes(end), name, "");
        var blocks = EpgTimeline.Layout([P("antes", -10, 30), P("sobreposto", 15, 45),
            P("seguinte", 30, 90), P("fora", 60, 90)], Now, Now.AddHours(1));
        Assert.Equal(3, blocks.Count);
        Assert.Equal(0d, blocks[0].Left);
        Assert.Equal(0.5, blocks[0].Width);
        Assert.Equal(1, blocks[1].Lane);
        Assert.Equal(0, blocks[2].Lane);
        Assert.Equal(0.5, blocks[2].Left);
        Assert.Equal(0.5, blocks[2].Width);
    }
}
