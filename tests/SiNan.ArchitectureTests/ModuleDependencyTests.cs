using System.Reflection;
using Xunit;

namespace SiNan.ArchitectureTests;

/// <summary>
/// Guards the module boundaries described in docs/architecture/system-architecture.md
/// and ADR-0002. The rules are checked against direct assembly references.
/// </summary>
public class ModuleDependencyTests
{
    private static readonly Assembly Shared = typeof(SiNan.Shared.Results.Error).Assembly;
    private static readonly Assembly Domain = typeof(SiNan.Domain.Primitives.DomainException).Assembly;
    private static readonly Assembly Application = typeof(SiNan.Application.Abstractions.IEventBus).Assembly;
    private static readonly Assembly Infrastructure = typeof(SiNan.Infrastructure.Persistence.SiNanDbContext).Assembly;
    private static readonly Assembly ApolloAdapter = typeof(SiNan.Compatibility.Apollo.ApolloCompatibilityModule).Assembly;
    private static readonly Assembly NacosAdapter = typeof(SiNan.Compatibility.Nacos.NacosCompatibilityModule).Assembly;
    private static readonly Assembly Observability = typeof(SiNan.Observability.ServiceCollectionExtensions).Assembly;

    private static readonly Assembly[] SourceAssemblies =
    [
        Shared,
        Domain,
        Application,
        Infrastructure,
        ApolloAdapter,
        NacosAdapter,
        Observability
    ];

    [Fact]
    public void Shared_must_not_reference_other_platform_assemblies()
    {
        AssertDoesNotReference(Shared, "SiNan.Domain", "SiNan.Application", "SiNan.Infrastructure", "SiNan.WebApi");
    }

    [Fact]
    public void Domain_must_not_reference_application_or_infrastructure()
    {
        AssertDoesNotReference(Domain, "SiNan.Application", "SiNan.Infrastructure", "SiNan.WebApi", "SiNan.Worker");
    }

    [Fact]
    public void Application_must_not_reference_infrastructure()
    {
        AssertDoesNotReference(Application, "SiNan.Infrastructure", "SiNan.WebApi", "SiNan.Worker");
    }

    [Fact]
    public void Apollo_adapter_must_not_reference_nacos_adapter_or_infrastructure()
    {
        AssertDoesNotReference(ApolloAdapter, "SiNan.Compatibility.Nacos", "SiNan.Infrastructure");
    }

    [Fact]
    public void Nacos_adapter_must_not_reference_apollo_adapter_or_infrastructure()
    {
        AssertDoesNotReference(NacosAdapter, "SiNan.Compatibility.Apollo", "SiNan.Infrastructure");
    }

    [Fact]
    public void Source_assemblies_must_not_reference_test_only_client_sdks()
    {
        foreach (var assembly in SourceAssemblies)
        {
            var references = ReferencedNames(assembly);

            Assert.DoesNotContain(references, name => name.StartsWith("RedNb.Nacos", StringComparison.Ordinal));
            Assert.DoesNotContain(references, name => name.StartsWith("Com.Ctrip.Framework.Apollo", StringComparison.Ordinal));
        }
    }

    private static string[] ReferencedNames(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(reference => reference.Name ?? string.Empty).ToArray();

    private static void AssertDoesNotReference(Assembly assembly, params string[] forbidden)
    {
        var references = ReferencedNames(assembly);
        var violations = forbidden.Where(references.Contains).ToArray();

        Assert.True(
            violations.Length == 0,
            $"{assembly.GetName().Name} must not reference: {string.Join(", ", violations)}");
    }
}
