# Athenex.Whimclean.Api.AspNetCore.Multitenancy

[English](README.md)

การ resolve tenant และการอนุญาตตาม membership สำหรับ Whimclean API บน ASP.NET Core package นี้เป็นตัวเลือกเสริม

package นี้ไม่สร้างตาราง tenant ไม่จัดการ membership และไม่ตัดสินว่าผู้ใช้ Identity เป็นแบบ global หรือเฉพาะ tenant ค่าเริ่มต้นที่แนะนำคือผู้ใช้ authentication แบบ global ร่วมกับ membership ของ tenant ที่แอปพลิเคชันผู้ใช้งานเป็นเจ้าของ

## ติดตั้ง

```shell
dotnet add package Athenex.Whimclean.Api.AspNetCore.Multitenancy
```

package นี้พึ่งพา:

- `Athenex.Whimclean.Api.AspNetCore` เพื่อให้ error response ของ tenant สม่ำเสมอ
- `Athenex.Whimclean.Multitenancy.Abstractions` ซึ่งมี contract ของ multitenancy ที่ไม่มี dependency

package นี้ไม่มีโค้ดของ FastEndpoints และใช้ได้ทั้งกับ FastEndpoints และ Minimal APIs

## implement การตรวจสอบ membership

แอปพลิเคชันผู้ใช้งานเป็นเจ้าของ tenant และ membership ให้ implement กฎการอนุญาตของแอปผ่าน `ITenantAccessValidator<TUserId, TTenantId>`:

```csharp
using Athenex.Whimclean.Multitenancy;
using Microsoft.EntityFrameworkCore;

public sealed class TenantMembershipAccessValidator(
    AuthenticationDbContext dbContext)
    : ITenantAccessValidator<Guid, Guid>
{
    public Task<bool> HasAccessAsync(
        Guid userId,
        Guid tenantId,
        CancellationToken cancellationToken = default) =>
        dbContext.TenantMemberships.AnyAsync(
            membership =>
                membership.UserId == userId &&
                membership.TenantId == tenantId &&
                membership.IsActive,
            cancellationToken);
}
```

- ใส่การตรวจสถานะ tenant, วันหมดอายุของ membership, การระงับ หรือสิทธิ์การใช้งานไว้ที่นี่เมื่อจำเป็น
- implementation ควร fail closed: คืน `false` สำหรับผู้ใช้หรือ tenant ที่ไม่รู้จัก

## ลงทะเบียนการเชื่อมต่อกับ API

```csharp
using Athenex.Whimclean.Api.AspNetCore;
using Athenex.Whimclean.Api.AspNetCore.Multitenancy;
using Athenex.Whimclean.Multitenancy;

builder.Services.AddMinimalApi();
builder.Services.AddAspNetCoreMultitenancy<Guid, Guid>();
builder.Services.AddHeaderTenantResolution<Guid>(options =>
    options.HeaderName = "X-Tenant-Id");
builder.Services.AddScoped<
    ITenantAccessValidator<Guid, Guid>,
    TenantMembershipAccessValidator>();
```

generic argument ตัวแรกคือชนิด ID ของ current user ตัวที่สองคือชนิด ID ของ tenant

### service และ policy

`AddAspNetCoreMultitenancy` ลงทะเบียน:

- `TenantContext<TTenantId>` แบบ scoped ซึ่งใช้ได้ทั้งในฐานะ `IRequestedTenant<TTenantId>` และ `ICurrentTenant<TTenantId>`
- authorization policy `TenantMember`
- authorization handler สำหรับ membership
- การ map exception ของ tenant ให้เป็นรูปแบบ error มาตรฐานของ API

การเรียกครั้งที่สองไม่ลงทะเบียนอะไรซ้ำ และ tenant context จะแทนที่ `ICurrentTenant<TTenantId>` ที่ลงทะเบียนไว้ก่อน

เปลี่ยนชื่อ policy ได้ผ่านพารามิเตอร์ `policyName` ส่วน `MultitenancyPolicies.TenantMember` เก็บค่าเริ่มต้น

เมื่ออยู่นอก request หรือก่อนที่ policy จะทำงาน `ICurrentTenant<TTenantId>` จะ fall back ไปใช้ scope ของ `AmbientCurrentTenant<TTenantId>.Begin` background service ใน API host จึงจำกัดงานให้อยู่ใน tenant ด้วย `Begin` ได้ tenant ที่ policy กำหนดแล้วมาก่อนเสมอ และ `IRequestedTenant<TTenantId>` ไม่ fall back

### header resolver

`AddHeaderTenantResolution<TTenantId>` ลงทะเบียน `HeaderRequestedTenantResolver<TTenantId>` เป็น `IRequestedTenantResolver<TTenantId>` การลงทะเบียนใช้ `TryAddScoped` ดังนั้น resolver ที่มีอยู่แล้วจะชนะ

- ชื่อ header มีค่าเริ่มต้นเป็น `X-Tenant-Id` (`HeaderTenantResolutionOptions.HeaderName`)
- ระบบ parse ค่าด้วย invariant culture
- ต้องมีค่า header หนึ่งค่าพอดี
- ถ้าไม่มี header ระบบจะไม่ resolve tenant ใดเลย
- ถ้า header ซ้ำ ระบบถือว่ากำกวม และจะไม่ resolve tenant ใดเลย
- id ที่เป็นค่า default (ว่าง) เช่น `00000000-0000-0000-0000-000000000000` จะไม่ resolve tenant ใดเลย policy `TenantMember` จึงตอบ 403 middleware ของการ resolve และ policy ก็ข้าม id ที่เป็นค่า default จาก resolver ที่เขียนเองด้วย

## ลำดับ middleware

authentication ต้องระบุผู้ใช้ให้ได้ก่อนที่การอนุญาตตาม membership ของ tenant จะทำงาน:

```csharp
app.UseApiErrorHandling();
app.UseAuthentication();
app.UseTenantResolution<Guid>();
app.UseAuthorization();
app.UseMinimalApi();
```

แอปพลิเคชันแบบ FastEndpoints ลงทะเบียน `AddFastEndpointsApi` และเรียก `UseFastEndpointsApi` ในตำแหน่งเดียวกัน

resolver เพียงบันทึก tenant ที่ request ขอมาเท่านั้น `ICurrentTenant<Guid>` ยังว่างอยู่จนกว่าผู้ใช้ที่ยืนยันตัวตนแล้วจะผ่าน access validator

## ป้องกัน endpoint ของ tenant

```csharp
using Athenex.Whimclean.Api.AspNetCore;
using Athenex.Whimclean.Api.AspNetCore.Multitenancy;

var tenantApi = app.MapApiGroup()
    .RequireAuthorization(MultitenancyPolicies.TenantMember);

tenantApi.MapGet("orders", () => Results.Ok());
```

endpoint ของ FastEndpoints ใช้ policy เดียวกันด้วย `Policies(MultitenancyPolicies.TenantMember)` ในเมธอด `Configure`

EF context ที่รองรับ tenant และ resolve ระหว่าง endpoint จะได้รับ `ICurrentTenant<TTenantId>` ที่ผ่านการอนุญาตแล้วจาก request scope เดียวกัน

## ใช้ resolver จาก route, host หรือ claim

แทนที่ header resolver โดย implement `IRequestedTenantResolver<TTenantId>`:

```csharp
using Athenex.Whimclean.Api.AspNetCore.Multitenancy;
using Microsoft.AspNetCore.Http;

public sealed class RouteTenantResolver
    : IRequestedTenantResolver<Guid>
{
    public bool TryResolve(HttpContext context, out Guid tenantId) =>
        Guid.TryParse(
            context.Request.RouteValues["tenantId"]?.ToString(),
            out tenantId);
}

services.AddScoped<IRequestedTenantResolver<Guid>, RouteTenantResolver>();
```

อย่าเรียก `AddHeaderTenantResolution` เมื่อต้องการให้ resolver ที่เขียนเองเป็นแหล่งเดียว

## resolve tenant จาก slug

deployment ที่ให้บริการแต่ละ tenant จาก path (`/acme/...`) หรือ hostname จะส่งต่อ slug มาใน header จากนั้น API จะ map slug เป็น id ของ tenant:

```csharp
using Athenex.Whimclean.Api.AspNetCore.Multitenancy;
using Microsoft.EntityFrameworkCore;

public sealed class TenantSlugLookup(ApplicationDbContext dbContext) : ITenantSlugLookup<Guid>
{
    public async ValueTask<Guid> FindBySlugAsync(string slug, CancellationToken ct = default) =>
        await dbContext.Tenants
            .Where(tenant => tenant.Slug == slug)
            .Select(tenant => tenant.Id)
            .SingleOrDefaultAsync(ct);
}

builder.Services.AddAspNetCoreMultitenancy<Guid, Guid>();
builder.Services.AddHeaderTenantResolution<Guid>();          // optional: X-Tenant-Id still works
builder.Services.AddSlugTenantResolution();                  // X-Tenant-Slug
builder.Services.AddScoped<ITenantSlugLookup<Guid>, TenantSlugLookup>();

app.UseApiErrorHandling();
app.UseAuthentication();
app.UseTenantResolution<Guid>();
app.UseSlugTenantResolution<Guid>();
app.UseAuthorization();
```

`AddSlugTenantResolution` ไม่เป็น generic เมธอดนี้ลงทะเบียนเพียง `SlugTenantResolutionOptions` (ชื่อ header ค่าเริ่มต้น `X-Tenant-Slug`) ชนิด id ของ tenant ระบุที่ `UseSlugTenantResolution<TTenantId>` และ `ITenantSlugLookup<TTenantId>`

- slug มาถึงในสภาพที่ตัดช่องว่างและเป็นตัวพิมพ์เล็กแล้ว
- slug middleware ไม่บันทึกอะไรเมื่อมี tenant ที่ resolve ไว้แล้ว ดังนั้น header ที่ระบุ id โดยตรงจะชนะ
- identifier ที่เป็นค่า default (ว่าง) หมายถึงไม่มี tenant นั้น
- เช่นเดียวกับ header ของ id ต้องมีค่า header ของ slug หนึ่งค่าพอดี ถ้า header ซ้ำ ระบบจะไม่ resolve tenant ใดเลย
- เช่นเดียวกับ header resolver slug middleware เพียงบันทึก claim เท่านั้น policy `TenantMember` ยังเป็นผู้ตรวจ membership

## error response

| เงื่อนไข | HTTP | code |
| --- | ---: | --- |
| `CurrentTenantRequiredException` | 403 | `Tenancy.CurrentTenantRequired` |
| `TenantAccessViolationException` | 403 | `Tenancy.AccessDenied` |
| ไม่มี tenant ที่ request ขอมา หรือ tenant นั้นถูกปฏิเสธ ซึ่งทำให้ policy `TenantMember` ไม่ผ่าน | 403 | `Authorization.Forbidden` ซึ่งเป็น body 403 มาตรฐาน |

Repository และคู่มือสถาปัตยกรรมฉบับเต็ม: https://github.com/athene-x/Whimclean
