# LateNot web app

The phone-first app for LateNot: an installable web app (PWA) in React + TypeScript, built with Vite and Tailwind CSS.
It talks to the .NET API; reminders still arrive through Telegram.

```bash
npm install          # once
npm run dev          # http://localhost:5173, with hot reload
npm test             # unit and component tests (Vitest + Testing Library)
npm run lint         # oxlint
npm run build        # type-check and production build into dist/
npm run preview      # serve the production build at http://localhost:4173 (this one is installable)
```

Start the API first (`dotnet run --project backend/src/LateNot.Api`, port 5042). The browser only talks to its own origin:
`/api/...` is forwarded by the dev and preview servers to the API (`/api/health` becomes `/health`), so there is no CORS to set up and
the API port is never exposed. Point it elsewhere with `API_PROXY_TARGET=http://host:port`.

## Trying it on your phone

The API has **no login yet**, so the dev and preview servers listen on this machine only. Two ways to reach them from a phone:

**1. A quick look (no installs), on a network you trust.** Join the Mac to the phone's hotspot (or the same Wi-Fi), then:

```bash
LATENOT_LAN=1 npm run dev
ipconfig getifaddr en0        # the Mac's address, e.g. 172.20.10.2
```

Open `http://<that address>:5173` on the phone. This is plain http, so the phone will not offer to install the app or keep it offline.

**2. Installable, from anywhere (Tailscale).** Works over mobile data too, and nothing is exposed to the internet.

1. Install Tailscale on the Mac and on the phone and sign in to the same account.
2. In the Tailscale admin console (DNS page) switch on **MagicDNS** and **HTTPS certificates**.
3. On the Mac:
   ```bash
   npm run build && npm run preview
   tailscale serve --bg --https=443 http://localhost:4173
   ```
   For hot reload while designing use `npm run dev:phone` and `http://localhost:5173` instead.
4. On the phone open the `https://<mac-name>.<tailnet>.ts.net` address it prints, then Chrome menu, **Install app**.
5. Stop sharing with `tailscale serve reset`.

## Layout

```
src/
  api/          fetch wrapper (ApiError, problem details) and the health check
  components/   AppShell, TabBar (floating pill + centre "take me there" button), PageHeader, ...
    ui/         Button, IconButton, Card, Chip, StatusPill
  pages/        one file per screen; DesignPage (dev only, /design) shows every building block
  lib/          Warsaw-time helpers, useNow, cx
  index.css     the design tokens (warm light theme)
```

## Design

Warm light theme: cream background, white cards, honey (primary, centre button), terracotta (accent, hero card, links),
sage (on time), brick (late). The tokens live in `src/index.css` and every text/background pair is contrast-tested in
`src/theme.test.ts` (WCAG AA, 4.5:1), so a colour change that makes something hard to read fails the tests.
Look at everything on one page with `npm run dev` and `/design`.

The app icons are drawn by `python3 scripts/make-icons.py` (needs Pillow) into `public/`; the PNGs are committed.

## Mobile data

The first load is about 100 KB (JavaScript, gzipped) plus the fonts; after that the app shell comes from the service worker.
Only the Latin and Polish font files are cached for offline use. API responses (except the health check) are cached for a day and
used when the network is slow or gone.
