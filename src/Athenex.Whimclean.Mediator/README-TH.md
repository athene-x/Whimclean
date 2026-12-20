# Athenex.Whimclean.Mediator

[English](README.md)

integration แบบเลือกใช้ได้กับ [Mediator](https://github.com/martinothamar/Mediator) (`martinothamar/Mediator` แบบ source-generated ไม่ใช่ MediatR) แพ็กเกจนี้มี:

- pipeline behavior ที่ commit unit of work หลังแต่ละ command
- dispatcher ที่ส่ง domain event เป็น notification ของ mediator

แพ็กเกจนี้ขึ้นกับ `Mediator.Abstractions` เท่านั้น (บวก `Athenex.Whimclean.Application` และ `Athenex.Whimclean.Infrastructure`) แอปพลิเคชันที่นำไปใช้เป็นผู้จัดหา source generator เอง

## การติดตั้ง

```shell
dotnet add package Athenex.Whimclean.Mediator
dotnet add package Mediator.SourceGenerator
```

โปรเจกต์แอปพลิเคชันต้องอ้างอิง `Mediator.SourceGenerator` หรือให้โปรเจกต์ที่ compilation มี handler อยู่เป็นผู้อ้างอิง generator จะสร้าง `AddMediator` และโค้ด dispatch ไว้ที่นั่น

## การลงทะเบียน

```csharp
using Athenex.Whimclean.Mediator;

builder.Services.AddMediator(options =>
{
    options.ServiceLifetime = ServiceLifetime.Scoped;
});

builder.Services
    .AddMediatorDomainEventDispatcher()
    .AddUnitOfWorkBehavior();
```

- `AddMediatorDomainEventDispatcher` ลงทะเบียน `MediatorDomainEventDispatcher` เป็น `IDomainEventDispatcher` แบบ scoped โดยแทนที่การลงทะเบียน `ServiceProviderDomainEventDispatcher` ตัว default และการเรียก `AddDomainEventDispatcher` ทีหลังก็จะคงตัวนี้ไว้ ลำดับการเรียกสองคำสั่งนี้จึงไม่มีผล ส่วน dispatcher ที่คุณเขียนเองและลงทะเบียนไว้แล้วจะถูกคงไว้
- ต้องตั้ง `ServiceLifetime.Scoped` เพราะ lifetime ตั้งต้นของ Mediator คือ `Singleton` ซึ่ง resolve behavior และ handler จาก root provider ผลคือ `IUnitOfWork` แบบ scoped (DbContext) จะไม่ผ่านการตรวจ scope ตอน development หรือถูกใช้ร่วมกันข้าม request ใน production
- `AddUnitOfWorkBehavior` เพิ่ม open generic `UnitOfWorkBehavior<,>` เป็น `IPipelineBehavior<,>` แบบ scoped ด้วย TryAddEnumerable ดังนั้นเรียกสองครั้งก็ลงทะเบียน behavior เพียงครั้งเดียว

## command เป็นผู้ commit unit of work

`UnitOfWorkBehavior<TMessage, TResponse>` ผูกกับทุก message ที่ implement `ICommand<TResponse>` ไม่แตะ query และ notification

handler แก้ไข aggregate แล้ว return จากนั้น behavior เรียก `IUnitOfWork.CommitAsync` หนึ่ง command จึงครอบคลุมหนึ่ง commit พอดี และ handler ไม่ต้องบันทึกเอง:

```csharp
using Athenex.Whimclean.Domain.Results;
using Mediator;

public sealed record PlaceOrder(Guid CustomerId) : ICommand<Result<Guid>>;

public sealed class PlaceOrderHandler(AppDbContext context)
    : ICommandHandler<PlaceOrder, Result<Guid>>
{
    public ValueTask<Result<Guid>> Handle(
        PlaceOrder command, CancellationToken cancellationToken)
    {
        var order = Order.Place(command.CustomerId);
        context.Orders.Add(order);
        return ValueTask.FromResult<Result<Guid>>(order.Id); // no SaveChanges/Commit here
    }
}
```

behavior ข้ามการ commit เมื่อ handler คืน `Result` (หรือ `Result<TValue>`) ที่ล้มเหลว หรือ throw การเปลี่ยนแปลงที่ค้างอยู่จึงไม่ได้บันทึก

### อย่าส่ง command จาก handler ของ command

command ที่ส่งจากภายใน handler ของอีก command หนึ่งจะผ่าน `UnitOfWorkBehavior` ของตัวเองและ commit ก่อน ทั้งสอง handler ใช้ DbContext แบบ scoped ตัวเดียวกัน การ commit ของ command ตัวในจึงบันทึกการเปลี่ยนแปลงที่ค้างอยู่ของ handler ตัวนอกไปด้วย ถ้า handler ตัวนอกคืน `Result` ที่ล้มเหลวภายหลัง การข้าม commit ของมันก็ไม่ได้ย้อนอะไรกลับแล้ว

ให้แชร์ logic ผ่าน method ของ domain หรือ application service ที่ทั้งสอง handler เรียกใช้ และให้หนึ่ง request มีหนึ่ง command

## domain event ในรูป notification

domain event implement `INotification` เองไม่ได้ เพราะชั้น domain ไม่มี dependency กับ mediator `MediatorDomainEventDispatcher` จึงห่อแต่ละ event ไว้ใน `DomainEventNotification` แล้ว publish ผ่าน `IPublisher`

handler สืบทอดจาก `DomainEventHandler<TEvent>` ซึ่งรับทุก notification และส่งต่อเฉพาะ event ที่เป็นชนิด `TEvent` ของตัวเอง:

```csharp
using Athenex.Whimclean.Application.Email;
using Athenex.Whimclean.Mediator;

public sealed class OrderPlacedHandler(IEmailSender emailSender)
    : DomainEventHandler<OrderPlaced>
{
    protected override async ValueTask HandleAsync(
        OrderPlaced domainEvent,
        CancellationToken cancellationToken)
    {
        await emailSender.SendAsync(
            new EmailMessage(
                "member@example.com",
                "Order confirmed",
                $"Order {domainEvent.OrderId} has been placed."),
            cancellationToken);
    }
}
```

### พฤติกรรมการ dispatch

- source generator ค้นพบ subclass ของ `DomainEventHandler<TEvent>` เหมือน `INotificationHandler` อื่น ๆ และลงทะเบียนให้
- ระบบ dispatch event หลังจาก commit สำเร็จ เหมือนกับ pipeline ในตัวทุกประการ (ดู [README ของ `Athenex.Whimclean.Infrastructure`](../Athenex.Whimclean.Infrastructure/README-TH.md))
- event ที่ไม่มี handler ตรงกันจะไม่ทำอะไร (no-op) เพราะ dispatcher ละเว้น `MissingMessageHandlerException` ของ mediator ที่เกิดกับ notification ของตัวเอง ส่วน exception เดียวกันที่เกิดภายใน handler เช่น handler ส่ง message ที่ไม่มีใครรับ จะส่งต่อออกไป
- ลำดับของ handler และการจัดการ error เป็นไปตาม notification publisher ที่ตั้งค่าไว้ใน mediator ตัว default คือ `ForeachAwaitPublisher` ซึ่งรัน handler ทีละตัว และทำงานต่อเมื่อ handler แบบ asynchronous ล้ม เมื่อรันครบทุกตัวแล้ว ความล้มเหลวทั้งหมดจะออกมารวมกันเป็น `AggregateException` มีเพียง handler ที่ throw ก่อนคืน task เท่านั้นที่หยุดการวนทันที
- unit of work ของ EF Core ห่อความล้มเหลวนั้นด้วย `DomainEventDispatchException` โดย event นั้นอยู่ลำดับแรกใน `UndeliveredEvents` handler อื่นของ event นั้นอาจรันครบไปแล้ว การ replay จึงรันพวกมันซ้ำ ให้ทำ handler ให้ idempotent
- ระบบสร้าง `DomainEventHandler<TEvent>` ทุกตัวใน compilation พร้อม dependency ของมันสำหรับทุก event ที่ dispatch ก่อนที่การตรวจชนิดจะข้ามไป ให้ constructor ของ handler ทำงานน้อย และ resolve service ที่มีต้นทุนสูงภายใน `HandleAsync` เฉพาะเมื่อจำเป็น

### handler ที่แก้ไขข้อมูล

ระบบ dispatch event หลัง commit การเปลี่ยนแปลงที่ handler ทำกับ DbContext โดยตรงจึงรอ commit ครั้งถัดไป ซึ่งปกติ request จะไม่มีอีก ให้ handler ส่ง command แทน `UnitOfWorkBehavior` ของ command นั้นจะ commit การเปลี่ยนแปลงให้ และ event ที่เกิดระหว่าง commit นั้นก็จะถูก dispatch ต่อไป

### ทำไม notification จึงไม่เป็น generic

source generator ของ Mediator ไม่รองรับ message แบบ generic และสแกนทุก assembly ที่โปรเจกต์อ้างอิง notification แบบ generic ในแพ็กเกจนี้จึงทำให้โค้ดที่ generate ของทุกแอปที่ใช้แพ็กเกจ compile ไม่ผ่าน

notification แบบไม่ใช่ generic บวกกับ base `DomainEventHandler<TEvent>` ที่ทำหน้าที่กรอง ทำให้ handler ยังมี type ชัดเจนโดยไม่ต้องเปิดเผย open generic message ระบบเรียกแต่ละ handler หนึ่งครั้งต่อ event ที่ dispatch และ handler จะ return แบบ synchronous เมื่อชนิดไม่ตรง ต้นทุนคือการสร้าง handler ทุกตัวสำหรับทุก event ตามที่อธิบายไว้ข้างบน

Repository และคู่มือสถาปัตยกรรมฉบับเต็ม: https://github.com/athene-x/Whimclean
