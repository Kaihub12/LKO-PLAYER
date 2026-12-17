using Core.Domain;
using Xunit;

public sealed class M3uAttributeV39Tests
{
    [Fact]
    public void Preserva_aspas_atributos_soltos_duplicados_e_limite_do_titulo()
    {
        using var reader = new StringReader("""
            #EXTM3U
            #EXTINF:-1 tvg-id='first' TVG-ID = "  último  " group-title='Filmes, Brasil' tvg-type = movie tvg-description="Sinopse = com, vírgula" tvg-year=2025, Filme tvg-id=nao_e_atributo
            https://example.test/other/1
            #EXTINF:-1 group-title= tvg-name='Nome alternativo' tvg-logo="" tvg-cover='https://example.test/capa?a=b&c=d',
            https://example.test/other/2
            """);
        var rows = M3uParser.Parse(reader);
        Assert.Equal(2, rows.Count);
        Assert.Equal("Filme tvg-id=nao_e_atributo", rows[0].Name);
        Assert.Equal("Filmes, Brasil", rows[0].Group);
        Assert.Equal("último", rows[0].TvgId);
        Assert.Equal("  último  |Filme tvg-id=nao_e_atributo|Filmes, Brasil", rows[0].Key);
        Assert.Equal(MediaKind.Movie, rows[0].Kind);
        Assert.Equal(new ContentMetadata("Sinopse = com, vírgula", 2025), rows[0].Metadata);
        Assert.Equal("Nome alternativo", rows[1].Name);
        Assert.Equal("", rows[1].Group);
        Assert.Equal("https://example.test/capa?a=b&c=d", rows[1].Artwork);
    }

    [Fact]
    public async Task Preserva_separadores_unicode_e_partes_internas_dos_valores()
    {
        async IAsyncEnumerable<string> Lines()
        {
            await Task.CompletedTask;
            yield return "#EXTINF:-1\u00a0tvg-name=\u2003'Ação' group-title=TV tvg-description='  Duas = partes  ',   ";
            yield return "https://example.test/live/1";
            yield return "#EXTINF:-1 tvg-id='quoted' tvg-name=Canal";
            yield return "https://example.test/live/2";
        }
        var entries = await M3uParser.ParseAsync(Lines());
        Assert.Equal("Ação", entries[0].Name);
        Assert.Equal("Duas = partes", entries[0].Metadata?.Synopsis);
        Assert.Equal("Canal", entries[1].Name);
        Assert.Equal("quoted", entries[1].TvgId);
    }
}
