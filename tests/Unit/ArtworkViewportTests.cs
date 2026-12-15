using Core.Domain;
using Xunit;

public sealed class ArtworkViewportTests
{
    [Theory]
    [InlineData(10,10,100,100,200,200,true)]
    [InlineData(-50,10,100,100,200,200,true)]
    [InlineData(200,0,100,100,200,200,false)]
    [InlineData(0,200,100,100,200,200,false)]
    [InlineData(-100,0,100,100,200,200,false)]
    [InlineData(10,10,0,100,200,200,false)]
    [InlineData(10,10,100,100,0,200,false)]
    public void Verifica_area_visivel(double x,double y,double w,double h,double vw,double vh,bool expected)
        => Assert.Equal(expected,ArtworkViewport.Intersects(x,y,w,h,vw,vh));
}
