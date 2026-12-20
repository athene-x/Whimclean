using Athenex.Whimclean.Api.AspNetCore;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

// Declared outside any namespace, like a record in a top-level Program.cs.
public sealed class GlobalNamespaceRequest
{
    public string? Name { get; set; }
}

public sealed class GlobalNamespaceRequestValidator : AbstractValidator<GlobalNamespaceRequest>
{
    public GlobalNamespaceRequestValidator() => RuleFor(request => request.Name).NotEmpty();
}

namespace Systematic.Orders
{
    // A namespace that only starts with "System" belongs to the application.
    public sealed class SystematicRequest
    {
        public string? Name { get; set; }
    }

    public sealed class SystematicRequestValidator : AbstractValidator<SystematicRequest>
    {
        public SystematicRequestValidator() => RuleFor(request => request.Name).NotEmpty();
    }
}

namespace Athenex.Whimclean.Api.AspNetCore.Tests.Validation
{
    public sealed class RequestValidationCandidateTests
    {
        [Fact]
        public async Task WithRequestValidation_ValidatesATypeInTheGlobalNamespace()
        {
            var status = await InvokeAsync(([AsParameters] GlobalNamespaceRequest request) => Results.Ok());

            Assert.Equal(StatusCodes.Status400BadRequest, status);
        }

        [Fact]
        public async Task WithRequestValidation_ValidatesANamespaceThatOnlyStartsWithSystem()
        {
            var status = await InvokeAsync(([AsParameters] Systematic.Orders.SystematicRequest request) => Results.Ok());

            Assert.Equal(StatusCodes.Status400BadRequest, status);
        }

        private static async Task<int> InvokeAsync(Delegate handler)
        {
            var builder = WebApplication.CreateBuilder();
            builder.Services.AddApiValidatorsFromAssemblyContaining<RequestValidationCandidateTests>();
            var app = builder.Build();
            app.MapApiGroup().MapGet("things", handler);

            var endpoint = ((IEndpointRouteBuilder)app).DataSources
                .SelectMany(source => source.Endpoints)
                .OfType<RouteEndpoint>()
                .Single(candidate => candidate.RoutePattern.RawText!.EndsWith("things", StringComparison.Ordinal));

            await using var scope = app.Services.CreateAsyncScope();
            var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
            context.Request.Method = HttpMethods.Get;
            context.Response.Body = new MemoryStream();

            await endpoint.RequestDelegate!(context);

            return context.Response.StatusCode;
        }
    }
}
