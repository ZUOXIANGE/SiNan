using SiNan.Domain.Primitives;

namespace SiNan.Domain.Configuration;

public enum NamespaceBranchStatus
{
    Active = 1,
    Deleted = 2
}

/// <summary>
/// One gray rule item. A client matches when the application id matches
/// (case-insensitively) and either the IP list or the label list contains the
/// client value or the wildcard; IP and label are an OR relation.
/// </summary>
public sealed record GrayReleaseRuleItem(
    string ClientAppId,
    IReadOnlyList<string> ClientIpList,
    IReadOnlyList<string> ClientLabelList)
{
    public bool Matches(string clientAppId, string? clientIp, string? clientLabel)
    {
        if (!string.Equals(ClientAppId, clientAppId, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var ipMatch = clientIp is not null &&
                      ClientIpList.Any(item => item == "*" || string.Equals(item, clientIp, StringComparison.Ordinal));
        var labelMatch = clientLabel is not null &&
                         ClientLabelList.Any(item => item == "*" || string.Equals(item, clientLabel, StringComparison.Ordinal));

        return ipMatch || labelMatch;
    }
}

/// <summary>
/// Gray release rule of a namespace branch. The branch release takes precedence
/// over the formal release for matching clients.
/// </summary>
public sealed class ConfigGrayRule : Entity<Guid>
{
    private ConfigGrayRule()
        : base(Guid.Empty)
    {
    }

    public ConfigGrayRule(
        Guid id,
        Guid scopeId,
        string branchName,
        IReadOnlyList<GrayReleaseRuleItem> rules,
        Guid? releaseId,
        string updatedBy,
        DateTimeOffset now)
        : base(id)
    {
        ScopeId = scopeId;
        BranchName = branchName;
        RulesJson = System.Text.Json.JsonSerializer.Serialize(rules);
        ReleaseId = releaseId;
        BranchStatus = NamespaceBranchStatus.Active;
        UpdatedBy = updatedBy;
        UpdatedAt = now;
    }

    public Guid ScopeId { get; private set; }

    public string BranchName { get; private set; } = string.Empty;

    public string RulesJson { get; private set; } = "[]";

    public Guid? ReleaseId { get; private set; }

    public NamespaceBranchStatus BranchStatus { get; private set; }

    public string UpdatedBy { get; private set; } = string.Empty;

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<GrayReleaseRuleItem> GetRules() =>
        System.Text.Json.JsonSerializer.Deserialize<GrayReleaseRuleItem[]>(RulesJson) ?? [];

    public void UpdateRules(IReadOnlyList<GrayReleaseRuleItem> rules, Guid? releaseId, string updatedBy, DateTimeOffset now)
    {
        RulesJson = System.Text.Json.JsonSerializer.Serialize(rules);
        ReleaseId = releaseId;
        BranchStatus = NamespaceBranchStatus.Active;
        UpdatedBy = updatedBy;
        UpdatedAt = now;
    }

    public void Abandon(string updatedBy, DateTimeOffset now)
    {
        BranchStatus = NamespaceBranchStatus.Deleted;
        UpdatedBy = updatedBy;
        UpdatedAt = now;
    }

    public bool Matches(string clientAppId, string? clientIp, string? clientLabel) =>
        BranchStatus == NamespaceBranchStatus.Active &&
        GetRules().Any(rule => rule.Matches(clientAppId, clientIp, clientLabel));
}
