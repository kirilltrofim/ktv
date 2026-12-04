# Деплой на свой VPS

Схема: push в `main` → CI собирает образ `ghcr.io/kirilltrofim/ktv:<sha>` → workflow **Deploy** заходит
на VPS по SSH, кладёт `docker-compose.yml` и настройки в `/opt/ktv` и делает `docker compose pull && up -d`.
KTV слушает только `127.0.0.1:8091`; наружу его отдаёт уже работающий на VPS reverse proxy по поддомену,
поэтому порты 80/443 других проектов не затрагиваются.

## 1. DNS
A-запись поддомена (например `ktv.<ваш-домен>`) на IP VPS.

## 2. На VPS (один раз)
Нужны Docker с плагином compose и `curl`.

```sh
sudo adduser --disabled-password --gecos "" ktvdeploy
sudo usermod -aG docker ktvdeploy
sudo install -d -o ktvdeploy -g ktvdeploy -m 700 /opt/ktv
sudo install -d -o ktvdeploy -g ktvdeploy -m 700 /home/ktvdeploy/.ssh
```

На своём компьютере сгенерировать ключ только для деплоя и положить публичную часть на VPS:

```sh
ssh-keygen -t ed25519 -N "" -C ktv-deploy -f ktv_deploy
# содержимое ktv_deploy.pub → /home/ktvdeploy/.ssh/authorized_keys на VPS (права 600, владелец ktvdeploy)
ssh-keyscan -p 22 <IP-или-хост-VPS>      # вывод → секрет VPS_KNOWN_HOSTS
```

## 3. Reverse proxy
Подставить свой поддомен и добавить:
- Caddy: [`deploy/vps/Caddyfile.snippet`](../deploy/vps/Caddyfile.snippet), затем `caddy reload`.
- nginx: [`deploy/vps/nginx.conf.snippet`](../deploy/vps/nginx.conf.snippet), затем `certbot --nginx -d <поддомен>` и `systemctl reload nginx`.

Если прокси сам работает в Docker, вместо `127.0.0.1` нужен `host.docker.internal` (см. комментарий в сниппете).

## 4. Секреты GitHub
Settings → Secrets and variables → Actions → **New repository secret**:

| Секрет | Значение |
|---|---|
| `VPS_HOST` | IP или хост VPS |
| `VPS_USER` | `ktvdeploy` |
| `VPS_SSH_KEY` | содержимое приватного `ktv_deploy` целиком |
| `VPS_KNOWN_HOSTS` | вывод `ssh-keyscan` из шага 2 |
| `VPS_PORT` | порт SSH, если не 22 (необязательно) |
| `KTV_PUBLIC_URL` | `https://ktv.<ваш-домен>` |
| `KTV_KEYS` | `k1:` + вывод `openssl rand -base64 32` |
| `KTV_ACTIVE_KEY` | `k1` (необязательно) |
| `KTV_KINOPUB_CLIENT_ID`, `KTV_KINOPUB_CLIENT_SECRET` | ключи Kinopub, когда придут (вместе с переменной `KTV_MODULES=fmx,kpub`) |

Необязательные переменные (вкладка Variables): `KTV_PORT` (по умолчанию `8091`), `KTV_DIR` (`/opt/ktv`),
`KTV_MODULES` (`fmx`; `fmx,demo` добавит демо-каталог).

Ключ `KTV_KEYS` не менять без ротации: иначе все входы на ТВ слетят. Ротация: `k2:НОВЫЙ;k1:СТАРЫЙ` и `KTV_ACTIVE_KEY=k2`.

## 5. Запуск
Actions → **Deploy** → Run workflow (или любой push в `main`). Шаг Smoke test проверяет `manifest.json` на VPS.
В Reelo добавить `https://ktv.<ваш-домен>/manifest.json`.

Откат на прошлую версию, на VPS:
`cd /opt/ktv && sed -i 's/^KTV_TAG=.*/KTV_TAG=<старый sha>/' .env && docker compose up -d`.
