#!/usr/bin/env bash
# Downloads the input data OpenTripPlanner needs into otp/data/ (git-ignored).
#   - Warsaw GTFS (ZTM schedule) from mkuran.pl      - attribution/licence: https://mkuran.pl/gtfs
#   - OSM extract for Mazowieckie from Geofabrik     - © OpenStreetMap contributors (ODbL)
# Re-run to refresh; then rebuild the graph: docker compose --profile build run --rm otp-build
set -euo pipefail

data_dir="$(cd "$(dirname "$0")" && pwd)/data"
mkdir -p "$data_dir"

# OTP picks GTFS files by a "gtfs" in the file name and OSM files by the .pbf extension.
curl -fL --retry 3 -o "$data_dir/warsaw-gtfs.zip" https://mkuran.pl/gtfs/warsaw.zip
curl -fL --retry 3 -o "$data_dir/mazowieckie.osm.pbf" https://download.geofabrik.de/europe/poland/mazowieckie-latest.osm.pbf

ls -lh "$data_dir"
