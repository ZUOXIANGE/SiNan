using System.Net.Http.Json;
using System.Text.Json;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Grpc.Net.Client;
using SiNan.Compatibility.Nacos.Grpc;
using SiNan.IntegrationTests.Identity;
using Xunit;

namespace SiNan.IntegrationTests.Nacos;

/// <summary>
/// Protocol level tests that speak the Nacos gRPC wire format directly, so that
/// server behaviour can be verified independently of any client SDK.
/// </summary>
public class NacosProtocolTests(NacosHostFixture fixture) : IClassFixture<NacosHostFixture>
{
    private static readonly Marshaller<Payload> PayloadMarshaller = Marshallers.Create<Payload>(
        payload => payload.ToByteArray(),
        bytes => Payload.Parser.ParseFrom(bytes));

    private static readonly Method<Payload, Payload> RequestMethod = new(
        MethodType.Unary,
        "Request",
        "request",
        PayloadMarshaller,
        PayloadMarshaller);

    private static readonly Method<Payload, Payload> BiStreamMethod = new(
        MethodType.DuplexStreaming,
        "BiRequestStream",
        "requestBiStream",
        PayloadMarshaller,
        PayloadMarshaller);

    private static Payload CreatePayload(string type, object body, string token) => new()
    {
        Metadata = new SiNan.Compatibility.Nacos.Grpc.Metadata
        {
            Type = type,
            Headers = { { "accessToken", token } }
        },
        Body = new Any { Value = ByteString.CopyFrom(JsonSerializer.SerializeToUtf8Bytes(body)) }
    };

    private static async Task<string> LoginAsync(HttpClient client)
    {
        var response = await client.PostAsync(
            "/nacos/v3/auth/user/login",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["username"] = "nacos",
                ["password"] = "nacos"
            }));

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("accessToken").GetString()!;
    }

    [RequiresPostgresFact]
    public async Task Server_acknowledges_setup_and_pushes_configuration_changes()
    {
        Assert.True(fixture.IsAvailable);
        await fixture.EnsureAdminAsync();

        using var http = new HttpClient { BaseAddress = new Uri(fixture.BaseUrl) };
        var token = await LoginAsync(http);
        http.DefaultRequestHeaders.Add("Authorization", $"Bearer {token}");

        using var channel = GrpcChannel.ForAddress(fixture.GrpcUrl);
        var invoker = channel.CreateCallInvoker();
        using var stream = invoker.AsyncDuplexStreamingCall(
            BiStreamMethod,
            null,
            new CallOptions());

        var received = new List<string>();
        var push = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

        var reader = Task.Run(async () =>
        {
            await foreach (var payload in stream.ResponseStream.ReadAllAsync())
            {
                var type = payload.Metadata?.Type ?? "Unknown";
                lock (received)
                {
                    received.Add(type);
                }

                if (type == "ConfigChangeNotifyRequest")
                {
                    push.TrySetResult(type);
                }
            }
        });

        await stream.RequestStream.WriteAsync(CreatePayload(
            "ConnectionSetupRequest",
            new
            {
                clientVersion = "protocol-test",
                tenant = string.Empty,
                labels = new Dictionary<string, string> { ["source"] = "sdk", ["module"] = "config" },
                abilityTable = new Dictionary<string, bool>()
            },
            token));

        var setupDeadline = DateTimeOffset.UtcNow.AddSeconds(15);
        while (DateTimeOffset.UtcNow < setupDeadline)
        {
            lock (received)
            {
                if (received.Contains("SetupAckRequest"))
                {
                    break;
                }
            }

            await Task.Delay(100);
        }

        lock (received)
        {
            Assert.Contains("SetupAckRequest", received);
        }

        var dataId = $"proto-{Guid.NewGuid():n}.yaml";
        var scope = await http.PostAsJsonAsync(
            "/api/v1/config/scopes/nacos",
            new { namespaceId = "public", group = "DEFAULT_GROUP", dataId, format = "Yaml" });
        Assert.True(scope.IsSuccessStatusCode, await scope.Content.ReadAsStringAsync());

        using var scopeDocument = JsonDocument.Parse(await scope.Content.ReadAsStringAsync());
        var scopeId = scopeDocument.RootElement.GetProperty("scopeId").GetGuid();

        var listen = await invoker.AsyncUnaryCall(
            RequestMethod,
            null,
            new CallOptions(),
            CreatePayload(
            "ConfigBatchListenRequest",
            new
            {
                requestId = Guid.NewGuid().ToString("N"),
                module = "config",
                listen = true,
                configListenContexts = new[]
                {
                    new { dataId, group = "DEFAULT_GROUP", tenant = string.Empty, md5 = string.Empty }
                }
            },
            token));

        Assert.Equal("ConfigChangeBatchListenResponse", listen.Metadata.Type);

        var content = await http.PutAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/content",
            new { content = "server:\n  port: 8080\n" });
        Assert.True(content.IsSuccessStatusCode, await content.Content.ReadAsStringAsync());

        var publish = await http.PostAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/publish",
            new { name = "proto", comment = "protocol test" });
        Assert.True(publish.IsSuccessStatusCode, await publish.Content.ReadAsStringAsync());

        var completed = await Task.WhenAny(push.Task, Task.Delay(TimeSpan.FromSeconds(20)));
        Assert.True(
            completed == push.Task,
            $"no configuration push arrived; received: {string.Join(",", received)}");

        await stream.RequestStream.CompleteAsync();
        await reader;
    }
}
