namespace Infrastructure;

// Uma amostra rápida após o primeiro item, depois no máximo quatro atualizações por segundo.
internal sealed class ImportProgressSampler(TimeProvider time)
{
    static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(250);
    long _lastCount, _lastTimestamp;

    public bool ShouldReport(long count)
    {
        if (count <= _lastCount) return false;
        long now = time.GetTimestamp();
        if (_lastCount != 0 && time.GetElapsedTime(_lastTimestamp, now) < Interval) return false;
        _lastCount = count;
        _lastTimestamp = now;
        return true;
    }
}
