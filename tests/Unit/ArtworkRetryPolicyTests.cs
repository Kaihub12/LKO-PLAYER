using Core.Domain;
using Xunit;

public sealed class ArtworkRetryPolicyTests
{
    [Theory]
    [InlineData(408,true)]
    [InlineData(429,false)]
    [InlineData(503,true)]
    [InlineData(404,false)]
    [InlineData(401,false)]
    [InlineData(200,false)]
    public void Retry_limitado_por_status(int status,bool retry)
        => Assert.Equal(retry,ArtworkRetryPolicy.RetryDelay(status,null).HasValue);

    [Fact] public void Respeita_espera_do_servidor()
    {
        Assert.Null(ArtworkRetryPolicy.RetryDelay(429,TimeSpan.FromSeconds(30)));
        Assert.Equal(TimeSpan.FromSeconds(1),ArtworkRetryPolicy.RetryDelay(429,TimeSpan.FromSeconds(1)));
        Assert.Equal(TimeSpan.FromMilliseconds(250),ArtworkRetryPolicy.RetryDelay(503,TimeSpan.Zero));
    }

    [Fact] public void Falhas_permanentes_tem_intervalo_maior()
    {
        Assert.Equal(TimeSpan.FromMinutes(5),ArtworkRetryPolicy.FailureLifetime(404));
        Assert.Equal(TimeSpan.FromMinutes(5),ArtworkRetryPolicy.FailureLifetime(null,true));
        Assert.Equal(TimeSpan.FromSeconds(45),ArtworkRetryPolicy.FailureLifetime(503));
    }
}
