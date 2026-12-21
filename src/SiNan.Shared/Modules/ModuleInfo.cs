namespace SiNan.Shared.Modules;

/// <summary>
/// Descriptive metadata for a platform module, exposed by the platform info endpoint.
/// </summary>
/// <param name="Name">Module name.</param>
/// <param name="Description">Short description of the module responsibility.</param>
/// <param name="Status">Implementation status, for example "scaffold" or "implemented".</param>
public sealed record ModuleInfo(string Name, string Description, string Status);
