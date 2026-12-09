#!/usr/bin/env bash
# One-time setup of a fresh Ubuntu 24.04 server, run from the project folder on the server as your normal user:
#   sudo ./deploy/bootstrap.sh
# Installs Docker and Tailscale, adds swap (the timetable rebuild peaks near 5 GB), automatic security updates, and the
# timers for the daily timetable refresh and the nightly database backup. Safe to run again.
set -euo pipefail

main() {
  [ "$(id -u)" -eq 0 ] || { echo "Run with sudo." >&2; return 1; }
  local owner root
  owner="${SUDO_USER:?run this with sudo from your own account, not as root}"
  root="$(cd "$(dirname "$0")/.." && pwd)"

  echo "== Docker"
  command -v docker > /dev/null || curl -fsSL https://get.docker.com | sh
  usermod -aG docker "$owner"

  echo "== Tailscale"
  command -v tailscale > /dev/null || curl -fsSL https://tailscale.com/install.sh | sh

  echo "== Swap (2 GB)"
  if ! swapon --show | grep -q /swapfile; then
    [ -f /swapfile ] || { fallocate -l 2G /swapfile && chmod 600 /swapfile && mkswap /swapfile; }
    swapon /swapfile
    grep -q '^/swapfile' /etc/fstab || echo '/swapfile none swap sw 0 0' >> /etc/fstab
  fi

  echo "== Automatic security updates"
  apt-get update -qq
  DEBIAN_FRONTEND=noninteractive apt-get install -y -qq unattended-upgrades rsync unzip curl > /dev/null

  echo "== Timers (refresh timetable daily, back up nightly)"
  for unit in latenot-refresh latenot-backup; do
    for ext in service timer; do
      sed -e "s#@ROOT@#$root#g" -e "s#@USER@#$owner#g" "$root/deploy/systemd/$unit.$ext" > "/etc/systemd/system/$unit.$ext"
    done
  done
  systemctl daemon-reload
  systemctl enable --now latenot-refresh.timer latenot-backup.timer

  cat <<MSG

Done. Next (see deploy/README.md):
  1. Log out and back in once (so your account can use Docker).
  2. sudo tailscale up --ssh --hostname=latenot
  3. Create .env, then: docker compose up -d --build && ./otp/refresh.sh
MSG
}

main "$@"
exit $?
