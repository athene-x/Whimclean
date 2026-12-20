# Athenex.Whimclean.Auditing

[English](README.md)

Audit log สำหรับแอปพลิเคชันที่ใช้ Mediator ระบบบันทึกทุก command ที่ทำเครื่องหมายว่าต้อง audit พร้อมผู้กระทำ เป้าหมาย ผลลัพธ์ และการเปลี่ยนแปลงของ field ที่ domain event รายงาน ระบบบันทึกไม่ว่า command นั้นจะสำเร็จ ล้มเหลว หรือ throw

ระบบเขียนรายการนอก unit of work ของ command ความพยายามที่ล้มเหลวจึงยังทิ้งร่องรอยไว้ ขณะที่การเปลี่ยนแปลงของมันเอง roll back

## ติดตั้ง

```shell
dotnet add package Athenex.Whimclean.Auditing
dotnet add package Athenex.Whimclean.Auditing.AspNetCore            # in the API host
dotnet add package Athenex.Whimclean.Auditing.EntityFrameworkCore   # EF Core storage
```

แพ็กเกจนี้ขึ้นกับ `Athenex.Whimclean.Application`, `Athenex.Whimclean.Domain`, `Athenex.Whimclean.Infrastructure`, `Mediator.Abstractions` และ `Microsoft.Extensions.Logging.Abstractions` แอปพลิเคชันเป็นผู้จัดหา Mediator source generator เช่นเดียวกับที่ทำสำหรับ `Athenex.Whimclean.Mediator`

## ลงทะเบียน

```csharp
using Athenex.Whimclean.Auditing;
using Athenex.Whimclean.Auditing.AspNetCore;
using Athenex.Whimclean.Auditing.EntityFrameworkCore;
using Athenex.Whimclean.Mediator;
using Microsoft.EntityFrameworkCore;

services
    .AddAuditing<Guid, Guid>()
    .AddMediatorDomainEventDispatcher()
    .AddUnitOfWorkBehavior();
services.AddEntityFrameworkCoreAuditLog<Guid, Guid>(   // Athenex.Whimclean.Auditing.EntityFrameworkCore
    options => options.UseNpgsql(connectionString));
services.AddHttpAuditRequestContext();                 // Athenex.Whimclean.Auditing.AspNetCore
```

- Mediator รัน behavior ตามลำดับการลงทะเบียน ตัวแรกอยู่นอกสุด audit behavior ต้องห่อ unit of work ไว้จึงจะเห็นผลลัพธ์ที่ commit แล้ว `AddAuditing` จึงวางมันไว้ก่อน pipeline behavior ทุกตัวที่ลงทะเบียนไว้แล้ว ไม่ว่าจะเรียกตัวไหนก่อน
- behavior อื่น เช่น validation จึงทำงานอยู่ด้านใน audit behavior ด้วย command ที่ถูก behavior เหล่านั้นปฏิเสธจะถูกบันทึกเป็น `Failed`
- behavior ที่ลงทะเบียนหลัง `AddAuditing` ก็อยู่ด้านในเช่นกัน มีเพียง behavior ที่แทรกไว้หน้าสุดของ collection เองเท่านั้นที่อยู่ด้านนอก
- `IAuditLogWriter<TUserId, TTenantId>` ลงทะเบียนแยกต่างหาก โดย `AddEntityFrameworkCoreAuditLog` หรือโดยแอปพลิเคชัน ตัวอย่างนี้ใช้แพ็กเกจ EF Core ถ้าใช้ writer ที่เขียนเอง ตามหัวข้อ "สร้าง writer" ด้านล่าง ให้ลงทะเบียนด้วย `services.AddScoped<IAuditLogWriter<Guid, Guid>, AuditLogWriter>()` แทน

`AddAuditing<TUserId, TTenantId>` รับ type argument สองตัว คือ local user id และ tenant id ทั้งคู่เป็น value type method นี้ลงทะเบียนแต่ละอย่างต่อไปนี้ เว้นแต่มีการลงทะเบียนไว้แล้ว:

- `AuditCommandBehavior<,>`, `AuditChangeCollector` และ `AuditLogRecorder<TUserId, TTenantId>` แบบ scoped
- `TimeProvider.System` และ `NullAuditRequestContext`

## ทำเครื่องหมาย command ว่าต้อง audit

```csharp
using Athenex.Whimclean.Auditing;
using Mediator;

public sealed record SuspendTenantCommand(Guid TenantId, string Reason)
    : ICommand<Result>, IAuditedCommand
{
    public AuditDescriptor Describe() => new(
        Action: "Tenant.Suspend",
        EntityType: "Tenant",
        EntityId: TenantId.ToString(),
        TenantId: TenantId,
        Reason: Reason);
}
```

`AuditDescriptor` รับค่าดังนี้:

| ค่า | จำเป็น | ความหมาย |
| --- | --- | --- |
| `Action` | ต้องระบุ | command เช่น `Tenant.Suspend` |
| `EntityType` | ต้องระบุ | ชนิดของ entity ที่ command กระทำ |
| `EntityId` | เลือกได้ | identifier ของ entity ที่ command กระทำ ในรูปข้อความ |
| `EntityReference` | เลือกได้ | ชื่ออ้างอิงของ entity ที่คนอ่านเข้าใจ |
| `TenantId` | เลือกได้ | tenant ที่การกระทำนี้เกี่ยวข้อง |
| `Reason` | เลือกได้ | เหตุผลที่ผู้เรียกให้ไว้ |
| `Metadata` | เลือกได้ | dictionary ที่ serialize เป็น JSON object |

- command ที่สร้าง entity ปล่อย `EntityId` เป็น null แล้ว behavior จะเติมให้จาก `Result<TValue>` ที่สำเร็จ ซึ่งมีค่าเป็น `Guid`, string หรือชนิด primitive เช่นตัวเลข ตัวเลขจัดรูปแบบด้วย invariant culture `1.5` จึงไม่กลายเป็น `1,5`
- `TenantId` ต้องเป็นชนิดของ tenant id ที่ลงทะเบียนกับ `AddAuditing` ระบบไม่ใช้ค่าที่เป็นชนิดอื่น

## รายงานการเปลี่ยนแปลงจาก domain event

handler ที่สืบทอดจาก `DomainEventHandler<TEvent>` (แพ็กเกจ `Athenex.Whimclean.Mediator`) เพิ่มสิ่งที่รู้ลงใน collector แบบ scoped รายการจะรับค่าเหล่านั้นหลัง command commit:

```csharp
using Athenex.Whimclean.Auditing;
using Athenex.Whimclean.Mediator;

public sealed class TenantRenamedAuditHandler(IAuditChangeCollector collector)
    : DomainEventHandler<TenantRenamed>
{
    protected override ValueTask HandleAsync(TenantRenamed domainEvent, CancellationToken cancellationToken)
    {
        collector.Add("name", domainEvent.OldName, domainEvent.NewName);
        collector.SetEntityReference(domainEvent.Slug);
        return ValueTask.CompletedTask;
    }
}
```

`IAuditChangeCollector` มี member ดังนี้:

| Member | ทำอะไร |
| --- | --- |
| `Add(field, oldValue, newValue)` | บันทึกว่า `field` เปลี่ยน |
| `SetEntityReference(reference)` | กำหนด entity reference ของรายการ |
| `SetTenantId(tenantId)` | กำหนด tenant ของรายการ |

ค่าที่ descriptor ระบุไว้แล้วมีผลเหนือค่าจาก collector

ส่งค่า scalar ให้ `Add` เช่น string ตัวเลข วันที่ และ identifier ระบบแปลงค่าเป็น JSON ตามชนิดจริงตอนรันหลัง command commit entity ที่มี navigation property อาจทำให้การแปลงล้มเหลวและ request ล้มตามไปด้วย หรือบันทึกข้อมูลมากกว่าที่ตั้งใจ ห้ามส่งข้อมูลลับ เช่น รหัสผ่าน token หรือ key ให้บันทึกเพียงว่ามีการเปลี่ยนแปลงโดยปิดบังค่าไว้

ใน `AuditChangeCollector` ตัวเริ่มต้น audited command แต่ละตัวเก็บค่าในกรอบของตัวเอง รายการหนึ่งจึงมีเฉพาะสิ่งที่รายงานระหว่างที่ command ของมันทำงาน:

- audited command หลายตัวที่ส่งใน scope เดียวกัน เช่น worker ที่ประมวลผลงานเป็นชุด ได้การเปลี่ยนแปลงของตัวเองแยกกัน
- audited command ที่ส่งจาก domain event handler ถูกบันทึกพร้อมการเปลี่ยนแปลงของตัวเอง ส่วนที่เหลือยังอยู่กับ command ที่ทำให้เกิด event นั้น
- ค่าที่กำหนดก่อนส่ง command นอก audited command ใด ๆ จะไม่ถูกนำไปใช้

`IAuditChangeCollector` ที่เขียนเองต้องแยก command ออกจากกันเอง

## สร้าง writer

เมื่อใช้ EF Core แพ็กเกจ `Athenex.Whimclean.Auditing.EntityFrameworkCore` มี writer และการ map ตารางให้แล้ว ให้เรียก `AddEntityFrameworkCoreAuditLog<Guid, Guid>(options => ...)` แล้วข้ามหัวข้อนี้ได้

เขียน writer เองเมื่อใช้ที่เก็บแบบอื่น รายการต้อง commit บน connection ของตัวเอง `DbContext` factory ทำแบบนั้นได้ ส่วน context หลักของแอปพลิเคชันเป็นผู้ map และ migrate ตาราง:

```csharp
using Athenex.Whimclean.Auditing;
using Microsoft.EntityFrameworkCore;

public sealed class AuditLogWriter(IDbContextFactory<AuditLogDbContext> factory)
    : IAuditLogWriter<Guid, Guid>
{
    public async ValueTask WriteAsync(AuditLog<Guid, Guid> entry, CancellationToken cancellationToken = default)
    {
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        context.Add(entry);
        await context.SaveChangesAsync(cancellationToken);
    }
}
```

map `Changes` และ `Metadata` เป็น JSON column โดย `AuditJson` สร้างเอกสาร JSON ด้วยค่าเริ่มต้นแบบ web (camelCase) และคง null ไว้ การเปลี่ยนค่าเป็น `null` จึงยังมองเห็นได้

กำหนดขนาด column ข้อความตามค่า `AuditLog<,>.Maximum…Length` โดย entity จะ trim และตัดข้อความให้พอดีกับขนาดเหล่านั้น การเขียนจึงไม่ล้มเหลวเพราะความยาวเลย entity ไม่ตัดกลาง surrogate pair เช่น emoji ข้อความที่ถูกตัดจึงอาจสั้นกว่าขนาดสูงสุดหนึ่ง char:

| ค่าคงที่ | ความยาว |
| --- | --- |
| `MaximumActorNameLength` | 200 |
| `MaximumActionLength` | 100 |
| `MaximumEntityTypeLength` | 100 |
| `MaximumEntityIdLength` | 100 |
| `MaximumEntityReferenceLength` | 300 |
| `MaximumReasonLength` | 1000 |
| `MaximumErrorCodeLength` | 200 |
| `MaximumCorrelationIdLength` | 100 |
| `MaximumIpAddressLength` | 45 |
| `MaximumUserAgentLength` | 500 |

## รายการหนึ่งเก็บอะไรบ้าง

| Field | ที่มา |
| --- | --- |
| `Id`, `OccurredAt` | `Guid` เวอร์ชัน 7 และนาฬิกาจาก `TimeProvider` ปรับเป็น UTC |
| `ActorId`, `ActorName`, `ActorType` | `ICurrentUser<TUserId>` และชื่อผู้กระทำจาก request context ถ้าไม่มีชื่อ ใช้ user id ในรูปข้อความแทน เป็น `system` เมื่อทั้งคู่ไม่รู้ผู้เรียก |
| `Action`, `EntityType`, `EntityId`, `EntityReference`, `TenantId`, `Reason`, `Metadata` | descriptor โดย collector เติมส่วนที่ขาด |
| `Result`, `ErrorCode` | `AuditResult.Success` หรือ `AuditResult.Failed` พร้อม error code ของ `Result` ที่ล้มเหลว หรือชื่อชนิดของ exception รายการที่เป็น success และมี error code เป็น `DomainEventDispatchException` หมายถึง commit แล้ว แต่ส่ง domain event ไม่ครบ |
| `Changes` | การเปลี่ยนแปลงจาก collector ในรูป JSON array เฉพาะเมื่อสำเร็จ |
| `CorrelationId`, `IpAddress`, `UserAgent` | request context |

## พฤติกรรม

- การเขียน audit เองยกเลิกไม่ได้ ระบบบันทึกผลลัพธ์ที่เกิดขึ้นแล้วเสมอ
- ระบบบันทึก exception จาก handler แล้ว throw ต่อ
- `DomainEventDispatchException` หมายถึงการบันทึกข้อมูล commit แล้ว และมีเพียง event handler ที่ล้มเหลวหลังจากนั้น ระบบบันทึกเป็น `Success` พร้อมการเปลี่ยนแปลงที่เก็บได้ และใส่ error code เป็น `DomainEventDispatchException` แล้ว throw ต่อ ระบบไม่ได้รับ response กลับมา `EntityId` ของ command ที่สร้าง entity จึงว่าง เว้นแต่ descriptor ระบุไว้
- การจัดประเภทนี้ถือว่าการบันทึกข้อมูลคือการ commit ถ้าแอปครอบการบันทึกด้วย database transaction ของตัวเองแล้ว roll back หลัง exception รายการก็ยังเป็น `Success`
- ถ้า command throw และการเขียน audit ล้มเหลวด้วย ระบบ throw exception เดิมของ command ต่อ ผู้เรียกจึงยังแปลงเป็น response ที่ถูกต้องได้ ส่วนความล้มเหลวของการเขียน audit ระบบ log เป็น error ผ่าน `ILogger<AuditCommandBehavior<TMessage, TResponse>>` ถ้าไม่ได้ลงทะเบียน logging ไว้ ความล้มเหลวนี้จะหายไป
- ถ้า command สำเร็จแต่การเขียน audit ล้มเหลว ระบบ throw ความล้มเหลวของการเขียน และ request ล้ม แม้ข้อมูลจะ commit ไปแล้ว ระบบถือว่า audit log เป็นสิ่งที่ต้องมี การเปลี่ยนแปลงต้องไม่หายไปจาก log โดยที่ผู้เรียกไม่รู้ ถ้ายอมให้ขาดรายการได้ ให้ catch ที่ endpoint เอง
- นอก HTTP request `NullAuditRequestContext` ยังคงอยู่ รายการที่ไม่รู้ผู้เรียกจะระบุผู้กระทำเป็น `system`

Repository และคู่มือสถาปัตยกรรมฉบับเต็ม: https://github.com/athene-x/Whimclean
