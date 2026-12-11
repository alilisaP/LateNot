# LateNot

**"When should I leave to arrive on time?"** A personal Warsaw public-transport and scheduling assistant.

You add events (one-off or recurring) with a place. LateNot plans a journey that **arrives by** the start time, works out when you have to
walk out of the door, and pings you on Telegram. If your tram is running late, it re-plans, even onto a different line, and tells you
before you reach the stop.

> *"Plan changed: tram 17 is +8 min late. Take bus 160 instead, leave at 9:14."*

## What it does

- **Leave-time reminders.** First departure minus the walk to the stop minus your own buffer. Staged messages: evening before,
  get ready, leaving soon, leave now.
- **Real journey planning** by [OpenTripPlanner](https://www.opentripplanner.org/) with `arriveBy` queries. Options are ranked by
  transfers and slack. Back-to-back events start from the previous event's place.
- **Live delays, derived.** Warsaw publishes vehicle positions and service alerts, but no trip updates. LateNot cleans the position feed
  and estimates each vehicle's delay by locating it along its trip's timetable.
- **Re-planning.** Delays feed back into the ranking. Changes of plan, "you will be late" and "back on track" messages are rate-limited so
  the bot never spams.
- **Calendars.** Recurring events with iCalendar RRULEs, DST-safe. Import any iCalendar subscription link (Google, Apple, Outlook).
- **A phone-first PWA.** Today, Calendar, Places and Settings tabs, plus a route map. Installable, with a warm light design.
- **A Telegram bot** that answers only your linked chat: `/today`, `/tomorrow`, `/next`, `/options`, `/alerts`, `/here`.

## How it fits together

```
 Phone (PWA)  ──/api──►  ┌──────────── ASP.NET Core modular monolith ────────────┐
 Telegram     ◄───────►  │  Schedule   events, places, RRULEs, calendar import   │
                         │  Planning   leave times, ranking, live adjustment     │
                         │  Live       positions + alerts → derived delays       │
                         │  Notifications  reminders, change detection, bot      │
                         └────────┬───────────────────────┬──────────────────────┘
                                  │                       │
                       PostgreSQL + PostGIS      OpenTripPlanner (GraphQL)
                                                           ▲
                          mkuran.pl GTFS + Warsaw open data (positions, alerts)
```

Modules talk only through each other's `.Contracts` projects, and an architecture test enforces it. Every personal entity carries an
`OwnerId` with an EF Core global query filter.

## Tech

| Area | Choices |
|---|---|
| Backend | .NET, ASP.NET Core, EF Core, NetTopologySuite, NodaTime, Ical.Net, Polly |
| Data | PostgreSQL + PostGIS, one schema and migration history per module |
| Routing | OpenTripPlanner (container), Warsaw GTFS and OpenStreetMap |
| Live data | GTFS-Realtime (protobuf compiled with Grpc.Tools), in-memory state |
| Bot | Telegram.Bot, long polling |
| Frontend | React, TypeScript, Vite, Tailwind CSS, TanStack Query, MapLibre (OpenFreeMap tiles), Vitest |
| Ops | Docker Compose, Caddy, Tailscale, systemd timers, scripted backups |

## Running it locally

You need the .NET SDK, Node, and Docker.

```bash
cp .env.example .env                 # set a password
docker compose up -d                 # Postgres/PostGIS
./otp/refresh.sh                     # download the timetable, build the graph, start OTP

dotnet user-secrets init --project backend/src/LateNot.Api
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=localhost;Port=5432;Database=latenot;Username=latenot;Password=<.env password>" --project backend/src/LateNot.Api
dotnet run --project backend/src/LateNot.Api      # applies migrations in Development; health check at /health

cd frontend && npm install && npm run dev         # http://localhost:5173
```

Optional Telegram reminders: create a bot with @BotFather, set `Telegram:BotToken` as a user secret, and link your chat with
`POST /notifications/telegram/link` and `/start <code>`. The Warsaw timetable covers only about a week ahead, so run
`./otp/refresh.sh` regularly.

Tests: `dotnet test LateNot.sln` (integration tests need Docker) and `npm test` in `frontend/`.

## Documentation

- [`frontend/README.md`](frontend/README.md): the app and trying it on a phone
- [`otp/README.md`](otp/README.md): journey planner data and graph
- [`deploy/README.md`](deploy/README.md): running everything on a small server; [`deploy/MOVING.md`](deploy/MOVING.md): changing provider

## Data sources and credits

- Timetables: Warsaw GTFS via [mkuran.pl/gtfs](https://mkuran.pl/gtfs)
- Vehicle positions and alerts: "Miasto Stołeczne Warszawa", <http://api.um.warszawa.pl>
- Maps: © [OpenStreetMap](https://www.openstreetmap.org/copyright) contributors, tiles by [OpenFreeMap](https://openfreemap.org)
- Geocoding: [Nominatim](https://nominatim.org/), used at no more than one request per second
