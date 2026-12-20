# Athenex.Whimclean.Infrastructure.EntityFrameworkCore

[English](README.md)

ชั้น persistence ของ EF Core ที่ไม่ผูกกับ provider ครอบคลุม audit stamp, soft delete, การแปลง concurrency exception, การ dispatch domain event และการลงทะเบียน unit of work property ของ audit และ soft delete เป็น shadow property โมเดล domain จึงไม่ต้องประกาศ property เหล่านี้เลย

## การติดตั้ง

```shell
dotnet add package Athenex.Whimclean.Infrastructure.EntityFrameworkCore
dotnet add package Microsoft.EntityFrameworkCore.SqlServer # example provider
```

- package นี้อ้างอิง `Microsoft.EntityFrameworkCore` และ `Microsoft.EntityFrameworkCore.Relational` ให้เพิ่ม provider เอง
- ถ้าฐานข้อมูลเป้าหมายเป็น PostgreSQL ให้ใช้ adapter สำหรับ PostgreSQL แทนการอ้างอิง Npgsql โดยตรง
- package พื้นฐานนี้ไม่มี dependency ต่อ PostgreSQL, Identity, FastEndpoints หรือ multitenancy

## สร้าง business context

```csharp
using Athenex.Whimclean.Application.Context;
using Athenex.Whimclean.Infrastructure.Auditing;
using Athenex.Whimclean.Infrastructure.DomainEvents;
using Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Persistence;
using Microsoft.EntityFrameworkCore;

public sealed class ApplicationDbContext(
    DbContextOptions<ApplicationDbContext> options,
    TimeProvider timeProvider,
    ICurrentUser<Guid> currentUser,
    IAuditActorResolver<Guid, Guid?> auditActorResolver,
    IDomainEventDispatcher domainEventDispatcher)
    : AuditableDbContext<Guid, Guid?>(
        options,
        timeProvider,
        currentUser,
        auditActorResolver,
        domainEventDispatcher)
{
    public DbSet<Order> Orders => Set<Order>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(ApplicationDbContext).Assembly);

        modelBuilder.Entity<Order>(builder =>
        {
            builder.HasAuditStamps();
            builder.HasSoftDelete();
        });
    }
}
```

type parameter มีดังนี้:

- `TUserId` คือตัวระบุผู้ใช้ปัจจุบันที่เชื่อถือได้
- `TActor` คือค่าที่เก็บในคอลัมน์ actor และเป็น nullable ได้

`OnModelCreating` เป็น sealed และทำงานตามลำดับนี้:

1. เรียก `ConfigureModel` ก่อน
2. จากนั้น context เพิ่ม property ของ audit stamp และ soft delete พร้อม query filter ของ soft delete
3. เรียก `ConfigureAdditionalInfrastructureModel` เป็นลำดับสุดท้าย จุดนี้คือ hook ที่ context ของ multitenancy ใช้

constructor ของ base ตั้ง `ChangeTracker.CascadeDeleteTiming` (ดู [soft delete](#soft-delete)) ทำให้ EF Core ตั้งค่า context และสร้าง model ระหว่างที่ context กำลังถูกสร้าง:

- `OnConfiguring` และ `ConfigureModel` ทำงานไปแล้วก่อนที่ body ของ constructor ของคุณจะทำงาน อย่าอ่าน field ที่กำหนดค่าใน constructor body จากสองจุดนี้
- ส่งค่าเหล่านั้นผ่าน `DbContextOptions` (method ลงทะเบียนด้านล่างทำให้แล้ว) หรือเป็นพารามิเตอร์ของ primary constructor แบบตัวอย่างข้างบน ทั้งสองทางมีค่าพร้อมทันเวลา
- error ใน model จะเกิดตอนสร้าง context ไม่ใช่ตอน query ครั้งแรก

override `ValidateApplicationWrites` เพื่อตรวจการเปลี่ยนแปลงที่ track อยู่ ก่อนการประทับ audit stamp ถ้าต้องการยกเลิกการ commit ให้ throw

## ลงทะเบียนกับ EF Core provider ใดก็ได้

```csharp
using Athenex.Whimclean.Infrastructure.EntityFrameworkCore;

services.AddSingleton(TimeProvider.System);
services.AddScoped<ICurrentUser<Guid>, HttpCurrentUser>();
services.AddNullableAuditActorResolver<Guid>();
services.AddDomainEventDispatcher();

services.AddEntityFrameworkCoreUnitOfWork<ApplicationDbContext>((_, options) =>
    options.UseSqlServer(connectionString));
```

เลือกเมธอดลงทะเบียนตามบทบาทของ context:

| เมธอด | การใช้งาน |
| --- | --- |
| `AddEntityFrameworkCoreUnitOfWork<TContext>` | context ต้อง implement `IUnitOfWork` เมธอดนี้ลงทะเบียน context แบบ scoped เป็น interface นั้นด้วย |
| `AddEntityFrameworkCoreContext<TContext>` | สำหรับ context ที่ framework เป็นเจ้าของ และไม่ควรกลายเป็น unit of work ของแอปพลิเคชัน เมธอดนี้ลงทะเบียนเฉพาะ DbContext |

ในแอปพลิเคชัน ASP.NET Core package `Athenex.Whimclean.Api.AspNetCore` มี `ICurrentUser<TUserId>` แบบอิง claim ให้ผ่าน `AddClaimsCurrentUser<TUserId>`

## audit stamp และ soft delete

ทั้งสองอย่างเป็นแบบ opt-in ต่อ entity type ตั้งค่าใน `ConfigureModel` ด้วย extension ของ `EntityTypeBuilder` ใน `Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Persistence`:

| การเรียก | shadow property ที่เพิ่ม | พฤติกรรม |
| --- | --- | --- |
| `builder.HasAuditStamps()` | `CreatedAt` (`DateTimeOffset`), `CreatedBy` (`TActor`), `UpdatedAt` (`DateTimeOffset?`), `UpdatedBy` (`TActor` แบบ nullable) | ประทับ `CreatedAt`/`CreatedBy` ตอน insert และ `UpdatedAt`/`UpdatedBy` ตอน update จาก `TimeProvider` และ `IAuditActorResolver` |
| `builder.HasSoftDelete()` | `IsDeleted` (`bool`), `DeletedAt` (`DateTimeOffset?`), `DeletedBy` (`TActor` แบบ nullable) | `Remove` กลายเป็น soft delete query filter ชื่อ `SoftDeleteFilter` (`QueryFilterNames.SoftDelete`) ซ่อนแถวที่ลบแล้ว |

ชื่อ property เป็นค่าคงที่ใน `AuditStampNames` และ `SoftDeleteNames` annotation เบื้องหลังการเรียกทั้งสองอยู่ใน `PersistenceAnnotations` (`Whimclean:AuditStamps`, `Whimclean:SoftDelete`)

ความเป็น nullable ของ property actor:

- `CreatedBy` เป็น required เมื่อ `TActor` เป็น value type ที่ไม่ nullable เช่น `Guid`
- นอกนั้น `CreatedBy` เป็น nullable รวมถึง reference type ทุกชนิด เช่น `string` เพราะ runtime มองไม่เห็น nullable reference annotation
- actor ของการ update และการลบเป็น nullable เสมอ

ขอบเขตของการเรียกทั้งสอง:

- ระบบข้าม owned type
- ต้องเรียกทั้งสองบน root entity type ของลำดับชั้นการสืบทอด เพราะ EF Core ยอมให้ตั้ง query filter เฉพาะบน root type
- ถ้า entity ประกาศ CLR property ชื่อและชนิดเดียวกันอยู่แล้ว context จะประทับค่าลง property นั้น แทนการเพิ่ม shadow property aggregate จึงเปิดเผย `CreatedAt` ได้เมื่อกฎทางธุรกิจต้องใช้

อ่านค่า shadow ใน query ตามชื่อด้วย `EF.Property` และตั้งค่าคอลัมน์ใน `ConfigureModel` ได้ถ้าค่าเริ่มต้นไม่เหมาะ เพราะ context ใช้ property ที่มีอยู่แล้วแทนการเพิ่มใหม่:

```csharp
builder.Property<DateTimeOffset>(AuditStampNames.CreatedAt).HasColumnName("created_at");

var recent = await dbContext.Orders
    .OrderByDescending(order => EF.Property<DateTimeOffset>(order, AuditStampNames.CreatedAt))
    .ToListAsync(cancellationToken);
```

### soft delete

```csharp
var order = await dbContext.Orders.SingleAsync(order => order.Id == id, cancellationToken);
dbContext.Orders.Remove(order);              // soft delete เมื่อบันทึก
await dbContext.CommitAsync(cancellationToken);

var deleted = await dbContext.Orders
    .IncludeSoftDeleted()                    // ต้องเปิด filter ก่อนจึงเห็นแถวที่ลบ
    .SingleAsync(order => order.Id == id, cancellationToken);
dbContext.Restore(deleted);                  // ล้าง IsDeleted; การบันทึกล้าง DeletedAt/DeletedBy ให้
await dbContext.CommitAsync(cancellationToken);

dbContext.HardDelete(deleted);               // ลบแถวจริง สำหรับงานล้างข้อมูลที่ได้รับอนุญาต
await dbContext.CommitAsync(cancellationToken);
```

member ของ context สำหรับ soft delete:

| Member | ผล |
| --- | --- |
| `Remove` | เก็บแถวไว้ ตั้ง `IsDeleted` และประทับ `DeletedAt`/`DeletedBy` |
| `Restore` | ล้าง `IsDeleted` การบันทึกจะล้าง `DeletedAt`/`DeletedBy` ด้วย เมธอดนี้ throw `InvalidOperationException` ถ้า entity type ไม่ได้ตั้ง `HasSoftDelete()` |
| `HardDelete` | ลบแถวจริง ใช้เฉพาะงานล้างข้อมูลที่ได้รับอนุญาต |
| `IsSoftDeleted(entity)` | บอกว่า entity ที่ track อยู่และรองรับ soft delete มี flag ลบอยู่หรือไม่ |

soft delete บน type ที่เรียก `HasAuditStamps()` ด้วย จะอัปเดต `UpdatedAt`/`UpdatedBy` ไปพร้อมกัน

soft delete ไม่ cascade แถวยังอยู่ในตาราง cascade ของฐานข้อมูลจึงไม่ทำงาน และ context ตั้ง `ChangeTracker.CascadeDeleteTiming` เป็น `OnSaveChanges` ไว้ EF Core จึงไม่ cascade เช่นกัน:

- dependent ไม่ถูกแตะและยังมองเห็นอยู่ ไม่ว่าจะโหลดมาหรือไม่ `Restore` จึงได้ principal กลับมาพร้อม dependent ทั้งหมด
- ถ้าต้องการลบ dependent ด้วย ให้ `Remove` แต่ละตัวเอง dependent ที่ตั้ง soft delete จะถูก soft delete ตัวอื่นจะถูกลบจริง
- `HardDelete` และ `Remove` ของ type ที่ไม่ได้ตั้ง `HasSoftDelete()` ยัง cascade ไปยัง dependent ที่ track อยู่ โดยเกิดตอนบันทึก cascade นี้ทำงานก่อน `ValidateInfrastructureWrites` และ `ValidateApplicationWrites` hook ทั้งสองจึงเห็นการลบที่ cascade ส่วน cascade ฝั่งฐานข้อมูลของแถวที่ไม่ได้โหลดมา hook มองไม่เห็น
- owned type (`OwnsOne`, `OwnsMany` ทั้งแบบมีและไม่มี `ToJson`) เป็นส่วนหนึ่งของเจ้าของ ระบบจึงเก็บไว้กับแถวที่ soft delete

ถ้าต้องการนำเข้าแถวที่ลบไปแล้ว ให้เพิ่มแถวด้วย `Add` แล้วตั้ง `dbContext.Entry(order).Property(SoftDeleteNames.IsDeleted).CurrentValue = true;` ก่อนบันทึก ถ้าแถวไม่มี `DeletedAt` การบันทึกครั้งนั้นจะเขียน `DeletedAt`/`DeletedBy` ให้ ถ้าการนำเข้าใส่ `DeletedAt` มาด้วย การบันทึกจะคงค่าประทับการลบที่ใส่มา การนำเข้าจึงรักษาข้อมูลในอดีตไว้ได้

## พฤติกรรมของ persistence

**ผู้ใช้ปัจจุบัน**

- ทุก record ที่เพิ่ม แก้ไข หรือลบ ต้องมีผู้ใช้ปัจจุบัน มิฉะนั้นการบันทึกจะ throw `CurrentUserRequiredException`
- งานเบื้องหลังควรระบุผู้ใช้ระบบอย่างชัดเจน เช่น `StaticCurrentUser<TUserId>` จาก `Athenex.Whimclean.Application.Context`

**การบันทึก**

- ระบบเขียน audit stamp และเครื่องหมาย soft delete ลง property ที่อธิบายไว้ข้างบน โดยใช้ค่าจาก `TimeProvider` และ `IAuditActorResolver` ค่า `DeletedAt`/`DeletedBy` เขียนเมื่อ flag `IsDeleted` เปลี่ยนค่าระหว่างการแก้ไข และล้างเมื่อกู้คืน
- `Remove` ของ entity type ที่ตั้ง `HasSoftDelete()` จะกลายเป็น soft delete ตอนบันทึก มีเพียง flag ของ soft delete และค่าประทับเท่านั้นที่นับว่าแก้ไข `HardDelete` ข้ามการแปลงนี้
- `DbUpdateConcurrencyException` กลายเป็น `PersistenceConcurrencyException`
- `SaveChanges` แบบ synchronous ไม่รองรับโดยเจตนา ให้ใช้ `SaveChangesAsync` หรือ `IUnitOfWork.CommitAsync`

**Domain event**

- ระบบ snapshot domain event ของ aggregate ก่อนบันทึก ล้างออกจาก aggregate เมื่อบันทึกสำเร็จ แล้วจึง dispatch ด้วย `CancellationToken.None`
- ถ้า handler ล้มเหลว ระบบ throw `DomainEventDispatchException` พร้อม event ที่ยังไม่ได้ส่งใน `UndeliveredEvents` ห้ามบันทึกซ้ำ event ตัวแรกใน `UndeliveredEvents` อาจไปถึง handler ที่ลงทะเบียนก่อนตัวที่ล้มเหลวแล้ว
- event ถูก dispatch ทันทีหลังบันทึก ไม่ได้รอ transaction ที่เปิดครอบไว้เอง (`Database.BeginTransactionAsync`) ใน transaction แบบนั้น handler จะทำงานก่อนข้อมูลถูก commit และการ rollback ไม่ได้ย้อนสิ่งที่ handler ทำไปแล้ว
- `SaveChangesAsync(acceptAllChangesOnSuccess: false)` ยังล้างและ dispatch event อยู่ ถ้าบันทึกการเปลี่ยนแปลงชุดเดิมซ้ำจะไม่มี event ให้ส่ง
- การ dispatch event หลังบันทึกโดยตรงทำงานเฉพาะใน process เท่านั้น ถ้าต้องการ outbox หรือการรับประกันการส่งข้อความแบบ atomic ให้ implement pattern เฉพาะของแอปพลิเคชันนั้นใน context ฝั่งผู้ใช้

## query สำหรับงานดูแลระบบ

named filter ของ EF Core 10 ทำให้ query ที่ได้รับอนุญาตเป็นการเฉพาะ ปิดเฉพาะ soft delete ได้:

```csharp
var includingDeleted = dbContext.Orders
    .IgnoreQueryFilters(["SoftDeleteFilter"]);
```

`IncludeSoftDeleted()` จาก `Athenex.Whimclean.Infrastructure.EntityFrameworkCore` ทำสิ่งเดียวกันโดยอ้างชื่อ filter ควรใช้วิธีใดวิธีหนึ่งนี้แทน `IgnoreQueryFilters()` เปล่า ๆ ซึ่งจะปิดการแยกข้อมูลของ tenant ไปด้วย

## query รายการ

helper ใน `Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Queries` เปลี่ยน `ListQueryOptions` เป็น query ที่อ่านได้ตามลำดับ filter, search, count, order, page, project:

```csharp
using Athenex.Whimclean.Application.Pagination;
using Athenex.Whimclean.Application.Queries;
using Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Queries;
using Microsoft.EntityFrameworkCore;

private static readonly SortFields<Tenant> Sort = new()
{
    { "slug", tenant => tenant.Slug },
    { "name", tenant => tenant.Name },
    { "status", tenant => tenant.Status }
};

public async ValueTask<OffsetPagedResult<TenantResponse>> ListAsync(ListQueryOptions options, CancellationToken ct)
{
    var query = dbContext.Tenants.AsNoTracking();

    foreach (var filter in options.Filters)
    {
        query = (filter.Field, filter.Operator) switch
        {
            ("status", FilterOperator.Equal) when EnumFilter.TryParse<TenantStatus>(filter.Value, out var status) =>
                query.Where(tenant => tenant.Status == status),
            ("status", FilterOperator.In) => ApplyStatusIn(query, EnumFilter.Parse<TenantStatus>(filter.Values)),
            _ => query
        };
    }

    query = query.SearchLike(options.SearchTerm, tenant => tenant.Slug, tenant => tenant.Name);

    var total = await query.LongCountAsync(ct);
    var items = await Sort
        .Order(query, options.Sort, tenant => tenant.Name, tenant => tenant.Id)
        .Page(options)
        .Select(tenant => new TenantResponse(tenant.Id, tenant.Slug, tenant.Name, tenant.Status))
        .ToListAsync(ct);

    return items.ToPage(options, total);
}
```

| Helper | หน้าที่ |
| --- | --- |
| `SortFields<T>` | จับคู่ชื่อ sort ที่ endpoint ยอมรับกับ key selector ใช้ term ตามลำดับ และข้ามชื่อที่ไม่รู้จัก |
| `Order` | overload ที่รับ key เริ่มต้นและ tie-breaker ไม่คืน null เลย และทำให้หน้าผลลัพธ์คงที่ |
| `SearchLike` | จับคู่สมาชิกชนิด string ตัวใดตัวหนึ่งที่ระบุด้วย `EF.Functions.Like` และ escape `%`, `_` และ `\` ในคำค้นผ่าน `LikePattern` |
| `Search` | รับตัวสร้าง predicate ของคุณเอง ซึ่งได้รับ contains pattern ที่ escape แล้ว ใช้เมื่อการค้นหาต้องการมากกว่า LIKE |
| `SearchPredicate.AnyMatch` | ประกอบ predicate หลายฟิลด์บนฟังก์ชันจับคู่ใดก็ได้ |
| `Page` | ใช้ `Offset` และ `Size` กับ query ที่เรียงลำดับแล้ว |
| `ToPage` | ห่อรายการที่ materialize แล้วด้วยหมายเลขหน้า ขนาดหน้า และจำนวนรวม |
| `EnumFilter` | มาจาก package Application แปลงค่าของ filter เป็นสมาชิกของ enum และข้ามชื่อที่ไม่รู้จักซึ่ง validator ปฏิเสธไปแล้ว |

อีกสามข้อเกี่ยวกับ `SearchLike`:

- ระบบส่ง pattern เป็น query parameter compiled query จึงใช้ซ้ำได้ข้ามคำค้น
- ข้ามเฉพาะคำค้นที่เป็น null คำค้นที่เป็น string ว่างจะกลายเป็น pattern `%%` ซึ่งยังตัดแถวที่ทุกฟิลด์เป็น null ทิ้ง และคำค้นที่เป็นช่องว่างจะค้นหาช่องว่างนั้นจริง ๆ ให้ส่ง `ListQueryOptions.SearchTerm` ซึ่งแปลงค่าว่างและช่องว่างเป็น null และ trim ค่าอื่นให้แล้ว
- การแยกตัวพิมพ์เล็กใหญ่เป็นไปตาม collation ของคอลัมน์ package สำหรับ PostgreSQL เพิ่ม `SearchILike` ที่ไม่สนใจตัวพิมพ์ให้

### filter ที่มี `or`

loop บน `options.Filters` บีบ query ทีละการเปรียบเทียบ จึงแสดงได้แค่ `and`

เมื่อ endpoint อนุญาต `or` ใน expression ของ `filter` ค่า `options.Filters` จะ throw สำหรับ request แบบนั้น ให้ใช้ `ApplyFilter` กับ `options.Filter` แทน และคืน predicate ของการเปรียบเทียบทีละตัว:

```csharp
query = query.ApplyFilter(options.Filter, term => (term.Field, term.Operator) switch
{
    ("status", FilterOperator.Equal) when EnumFilter.TryParse<MemberStatus>(term.Value, out var status)
        => member => member.Status == status,
    ("assignee", FilterOperator.Equal) when Guid.TryParse(term.Value, out var id)
        => member => member.AssigneeId == id,
    _ => null
});
```

- `ApplyFilter` เชื่อม predicate ด้วย `&&` และ `||` ตาม group ของ expression แล้วเพิ่ม `Where` หนึ่งครั้ง ถ้า filter เป็น `null` query จะไม่เปลี่ยน
- รองรับ request ที่ใช้ `filters` หรือ expression ที่มีแค่ `and` ด้วย จึงใช้แทน loop ได้เลย ไม่ต้องเขียนคู่กัน
- เมื่อฟังก์ชันคืน `null` สำหรับการเปรียบเทียบใด `ApplyFilter` จะ throw `NotSupportedException` เพราะการทิ้งข้างหนึ่งของ `or` จะคืนแถวที่ client ไม่ได้ขอ
- ดูแลให้ allow-list ของ validator ตรงกับฟิลด์และ operator ที่ฟังก์ชันรู้จักเสมอ
- `FilterPredicate.Build` คืน `Expression<Func<T, bool>>` ที่ประกอบแล้ว ใช้เมื่อต้องการตัว predicate เอง ระบบ inline predicate บน parameter ตัวเดียว ผลลัพธ์จึงแปลได้เหมือน lambda ที่เขียนเอง

## นำ migration ไปใช้จาก image ของแอปพลิเคชัน

```csharp
using Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Operations;

var app = builder.Build();

if (DatabaseMigration.IsRequested(args))
{
    await app.Services.MigrateDatabaseAsync<ApplicationDbContext>();
    return;
}
```

จากนั้นการ deploy จะรัน container เดียวกันหนึ่งครั้งด้วย `--migrate` ก่อนเริ่มแอปพลิเคชัน แทนการส่งเครื่องมือ EF ไปยังเซิร์ฟเวอร์

- switch คือ `DatabaseMigration.CommandLineSwitch` เทียบแบบไม่สนใจตัวพิมพ์
- ระบบ log migration ที่ค้างอยู่ตามชื่อ เมื่อแอปพลิเคชันลงทะเบียน logging ไว้
- `MigrateDatabaseAsync` คืนจำนวน migration ที่นำไปใช้

Repository และคู่มือสถาปัตยกรรมฉบับเต็ม: https://github.com/athene-x/Whimclean
