namespace SiNan.Domain.Configuration;

/// <summary>
/// Protocol the scope belongs to. The internal model keeps protocol specific
/// coordinates instead of forcing Apollo and Nacos into one shape (ADR-0014).
/// </summary>
public enum ConfigProtocol
{
    Apollo = 0,
    Nacos = 1
}

public enum ConfigFormat
{
    Properties = 0,
    Json = 1,
    Yaml = 2,
    Xml = 3,
    Text = 4,
    Toml = 5
}

public enum ConfigItemType
{
    String = 0,
    Number = 1,
    Boolean = 2,
    Json = 3
}

public enum ReleaseOperation
{
    Publish = 0,
    Rollback = 1,
    GrayPublish = 2,
    GrayRuleUpdate = 3,
    GrayMerge = 4,
    Abandon = 5
}
