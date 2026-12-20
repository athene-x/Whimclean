# Athenex.Whimclean.Domain

[English](README.md)

ส่วนประกอบพื้นฐานของ domain ขนาดเล็กที่ไม่มี dependency สำหรับแอปพลิเคชัน .NET 10 และ .NET 11

## การติดตั้ง

```shell
dotnet add package Athenex.Whimclean.Domain
```

## Aggregate root และ domain event

สืบทอด aggregate root จาก `AggregateRoot<TId>` และ raise event ภายใน behavior ของ domain:

```csharp
using Athenex.Whimclean.Domain.Entities;
using Athenex.Whimclean.Domain.Events;

public sealed record OrderSubmitted(Guid OrderId) : DomainEvent;

public sealed class Order : AggregateRoot<Guid>
{
    public Order(Guid id) : base(id)
    {
    }

    public void Submit()
    {
        RaiseDomainEvent(new OrderSubmitted(Id));
    }
}
```

- `Entity<TId>` ปฏิเสธ id ที่เป็นค่า default ใน constructor
- `Entity<TId>` เปรียบเทียบ entity ด้วย runtime type กับ `Id` entity สองตัวที่ id ยังเป็นค่า default จะไม่เท่ากันเสมอ
- `DomainEvent` เป็น abstract record ที่ให้ `EventId` แบบ version 7 กับทุก event

unit of work เก็บ `DomainEvents` ที่ค้างอยู่ไว้ก่อนบันทึก เรียก `ClearDomainEvents()` เมื่อบันทึกสำเร็จ แล้วจึง dispatch event ที่เก็บไว้ event ที่ handler raise ระหว่าง dispatch จะค้างอยู่บน aggregate รอ commit ครั้งถัดไป

`ClearDomainEvents()` implement แบบ explicit บน `IHasDomainEvents` จึงเรียกได้ผ่าน interface นั้นเท่านั้น และไม่ปรากฏบน public surface ของ aggregate

## ผลลัพธ์ของการดำเนินการ

ใช้ `Result` หรือ `Result<TValue>` สำหรับความล้มเหลวที่คาดไว้ของ domain และ application:

```csharp
using Athenex.Whimclean.Domain.Results;

Result<Guid> CreateOrder(bool valid) => valid
    ? Result<Guid>.Success(Guid.NewGuid())
    : Result<Guid>.Failure(
        Error.Validation("Order.Invalid", "The order is invalid."));
```

factory ของ error แต่ละตัวกำหนด `ErrorType` ที่ตรงกัน:

| Factory | ความหมาย |
| --- | --- |
| `Error.Failure` | ความผิดพลาดที่ไม่คาดคิดหรือจัดประเภทไม่ได้ ใช้เมื่อไม่มี factory ที่เจาะจงกว่า |
| `Error.Validation` | input ผิดรูปแบบหรือละเมิดกฎทางธุรกิจ |
| `Error.NotFound` | resource ที่ขอไม่มีอยู่ หรือผู้เรียกมองไม่เห็น |
| `Error.Conflict` | การดำเนินการขัดกับ state ปัจจุบันของระบบ |
| `Error.Unauthorized` | ผู้เรียกไม่มี identity ที่ถูกต้อง |
| `Error.Forbidden` | ระบบรู้ identity ของผู้เรียก แต่ผู้เรียกไม่มีสิทธิ์ทำการดำเนินการนี้ |

อ่านและต่อ result ดังนี้:

- ตรวจ `IsSuccess` หรือ `IsFailure` ก่อนอ่าน `Result<TValue>.Value` ซึ่งจะ throw เมื่อผลลัพธ์ล้มเหลว
- ค่าและ error แปลงเป็น result ได้โดยนัย (implicit) แต่ C# ไม่ใช้ conversion ที่ผู้ใช้กำหนดกับค่าที่มี type เป็น interface ถ้า expression มี type เป็น interface (เช่นตัวแปรที่ประกาศเป็น `IReadOnlyList<T>`) ให้เขียน `Result<IReadOnlyList<T>>.Success(items)`
- `Match`, `Map` กับ `Bind` ต่อ result เป็นลูกโซ่ได้โดยไม่ต้องแกะค่าออก เมื่อขั้นไหนล้มเหลว ขั้นที่เหลือจะถูกข้ามและ error เดิมถูกส่งต่อ

`Map` กับ `Bind` ใช้ได้กับ result ทั้งสองแบบและข้ามแบบกันได้: `Result.Map(() => value)` สร้างค่าต่อจากขั้นที่ไม่มีค่า และ `Result<TValue>.Bind(value => Result)` เรียกขั้นที่ไม่คืนค่า ทุกตัวมีรูป `Async` ที่รับขั้นที่คืน `Task` และมีตัวชื่อเดียวกันบน `Task<Result>` กับ `Task<Result<TValue>>` ด้วย ลูกโซ่แบบ async จึงใช้ `await` ครั้งเดียว:

```csharp
Task<Result<OrderDto>> Submit(Guid id) =>
    LoadOrderAsync(id)                          // Task<Result<Order>>
        .Bind(order => order.Submit())          // Order.Submit คืน Result
        .MapAsync(() => SaveAsync(id));         // Task<OrderDto>
```

## behavior

`IActivatable` (flag `IsActive` ใน `Athenex.Whimclean.Domain.Behaviors`) ระบุ record ที่ผู้ดูแลสลับเปิดปิดได้:

```csharp
using Athenex.Whimclean.Domain.Behaviors;

public sealed class MenuItem : IActivatable
{
    public bool IsActive { get; private set; } = true;

    public void Deactivate() => IsActive = false;
}
```

แถวที่ไม่ active ยังมองเห็นได้ เว้นแต่ query จะเลือกใช้ `WhereActive()` จากแพ็กเกจ Application

## ไม่มีความกังวลด้าน persistence

ตั้งแต่ 2.0 audit stamp และ soft delete เป็น shadow property `AuditableDbContext` ใน [`Athenex.Whimclean.Infrastructure.EntityFrameworkCore`](../Athenex.Whimclean.Infrastructure.EntityFrameworkCore/README-TH.md) เป็นผู้จัดการ

entity type เลือกเข้าร่วมใน model configuration ของ EF (`ConfigureModel`) aggregate จึงไม่ต้องประกาศฟิลด์ด้าน persistence:

| เรื่อง | Shadow property | เลือกเข้าร่วมด้วย |
| --- | --- | --- |
| Audit stamp | `CreatedAt`, `CreatedBy`, `UpdatedAt`, `UpdatedBy` | `HasAuditStamps()` |
| Soft delete | `IsDeleted`, `DeletedAt`, `DeletedBy` | `HasSoftDelete()` |

aggregate ที่ต้องใช้ค่าเช่น `CreatedAt` ในกฎทางธุรกิจ ประกาศ property นั้นเองได้ context จะประทับค่าลง property ที่ประกาศไว้ แทนการเพิ่ม shadow property

แพ็กเกจนี้ไม่มี dependency กับ EF Core, ASP.NET Core, Identity, PostgreSQL หรือ multitenancy

## การ normalize ข้อความ

`TextNormalizer` ใน `Athenex.Whimclean.Domain.Text` เป็น static helper:

| Method | สิ่งที่ทำ |
| --- | --- |
| `NormalizeWhitespace` | ตัดช่องว่างหัวท้าย และยุบช่องว่างที่ติดกันให้เหลือช่องว่างเดียว |
| `NormalizeText` | ลบอักขระที่มองไม่เห็นซึ่งมักติดมากับข้อความที่ copy มา (soft hyphen, zero-width space, word joiner, byte order mark) ทำ Unicode normalization แบบ C แล้วจัดช่องว่างแบบ `NormalizeWhitespace` ใช้ก่อนเก็บหรือเทียบชื่อ แบบ C จัดลำดับสระล่างกับวรรณยุกต์ให้เหมือนกัน แต่ข้อความไทยที่ตาเห็นเหมือนกันยังอาจต่างกันได้ คือสระบนกับวรรณยุกต์ที่พิมพ์สลับลำดับ และสระอำ (`ำ`) กับนิคหิตตามด้วยสระอา (`ํา`) |
| `NormalizeSlug` | ทำเพิ่มโดยแปลงค่าเป็นตัวพิมพ์เล็ก และเปลี่ยนช่องว่าง ขีดกลาง และขีดล่างให้เป็นขีดกลางเดียว โดยไม่มีขีดกลางที่หัวหรือท้าย ตัวอักษรอื่นผ่านไปตามเดิมและผลลัพธ์อาจเป็นสตริงว่าง จึงต้องตรวจผลลัพธ์กับชุดตัวอักษรที่ต้องการเอง (เช่นก่อนใช้เป็น DNS label) |

Repository และคู่มือสถาปัตยกรรมฉบับเต็ม: <https://github.com/athene-x/Whimclean>
