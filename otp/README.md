# OpenTripPlanner

Journey planning for Warsaw (`arriveBy` queries). We don't implement routing ourselves.

```bash
./otp/fetch-data.sh                                   # GTFS + OSM -> otp/data/ (~410 MB)
docker compose --profile build run --rm otp-build     # builds otp/data/graph.obj (a few minutes, ~5 GB RAM)
docker compose up -d otp                              # serves on http://localhost:8080
```

- GraphQL (GTFS API): `POST http://localhost:8080/otp/gtfs/v1`; GraphiQL UI at http://localhost:8080/graphiql
- Rebuild the graph whenever the GTFS or OSM data changes (the Warsaw GTFS is regenerated daily by mkuran.pl).
- Data attribution: Warsaw GTFS via [mkuran.pl/gtfs](https://mkuran.pl/gtfs); map data © OpenStreetMap contributors.
