# Athenex.Whimclean.Api.AspNetCore

[English](README.md)

แพ็กเกจ API หลักของแอปพลิเคชัน Whimclean ออกแบบสำหรับ ASP.NET Core Minimal APIs และให้สิ่งต่อไปนี้:

- การลงทะเบียนการจัดการ error และเอกสาร OpenAPI ในครั้งเดียว
- การตรวจสอบ request ด้วย FluentValidation ที่ใช้ได้ทั้งกับ route group และ endpoint รายตัว
- สัญญา `ListQueryRequest` สำหรับ endpoint แบบรายการที่แบ่งหน้า เรียงลำดับ และกรองได้
- รูปร่าง error response เดียวสำหรับ exception, response ตาม status code ที่ไม่มี body, ความล้มเหลวของ validation และ `Result` ของ domain ที่ล้มเหลว
- การ resolve ผู้ใช้ปัจจุบันจาก claim หรือจากตารางผู้ใช้ภายใน
- health endpoint, rate limit ต่อผู้เรียก และ options ที่ผ่านการตรวจสอบสำหรับ host

แอปพลิเคชันที่เขียนด้วย FastEndpoints ให้ติดตั้ง [`Athenex.Whimclean.Api.FastEndpoints`](https://github.com/athene-x/Whimclean/blob/main/src/Athenex.Whimclean.Api.FastEndpoints/README-TH.md) แทน adapter นั้นต่อยอดจากแพ็กเกจนี้ ทั้งสองรูปแบบจึงใช้สัญญาและ response ชุดเดียวกัน

## สารบัญ

- [การติดตั้ง](#การติดตั้ง)
- [เริ่มต้นใช้งาน](#เริ่มต้นใช้งาน)
- [อ้างอิงการลงทะเบียน](#อ้างอิงการลงทะเบียน)
- [OpenAPI](#openapi)
- [การตรวจสอบ request](#การตรวจสอบ-request)
- [endpoint แบบรายการ](#endpoint-แบบรายการ)
- [error response](#error-response)
- [การ map result เป็น HTTP](#การ-map-result-เป็น-http)
- [ผู้ใช้ปัจจุบัน](#ผู้ใช้ปัจจุบัน)
- [งานปฏิบัติการ](#งานปฏิบัติการ)
- [options ที่ผ่านการตรวจสอบ](#options-ที่ผ่านการตรวจสอบ)

## การติดตั้ง

```shell
dotnet add package Athenex.Whimclean.Api.AspNetCore
```

แพ็กเกจนี้ขึ้นกับ `Athenex.Whimclean.Application`, `FluentValidation` และ `Microsoft.AspNetCore.OpenApi`

## เริ่มต้นใช้งาน

```csharp
using Athenex.Whimclean.Api.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddMinimalApi();
builder.Services.AddApiValidatorsFromAssemblyContaining<Program>();

var app = builder.Build();

app.UseApiErrorHandling();
app.UseAuthentication();   // when authentication is configured
app.UseAuthorization();    // when authorization is configured
app.UseMinimalApi();

var api = app.MapApiGroup();
api.MapGet("orders", () => Results.Ok());

app.Run();
```

ด้วยการตั้งค่านี้:

- endpoint ทุกตัวที่ map บน `api` อยู่ภายใต้ `/api/v1`
- ระบบตรวจอาร์กิวเมนต์ของ handler ที่ชนิดมี validator ลงทะเบียนไว้ ก่อน handler ทำงาน
- ความล้มเหลวทุกแบบ ตั้งแต่ exception ที่ throw ออกมาไปจนถึง 404 ที่ไม่มี body ตอบด้วย error body ร่วมตามที่อธิบายใน [error response](#error-response)
- `UseApiErrorHandling()` มาเป็นตัวแรก (ต่อจาก `UseForwardedHeaders()` ถ้าแอปใช้) การจัดการ error ครอบเฉพาะ middleware ที่เพิ่มหลังมัน ถ้าวางไว้หลัง authentication ระบบจะตอบ 401 หรือ 403 จาก authorization middleware โดยไม่มี body และ exception จาก middleware ก่อนหน้าจะไม่ได้ error body `UseMinimalApi` เรียกซ้ำอีกครั้งได้โดยไม่มีผลอะไร
- เอกสาร OpenAPI ให้บริการที่ `/openapi/v1.json`

## อ้างอิงการลงทะเบียน

| เมธอด | ใช้กับ | หน้าที่ |
| --- | --- | --- |
| `AddMinimalApi(configureOpenApi)` | `IServiceCollection` | ลงทะเบียน `AddApiErrorHandling` และเอกสาร OpenAPI delegate (ถ้ามี) ใช้ปรับแต่ง `OpenApiOptions` |
| `AddApiValidatorsFromAssembly(assembly, lifetime)` | `IServiceCollection` | ลงทะเบียน `IValidator<T>` ที่เป็น concrete ทุกตัวใน assembly ภายใต้ interface ของมัน ค่าเริ่มต้นเป็น scoped และใช้ `TryAdd` ดังนั้นการลงทะเบียนที่ระบุเองจะชนะ ระบบข้าม validator ที่เป็น abstract และ open generic |
| `AddApiValidatorsFromAssemblyContaining<T>(lifetime)` | `IServiceCollection` | เหมือนข้างต้น สำหรับ assembly ที่มี `T` |
| `AddApiErrorHandling()` | `IServiceCollection` | เฉพาะการจัดการ error: สายของ `IApiExceptionMapper`, `ApiExceptionHandler` และการรองรับ ProblemDetails |
| `UseMinimalApi(openApiRoutePattern)` | `WebApplication` | `UseApiErrorHandling` (ถ้ายังไม่ได้เรียก) บวก endpoint ของ OpenAPI ส่ง `null` เพื่อไม่ map เอกสาร |
| `UseApiErrorHandling()` | `IApplicationBuilder` | การจัดการ exception และ body สำหรับ response 400, 401, 403, 404, 405, 413, 415 และ 429 ที่จบโดยไม่มี body ให้เรียกก่อน authentication และเฉพาะการเรียกครั้งแรกเท่านั้นที่เพิ่ม middleware |
| `MapApiGroup(routePrefix)` | `IEndpointRouteBuilder` | สร้าง route group (ค่าเริ่มต้น `api/v1`) พร้อมการตรวจสอบ request |
| `WithRequestValidation()` | endpoint หรือ group | ใส่การตรวจสอบ request ให้ endpoint ที่ map นอก group |

## OpenAPI

`AddMinimalApi` ลงทะเบียนเอกสาร ส่วน `UseMinimalApi` map เอกสารไว้ที่ `/openapi/{documentName}.json`

ปรับแต่งเอกสารผ่าน `OpenApiOptions`:

```csharp
builder.Services.AddMinimalApi(openApi =>
    openApi.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "Orders API";
        return Task.CompletedTask;
    }));
```

หากต้องการเปิดเอกสารเฉพาะใน development ให้ไม่ map เอกสารแล้ว map เองตามเงื่อนไข:

```csharp
app.UseMinimalApi(openApiRoutePattern: null);

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
```

## การตรวจสอบ request

### หลักการทำงาน

1. `MapApiGroup` (หรือ `WithRequestValidation`) ผูก endpoint filter factory เข้ากับ group หรือ endpoint
2. ตอนเริ่มระบบ factory ตรวจ handler แต่ละตัวครั้งเดียว และจดจำพารามิเตอร์ที่ชนิดมี `IValidator<T>` ลงทะเบียนไว้ endpoint ที่ไม่มีพารามิเตอร์เช่นนั้นทำงานเหมือนเดิม โดยไม่มีค่าใช้จ่ายเพิ่ม
3. ในแต่ละ request ระบบตรวจอาร์กิวเมนต์ที่จดจำไว้ตามลำดับพารามิเตอร์ ความล้มเหลวแรกจะหยุด handler และตอบ 400 `Validation.Failed`

### การเขียน validator

validator คือ `AbstractValidator<T>` ธรรมดาของ FluentValidation โดย `AddApiValidatorsFromAssembly` เป็นตัวลงทะเบียนให้ ส่วน dependency รับผ่าน constructor

```csharp
using FluentValidation;

public sealed record CreateOrderRequest(string CustomerId, decimal Total);

public sealed class CreateOrderRequestValidator : AbstractValidator<CreateOrderRequest>
{
    public CreateOrderRequestValidator()
    {
        RuleFor(request => request.CustomerId).NotEmpty();
        RuleFor(request => request.Total).GreaterThan(0);
    }
}

api.MapPost("orders", (CreateOrderRequest request) => Results.Created());
```

### response ของการตรวจสอบ

```json
{
  "code": "Validation.Failed",
  "description": "One or more validation errors occurred.",
  "errors": [
    { "code": "NotEmptyValidator", "description": "'Customer Id' must not be empty.", "field": "customerId" },
    { "code": "GreaterThanValidator", "description": "'Total' must be greater than '0'.", "field": "total" }
  ]
}
```

แต่ละรายการมีรหัส error ของ FluentValidation, ข้อความ และชื่อ property แบบ camelCase path ที่ซ้อนกันจะแปลงทุกส่วนและคง indexer ไว้ตามเดิม `Items[0].ProductName` จึงเป็น `items[0].productName` ความล้มเหลวที่ไม่ผูกกับ property ใดจะมี `field: null`

### การตรวจสอบด้วยตนเอง

`ValidationHttpMapper` สร้าง response แบบเดียวกันจากผลของ FluentValidation ใดก็ได้:

```csharp
using Athenex.Whimclean.Api.AspNetCore.Errors;

var result = await validator.ValidateAsync(request, cancellationToken);
if (!result.IsValid)
{
    return result.ToHttpResult();   // 400 พร้อม body ข้างต้น
}
```

`failures.ToApiErrorResponse()` คืนเฉพาะ body สำหรับกรณีที่ตั้ง status code เองที่อื่น

## endpoint แบบรายการ

`ListQueryRequest` คือสัญญา query string ที่ endpoint แบบรายการซึ่งแบ่งหน้าแบบ offset ใช้ร่วมกัน:

| พารามิเตอร์ | ความหมาย | ค่าเริ่มต้น |
| --- | --- | --- |
| `searchTerm` | ข้อความค้นหาที่จับคู่กับฟิลด์ค้นหาของ endpoint | ไม่มี |
| `sort` | ชื่อฟิลด์คั่นด้วยจุลภาค นำหน้าด้วย `-` เพื่อเรียงจากมากไปน้อย | ไม่มี |
| `filters` | รายการ `field:operator:value` ซ้ำได้หลายค่า | ไม่มี |
| `filter` | expression หนึ่งค่าที่มี `and`, `or` และวงเล็บ ใช้แทน `filters` | ไม่มี |
| `page` | หมายเลขหน้าเริ่มที่ 1 | `1` |
| `size` | จำนวนรายการต่อหน้า | `10` |

ไวยากรณ์ของ `sort` และ `filters`:

- `sort` คือรายการชื่อฟิลด์คั่นด้วยจุลภาค นำหน้าชื่อด้วย `-` เพื่อเรียงจากมากไปน้อย
- `filters` แต่ละรายการอยู่ในรูป `field:operator:value`
- operator ที่ใช้ได้คือ `eq`, `ne`, `gt`, `ge`, `lt`, `le`, `cn` (contains), `sw`, `ew` และ `in` (ค่าหลายค่าคั่นด้วยจุลภาค)
- รหัส operator ไม่สนตัวพิมพ์ใหญ่เล็ก

expression ของ `filter` อธิบายไว้ในหัวข้อ [filter expression](#filter-expression)

`ListQueryParser` ใน `Athenex.Whimclean.Api.AspNetCore.Queries` แปลงค่าดิบเหล่านี้เป็น `ListQueryOptions`:

- `Parse`, `ParseSort` และ `ParseFilters` throw `FormatException` เมื่อ input ผิด
- `TryParseFilter` และ `TryParseSort` รายงานข้อผิดพลาดที่อ่านเข้าใจได้โดยไม่ throw และ `ListQueryRequestValidator<TRequest>` ใช้สองเมธอดนี้

### การนิยาม request และ validator

สืบทอด request หนึ่งตัวต่อ endpoint สืบทอด validator ของมันจาก `ListQueryRequestValidator<TRequest>` และประกาศฟิลด์ที่ endpoint รองรับ:

```csharp
using Athenex.Whimclean.Api.AspNetCore.Queries;
using Athenex.Whimclean.Application.Queries;

public sealed class ListOrdersRequest : ListQueryRequest;

public sealed class ListOrdersRequestValidator : ListQueryRequestValidator<ListOrdersRequest>
{
    public ListOrdersRequestValidator()
    {
        AllowSortFields("createdAt", "total");
        AllowEnumFilterField<OrderStatus>("status");
        AllowFilterField("createdAt", FilterOperator.GreaterThanOrEqual, FilterOperator.LessThan);
    }
}
```

### การ map endpoint

bind request ด้วย `[AsParameters]` การตรวจสอบ request ของ group รัน validator ก่อน handler ดังนั้น `ToListQueryOptions()` จะได้รับเฉพาะข้อมูลที่ถูกต้องเสมอ:

```csharp
api.MapGet("orders", async (
    [AsParameters] ListOrdersRequest request,
    IOrderQueries queries,
    CancellationToken cancellationToken) =>
    Results.Ok(await queries.ListAsync(request.ToListQueryOptions(), cancellationToken)));
```

การ bind ของ Minimal API เก็บค่า `filters` ที่ซ้ำกันแต่ละค่าไว้ทั้งค่า ดังนั้นค่า `in` ที่คั่นด้วยจุลภาค เช่น `status:in:draft,published` จะอยู่ใน filter เดียว

### กฎการตรวจสอบ

validator พื้นฐานปฏิเสธ:

- ค่า `sort`, `filters` และ `filter` ที่ผิดรูปแบบ
- request ที่ส่งทั้ง `filters` และ `filter`
- `page` ที่น้อยกว่า 1 และ `size` ที่อยู่นอกช่วง 1 ถึง `ListQueryOptions.MaximumSize`
- filter มากกว่า `ListQueryOptions.MaximumFilters` รายการ
- expression ของ `filter` ที่ยาวเกิน `ListQueryParser.MaximumFilterLength` ตัวอักษร
- expression ของ `filter` ที่มีการเปรียบเทียบมากกว่า `ListQueryOptions.MaximumFilterTerms` ตัว
- expression ของ `filter` ที่ซ้อนกลุ่มลึกกว่า `ListQueryOptions.MaximumFilterDepth` ชั้น
- `or` ใน expression ของ `filter` ที่ endpoint ยังไม่ได้อนุญาต
- expression ของ `filter` ทุกแบบ เมื่อ endpoint ไม่ได้อนุญาตฟิลด์ filter ใดเลย
- `searchTerm` ที่ยาวเกิน `ListQueryOptions.MaximumSearchLength`

allow-list เพิ่มกฎเฉพาะของแต่ละ endpoint:

| เมธอด | ผล |
| --- | --- |
| `AllowSortFields(params string[] fields)` | เฉพาะฟิลด์ที่ระบุเท่านั้นที่ปรากฏใน `sort` ได้ |
| `AllowFilterField(field, params operators)` | ฟิลด์นี้กรองได้ด้วย operator ที่ระบุ (`Equal` และ `In` เมื่อไม่ระบุ) และรับค่าใดก็ได้ |
| `AllowFilterField(field, isValidValue, params operators)` | เหมือนข้างต้น แต่รับเฉพาะค่าที่ predicate คืน `true` |
| `AllowEnumFilterField<TEnum>(field, params operators)` | เหมือนข้างต้น แต่รับเฉพาะชื่อสมาชิกของ `TEnum` โดยไม่สนตัวพิมพ์ใหญ่เล็ก (ไม่รับค่าตัวเลข) |
| `AllowOrWithin(params string[] fields)` | expression ของ `filter` ต่อการเปรียบเทียบของฟิลด์เดียวกันด้วย `or` ได้ สำหรับแต่ละฟิลด์ที่ระบุ ฟิลด์เหล่านี้ต้องอนุญาตด้วย `AllowFilterField` ด้วย |
| `AllowOrAcross(params string[] fields)` | expression ของ `filter` ต่อการเปรียบเทียบของฟิลด์ในชุดนี้ด้วย `or` ได้ ทั้งข้ามฟิลด์และภายในฟิลด์เดียวกัน ต้องระบุอย่างน้อยสองฟิลด์ และต้องอนุญาตด้วย `AllowFilterField` ด้วย |

พฤติกรรมของ allow-list:

- เมื่ออนุญาตฟิลด์ filter ใดแล้ว ระบบปฏิเสธ filter ที่ระบุฟิลด์อื่น
- ถ้าไม่มี allow-list ของฟิลด์ filter ทุกฟิลด์ของ `filters` จะผ่าน และ query เป็นผู้ตัดสินว่าจะทำอย่างไรกับฟิลด์ที่ไม่รู้จัก โดยปกติ loop ที่วนบน `ListQueryOptions.Filters` จะข้ามไป ส่วน expression ของ `filter` จะถูกปฏิเสธ เพราะ `ApplyFilter` throw เมื่อเจอการเปรียบเทียบที่ query ไม่รู้จัก endpoint ที่รับ `filter` จึงต้องอนุญาตฟิลด์ของตน
- ถ้าไม่เรียก `AllowSortFields` ทุกฟิลด์ของ sort จะผ่าน และ query จะข้ามชื่อที่ไม่รู้จัก
- ข้อความปฏิเสธระบุชื่อฟิลด์ operator หรือค่าที่ผิด เช่น `Sort field 'email' is not supported.`

### filter expression

ค่า `filters` ที่ส่งซ้ำเชื่อมกันด้วย `and` เสมอ เมื่อ endpoint ต้องการ `or` ให้ client ส่ง `filter` หนึ่งค่าเป็น expression แทน ตามไวยากรณ์ส่วนหนึ่งของ OData `$filter` request หนึ่งตัวใช้ได้รูปแบบเดียว

```
?filter=(status eq 'Active' or status eq 'Suspended') and age ge 18
```

#### ไวยากรณ์

| ส่วน | ที่รับ |
| --- | --- |
| การเปรียบเทียบ | `eq`, `ne`, `gt`, `ge`, `lt`, `le` |
| ฟังก์ชันข้อความ | `contains(field,'text')`, `startswith(field,'text')`, `endswith(field,'text')` |
| ตรรกะ | `and`, `or` และวงเล็บ โดย `and` ผูกแน่นกว่า `or` |
| ค่าข้อความ | อยู่ใน single quote และใช้ `''` แทน quote ในข้อความ |
| ค่าที่ไม่ต้องมี quote | ตัวเลข, `true`, `false`, GUID, วันที่ (`2026-01-31`) และวันเวลา (`2026-01-31T08:00:00Z`) |
| ไม่รับ | `in`, `not`, `null`, การคำนวณ และฟังก์ชันอื่นทั้งหมด |

- keyword ไม่สนตัวพิมพ์เล็กใหญ่
- เครื่องหมาย `+` ใน offset ของวันเวลาต้องส่งเป็น `%2B`
- expression หนึ่งตัวยาวได้ไม่เกิน 1,000 ตัวอักษร มีการเปรียบเทียบได้ไม่เกิน 20 ตัว และซ้อนกลุ่มได้ไม่เกิน 3 ชั้น โดย `(a or b) and c` นับเป็นสองชั้น

#### การอนุญาต `or`

allow-list ของฟิลด์ใช้กับการเปรียบเทียบทุกตัวใน expression ด้วย operator และการตรวจค่าแบบเดียวกับ `filters` ระบบปฏิเสธ `or` ทุกตัวจนกว่า validator จะอนุญาต:

```csharp
public sealed class ListMembersValidator : ListQueryRequestValidator<ListMembersRequest>
{
    public ListMembersValidator()
    {
        AllowEnumFilterField<MemberStatus>("status", FilterOperator.Equal);
        AllowFilterField("assignee", value => Guid.TryParse(value, out _), FilterOperator.Equal);
        AllowFilterField("leader", value => Guid.TryParse(value, out _), FilterOperator.Equal);

        AllowOrWithin("status");
        AllowOrAcross("assignee", "leader");
    }
}
```

ด้วย validator นี้:

- `status eq 'Active' or status eq 'Suspended'` ผ่าน
- `assignee eq <id> or leader eq <id>` ผ่าน
- `status eq 'Active' or assignee eq <id>` ไม่ผ่าน และได้ข้อความ `Filter cannot join 'assignee', 'status' with 'or'.`

#### การอ่าน expression ใน query

`ToListQueryOptions()` ใส่ expression ไว้ใน `ListQueryOptions.Filter` เป็นต้นไม้ของ node `FilterTerm` และ `FilterGroup`

- ตราบที่ expression ใช้แค่ `and` ค่า `ListQueryOptions.Filters` ยังคืนรายการการเปรียบเทียบ query ที่เขียนไว้สำหรับ `filters` จึงรองรับได้โดยไม่ต้องแก้
- เมื่อ expression มี `or` ค่า `Filters` จะ throw `InvalidOperationException` และ query ต้องใช้ `Filter` แทน โดย `ApplyFilter` ใน `Athenex.Whimclean.Infrastructure.EntityFrameworkCore` ทำส่วนนี้ให้

อนุญาต `or` ใน validator เฉพาะ endpoint ที่ query อ่าน `Filter` เท่านั้น

#### การรับไวยากรณ์อื่น

ไวยากรณ์อยู่หลัง `IFilterParser` โดยมี `ODataFilterParser.Instance` เป็นค่าเริ่มต้น

ถ้าต้องการรับไวยากรณ์อื่น ให้ implement interface นี้แล้ว override `GetFilterParser()` ใน request class ส่วนกฎของ validator, `ListQueryOptions` และ query ไม่ต้องเปลี่ยน

นอก request:

- `ListQueryParser.Parse(searchTerm, sort, filters, filter, page, size, filterParser)` parse แบบเดียวกันและ throw `FormatException`
- `TryParseFilterExpression` รายงานข้อผิดพลาดโดยไม่ throw

## error response

ทุก response ที่ล้มเหลวใช้ body เดียวกัน:

```json
{
  "code": "Resource.NotFound",
  "description": "The requested resource was not found.",
  "errors": null
}
```

| เงื่อนไข | HTTP | code |
| --- | ---: | --- |
| `CurrentUserRequiredException` | 401 | `Authentication.CurrentUserRequired` |
| `PersistenceConcurrencyException` | 409 | `Persistence.ConcurrentUpdate` |
| การตรวจสอบ request ล้มเหลว | 400 | `Validation.Failed` |
| response จบด้วย 400 โดยไม่มี body (เช่น ค่าใน query ที่ bind ไม่ได้) | 400 | `Request.Invalid` |
| response จบด้วย 401 โดยไม่มี body | 401 | `Authentication.Unauthorized` |
| response จบด้วย 403 โดยไม่มี body | 403 | `Authorization.Forbidden` |
| response จบด้วย 404 โดยไม่มี body | 404 | `Resource.NotFound` |
| response จบด้วย 405 โดยไม่มี body (route มีอยู่แต่สำหรับ method อื่น) | 405 | `Request.MethodNotAllowed` |
| response จบด้วย 413 โดยไม่มี body (body เกินขนาดที่ server กำหนด) | 413 | `Request.TooLarge` |
| response จบด้วย 415 โดยไม่มี body (endpoint ไม่รับ content type นี้) | 415 | `Request.UnsupportedMediaType` |
| response จบด้วย 429 โดยไม่มี body (rate limiter ปฏิเสธ request) | 429 | `Request.RateLimited` |
| `BadHttpRequestException` เช่น JSON body ผิดรูปแบบเมื่อเปิด `RouteHandlerOptions.ThrowOnBadRequest` (ค่าเริ่มต้นใน Development) | status code ของ exception | รหัสของ status นั้นตามตารางนี้ หรือ `Request.Invalid` |
| exception อื่นใด | 500 | `Server.UnexpectedError` |

- ระบบบันทึกรายละเอียดของ exception ที่ไม่คาดคิดลง log และไม่ส่งกลับให้ client ไม่ว่ากรณีใด
- request ที่ client ยกเลิกเองจะไม่มี body และระบบ log ไว้ที่ระดับ debug

### การเพิ่มการ map exception

implement `IApiExceptionMapper` แล้วลงทะเบียน:

```csharp
using Athenex.Whimclean.Api.AspNetCore.Errors;
using Microsoft.AspNetCore.Http;

public sealed class OrderApiExceptionMapper : IApiExceptionMapper
{
    public bool TryMap(Exception exception, out ApiExceptionMapping mapping)
    {
        if (exception is OrderLockedException)
        {
            mapping = new ApiExceptionMapping(
                StatusCodes.Status409Conflict,
                new ApiErrorResponse("Order.Locked", "The order is currently locked."));
            return true;
        }

        mapping = default;
        return false;
    }
}

builder.Services.AddSingleton<IApiExceptionMapper, OrderApiExceptionMapper>();
```

- ระบบตรวจ mapper ตามลำดับการลงทะเบียน และใช้ตัวแรกที่ตรง
- `DefaultApiExceptionMapper` ที่มีมาในตัวลงทะเบียนด้วย `TryAddEnumerable` ดังนั้น mapper ที่เพิ่มเข้ามาจะไม่มีวันแทนที่มัน
- `Athenex.Whimclean.Api.AspNetCore.Multitenancy` เพิ่มการ map ของ tenant ผ่านจุดขยายเดียวกันนี้

## การ map result เป็น HTTP

`ToHttpResult` แปลง `Result` หรือ `Error` ของ domain เป็น `IResult` พร้อม body ร่วม:

```csharp
using Athenex.Whimclean.Api.AspNetCore.Errors;

api.MapGet("orders/{id:guid}", async (Guid id, IMediator mediator) =>
{
    var result = await mediator.Send(new GetOrderQuery(id));
    return result.ToHttpResult(order => Results.Ok(order));
});
```

status code เป็นไปตาม `ErrorType`:

| `ErrorType` | HTTP |
| --- | ---: |
| `Validation` | 400 |
| `Unauthorized` | 401 |
| `Forbidden` | 403 |
| `NotFound` | 404 |
| `Conflict` | 409 |
| `Failure` | 500 |

## ผู้ใช้ปัจจุบัน

Whimclean ไม่เก็บผู้ใช้หรือ credential ให้ยืนยันตัวตนกับ provider ใดก็ได้ที่เติม `HttpContext.User` (Keycloak, Microsoft Entra ID, Auth0, ASP.NET Core Identity)

จากนั้นเลือกวิธีแปลง principal ที่ยืนยันตัวตนแล้วให้เป็น `ICurrentUser<TUserId>` ที่ write boundary ของระบบ audit ใช้

### จาก claim

`AddClaimsCurrentUser<TUserId>` อ่าน id ของผู้ใช้จาก claim บน principal:

```csharp
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = "https://keycloak.example.com/realms/whimclean";
        options.Audience = "whimclean-api";
    });

builder.Services.AddClaimsCurrentUser<Guid>();
```

ชนิด claim เริ่มต้นคือ `ClaimTypes.NameIdentifier` ซึ่ง JWT bearer authentication map claim `sub` มาให้ เมื่อปิด inbound claim mapping (`options.MapInboundClaims = false`) ให้อ่าน claim ดิบแทน:

```csharp
builder.Services.AddClaimsCurrentUser<Guid>(options => options.ClaimType = "sub");
```

- `TUserId` ต้อง implement `IParsable<TUserId>`
- claim ที่ parse ได้ค่า default เช่น GUID ว่าง ถือว่าไม่มีผู้ใช้
- การลงทะเบียนใช้ `TryAddScoped` ดังนั้น `ICurrentUser<TUserId>` ที่แอปพลิเคชันจัดให้เอง (เช่น system user ของ background job) จะชนะ

### จากตารางผู้ใช้ภายใน

เมื่อแอปพลิเคชันเก็บแถวผู้ใช้ของตนเอง และ token มีเพียง subject ของ provider ให้ resolve id ภายในต่อ request:

```csharp
using Athenex.Whimclean.Api.AspNetCore;
using Athenex.Whimclean.Api.AspNetCore.Context;
using Microsoft.EntityFrameworkCore;

public sealed class LocalUserLookup(ApplicationDbContext dbContext) : ILocalUserLookup<Guid>
{
    public async ValueTask<Guid> FindByExternalSubjectAsync(string externalSubject, CancellationToken ct = default) =>
        await dbContext.Users
            .Where(user => user.ExternalSubject == externalSubject)
            .Select(user => user.Id)
            .SingleOrDefaultAsync(ct);
}

builder.Services.AddLocalUserResolution<Guid>(options => options.ClaimType = "sub");
builder.Services.AddScoped<ILocalUserLookup<Guid>, LocalUserLookup>();

app.UseApiErrorHandling();
app.UseAuthentication();
app.UseLocalUserResolution<Guid>();
```

- `AddLocalUserResolution` ลงทะเบียน `RequestCurrentUser<TUserId>` แบบ scoped เป็น `ICurrentUser<TUserId>` (ผ่าน `TryAddScoped`) และเป็น `ICurrentUserInitializer<TUserId>` ด้วยเหตุนี้ bootstrap ตอนเริ่มระบบจึงระบุได้ว่าใครเป็นผู้เขียน หลังจาก resolve ผู้ใช้ของตนเอง
- middleware อ่าน subject จาก claim ที่ `ClaimsCurrentUserOptions.ClaimType` ระบุ แล้วเรียก lookup
- identifier ที่เป็นค่า default (ว่าง) หมายถึงไม่มีผู้ใช้ภายใน ผู้ใช้ปัจจุบันจะยังไม่มีค่า และ write boundary จะปฏิเสธการเขียน
- วาง middleware หลังการยืนยันตัวตน และก่อนสิ่งใดก็ตามที่อ่านผู้ใช้ปัจจุบัน เช่น การ resolve tenant และ authorization

## งานปฏิบัติการ

```csharp
using Athenex.Whimclean.Api.AspNetCore.Operations;

builder.Services.AddHealthChecks()
    .AddDbContextCheck<ApplicationDbContext>(tags: [HealthCheckTags.Ready]);
builder.Services.AddRequestRateLimiting(builder.Configuration);
builder.Services.AddTrustedProxies(builder.Configuration);

app.UseForwardedHeaders();   // ตัวแรก ก่อนทุกอย่างที่อ่าน address ของ client
app.UseApiErrorHandling();
app.UseAuthentication();
app.UseRateLimiter();
app.MapHealthEndpoints();
```

### health endpoint

`MapHealthEndpoints` map endpoint แบบ anonymous สองตัวที่ได้รับยกเว้นจาก rate limit:

| path | พฤติกรรม |
| --- | --- |
| `/health/live` | ตอบทันทีที่ process ให้บริการ request ได้ ไม่รัน check ใด |
| `/health/ready` | รัน health check ที่ติด tag `HealthCheckTags.Ready` |

- path ทั้งสองเปลี่ยนได้ผ่านพารามิเตอร์ `livePath` และ `readyPath`
- `AddDbContextCheck` มาจาก `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore`

### rate limit

`AddRequestRateLimiting` เพิ่ม rate limit แบบ fixed window ระดับ global ต่อผู้เรียก:

- ผู้เรียกใช้ key จาก subject (`user:{subject}`) คือ claim `sub` หรือ `ClaimTypes.NameIdentifier` เมื่อ principal ไม่มี `sub` เพราะ JWT bearer authentication เปลี่ยนชื่อ `sub` เป็น claim นั้น เว้นแต่ปิด inbound claim mapping
- request ที่ไม่มี subject เช่น request แบบ anonymous ใช้ key จาก remote address (`ip:{address}`)
- เมื่อปฏิเสธ ระบบตอบ 429 พร้อม header `Retry-After` เป็นวินาที และ error body `Request.RateLimited`
- connection ที่ไม่มี remote address เช่น Unix socket หลัง proxy ในเครื่อง ได้ key `ip:` ผู้เรียกแบบ anonymous กลุ่มนี้จึงใช้ window ร่วมกัน ให้ลงทะเบียน `AddTrustedProxies` เพื่อให้ key เป็น address ของ client ที่ proxy ส่งต่อมา

| การตั้งค่า (section `RateLimiting`) | ค่าเริ่มต้น | ความหมาย |
| --- | ---: | --- |
| `PermitLimit` | 300 | จำนวน request ที่ผู้เรียกหนึ่งรายส่งได้ต่อ window |
| `WindowSeconds` | 60 | ความยาวของ window เป็นวินาที |

ตอนลงทะเบียน ระบบตรวจ options ด้วย `RequestRateLimitOptions.Validate()` ถ้า permit limit หรือ window ไม่เป็นค่าบวก จะ throw `InvalidOperationException` พร้อมข้อความที่ระบุชื่อ setting ทั้งสอง

มี overload ที่รับ instance ของ `RequestRateLimitOptions` แทน configuration

เมื่ออยู่หลัง reverse proxy remote address คือ address ของ proxy ผู้เรียกแบบ anonymous ทุกคนจึงใช้ window เดียวกัน ให้ลงทะเบียน proxy ตามหัวข้อถัดไป

### หลัง reverse proxy

`AddTrustedProxies` บอก forwarded-headers middleware ของ framework ว่าให้เชื่อ proxy ตัวไหน ให้เรียก `app.UseForwardedHeaders()` เป็น middleware ตัวแรก

- เมื่อ request มาจาก proxy ที่เชื่อถือ `X-Forwarded-For` จะกลายเป็น remote address ซึ่ง rate limiter ใช้ และ audit log บันทึก
- เมื่อ request มาจาก proxy ที่เชื่อถือ `X-Forwarded-Proto` จะกลายเป็น scheme ของ request
- ถ้ามาจากที่อื่น ระบบละเลย header ผู้เรียกที่เข้าถึงแอปโดยตรงจึงตั้ง address ของตัวเองไม่ได้

| การตั้งค่า (section `TrustedProxies`) | ค่าเริ่มต้น | ความหมาย |
| --- | --- | --- |
| `Addresses` | ไม่มี | IP address ของ proxy ที่เชื่อถือ |
| `Networks` | ไม่มี | network ที่ proxy ที่เชื่อถือเชื่อมต่อเข้ามา ในรูป CIDR |
| `ForwardLimit` | 1 | จำนวน proxy ระหว่าง client กับแอป |

```json
{
  "TrustedProxies": {
    "Networks": [ "172.18.0.0/16" ]
  }
}
```

สิ่งที่ต้องระบุ:

- ระบบเชื่อถือ proxy บน loopback interface เสมอ proxy ที่อยู่บน host เดียวกันจึงไม่ต้องตั้งค่า
- เมื่อ proxy รันใน container ให้ระบุ subnet ของ Docker network ที่ proxy ใช้ร่วมกับแอป (`docker network inspect <network>`)
- ระบุเฉพาะที่ proxy ใช้ เพราะทุก address ใน network ที่เชื่อถือตั้ง address ของ client ได้

ตอนลงทะเบียน ระบบตรวจ options ด้วย `TrustedProxyOptions.Validate()` ถ้า address หรือ network ใด parse ไม่ได้ หรือ forward limit ไม่เป็นค่าบวก จะ throw `InvalidOperationException` ที่ระบุชื่อ setting

มี overload ที่รับ instance ของ `TrustedProxyOptions` แทน configuration

## options ที่ผ่านการตรวจสอบ

`AddValidatedOptions` bind คลาส options กับ section ของ configuration และตรวจสอบตอน host เริ่มทำงาน deployment ที่ตั้งค่าผิดจึงล้มเหลวตอน boot พร้อมข้อความระบุชื่อ setting:

```csharp
using Athenex.Whimclean.Api.AspNetCore.Configuration;

builder.Services.AddValidatedOptions<EmailOptions>(
    builder.Configuration,
    "Email",
    options => string.IsNullOrWhiteSpace(options.Host) ? "Email:Host is required." : null);
```

delegate ตรวจสอบคืนข้อความความล้มเหลว หรือ `null` เมื่อ options ถูกต้อง

### ค่า placeholder

`ConfigurationPlaceholder.IsUnset` รู้จัก marker `<set-via-user-secrets>` (`ConfigurationPlaceholder.Value`) marker นี้ commit ไว้ใน `appsettings.json` สำหรับค่าที่ต้องมาจาก user secrets หรือ environment ค่าที่หายไปหรือว่างเปล่าก็ถือว่ายังไม่ได้ตั้งเช่นกัน

type เดียวกันนี้มีอยู่ใน `Athenex.Whimclean.Application.Configuration`:

- ใช้สำหรับโค้ดนอกชั้น API เช่น infrastructure ที่อ่าน connection string
- ตัวใน package นี้ส่งต่อไปยังตัวนั้น
- ในหนึ่งไฟล์ให้ import namespace เดียวจากสองตัวนี้ ไม่ใช่ทั้งสอง มิฉะนั้นชื่อจะกำกวม

---

Repository และคู่มือสถาปัตยกรรม: https://github.com/athene-x/Whimclean
