using SiNan.WebApi;

var app = SiNanWebHost.Build(args);

await app.RunAsync();

/// <summary>
/// Entry point marker used by integration tests (WebApplicationFactory).
/// </summary>
public partial class Program;
