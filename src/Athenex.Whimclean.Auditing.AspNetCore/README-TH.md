# Athenex.Whimclean.Auditing.AspNetCore

[English](README.md)

ส่งข้อมูลที่ HTTP request ปัจจุบันรู้เกี่ยวกับผู้เรียกให้ `Athenex.Whimclean.Auditing`

## ติดตั้ง

```shell
dotnet add package Athenex.Whimclean.Auditing.AspNetCore
```

## ลงทะเบียน

```csharp
using Athenex.Whimclean.Auditing;
using Athenex.Whimclean.Auditing.AspNetCore;

services.AddAuditing<Guid, Guid>();
services.AddHttpAuditRequestContext();
```

`AddHttpAuditRequestContext` ลงทะเบียน HTTP context accessor และแทนที่การลงทะเบียน `IAuditRequestContext` จึงเรียกก่อนหรือหลัง `AddAuditing` ก็ได้

`HttpAuditRequestContext` เข้าแทน null context ที่ `AddAuditing` ลงทะเบียนไว้

## สิ่งที่ context อ่าน

`HttpAuditRequestContext` อ่านค่าต่อไปนี้:

- ชื่อผู้กระทำ เมื่อ principal ยืนยันตัวตนแล้ว โดยอ่านจาก claim `name` ก่อน ถัดมาคือ `email` แล้วจึงเป็นชื่อของ identity
- correlation id โดยอ่านจาก `X-Correlation-Id` (`HttpAuditRequestContext.CorrelationHeader`) ก่อน ถัดมาคือ `X-Request-Id` (`HttpAuditRequestContext.RequestIdHeader`) แล้วจึงเป็น trace identifier ของ request
- remote address และ header `User-Agent`

## พฤติกรรม

- claim และ header ที่ว่างถือว่าไม่มี
- นอก request ทุกค่าเป็น null งาน background จึงยังทำงานได้
- เมื่ออยู่หลัง reverse proxy ค่า remote address จะเป็นของ proxy เว้นแต่แอปพลิเคชันเชื่อถือ proxy นั้น ให้ลงทะเบียน `AddTrustedProxies` จาก `Athenex.Whimclean.Api.AspNetCore` และเรียก `app.UseForwardedHeaders()` เป็นตัวแรก จากนั้นรายการ audit จะบันทึก address ของ client

Repository และคู่มือสถาปัตยกรรมฉบับเต็ม: https://github.com/athene-x/Whimclean
