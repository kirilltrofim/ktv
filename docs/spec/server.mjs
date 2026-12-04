// Reference source server for reelo (docs/SOURCES.md). No dependencies, fake data.
import { createServer } from 'node:http';
import { randomBytes } from 'node:crypto';

const port = Number(process.argv[2] || 8787);
const base = process.env.SOURCE_BASE || `http://localhost:${port}`;

const films = Array.from({ length: 45 }, (_, i) => ({
  id: `film-${i + 1}`, title: `Фильм ${i + 1}`, type: 'movie', year: 2000 + (i % 25), genres: ['Драма'],
  countries: ['США'], imdbId: 'tt0133093',
  director: [{ id: 'director-1', name: 'Имя режиссёра' }],
  cast: [{ id: 'actor-1', name: 'Имя актёра', role: 'Главная роль' }],
  description: 'Описание для примера.', poster: `https://picsum.photos/seed/film${i}/500/750`, backdrop: `https://picsum.photos/seed/bd${i}/1280/720`,
  streams: [{ url: 'https://test-streams.mux.dev/x36xhzz/x36xhzz.m3u8', format: 'hls', height: 1080, label: '1080p' }],
}));
const shows = Array.from({ length: 12 }, (_, i) => ({ id: `show-${i + 1}`, title: `Сериал ${i + 1}`, type: 'serial', poster: `https://picsum.photos/seed/show${i}/500/750`, detailsPending: true }));
const seasonsOf = show => ({
  ...show, detailsPending: false,
  seasons: [1, 2].map(number => ({ number, title: `${number} сезон`, episodes: Array.from({ length: 6 }, (_, e) => ({
    number: e + 1, title: `Серия ${e + 1}`, duration: 2400,
    streams: [{ url: 'https://test-streams.mux.dev/x36xhzz/x36xhzz.m3u8', format: 'hls', height: 720 }],
  })) })),
});
const page = (list, n, size = 20) => ({ items: list.slice((n - 1) * size, n * size), hasNext: n * size < list.length });
const sessions = new Map(); // session → { code, status, token }
const tokens = new Set();

const cors = { 'Access-Control-Allow-Origin': '*', 'Access-Control-Allow-Headers': 'Authorization, Content-Type', 'Access-Control-Allow-Methods': 'GET, POST, OPTIONS' };
const json = (res, body, status = 200) => { res.writeHead(status, { ...cors, 'Content-Type': 'application/json; charset=utf-8', 'Cache-Control': 'no-store' }); res.end(JSON.stringify(body)); };
const readJson = req => new Promise(resolve => { let text = ''; req.on('data', chunk => { text += chunk; if (text.length > 65536) req.destroy(); }); req.on('end', () => { try { resolve(JSON.parse(text || '{}')); } catch { resolve({}); } }); });
const bearer = req => (req.headers.authorization || '').replace(/^Bearer\s+/i, '');

createServer(async (req, res) => {
  const url = new URL(req.url || '/', base);
  if (req.method === 'OPTIONS') { res.writeHead(204, cors); res.end(); return; }
  const n = Math.max(1, Number(url.searchParams.get('page') || 1));
  if (url.pathname === '/manifest.json') return json(res, {
    reeloSource: 1, id: 'example.cinema', name: 'Пример кинотеатра', version: '2026-09-13', homepage: base, ttl: 600, kids: false, kind: 'content-source', primary: true,
    rows: [{ id: 'fresh', title: 'Новинки', items: `${base}/rows/fresh.json` }],
    catalog: [
      { id: 'movies', title: 'Фильмы', url: `${base}/catalog/movies.json?page={page}`, type: 'movie' },
      { id: 'series', title: 'Сериалы', url: `${base}/catalog/series.json?page={page}`, type: 'serial' },
    ],
    search: `${base}/search.json?q={query}&page={page}`, item: `${base}/item/{id}.json`,
    auth: { type: 'device-code', start: `${base}/auth/start`, poll: `${base}/auth/poll` }, progress: `${base}/progress`,
  });
  if (url.pathname === '/rows/fresh.json') return json(res, { items: films.slice(0, 12) });
  if (url.pathname === '/catalog/movies.json') return json(res, page(films, n));
  if (url.pathname === '/catalog/series.json') return json(res, page(shows, n));
  if (url.pathname === '/search.json') { const q = (url.searchParams.get('q') || '').toLowerCase(); return json(res, page([...films, ...shows].filter(x => x.title.toLowerCase().includes(q)), n)); }
  const item = url.pathname.match(/^\/item\/([A-Za-z0-9_.-]+)\.json$/);
  if (item) { const found = films.find(f => f.id === item[1]) || shows.find(s => s.id === item[1]); return found ? json(res, { item: found.type === 'serial' ? seasonsOf(found) : found }) : json(res, { error: 'not found' }, 404); }
  if (url.pathname === '/auth/start' && req.method === 'POST') {
    const session = randomBytes(16).toString('hex'), code = randomBytes(3).toString('hex').toUpperCase().replace(/^(...)/, '$1-');
    sessions.set(session, { code, status: 'pending', expires: Date.now() + 600_000 });
    return json(res, { code, url: `${base}/device`, interval: 3, expiresIn: 600, session }, 200);
  }
  if (url.pathname === '/auth/poll' && req.method === 'POST') {
    const { session } = await readJson(req); const entry = sessions.get(session);
    if (!entry) return json(res, { status: 'expired' });
    if (Date.now() > entry.expires) { sessions.delete(session); return json(res, { status: 'expired' }); }
    return json(res, entry.status === 'authorized' ? { status: 'authorized', token: entry.token } : { status: entry.status });
  }
  // In a real plugin this is a page on your site where the signed-in user types the code.
  if (url.pathname === '/device') {
    const code = (url.searchParams.get('code') || '').toUpperCase(); const entry = [...sessions.values()].find(s => s.code === code);
    if (entry) { entry.status = 'authorized'; entry.token = randomBytes(24).toString('hex'); tokens.add(entry.token); }
    res.writeHead(200, { ...cors, 'Content-Type': 'text/plain; charset=utf-8', 'Cache-Control': 'no-store' }); res.end(entry ? `Код ${code} подтверждён. Вернитесь к телевизору.` : 'Откройте /device?code=XXX-XXX с кодом с экрана.'); return;
  }
  if (url.pathname === '/progress' && req.method === 'POST') {
    if (!tokens.has(bearer(req))) return json(res, { error: 'sign in' }, 401);
    const body = await readJson(req); console.log('progress', body); return json(res, { ok: true }, 200);
  }
  json(res, { error: 'not found' }, 404);
}).listen(port, () => console.log(`source server on ${base}/manifest.json`));
