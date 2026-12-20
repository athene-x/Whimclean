using System.Security.Claims;
using Athenex.Whimclean.Application.Context;
using Athenex.Whimclean.Multitenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace Athenex.Whimclean.Api.AspNetCore.Multitenancy.Tests;

public sealed class TenantContextTests
{
    [Fact]
    public void TryGetTenantId_WithoutRequestTenant_UsesTheAmbientScope()
    {
        var tenantId = Guid.NewGuid();
        var tenantContext = new TenantContext<Guid>();

        using (AmbientCurrentTenant<Guid>.Begin(tenantId))
        {
            Assert.True(tenantContext.TryGetTenantId(out var current));
            Assert.Equal(tenantId, current);
        }

        Assert.False(tenantContext.TryGetTenantId(out _));
    }

    [Fact]
    public async Task TryGetTenantId_PrefersTheEstablishedRequestTenantOverTheAmbientScope()
    {
        var requestTenantId = Guid.NewGuid();
        var tenantContext = await AuthorizeAsync(requestTenantId);

        using (AmbientCurrentTenant<Guid>.Begin(Guid.NewGuid()))
        {
            Assert.True(tenantContext.TryGetTenantId(out var current));
            Assert.Equal(requestTenantId, current);
        }
    }

    [Fact]
    public async Task RequestedTenant_NeverFallsBackToTheAmbientScope()
    {
        var tenantContext = new TenantContext<Guid>();
        await new TenantResolutionMiddleware<Guid>(_ => Task.CompletedTask)
            .InvokeAsync(new DefaultHttpContext(), new NoResolver(), tenantContext);

        using (AmbientCurrentTenant<Guid>.Begin(Guid.NewGuid()))
        {
            Assert.False(((IRequestedTenant<Guid>)tenantContext).TryGetTenantId(out _));
        }
    }

    private static async Task<TenantContext<Guid>> AuthorizeAsync(Guid tenantId)
    {
        var tenantContext = new TenantContext<Guid>();
        await new TenantResolutionMiddleware<Guid>(_ => Task.CompletedTask)
            .InvokeAsync(new DefaultHttpContext(), new FixedResolver(tenantId), tenantContext);

        var requirement = new TenantMemberRequirement();
        var authorizationContext = new AuthorizationHandlerContext(
            [requirement],
            new ClaimsPrincipal(),
            resource: null);
        await new TenantMemberAuthorizationHandler<Guid, Guid>(
                new FixedCurrentUser(),
                tenantContext,
                new AllowAll(),
                tenantContext)
            .HandleAsync(authorizationContext);

        Assert.True(authorizationContext.HasSucceeded);
        return tenantContext;
    }

    private sealed class FixedResolver(Guid tenantId) : IRequestedTenantResolver<Guid>
    {
        public bool TryResolve(HttpContext httpContext, out Guid resolvedTenantId)
        {
            resolvedTenantId = tenantId;
            return true;
        }
    }

    private sealed class NoResolver : IRequestedTenantResolver<Guid>
    {
        public bool TryResolve(HttpContext httpContext, out Guid resolvedTenantId)
        {
            resolvedTenantId = default;
            return false;
        }
    }

    private sealed class FixedCurrentUser : ICurrentUser<Guid>
    {
        public bool TryGetUserId(out Guid userId)
        {
            userId = Guid.NewGuid();
            return true;
        }
    }

    private sealed class AllowAll : ITenantAccessValidator<Guid, Guid>
    {
        public Task<bool> HasAccessAsync(Guid userId, Guid tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
    }
}

public sealed class RegistrationTests
{
    [Fact]
    public void AddAspNetCoreMultitenancy_CalledTwice_RegistersOneHandlerAndOneCurrentTenant()
    {
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions
            .AddScoped<ICurrentTenant<Guid>, AmbientCurrentTenant<Guid>>(services);

        services.AddAspNetCoreMultitenancy<Guid, Guid>();
        services.AddAspNetCoreMultitenancy<Guid, Guid>();

        Assert.Single(services, descriptor =>
            descriptor.ServiceType == typeof(IAuthorizationHandler) &&
            descriptor.ImplementationType == typeof(TenantMemberAuthorizationHandler<Guid, Guid>));
        var currentTenant = Assert.Single(services, descriptor => descriptor.ServiceType == typeof(ICurrentTenant<Guid>));
        Assert.NotNull(currentTenant.ImplementationFactory);
        Assert.Single(services, descriptor => descriptor.ServiceType == typeof(TenantContext<Guid>));
        Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IRequestedTenant<Guid>));
    }
}
