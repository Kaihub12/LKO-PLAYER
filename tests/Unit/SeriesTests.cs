using System.Text;
using Core.Domain;
using Infrastructure;
using Microsoft.Data.Sqlite;
using Xunit;

public sealed class SeriesTests : IDisposable
{
    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string text) => Encoding.UTF8.GetBytes(text);
        public string Unprotect(byte[] data) => throw new InvalidOperationException("Consulta não deve ler URL.");
    }
    readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    CatalogLibrary Library => new(_folder.FullName, new Protector());
    public void Dispose() => _folder.Delete(true);

    [Theory]
    [InlineData("Série A S01E02", "Série A", 1, 2)]
    [InlineData("Título S1 E1", "Título", 1, 1)]
    [InlineData("Série A - 2x10", "Série A", 2, 10)]
    [InlineData("Série A S00 E01 - Especial", "Série A", 0, 1)]
    [InlineData("Série A S02E100", "Série A", 2, 100)]
    public void Reconhece_numeracao_explicita(string name, string title, int season, int episode)
        => Assert.Equal(new EpisodeIdentity(title, season, episode), SeriesEpisode.Parse(name));

    [Theory]
    [InlineData("Série A")]
    [InlineData("Série A 2025")]
    [InlineData("Série A S01E00")]
    [InlineData("Série A S01E001abc")]
    public void Nao_inventa_temporada_ou_episodio(string name) => Assert.Null(SeriesEpisode.Parse(name));

    [Fact]
    public void Agrupa_por_titulo_e_categoria_ordena_numeros_e_preserva_progresso()
    {
        var store = Library.Open(1);
        store.Replace([new("a","Ação S01E10","Séries",""), new("b","Ação S01E02","Séries",""),
            new("c","Ação S02E01","Séries",""), new("d","Ação S01E02","Séries Dubladas",""),
            new("e","Sem número","Séries",""), new("f","Ação S01E02","Filmes","")]);
        store.ToggleFavorite("b");
        store.SaveProgress("b",new(10000,60000));
        var page = Library.Open(1).ReadSeries("acao","Séries");
        var title = Assert.Single(page.Titles);
        Assert.Equal(3,title.Episodes);
        Assert.Equal(2,title.Seasons);
        Assert.Equal(1,page.Ungrouped);
        Assert.Equal(new[]{1,2},store.ReadSeasons(title));
        var episodes = store.ReadEpisodes(title,1);
        Assert.Equal(new[]{2,10},episodes.Episodes.Select(e=>e.Episode));
        Assert.True(episodes.Episodes[0].Channel.Favorite);
        Assert.Equal(new PlaybackProgress(10000,60000),episodes.Episodes[0].Channel.Progress);
        Assert.Equal(2,store.ReadSeries("ação","").Titles.Count);
        Assert.Empty(Library.Open(2).ReadSeries("","").Titles);
        store.Replace([new("b","Ação S01E02","Séries","")]);
        Assert.Single(store.ReadSeries("","").Titles);
        Assert.Single(store.ReadEpisodes(Assert.Single(store.ReadSeries("","").Titles),1).Episodes);
    }

    [Fact]
    public void Pagina_series_e_episodios_sem_omitir_duplicidades()
    {
        var store = Library.Open(1);
        store.Replace(Enumerable.Range(1,52).Select(i=>new Channel($"a{i}",$"Título {i:D2} S01E01","Séries",""))
            .Concat(Enumerable.Range(1,102).Select(i=>new Channel($"b{i}",$"Longa S01E{i:D3}","Séries",""))));
        var first = store.ReadSeries("Título","");
        Assert.Equal(50,first.Titles.Count);
        Assert.True(first.HasMore);
        Assert.Equal(2,store.ReadSeries("Título","",50).Titles.Count);
        var title = Assert.Single(store.ReadSeries("Longa","").Titles);
        Assert.True(store.ReadEpisodes(title,1).HasMore);
        Assert.Equal(new[]{101,102},store.ReadEpisodes(title,1,100).Episodes.Select(e=>e.Episode));
    }


    [Fact]
    public void Episodios_mantem_empate_de_numero_entre_paginas_e_apenas_metadados_da_categoria()
    {
        var store = Library.Open(1);
        store.Replace(Enumerable.Range(1, 100)
            .Select(i => new Channel($"b{i}", $"Longa S01E{i:D3}", "Séries", ""))
            .Concat([
                new("other-group", "Longa S01E100", "Séries Dubladas", ""),
                new("alternate", "Longa S01E100", "Séries", ""),
                new("next", "Longa S01E101", "Séries", ""),
                new("other-season", "Longa S02E100", "Séries", "")
            ]));
        store.ToggleFavorite("alternate");
        var progress = new PlaybackProgress(15_000, 60_000);
        store.SaveProgress("alternate", progress);

        var title = Assert.Single(store.ReadSeries("Longa", "Séries").Titles);
        var initial = store.ReadEpisodes(title, 1);
        Assert.True(initial.HasMore);
        Assert.Equal("b100", initial.Episodes[^1].Channel.Key);
        var next = store.ReadEpisodes(title, 1, 100);
        Assert.False(next.HasMore);
        Assert.Equal(new[] { "alternate", "next" }, next.Episodes.Select(e => e.Channel.Key));
        Assert.Equal(new[] { 100, 101 }, next.Episodes.Select(e => e.Episode));
        Assert.True(next.Episodes[0].Channel.Favorite);
        Assert.Equal(progress, next.Episodes[0].Channel.Progress);
    }

    [Fact]
    public void Migra_v5_com_nomes_existentes_sem_ler_urls()
    {
        var store = Library.Open(1);
        store.Replace([new("a","A S01E01","Séries","")]);
        using (var db = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource=Path.Combine(_folder.FullName,"catalogo.db"),Pooling=false }.ToString()))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText="DROP TABLE series_episodes; PRAGMA user_version=5";
            cmd.ExecuteNonQuery();
        }
        Assert.Equal("A",Assert.Single(Library.Open(1).ReadSeries("","").Titles).Title);
    }

    [Theory]
    [InlineData(MediaKind.Movie, false)]
    [InlineData(MediaKind.Series, false)]
    [InlineData(MediaKind.Live, true)]
    [InlineData(MediaKind.Unknown, true)]
    public void Epg_apenas_para_conteudos_compativeis(MediaKind kind, bool expected)
        => Assert.Equal(expected, new ChannelRow(1,"k","Nome","",false,Kind:kind).CanShowEpg);
}
