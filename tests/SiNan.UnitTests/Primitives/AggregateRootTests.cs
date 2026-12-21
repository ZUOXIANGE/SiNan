using SiNan.Domain.Primitives;
using Xunit;

namespace SiNan.UnitTests.Primitives;

public class AggregateRootTests
{
    private sealed record TestEvent(DateTimeOffset OccurredAt) : IDomainEvent;

    private sealed class TestAggregate : AggregateRoot<Guid>
    {
        public TestAggregate(Guid id)
            : base(id)
        {
        }

        public void DoSomething() => Raise(new TestEvent(DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Domain_events_are_collected_and_can_be_cleared()
    {
        var aggregate = new TestAggregate(Guid.NewGuid());

        aggregate.DoSomething();
        aggregate.DoSomething();

        Assert.Equal(2, aggregate.DomainEvents.Count);

        aggregate.ClearDomainEvents();

        Assert.Empty(aggregate.DomainEvents);
    }

    [Fact]
    public void Entities_are_equal_when_ids_match()
    {
        var id = Guid.NewGuid();

        Assert.Equal(new TestAggregate(id), new TestAggregate(id));
        Assert.NotEqual(new TestAggregate(id), new TestAggregate(Guid.NewGuid()));
    }
}
