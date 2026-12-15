namespace Core.Domain;

public sealed record PlaybackOptions(int NetworkBufferMs = 1500, bool SoftwareDecoding = false)
{
    public static int ValidBuffer(int value) => value is 500 or 1500 or 3000 ? value : 1500;
    public PlaybackOptions Normalized() => this with { NetworkBufferMs = ValidBuffer(NetworkBufferMs) };

    // Um erro genérico de abertura não comprova falha de GPU.
    // Em modo automático, testar software uma única vez, dentro do orçamento de reconexão.
    public bool CanTrySoftware(bool everPlayed, bool alreadyTried, int retriesUsed) =>
        !SoftwareDecoding && !everPlayed && !alreadyTried && retriesUsed == 0;
}
