namespace Core.Domain;

// Falhas temporárias devem ter espera limitada; a ausência de capa não deve gerar
// downloads repetidos enquanto o usuário navega. Não persistir falhas em disco.
public static class ArtworkRetryPolicy
{
    public static TimeSpan FailureLifetime(int? status,bool invalidImage=false)
        => invalidImage || status is 404 or 410 ? TimeSpan.FromMinutes(5) :
           status is 401 or 403 ? TimeSpan.FromMinutes(2) : TimeSpan.FromSeconds(45);

    public static TimeSpan? RetryDelay(int status,TimeSpan? retryAfter)
    {
        if (status is not (408 or 429 or 502 or 503 or 504)) return null;
        if (retryAfter is { } requested)
            return requested > TimeSpan.FromSeconds(2) ? null :
                requested < TimeSpan.FromMilliseconds(250) ? TimeSpan.FromMilliseconds(250) : requested;
        // Não repetir 429 sem indicação do servidor.
        return status == 429 ? null : TimeSpan.FromMilliseconds(500);
    }
}
