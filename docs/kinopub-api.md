# Kinopub API v1.3 — выжимка для адаптера `kpub`

Источник: https://kinoapi.com (исходники страниц скачаны в `docs/spec/kinopub/*.rst`, 2026-12-05).
База: `https://api.service-kp.com`. Документация местами устарела — помечаю `TODO: verify live`.

## Аутентификация (OAuth2 device flow)

Нужны `client_id` + `client_secret` зарегистрированного приложения.

| Шаг | Запрос | Ответ |
|---|---|---|
| код | `POST /oauth2/device?grant_type=device_code&client_id&client_secret` | `{ code, user_code, verification_uri: "https://kino.pub/device", expires_in, interval }` |
| опрос | `POST /oauth2/device?grant_type=device_token&client_id&client_secret&code` | `400 {"error":"authorization_pending"}` или `{ access_token, token_type: bearer, expires_in: 3600, refresh_token }` |
| обновление | `POST /oauth2/token?grant_type=refresh_token&client_id&client_secret&refresh_token` | новые `access_token` **и новый `refresh_token`** (ротация) |

- `access_token` живёт ~1 час → обновление нужно постоянно.
- Устройство можно назвать: `POST /v1/device/notify` (title/hardware/software) — `TODO: verify live` параметры.
- Отвязка: `POST /v1/device/unlink`.

## Каталог

- `GET /v1/types` — типы: `movie, serial, 3D, concert, documovie, docuserial, tvshow`.
- `GET /v1/genres?type=` — `[{id,title,type}]`; `GET /v1/countries` — `[{id,title}]`.
- `GET /v1/items?type&genre&country&year=Y1-Y2&sort=updated-&page&perpage&quality` — список +
  `pagination {total,current,perpage}`. `sort`: `id, year, title, created, updated, rating, views, watchers` (`-` = DESC).
  `TODO: verify live` — имена `page`/`perpage` в `/items` не указаны явно (у shortcut'ов — есть).
- Shortcut'ы: `GET /v1/items/fresh|hot|popular?type&page&perpage` (по умолчанию 25).
- Поиск: `GET /v1/items/search?q&type&field&perpage` (по title/director/cast). `TODO: verify live` пагинация.
- Похожие: `GET /v1/items/similar?id`.
- Подборки: `/v1/collections`, `/v1/collections/view` — фаза 2.

Поля элемента списка: `id, title ("Рус / Orig"), type, subtype, year, cast, director (строки через запятую),
genres[], countries[], plot, imdb (число), imdb_rating, kinopoisk (число), kinopoisk_rating, rating, views,
quality, finished, in_watchlist/subscribed, posters {small,medium,big}, trailer, duration {average,total}`.

## Карточка и ссылки

- `GET /v1/items/{id}?nolinks=1` — карточка + `videos[]` (фильмы) либо `seasons[].episodes[]` (сериалы).
  Серия/видео: `id (media id), number, title, thumbnail, duration, watched, watching {status,time}, audios[], subtitles[]`.
  Без `nolinks` в ответе есть `files[]` — но параметр планируют убрать: ссылки брать отдельно.
- `GET /v1/items/media-links?mid={media_id}` → `files[] { w, h, quality, quality_id, file, urls { http, hls, hls2, hls4 } }`
  и `subtitles[] { lang?, shift, embed, file, url }`.
- `GET /v1/items/media-video-link?file=&type=http|hls|hls2|hls4` → `{ url }`.
- Аудио: `audios[] { id, index, codec, channels, lang, type {title, short_title}, author {title} }` — ложится 1:1 на Reelo `audios`.
- Ссылки содержат токен в пути (`https://host/token/file.mp4`) — заголовки не нужны, но ссылки короткоживущие → `TODO: verify live` срок.

## Просмотры

- `GET /v1/watching?id[&season][&video]` — позиции и статусы по сериям.
- `GET /v1/watching/movies` — недосмотренные фильмы → `library.watching`.
- `GET /v1/watching/serials?subscribed=1` — сериалы с новыми сериями (`total, watched, new`) → `library.subscriptions`.
- `GET /v1/watching/marktime?id&video&time[&season]` — позиция (GET!).
- `GET /v1/watching/togglewatchlist?id` — **переключает** «Буду смотреть» (для `subscription` нужно сначала прочитать `in_watchlist`).
- `GET /v1/watching/toggle?id&season[&video]` — просмотрено/нет.

## Прочее

- Закладки: `/v1/bookmarks*` (папки) → кандидат на Reelo `saves` (фаза 2).
- История: `/v1/history` — фаза 2.
- Маркеров интро/титров в API нет → `skips` для Kinopub не реализуем.
- Субтитры внешние (`url` .srt) — Reelo принимает `srt`? В `item.subtitles` формат не указан явно — `TODO: verify spec`
  (в capability `subtitles` есть `format: vtt|srt`).

## Реализация в KTV (модуль `kpub`)

- Код: `src/Ktv.Modules.Kinopub`, тесты на WireMock: `tests/Ktv.Tests/KinopubTests.cs`, фикстуры — синтетические
  по этой доке (`tests/fixtures/kinopub/synthetic`), живые снимем после получения `client_id`/`client_secret`.
- Вход: device flow → сессия в SQLite (`ISessionStore`, значения AES-GCM, ключ строки = SHA-256 от id сессии);
  в токене Reelo только id сессии. На 401 — одно обновление refresh (ротация, по одному на сессию) и повтор;
  отклонённый refresh удаляет сессию → Reelo получает 401 и просит войти заново.
- Без входа ряды и разделы пустые (проверка Reelo перед установкой проходит с предупреждением).
- Потоки: `files[]` карточки (без `nolinks`), предпочтение HLS4 (все аудиодорожки в одном потоке); фильм без файлов
  → `media-links?mid=`. Серии без файлов пока пропускаются — `TODO: verify live`, когда `nolinks` станет по умолчанию.
- Не сделано: жанры/страны как фильтры, `progress`/`library`/`saves`, внешние субтитры.
