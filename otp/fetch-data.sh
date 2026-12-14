#!/usr/bin/env bash
# Downloads OpenTripPlanner's input into otp/data/ (git-ignored):
#   - Warsaw GTFS from mkuran.pl (https://mkuran.pl/gtfs)
#   - OSM extract for Mazowieckie from Geofabrik (© OpenStreetMap contributors, ODbL)
#
# Usage: ./otp/fetch-data.sh [all|gtfs|osm]     (default: all)
# Files are checked before they replace the old ones. To rebuild the graph use ./otp/refresh.sh.
set -euo pipefail

what="${1:-all}"
case "$what" in all | gtfs | osm) ;; *) echo "usage: $0 [all|gtfs|osm]" >&2; exit 2 ;; esac

data_dir="$(cd "$(dirname "$0")" && pwd)/data"
mkdir -p "$data_dir"

# Downloads $1 to $2 via "$2.part", checks it with the command ($3...), then replaces $2.
download() {
  local url="$1" dest="$2"
  shift 2
  # No progress bar outside a terminal.
  local quiet=(-sS)
  [ -t 2 ] && quiet=()
  curl -fL --retry 3 "${quiet[@]}" -o "$dest.part" "$url"
  if ! "$@" "$dest.part"; then
    rm -f "$dest.part"
    echo "Downloaded file from $url failed its check; keeping the old $(basename "$dest")." >&2
    return 1
  fi
  mv "$dest.part" "$dest"
}

valid_zip() { unzip -tq "$1" > /dev/null; }
# A real extract is hundreds of MB; an error page is not.
big_enough() { [ "$(wc -c < "$1")" -gt 100000000 ]; }

# OTP picks GTFS files by "gtfs" in the name and OSM files by .pbf.
if [ "$what" = all ] || [ "$what" = gtfs ]; then
  download https://mkuran.pl/gtfs/warsaw.zip "$data_dir/warsaw-gtfs.zip" valid_zip
fi
if [ "$what" = all ] || [ "$what" = osm ]; then
  download https://download.geofabrik.de/europe/poland/mazowieckie-latest.osm.pbf "$data_dir/mazowieckie.osm.pbf" big_enough
fi

ls -lh "$data_dir"
