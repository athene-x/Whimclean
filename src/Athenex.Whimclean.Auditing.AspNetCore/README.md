# Athenex.Whimclean.Auditing.AspNetCore

[ภาษาไทย](https://github.com/athene-x/Whimclean/blob/main/src/Athenex.Whimclean.Auditing.AspNetCore/README-TH.md)

Supplies `Athenex.Whimclean.Auditing` with what the current HTTP request knows about the caller.

## Install

```shell
dotnet add package Athenex.Whimclean.Auditing.AspNetCore
```

## Register

```csharp
using Athenex.Whimclean.Auditing;
using Athenex.Whimclean.Auditing.AspNetCore;

services.AddAuditing<Guid, Guid>();
services.AddHttpAuditRequestContext();
```

`AddHttpAuditRequestContext` registers the HTTP context accessor and replaces the `IAuditRequestContext` registration, so it works before or after `AddAuditing`.

`HttpAuditRequestContext` replaces the null context registered by `AddAuditing`.

## What the context reads

`HttpAuditRequestContext` reads:

- The actor name, when the principal is authenticated. It comes from the `name` claim, then `email`, then `ClaimTypes.Email` (what `email` becomes when the scheme maps inbound claims), then the identity name.
- The correlation id. It comes from `X-Correlation-Id` (`HttpAuditRequestContext.CorrelationHeader`), then `X-Request-Id` (`HttpAuditRequestContext.RequestIdHeader`), then the request trace identifier. A header value that is not printable ASCII without spaces is skipped.
- The remote address and the `User-Agent` header. An IPv4 client the server received over IPv6 (`::ffff:203.0.113.5`, common when Kestrel listens on `[::]`) is recorded as IPv4 (`203.0.113.5`).

## Behavior

- Blank claims and headers count as absent.
- Every value is null outside a request, so background work keeps working.
- Behind a reverse proxy the remote address is the proxy's unless the application trusts it. Register `AddTrustedProxies` from `Athenex.Whimclean.Api.AspNetCore` and call `app.UseForwardedHeaders()` first. Entries then record the client's address.

Repository and full architecture guide: https://github.com/athene-x/Whimclean
