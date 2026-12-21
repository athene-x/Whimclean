# Athenex.Whimclean.Infrastructure.Email.Smtp

[English](README.md)

ส่งอีเมลผ่าน SMTP โดย implement `IEmailSender` จาก `Athenex.Whimclean.Application` บน `System.Net.Mail`

## ติดตั้ง

```shell
dotnet add package Athenex.Whimclean.Infrastructure.Email.Smtp
```

## ลงทะเบียน

ใส่ค่า options ได้สองทาง คือจาก configuration หรือเขียนในโค้ด

### จาก configuration

ส่ง configuration เข้าไป options จะ bind จาก section `Email` หรือ section ที่ระบุ:

```csharp
using Athenex.Whimclean.Infrastructure.Email.Smtp;

services.AddSmtpEmailSender(configuration);              // section "Email"
services.AddSmtpEmailSender(configuration, "Mail");      // section อื่น
```

ระบบตรวจ options ตอน host เริ่มทำงาน ทั้งใน web application และ worker ถ้า setting หายไป แอปจะไม่เริ่มทำงาน

### ในโค้ด

```csharp
using Athenex.Whimclean.Infrastructure.Email.Smtp;

services.AddSmtpEmailSender(options =>
{
    options.Host = "smtp.example.com";
    options.Port = 587;
    options.From = "noreply@example.com";
    options.FromName = "Example";
    options.User = "smtp-user";
    options.Password = configuration["Email:Password"];
});
```

เมื่อใช้ delegate ระบบตรวจ options ตอนใช้งานครั้งแรก ไม่ใช่ตอนเริ่มระบบ

## Options

`SmtpEmailOptions` มี setting ดังนี้:

| Setting | ค่าเริ่มต้น | ความหมาย |
| --- | --- | --- |
| `Host` | ไม่มี ต้องระบุ | host name ของ SMTP server |
| `Port` | 587 | port ของ SMTP server ต้องเป็น TCP port ที่ถูกต้อง port 465 (implicit TLS) ใช้ไม่ได้ ดูด้านล่าง |
| `From` | ไม่มี ต้องระบุ | address ผู้ส่ง ใช้เมื่อข้อความไม่ได้ระบุผู้ส่งเอง |
| `FromName` | ไม่มี | ชื่อที่แสดงคู่กับ `From` |
| `User` | ไม่มี | user name สำหรับ authentication ถ้าไม่ตั้งค่า ระบบจะไม่ส่ง credential |
| `Password` | ไม่มี | password สำหรับ authentication |
| `EnableSsl` | `true` | เจรจา STARTTLS กับ server |
| `TimeoutSeconds` | 30 | timeout ของการส่ง ต้องเป็นค่าบวก |

`Validate()` ล้มเหลวพร้อมข้อความที่ระบุชื่อ setting เมื่อ:

- ไม่มี `Host` หรือ `From` หรือ `From` ไม่ใช่ email address ที่ถูกต้อง
- `Port` ไม่ใช่ TCP port ที่ถูกต้อง
- `TimeoutSeconds` ไม่เป็นค่าบวก

## พฤติกรรม

**เนื้อหาข้อความ**

- ข้อความที่มี body ทั้งสองแบบ ส่งเป็น plain text พร้อม HTML alternate view ข้อความที่มี body เดียว ส่งตามที่เป็น
- `From` บนข้อความมีผลเหนือผู้ส่งที่ตั้งค่าไว้
- `ReplyTo`, CC, BCC และไฟล์แนบ map ตรงตัว ไฟล์แนบคง content type ที่ประกาศไว้ และระบุชื่อไฟล์ทั้งใน `Content-Type` และ `Content-Disposition`

**การเชื่อมต่อ**

- `EnableSsl` เจรจา STARTTLS และเปิดอยู่โดยค่าเริ่มต้น
- `System.Net.Mail` ไม่รองรับ implicit TLS server ที่เชื่อมต่อผ่าน port 465 จะรอ TLS handshake ที่ client ไม่เคยเริ่ม การส่งจึงล้มเมื่อหมด timeout ให้ใช้ submission port ของ server ซึ่งปกติคือ 587 คู่กับ STARTTLS
- ระบบส่ง credential เฉพาะเมื่อตั้งค่า `User`
- การส่งแต่ละครั้งสร้าง `SmtpClient` ใหม่ พร้อม timeout ที่ตั้งค่าไว้

**การลงทะเบียน**

- sender ลงทะเบียนด้วย `TryAddScoped` ดังนั้น `IEmailSender` ที่แอปพลิเคชันจัดหาเองจะมีผลแทน

Repository และคู่มือสถาปัตยกรรมฉบับเต็ม: https://github.com/athene-x/Whimclean
