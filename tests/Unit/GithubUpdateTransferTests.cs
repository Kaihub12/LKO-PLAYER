using Infrastructure;
using Xunit;

public sealed class GithubUpdateTransferTests
{
    sealed class Capture : IProgress<UpdateDownloadProgress>
    {
        public List<UpdateDownloadProgress> Values { get; }=[];
        public void Report(UpdateDownloadProgress value) => Values.Add(value);
    }

    [Theory]
    [InlineData(130000)]
    [InlineData(null)]
    public async Task Informa_inicio_e_total_real_sem_inventar_tamanho(int? size)
    {
        var capture=new Capture();
        using var input=new MemoryStream(new byte[130000]);
        using var output=new MemoryStream();
        await GithubUpdate.CopyPackageAsync(input,output,size,capture,CancellationToken.None);
        Assert.Equal(input.ToArray(),output.ToArray());
        Assert.Collection(capture.Values,
            initial=>Assert.Equal(new UpdateDownloadProgress(0,size),initial),
            last=>Assert.Equal(new UpdateDownloadProgress(130000,size),last));
    }

    [Theory]
    [InlineData(3,2)]
    [InlineData(3,4)]
    [InlineData(0,null)]
    [InlineData(3,0)]
    public async Task Rejeita_pacote_vazio_ou_com_tamanho_divergente(int inputLength,int? advertised)
    {
        var capture=new Capture();
        using var input=new MemoryStream(new byte[inputLength]);
        using var output=new MemoryStream();
        await Assert.ThrowsAsync<InvalidDataException>(()=>
            GithubUpdate.CopyPackageAsync(input,output,advertised,capture,CancellationToken.None));
        Assert.DoesNotContain(capture.Values,evt=>evt.IsVerifying || evt.BytesReceived>0);
    }

    [Fact]
    public async Task Download_cancelado_nao_reporta_inicio()
    {
        var capture=new Capture();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>
            GithubUpdate.CopyPackageAsync(Stream.Null,Stream.Null,null,capture,new CancellationToken(true)));
        Assert.Empty(capture.Values);
    }
}
