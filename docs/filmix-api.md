# Filmix mobile API v2 — выжимка для адаптера `fmx`

**Официальной документации нет.** Это API Android-приложения Filmix, восстановленное по открытым клиентам
(прочитаны 2026-12-05):

- `n0madic/go-filmix` — Go-библиотека: auth, client, discover, livehash, models;
- `yumata/lampa-source` — `plugins/online_prestige/online_prestige.js`, `plugins/online/filmix.js`;
- `lampac-nextgen/lampac` — `Modules/Catalog/sites/filmixapp.yaml` (каталог).

Всё ниже нужно проверить на живом аккаунте: `TODO: verify live` относится ко всему файлу, отдельно помечены места,
где клиенты расходятся.

## Хост и «отпечаток устройства»

- База: `http(s)://filmixapp.cyou/api/v2/`. Хост периодически меняется → список кандидатов в конфиге +
  discovery: `GET check_update?<fingerprint>` и в ответе есть `"version"` (так делает go-filmix).
- Каждый запрос несёт query-параметры, без них API отвечает `400`:

  | Параметр | Пример | Смысл |
  |---|---|---|
  | `user_dev_id` | 16 hex, случайный | id устройства; **токен привязан к нему** |
  | `user_dev_name` | `Xiaomi` | модель |
  | `user_dev_vendor` | `Xiaomi` | производитель |
  | `user_dev_os` | `11` | версия Android |
  | `user_dev_apk` | `2.0.1` (Lampa) / `2.0.9` (go-filmix) / `2.2.10.0` (Lampac) | версия APK |
  | `user_dev_token` | … | токен пользователя (после входа) |
  | `app_lang` | `ru_RU` | только у Lampac |

- Токен идёт **в query string** → маскировать `user_dev_token` в логах URL обязательно (go-filmix делает `RedactedURL`).
- Ошибки в теле: `{"error":{"user_message"|"message": "...", "code": N}}`, иногда при HTTP 200.

## Вход (device-код)

1. `GET token_request?<fingerprint без токена>` → код для пользователя и временный токен.
   Расхождение клиентов: go-filmix читает `{ user_code, user_dev_token }`, Lampa — `{ status: "ok", code, user_code }`
   (`code` = токен). `TODO: verify live`.
2. Пользователь вводит `user_code` на `https://<зеркало>/consoles` → «Активировать новое устройство».
   Лимит устройств на аккаунт — на странице видно «0/2» (вероятно, зависит от тарифа). `TODO: verify live`.
3. Ожидание активации, способы расходятся:
   - go-filmix опрашивает `token_request` с тем же `user_dev_id` и ждёт, что токен сменится;
   - Lampa сохраняет токен из шага 1 и проверяет `user_profile` (активирован, если вернулся `user_data.login`).
   TTL кода API не сообщает; go-filmix считает 15 минут.
4. Токен долгоживущий, refresh нет. Отвязка — на сайте (удалить устройство) → API начнёт отвечать ошибкой.

## Профиль и тариф

`GET user_profile` → `user_data { login, is_pro, is_pro_plus, pro_date }`; поля бывают bool, `"0"/"1"` или числом.
Потолок качества: гость 480, без Pro 720, Pro 1080, Pro+ 2160.

## Каталог (по Lampac)

- `GET catalog?page=N&filter=<cat>&orderby=<sort>&orderdir=desc` → массив карточек.
  - `filter`: `s0` фильмы, `s7` сериалы, `s14` мультфильмы, `s93` мультсериалы.
  - `orderby`: `year` (новинки), `date` (последние поступления), `rating` (популярные).
  - Жанры, страны, годы как фильтры — неизвестно. `TODO: verify live`.
- `GET search?story=<q>&page=N` → массив `{ id, title, original_title, year, section, alt_name, poster? }`;
  `section == 7` → сериал. Год надёжнее брать из конца `alt_name` (`...-2024`).
- Карточка списка: `id, title, original_title, year, poster, quality, last_episode?`.

## Карточка `post/{id}`

- Метаданные: `id, title, original_title, year, section, poster, short_story, kp_rating, imdb_rating, countries,
  categories (жанры)`. Актёры, режиссёр, imdb/kp id — `TODO: verify live`.
- `player_links`:
  - фильм: `movie: [ { translation, link } ]` — одна запись на озвучку;
  - сериал: `playlist: { "<сезон>": { "<озвучка>": [ {link, qualities?} ] | { "<серия>": {...} } } }`
    (серии бывают массивом или объектом; у фильма `playlist: []`).
- Ссылка — шаблон MP4 с качествами: `..._[1080,720,480].mp4` (старый вид) или `..._%s.mp4` + `qualities: [...]`
  (сериалы сейчас). Конкретная ссылка получается подстановкой `_1080.mp4`.
- В ссылках есть сегмент `/s/{livehash}/`, хэш CDN периодически меняется. go-filmix берёт свежий из
  `post/171042` и кэширует на 2 часа, подменяя сегмент в старых ссылках.
- Субтитры, HLS, встроенные аудиодорожки — не встречались. `TODO: verify live`.

## Неизвестно (фаза 2 / разведка на живом аккаунте)

- запись прогресса, история, «Продолжить просмотр», избранное, подписки на сериалы — в открытых клиентах не используются;
- trailer, similar, коллекции.

## Маппинг на Reelo

| Reelo | Filmix |
|---|---|
| `auth/start` | `token_request` с новым `user_dev_id` → `code` = `user_code`, `url` = `<зеркало>/consoles`, `expiresIn` = 900 |
| `auth/poll` | проверка активации (см. выше) → `token` = AES-GCM{ devId, devToken, apiBase } (stateless подходит: ротации нет) |
| sections | Фильмы `s0`, Сериалы `s7`, Мультфильмы `s14`, Мультсериалы `s93`; фильтр `sort` → `orderby` |
| rows | «Новинки» (`orderby=date`), «Популярное» (`rating`) по фильмам и сериалам, `home: movies/series/popular` |
| search | `search?story=&page=` |
| item | `post/{id}` → фильм: `streams` = озвучка × качество (`audio.id/label` = озвучка, `height` = качество), ≤16 → обрезаем качества сверх тарифа и самые низкие; сериал: `seasons/episodes`, у серии те же потоки |
| freshStreams | `true` (livehash меняется) |
| progress / library | нет данных → не объявляем в фазе 1 |
| id | `fmx.{id}` |

Проблема лимита 16 потоков: у популярного фильма 10+ озвучек × 3–4 качества. Решение: на озвучку отдавать
1–2 лучших качества в пределах тарифа и сортировать озвучки по приоритету (настройка `select` «Приоритет озвучки»).
