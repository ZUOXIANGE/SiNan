using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace SiNan.Migration;

/// <summary>
/// Calls the SiNan management API used by both importers. All writes go through
/// the same authenticated endpoints as the portal, so permissions and audit are
/// preserved during migration.
/// </summary>
public sealed class MigrationApiClient
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;

    public MigrationApiClient(HttpClient http, string apiUrl, string token)
    {
        _http = http;
        _http.BaseAddress = new Uri(apiUrl.TrimEnd('/') + "/");
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private async Task<List<JsonElement>> ListScopesAsync(CancellationToken ct)
    {
        using var response = await _http.GetAsync("/api/v1/config/scopes", ct);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return document.RootElement.EnumerateArray().Select(item => item.Clone()).ToList();
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    public async Task<Guid?> FindApolloScopeAsync(
        string appId,
        string environment,
        string cluster,
        string @namespace,
        CancellationToken ct)
    {
        var scopes = await ListScopesAsync(ct);
        var match = scopes.FirstOrDefault(scope =>
            Text(scope, "protocol") == "Apollo"
            && Text(scope, "appId") == appId
            && Text(scope, "environment") == environment
            && Text(scope, "cluster") == cluster
            && Text(scope, "namespaceName") == @namespace);
        return match.ValueKind == JsonValueKind.Object ? match.GetProperty("id").GetGuid() : null;
    }

    public async Task<Guid?> FindNacosScopeAsync(string namespaceId, string group, string dataId, CancellationToken ct)
    {
        var scopes = await ListScopesAsync(ct);
        var match = scopes.FirstOrDefault(scope =>
            Text(scope, "protocol") == "Nacos"
            && Text(scope, "namespaceId") == namespaceId
            && Text(scope, "group") == group
            && Text(scope, "dataId") == dataId);
        return match.ValueKind == JsonValueKind.Object ? match.GetProperty("id").GetGuid() : null;
    }

    public async Task<Guid> CreateApolloScopeAsync(
        string appId,
        string environment,
        string cluster,
        string @namespace,
        string format,
        bool isPublic,
        CancellationToken ct)
    {
        using var response = await _http.PostAsJsonAsync(
            "/api/v1/config/scopes/apollo",
            new { appId, environment, cluster, @namespace, format, isPublic },
            Json,
            ct);

        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return document.RootElement.GetProperty("scopeId").GetGuid();
    }

    public async Task<Guid> CreateNacosScopeAsync(
        string namespaceId,
        string group,
        string dataId,
        string format,
        CancellationToken ct)
    {
        using var response = await _http.PostAsJsonAsync(
            "/api/v1/config/scopes/nacos",
            new { namespaceId, group, dataId, format },
            Json,
            ct);

        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return document.RootElement.GetProperty("scopeId").GetGuid();
    }

    public async Task PutItemAsync(Guid scopeId, string key, string value, CancellationToken ct)
    {
        using var response = await _http.PutAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/items/{Uri.EscapeDataString(key)}",
            new { value, type = "String", comment = "migrated" },
            Json,
            ct);

        response.EnsureSuccessStatusCode();
    }

    public async Task PutContentAsync(Guid scopeId, string content, CancellationToken ct)
    {
        using var response = await _http.PutAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/content",
            new { content },
            Json,
            ct);

        response.EnsureSuccessStatusCode();
    }

    public async Task PublishAsync(Guid scopeId, string name, CancellationToken ct)
    {
        using var response = await _http.PostAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/publish",
            new { name, comment = "migrated" },
            Json,
            ct);

        response.EnsureSuccessStatusCode();
    }
}
