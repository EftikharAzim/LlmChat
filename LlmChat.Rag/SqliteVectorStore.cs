using LlmChat.Core;
using Microsoft.Data.Sqlite;

namespace LlmChat.Rag;

/// <summary>
/// A dependency-free vector store: chunk text + embedding bytes live in SQLite,
/// and cosine similarity is computed in-process at query time. Fine for
/// portfolio-scale corpora; swap for Qdrant / sqlite-vec when the corpus grows.
/// </summary>
public sealed class SqliteVectorStore : IVectorStore
{
    private readonly string _connectionString;

    public SqliteVectorStore(RagOptions options)
    {
        _connectionString = new SqliteConnectionStringBuilder { DataSource = options.DbPath }.ToString();
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS chunks (
                id          TEXT PRIMARY KEY,
                doc_id      TEXT NOT NULL,
                source      TEXT NOT NULL,
                ordinal     INTEGER NOT NULL,
                text        TEXT NOT NULL,
                embedding   BLOB NOT NULL
            );
            """;
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task UpsertAsync(IEnumerable<EmbeddedChunk> chunks, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct).ConfigureAwait(false);
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct).ConfigureAwait(false);

        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO chunks (id, doc_id, source, ordinal, text, embedding)
            VALUES ($id, $doc, $src, $ord, $text, $emb)
            ON CONFLICT(id) DO UPDATE SET
                doc_id=$doc, source=$src, ordinal=$ord, text=$text, embedding=$emb;
            """;
        var pId = cmd.Parameters.Add("$id", SqliteType.Text);
        var pDoc = cmd.Parameters.Add("$doc", SqliteType.Text);
        var pSrc = cmd.Parameters.Add("$src", SqliteType.Text);
        var pOrd = cmd.Parameters.Add("$ord", SqliteType.Integer);
        var pText = cmd.Parameters.Add("$text", SqliteType.Text);
        var pEmb = cmd.Parameters.Add("$emb", SqliteType.Blob);

        foreach (var ec in chunks)
        {
            pId.Value = ec.Chunk.Id;
            pDoc.Value = ec.Chunk.DocumentId;
            pSrc.Value = ec.Chunk.Source;
            pOrd.Value = ec.Chunk.Ordinal;
            pText.Value = ec.Chunk.Text;
            pEmb.Value = ToBytes(ec.Embedding.Span);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await tx.CommitAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ScoredChunk>> SearchAsync(ReadOnlyMemory<float> queryEmbedding, int topK, CancellationToken ct = default)
    {
        var query = queryEmbedding.ToArray();
        var queryNorm = Norm(query);
        if (queryNorm == 0) return Array.Empty<ScoredChunk>();

        var results = new List<ScoredChunk>();

        await using var conn = await OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, doc_id, source, ordinal, text, embedding FROM chunks;";

        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            var blob = (byte[])reader["embedding"];
            var vec = ToFloats(blob);
            var score = Cosine(query.AsSpan(), queryNorm, vec.AsSpan());

            var chunk = new DocumentChunk(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetInt32(3),
                reader.GetString(4));

            results.Add(new ScoredChunk(chunk, score));
        }

        return results
            .OrderByDescending(r => r.Score)
            .Take(Math.Max(1, topK))
            .ToList();
    }

    public async Task<int> CountAsync(CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM chunks;";
        var scalar = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
        return Convert.ToInt32(scalar);
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken ct)
    {
        var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct).ConfigureAwait(false);
        return conn;
    }

    private static byte[] ToBytes(ReadOnlySpan<float> v)
    {
        var bytes = new byte[v.Length * sizeof(float)];
        System.Buffer.BlockCopy(v.ToArray(), 0, bytes, 0, bytes.Length);
        return bytes;
    }

    private static float[] ToFloats(byte[] bytes)
    {
        var floats = new float[bytes.Length / sizeof(float)];
        System.Buffer.BlockCopy(bytes, 0, floats, 0, bytes.Length);
        return floats;
    }

    private static float Norm(ReadOnlySpan<float> v)
    {
        double sum = 0;
        foreach (var x in v) sum += (double)x * x;
        return (float)Math.Sqrt(sum);
    }

    private static float Cosine(ReadOnlySpan<float> a, float aNorm, ReadOnlySpan<float> b)
    {
        if (a.Length != b.Length) return 0f;
        double dot = 0, bSum = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += (double)a[i] * b[i];
            bSum += (double)b[i] * b[i];
        }
        var bNorm = Math.Sqrt(bSum);
        if (bNorm == 0) return 0f;
        return (float)(dot / (aNorm * bNorm));
    }
}
