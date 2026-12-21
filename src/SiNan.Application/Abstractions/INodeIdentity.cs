namespace SiNan.Application.Abstractions;

/// <summary>
/// Identity of the running node. It is attached to integration events so that a
/// node can ignore the echo of its own events when they arrive from the shared
/// event channel.
/// </summary>
public interface INodeIdentity
{
    string NodeId { get; }
}
