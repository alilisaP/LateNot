# Running LateNot on a server

Why: reminders are sent by the API, so they only fire while it runs. On a laptop that means "only while it is open". On a small
always-on server the API, the database and the journey planner (OpenTripPlanner, "OTP") run all the time, and the phone app is
served from there.

```
phone ──Tailscale (private, https)──▶ Caddy (web) ──▶ API ──▶ Postgres
                                          └─ serves the app    └──▶ OTP (journey planner)
Telegram ◀── API sends reminders (outbound only)
```

Nothing is open to the internet. The API has no login yet, so the only way in is **Tailscale**: a private network of your own devices.
Telegram reminders do not need Tailscale on the phone; opening the app does.

Everything here works on any Ubuntu 24.04 server (Azure, Hetzner, a spare PC). The Azure part is only step 1. To switch providers
later see [MOVING.md](MOVING.md).

## What you need

- A server with **8 GB of memory** (OTP uses about 3 GB; rebuilding its graph peaks near 5 GB), 2 vCPUs, a 64 GB disk, Ubuntu 24.04.
- A free [Tailscale](https://tailscale.com) account, with the app on your laptop and phone.
- Your Telegram bot token (from @BotFather), if you want reminders.

## 1. Create the Azure VM (Azure for Students)

You do this in the Azure portal; I cannot do it for you. The portal's wording changes, so match the idea, not the exact label.

1. Sign up at <https://azure.microsoft.com/free/students/> (needs your school email). You get $100 credit, no card.
   Student accounts can limit which **regions and sizes** you may use. If a size is refused, try another region or the next size up.
2. **Create a virtual machine**:
   - Image: **Ubuntu Server 24.04 LTS** (x64).
   - Size: **Standard_B2as_v2** (2 vCPU, 8 GB), roughly $63 a month, which uses up $100 in about 1.5 months. `Standard_B2ms` is the same size.
   - Authentication: **SSH public key**. Make one if you have none: `ssh-keygen -t ed25519`, then paste `~/.ssh/id_ed25519.pub`.
     Username: `azureuser`.
   - OS disk: **64 GiB, Standard SSD** (cheaper than Premium and plenty).
   - Public inbound ports: allow **SSH (22)** for now. You close it in step 4.
3. In **Cost Management → Budgets** set an alert (say at $60) so the credit never ends as a surprise.
4. Note the VM's public IP address.

Cost control: **Stop (deallocate)** in the portal stops the compute charge (the disk still costs a little). *Deleting* the resource
group stops everything.

## 2. Put the project on the server

From your laptop, in the project folder:

```bash
./deploy/push.sh azureuser@<public-ip> --sync-only      # copies the files (no git remote needed)
ssh azureuser@<public-ip>
cd latenot && sudo ./deploy/bootstrap.sh                # Docker, Tailscale, swap, updates, daily timetable refresh, nightly backup
exit                                                    # log out and back in once, so Docker works for your user
```

## 3. Join the Tailscale network

```bash
ssh azureuser@<public-ip>
sudo tailscale up --ssh --hostname=latenot     # prints a link: open it and approve the device
```

In the Tailscale admin page (DNS) turn on **HTTPS certificates** once. Install Tailscale on your laptop and phone, signed in to the
same account.

## 4. Close the SSH door

From your laptop, check you can get in privately: `ssh azureuser@latenot`. Then in the Azure portal remove the **SSH (22)** inbound rule
of the VM's network security group, so the server has **no** open ports.

## 5. Configure and start

```bash
cd ~/latenot
cp .env.example .env
nano .env       # set POSTGRES_PASSWORD (openssl rand -hex 24), uncomment COMPOSE_FILE and WEB_PORT, add TELEGRAM_BOT_TOKEN
chmod 600 .env

docker compose up -d --build postgres api web    # the database, API and app (the first build takes a few minutes)
./otp/refresh.sh                                 # downloads the timetable, builds the planner graph (~10 min), starts OTP
sudo tailscale serve --bg http://127.0.0.1:8080  # gives the app a private https address
tailscale serve status                           # shows it: https://latenot.<your-tailnet>.ts.net
```

Open that address on your phone (Tailscale on), then **Share → Add to Home Screen**. In the app, Settings shows "Connected".

## 6. Bring your data from the laptop

Do this **before relying on the server**, and in this order. Telegram lets only one program poll a bot token, so two APIs with the
same token fight over messages.

1. **Stop your laptop API.** From now on do not run it with the real token (blank it: `Telegram__BotToken= dotnet run ...`).
2. On the laptop:
   ```bash
   docker compose exec -T postgres pg_dump -U latenot -d latenot --no-owner | gzip > latenot.sql.gz
   scp latenot.sql.gz azureuser@latenot:latenot/
   ```
3. On the server: `./deploy/restore.sh latenot.sql.gz` (asks you to type `replace`).

The Telegram link lives in the database, so reminders carry on without linking again.

## Everyday

| Want | Command (on the server, in `~/latenot`) |
|---|---|
| Update after changing code | on the laptop: `./deploy/push.sh azureuser@latenot` |
| Is it running? | `docker compose ps`; app health: `curl -s localhost:8080/api/health` |
| API log | `docker compose logs -f --tail 100 api` |
| Does the timetable reach far enough? | `./otp/refresh.sh --check` |
| When do the timers run? | `systemctl list-timers 'latenot-*'` |
| Did the last refresh work? | `journalctl -u latenot-refresh -n 50` |
| Backups | `ls backups/` (nightly, newest 14 kept) |

- **Timetable refresh** runs every night around 04:30. The journey planner is down for about 10 minutes then. The feed only
  covers about a week, so if the refresh keeps failing, plans stop working: check `./otp/refresh.sh --check` now and then.
- **Back up off the server too.** A backup on the server dies with it. From the laptop, now and then:
  `rsync -a azureuser@latenot:latenot/backups/ ~/latenot-backups/`
  (or set `BACKUP_COPY_TO=user@host:dir` in `.env` for the nightly job to copy them).
- **Restore a backup:** `./deploy/restore.sh backups/<file>.sql.gz`.

## What is where

| File | Purpose |
|---|---|
| `docker-compose.prod.yml` | production additions: the API and web containers, restart policies, nothing published but `127.0.0.1:8080` |
| `deploy/api.Dockerfile`, `deploy/web.Dockerfile`, `deploy/Caddyfile` | the images; Caddy serves the app and forwards `/api` to the API |
| `deploy/bootstrap.sh` | one-time server setup |
| `deploy/push.sh` | laptop → server deploy |
| `deploy/backup.sh`, `deploy/restore.sh` | database dump and restore |
| `deploy/systemd/` | the daily refresh and nightly backup timers |

## Security notes

- No port is open to the internet. Postgres, OTP and the API are only reachable from inside the Compose network.
- Anyone on your Tailscale network can use the app (there is no login). That is you and your devices; do not share the tailnet.
- `.env` holds the database password and bot token: `chmod 600`, never commit it (it is in `.gitignore`).
- The server updates its security patches by itself (`unattended-upgrades`).
