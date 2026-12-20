# Athenex.Whimclean.Auditing.EntityFrameworkCore

[English](README.md)

ที่เก็บ audit log ของ `Athenex.Whimclean.Auditing` ด้วย EF Core ใช้ได้กับ provider แบบ relational ของ EF Core ทุกตัว

แพ็กเกจนี้มี:

- การ map ตารางของ `AuditLog<TUserId, TTenantId>`
- `IAuditLogWriter<TUserId, TTenantId>` ที่ commit แต่ละรายการผ่าน `DbContext` ของตัวเอง นอก unit of work ของ command

## ติดตั้ง

```shell
dotnet add package Athenex.Whimclean.Auditing.EntityFrameworkCore
```

แพ็กเกจนี้พึ่ง `Athenex.Whimclean.Auditing`, `Microsoft.EntityFrameworkCore` และ `Microsoft.EntityFrameworkCore.Relational` แอปพลิเคชันเป็นผู้จัดหา database provider

## ลงทะเบียน

```csharp
using Athenex.Whimclean.Auditing;
using Athenex.Whimclean.Auditing.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

services.AddAuditing<Guid, Guid>();
services.AddEntityFrameworkCoreAuditLog<Guid, Guid>(
    options => options.UseNpgsql(connectionString));
```

`AddEntityFrameworkCoreAuditLog<TUserId, TTenantId>` ลงทะเบียน writer ถ้ามี writer ลงทะเบียนไว้ก่อนแล้ว ระบบใช้ตัวนั้น แอปพลิเคชันจึงยังใช้ writer ของตัวเองได้

## map ตาราง

context ของ writer ไม่สร้างตาราง ให้ใช้ configuration เดียวกันใน context ที่เป็นเจ้าของ migration:

```csharp
using Athenex.Whimclean.Auditing.EntityFrameworkCore;

protected override void OnModelCreating(ModelBuilder modelBuilder)
{
    base.OnModelCreating(modelBuilder);
    modelBuilder.ApplyConfiguration(new AuditLogConfiguration<Guid, Guid>());
}
```

`AuditLogConfiguration<TUserId, TTenantId>` map ดังนี้:

| ส่วน | การ map |
| --- | --- |
| ตาราง | `AuditLogs` |
| key | `Id` ซึ่งฐานข้อมูลไม่สร้างค่าให้เลย |
| column ข้อความ | ขนาดตามค่า `AuditLog<,>.Maximum…Length` entity ตัดข้อความให้พอดีกับขนาดเหล่านั้น การเขียนจึงไม่ล้มเหลวเพราะความยาวเลย |
| `ActorType`, `Result` | เก็บเป็นชื่อ ความยาว `AuditLogConfiguration<,>.EnumNameLength` (20) |
| `Changes`, `Metadata` | ข้อความไม่จำกัดความยาว ใช้ column type ค่าเริ่มต้นของ provider |
| index | `OccurredAt`, `TenantId`, `ActorId` และ `EntityType` คู่กับ `EntityId` |

## เปลี่ยนการ map

สืบทอดจาก configuration แก้เฉพาะส่วนที่ต่าง แล้วลงทะเบียน type ที่สืบทอดนั้น เพื่อให้ writer และ migration ตรงกัน:

```csharp
using Athenex.Whimclean.Auditing;
using Athenex.Whimclean.Auditing.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public sealed class AuditLogMapping : AuditLogConfiguration<Guid, Guid>
{
    public override void Configure(EntityTypeBuilder<AuditLog<Guid, Guid>> builder)
    {
        base.Configure(builder);

        builder.Property(entry => entry.Changes).HasColumnType("jsonb");
        builder.Property(entry => entry.Metadata).HasColumnType("jsonb");
    }
}

services.AddEntityFrameworkCoreAuditLog<Guid, Guid, AuditLogMapping>(
    options => options.UseNpgsql(connectionString));
```

- ใน context ที่ทำ migration ให้ใช้ `new AuditLogMapping()` แทนค่าเริ่มต้น `ApplyConfigurationsFromAssembly` ก็หาเจอเช่นกัน
- type argument ตัวที่สามรับ `IEntityTypeConfiguration<AuditLog<TUserId, TTenantId>>` ใดก็ได้ที่มี public constructor แบบไม่มี parameter แอปพลิเคชันที่มี configuration ของตัวเองอยู่แล้วจึงใช้ต่อได้

context ของ writer สร้าง model จาก configuration นั้นอย่างเดียว การตั้งค่าของ context ที่ทำ migration จึงไม่มีผลกับมัน:

- schema เริ่มต้นที่ตั้งด้วย `HasDefaultSchema("app")` ไม่มีผล ให้ระบุ schema ใน configuration แทน ด้วย `builder.ToTable("AuditLogs", "app")`
- naming convention ที่เพิ่มผ่าน options เช่น `UseSnakeCaseNamingConvention()` มีผลเฉพาะเมื่อ `configureDbContext` เพิ่มด้วย: `options => options.UseNpgsql(connectionString).UseSnakeCaseNamingConvention()`
- convention ที่เพิ่มใน `ConfigureConventions` ของ context ที่ทำ migration ไม่มีผล ให้ตั้งสิ่งที่มันเปลี่ยนไว้ใน configuration

## พฤติกรรม

- การเขียนแต่ละครั้งใช้ context ใหม่ที่ map เฉพาะตาราง audit รายการจึง commit บน connection ของตัวเอง
- command ที่ล้มเหลวและ roll back ยังเหลือรายการ audit ของมันไว้ รวมถึง command ที่อยู่ใน `TransactionScope` เพราะ writer ระงับ ambient transaction ไว้
- การเขียน audit ที่ล้มเหลวไม่ทิ้งอะไรค้างไว้ให้การเขียนครั้งถัดไป
- context ของ writer ไม่ได้เป็น service `dotnet ef` จึงยังแสดงเฉพาะ context ของแอปพลิเคชัน

Repository และคู่มือสถาปัตยกรรมฉบับเต็ม: https://github.com/athene-x/Whimclean
