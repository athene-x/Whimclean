# Athenex.Whimclean.Infrastructure.Email.Smtp

[ภาษาไทย](https://github.com/athene-x/Whimclean/blob/main/src/Athenex.Whimclean.Infrastructure.Email.Smtp/README-TH.md)

Sends email over SMTP. It implements `IEmailSender` from `Athenex.Whimclean.Application` on top of `System.Net.Mail`.

## Install

```shell
dotnet add package Athenex.Whimclean.Infrastructure.Email.Smtp
```

## Register

Supply the options from configuration or in code.

### From configuration

Pass the configuration. The options bind from the `Email` section, or from the section you name:

```csharp
using Athenex.Whimclean.Infrastructure.Email.Smtp;

services.AddSmtpEmailSender(configuration);              // "Email" section
services.AddSmtpEmailSender(configuration, "Mail");      // another section
```

The options are validated when the host starts, in a web application and in a worker alike. A missing setting stops the application from starting.

### In code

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

With the delegate, the options are validated when first used, not at startup.

## Options

`SmtpEmailOptions` holds these settings:

| Setting | Default | Meaning |
| --- | --- | --- |
| `Host` | none, required | SMTP server host name. |
| `Port` | 587 | SMTP server port. Must be a valid TCP port. Port 465 (implicit TLS) does not work, see below. |
| `From` | none, required | Address a message is sent from when it names no sender. |
| `FromName` | none | Display name shown with `From`. |
| `User` | none | User name for authentication. Leave unset to send no credentials. |
| `Password` | none | Password for authentication. |
| `EnableSsl` | `true` | Negotiates STARTTLS with the server. |
| `TimeoutSeconds` | 30 | Send timeout. Must be positive. |

`Validate()` fails with a message that names the setting when:

- `Host` or `From` is missing, or `From` is not a valid email address;
- `Port` is not a valid TCP port;
- `TimeoutSeconds` is not positive.

## Behavior

**Message content**

- A message with both bodies is sent as plain text with an HTML alternate view. A message with one body is sent as is.
- `From` on the message overrides the configured sender.
- `ReplyTo`, CC, BCC and attachments map directly. Attachments keep their declared content type, and their file name is set in both `Content-Type` and `Content-Disposition`.

**Connection**

- `EnableSsl` negotiates STARTTLS and is on by default.
- `System.Net.Mail` does not support implicit TLS. A server reached on port 465 waits for a TLS handshake the client never starts, so the send fails at the timeout. Use the server's submission port, usually 587, with STARTTLS.
- Credentials are sent only when `User` is set.
- Each send creates a new `SmtpClient` with the configured timeout.

**Registration**

- The sender is registered with `TryAddScoped`, so an `IEmailSender` the application supplies wins.

Repository and full architecture guide: https://github.com/athene-x/Whimclean
