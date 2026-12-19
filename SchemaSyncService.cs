using System.Text.Json;

namespace PyroNetDocs;

public sealed record SchemaField(string Name, string Type);
public sealed record SchemaTypeDoc(string Name, string RawName, string Iface, string Ctor, List<SchemaField> Fields);

public sealed record SchemaParam(string Name, string Type, bool Optional);
public sealed record SchemaMethodDoc(string Ns, string Method, string RawName, string Ret, string Ctor, List<SchemaParam> Params);

public sealed record DocsSnapshot(
    int Layer,
    int TypeCount,
    int FunctionCount,
    List<SchemaTypeDoc> Types,
    List<SchemaMethodDoc> Methods,
    DateTimeOffset SyncedAt,
    string? ETag);

public sealed class SchemaSyncService
{
    private const string DefaultSchemaUrl =
        "https://raw.githubusercontent.com/WorldOfPyroNet/PyroNet/main/docs/data/schema.json";

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private readonly string _schemaUrl;
    private readonly string? _localFallbackPath;
    private volatile DocsSnapshot? _snapshot;

    public SchemaSyncService(string? schemaUrl = null, string? localFallbackPath = null)
    {
        _schemaUrl = string.IsNullOrWhiteSpace(schemaUrl) ? DefaultSchemaUrl : schemaUrl;
        _localFallbackPath = localFallbackPath;
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("PyroNetDocsBot/1.0");
    }

    public DocsSnapshot? Current => _snapshot;

    public async Task<bool> SyncAsync(CancellationToken ct = default)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, _schemaUrl);
            if (_snapshot?.ETag is { } etag)
                req.Headers.TryAddWithoutValidation("If-None-Match", etag);

            using var resp = await _http.SendAsync(req, ct);
            if (resp.StatusCode == System.Net.HttpStatusCode.NotModified)
                return false;

            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync(ct);
            var newEtag = resp.Headers.ETag?.Tag;
            var parsed = ParseSchema(json, newEtag);
            var changed = _snapshot is null || _snapshot.Layer != parsed.Layer || _snapshot.TypeCount != parsed.TypeCount || _snapshot.FunctionCount != parsed.FunctionCount;
            _snapshot = parsed;
            return changed;
        }
        catch when (_snapshot is null && !string.IsNullOrWhiteSpace(_localFallbackPath) && File.Exists(_localFallbackPath))
        {
            var json = await File.ReadAllTextAsync(_localFallbackPath, ct);
            _snapshot = ParseSchema(json, null);
            return true;
        }
    }

    private static DocsSnapshot ParseSchema(string json, string? etag)
    {
        var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var layer = root.GetProperty("layer").GetInt32();
        var typeCount = root.GetProperty("typeCount").GetInt32();
        var funcCount = root.GetProperty("functionCount").GetInt32();
        var types = JsonSerializer.Deserialize<List<SchemaTypeDoc>>(root.GetProperty("types").GetRawText(), opts) ?? [];
        var methods = JsonSerializer.Deserialize<List<SchemaMethodDoc>>(root.GetProperty("functions").GetRawText(), opts) ?? [];

        return new DocsSnapshot(layer, typeCount, funcCount, types, methods, DateTimeOffset.UtcNow, etag);
    }

    public IReadOnlyList<SchemaTypeDoc> SearchTypes(string query, int limit = 10)
    {
        var snap = _snapshot;
        if (snap is null) return [];
        if (string.IsNullOrWhiteSpace(query)) return snap.Types.Take(limit).ToList();

        return snap.Types
            .Where(t => t.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                     || t.RawName.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(t => t.Name.Equals(query, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(t => t.Name.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            .Take(limit)
            .ToList();
    }

    public IReadOnlyList<SchemaMethodDoc> SearchMethods(string query, int limit = 10)
    {
        var snap = _snapshot;
        if (snap is null) return [];
        if (string.IsNullOrWhiteSpace(query)) return snap.Methods.Take(limit).ToList();

        return snap.Methods
            .Where(m => m.Method.Contains(query, StringComparison.OrdinalIgnoreCase)
                     || m.RawName.Contains(query, StringComparison.OrdinalIgnoreCase)
                     || m.Ns.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(m => m.Method.Equals(query, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(m => m.RawName.Equals(query, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(m => m.Method.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            .Take(limit)
            .ToList();
    }
}
