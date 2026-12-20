# Athenex.Whimclean.Infrastructure.EntityFrameworkCore.PostgreSQL

[English](README.md)

adapter สำหรับ provider PostgreSQL/Npgsql ของ package EF Core ที่ไม่ผูกกับ provider คือ `Athenex.Whimclean.Infrastructure.EntityFrameworkCore` package นี้ไม่มีโมเดล tenant, การจัดการสมาชิก หรือพฤติกรรมของ API

## การติดตั้ง

```shell
dotnet add package Athenex.Whimclean.Infrastructure.EntityFrameworkCore.PostgreSQL
```

package นี้มี `Npgsql.EntityFrameworkCore.PostgreSQL` มาให้ และขึ้นกับ package EF Core ที่ไม่ผูกกับ provider

## ลงทะเบียน business context

ใช้ `AddPostgreSqlUnitOfWork` เมื่อ context implement `IUnitOfWork` เช่น context ที่สืบทอดจาก `AuditableDbContext` หรือ `MultiTenantDbContext`:

```csharp
using Athenex.Whimclean.Infrastructure.EntityFrameworkCore.PostgreSQL;

services.AddPostgreSqlUnitOfWork<ApplicationDbContext>(
    connectionString,
    postgreSql => postgreSql.MigrationsAssembly(
        "MyApp.Migrations.PostgreSQL"));
```

- คำสั่งนี้เรียก `UseNpgsql` ด้วย connection string
- ลงทะเบียนทั้ง `ApplicationDbContext` และ `IUnitOfWork` แบบ scoped
- อาร์กิวเมนต์ตัวที่สองเป็น `Action<NpgsqlDbContextOptionsBuilder>` จะระบุหรือไม่ก็ได้
- connection string ที่เป็น null หรือช่องว่างจะ throw `ArgumentException`

## ลงทะเบียน EF context ทั่วไป

ใช้ `AddPostgreSqlContext` สำหรับ context ที่ framework เป็นเจ้าของ และต้องไม่กลายเป็น unit of work ของแอปพลิเคชัน เช่น context แยกสำหรับรายงานหรือการเชื่อมต่อระบบภายนอก:

```csharp
services.AddPostgreSqlContext<ReportingDbContext>(
    reportingConnectionString,
    postgreSql => postgreSql.MigrationsAssembly(
        "MyApp.Reporting.Migrations.PostgreSQL"));
```

คำสั่งนี้ลงทะเบียนเฉพาะ DbContext เท่านั้น ไม่มีอย่างอื่น

## ตัวเลือกของ Npgsql

อาร์กิวเมนต์ `configurePostgreSql` ของทั้งสอง method ได้รับ options builder ของ Npgsql การตั้งค่าของ provider จึงใส่ที่นี่ เช่น map enum ของ CLR เข้ากับ enum type ของ PostgreSQL หรือตั้งค่า data source ที่ context สร้างขึ้น:

```csharp
services.AddPostgreSqlUnitOfWork<ApplicationDbContext>(
    connectionString,
    postgreSql => postgreSql
        .MapEnum<OrderStatus>("order_status")
        .ConfigureDataSource(dataSource => dataSource.EnableDynamicJson()));
```

## การค้นหาแบบไม่สนใจตัวพิมพ์

`SearchILike` จำกัด query ให้เหลือแถวที่สมาชิกชนิด string ตัวใดตัวหนึ่งที่ระบุมีคำค้นอยู่:

```csharp
using Athenex.Whimclean.Infrastructure.EntityFrameworkCore.PostgreSQL.Queries;

query = query.SearchILike(options.SearchTerm, user => user.Email, user => user.DisplayName);
```

- ใช้ `EF.Functions.ILike` และ escape `%`, `_` และ `\` ผ่าน `LikePattern`
- คำค้นที่เป็น null จะไม่เปลี่ยน query
- ระบบส่ง pattern เป็น query parameter
- รายการฟิลด์ที่ว่างจะ throw `ArgumentException` ไม่ว่าจะมีคำค้นหรือไม่
- ข้ามเฉพาะคำค้นที่เป็น null คำค้นที่เป็น string ว่างจะกลายเป็น pattern `%%` ซึ่งยังตัดแถวที่ทุกฟิลด์เป็น null ทิ้ง และคำค้นที่เป็นช่องว่างจะค้นหาช่องว่างนั้นจริง ๆ ให้ส่ง `ListQueryOptions.SearchTerm` ซึ่งแปลงค่าว่างและช่องว่างเป็น null และ trim ค่าอื่นให้แล้ว

pattern ที่ขึ้นต้นด้วย `%` ใช้ B-tree index ไม่ได้ บนตารางใหญ่การค้นหาทุกครั้งจึง scan ทั้งตาราง GIN index แบบ trigram จาก extension `pg_trgm` รองรับ `ILIKE '%term%'` ได้ ให้เพิ่มหนึ่งตัวต่อคอลัมน์ที่ค้นหา:

```csharp
// ใน OnModelCreating หรือ ConfigureModel
modelBuilder.HasPostgresExtension("pg_trgm");

// ใน entity configuration
builder.HasIndex(user => user.Email)
    .HasMethod("gin")
    .HasOperators("gin_trgm_ops");
```

คำค้นที่สั้นกว่าสามตัวอักษรได้ประโยชน์จาก trigram index น้อย

## การแยก context

หลาย context ใช้ฐานข้อมูล PostgreSQL เดียวกันได้ โดยค่าเริ่มต้นทุก context บันทึก migration ลงตาราง `__EFMigrationsHistory` ตัวเดียวกัน รายการ migration ที่ apply แล้วของแต่ละ context จึงปนกัน ให้แต่ละ context มีตาราง history และ migrations assembly ของตัวเอง:

```csharp
services.AddPostgreSqlUnitOfWork<ApplicationDbContext>(
    connectionString,
    postgreSql => postgreSql
        .MigrationsAssembly("MyApp.Migrations.PostgreSQL")
        .MigrationsHistoryTable("__EFMigrationsHistory", "app"));

services.AddPostgreSqlContext<ReportingDbContext>(
    connectionString,
    postgreSql => postgreSql
        .MigrationsAssembly("MyApp.Reporting.Migrations.PostgreSQL")
        .MigrationsHistoryTable("__EFMigrationsHistory", "reporting"));
```

ใส่ `--context` ในทุกคำสั่ง `dotnet ef` เพื่อให้ migration ถูกเพิ่มและ apply จาก context ที่ถูกต้อง

Whimclean ไม่รัน migration เองเลย package EF Core จะนำ migration ไปใช้เฉพาะเมื่อเริ่มแอปพลิเคชันด้วย switch `--migrate` ซึ่ง `DatabaseMigration` เป็นผู้จัดการ

multitenancy ไม่ผูกกับ provider context ที่รองรับ tenant ยังคงใช้ `AddPostgreSqlUnitOfWork` ให้ติดตั้ง package EF multitenancy แยกต่างหาก เพื่อสืบทอด context นั้นจาก `MultiTenantDbContext`

Repository และคู่มือสถาปัตยกรรมฉบับเต็ม: https://github.com/athene-x/Whimclean
