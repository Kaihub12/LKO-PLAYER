using Infrastructure;
using Xunit;

public sealed class GithubUpdateStartupDelayTests
{
    [Fact]
    public async Task Consulta_manual_durante_a_espera_suprime_a_consulta_automatica()
    {
        var check=new UpdateStartupCheck();
        var timer=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var wait=check.WaitAsync(delay=>
        {
            Assert.Equal(TimeSpan.FromSeconds(4),delay);
            return timer.Task;
        });
        Assert.False(wait.IsCompleted);
        check.Skip();
        timer.SetResult();
        Assert.False(await wait);
    }

    [Fact]
    public async Task So_um_disparo_automatico_consome_a_janela_de_inicio()
    {
        var check=new UpdateStartupCheck();
        var timer=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first=check.WaitAsync(_=>timer.Task);
        Assert.False(await check.WaitAsync(_=>throw new InvalidOperationException()));
        timer.SetResult();
        Assert.True(await first);
        Assert.False(await check.WaitAsync(_=>throw new InvalidOperationException()));
    }

    [Fact]
    public async Task Consulta_manual_previa_nem_agenda_a_automatica()
    {
        var check=new UpdateStartupCheck();
        check.Skip();
        Assert.False(await check.WaitAsync(_=>throw new InvalidOperationException()));
    }
}
