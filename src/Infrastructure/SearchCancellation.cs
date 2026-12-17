using Microsoft.Data.Sqlite;
using SQLitePCL;

namespace Infrastructure;

// sqlite3_interrupt é imediato quando já há SQL, mas não fica armado se a
// thread cancelar no intervalo entre preparação e execução. O callback nativo
// também observa o token durante o próximo comando, inclusive antes da 1ª linha.
internal sealed class SearchCancellation : IDisposable
{
    const int ProgressInterval = 4096;
    readonly sqlite3 _handle;
    readonly CancellationTokenRegistration _registration;

    SearchCancellation(SqliteConnection db, CancellationToken token)
    {
        _handle = db.Handle ?? throw new InvalidOperationException("A conexão da busca ainda não foi aberta.");
        raw.sqlite3_progress_handler(_handle, ProgressInterval,
            static state => ((CancellationToken)state!).IsCancellationRequested ? 1 : 0, token);
        _registration = token.UnsafeRegister(static handle => raw.sqlite3_interrupt((sqlite3)handle!), _handle);
    }

    public static SearchCancellation? Attach(SqliteConnection db, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return token.CanBeCanceled ? new(db, token) : null;
    }

    // Cada busca tem conexão exclusiva. Remover ambos antes de fechar o handle.
    public void Dispose()
    {
        _registration.Dispose();
        raw.sqlite3_progress_handler(_handle, 0, null, null);
    }
}
