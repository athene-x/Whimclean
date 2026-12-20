# Athenex.Whimclean.Identity.Keycloak

[English](README.md)

การเชื่อมต่อ Keycloak สำหรับ Whimclean API แพ็กเกจนี้มี:

- JWT bearer authentication ตามแบบแผน claim ที่ token ของ Keycloak ใช้
- admin API client สำหรับจัดเตรียมผู้ใช้ด้วย service account

## ติดตั้ง

```shell
dotnet add package Athenex.Whimclean.Identity.Keycloak
```

## ยืนยันตัวตนการเรียก API

```csharp
using Athenex.Whimclean.Api.AspNetCore;
using Athenex.Whimclean.Identity.Keycloak;

builder.Services.AddKeycloakAuthentication(builder.Configuration);
builder.Services.AddClaimsCurrentUser<Guid>(options => options.ClaimType = "sub");
```

`AddKeycloakAuthentication(configuration)` bind `KeycloakOptions` จาก section `Keycloak` ส่งชื่อ section อื่นได้ ส่วน overload อีกตัวรับ instance ของ `KeycloakOptions`

```json
{
  "Keycloak": {
    "Authority": "https://auth.example.com/realms/app",
    "Audience": "app-api",
    "MetadataAddress": "http://keycloak:8080/realms/app/.well-known/openid-configuration",
    "RequireHttpsMetadata": true
  }
}
```

`AddKeycloakAuthentication(configuration)` throw `InvalidOperationException` เมื่อไม่มี section หรือ section ไม่ถูกต้อง

### Options ของ authentication

| Setting | ค่าเริ่มต้น | ความหมาย |
| --- | --- | --- |
| `Authority` | ไม่มี | URL สาธารณะของ realm ต้องเป็น URL แบบ absolute ที่ใช้ `http` หรือ `https` |
| `Audience` | ไม่มี | ต้องระบุ เป็น client id ที่ token ต้องมีใน audience |
| `MetadataAddress` | `{Authority}/.well-known/openid-configuration` | ไม่บังคับ เป็น address ของ discovery document เมื่อ API เข้าถึง Keycloak ผ่าน hostname ภายในที่ต่างจาก `Authority` ถ้าใส่ค่า ต้องเป็น absolute URL ที่ใช้ `http` หรือ `https` |
| `RequireHttpsMetadata` | `true` | discovery ต้องใช้ HTTPS หรือไม่ |
| `NameClaimType` | `preferred_username` | claim ที่ใช้เป็นชื่อของ principal |
| `RoleClaimType` | `roles` | claim ที่ใช้เป็น role |
| `RequireAccessTokenType` | `true` | ปฏิเสธ token ที่มี claim `typ` และค่าไม่ใช่ `Bearer` เช่น ID token (`typ: ID`) ที่ออกให้ client ซึ่งเป็น audience ด้วย token ที่ไม่มี `typ` ยังผ่าน |

### สิ่งที่การลงทะเบียนทำ

การลงทะเบียน:

- ปิด inbound claim mapping เพื่อให้ `sub` ยังคงเป็น `sub`
- ตรึง issuer ที่ถูกต้องไว้ที่ `Authority` แม้ discovery จะทำงานกับ `MetadataAddress` ภายใน
- ตรวจ audience
- ปฏิเสธ token ที่ claim `typ` ไม่ใช่ `Bearer` (ดู `RequireAccessTokenType`) โดยครอบ event `OnTokenValidated` ที่แอปตั้งไว้ด้วย
- ใช้ชื่อจาก `preferred_username` และ role จาก `roles` ปรับได้ทั้งคู่ผ่าน `NameClaimType` และ `RoleClaimType`
- ลงทะเบียน authorization service

เมื่อ local user id อยู่ในตารางของคุณเอง ให้ใช้ `AddLocalUserResolution<Guid>` จาก `Athenex.Whimclean.Api.AspNetCore` แทน claims current user

## จัดเตรียมผู้ใช้

```csharp
builder.Services.AddKeycloakAdministration(builder.Configuration);
```

`AddKeycloakAdministration(configuration)` bind `KeycloakAdminOptions` จาก section `KeycloakAdmin` ส่งชื่อ section อื่นได้ ส่วน overload อีกตัวรับ `Action<KeycloakAdminOptions>`

```json
{
  "KeycloakAdmin": {
    "BaseUrl": "http://keycloak:8080",
    "Realm": "app",
    "ClientId": "app-api",
    "ClientSecret": "<set-via-user-secrets>",
    "PasswordSetupClientId": "app-web",
    "PasswordSetupRedirectUrl": "https://app.example.com/"
  }
}
```

client ต้องมี service-account role `manage-users` และ `view-users`

### Options ของ administration

ระบบตรวจ options ตอนเริ่มระบบ:

| Setting | กฎ | ความหมาย |
| --- | --- | --- |
| `BaseUrl` | ต้องเป็น URL แบบ absolute ที่ใช้ `http` หรือ `https` | base URL ของ Keycloak ตามที่ API เข้าถึง |
| `Realm` | ต้องระบุ | realm ที่จัดการผู้ใช้ |
| `ClientId` | ต้องระบุ | confidential client ที่มี service-account role `manage-users` และ `view-users` |
| `ClientSecret` | ต้องระบุ | secret ของ `ClientId` |
| `PasswordSetupClientId` | ต้องระบุเมื่อตั้งค่า `PasswordSetupRedirectUrl` | public client ที่ลิงก์ในemail ตั้งรหัสผ่านใช้ sign in |
| `PasswordSetupRedirectUrl` | เมื่อตั้งค่า ต้องเป็น URL แบบ absolute คือ `https://` หรือ scheme ของแอปเอง เช่น `myapp://auth` และต้องไม่ใช่ file path | ที่ที่ Keycloak ส่งผู้ใช้ไปหลังตั้งรหัสผ่านแล้ว |

### การจัดการผู้ใช้

`IKeycloakUserAdministration` มี method ดังนี้:

| Method | ทำอะไร |
| --- | --- |
| `FindUserByEmailAsync` | ค้นหา email ที่ตรงกันทุกตัวอักษร คืน `Result<KeycloakUserLookup>` โดยเป็น `KeycloakUserLookup.NotFound` เมื่อไม่พบ |
| `CreateUserAsync` | สร้างผู้ใช้ที่เปิดใช้งาน ใช้ email เป็นชื่อ พร้อม required action `VERIFY_EMAIL` และ `UPDATE_PASSWORD` คืน `KeycloakUser` หรือ `UserAlreadyExists` เมื่อซ้ำ |
| `RequiresPasswordSetupAsync` | บอกว่า `UPDATE_PASSWORD` ยังค้างอยู่หรือไม่ |
| `SendPasswordSetupEmailAsync` | ส่ง actions email โดย redirect ไปยัง `PasswordSetupRedirectUrl` ต่อด้วย path ที่เลือกใส่ได้ เมื่อตั้งค่า URL นั้นไว้ path ต้องขึ้นต้นด้วย `/` ตัวเดียว ถ้า path อาจพาลิงก์ไปยัง host อื่น เช่น `//evil.example` หรือ `@evil.example` จะได้ `InvalidReturnPath` |
| `UpdateUserNameAsync`, `SetUserEnabledAsync` | อ่าน แก้ไข แล้วเขียน user representation กลับ |
| `DeleteUserAsync` | สำเร็จแม้ผู้ใช้ไม่อยู่แล้ว |

`KeycloakUser` มีค่าดังนี้:

| Member | ค่า |
| --- | --- |
| `Subject` | ค่า `sub` ใน token ของผู้ใช้ |
| `Email` | email address |
| `FirstName` | ชื่อ ผู้ใช้ที่มีแต่นามสกุล จะได้นามสกุลนั้นเป็น `FirstName` ถ้า Keycloak ไม่มีชื่อของผู้ใช้เลย จะใช้ user name เป็น `FirstName` หรือใช้ email เมื่อ user name ว่าง |
| `LastName` | นามสกุล ถ้ามี |

### Error

ทุกการเรียกคืน `Result` พร้อมหนึ่งใน `KeycloakErrors` แทนการ throw:

| Error | ความหมาย |
| --- | --- |
| `Unavailable` | API ล้มเหลว หมดเวลา เข้าถึงไม่ได้ หรือตอบกลับมาไม่ใช่ JSON ที่คาดไว้ |
| `UserAlreadyExists` | มีผู้ใช้ที่ใช้ email นี้อยู่แล้ว |
| `UserNotFound` | ผู้ใช้ไม่มีอยู่อีกแล้ว |
| `PasswordSetupEmailNotSent` | ส่งemail ตั้งรหัสผ่านไม่ได้ |
| `InvalidReturnPath` | return path ของ `SendPasswordSetupEmailAsync` ไม่ใช่ path ที่ขึ้นต้นด้วย `/` ตัวเดียว เป็น validation error จึง map เป็น 400 |

### พฤติกรรม

- ระบบบันทึก response body จาก Keycloak ลง log โดยตัดไว้ที่ 1,024 ตัวอักษร และไม่ส่งกลับให้ผู้เรียกเลย log ระบุ path ของ request โดยไม่มี query string จึงไม่บันทึก email ที่ค้นหา
- token ของ service account ได้มาด้วย client credentials grant
- `KeycloakAdminTokenProvider` แบบ singleton เก็บ token ไว้ใน cache และต่ออายุก่อนหมดอายุสามสิบวินาที
- เมื่อ Keycloak ปฏิเสธ token ใน cache ด้วย 401 ก่อนหมดอายุ (เช่น restart หรือหมุน key หรือ client secret) ระบบจะทิ้ง token นั้นแล้วส่ง request ซ้ำอีกหนึ่งครั้งด้วย token ใหม่
- การยกเลิกผ่าน cancellation token ของผู้เรียกยัง throw `OperationCanceledException` ตามเดิม

Repository และคู่มือสถาปัตยกรรมฉบับเต็ม: https://github.com/athene-x/Whimclean
