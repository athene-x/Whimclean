using Athenex.Whimclean.Infrastructure.Seeding;

namespace Athenex.Whimclean.Infrastructure.Tests.Seeding;

public sealed class DeterministicGuidTests
{
    [Fact]
    public void Create_IsStableForTheSameInput()
    {
        var parent = Guid.Parse("8e5b3f0a-1d2c-4b7e-9f10-2a3b4c5d6e7f");

        Assert.Equal(DeterministicGuid.Create(parent, "owner"), DeterministicGuid.Create(parent, "owner"));
        Assert.Equal(DeterministicGuid.Create("owner"), DeterministicGuid.Create(Guid.Empty, "owner"));
    }

    [Fact]
    public void Create_DiffersByParentAndKey()
    {
        var parent = Guid.NewGuid();

        Assert.NotEqual(DeterministicGuid.Create(parent, "owner"), DeterministicGuid.Create(parent, "member"));
        Assert.NotEqual(DeterministicGuid.Create(parent, "owner"), DeterministicGuid.Create(Guid.NewGuid(), "owner"));
        Assert.NotEqual(Guid.Empty, DeterministicGuid.Create(parent, "owner"));
    }

    // Seeded ids are persisted in every environment, so the algorithm must
    // never change. These values were computed outside .NET from
    // SHA-256("{parentId:N}:{key}"), first 16 bytes, little-endian layout.
    [Fact]
    public void Create_ProducesThePinnedValues()
    {
        Assert.Equal(
            Guid.Parse("4b573151-550d-0ef4-4d72-87a497082df3"),
            DeterministicGuid.Create("owner"));
        Assert.Equal(
            Guid.Parse("ee1e4286-d206-c929-f783-4199498cd56e"),
            DeterministicGuid.Create(Guid.Parse("11111111-1111-1111-1111-111111111111"), "owner"));
    }

    [Fact]
    public void Create_KeyIsCaseSensitive()
    {
        Assert.NotEqual(DeterministicGuid.Create("owner"), DeterministicGuid.Create("Owner"));
    }

    [Fact]
    public void Create_RejectsBlankKey()
    {
        Assert.Throws<ArgumentException>(() => DeterministicGuid.Create(Guid.NewGuid(), " "));
    }
}
