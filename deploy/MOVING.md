# Moving to another server

For example from the Azure trial to a cheaper provider when the credit runs low. About 15 minutes; do it at a quiet time.

What moves: the **database** (events, places, settings, the Telegram link, which reminders were sent) and the **secrets** (`.env`).
What does not: the journey-planner graph (rebuilt on the new server by `./otp/refresh.sh`) and the code (`push.sh`).

**Do not run two APIs with the same Telegram token at the same time**: Telegram refuses the second one (409 errors) and messages
can be missed. Hence the order below: the old API stops before the new one starts.

1. **New server:** create it (Ubuntu 24.04, 8 GB), then as in [README.md](README.md) steps 2 and 3, using the same `--hostname=latenot`
   *after* removing the old machine named `latenot` in the Tailscale admin page. Keeping the name keeps the phone app's address, so
   the installed app keeps working. (With a different name, open the new address and add it to the home screen again.)
2. **Take a final backup on the old server and bring it over:**
   ```bash
   ssh <old> 'cd latenot && docker compose stop api && ./deploy/backup.sh'      # also stops the old API
   scp <old>:latenot/backups/$(ssh <old> 'ls -1t latenot/backups | head -1') .
   ```
3. **Copy `.env`** (`scp <old>:latenot/.env .env`, then to the new server; it has the passwords and the bot token).
4. **New server:** step 5 of the README (`docker compose up -d --build postgres api web`), then
   `./deploy/restore.sh <the dump> --yes`, then `./otp/refresh.sh` and `sudo tailscale serve --bg http://127.0.0.1:8080`.
5. Open the app on the phone: Settings shows "Connected"; Today shows your events. Send `/today` to the bot to check Telegram.
6. **Delete the old server** (and its disk) only after a day or two of it working. Keep the last dump until then.

If something goes wrong before step 6, start the old API again (`docker compose start api` on the old server) after stopping the new one.
