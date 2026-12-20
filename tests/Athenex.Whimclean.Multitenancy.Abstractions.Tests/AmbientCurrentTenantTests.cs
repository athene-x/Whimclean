using Athenex.Whimclean.Multitenancy;

namespace Athenex.Whimclean.Multitenancy.Abstractions.Tests;

public sealed class AmbientCurrentTenantTests
{
    [Fact]
    public void TryGetTenantId_WithoutScope_ResolvesNoTenant()
    {
        var currentTenant = new AmbientCurrentTenant<Guid>();

        Assert.False(currentTenant.TryGetTenantId(out _));
    }

    [Fact]
    public void TryGetTenantId_InsideScope_ResolvesScopedTenant()
    {
        var currentTenant = new AmbientCurrentTenant<Guid>();
        var tenantId = Guid.NewGuid();

        using (AmbientCurrentTenant<Guid>.Begin(tenantId))
        {
            Assert.True(currentTenant.TryGetTenantId(out var resolved));
            Assert.Equal(tenantId, resolved);
        }

        Assert.False(currentTenant.TryGetTenantId(out _));
    }

    [Fact]
    public void Begin_NestsAndRestoresOuterTenant()
    {
        var currentTenant = new AmbientCurrentTenant<Guid>();
        var outerTenantId = Guid.NewGuid();
        var innerTenantId = Guid.NewGuid();

        using (AmbientCurrentTenant<Guid>.Begin(outerTenantId))
        {
            using (AmbientCurrentTenant<Guid>.Begin(innerTenantId))
            {
                Assert.True(currentTenant.TryGetTenantId(out var inner));
                Assert.Equal(innerTenantId, inner);
            }

            Assert.True(currentTenant.TryGetTenantId(out var outer));
            Assert.Equal(outerTenantId, outer);
        }
    }

    [Fact]
    public async Task Begin_FlowsAcrossAwaitsButNotToSiblings()
    {
        var currentTenant = new AmbientCurrentTenant<Guid>();
        var tenantId = Guid.NewGuid();

        using (AmbientCurrentTenant<Guid>.Begin(tenantId))
        {
            await Task.Yield();

            Assert.True(currentTenant.TryGetTenantId(out var resolved));
            Assert.Equal(tenantId, resolved);
        }

        await Task.Run(() =>
            Assert.False(currentTenant.TryGetTenantId(out _)));
    }

    [Fact]
    public void Begin_RejectsNullTenantId()
    {
        Assert.Throws<ArgumentNullException>(
            () => AmbientCurrentTenant<string>.Begin(null!));
    }

    [Fact]
    public void Begin_RejectsDefaultTenantId()
    {
        var guid = Assert.Throws<ArgumentException>(
            () => AmbientCurrentTenant<Guid>.Begin(Guid.Empty));
        var number = Assert.Throws<ArgumentException>(
            () => AmbientCurrentTenant<int>.Begin(0));

        Assert.Equal("tenantId", guid.ParamName);
        Assert.Equal("tenantId", number.ParamName);
        Assert.False(new AmbientCurrentTenant<Guid>().TryGetTenantId(out _));
    }

    [Fact]
    public void Dispose_Twice_DoesNotOverrideALaterScope()
    {
        var currentTenant = new AmbientCurrentTenant<Guid>();
        var firstTenantId = Guid.NewGuid();
        var secondTenantId = Guid.NewGuid();

        var first = AmbientCurrentTenant<Guid>.Begin(firstTenantId);
        first.Dispose();

        using (AmbientCurrentTenant<Guid>.Begin(secondTenantId))
        {
            first.Dispose();

            Assert.True(currentTenant.TryGetTenantId(out var resolved));
            Assert.Equal(secondTenantId, resolved);
        }

        Assert.False(currentTenant.TryGetTenantId(out _));
    }

    [Fact]
    public async Task Begin_InsideAsyncMethod_DoesNotReachTheCaller()
    {
        var currentTenant = new AmbientCurrentTenant<Guid>();

        using var scope = await BeginAsync(Guid.NewGuid());

        Assert.False(currentTenant.TryGetTenantId(out _));
    }

    private static async Task<IDisposable> BeginAsync(Guid tenantId)
    {
        await Task.Yield();
        return AmbientCurrentTenant<Guid>.Begin(tenantId);
    }
}
