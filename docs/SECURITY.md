# Security checklist

Read this before launch and again before each deploy. **For the order to do things in on launch day, follow `docs/LAUNCH.md`.** The app protects itself (rate limits, security headers, bot
filter, admin hardening); most of the rest is the **server** and cannot be checked from the code.

## What the app already does

| Protection | Where |
|---|---|
| Per-IP rate limits: 100 page requests/min, directory 40/min, search 20/min, admin login 8 per 10 min, public forms 10/hour, suggestions 5 adds + 60 votes/hour. Over the limit gets HTTP 429 with `Retry-After`. Numbers are in `appsettings.json` (`RateLimits`) and can be overridden in `cityguide.env`. | `Services/RateLimits.cs` |
| Directory lists 15 places per page; out-of-range page numbers fall back to a real page. | `Pages/Directory/Category.cshtml.cs` |
| Rejects requests with no User-Agent or a default scraper-library User-Agent (python-requests, curl, Scrapy, headless browsers...). Search engines and link previews (Google, Bing, WhatsApp...) are allowed. Easy to bypass on purpose, so it is only one layer. | `Services/SecurityMiddleware.cs` |
| Browser security headers: Content-Security-Policy, `nosniff`, referrer policy, permissions policy, no framing. | `Services/SecurityMiddleware.cs` |
| Admin: login required (optional 2-step login with an authenticator app, see below), 5 wrong passwords or codes lock the account for 15 minutes, cookie is `HttpOnly` + `Secure` + `SameSite=Strict`, admin pages are never cached or indexed. In production the app **refuses to start** if `Admin__Password` is shorter than 12 characters or still contains `ChangeMe`. | `Program.cs`, `Services/SecurityMiddleware.cs` |
| Spam check (Cloudflare Turnstile) on the public forms when keys are set; anti-forgery tokens on every POST; HTML output is encoded; database access has no string-built SQL. | `Services/Turnstile.cs`, Razor Pages, EF Core |

**Honest limit:** the phone numbers are public on purpose, so nobody can make them impossible to copy. The goal is to make
bulk copying slow and expensive. A patient scraper using many IP addresses can still get through; Cloudflare (below) is
the best extra defence.

## Before the site goes live (server)

1. **Cloudflare in front of the site (free plan).** Point the domain's DNS through Cloudflare (orange cloud). Turn on
   *Bot Fight Mode* and add a rate-limiting rule for `/directory*` and `/search*`. This stops most scrapers and attacks before
   they reach your server. **Then you must tell nginx the real visitor address** (see the commented `set_real_ip_from` lines in
   `deploy/nginx.conf`); if you skip it, every visitor looks like one IP and the app's rate limits block real people.
2. **Firewall:** `sudo ufw default deny incoming && sudo ufw allow 22,80,443/tcp && sudo ufw enable`. The app listens on
   `127.0.0.1:5000` and PostgreSQL on localhost only; neither should be reachable from outside.
3. **SSH:** keys only (`PasswordAuthentication no`), no root login (`PermitRootLogin no`).
4. **fail2ban:** enable the `sshd` jail; optionally a jail that bans IPs with many 429/401 lines in the nginx log.
5. **Automatic security updates:** `sudo apt install unattended-upgrades`.
6. **PostgreSQL:** a dedicated `cityguide` user that owns only the `cityguide` database, a long random password, `listen_addresses = 'localhost'`.
7. **Secrets:** `/opt/cityguide/cityguide.env` with `chmod 600`, owned by the service user. Also lock down the login-key folder (`DataProtection__KeysPath`, e.g. `/opt/cityguide/keys`): `chmod 700`, owned by the service user, because the keys that sign admin login cookies are stored there as plain files (the app logs a warning about this; it is expected). Never commit either. Use a long unique admin password (a passphrase of 4+ random words is fine). The admin account is created only once from `Admin__Password`; after your first login you may blank that line so the password is not left on the server (`docs/LAUNCH.md` explains how to reset a lost one).
8. **HTTPS:** run `certbot --nginx`; the app sends the HSTS header itself in production.
9. **nginx:** use `deploy/nginx.conf`, then `sudo nginx -t && sudo systemctl reload nginx`.
10. **Backups:** install the nightly backup (see "Monitoring and backups" below), copy it to another place (another server or cloud storage), and do one restore test. When images are turned on, set `UPLOADS_DIR` so the photos are archived too.

11. **Turn on admin 2-step login** (see below) before opening the site to the public.

## Admin 2-step login

After the password, the admin must type a 6-digit code from an authenticator app (Google Authenticator, Microsoft
Authenticator, Aegis...). A stolen password alone is then not enough. Wrong codes count toward the same 5-attempt lockout
as passwords and share the login rate limit.

**Turn it on:** log in, open **الأمان** (`/admin/security`), scan the QR code (or type the key), enter the first code, press
*تفعيل*. You then get **10 one-time recovery codes**: save them in a password manager or on paper. They are shown only once.
On the code page, «افتكر المتصفح ده 30 يوم» skips the code on that browser for 30 days.

**Lost phone:** at the code page choose «استخدم كود استرجاع» and type one recovery code (each works once). Then turn 2-step
login off and on again at `/admin/security` to get a new key and new codes.

**Lost phone and no recovery codes (emergency reset on the server):** this clears 2-step login so the password alone works
again. Then log in and set it up again straight away.

```bash
sudo -u postgres psql cityguide -c "UPDATE \"AspNetUsers\" SET \"TwoFactorEnabled\" = false;" \
  -c "DELETE FROM \"AspNetUserTokens\" WHERE \"Name\" IN ('AuthenticatorKey','RecoveryCodes');"
```

Anyone who can run this has full access to the server and database anyway, which is why it is the last-resort path.
The phone's clock must be right (automatic time on), or codes are rejected.

## Monitoring and backups

### Know when the site is down: `/healthz` + an uptime monitor

`https://YOUR-DOMAIN/healthz` answers `ok` (HTTP 200) when the app can reach the database, and `unavailable` (HTTP 503)
when it cannot or when the database takes longer than 5 seconds. It shows no details, is never cached, and is not rate
limited or bot filtered, so a monitor never gets a false alarm from our own protections.

1. Make a free account at an uptime monitor (UptimeRobot, Better Stack, Freshping...).
2. Add an **HTTP(s) monitor** for `https://YOUR-DOMAIN/healthz`, every **5 minutes**. Optionally require the text `ok`.
3. Add your email (and WhatsApp/Telegram if the service offers it) as the alert contact.
4. **Test the alert once:** `sudo systemctl stop cityguide` (or `sudo systemctl stop postgresql`), wait for the alert
   (a few minutes), then start it again and wait for the "up" message. Done only when you have received both.

If the site is behind Cloudflare, the monitor checks the whole path (Cloudflare, nginx, app, database), which is what you want.

### Reading the app log

```bash
sudo journalctl -u cityguide -n 100 --no-pager          # last 100 lines
sudo journalctl -u cityguide -f                         # follow live
sudo journalctl -u cityguide --since "1 hour ago" -p warning   # warnings and errors only
sudo journalctl -u cityguide | grep -E " 429 |Blocked bot"      # who hit the limits
sudo journalctl --disk-usage                            # how much space logs use
```

Log rotation is automatic with systemd (journald). Keep it from growing without limit: in `/etc/systemd/journald.conf`
set `SystemMaxUse=500M`, then `sudo systemctl restart systemd-journald`. nginx logs are rotated by `logrotate` by default.

### Nightly backup

`deploy/backup.sh` dumps the database with `pg_dump` into a dated, compressed file (`cityguide-2026-11-06-0330.sql.gz`),
checks the archive is readable, and deletes backups older than 14 days. It never leaves a half-written file behind.
A systemd timer runs it every night at about 03:30 (and once after boot if the server was off).

Install (once, on the server, from the repo's `deploy/` folder):

```bash
sudo install -m 755 deploy/backup.sh /usr/local/bin/cityguide-backup
sudo install -d -m 700 -o postgres -g postgres /var/backups/cityguide
sudo cp deploy/cityguide-backup.service deploy/cityguide-backup.timer /etc/systemd/system/
sudo systemctl daemon-reload
sudo systemctl enable --now cityguide-backup.timer
sudo systemctl start cityguide-backup.service        # run one now to prove it works
sudo ls -lh /var/backups/cityguide                   # a new .sql.gz of a sensible size should be there
systemctl list-timers cityguide-backup.timer         # shows the next run
```

Optional settings go in `/etc/default/cityguide-backup` (one `NAME=value` per line, no `export`):

| Setting | Meaning |
|---|---|
| `KEEP_DAYS=14` | days of backups to keep |
| `UPLOADS_DIR=/opt/cityguide/uploads` | also archive the photos (set this when photos are on) |
| `COPY_TO=user@other-server:/backups/cityguide/` | copy each new file elsewhere with `rsync` (set up an SSH key for the `postgres` user first). **A backup on the same disk is not a backup**: do this, or download the files regularly. |

**Restore** (to a new or emptied database; try it once on a spare database before you ever need it):

```bash
sudo systemctl stop cityguide
sudo -u postgres dropdb cityguide && sudo -u postgres createdb -O cityguide cityguide
gunzip -c /var/backups/cityguide/cityguide-DATE.sql.gz | sudo -u postgres psql cityguide
sudo tar -xzf /var/backups/cityguide/uploads-DATE.tar.gz -C /opt/cityguide      # only if photos are on
sudo systemctl start cityguide
```

### Weekly 2-minute check (disk and backup age)

```bash
df -h /                                                                  # free disk space: worry below 20%
sudo find /var/backups/cityguide -name 'cityguide-*.sql.gz' -mtime -2 | grep -q . && echo "backup OK" || echo "NO BACKUP IN 2 DAYS"
systemctl status cityguide-backup.service --no-pager | head -5           # last run result
```

### Later, not needed for launch

Error tracking (for example Sentry) would show exceptions with details. The log plus the uptime alerts is enough for now.

## Check it works (after deploy)

```bash
curl -sI https://YOUR-DOMAIN/ | grep -i -E "strict-transport|content-security|x-content-type"   # headers present
curl -s -o /dev/null -w "%{http_code}\n" -A "python-requests/2.0" https://YOUR-DOMAIN/            # 403
for i in $(seq 1 25); do curl -s -o /dev/null -w "%{http_code} " -A "Mozilla/5.0" "https://YOUR-DOMAIN/search?q=a"; done  # 429 appears
sudo ss -ltnp | grep -E ":5000|:5432"                                                             # both on 127.0.0.1 only
```

Then open the site in a browser with the developer console open: there should be **no red "Content Security Policy" errors**
on the home, directory, place, add-place and suggestions pages, and the spam-check widget should appear on the forms.

## Every deploy

- `dotnet test` passes (it also guards against inline scripts/handlers that the Content-Security-Policy would block).
- `dotnet list package --vulnerable --include-transitive` shows nothing serious.
- If you add a page with JavaScript, put the code in `wwwroot/js/site.js` and use `data-*` attributes; do not add inline `<script>` or `onclick=`.
- If you add an external service (fonts, maps, analytics), add its address to the Content-Security-Policy in `Services/SecurityMiddleware.cs`.

## Monthly

- Skim `/admin/log` (who changed or deleted what), and look at the app log for `429` and `Blocked bot` lines (who is hitting the limits) and for repeated failed logins.
- Change the admin password if anyone else ever had it. Check that backups still restore (see "Monitoring and backups").

## Not done on purpose (revisit if needed)

- **Hiding numbers behind a tap, or login-only numbers:** would hurt search-engine ranking and everyday use; not chosen.
- **Non-sequential public IDs** (`/places/1`, `/places/2`...): lets a scraper walk through every place, but the sitemap already lists them all, so hiding the numbers gains little once rate limits exist.
- **Restricting `/admin` to your own IP:** safest, but breaks when your IP changes; the strong login + lockout + rate limit was chosen instead.
