# Контракт Reelo (`reeloPlugin: 2`) — выжимка для Reelo Connect

Источники (скачаны 2026-12-05, лежат в `docs/spec/`):
- `PLUGINS-V2.md` — спецификация v2, `reelo-plugin-v2.schema.json` — JSON Schema манифеста;
- `SOURCES.md` — каталог/элементы/auth/progress (v1, целиком унаследован v2 в `capabilities.catalog`);
- `server.mjs` — эталонный сервер каталога;
- страница https://reelo.ru/developers/.

Всё ниже — из этих источников. Неподтверждённое помечено `TODO: verify spec`.

## 1. Манифест

```json
{
  "reeloPlugin": 2,
  "id": "reelo.connect",                // ^[a-z0-9][a-z0-9.-]{0,63}$, не служебные имена Object.prototype
  "name": "Reelo Connect",              // 1–80
  "description": "…",                   // ≤240
  "version": "0.1.0",                   // ≤40
  "author": "…",                        // ≤60
  "homepage": "https://…",
  "icon": "/icon.png",                  // PNG/WebP 128×128, прозрачный фон
  "kids": false,
  "runtime": "http",
  "ttl": 3600,                          // 300..86400, кэш рядов
  "auth": { "type": "device-code", "start": "/auth/start", "poll": "/auth/poll" },
  "settings": [ … ],                    // ≤12 полей text|secret|url|toggle|select
  "capabilities": {
    "catalog": {
      "primaryCandidate": true,         // = kind:"content-source" v1, нужен непустой sections
      "rows":     [ { "id", "title", "items", "home?": "movies|series|popular|topRated", "card?": "landscape" } ],  // ≤12
      "sections": [ { "id", "title", "url (с {page})", "type?": "movie|serial|other", "icon?", "filters?": "url|array" } ], // ≤12
      "search": "/search?q={query}&page={page}",
      "item": "/item/{id}",
      "freshStreams": true,
      "progress": "/progress",
      "resume": "/resume/{id}",
      "library": { "watching": "…{page}", "subscriptions": "…{page}" },
      "subscription": "/subscription",
      "saves": { "list": "…{id}", "set": "…", "like?": "…" }
    },
    "subtitles": { "list": "…" },        // по tmdb/imdb — для чужих карточек, нам не нужно
    "skips":     { "list": "…" }
  }
}
```

- `id` в `rows/sections`: `^[a-zA-Z0-9][a-zA-Z0-9_.-]{0,63}$`, `title` ≤120.
- `sections[].icon`: `movies|series|display|video|buffer|audio|cartoons`.
- Подстановки только: `{page}` (1..100), `{query}` (≤100), `{id}` и потоковые (`{type}`, `{tmdb}`, `{imdb}`, `{kp}`, `{season}`, `{episode}`, `{title}`, `{originalTitle}`, `{year}`, `{resolveId}`, `{duration}`). Секреты в URL не подставляются никогда.
- Относительные адреса — от URL манифеста. `auth`, `progress`, `resume`, `library`, `saves`, `subscription`, `filters`-URL — строго на origin манифеста.
- Ряд/раздел с невалидным `id`, без `title` или не-https адресом молча отбрасывается; если не осталось ничего — манифест отвергается.
- `kind`/`primary` — поля v1; в v2 их роль играет `catalog.primaryCandidate`. **TODO: verify spec** — принимает ли v2-клиент `kind` на верхнем уровне v2-манифеста.

## 2. Список (rows, section page, search, library)

```json
{ "items": [ Item, … ], "hasNext": false }
```
- ≤200 элементов на страницу; `hasNext` учитывается только если URL содержит `{page}`.
- `items: []` — честная пустота. Сетевую ошибку отдавать HTTP-статусом, не пустым списком.
- Элемент в списке может быть лёгким: без `streams/seasons`, но с `"detailsPending": true` — тогда клиент запросит `item`.
- Повторные элементы объединяются по `id`; `id` стабилен между страницами.

## 3. Фильтры раздела

`sections[].filters` — массив или URL → `{ "filters": [ … ] }` (≤256 КБ, не кэшируется).
- `key` ∈ `genre|country|year|minRating|minKinopoiskRating|minImdbRating|sort`, каждый ≤1 раза; ≤16 определений.
- `title` ≤60; `options` ≤300, `options[].id` ≤120, `options[].title` ≤100.
- `year` может нести `{ "min", "max" }` (1800..2200); диапазоны — только через `options` (`"2020-2026"`).
- Выбор уходит в query URL раздела: `?page=2&genre=comedy&year=2020-2026&sort=views-`.
- Сервер применяет фильтры **до пагинации**. Не объявлять то, что upstream не умеет.

## 4. Элемент (`item`)

Ответ — объект элемента или `{ "item": {…} }`; его `id` обязан совпадать с запрошенным.

| Поле | Правила |
|---|---|
| `id` | 1–64, `[A-Za-z0-9_.-]` — **двоеточие запрещено** (см. §9) |
| `type` | `movie` / `serial` / `other`; с `seasons` — всегда сериал |
| `title`, `originalTitle` | ≤120 |
| `description` | ≤2000 |
| `year` | int |
| `genres` | ≤8 × ≤40 |
| `countries` / `country` | строки |
| `director`/`directors` ≤5, `cast` ≤16 | строка или `{ id?, name, photo?, role? }` |
| `poster` | 2:3, https, без прозрачности, ≥300×450 |
| `backdrop` | 16:9, ≥1280×720 |
| `logo` | PNG с прозрачностью (каналы) |
| `tmdbId`, `imdbId` | `imdbId`: `tt1234567` или число |
| `kinopoiskRating`, `imdbRating`, `tmdbRating` | 0–10 |
| `age` | `16` или `"16+"` |
| `quality` | `"4K"`, `"2160p"` или число |
| `streams` | ≤16, см. ниже |
| `subtitles` | ≤12, `{ id?, label?, lang, url (https!) }`, `translated?` |
| `audios` | ≤16 встроенных дорожек: `{ id, label, lang, index (с 1), codec, channels }` |
| `seasons` | ≤60 сезонов, ≤400 серий на элемент |
| `detailsPending` | `true` — элемент без потоков допустим в списке |
| `duration`, `resumeAt`, `progress` (0..1), `updated` (unix) | позиция фильма; у сериала — у каждой серии + `watched` |
| `live`, `card`, `channel`, `views`, `subscribers` | для эфиров/роликов, нам не нужно |

### Поток (`streams[]`)
```json
{ "url": "https://…", "format": "hls|mp4|mkv|webm|avi|mpegts", "height": 144..4320,
  "label": "1080p", "codec": "h264", "codecs": "avc1.4d401f,mp4a.40.2",
  "audio": { "id": "dub", "label": "Дубляж", "lang": "ru" },
  "userAgent": "…", "requestHeaders": { "Authorization": "…" }, "requestHeaderOrigins": ["https://cdn…"],
  "mediaProfile": { "audioCodec", "audioChannels", "bitDepth", "fps", "videoLevel", "hdr", "hlsContainer" } }
```
- Играет поток с наибольшей `height` в пределах настройки качества.
- `requestHeaders`: ≤8, только `Cookie, User-Agent, Referer, Origin, Authorization, Accept, Accept-Language`; любое нарушение отбрасывает весь поток. Работают не везде (MSX/браузер — нет), держать рядом поток без заголовков.
- `http://` потоки допустимы (не на веб-клиентах), но https-поток ставить первым.

### Сериал
```json
{ "id": "…", "type": "serial", "seasons": [
  { "number": 1, "title": "…", "episodes": [
    { "number": 1, "title": "…", "description": "…", "duration": 2400, "thumbnail": "https://…",
      "streams": [ … ], "resumeAt": 612, "watched": false } ] } ] }
```
- `number` обязателен: сезон 0–999, серия 0–9999. Серия без потоков пропускается.

## 5. Вход по коду устройства

1. `POST start` тело `{ "device": { "model", "platform", "os" } }` (каждое ≤64, всё необязательно) →
   `{ "code": "ABCD-12", "url": "https://…/device", "interval": 5, "expiresIn": 600, "session": "…" }`.
   `code` ≤32, `session` ≤512 (не класть длинный JWT), `url` ≤300; `interval` 2..60 (иначе 5), `expiresIn` ≤1800.
2. `POST poll` `{ "session": "…" }` каждые `interval` с →
   `{ "status": "pending" }` | `{ "status": "authorized", "token": "…" }` | `denied` | `expired`.
3. Дальше `Authorization: Bearer <token>` ко всем запросам на origin манифеста. Токен ≤4096 символов.
   `401` = «ключ истёк, войти заново». Редиректы авторизованных запросов запрещены.
   Авторизованные ответы — `Cache-Control: no-store`.

## 6. Прогресс и личные данные

- `POST progress` `{ id, seconds, season?, episode?, state?: playing|stopped|ended, duration?, videoId? }`;
  `playing` раз в 30 с, `stopped` сразу (не чаще раза в 2 с). Ответ не важен.
- `GET resume/{id}` → `{ "seconds": 612, "duration": 1800 }`, таймаут 3.5 с; `seconds` < 5 = нет позиции.
- `library.watching` → «Продолжить просмотр», `library.subscriptions` → «Мои сериалы»; обычные списки. У подписок
  `subscribed: true` и `newEpisodes` (число).
- `POST subscription` `{ id, subscribed }` → `{ subscribed }` — **устанавливает**, а не переключает.
- `saves`: `GET list/{id}` → `{ lists: [{id,title,saved}], liked? }`; `POST set {id,list,saved}` → `{saved}`; `POST like {id,liked}` → `{liked}`.

## 7. `subtitles` / `skips` capability (для чужих карточек по tmdb/imdb)

- `GET subtitles.list` → `{ "subtitles": [ { id, label, lang, url, format: vtt|srt } ] }` ≤12.
- `GET skips.list` → `{ "skips": [ { kind: intro|recap|credits|sponsor, startMs, endMs } ] }` ≤16.
- **TODO: verify spec** — поля `skips` внутри собственного `item`/серии не описаны; для своих карточек skips, видимо, недоступны.

## 8. Лимиты, таймауты, сервер

| Что | Лимит |
|---|---|
| манифест | ≤256 КБ |
| любой список / ответ capability | ≤2 МБ |
| справочник фильтров | ≤256 КБ |
| таймаут по умолчанию (manifest, rows, sections, item, filters, auth, progress, library, saves) | 8 с, 1 повтор GET по таймауту → GET идемпотентны |
| `search` | 20 с, без повтора |
| `resume` | 3.5 с |
| `searchSuggestions` | 5 с, ответ ≤16 КБ |
| rows, sections | ≤12 |
| страница | ≤200 |
| streams / subtitles / audios | ≤16 / ≤12 / ≤16 |
| сезоны / серии | ≤60 / ≤400 |
| фильтры | ≤16 определений × ≤300 опций |
| параллельность клиента | ≤6 запросов ко всем плагинам |

- Всё (манифест, списки, картинки) — `https`. LAN `http://` — opt-in пользователя.
- CORS: `Access-Control-Allow-Origin: *` на всех ответах; для POST — `Access-Control-Allow-Headers: Authorization, Content-Type`; `OPTIONS` → `204`.
- Клиент кэширует неавторизованные ответы (item до 15 мин, страницы до 10 мин); основной источник перезапрашивает `item` перед каждым просмотром — короткоживущие ссылки допустимы.

## 9. Следствия для Reelo Connect

- **ID**: схема `{providerKey}:{localId}` из мастер-промпта **несовместима** — `:` в `id` запрещён. Используем `{providerKey}.{localId}` или `{providerKey}-{localId}` (например `kpub.12345`, `kpub.12345.s1e3` не нужно — серия адресуется номерами в `progress`).
- Ключ провайдера Kinopub — не `kp`: в Reelo `{kp}` = КиноПоиск. Берём `kpub`.
- Отдельного `streams`-эндпоинта для своих карточек нет: потоки живут внутри `item` (или серии).
- Skips для собственных элементов спекой не описаны — `TODO: verify spec`.

## 10. Сверка с живой страницей https://reelo.ru/developers/ (2026-12-04)

Страница прочитана целиком. Расхождения и уточнения к §1–9:

1. **Основной формат на странице — v1 (`reeloSource: 1`)**: `rows`, `catalog` (= разделы), `search`, `item`, `kind`
   лежат на верхнем уровне манифеста. v2 (`reeloPlugin: 2`) описан ссылкой на `PLUGINS-V2.md` + JSON Schema (наши копии
   в `docs/spec/` совпадают). Валидатор на странице принимает оба формата.
   → KTV отдаёт v2 на `/manifest.json` и **запасной v1** на `/manifest.v1.json` с теми же адресами.
2. **Основной источник**: страница говорит про `kind: "content-source"` (+ непустой `catalog`), `primary: true` — устаревшая
   совместимость; без `kind` плагин — дополнение. В v2 роль играет `capabilities.catalog.primaryCandidate`.
   `TODO: verify spec` — принимает ли v2-клиент `kind` на верхнем уровне; в v2-манифест его не кладём.
3. **Проверка перед установкой**: клиент запрашивает первый ряд, первую страницу первого раздела и (если `detailsPending`)
   первую карточку. Ошибка любого запроса блокирует установку; `401` до входа — только предупреждение.
   → ряды и разделы KTV обязаны работать **без входа** (Filmix отдаёт гостевой каталог).
4. **Повтор GET**: только после истёкших 8 с (не после ошибки). `search`, `resume`, все `POST` не повторяются.
5. **Кэш клиента**: ответы с ключом не кэшируются вообще; без ключа — ряды по `ttl`, манифест час, раздел до 10 мин,
   `item` до 15 мин, поиск и фильтры не кэшируются; копия живёт ×24 при недоступности. Адрес, ответивший 4xx/5xx
   (кроме 502/503/504) или не-JSON, не запрашивается 10 минут → ошибки upstream отдаём как **502/503/504**.
6. **Персональные GET-ответы не должны попадать в общий серверный кэш** (чек-лист «Перед публикацией»).
7. `catalogRef`: на странице `{ "catalogRef": "tmdb:movie:…" }`, в `PLUGINS-V2.md` — `{ "ref": "tmdb:movie:…" }`.
   `TODO: verify spec`. KTV это поле не использует.
8. Раздел без `{page}` — одностраничный; поиск без `{page}` — только первая страница.
9. `id` элемента внутри приложения становится `src:<источник>:<id>` — поэтому двоеточие в нашем `id` запрещено.
10. `name` — короткое, без версии и даты. Не отдавать вымышленные постеры.
11. Ключ на другие хосты (CDN, картинки) клиент не отправляет никогда; `X-Reelo-Settings`/`X-Reelo-Secrets` — только
    на origin манифеста, в CORS их надо перечислить в `Access-Control-Allow-Headers`.
