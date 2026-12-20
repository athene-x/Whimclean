using System.Runtime.CompilerServices;
using Athenex.Whimclean.Domain.Entities;

namespace Athenex.Whimclean.Domain.Tests.Entities;

public sealed class EntityTests
{
    [Fact]
    public void Constructor_WithDefaultId_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => new TestEntity(Guid.Empty));
    }

    [Fact]
    public void Entities_WithSameTypeAndId_AreEqual()
    {
        var id = Guid.NewGuid();
        var first = new TestEntity(id);
        var second = new TestEntity(id);

        Assert.Equal(first, second);
        Assert.True(first == second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    [Fact]
    public void Entities_WithDifferentRuntimeTypes_AreNotEqual()
    {
        var id = Guid.NewGuid();

        Assert.NotEqual<Entity<Guid>>(new TestEntity(id), new OtherEntity(id));
    }

    [Fact]
    public void TransientEntities_AreEqualOnlyByReference()
    {
        var first = new TestEntity();
        var second = new TestEntity();

        Assert.Equal(first, first);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Entities_WithDifferentIds_AreNotEqual()
    {
        var first = new TestEntity(Guid.NewGuid());
        var second = new TestEntity(Guid.NewGuid());

        Assert.False(first == second);
        Assert.True(first != second);
    }

    [Fact]
    public void EqualityOperators_TolerateNull()
    {
        var entity = new TestEntity(Guid.NewGuid());
        TestEntity? missing = null;

        Assert.True(missing == null);
        Assert.False(entity == null);
        Assert.False(null == entity);
        Assert.True(entity != null);
        Assert.False(entity.Equals(null));
    }

    [Fact]
    public void TransientEntity_HashCode_IsReferenceBased()
    {
        var entity = new TestEntity();

        Assert.Equal(RuntimeHelpers.GetHashCode(entity), entity.GetHashCode());
    }

    private sealed class TestEntity : Entity<Guid>
    {
        public TestEntity(Guid id) : base(id)
        {
        }

        public TestEntity()
        {
        }
    }

    private sealed class OtherEntity(Guid id) : Entity<Guid>(id);
}
