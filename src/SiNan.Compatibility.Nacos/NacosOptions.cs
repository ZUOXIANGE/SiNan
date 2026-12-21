namespace SiNan.Compatibility.Nacos;

/// <summary>
/// Nacos adapter settings. The adapter serves the Nacos 3.x client API only:
/// gRPC (<c>Request.request</c> and <c>BiRequestStream.requestBiStream</c>) and the
/// HTTP client endpoints under <c>/{ContextPath}/v3/client/**</c> plus the
/// authentication endpoints.
/// </summary>
public sealed class NacosOptions
{
    public const string SectionName = "Nacos";

    public string ContextPath { get; set; } = "nacos";

    /// <summary>Nacos 3.3 enables authentication by default; keep it enabled.</summary>
    public bool AuthEnabled { get; set; } = true;

    public int GrpcPortOffset { get; set; } = 1000;
}
