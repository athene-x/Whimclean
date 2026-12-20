using Athenex.Whimclean.Application.Context;
using Athenex.Whimclean.Multitenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Athenex.Whimclean.Api.AspNetCore.Multitenancy.Tests;

public sealed class MultitenancyTests
{
    [Fact]
    public void HeaderResolver_ParsesConfiguredTenantIdentifier()
    {
        var tenantId = Guid.NewGuid();
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Organization"] = tenantId.ToString();
        var resolver = new HeaderRequestedTenantResolver<Guid>(
            Options.Create(new HeaderTenantResolutionOptions
            {
                HeaderName = "X-Organization"
            }));

        var resolved = resolver.TryResolve(context, out var resolvedTenantId);

        Assert.True(resolved);
        Assert.Equal(tenantId, resolvedTenantId);
    }

    [Fact]
    public void HeaderResolver_RejectsRepeatedTenantHeader()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Tenant-Id"] = new[]
        {
            Guid.NewGuid().ToString(),
            Guid.NewGuid().ToString()
        };
        var resolver = new HeaderRequestedTenantResolver<Guid>(
            Options.Create(new HeaderTenantResolutionOptions()));

        var resolved = resolver.TryResolve(context, out _);

        Assert.False(resolved);
    }

    [Fact]
    public void HeaderResolver_RejectsDefaultTenantIdentifier()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Tenant-Id"] = Guid.Empty.ToString();
        var resolver = new HeaderRequestedTenantResolver<Guid>(
            Options.Create(new HeaderTenantResolutionOptions()));

        Assert.False(resolver.TryResolve(context, out _));
    }

    [Fact]
    public async Task TenantMemberHandler_WithDefaultRequestedTenant_LeavesRequirementUnmet()
    {
        var tenantContext = new TenantContext<Guid>();
        var validator = new TokenCapturingAccessValidator();
        var authorizationContext = new AuthorizationHandlerContext(
            [new TenantMemberRequirement()],
            new System.Security.Claims.ClaimsPrincipal(),
            resource: null);
        var handler = new TenantMemberAuthorizationHandler<Guid, Guid>(
            new FixedCurrentUser(Guid.NewGuid()),
            new FixedRequestedTenant(Guid.Empty),
            validator,
            tenantContext);

        await handler.HandleAsync(authorizationContext);

        Assert.False(authorizationContext.HasSucceeded);
        Assert.False(validator.WasCalled);
        Assert.False(tenantContext.TryGetTenantId(out _));
    }

    [Fact]
    public async Task TenantMemberHandler_EstablishesAuthorizedTenant()
    {
        var userId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var tenantContext = new TenantContext<Guid>();
        var requirement = new TenantMemberRequirement();
        var authorizationContext = new AuthorizationHandlerContext(
            [requirement],
            new System.Security.Claims.ClaimsPrincipal(),
            resource: null);
        var handler = new TenantMemberAuthorizationHandler<Guid, Guid>(
            new FixedCurrentUser(userId),
            new FixedRequestedTenant(tenantId),
            new FixedAccessValidator(hasAccess: true),
            tenantContext);

        await handler.HandleAsync(authorizationContext);

        Assert.True(authorizationContext.HasSucceeded);
        Assert.True(tenantContext.TryGetTenantId(out var currentTenantId));
        Assert.Equal(tenantId, currentTenantId);
    }

    [Fact]
    public async Task TenantMemberHandler_DoesNotEstablishUnauthorizedTenant()
    {
        var tenantContext = new TenantContext<Guid>();
        var requirement = new TenantMemberRequirement();
        var authorizationContext = new AuthorizationHandlerContext(
            [requirement],
            new System.Security.Claims.ClaimsPrincipal(),
            resource: null);
        var handler = new TenantMemberAuthorizationHandler<Guid, Guid>(
            new FixedCurrentUser(Guid.NewGuid()),
            new FixedRequestedTenant(Guid.NewGuid()),
            new FixedAccessValidator(hasAccess: false),
            tenantContext);

        await handler.HandleAsync(authorizationContext);

        Assert.False(authorizationContext.HasSucceeded);
        Assert.False(tenantContext.TryGetTenantId(out _));
    }

    [Fact]
    public async Task TenantMemberHandler_WithoutRequestedTenant_LeavesRequirementUnmet()
    {
        var tenantContext = new TenantContext<Guid>();
        var requirement = new TenantMemberRequirement();
        var authorizationContext = new AuthorizationHandlerContext(
            [requirement],
            new System.Security.Claims.ClaimsPrincipal(),
            resource: null);
        var handler = new TenantMemberAuthorizationHandler<Guid, Guid>(
            new FixedCurrentUser(Guid.NewGuid()),
            new NoRequestedTenant(),
            new FixedAccessValidator(hasAccess: true),
            tenantContext);

        await handler.HandleAsync(authorizationContext);

        Assert.False(authorizationContext.HasSucceeded);
        Assert.False(tenantContext.TryGetTenantId(out _));
    }

    [Fact]
    public async Task TenantMemberHandler_ForwardsTheRequestAbortedToken()
    {
        using var cancellationSource = new CancellationTokenSource();
        var httpContext = new DefaultHttpContext
        {
            RequestAborted = cancellationSource.Token
        };
        var validator = new TokenCapturingAccessValidator();
        var requirement = new TenantMemberRequirement();
        var authorizationContext = new AuthorizationHandlerContext(
            [requirement],
            new System.Security.Claims.ClaimsPrincipal(),
            httpContext);
        var handler = new TenantMemberAuthorizationHandler<Guid, Guid>(
            new FixedCurrentUser(Guid.NewGuid()),
            new FixedRequestedTenant(Guid.NewGuid()),
            validator,
            new TenantContext<Guid>());

        await handler.HandleAsync(authorizationContext);

        Assert.Equal(cancellationSource.Token, validator.CapturedToken);
    }

    [Theory]
    [InlineData(typeof(CurrentTenantRequiredException), "Tenancy.CurrentTenantRequired")]
    [InlineData(typeof(TenantAccessViolationException), "Tenancy.AccessDenied")]
    public void ExceptionMapper_MapsTenantException(
        Type exceptionType,
        string expectedCode)
    {
        var exception = Assert.IsAssignableFrom<Exception>(
            Activator.CreateInstance(exceptionType));
        var mapper = new TenantApiExceptionMapper();

        var mapped = mapper.TryMap(exception, out var mapping);

        Assert.True(mapped);
        Assert.Equal(StatusCodes.Status403Forbidden, mapping.StatusCode);
        Assert.Equal(expectedCode, mapping.Response.Code);
    }

    private sealed class FixedCurrentUser(Guid userId)
        : ICurrentUser<Guid>
    {
        public bool TryGetUserId(out Guid resolvedUserId)
        {
            resolvedUserId = userId;
            return true;
        }
    }

    private sealed class FixedRequestedTenant(Guid tenantId)
        : IRequestedTenant<Guid>
    {
        public bool TryGetTenantId(out Guid resolvedTenantId)
        {
            resolvedTenantId = tenantId;
            return true;
        }
    }

    private sealed class FixedAccessValidator(bool hasAccess)
        : ITenantAccessValidator<Guid, Guid>
    {
        public Task<bool> HasAccessAsync(
            Guid userId,
            Guid tenantId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(hasAccess);
    }

    private sealed class NoRequestedTenant : IRequestedTenant<Guid>
    {
        public bool TryGetTenantId(out Guid resolvedTenantId)
        {
            resolvedTenantId = default;
            return false;
        }
    }

    private sealed class TokenCapturingAccessValidator
        : ITenantAccessValidator<Guid, Guid>
    {
        public CancellationToken CapturedToken { get; private set; }

        public bool WasCalled { get; private set; }

        public Task<bool> HasAccessAsync(
            Guid userId,
            Guid tenantId,
            CancellationToken cancellationToken = default)
        {
            CapturedToken = cancellationToken;
            WasCalled = true;
            return Task.FromResult(true);
        }
    }
}
