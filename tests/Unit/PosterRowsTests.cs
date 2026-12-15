using Core.Domain;
using Xunit;

public sealed class PosterRowsTests
{
    [Theory]
    [InlineData(0,1)]
    [InlineData(199,1)]
    [InlineData(380,2)]
    [InlineData(900,4)]
    [InlineData(1366,7)]
    [InlineData(1920,10)]
    [InlineData(100000,50)]
    public void Colunas_respeitam_largura_e_limite(double width,int expected)
        => Assert.Equal(expected,PosterRows.Columns(width));

    [Theory]
    [InlineData(199)]
    [InlineData(640)]
    [InlineData(910)]
    [InlineData(1366)]
    [InlineData(1920)]
    public void Cartoes_adaptam_largura_sem_estourar_viewport(double viewport)
    {
        var layout=PosterLayout.Fit(viewport);
        Assert.Equal(PosterRows.Columns(viewport),layout.Columns);
        Assert.InRange(layout.CardWidth,1,200);
        Assert.True(layout.Columns*(layout.CardWidth+12)<=viewport);
        Assert.Equal(Math.Round(layout.CardWidth*1.5),layout.CardHeight);
    }

    [Fact]
    public void Reagrupamento_preserva_ordem_e_todos_os_cartoes()
    {
        var cards=Enumerable.Range(0,50).ToArray();
        var rows=cards.Chunk(PosterRows.Columns(1366)).ToArray();
        Assert.Equal(8,rows.Length);
        Assert.Equal(cards,rows.SelectMany(x=>x));
        Assert.All(rows,row=>Assert.InRange(row.Length,1,7));
    }
}
