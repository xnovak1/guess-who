using GuessWho.SharedKernel;

namespace GuessWho.SharedKernel.UnitTests;

public class EntityTests
{
    private sealed class Sample(Guid id) : Entity<Guid>(id);

    private sealed class Other(Guid id) : Entity<Guid>(id);

    [Fact]
    public void Entities_WithSameIdAndType_AreEqual()
    {
        var id = Guid.NewGuid();

        new Sample(id).ShouldBe(new Sample(id));
        (new Sample(id) == new Sample(id)).ShouldBeTrue();
        new Sample(id).GetHashCode().ShouldBe(new Sample(id).GetHashCode());
    }

    [Fact]
    public void Entities_WithDifferentIds_AreNotEqual()
    {
        (new Sample(Guid.NewGuid()) != new Sample(Guid.NewGuid())).ShouldBeTrue();
    }

    [Fact]
    public void Entities_OfDifferentTypes_AreNotEqual()
    {
        var id = Guid.NewGuid();

        new Sample(id).Equals(new Other(id)).ShouldBeFalse();
    }
}
