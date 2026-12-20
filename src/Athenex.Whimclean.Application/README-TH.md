# Athenex.Whimclean.Application

[English](README.md)

contract ของชั้น application และ request model ที่ผ่านการตรวจสอบแล้ว สำหรับแอปพลิเคชัน clean architecture บน .NET 10 และ .NET 11

## การติดตั้ง

```shell
dotnet add package Athenex.Whimclean.Application
```

แพ็กเกจนี้ขึ้นกับ `Athenex.Whimclean.Domain` เท่านั้น ไม่ขึ้นกับ EF Core, ASP.NET Core Identity, ผู้ให้บริการฐานข้อมูล หรือ multitenancy

## ผู้ใช้ปัจจุบัน

service ของ application และ infrastructure พึ่งพา `ICurrentUser<TUserId>` ได้โดยไม่ต้องอ้างอิง ASP.NET Core Identity:

```csharp
using Athenex.Whimclean.Application.Context;

public sealed class CreateOrderHandler(ICurrentUser<Guid> currentUser)
{
    public void Handle()
    {
        // Throws CurrentUserRequiredException when no principal is available.
        var userId = currentUser.GetRequiredUserId();
    }
}
```

- interface นี้มีสมาชิกเดียวคือ `TryGetUserId(out TUserId userId)`
- `GetRequiredUserId()` เป็น extension method ใน `CurrentUserExtensions`
- API หรือ host เป็นผู้ implement interface นี้จาก claim, identity ของ system user หรือบริบทการทำงานอื่นที่เชื่อถือได้
- `StaticCurrentUser<TUserId>` เป็น implementation สำเร็จรูปที่ตอบ user id คงที่ค่าเดียวเสมอ ใช้กับ background job และการทดสอบ constructor ปฏิเสธค่า default ของ `TUserId` (เช่น `Guid.Empty`) เพราะไม่ได้ระบุ user คนใด

### กำหนดผู้ใช้ปัจจุบันนอก request

`ICurrentUserInitializer<TUserId>` ให้โค้ด bootstrap ตอนเริ่มระบบและ seeder ระบุผ่าน `SetUserId` ว่าการเขียนของตนเป็นของผู้ใช้คนใด

แพ็กเกจ ASP.NET Core implement interface นี้พร้อมกับ `ICurrentUser<TUserId>` แบบ request-scoped (`RequestCurrentUser<TUserId>` ซึ่ง `AddLocalUserResolution<TUserId>` ลงทะเบียนให้)

## Unit of work

ใช้ `IUnitOfWork` ที่ขอบเขตการเขียนของ application:

```csharp
await unitOfWork.CommitAsync(cancellationToken);
```

แพ็กเกจ EF Core infrastructure ลงทะเบียน business context ของตนเป็น contract นี้

เมื่อฐานข้อมูลรายงาน concurrency conflict แพ็กเกจนั้นจะ throw `PersistenceConcurrencyException` (ใน `Athenex.Whimclean.Application.Persistence`) โค้ด application จึงไม่ต้องพึ่งพาชนิด exception ของ EF Core เลย

`CommitAsync` ยัง throw `CurrentUserRequiredException` เมื่อมีการเปลี่ยนแปลงแต่ไม่มี current user ให้ระบุว่าใครเป็นคนทำ

domain event ถูก dispatch หลังบันทึก ถ้า handler ล้มเหลว แปลว่าการเปลี่ยนแปลงถูกบันทึกและ event ที่ค้างถูกล้างไปแล้ว ห้ามเรียก operation นั้นซ้ำ ไม่เช่นนั้นการเปลี่ยนแปลงจะเกิดขึ้นสองครั้ง แพ็กเกจ EF Core แจ้งกรณีนี้ด้วย `DomainEventDispatchException` ซึ่งเป็นที่เดียวที่มีรายการ event ที่ยังส่งไม่ถึง

## list query ที่ผ่านการตรวจสอบ

`ListQueryOptions` normalize ข้อความค้นหา, materialize คอลเลกชันของ sort/filter และบังคับขอบเขตของการแบ่งหน้า:

```csharp
using Athenex.Whimclean.Application.Queries;

var options = new ListQueryOptions(
    searchTerm: "pending",
    sort: [new SortTerm("createdAt", SortDirection.Descending)],
    filters: [new FilterTerm("status", "Pending")],
    page: 1,
    size: 20);
```

ขีดจำกัดเป็นค่าคงที่บน `ListQueryOptions`:

| Input | ขีดจำกัด |
| --- | --- |
| Page | ค่า default คือ 1 |
| Size | ค่า default คือ 10 ต้องไม่เกิน 100 |
| ข้อความค้นหา | ตัดช่องว่างหัวท้าย ต้องไม่เกิน 200 ตัวอักษร |
| Sort term | ไม่เกิน 5 รายการต่อ query |
| Filter | ไม่เกิน 10 รายการต่อ query |

`Offset` คำนวณไว้ล่วงหน้าจาก page และ size

infrastructure ควรแปลงเฉพาะชื่อฟิลด์และ operator ที่ application อนุมัติแล้วให้เป็น expression ของฐานข้อมูล ห้ามรันชื่อฟิลด์ที่ client ส่งมาตามอำเภอใจแบบ dynamic

### filter term

`FilterTerm` ยังรองรับการเปรียบเทียบ `NotEqual`, `Contains`, `StartsWith`, `EndsWith` และ `In` แบบหลายค่า (สูงสุด 25 ค่า)

ระบบส่งค่าของ filter ต่อไปตามเดิมทุกตัวอักษร ข้อมูลที่ช่องว่างมีความหมายจึงยังจับคู่ได้

### filter expression

`filters` ของ constructor เชื่อมกันด้วย `and` ส่วน filter ที่ต้องการ `or` เป็นต้นไม้ของ `FilterNode`:

- `FilterTerm` คือการเปรียบเทียบหนึ่งตัว
- `FilterGroup` เชื่อม node ตั้งแต่สองตัวขึ้นไปด้วย `FilterLogic.And` หรือ `FilterLogic.Or`

`ListQueryOptions.WithFilter` สร้าง options จากต้นไม้นี้:

```csharp
var filter = new FilterGroup(FilterLogic.And,
[
    new FilterGroup(FilterLogic.Or,
    [
        new FilterTerm("status", "Active"),
        new FilterTerm("status", "Suspended")
    ]),
    new FilterTerm("age", "18", FilterOperator.GreaterThanOrEqual)
]);

var options = ListQueryOptions.WithFilter(filter: filter, page: 1, size: 20);
```

- group ที่มีลูกใช้ตรรกะเดียวกันจะรวมลูกนั้นเข้ามา `a and (b and c)` จึงเท่ากับ `a and b and c`
- `Terms` คืนการเปรียบเทียบทุกตัวใต้ node ตามลำดับที่เขียน
- `Depth` นับจำนวนชั้นของ group ที่ซ้อนกัน
- `HasDisjunction` บอกว่ามี group ใดใช้ `Or` หรือไม่
- expression หนึ่งตัวมีการเปรียบเทียบได้ไม่เกิน 20 ตัว (`MaximumFilterTerms`) และซ้อน group ได้ไม่เกิน 3 ชั้น (`MaximumFilterDepth`) ถ้าเกิน `WithFilter` จะ throw `ArgumentException`

options มี property สองตัวที่ให้ค่า filter:

| Property | ค่า |
| --- | --- |
| `ListQueryOptions.Filter` | expression ทั้งก้อน หรือ `null` เมื่อไม่มี options ที่สร้างจาก `filters` ก็ให้ค่าที่นี่เช่นกัน โดยเชื่อมด้วย `and` |
| `ListQueryOptions.Filters` | รายการการเปรียบเทียบ ตราบที่ expression ใช้แค่ `and` เมื่อ expression มี `or` จะ throw `InvalidOperationException` เพราะรายการแบนแสดง `or` ไม่ได้ |

query ที่รองรับ `or` อ่าน `Filter`

### facet query

`FacetQueryOptions` ให้ input ที่มีขอบเขตแบบเดียวกัน สำหรับ query ค่าที่ไม่ซ้ำหรือ facet `limit` ของ options นี้จำกัดจำนวนค่าที่ facet หนึ่งคืนได้ (default 100 สูงสุด 1000)

ถ้าต้องการคำนวณ facet ภายใต้ filter expression เดียวกับ list query รวมถึง `or` ให้สร้างด้วย `FacetQueryOptions.WithFilter(field, searchTerm, direction, filter, limit)` ซึ่งมีขีดจำกัดเหมือน `ListQueryOptions.WithFilter` และมี `Filter` กับ `Filters` แบบเดียวกัน:

```csharp
var facet = FacetQueryOptions.WithFilter("category", options.SearchTerm, filter: options.Filter);
```

### ค่า enum ใน filter

`EnumFilter` (ใน `Athenex.Whimclean.Application.Queries`) แปลงค่าของ filter เป็นสมาชิกของ enum ด้วยชื่อ โดยไม่สนใจตัวพิมพ์เล็กใหญ่ และปฏิเสธค่าที่ไม่ได้นิยามไว้ ค่าที่เป็นตัวเลข (`"1"`) และรายการที่คั่นด้วยจุลภาคก็ถูกปฏิเสธด้วย filter จึงไม่ผูกกับค่าตัวเลขหรือลำดับของสมาชิก:

- `TryParse<TEnum>` จัดการค่าเดียว
- `Parse<TEnum>` เก็บเฉพาะสมาชิกที่ถูกต้องจากรายการ

validator ของ API (`AllowEnumFilterField<TEnum>` ใน `Athenex.Whimclean.Api.AspNetCore`) และ filter ฝั่ง persistence จึงเห็นตรงกันว่าชื่อใดถูกต้อง

### รายการที่ active

`WhereActive()` ใน `ActivatableQueryExtensions` กรอง `IQueryable<T>` หรือ `IEnumerable<T>` ของ entity ที่เป็น `IActivatable` ให้เหลือเฉพาะรายการที่ active

## การ parse query string อยู่ในแพ็กเกจ API

ไวยากรณ์ filter แบบ `field:operator:value` และไวยากรณ์ sort แบบ `-field` เป็นเรื่องของ HTTP edge `ListQueryParser` จึงอยู่ใน `Athenex.Whimclean.Api.AspNetCore.Queries` (ย้ายไปตั้งแต่ 2.0) parser นี้แปลงค่าดิบจาก query string ให้เป็น `ListQueryOptions`:

```csharp
using Athenex.Whimclean.Api.AspNetCore.Queries;

var options = ListQueryParser.Parse(searchTerm, sort, filters, page, size);
```

ไวยากรณ์ของ expression `filter` ก็อยู่ที่นั่นเช่นกัน หลัง `IFilterParser` README ของแพ็กเกจ [`Athenex.Whimclean.Api.AspNetCore`](../Athenex.Whimclean.Api.AspNetCore/README-TH.md) อธิบายไว้ในหัวข้อ filter expression

แพ็กเกจนี้มีเฉพาะโมเดลที่ parse แล้ว: `ListQueryOptions`, `SortTerm`, `FilterNode`, `FilterTerm`, `FilterGroup`, `FilterLogic`, `FilterOperator`, `SortDirection` และ `FacetQueryOptions`

## ผลลัพธ์การแบ่งหน้า

ใช้ `OffsetPagedResult<T>` สำหรับหน้าแบบมีหมายเลข และ `KeysetPagedResult<T, TKey>` สำหรับการเลื่อนหน้าแบบ cursor

extension `Map` ใน `OffsetPagedResultExtensions` แปลงรายการในหน้า โดยคงหมายเลขหน้า ขนาด และยอดรวมไว้ ใช้เปลี่ยน projection ฝั่ง persistence ให้เป็นโมเดลตอบกลับ:

```csharp
using Athenex.Whimclean.Application.Pagination;

OffsetPagedResult<OrderResponse> response = page.Map(order => new OrderResponse(order.Id));
```

`KeysetPagedResultExtensions` มี `Map` แบบเดียวกันสำหรับ `KeysetPagedResult<T, TKey>` โดยคงขนาดหน้าและ key ของหน้าถัดไปไว้

## ขอบเขตของอีเมล

โค้ด application สร้าง `EmailMessage` และพึ่งพา `IEmailSender`:

```csharp
await emailSender.SendAsync(
    new EmailMessage(
        "member@example.com",
        "Welcome",
        "Your account is ready."),
    cancellationToken);
```

constructor ฉบับเต็มรับผู้รับหลายคน, รายการ CC/BCC, ค่า `from`/`replyTo` ที่กำหนดเอง และไฟล์ `EmailAttachment`:

```csharp
var invoice = new EmailMessage(
    recipients: ["owner@example.com", "billing@example.com"],
    subject: "Invoice 2026-08",
    textBody: "Your invoice is attached.",
    bcc: ["audit@example.com"],
    replyTo: "support@example.com",
    attachments: [new EmailAttachment("invoice.pdf", pdfBytes, "application/pdf")]);
```

- ข้อความต้องมีผู้รับอย่างน้อยหนึ่งคน และมี `textBody` หรือ `htmlBody` อย่างใดอย่างหนึ่ง
- ระบบตัดช่องว่างหัวท้ายของที่อยู่อีเมลและหัวเรื่อง
- `EmailAttachment` รับชื่อไฟล์, เนื้อหาเป็น `ReadOnlyMemory<byte>` และ content type ที่มีค่า default เป็น `application/octet-stream`

โปรเจกต์ infrastructure ที่นำไปใช้เป็นผู้รับผิดชอบการส่งผ่าน SMTP หรือผู้ให้บริการเฉพาะราย

## ค่าที่ยังเป็น placeholder

`ConfigurationPlaceholder.IsUnset` (namespace `Athenex.Whimclean.Application.Configuration`) บอกว่าค่า setting:

- ยังเป็น marker `<set-via-user-secrets>` (`ConfigurationPlaceholder.Value`) ที่ commit ไว้ใน `appsettings.json` หรือ
- หายไปหรือว่างเปล่า

โค้ดชั้น infrastructure ใช้เพื่อปฏิเสธ connection string หรือ secret ที่ยังไม่มีใครใส่ค่า

`Athenex.Whimclean.Api.AspNetCore.Configuration` มี type ชื่อเดียวกันที่ส่งต่อมาที่นี่ ในหนึ่งไฟล์ให้ import namespace เดียว ไม่ใช่ทั้งสอง

Repository และคู่มือสถาปัตยกรรมฉบับเต็ม: https://github.com/athene-x/Whimclean
