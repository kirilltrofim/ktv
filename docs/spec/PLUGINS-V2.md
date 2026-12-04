# Система плагинов Reelo: спецификация формата (`reeloPlugin: 2`)

`reeloPlugin: 2` — модульный кроссплатформенный протокол расширений для **Android TV / Phone Native (Compose)**, **LG webOS Native (Rust)** и **Web (Samsung Tizen, MSX, legacy webOS)**.

В отличие от `reeloSource: 1`, где плагин мог быть только отдельной вкладкой (`extension`) или полной заменой основного источника (`content-source`), плагин версии 2 объявляет **набор независимых возможностей (`capabilities`)**:

- **`streams`** — онлайн-балансер, встраиваемый прямо в шторку **«Источник»** любой карточки каталога Reelo по `tmdbId` / `imdbId` / `kpId`;
- **`torrents`** — парсер торрент-раздач, работающий с экраном выбора раздач и **TorrServer** Reelo;
- **`catalog`** — полки на главной, разделы каталога, фильтры и поиск (как с собственными карточками, так и с каноническими ссылками `ref` на каталог Reelo);
- **`subtitles`** — провайдер внешних субтитров в меню плеера;
- **`skips`** — провайдер таймкодов пропуска (`intro`, `recap`, `credits`, `sponsor`);
- **`settings`** — декларативный экран настроек плагина (API-ключи, зеркала, переключатели, выбор из списка), который все клиенты рисуют нативно по единой дизайн-системе ТВ.

Код из плагина в `runtime: "http"` никогда не исполняется; интерфейс, фокус и безопасность принадлежат Reelo. Архитектура клиента изолирует сетевой обмен за слоем `PluginTransport` (`HttpTransport`, `StremioAdapter`, задел под будущий sandboxed `QuickJsTransport` без DOM).

Старые манифесты `reeloSource: 1` ([SOURCES.md](SOURCES.md)) продолжают работать без изменений через встроенный адаптер совместимости `v1 → v2`.

---

## 1. Манифест

```json
{
  "reeloPlugin": 2,
  "id": "community.example",
  "name": "Мой балансер",
  "description": "Онлайн-потоки в 4K HDR и поиск торрентов",
  "version": "1.0.0",
  "author": "example-dev",
  "homepage": "https://example.org",
  "icon": "/icon.png",
  "kids": false,
  "runtime": "http",
  "ttl": 3600,
  "auth": {
    "type": "device-code",
    "start": "/auth/start",
    "poll": "/auth/poll"
  },
  "settings": [
    { "key": "apiKey", "type": "secret", "title": "API-ключ", "required": true, "hint": "Из личного кабинета" },
    { "key": "mirror", "type": "url", "title": "Зеркало", "default": "https://cdn.example.org" },
    { "key": "hideCamrip", "type": "toggle", "title": "Скрывать экранки", "default": true },
    {
      "key": "voicePref",
      "type": "select",
      "title": "Приоритет озвучки",
      "default": "dub",
      "options": [
        { "id": "dub", "title": "Дубляж" },
        { "id": "orig", "title": "Оригинал" }
      ]
    }
  ],
  "capabilities": {
    "streams": {
      "types": ["movie", "serial"],
      "available": "/streams/available?type={type}&tmdb={tmdb}&imdb={imdb}&kp={kp}",
      "list": "/streams?type={type}&tmdb={tmdb}&imdb={imdb}&kp={kp}&season={season}&episode={episode}&title={title}&originalTitle={originalTitle}&year={year}",
      "resolve": "/streams/resolve/{resolveId}",
      "freshStreams": true,
      "lazy": true
    },
    "torrents": {
      "types": ["movie", "serial"],
      "search": "/torrents?type={type}&tmdb={tmdb}&imdb={imdb}&kp={kp}&title={title}&originalTitle={originalTitle}&year={year}&season={season}&episode={episode}"
    },
    "catalog": {
      "rows": [
        { "id": "top4k", "title": "Новинки 4K", "items": "/rows/top4k.json" }
      ],
      "sections": [
        { "id": "movies", "title": "Фильмы", "url": "/catalog/movies?page={page}", "type": "movie", "icon": "movies", "filters": "/catalog/movies/filters.json" }
      ],
      "search": "/search?q={query}&page={page}",
      "item": "/item/{id}.json",
      "primaryCandidate": false
    },
    "subtitles": {
      "list": "/subtitles?type={type}&tmdb={tmdb}&imdb={imdb}&season={season}&episode={episode}"
    },
    "skips": {
      "list": "/skips?type={type}&tmdb={tmdb}&imdb={imdb}&season={season}&episode={episode}&duration={duration}"
    }
  }
}
```

### Поля верхнего уровня

| Поле | Обязательно | Правила и лимиты |
|---|---|---|
| `reeloPlugin` | да | Целое `2`. Незнакомая версия отвергается. |
| `id` | да | `^[a-z0-9][a-z0-9.-]{0,63}$`, нижний регистр. Служебные имена `Object.prototype` (`constructor`, `prototype`, `__proto__` и др.) запрещены. |
| `name` | да | Короткое название для зрителя, 1–80 символов (одна строка, управляющие символы удаляются). |
| `description` | нет | Описание для настроек и каталога, до 240 символов. |
| `version` | нет | Строка до 40 символов. |
| `author` | нет | Строка до 60 символов. |
| `homepage` | нет | Публичный `https://` URL. |
| `icon` | нет | URL иконки (или относительный путь от манифеста). PNG/WebP с прозрачным фоном, рекомендуется 128×128. |
| `kids` | нет | `true` — разрешён в детском профиле (фиксируется взрослым при установке; обновление манифеста не может поднять `false → true`). По умолчанию `false`. |
| `runtime` | нет | `"http"` (по умолчанию). Зарезервировано для будущего клиентского рантайма (`"quickjs-1"`). Незнакомое значение отвергается. |
| `ttl` | нет | Секунды кэширования рядов, `300..86400`, по умолчанию `3600` (приводится к ближайшей границе). |
| `auth` | нет | `{ "type": "device-code", "start": "...", "poll": "..." }` — оба адреса строго на origin манифеста. |
| `settings` | нет | До 12 декларативных полей настроек (см. § 6). |
| `capabilities` | да | Объект с хотя бы одной валидной возможностью: `streams`, `torrents`, `catalog`, `subtitles`, `skips`. |

### Подстановки в URL-шаблонах

Относительные адреса разрешаются относительно URL манифеста. Разрешены только шаблоны:

- `{type}` — `"movie"` или `"serial"` (или `"other"`);
- `{tmdb}` — числовой ID TMDB (пустая строка, если неизвестен);
- `{imdb}` — `tt1234567` (пустая строка, если неизвестен);
- `{kp}` — числовой ID КиноПоиска (пустая строка, если неизвестен);
- `{season}`, `{episode}` — целые номера для сериалов (пустая строка для фильмов);
- `{title}`, `{originalTitle}`, `{year}` — название, оригинальное название и 4-значный год;
- `{page}` — номер страницы от 1 до 100;
- `{query}` — поисковый запрос (до 100 символов);
- `{id}` — идентификатор элемента;
- `{resolveId}` — непрозрачный идентификатор потока из ответа `streams.list` (1–256 символов `[A-Za-z0-9_.:/-]`);
- `{duration}` — длительность видео в секундах (целое).

Значения всегда URL-кодируются. Секреты и пользовательские настройки **никогда** не подставляются в URL.

---

## 2. Capability `streams` (Онлайн-балансер)

Подключает плагин в шторку **«Источник»** любой карточки каталога Reelo (фильмы и сериалы).

### Объявление в манифесте

| Поле | Обязательно | Описание |
|---|---|---|
| `types` | нет | Массив из `"movie"`, `"serial"`. По умолчанию `["movie", "serial"]`. |
| `list` | да | URL с шаблонами поиска по карточке (должен содержать хотя бы один из `{tmdb}`, `{imdb}`, `{kp}`, `{title}`). |
| `available` | нет | Опциональный лёгкий эндпоинт на origin манифеста: `GET → { "available": true \| false \| null, "retryAfter": 10 }`. Кэшируется до 30 минут. |
| `resolve` | нет | URL на origin манифеста с `{resolveId}` для двухшаговой выдачи свежих/подписанных CDN-ссылок только при нажатии «Смотреть». |
| `freshStreams` | нет | `true` — перед каждым стартом и при «Обновить ссылку» вызывать `resolve` (или `list`) заново. По умолчанию `true`, если задан `resolve`. |
| `lazy` | нет | `true` (по умолчанию) — запрашивать `list` только когда зритель выбрал вкладку этого балансера в шторке. |

Клиент может добавлять на origin манифеста query-подсказку возможностей устройства `caps=hls,hevc,av1,hdr,dv` (только подтверждённые декодеры).

### Ответ `streams.list`

```json
{
  "voices": [
    {
      "id": "dub-1",
      "label": "Дубляж",
      "lang": "ru",
      "screenCopy": false,
      "qualities": [
        {
          "height": 2160,
          "label": "4K HDR",
          "format": "hls",
          "hdr": "hdr10",
          "codecs": "hvc1.2.4.L150,mp4a.40.2",
          "audioCodec": "eac3",
          "audioChannels": 6,
          "resolveId": "tok-2160-hdr",
          "mediaProfile": {
            "audioCodec": "eac3",
            "audioChannels": 6,
            "bitDepth": 10,
            "fps": 23.976,
            "hdr": "hdr10",
            "hlsContainer": "fmp4"
          }
        },
        {
          "height": 1080,
          "label": "1080p",
          "format": "mp4",
          "url": "https://cdn.example.org/movie-1080.mp4",
          "requestHeaders": { "Referer": "https://example.org/" },
          "requestHeaderOrigins": ["https://cdn.example.org"]
        }
      ]
    }
  ],
  "subtitles": [
    { "id": "ru", "label": "Русские", "lang": "ru", "url": "https://cdn.example.org/ru.vtt" }
  ],
  "audios": [
    { "id": "1", "label": "Дубляж", "lang": "ru", "index": 1, "codec": "eac3", "channels": 6 }
  ],
  "skips": [
    { "kind": "intro", "startMs": 10000, "endMs": 85000 }
  ]
}
```

- До **64** озвучек (`voices`), до **16** качеств (`qualities`) на озвучку.
- У каждого варианта качества обязан быть либо прямой `url`, либо `resolveId` (если в манифесте объявлен `streams.resolve`).
- `format`: `hls`, `mp4`, `mkv`, `webm`, `avi`, `mpegts` (`dash` допускается при явной поддержке плеером).
- `hdr`: `sdr`, `hdr10`, `hdr10plus`, `hlg`, `dolby-vision`.
- `screenCopy: true` — пометка экранки (`CAMRip`/`TS`), уважает настройку зрителя «Скрывать экранки».
- `requestHeaders`: белый список (`Cookie`, `User-Agent`, `Referer`, `Origin`, `Authorization`, `Accept`, `Accept-Language`), до 8 заголовков, значение до 8192 символов без переносов строк; нарушение отбрасывает весь поток. По открытому `http://` за пределами LAN потоки с `requestHeaders` отбрасываются.

### Ответ `streams.resolve`

```json
{
  "url": "https://cdn.example.org/signed/2160.m3u8?exp=1796389999",
  "format": "hls",
  "requestHeaders": { "Referer": "https://example.org/" },
  "requestHeaderOrigins": ["https://cdn.example.org"],
  "subtitles": [],
  "audios": [],
  "skips": []
}
```

---

## 3. Capability `torrents` (Торрент-парсеры)

Добавляет сторонний источник раздач (Jackett, Prowlarr, JacRed, приватный трекер) в экран выбора раздач и **TorrServer**.

### Объявление в манифесте

| Поле | Обязательно | Описание |
|---|---|---|
| `types` | нет | `["movie", "serial"]` по умолчанию. |
| `search` | да | URL с хотя бы одним из `{tmdb}`, `{imdb}`, `{kp}`, `{title}`, `{query}`. Таймаут запроса — 20 секунд. |

### Ответ `torrents.search`

Совместим 1:1 с внутренней моделью `TorrentCandidate` Reelo:

```json
{
  "items": [
    {
      "id": "b7f8c1e2d3a4567890abcdef1234567890abcdef",
      "title": "Interstellar 2014 2160p UHD Blu-Ray Remux HDR Dub",
      "magnet": "magnet:?xt=urn:btih:b7f8c1e2d3a4567890abcdef1234567890abcdef",
      "link": "https://tracker.example/download/42.torrent",
      "tracker": "RuTracker",
      "size": 68719476736,
      "seeders": 142,
      "peers": 160,
      "leechers": 18,
      "quality": "4K",
      "publishedAt": "2026-03-10T12:00:00Z",
      "ids": { "imdb": "tt0816692", "tmdb": 157336 },
      "topic": "rutracker:6499123",
      "metadata": {
        "voices": ["Дубляж", "Оригинал"],
        "seasons": [],
        "video": { "width": 3840, "height": 2160, "codec": "hevc", "bitrate": 45000000 },
        "audio": [{ "label": "Дубляж", "language": "ru", "codec": "ac3", "channels": 6, "layout": "5.1" }],
        "subtitles": [{ "label": "Русские", "language": "ru", "codec": "subrip" }]
      }
    }
  ]
}
```

- До **200** раздач на ответ.
- Обязательны `title` (до 300 символов) и валидный `magnet` (`magnet:?`, до 12 000 символов) или `link` (`https://` либо LAN `http://` при включённом LAN-плагине).
- Если `id` не указан, вычисляется из `btih` магнета (нижний регистр, 40 hex или 32 base32) или `link`.
- Клиент дедуплицирует раздачи между встроенным поиском и всеми торрент-плагинами по `infoHash` (предпочитая запись с большим числом `seeders` и богатыми `metadata`).

---

## 4. Capability `catalog` (Полки, разделы, поиск и `catalogRef`)

Сохраняет все возможности `rows`, `catalog` (в v2: `sections`), `search`, `item`, `filters`, `progress`, `resume`, `saves`, `library`, `subscription` из `reeloSource: 1`, плюс:

- **`catalogRef` — каноническая ссылка на карточку каталога Reelo:**
  Элемент списка `items[]` может не нести собственные потоки и постеры, а указать ссылку на каноническую сущность Reelo:
  ```json
  { "ref": "tmdb:movie:157336" }
  ```
  Поддерживаемые форматы `ref`: `tmdb:movie:<id>`, `tmdb:tv:<id>`, `kp:<id>`, `imdb:tt<id>`. Дополнительно можно передать `badge` (короткая метка до 24 символов, например `"4K HDR"` или `"Выбор автора"`). При открытии такой карточки открывается нативная страница каталога Reelo с любыми подключёнными балансерами и торрентами.
- **`primaryCandidate: true`** — аналог `kind: "content-source"` из v1 (требует непустой `sections`).

---

## 5. Capabilities `subtitles` и `skips`

### `subtitles`
`GET subtitles.list` →
```json
{
  "subtitles": [
    { "id": "os-1", "label": "Русские (OpenSubtitles)", "lang": "ru", "url": "https://subs.example/1.vtt", "format": "vtt" }
  ]
}
```
До 12 дорожек (`format`: `"vtt"` или `"srt"`, по умолчанию `"vtt"`). URL — `https://` (или LAN `http://` для LAN-плагина).

### `skips`
`GET skips.list` →
```json
{
  "skips": [
    { "kind": "intro", "startMs": 12000, "endMs": 89000 },
    { "kind": "recap", "startMs": 0, "endMs": 11500 },
    { "kind": "credits", "startMs": 2640000, "endMs": 2730000 }
  ]
}
```
До 16 интервалов; `kind` ∈ `intro | recap | credits | sponsor`; `0 <= startMs < endMs <= 86400000`.

---

## 6. Декларативные настройки (`settings`)

До **12** полей. Все клиенты рендерят их нативно в «Настройки → Плагины → <Плагин> → Настройки».

| Поле | Тип | Описание |
|---|---|---|
| `key` | `^[a-zA-Z][a-zA-Z0-9_-]{0,31}$` | Уникальный ключ поля |
| `type` | `"text" \| "secret" \| "url" \| "toggle" \| "select"` | Вид контрола и правила хранения |
| `title` | строка до 60 символов | Подпись в настройках |
| `hint` | строка до 160 символов | Подсказка / плейсхолдер |
| `required` | boolean | Плагин помечается «Требует настройки», пока поле пусто |
| `default` | string \| boolean | Значение по умолчанию |
| `options` | `[{ "id", "title" }]` | Обязательно для `type: "select"`, до 64 вариантов |

### Передача настроек и безопасность
- Передаются **исключительно на origin манифеста** и **только в HTTP-заголовках** (никогда в URL):
  - `X-Reelo-Settings`: base64url(JSON) всех несекретных полей (`text`, `url`, `toggle`, `select`);
  - `X-Reelo-Secrets`: base64url(JSON) всех полей `type: "secret"` (только если заполнено хотя бы одно).
- Для CORS сервер обязан перечислить `X-Reelo-Settings, X-Reelo-Secrets` в `Access-Control-Allow-Headers` (вместе с `Authorization, Content-Type`).
- Поля `secret` хранятся в приватном хранилище устройства (как OAuth-токены), обнуляются при удалении плагина, **не уходят в облачную синхронизацию семьи** и **никогда не пишутся в логи и телеметрию**.

---

## 7. Политика локальной сети (LAN HTTP)

По умолчанию плагин обязан работать по `https://`.  
Для подключения домашнего сервера (**Lampac**, **Jackett**, **Prowlarr**, **Jellyfin**, **NAS**) клиент допускает `http://` **только при явном подтверждении пользователя** и **только для адресов локальной сети**:

- IPv4 RFC1918: `10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16`;
- Loopback: `127.0.0.1`, `localhost`;
- mDNS: `*.local`.

Ограничения LAN-режима:
1. В UI отображается бейдж **«Локальная сеть»**.
2. В облачную синхронизацию семьи LAN-адреса и секреты не переносятся (или помечаются как локальные для устройства).
3. На сервере `reelo.ru` (`control/plugins.py`) проверка публичного каталога и коротких кодов **по-прежнему жёстко запрещает** приватные IP и `http://` (SSRF-защита `SafeResolver`).

---

## 8. Нативный режим совместимости со Stremio Addon

При добавлении URL манифеста клиент автоматически определяет Stremio Addon, если в JSON отсутствует `reeloPlugin` / `reeloSource`, но присутствуют `id`, `name`, `version`, `resources` и `types`:

| Ресурс Stremio | Маппинг в `reeloPlugin: 2` |
|---|---|
| `stream` с `url` (`http(s)://`) | `capabilities.streams` (`GET /stream/{stremioType}/{imdbId}[:{season}:{episode}].json`), учёт `behaviorHints.proxyHeaders.request` → `requestHeaders` |
| `stream` с `infoHash` | `capabilities.torrents` (`magnet:?xt=urn:btih:{infoHash}`, `sources` → трекеры, `behaviorHints.videoSize` → `size`) |
| `subtitles` | `capabilities.subtitles` (`GET /subtitles/{stremioType}/{imdbId}[:{season}:{episode}].json`) |
| `catalog` (элементы с `tt...`) | `capabilities.catalog` (каждая карточка → `catalogRef: "imdb:tt..."`) |

Stremio-аддон получает флаг `adapter: "stremio"` в сохранённой записи плагина и работает поверх тех же экранов, кэшей, таймаутов и ограничений детского профиля.

---

## 9. Каталог `reeloCatalog: 2` и задел под сторонние репозитории

Формат `https://reelo.ru/sources/index.json`:

```json
{
  "reeloCatalog": 2,
  "repoId": "reelo.official",
  "name": "Каталог Reelo",
  "updatedAt": 1796380000,
  "sources": [],
  "plugins": [
    {
      "id": "community.example",
      "name": "Мой балансер",
      "description": "Онлайн-потоки и торренты",
      "url": "https://example.org/manifest.json",
      "icon": "https://example.org/icon.png",
      "code": "demo",
      "capabilities": ["streams", "torrents", "settings"],
      "platforms": ["android", "lg", "web"],
      "kids": false,
      "requiresAuth": false,
      "requiresSettings": true
    }
  ]
}
```

- Поле `sources` сохраняется для обратной совместимости со старыми версиями приложений (до v2).
- Каждый установленный плагин хранит `repoId` (`"reelo.official"`, `"direct"`, либо ID стороннего репозитория) и `trustLevel` (`"official"`, `"community"`, `"direct"`).
- Подключение сторонних URL-репозиториев изначально выключено флагом `pluginThirdPartyRepos` (по умолчанию `false`) и может быть включено без миграции данных.

---

## 10. Ограничения, таймауты и кэширование

| Параметр | Лимит |
|---|---|
| Размер манифеста | 256 КБ |
| Размер ответа `streams` / `torrents` / `catalog` / `subtitles` / `skips` | 2 МБ |
| Таймаут стандартного запроса (`manifest`, `streams`, `resolve`, `catalog`, `subtitles`, `skips`) | 8 секунд (1 повтор при таймауте для идемпотентных `GET`) |
| Таймаут поиска (`catalog.search`, `torrents.search`) | 20 секунд (без повтора) |
| Кэш `streams.list` в памяти сессии | 5 минут (при отсутствии `auth` / `secret` или с привязкой к профилю) |
| Кэш `streams.available` | 30 минут |
| Память отказов | 30 секунд (сеть / 502 / 503 / 504), 10 минут (прочие 4xx/5xx или не-JSON), `401` не кэшируется |
| Параллельность | не более 6 одновременных запросов ко всем плагинам |

---

## 11. Матрица поддержки платформ

| Возможность | Android Native (TV/Phone) | LG Native (Rust) | Web (Tizen / MSX / webOS) |
|---|---|---|---|
| `reeloSource: 1` (ряды, каталоги, сериалы, фильтры, озвучки, субтитры) | Да | Да (после Этапа 2) | Да |
| `streams` (балансер в шторке «Источник») | Да | Да | Да |
| `torrents` (парсер → TorrServer) | Да | Да | Да (при подключённом TorrServer) |
| `settings` (декларативные настройки) | Да | Да | Да |
| `LAN HTTP` (opt-in) | Да | Да | Да (http-хост / служба ТВ; https-страницы браузера ограничены mixed-content) |
| `StremioAdapter` | Да | Да | Да |
| `requestHeaders` в плеере | Да (Media3/OkHttp) | Да (встроенный клиент/прокси) | Samsung/LG через службу ТВ |
| `subtitles` и `skips` | Да | Да | Да |
| `catalogRef` | Да | Да | Да |
