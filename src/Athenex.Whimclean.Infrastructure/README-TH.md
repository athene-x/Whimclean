# Athenex.Whimclean.Infrastructure

[English](README.md)

ส่วนประกอบ infrastructure ที่ไม่ผูกกับผู้ให้บริการรายใด EF Core integration ของ Whimclean ใช้ส่วนประกอบเหล่านี้:

- การ resolve actor สำหรับ audit
- pipeline ของ domain event แบบ in-process
- ตัวระบุสำหรับ seed แบบ deterministic

แพ็กเกจนี้จงใจไม่เลือก MediatR, EF Core, ผู้ให้บริการฐานข้อมูล, Identity หรือ multitenancy

## การติดตั้ง

```shell
dotnet add package Athenex.Whimclean.Infrastructure
```

## การ resolve actor สำหรับ audit

`IAuditActorResolver<TUserId, TActor>` (ใน `Athenex.Whimclean.Infrastructure.Auditing`) แปลงตัวระบุของผู้ใช้ที่ยืนยันตัวตนแล้ว ให้เป็นรูปแบบที่คอลัมน์ audit จัดเก็บ

สำหรับ user ID แบบ `Guid` ที่เก็บใน property audit แบบ nullable `Guid?`:

```csharp
using Athenex.Whimclean.Infrastructure;

services.AddNullableAuditActorResolver<Guid>();
```

เมื่อทั้งสองชนิดเหมือนกันและไม่เป็น nullable:

```csharp
services.AddIdentityAuditActorResolver<Guid>();
```

helper ทั้งสองลงทะเบียน singleton แบบ TryAdd:

- `NullableAuditActorResolver<TUserId>` ต้องใช้ value type
- `IdentityAuditActorResolver<TActor>` คืน id เดิมโดยไม่เปลี่ยนแปลง

implement interface เองเมื่อ actor ของ audit ต้อง map ไปเป็นชื่อ, service account หรือ value object:

```csharp
using Athenex.Whimclean.Infrastructure.Auditing;

services.AddSingleton<
    IAuditActorResolver<Guid, ActorStamp>,
    ActorStampResolver>();
```

## pipeline ของ domain event

แพ็กเกจนี้มี pipeline แบบ in-process ใน `Athenex.Whimclean.Infrastructure.DomainEvents` `IDomainEventDispatcher` ส่ง event ที่ commit แล้วแต่ละตัวไปยัง `IDomainEventHandler<TEvent>` ทุกตัวที่ลงทะเบียนไว้สำหรับ runtime type ของ event นั้น

unit of work เรียก dispatcher หลังจาก commit สำเร็จ handler ที่ล้มเหลวจึงไม่ทำให้การเปลี่ยนแปลงที่บันทึกแล้ว roll back

### การลงทะเบียน

```csharp
using Athenex.Whimclean.Infrastructure;

services.AddDomainEventDispatcher();
services.AddDomainEventHandler<OrderPlaced, SendConfirmationEmail>();
services.AddDomainEventHandler<OrderPlaced, ReserveStock>();
```

- `AddDomainEventDispatcher` ลงทะเบียน `ServiceProviderDomainEventDispatcher` เป็น service แบบ scoped ด้วย TryAdd
- `AddDomainEventHandler` ลงทะเบียน handler แบบ scoped ด้วย TryAddEnumerable ดังนั้น handler หลายตัวตอบสนองต่อ event เดียวได้ ส่วนการลงทะเบียนซ้ำจะยุบเหลือหนึ่งรายการ
- handler ทำงานทีละตัวตามลำดับการลงทะเบียน ตัวแรกที่ throw จะหยุดการ dispatch และ handler ที่อยู่ถัดไปจะไม่ทำงาน
- ลงทะเบียน handler กับ type ของ event ตัวจริงเสมอ container ไม่รองรับ variance handler ของ base type หรือของ `IDomainEvent` จึง compile ผ่านแต่ไม่ถูกเรียกเลย

### การเขียน handler

```csharp
using Athenex.Whimclean.Application.Email;
using Athenex.Whimclean.Infrastructure.DomainEvents;

public sealed class SendConfirmationEmail(IEmailSender emailSender)
    : IDomainEventHandler<OrderPlaced>
{
    public Task HandleAsync(
        OrderPlaced domainEvent,
        CancellationToken cancellationToken = default) =>
        emailSender.SendAsync(
            new EmailMessage(
                "member@example.com",
                "Order confirmed",
                $"Order {domainEvent.OrderId} has been placed."),
            cancellationToken);
}
```

### ความล้มเหลวในการ dispatch

เมื่อ handler throw หลังจาก commit สำเร็จแล้ว การบันทึกจะ throw `DomainEventDispatchException` ออกมา

- ห้ามลองบันทึกซ้ำ เพราะข้อมูลบันทึกไปแล้ว
- event ที่ส่งไม่ครบอยู่ใน `UndeliveredEvents` พร้อมให้นำไปจัดการหรือ replay event ที่ล้มเหลวอยู่ตัวแรก ตามด้วย event ที่ยังไม่ได้พยายามส่ง
- event ที่ล้มเหลวอาจไปถึง handler ที่ลงทะเบียนก่อนตัวที่ throw แล้ว ถ้า replay ผ่าน dispatcher handler เหล่านั้นจะทำงานซ้ำ ให้เขียน handler แบบ idempotent หรือ replay เฉพาะ handler ที่ยังไม่ได้ทำงาน

unit of work ของ EF Core dispatch ดังนี้:

- ล้าง event ของแต่ละ aggregate ก่อน dispatch ดังนั้น event ที่ handler raise ระหว่าง dispatch จะคงอยู่สำหรับ commit ครั้งถัดไป
- dispatch ด้วย `CancellationToken.None` ดังนั้น request ที่ยกเลิกไปแล้วจะขัดจังหวะการส่ง event ของการเปลี่ยนแปลงที่บันทึกไปแล้วไม่ได้

### เชื่อมต่อกับ mediator

dispatcher ตัว default แทนที่ได้ ลงทะเบียน `IDomainEventDispatcher` ของคุณเองเพื่อเชื่อมต่อไปยัง mediator หรือ message dispatcher ให้ลงทะเบียนก่อนหรือแทน `AddDomainEventDispatcher` เพราะ TryAdd จะคงตัวที่ลงทะเบียนไว้แล้ว

ตัวอย่างด้านล่างใช้กับ `IMediator` แบบ MediatR ที่ `Publish` รับ object ใดก็ได้:

```csharp
using Athenex.Whimclean.Domain.Events;
using Athenex.Whimclean.Infrastructure.DomainEvents;

public sealed class MediatorDomainEventDispatcher(IMediator mediator)
    : IDomainEventDispatcher
{
    public Task DispatchAsync(
        IDomainEvent domainEvent,
        CancellationToken cancellationToken = default) =>
        mediator.Publish(domainEvent, cancellationToken);
}
```

```csharp
services.AddScoped<IDomainEventDispatcher, MediatorDomainEventDispatcher>();
```

สำหรับ `martinothamar/Mediator` แบบ source-generated แพ็กเกจ `Athenex.Whimclean.Mediator` มีสะพานเชื่อมนี้ให้แล้วในชื่อ `AddMediatorDomainEventDispatcher()` ดู [README ของแพ็กเกจนั้น](../Athenex.Whimclean.Mediator/README-TH.md)

## ตัวระบุสำหรับ seed แบบ deterministic

`DeterministicGuid.Create(parentId, key)` (ใน `Athenex.Whimclean.Infrastructure.Seeding`) สร้างตัวระบุที่คงที่จาก id ของ parent และ key โดย hash ทั้งสองด้วย SHA-256 แถวที่ seed ไว้ เช่น system role จึงได้ id เดียวกันในทุก environment และ seeder ยังคง idempotent

```csharp
using Athenex.Whimclean.Infrastructure.Seeding;

var ownerRoleId = DeterministicGuid.Create(tenantId, "owner");
```

overload `Create(key)` ใช้ `Guid.Empty` เป็น parent สำหรับแถว seed ระดับบนสุด

- algorithm นี้จะไม่เปลี่ยน เพราะ id ที่บันทึกไว้แล้วขึ้นกับมัน
- key ถูก hash ตามที่ส่งมาทุกตัวอักษร แยกตัวพิมพ์เล็กใหญ่ ไม่ trim และไม่ normalize ดังนั้น `"owner"` กับ `"Owner"` ได้ id ต่างกัน
- ผลลัพธ์ไม่ใช่ UUID ตาม RFC 9562 เพราะไม่มีการตั้ง version หรือ variant bit

Repository และคู่มือสถาปัตยกรรมฉบับเต็ม: https://github.com/athene-x/Whimclean
