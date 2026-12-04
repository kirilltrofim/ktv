# KTV

HTTP-плагин для [Reelo](https://reelo.ru/developers/) (Android TV / webOS / Tizen / телефон) по контракту `reeloPlugin: 2`.
Reelo рисует весь интерфейс сам, KTV только отдаёт JSON. Плагин собран из **модулей**: первый — Filmix,
дальше Kinopub, Jellyfin и модули, не связанные с кино. Ядро о конкретных сервисах не знает.

- Демо (статический каталог на GitHub Pages): https://kirilltrofim.github.io/ktv/ → адрес манифеста для Reelo там же.
- Мастер-промпт проекта: [CLAUDE.md](CLAUDE.md). Контракт Reelo: [docs/reelo-contract.md](docs/reelo-contract.md). Filmix: [docs/filmix-api.md](docs/filmix-api.md).

## Карта проекта

```
src/
  Ktv.Api/                  эндпоинты Reelo (тонкие), CORS, ProblemDetails, rate limit, иконка
  Ktv.Core/                 DTO Reelo, маппинг с обрезкой по лимитам, валидатор, ID-схема,
                            AES-GCM токены с ротацией ключей, маскирование секретов, агрегатор модулей,
                            ISessionStore (SQLite) для сервисов с ротацией токенов
  Ktv.Modules.Abstractions/ IKtvModule + нейтральные модели (без DTO Reelo)
  Ktv.Modules.Filmix/       модуль fmx: зеркала API, отпечаток устройства, вход по коду, каталог, поиск, post → item
  Ktv.Modules.Kinopub/      модуль kpub: OAuth2 device flow, сессии в SQLite с ротацией refresh, каталог, поиск, item
  Ktv.Modules.Demo/         модуль demo: вымышленный каталог с тестовым HLS (как эталонный server.mjs)
tools/
  FilmixProbe/              зонд: вход по коду и съём реальных ответов Filmix в tests/fixtures/filmix
  Ktv.StaticSite/           экспорт статической демо-версии (для GitHub Pages) с проверкой контракта
tests/Ktv.Tests/            xUnit v3 + WireMock.Net: лимиты, маскирование, токены, маппинг, API end-to-end
deploy/                     docker-compose + Caddy (HTTPS)
site/                       лендинг GitHub Pages
docs/                       контракт Reelo, API Filmix/Kinopub, первоисточники в docs/spec
```

## Адреса плагина

Все адреса в манифесте относительные (или абсолютные от `KTV_PUBLIC_URL`).

| Адрес | Что |
|---|---|
| `GET /manifest.json` | манифест `reeloPlugin: 2` |
| `GET /manifest.v1.json` | запасной манифест `reeloSource: 1` с теми же адресами |
| `GET /rows/{rowId}.json` | ряд главной (`fmx.new-movies`, …) |
| `GET /catalog/{sectionId}/{page}.json` | страница раздела, фильтр `?sort=date\|year\|rating` |
| `GET /catalog/{sectionId}/filters.json` | справочник фильтров |
| `GET /search.json?q=&page=` | поиск (параллельно по модулям, частичные результаты) |
| `GET /item/{id}.json` | карточка: фильм с потоками или сериал с сезонами (`id` = `fmx.12345`) |
| `POST /auth/start`, `POST /auth/poll` | вход по коду устройства (Filmix: код вводится на `<зеркало>/consoles`) |
| `GET /health` | проверка живости |

Каталог работает **без входа** (гость Filmix, до 480p): Reelo проверяет первый ряд, раздел и карточку ещё до входа.
После входа качество — по тарифу (без Pro 720, Pro 1080, Pro+ 2160).

## Быстрый старт

Нужен .NET SDK 11.

```sh
KTV_MODULES=demo,fmx dotnet run --project src/Ktv.Api      # http://localhost:5000/manifest.json
dotnet test --solution Ktv.slnx
```

### Проверка на телевизоре дома (без хостинга)

Reelo разрешает `http://` в локальной сети по явному согласию:

```sh
ASPNETCORE_URLS=http://0.0.0.0:8080 KTV_MODULES=fmx,demo dotnet run --project src/Ktv.Api
```

В Reelo: **Настройки → Плагины → По ссылке** → `http://<IP компьютера>:8080/manifest.json` → включить «Разрешить локальную сеть».

## Настройки (переменные окружения)

| Переменная | По умолчанию | Смысл |
|---|---|---|
| `KTV_MODULES` | `fmx` | модули через запятую: `fmx`, `kpub`, `demo` |
| `KTV_PUBLIC_URL` | — | внешний адрес; задан — адреса в манифесте абсолютные |
| `KTV_KEYS` | эфемерный | ключи токенов `kid:base64(32 байта)`, через `;` для ротации |
| `KTV_ACTIVE_KEY` | первый | каким ключом шифровать новые токены |
| `KTV_PRIMARY` | `true` | `true` — основной источник (в Reelo: Профиль → Сменить источник); `false` — дополнение со своим пунктом меню |
| `KTV_TTL` | `3600` | кэш рядов в Reelo, 300..86400 |
| `KTV_RATE_LIMIT_PER_MINUTE` | `300` | запросов в минуту с одного IP |
| `KTV_FILMIX_HOSTS` | `https://filmixapp.cyou/api/v2/,http://…` | зеркала API |
| `KTV_FILMIX_SITE` | `https://filmix.my` | где вводить код (`/consoles`) |
| `KTV_FILMIX_APK` | `2.2.10.0` | версия APK в отпечатке |
| `KTV_FILMIX_QUALITIES_PER_VOICE` | `2` | качеств на озвучку (лимит 16 потоков) |
| `KTV_KINOPUB_CLIENT_ID` / `KTV_KINOPUB_CLIENT_SECRET` | — | ключи приложения Kinopub (support@kino.pub), нужны для входа |
| `KTV_KINOPUB_SESSIONS` | `data/ktv-sessions.db` | SQLite с сессиями Kinopub (access/refresh зашифрованы `KTV_KEYS`) |
| `KTV_KINOPUB_API` | `https://api.service-kp.com/` | база API |
| `KTV_KINOPUB_PER_PAGE` | `25` | элементов на страницу |

Без `KTV_KEYS` ключ генерируется при старте и токены умирают при перезапуске — в проде задайте ключ:
`openssl rand -base64 32`.

## Безопасность

- Пароли не принимаем. Токен Reelo — AES-256-GCM `{kid}.{…}` с учётными данными модулей; `session` входа шифруется
  с другим назначением (подменить одно другим нельзя).
- `user_dev_token` Filmix ходит в query string → стандартный лог HttpClient отключён, URL логируются только через
  маскирующий обработчик; тест проверяет, что токены не попадают в логи.
- Авторизованные ответы — `Cache-Control: no-store`; персональные ответы не кладутся в общий кэш; редиректов нет.

## Деплой

```sh
cd deploy && cp .env.example .env   # домен, KTV_KEYS
docker compose up -d --build        # ktv + Caddy с автоматическим HTTPS
```

Образ также публикуется CI в `ghcr.io/kirilltrofim/ktv:latest` (после мержа в `main`).

**Свой VPS рядом с другими сервисами:** автодеплой из GitHub Actions по SSH, KTV на `127.0.0.1:8091` за существующим
Caddy или nginx. Инструкция: [docs/deploy-vps.md](docs/deploy-vps.md).

**Где хостить бесплатно** (API на ASP.NET, GitHub Pages его не запустит — там только статическое демо):

| Вариант | Плюсы | Минусы |
|---|---|---|
| Свой компьютер в домашней сети (LAN, см. выше) | 0 ₽, 5 минут | только дома, компьютер должен быть включён |
| Свой компьютер + Cloudflare Tunnel (`cloudflared tunnel --url http://localhost:8080`) | 0 ₽, сразу HTTPS, без регистрации | адрес quick-tunnel меняется при перезапуске |
| Oracle Cloud Always Free (VM) + docker compose | бесплатно навсегда, полноценный сервер | регистрация с картой, принимают не все карты |
| Render / Koyeb free | деплой из GitHub | засыпают; холодный старт дольше 8 с таймаута Reelo |

Рекомендация: для проверки — LAN или Cloudflare Tunnel со своего компьютера; для постоянной работы — Oracle Always Free
или самый дешёвый VPS с `deploy/docker-compose.yml`. Сервер должен видеть API Filmix (`filmixapp.cyou`).

## Зонд Filmix и фикстуры

API Filmix неофициальный, форматы восстановлены по открытым клиентам — в коде это `// TODO: verify live`.
Снять реальные ответы (нужен аккаунт Filmix, код вводится на сайте):

```sh
dotnet run --project tools/FilmixProbe          # --guest без входа, --query, --movie ID, --serial ID
```

Ответы с замаскированными токенами сохранятся в `tests/fixtures/filmix/*.json`, тесты `RealFixtureTests` сразу проверят
по ним маппинг. Сессия зонда — в `.probe-session.json` (в `.gitignore`).

## Ветки

GitFlow: `main` (релизы, Pages), `develop` (интеграция), `feature/*` (задачи). Подробно в [CONTRIBUTING.md](CONTRIBUTING.md).

## Статус фазы 1 (Filmix)

- [x] Манифест v2 (проходит JSON Schema Reelo и правила валидатора), запасной v1
- [x] Разделы, ряды, поиск, карточки фильма и сериала, сортировка
- [x] Вход по коду, токены, маскирование, лимиты — покрыто тестами
- [ ] Реальные фикстуры зондом и закрытие `TODO: verify live`
- [x] Проверка валидатором https://reelo.ru/developers/#validator (демо на Pages)
- [ ] Воспроизведение на ТВ

## Статус фазы 2 (Kinopub)

- [x] Модуль `kpub` на WireMock: вход по коду, сессии с ротацией refresh, ряды, разделы, поиск, фильм и сериал
- [ ] `client_id`/`client_secret` от support@kino.pub, живые фикстуры, закрытие `TODO: verify live`
- [ ] Прогресс просмотра и списки (`progress`, `library`), фильтры по жанрам
