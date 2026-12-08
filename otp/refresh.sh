#!/usr/bin/env bash
# Brings OpenTripPlanner up to date in one go: downloads the newest Warsaw timetable, rebuilds the graph and restarts OTP.
#
#   ./otp/refresh.sh            refresh (the map data is re-downloaded only when older than 14 days)
#   ./otp/refresh.sh --check    only report how far the current data reaches; exit 1 if it ends within 2 days, 2 if missing
#   ./otp/refresh.sh --force    rebuild even if nothing changed
#   ./otp/refresh.sh --osm      also re-download the map data now
#
# The Warsaw GTFS is regenerated daily and covers about a week ahead, so run this at least weekly (daily is fine).
set -euo pipefail

# Everything below lives in main(), and the script ends with one combined "main; exit" line: bash reads a script as it runs,
# so a file that changes while this runs for minutes (an editor save, a git checkout) would otherwise break it half-way.
main() {

  root="$(cd "$(dirname "$0")/.." && pwd)"
  data="$root/otp/data"
  gtfs="$data/warsaw-gtfs.zip"
  osm="$data/mazowieckie.osm.pbf"
  graph="$data/graph.obj"
  port="${OTP_PORT:-8080}"
  osm_max_age_days=14
  min_days_left=2

  force=0 force_osm=0 check=0
  for arg in "$@"; do
    case "$arg" in
      --check) check=1 ;;
      --force) force=1 ;;
      --osm) force_osm=1 ;;
      -h | --help) awk 'NR > 1 && /^#/ { sub(/^# ?/, ""); print; next } NR > 1 { exit }' "$0"; exit 0 ;;
      *) echo "unknown option: $arg (try --help)" >&2; exit 2 ;;
    esac
  done

  die() { echo "error: $*" >&2; exit 1; }

  if [ "$(uname)" = Darwin ]; then
    mtime() { stat -f %m "$1"; }
    epoch_of() { date -j -f %Y-%m-%d "$1" +%s; }
  else
    mtime() { stat -c %Y "$1"; }
    epoch_of() { date -d "$1" +%s; }
  fi

  compose() { (cd "$root" && docker compose "$@"); }

  # First and last service date in a GTFS zip (Warsaw trip ids start with their date: 2026-12-08:15:PcS:3:1919).
  coverage() {
    unzip -p "$1" trips.txt | cut -d, -f1 | cut -d: -f1 | grep -E '^[0-9]{4}-[0-9]{2}-[0-9]{2}$' | sort -u | sed -n '1p;$p' | paste -sd' ' -
  }

  # Prints "first last daysLeft" for a GTFS zip; daysLeft counts from today.
  report() {
    local first last today left
    read -r first last <<< "$(coverage "$1")"
    [ -n "${last:-}" ] || die "no dated trips found in $1"
    today="$(date +%Y-%m-%d)"
    left=$(( ( $(epoch_of "$last") - $(epoch_of "$today") ) / 86400 ))
    echo "$first $last $left"
  }

  if [ "$check" = 1 ]; then
    [ -f "$gtfs" ] || { echo "No timetable yet: run ./otp/refresh.sh"; exit 2; }
    read -r first last left <<< "$(report "$gtfs")"
    echo "Timetable covers $first to $last ($left days left)."
    if [ -f "$graph" ]; then
      [ "$graph" -nt "$gtfs" ] && echo "The graph was built from it." || echo "The graph is OLDER than the timetable: run ./otp/refresh.sh"
    else
      echo "There is no graph yet: run ./otp/refresh.sh"
      exit 2
    fi
    if [ "$left" -lt "$min_days_left" ]; then echo "It ends soon: run ./otp/refresh.sh"; exit 1; fi
    exit 0
  fi

  docker info > /dev/null 2>&1 || die "Docker is not running."

  # 1. Download. The map data changes slowly, so it is fetched only when missing, old, or asked for.
  old_gtfs_sum=""
  if [ -f "$gtfs" ]; then
    old_gtfs_sum="$(cksum < "$gtfs")"
    touch -r "$gtfs" "$data/.gtfs-mtime"   # remembered, so an identical re-download does not look like new data
  fi

  need_osm=0
  if [ ! -f "$osm" ] || [ "$force_osm" = 1 ]; then
    need_osm=1
  elif [ $(( ( $(date +%s) - $(mtime "$osm") ) / 86400 )) -ge "$osm_max_age_days" ]; then
    need_osm=1
  fi

  echo "== Downloading the timetable$([ "$need_osm" = 1 ] && echo " and the map data")"
  "$root/otp/fetch-data.sh" "$([ "$need_osm" = 1 ] && echo all || echo gtfs)" > /dev/null

  changed=0
  if [ "$old_gtfs_sum" = "$(cksum < "$gtfs")" ]; then
    [ -f "$data/.gtfs-mtime" ] && touch -r "$data/.gtfs-mtime" "$gtfs"
  else
    changed=1
  fi
  rm -f "$data/.gtfs-mtime"
  [ "$need_osm" = 1 ] && changed=1
  [ -f "$graph" ] || changed=1
  [ "$graph" -nt "$gtfs" ] || changed=1   # the graph is older than its inputs
  [ "$force" = 1 ] && changed=1

  read -r first last left <<< "$(report "$gtfs")"
  echo "== Timetable covers $first to $last ($left days left)"

  if [ "$changed" = 0 ]; then
    echo "== The graph is already built from this timetable; nothing to do."
    compose up -d otp > /dev/null 2>&1
    exit 0
  fi

  # 2. Rebuild. OTP is stopped to free memory; the trap starts it again however this ends.
  stopped=0
  restart_otp() {
    if [ "$stopped" = 1 ]; then
      echo "== Starting OpenTripPlanner"
      compose up -d otp > /dev/null 2>&1
    fi
  }
  trap restart_otp EXIT

  echo "== Building the graph (a few minutes, ~5 GB RAM)"
  compose stop otp > /dev/null 2>&1
  stopped=1
  [ -f "$graph" ] && cp -p "$graph" "$graph.bak"

  if ! compose --profile build run --rm otp-build > "$data/build.log" 2>&1; then
    echo "error: the graph build failed (see otp/data/build.log); keeping the previous graph." >&2
    if [ -f "$graph.bak" ]; then mv -f "$graph.bak" "$graph"; fi
    exit 1
  fi
  rm -f "$graph.bak"

  # 3. Start and wait until it answers.
  restart_otp
  stopped=0
  printf "== Waiting for OpenTripPlanner"
  for _ in $(seq 1 90); do
    if curl -s -m 3 -o /dev/null -w '%{http_code}' "http://localhost:$port/otp/gtfs/v1" \
        -H 'Content-Type: application/json' -d '{"query":"{__typename}"}' | grep -q 200; then
      echo " - ready."
      echo "Done: OTP serves journeys from $first to $last."
      exit 0
    fi
    printf "."
    sleep 5
  done
  echo
  die "OTP did not answer within 7 minutes; check: docker compose logs otp"
}

main "$@"; exit $?
