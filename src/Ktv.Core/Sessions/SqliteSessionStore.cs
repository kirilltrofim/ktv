using System.Security.Cryptography;
using System.Text;
using Ktv.Core.Security;
using Microsoft.Data.Sqlite;

namespace Ktv.Core.Sessions;

/// <summary>
/// Сессии в SQLite. Ключ строки — SHA-256 от id сессии (сам id есть только в токене Reelo),
/// значение зашифровано <see cref="Sealer"/> (AES-GCM, ротация ключей через kid).
/// </summary>
public sealed class SqliteSessionStore : ISessionStore
{
    private const string Purpose = "session";
    private readonly string _connectionString;
    private readonly Sealer _sealer;
    private readonly TimeProvider _time;
    private int _writes;

    /// <summary>Открыть (и при необходимости создать) базу по пути <paramref name="path"/>.</summary>
    public SqliteSessionStore(string path, Sealer sealer, TimeProvider time)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = path, Pooling = true }.ToString();
        _sealer = sealer;
        _time = time;
        using var connection = Open();
        Execute(connection, """
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS sessions (
                id TEXT PRIMARY KEY,
                value TEXT NOT NULL,
                expires INTEGER NOT NULL
            );
            """);
    }

    /// <inheritdoc />
    public async Task<string?> GetAsync(string id, CancellationToken cancellationToken)
    {
        await using var connection = Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM sessions WHERE id = $id AND expires > $now";
        command.Parameters.AddWithValue("$id", Hash(id));
        command.Parameters.AddWithValue("$now", _time.GetUtcNow().ToUnixTimeSeconds());
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
        return _sealer.Unseal(Purpose, value);
    }

    /// <inheritdoc />
    public async Task SetAsync(string id, string value, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        await using var connection = Open();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO sessions (id, value, expires) VALUES ($id, $value, $expires)
            ON CONFLICT(id) DO UPDATE SET value = excluded.value, expires = excluded.expires
            """;
        command.Parameters.AddWithValue("$id", Hash(id));
        command.Parameters.AddWithValue("$value", _sealer.Seal(Purpose, value));
        command.Parameters.AddWithValue("$expires", expiresAt.ToUnixTimeSeconds());
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        if (Interlocked.Increment(ref _writes) % 100 == 1) // изредка чистим просроченные
        {
            await using var cleanup = connection.CreateCommand();
            cleanup.CommandText = "DELETE FROM sessions WHERE expires <= $now";
            cleanup.Parameters.AddWithValue("$now", _time.GetUtcNow().ToUnixTimeSeconds());
            await cleanup.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task DeleteAsync(string id, CancellationToken cancellationToken)
    {
        await using var connection = Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM sessions WHERE id = $id";
        command.Parameters.AddWithValue("$id", Hash(id));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static string Hash(string id) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id)));
}
