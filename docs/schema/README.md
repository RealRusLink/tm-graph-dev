# Схема даних

## ER-діаграма

```mermaid
erDiagram
    Users ||--o{ Sessions : "має"
    Users ||--o{ Records : "володіє"
    Users ||--o{ VerificationAttempts : "має"
    Records ||--o{ Records : "батько"
    Records ||--o{ Connections : "From"
    Records ||--o{ Connections : "To"

    Users {
        string Id PK "Guid рядком, генерується на клієнті"
        string Username UK "унікальний"
        string Email UK "унікальний, nullable"
        string Hash "хеш пароля"
    }

    Sessions {
        string Id PK "Guid рядком"
        string UserId FK "-> Users.Id, cascade delete"
        string UserAgent
        string TokenHash UK "унікальний хеш токена"
        datetime CreatedAt
        datetime ExpiresAt
    }

    Records {
        string Id PK "Guid рядком"
        string UserId FK "-> Users.Id, cascade delete"
        string ParentId FK "-> Records.Id, self-ref, cascade delete"
        string Name
        string Description "nullable"
    }

    Connections {
        string Id PK "Guid рядком"
        string FromId FK "-> Records.Id, cascade delete"
        string ToId FK "-> Records.Id, cascade delete"
    }

    VerificationAttempts {
        string Id PK "Guid рядком"
        string UserId FK "-> Users.Id, cascade delete"
        string PendingEmail "унікальний серед Pending (частковий індекс)"
        string CodeHash "індексується"
        string TokenHash "індексується"
        int Reason "EmailVerificationReason: 0 Registration, 1 EmailChange, 2 PasswordReset"
        datetime CreatedAt
        datetime ExpiresAt
        int Status "VerificationStatus: 0 Pending, 1 Failed, 2 Succeeded"
    }
```

## Таблиці

| Таблиця | DbSet | Призначення |
| --- | --- | --- |
| `Users` | `Users` | Облікові записи |
| `Sessions` | `Sessions` | Сесії авторизації (Bearer/cookie токен зберігається як хеш) |
| `Records` | `Records` | Вузли графа, утворюють дерево через `ParentId` |
| `Connections` | `Connections` | Спрямовані ребра графа між `Records` |
| `VerificationAttempts` | `VerificationAttempts` | Спроби верифікації email (реєстрація, зміна email, скидання пароля) |

## Зв'язки та правила видалення

- `Records.UserId -> Users.Id` - cascade. Один користувач володіє множиною вузлів (інтерфейс `IOwnable`).
- `Records.ParentId -> Records.Id` - self-reference, cascade. Видалення вузла видаляє піддерево.
- `Connections.FromId / ToId -> Records.Id` - cascade, навігації `From` / `To`, зворотної колекції немає (`WithMany()`).
  Власного `UserId` у `Connection` немає: доступ визначається власниками пов'язаних вузлів.
- `Sessions.UserId -> Users.Id` - cascade.
- `VerificationAttempts.UserId -> Users.Id` - cascade.

## Індекси та обмеження

- `Users`: унікальні `Username`, `Email`.
- `Sessions`: унікальний `TokenHash`, індекс за `UserId`.
- `Records`: індекси за `ParentId`, `UserId`.
- `Connections`: унікальний складений `(FromId, ToId)` - не можна дублювати те саме спрямоване ребро; індекси за `FromId` і `ToId`.
- `VerificationAttempts`:
  - індекс за `CodeHash`;
  - індекс за `TokenHash`;
  - унікальний індекс за `PendingEmail` з фільтром `"Status" = 0` (Pending) - одночасно лише одна активна спроба на email;
  - індекс за `UserId`.

## Особливості

- Усі первинні ключі - `string` (Guid у вигляді рядка), значення за замовчуванням `Guid.NewGuid().ToString()` задається в сутності до збереження.
- Enum-поля `VerificationAttempt.Reason` і `.Status` зберігаються як `int`.
- `VerificationStatus`: `Pending = 0`, `Failed = 1`, `Succeeded = 2` (на `0` спирається частковий унікальний індекс).
- `EmailVerificationReason`: `Registration = 0`, `EmailChange = 1`, `PasswordReset = 2`.
