# OpenTripPlanner

Journey planning for Warsaw (`arriveBy` queries). We don't implement routing ourselves.

```bash
./otp/fetch-data.sh                                   # GTFS + OSM -> otp/data/ (~410 MB)
docker compose --profile build run --rm otp-build     # builds otp/data/graph.obj (a few minutes, ~5 GB RAM)
docker compose up -d otp                              # serves on http://localhost:8080
```

- GraphQL (GTFS API): `POST http://localhost:8080/otp/gtfs/v1`; GraphiQL UI at http://localhost:8080/graphiql
- Rebuild the graph whenever the GTFS or OSM data changes (the Warsaw GTFS is regenerated daily by mkuran.pl and covers only about a week ahead, so a graph older than that has no trips for today).
- **`./otp/refresh.sh` does all of it in one command**: downloads the newest timetable (the map data only when it is older than 14 days, or with `--osm`), rebuilds the graph if anything changed, restarts OTP and waits until it answers. Files are verified before they replace the old ones; if the build fails the previous graph is put back and OTP is started again. `./otp/refresh.sh --check` only reports how far the current data reaches (exit 1 when it ends within 2 days). Run it at least weekly.
- Data attribution: Warsaw GTFS via [mkuran.pl/gtfs](https://mkuran.pl/gtfs); map data © OpenStreetMap contributors.
