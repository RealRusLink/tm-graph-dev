# tm-graph

ASP.NET Core приложение на .NET 10: auth-слой и операции над пользователем. Домен графа (`Record`/`Connection`) пока только в модели.

## Где ты сейчас

- Текущая ветка: `user-operations`
- HEAD: `ee0559e changes in progress`
- Рабочее дерево чистое, некоммиченных изменений нет.
- Локальная ветка впереди `origin/user-operations` на 1 коммит.
- Главная локальная ветка: `main` на `1aa6a4d`, впереди `origin/main` на 10 коммитов.

Важно: `user-operations` не содержит изменений из `main`. Она отделена от `origin/main` (`59f38c8 Me endpoint`) и не включает удаление stores, фиксы и новые тесты. При merge в `main` будут конфликты.

## Стек

- ASP.NET Core MVC controllers
- EF Core + SQLite
- BCrypt для паролей
- MailKit для SMTP
- MessagePack + SHA-256 для хеширования токенов
- xUnit для тестов

Домен заложен, но еще не реализован:

- `User`
- `Session`
- `Record` - узел графа
- `Connection` - ребро графа

Контроллеров для `Record`/`Connection` пока нет. Сейчас проект фактически про auth и user operations.

## Архитектура

### Запуск и конфигурация

`Program.cs`:

- биндит options из конфигурации;
- регистрирует сервисы;
- настраивает EF Core SQLite через `DbOptions`;
- включает ProblemDetails + `GlobalExceptionHandler`;
- регистрирует кастомную аутентификацию `CookieSession`;
- регистрирует `UserBinderProvider` первым;
- при старте применяет миграции, кроме design-time.

Конфиги:

- `DbOptions` -> `Db:ConnectionString`
- `EmailOptions` -> `Email`
- `EmailVerificationCodeOptions` -> `EmailVerificationCode`
- `SessionLifetimeOptions` -> `Session:ShortLifetime` / `LongLifetime`
- `SessionAuthenticationOptions` -> имя схемы и ключ user в `HttpContext.Items`

Есть `appsettings.example.json`. Реальные `appsettings*` не читать, там секреты.

### Данные

`AppDbContext`:

- `Users` с unique index на `Email` и `Username`
- `Sessions` с unique index на `TokenHash`, FK на `User`, `ExpiresAt`
- `Records` с self-FK `ParentId`
- `Connections` с FK на `Record`, unique index `(FromId, ToId)`

`User`:

- `Id` (GUID string)
- `Username`
- `Email`
- `Hash` (BCrypt)

`Session`:

- `Id`
- `UserAgent`
- `TokenHash`
- `UserId`
- `CreatedAt`
- `ExpiresAt`

### Auth flow

`POST /api/auth/register`:

- username trim
- email trim + lower
- проверка уникальности email/username по БД и pending-кэшу
- BCrypt-хеш пароля
- `EmailVerificationService.InitiateVerification`
- cookie `X-Register-Verification-Token`, path `/api/auth/confirm`
- ответ `202 Accepted`

`POST /api/auth/confirm`:

- тело: `code`, `remember_me`
- `PeekVerification` без сжигания кода
- сохранение пользователя
- `CompleteVerification`
- sign-in
- ответ `200` + `PublicUserDto`

`POST /api/auth/login`:

- identifier: email или username
- email lower-case
- unknown user и wrong password дают одинаковый `400 Wrong identifier or password`
- для выравнивания времени используется dummy BCrypt hash
- sign-in, `200` + `PublicUserDto`

`POST /api/auth/logout`:

- revoke текущей сессии
- удаление cookie
- `204 No Content`

Кастомная session auth:

- cookie `X-Session-Token`
- в БД хранится только hash токена
- проверяется срок жизни и User-Agent
- просроченная сессия удаляется, cookie стирается
- пользователь кладется в `HttpContext.Items`
- sign-in сначала revoke старую сессию, затем создает новую
- `remember_me` выбирает short/long lifetime

`UserBinder` достает `User` из `HttpContext.Items` и позволяет принимать `User user` в action-параметрах.

`GlobalExceptionHandler` превращает `AppException` в ProblemDetails с нужным статусом.

### Email verification

`EmailVerificationService`:

- pending state живет в `IMemoryCache`;
- ключ: hash(session), hash(code), reason;
- отдельные set-ы pending email и pending username;
- TTL из `EmailVerificationCodeOptions`;
- semaphore для сериализации;
- код одноразовый;
- при ошибке отправки письма pending state откатывается;
- restart приложения теряет pending-коды, это осознанное решение.

`EmailService` отправляет через MailKit SMTP.

### Кеши

- `TypedCacheService<TKey,TValue>` - обертка над `IMemoryCache`
- `TypedSetService<T>` - set-семантика поверх typed cache
- регистрация по типам сделана намеренно

### Тесты

В `main`:

- unit-тесты в `tm-graph-tests/unit`
- integration-тесты в `tm-graph-tests/integration`
- SQLite in-memory для unit-тестов
- реальный SQLite-файл + миграции + `WebApplicationFactory` для integration
- `FakeEmailService` подменяет `IEmailService`, код вытаскивается из письма
- 166 тестов, все проходят

В текущей `user-operations`:

- старый набор тестов на фейках stores
- он не включает новые SQLite/integration тесты из `main`

## Ветки

| Ветка | HEAD | Состояние | За что отвечает |
|---|---|---|---|
| `main` | `1aa6a4d` | впереди `origin/main` на 10 | Локальный транк. Здесь удалены stores, есть фиксы auth, новые SQLite/integration тесты, 166 тестов green |
| `remove-stores` | `faa2125` | впереди origin на 1; уже в истории `main` | Рефакторинг: `IUserStore`/`ISessionStore` заменены прямым использованием `AppDbContext` |
| `user-operations` | `ee0559e` | текущая, впереди origin на 1 | WIP по операциям пользователя: `me`, смена username, verification, заготовка смены пароля |
| `origin/main` | `59f38c8` | старый remote-транк | `Me endpoint`, до удаления stores и фиксов |
| `origin/remove-stores` | `15e5322` | remote checkpoint | Промежуточное состояние удаления stores |
| `origin/user-operations` | `f43a7a9` | remote checkpoint | Разделение uniqueness-проверок до WIP user endpoints |

### История `main`

Ключевые коммиты:

- `23bb9ea user auth` - базовая авторизация
- `0e48155 session ttl, session hash index`
- `afc35b5 session lifetime support`
- `cfc5d82 dummy hash for login time equality`
- `d332cdf config support, peek verification`
- `6bacb37 changed contracts, safer registration`
- `29b4752` - login при активной сессии удаляет старую сессию
- `0ff2310 User binder`
- `59f38c8 Me endpoint`
- `d9a1df7`...`faa2125` - удаление stores
- `e276923 fixed GetSession, now includes user`
- `e81b276 fixed lowercase email`
- `faa2125 updated tests`
- `ac0b469 tests` - integration-тесты
- `1aa6a4d changed efc logging level`

### История `user-operations`

- `f43a7a9 updated for separate checking` - `UniquenessVerifierService` разделен на `EmailUnique` и `UserNameUnique`
- `ee0559e changes in progress`:
  - `UserController` стал `[Authorize]` на уровне класса
  - добавлен `GET /api/user/me`
  - добавлен `POST /api/user/username`
  - добавлен `POST /api/user/verification`
  - вынесены regex в `Types/RegularExpressions.cs`
  - закомментирован `POST /api/user/password`

## Что уже работает в `user-operations`

`UserController`:

- `GET /api/user/me` -> `PublicUserDto`
- `POST /api/user/username`:
  - принимает `User user` через binder
  - принимает username в body
  - проверяет уникальность
  - сохраняет и возвращает `PublicUserDto`
- `POST /api/user/verification`:
  - создает verification для `AccountEditing`
  - ставит cookie `X-Verification-Token`
- смена пароля только закомментирована

## Риски и TODO

1. `user-operations` не содержит `main`. Перед продолжением лучше либо перенести `main` в текущую ветку, либо пересобрать `user-operations` поверх `main`.
2. В `user-operations` `ChangeUsername` использует `EmailVerificationReason.Registration`. Для смены username логичнее `AccountEditing`.
3. В `UserController.ChangeUsername` нет null-check после `FirstOrDefaultAsync`, хотя binder гарантирует пользователя.
4. `VerificationPath` объявлен, но не используется. Cookie verification не ограничена путем.
5. `POST /api/user/password` не реализован.
6. `app.http` устарел: там `/api/User/register` и code в query. Актуальный контракт - `Sessions.http`.
7. Реальные `appsettings*` нельзя читать и нельзя коммитить секреты.
8. Ветки локально не запушены: `main`, `remove-stores`, `user-operations` впереди своих origin.
9. `Record`/`Connection` - только модель, API для графа еще нет.
10. `HashService.Verify` сравнивает MessagePack-сериализованные строки, а не сами строки. Работает, но выглядит подозрительно.
11. `IMemoryCache` регистрируется transient, а typed-кеши singleton. Сейчас работает, но lifetime стоит осознанно проверить.

## Как запускать

```powershell
dotnet build tm-graph.sln
dotnet test tm-graph-tests/tm-graph-tests.csproj
dotnet run --project tm-graph-src
```

Миграции применяются автоматически на старте. HTTP-сценарии лежат в `tm-graph-src/Http/Sessions.http`.

## Короткий вывод

Ты построил полный auth-слой: регистрация через email-код, подтверждение, login, logout, сессии с TTL и remember_me, кастомную cookie-аутентификацию, биндинг пользователя и единый формат ошибок. Затем сделал отдельную ветку удаления stores и перевел main на прямой `AppDbContext`. Параллельно в `user-operations` начал операции над пользователем: `me`, смена username и verification для редактирования аккаунта. Сейчас самое важное - свести `user-operations` с `main`, иначе конфликты и расхождение архитектуры будут расти.
