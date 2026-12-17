using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class SeriesResumeTests : IDisposable
{
    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string _) => [1];
        public string Unprotect(byte[] _) => throw new InvalidOperationException("Retomar não deve consultar a fonte.");
    }
    readonly DirectoryInfo _folder=Directory.CreateTempSubdirectory();
    CatalogLibrary Library=>new(_folder.FullName,new Protector());
    public void Dispose()=>_folder.Delete(true);
    static void Mark(ChannelStore store,string key,int ms)
    { store.RecordPlayed(key); store.SaveProgress(key,new PlaybackProgress(ms,60000)); }
    static Channel Ep(string id,string name,string group="Séries")=>new(id,name,group,"",Kind:MediaKind.Series);

    [Fact]
    public void Retoma_episodio_exato_fora_da_primeira_temporada_e_da_prateleira_global()
    {
        var store=Library.Open(1);
        store.Replace(new[]{Ep("a1","A S01E01"),Ep("a2","A S02E04"),Ep("hom","A S02E04","Séries Dubladas")}
            .Concat(Enumerable.Range(1,14).Select(i=>Ep("b"+i,$"B S01E{i:D2}"))));
        Mark(store,"a1",10000); Mark(store,"a2",27777); Mark(store,"hom",45000);
        foreach(var i in Enumerable.Range(1,14)) Mark(store,"b"+i,30000);
        var series=new SeriesTitle("A","Séries",2,2);
        Assert.DoesNotContain(store.ReadContinueWatching(),r=>r.Key=="a2");
        var target=Assert.IsType<EpisodeRow>(store.ReadSeriesResume(series));
        Assert.Equal((2,4,"a2",27777L),(target.Season,target.Episode,target.Channel.Key,target.Channel.Progress!.PositionMs));
        var other=Library.Open(2);
        other.Replace([Ep("a2","A S02E04")]);
        Assert.Null(other.ReadSeriesResume(series));
        Mark(other,"a2",19000);
        Assert.Equal(19000L,other.ReadSeriesResume(series)!.Channel.Progress!.PositionMs);
        store.SaveProgress("a2",null); // Concluído: não reabrir do começo como se fosse retomada.
        Assert.Equal("a1",store.ReadSeriesResume(series)?.Channel.Key);
    }

    [Fact]
    public void Reimportacao_com_id_reutilizado_ou_chave_ambigua_nao_redireciona_a_retomada()
    {
        var store=Library.Open(1);
        var first=Ep("a1","A S01E01"); var followed=Ep("a2","A S01E09");
        var other=Ep("other","A S01E09","Outra");
        store.Replace([first,followed,other]); Mark(store,"a2",22000);
        var title=new SeriesTitle("A","Séries",2,1);
        long oldId=store.ReadSeriesResume(title)!.Channel.Id;
        store.Replace([followed,other,first]);
        var refreshed=store.ReadSeriesResume(title)!.Channel;
        Assert.NotEqual(oldId,refreshed.Id); Assert.Equal("a2",refreshed.Key);
        Assert.Equal(22000L,refreshed.Progress!.PositionMs);
        store.Replace([followed,followed with {Name="A S01E10"},first,other]);
        Assert.Null(store.ReadSeriesResume(title));
    }

    [Fact]
    public async Task Dois_ids_xtream_com_mesmo_titulo_e_grupo_nao_oferecem_atalho_ambiguo()
    {
        var store=Library.Open(1);
        async IAsyncEnumerable<Channel> Records()
        {
            await Task.Yield();
            yield return Ep("xtream|series-index|7","A");
            yield return Ep("xtream|series-index|9","A");
            yield return Ep("x","A S02E04");
        }
        var source=XtreamApiSource.CreateLocation("https://example.test","fixture","fixture");
        await store.ReplaceAsync(Records(),rememberedSource:source);
        Mark(store,"x",12000);
        Assert.Null(store.ReadSeriesResume(new SeriesTitle("A","Séries",1,1)));
    }
}
