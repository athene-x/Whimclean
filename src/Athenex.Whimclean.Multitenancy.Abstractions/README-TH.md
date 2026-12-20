# Athenex.Whimclean.Multitenancy.Abstractions

[English](README.md)

contract แบบไม่มี dependency สำหรับ multitenancy ที่เลือกใช้ได้ แอปพลิเคชันผู้ใช้งานเป็นเจ้าของการจัดการ tenant package นี้กำหนดเฉพาะขอบเขตการเชื่อมต่อเท่านั้น

type ทั้งหมดอยู่ใน namespace `Athenex.Whimclean.Multitenancy`

## การติดตั้ง

```shell
dotnet add package Athenex.Whimclean.Multitenancy.Abstractions
```

แอปพลิเคชันส่วนใหญ่ติดตั้ง adapter multitenancy สำหรับ EF หรือ ASP.NET Core แทน และได้ package นี้มาโดยอ้อม

package นี้ไม่มี dependency ต่อ Domain, Application, EF Core, ASP.NET Core, Identity หรือ provider ฐานข้อมูล

## ทำเครื่องหมาย entity ที่ tenant เป็นเจ้าของ

```csharp
using Athenex.Whimclean.Multitenancy;

public sealed class Order : IMultiTenant<Guid>
{
    public Guid Id { get; init; }
    public Guid TenantId { get; init; }
}
```

`IMultiTenant<TTenantId>` ระบุความเป็นเจ้าของข้อมูลผ่าน `TenantId` แบบอ่านอย่างเดียว adapter EF ที่เลือกใช้ได้ใช้ interface นี้ทำ query filter และตรวจสอบการเขียน

## tenant ที่ร้องขอ กับ tenant ปัจจุบัน

| contract | ใช้แทน |
| --- | --- |
| `IRequestedTenant<TTenantId>` | tenant ที่ยังไม่น่าเชื่อถือ ซึ่งเลือกมาจาก header, route, host หรือข้อมูลนำเข้าอื่นของ request ในลักษณะเดียวกัน |
| `ICurrentTenant<TTenantId>` | tenant ที่กำหนดขึ้นหลังผ่านการอนุญาตแล้วเท่านั้น |

ทั้งสองมี `TryGetTenantId(out TTenantId tenantId)` ซึ่งคืนค่า `false` เมื่อไม่มี tenant

การแยก contract ทั้งสองออกจากกันป้องกันไม่ให้ข้อมูลนำเข้าของ request กลายเป็นขอบเขตข้อมูลที่ได้รับอนุญาตโดยอัตโนมัติ

## host ที่ไม่มีการ resolve tenant ผ่าน HTTP

`AmbientCurrentTenant<TTenantId>` คือ `ICurrentTenant<TTenantId>` ที่ทำงานบน scope แบบ async-local ใช้สำหรับ host ที่ไม่มีการ resolve tenant ผ่าน HTTP เช่น background worker หรือ seeder

ให้ห่องานที่ผูกกับ tenant ด้วย `using (AmbientCurrentTenant<Guid>.Begin(tenantId))`

- scope ซ้อนกันได้
- การ dispose จะคืนค่า tenant ก่อนหน้า
- ผู้เรียกเป็นผู้รับรอง tenant เอง เพราะจุดนี้ไม่มีการตรวจสอบสิทธิ์เข้าถึง
- การ dispose scope ซ้ำจะไม่มีผลอะไรเพิ่ม
- `Begin` ปฏิเสธค่า default ของ `TTenantId` (เช่น `Guid.Empty`) เพราะไม่ได้ระบุ tenant ใด

scope ไหลไปตาม async flow ให้เรียก `Begin` และ dispose ใน method เดียวกัน scope ที่เปิดใน async method แล้ว return token ออกไปจะไม่ตามไปถึงผู้เรียก

`Begin` มีผลเมื่อ `AmbientCurrentTenant<TTenantId>` เป็น `ICurrentTenant<TTenantId>` ที่ลงทะเบียนไว้ และใน API host ที่ใช้ `Athenex.Whimclean.Api.AspNetCore.Multitenancy` ตั้งแต่ 2.3.0 เพราะ tenant context ของ HTTP จะ fall back ไปใช้ scope แบบ ambient เมื่อ request ไม่ได้กำหนด tenant background service จึงเรียก `Begin` ได้ ส่วน implementation อื่นของ `ICurrentTenant<TTenantId>` จะไม่เห็น scope นี้เว้นแต่จะอ่านเอง

## การตรวจสอบสิทธิ์เข้าถึงที่ผู้ใช้เป็นเจ้าของ

implement `ITenantAccessValidator<TUserId, TTenantId>` ให้ทำงานกับที่เก็บข้อมูล membership และกฎของแอปพลิเคชันเอง:

```csharp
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

implementation ควรเป็นแบบ fail closed และคืนค่า `false` สำหรับผู้ใช้หรือ tenant ที่ไม่รู้จัก

ผู้ใช้ package เป็นเจ้าของ:

- entity `Tenant` และ `TenantMembership`
- การสร้าง ระงับ และลบ tenant
- การเชิญ บทบาท สถานะ และวันหมดอายุของ membership
- กฎการสมัครสมาชิกหรือสิทธิ์การใช้งาน
- การอนุญาตข้าม tenant สำหรับผู้ดูแลระบบ

## exception

package นี้ยังกำหนด exception สองตัวสำหรับขอบเขต persistence แบบ fail closed:

| exception | สถานการณ์ |
| --- | --- |
| `CurrentTenantRequiredException` | กำลังจะบันทึกการเปลี่ยนแปลงที่ tenant เป็นเจ้าของ โดยยังไม่มี tenant ปัจจุบันที่กำหนดไว้ |
| `TenantAccessViolationException` | การบันทึกจะเพิ่ม แก้ หรือลบ record ที่ `TenantId` ไม่ตรงกับ tenant ปัจจุบัน หรือจะแก้ `TenantId` ของ record (แม้จะแก้เป็น tenant ปัจจุบันก็ตาม) |

Repository และคู่มือสถาปัตยกรรมฉบับเต็ม: https://github.com/athene-x/Whimclean
