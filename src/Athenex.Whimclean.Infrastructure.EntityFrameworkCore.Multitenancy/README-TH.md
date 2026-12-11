# Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Multitenancy

[English](README.md)

การแยกข้อมูลตาม tenant บน EF Core แบบเลือกใช้ได้และไม่ผูกกับ provider สร้างบน `AuditableDbContext` package นี้ไม่ resolve tenant ไม่จัดการสมาชิกภาพ และไม่ขึ้นกับ PostgreSQL หรือ Identity

## การติดตั้ง

```shell
dotnet add package Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Multitenancy
```

- ติดตั้ง provider ฐานข้อมูลแยกต่างหาก เช่น `Athenex.Whimclean.Infrastructure.EntityFrameworkCore.PostgreSQL`
- package นี้อ้างอิง package EF Core ที่ไม่ผูกกับ provider และ `Athenex.Whimclean.Multitenancy.Abstractions`

## สร้าง context ที่รองรับ tenant

```csharp
using Athenex.Whimclean.Application.Context;
using Athenex.Whimclean.Infrastructure.Auditing;
using Athenex.Whimclean.Infrastructure.DomainEvents;
using Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Multitenancy.Persistence;
using Athenex.Whimclean.Multitenancy;
using Microsoft.EntityFrameworkCore;

public sealed class ApplicationDbContext(
    DbContextOptions<ApplicationDbContext> options,
    TimeProvider timeProvider,
    ICurrentUser<Guid> currentUser,
    IAuditActorResolver<Guid, Guid?> auditActorResolver,
    IDomainEventDispatcher domainEventDispatcher,
    ICurrentTenant<Guid> currentTenant)
    : MultiTenantDbContext<Guid, Guid?, Guid>(
        options,
        timeProvider,
        currentUser,
        auditActorResolver,
        domainEventDispatcher,
        currentTenant)
{
    public DbSet<Order> Orders => Set<Order>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(ApplicationDbContext).Assembly);
    }
}
```

`MultiTenantDbContext<TUserId, TActor, TTenantId>` seal `ConfigureAdditionalInfrastructureModel` และ `ValidateInfrastructureWrites` ไว้ เพื่อติดตั้ง query filter ของ tenant และการตรวจการเขียน ส่วน `ConfigureModel` และ `ValidateApplicationWrites` ยังเปิดให้แอปพลิเคชันใช้ได้

entity ที่ tenant เป็นเจ้าของ implement `IMultiTenant<TTenantId>`:

```csharp
public sealed class Order : IMultiTenant<Guid>
{
    public Guid Id { get; init; }
    public Guid TenantId { get; init; }
}
```

## ลงทะเบียน context

package นี้ไม่มีเมธอดลงทะเบียนของตัวเอง ให้ใช้เมธอดของ provider ที่เลือก

PostgreSQL:

```csharp
services.AddPostgreSqlUnitOfWork<ApplicationDbContext>(connectionString);
```

EF provider อื่น:

```csharp
services.AddEntityFrameworkCoreUnitOfWork<ApplicationDbContext>((_, options) =>
    options.UseSqlServer(connectionString));
```

ลงทะเบียน implementation ของ `ICurrentTenant<Guid>`:

- adapter สำหรับ ASP.NET Core multitenancy มีให้ผ่าน `AddAspNetCoreMultitenancy<TUserId, TTenantId>` หลังการอนุญาตตามสมาชิกภาพ
- host ที่ไม่ใช่ HTTP ลงทะเบียน `AmbientCurrentTenant<TTenantId>` จาก package abstractions ได้

## พฤติกรรมการบังคับใช้

**การอ่าน**

- entity type ระดับ root ที่เป็น `IMultiTenant<TTenantId>` ได้ query filter ชื่อ `TenantFilter` (`QueryFilterNames.Tenant`) ระบบข้าม owned type
- query ไม่คืน record ที่ tenant เป็นเจ้าของเลย เมื่อไม่มี tenant ปัจจุบันที่ได้รับอนุญาต filter ต้องการ tenant ที่กำหนดแล้วและ `TenantId` ที่ตรงกัน จึงเป็นแบบ fail closed

**การเขียน**

- record ที่ tenant เป็นเจ้าของซึ่งเพิ่ม แก้ไข หรือลบ ต้องมี tenant ปัจจุบัน มิฉะนั้นการบันทึกจะ throw `CurrentTenantRequiredException`
- ระบบไม่ตรวจการบันทึกที่ไม่แตะ entity ที่ tenant เป็นเจ้าของ
- record ที่ `TenantId` ต่างจาก tenant ปัจจุบันทำให้เกิด `TenantAccessViolationException` record ที่มีการแก้ `TenantId` ก็เช่นกัน ไม่ว่าในทิศทางใด
- การย้าย record ไปยัง tenant อื่นไม่ใช่การเขียนที่ถูกต้องในทุกกรณี
- context ตรวจ `TenantId` แต่ไม่กำหนดหรือเขียนทับค่านี้เลย

**พฤติกรรมที่สืบทอด**

- audit stamp, การบังคับให้มีผู้ใช้ปัจจุบัน, soft delete (`HasAuditStamps()` และ `HasSoftDelete()` ใน `ConfigureModel`), การแปลง concurrency exception และพฤติกรรมของ domain event ยังสืบทอดมาจาก `AuditableDbContext`

## query สำหรับงานดูแลระบบ

query สำหรับงานดูแลระบบที่ได้รับอนุญาตอย่างชัดเจน ปิดเฉพาะ query filter ของ tenant ได้:

```csharp
var acrossTenants = dbContext.Orders
    .IgnoreQueryFilters(["TenantFilter"]);
```

- การปิด filter ไม่ใช่การอนุญาต ให้เก็บการทำงานข้าม tenant ไว้หลัง use case และ policy สำหรับผู้ดูแลระบบที่แยกต่างหาก
- `IncludeSoftDeleted()` ยังคง query filter ของ tenant ไว้
- `IgnoreQueryFilters()` เปล่า ๆ ปิด filter ทั้งสอง

Repository และคู่มือสถาปัตยกรรมฉบับเต็ม: https://github.com/athene-x/Whimclean
