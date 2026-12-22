using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using SiNan.Application.Analysis;
using SiNan.Application.Authorization;
using SiNan.WebApi.Assistant;
using SiNan.WebApi.Auditing;
using SiNan.WebApi.Authentication;
using SiNan.WebApi.Validation;

namespace SiNan.WebApi.Endpoints;

public sealed record AssistantQuestion(string Question, string? ScopeId = null, string? ServiceId = null);

/// <summary>
/// AI assistant. It always answers from the deterministic analysis so that it
/// stays useful without a model; an OpenAI compatible endpoint only adds a
/// natural language summary on top. Tool invocation for agents happens through
/// the MCP server, not through this endpoint.
/// </summary>
public static class AssistantEndpoints
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static IEndpointRouteBuilder MapAssistantEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/assistant");

        group.MapGet("/analysis", async (
                PlatformAnalysisService analysis,
                CancellationToken cancellationToken) =>
            {
                var configuration = await analysis.AnalyzeConfigurationAsync(cancellationToken);
                var services = await analysis.AnalyzeServicesAsync(cancellationToken);
                var risks = await analysis.AnalyzeRisksAsync(cancellationToken);

                return Results.Ok(new { configuration, services, risks });
            })
            .WithAudit("assistant.analysis", "analysis")
            .RequirePermission(PermissionCodes.ConfigView)
            .RequirePermission(PermissionCodes.RegistryView);

        group.MapPost("/ask", async (
                AssistantQuestion question,
                PlatformAnalysisService analysis,
                IOptions<AssistantOptions> options,
                IHttpClientFactory httpClientFactory,
                CancellationToken cancellationToken) =>
            {
                if (string.IsNullOrWhiteSpace(question.Question))
                {
                    return Results.BadRequest(new { message = "question is required" });
                }

                var configuration = await analysis.AnalyzeConfigurationAsync(cancellationToken);
                var services = await analysis.AnalyzeServicesAsync(cancellationToken);
                var risks = await analysis.AnalyzeRisksAsync(cancellationToken);

                var context = new
                {
                    question = question.Question,
                    configuration,
                    services,
                    risks
                };

                var answer = options.Value.Enabled
                    ? await AskModelAsync(options.Value, httpClientFactory, question.Question, context, cancellationToken)
                    : null;

                return Results.Ok(new
                {
                    question = question.Question,
                    modelConfigured = options.Value.Enabled,
                    answer,
                    findings = new
                    {
                        configuration = configuration.Findings,
                        services = services.Findings,
                        risks = risks.Findings
                    },
                    note = answer is null
                        ? "No model is configured, so the answer is the deterministic analysis only."
                        : null
                });
            })
            .WithAudit("assistant.ask", "analysis")
            .RequirePermission(PermissionCodes.ConfigView)
            .RequirePermission(PermissionCodes.RegistryView)
            .WithValidation<AssistantQuestion>();

        return endpoints;
    }

    private static async Task<string?> AskModelAsync(
        AssistantOptions options,
        IHttpClientFactory httpClientFactory,
        string question,
        object context,
        CancellationToken cancellationToken)
    {
        try
        {
            var client = httpClientFactory.CreateClient("assistant");
            client.Timeout = TimeSpan.FromSeconds(Math.Max(options.TimeoutSeconds, 1));

            var request = new HttpRequestMessage(HttpMethod.Post, options.Endpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
            request.Content = new StringContent(
                JsonSerializer.Serialize(
                    new
                    {
                        model = options.Model,
                        messages = new object[]
                        {
                            new
                            {
                                role = "system",
                                content =
                                    "You are the SiNan platform assistant. Answer only from the supplied "
                                    + "analysis. Be concise and mention the finding codes you rely on."
                            },
                            new
                            {
                                role = "user",
                                content = $"{question}\n\nAnalysis:\n{JsonSerializer.Serialize(context, Json)}"
                            }
                        }
                    },
                    Json),
                Encoding.UTF8,
                "application/json");

            using var response = await client.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            using var document = JsonDocument.Parse(
                await response.Content.ReadAsStringAsync(cancellationToken));

            return document.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString();
        }
        catch (Exception)
        {
            // The assistant must degrade to the deterministic analysis.
            return null;
        }
    }
}
