using GuessWho.Catalog.Application.Abstractions;
using Npgsql;
using NpgsqlTypes;

namespace GuessWho.Catalog.Infrastructure.Storage;

/// <summary>
/// Keeps knowledge texts, summaries and photos in PostgreSQL (<c>catalog.stored_objects</c>), keyed like the
/// object storage bucket used to be. Uses its own connection so storing an object never saves the caller's pending
/// <c>CatalogDbContext</c> changes.
/// </summary>
internal sealed class PostgresObjectStore(NpgsqlDataSource dataSource, string table = PostgresObjectStore.DefaultTable)
    : IObjectStore
{
    public const string DefaultTable = "catalog.stored_objects";

    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(content);

        byte[] bytes;
        if (content is MemoryStream { Position: 0 } memory)
        {
            bytes = memory.ToArray();
        }
        else
        {
            using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, cancellationToken);
            bytes = buffer.ToArray();
        }

        await using var command = dataSource.CreateCommand(
            $"""
             INSERT INTO {table} (key, person_id, content, content_type, size_bytes, updated_at)
             VALUES ($1, $2, $3, $4, $5, now())
             ON CONFLICT (key) DO UPDATE
             SET content = excluded.content, content_type = excluded.content_type,
                 size_bytes = excluded.size_bytes, updated_at = excluded.updated_at
             """);
        command.Parameters.Add(new NpgsqlParameter { Value = key, NpgsqlDbType = NpgsqlDbType.Varchar });
        command.Parameters.Add(new NpgsqlParameter
        {
            Value = (object?)PersonIdOf(key) ?? DBNull.Value, NpgsqlDbType = NpgsqlDbType.Uuid,
        });
        command.Parameters.Add(new NpgsqlParameter { Value = bytes, NpgsqlDbType = NpgsqlDbType.Bytea });
        command.Parameters.Add(new NpgsqlParameter { Value = contentType, NpgsqlDbType = NpgsqlDbType.Varchar });
        command.Parameters.Add(new NpgsqlParameter { Value = bytes.Length, NpgsqlDbType = NpgsqlDbType.Integer });
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<StoredObject?> GetAsync(string key, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand($"SELECT content, content_type FROM {table} WHERE key = $1");
        command.Parameters.Add(new NpgsqlParameter { Value = key, NpgsqlDbType = NpgsqlDbType.Varchar });
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        var content = await reader.GetFieldValueAsync<byte[]>(0, cancellationToken);
        var contentType = reader.GetString(1);
        return new StoredObject(new MemoryStream(content, writable: false), contentType);
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand($"DELETE FROM {table} WHERE key = $1");
        command.Parameters.Add(new NpgsqlParameter { Value = key, NpgsqlDbType = NpgsqlDbType.Varchar });
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// The person an object belongs to: the second segment of <c>knowledge/{personId}/…</c> and
    /// <c>images/{personId}/…</c> (see <c>ObjectKeys</c>). Other keys belong to no person.
    /// </summary>
    internal static Guid? PersonIdOf(string key)
    {
        var parts = key.Split('/', 3);
        return parts.Length == 3 && parts[0] is "knowledge" or "images" && Guid.TryParse(parts[1], out var id)
            ? id
            : null;
    }
}
