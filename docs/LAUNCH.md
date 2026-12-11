# Launch day runbook

Copy-paste steps to put the City Guide on a fresh Linux server. It assumes **Ubuntu 24.04 LTS** (or 22.04) on a small VPS
with a public IP (1 CPU and 1-2 GB of RAM is plenty at first), and a domain you control. Any provider works; nothing here
is tied to one. The reasons behind the security choices are in `docs/SECURITY.md`; this file is the order to do things in.

**How to use it:** do the steps in order. Each ends with a **Check** line; do not continue if it fails. Text in `CAPITALS`
is yours to fill in. Commands for the server run over SSH; commands marked *(your PC)* run on your own computer.

> Do steps 2 to 8 in **one SSH session**: they share shell variables (`DOMAIN`, `DB_PASS`, `ADMIN_PASS`...). If you
> reconnect, run the three `export` lines from step 2 again; if it dropped before step 5 ends, read the note in step 5.

---

## 0. What you need before you start

| You need | Notes |
|---|---|
| A server | Ubuntu 24.04 LTS, public IPv4, SSH access. Pick a region close to your visitors. |
| A domain | For example `example.com`. You will edit its DNS. |
| A Cloudflare account (free) | The domain's DNS goes through it (step 10). |
| An email address | For HTTPS certificate notices and the admin login. |
| A password manager | The generated passwords below are shown **once**; save them there. |
| An authenticator app on your phone | For admin 2-step login (step 12). Turn on automatic time. |
| The city's real places | A spreadsheet in the template from `/admin/import` (step 12). |

---

## 1. Log in and make a normal user (once, only if the provider gave you `root`)

```bash
ssh root@SERVER_IP
adduser deploy                      # choose a long password
usermod -aG sudo deploy
mkdir -p /home/deploy/.ssh && cp ~/.ssh/authorized_keys /home/deploy/.ssh/ && chown -R deploy:deploy /home/deploy/.ssh
exit
ssh deploy@SERVER_IP                # from now on use this user
```

**Check:** `sudo whoami` prints `root` when run as `deploy`.

## 2. Base setup, firewall, SSH hardening

Set your values, then update the system and install everything:

```bash
export DOMAIN=example.com
export ADMIN_EMAIL=you@example.com
export CITY_NAME="اسم المدينة"

sudo apt update && sudo apt -y upgrade
sudo apt -y install nginx postgresql certbot python3-certbot-nginx ufw fail2ban unattended-upgrades rsync curl
apt-cache policy aspnetcore-runtime-10.0        # "Candidate:" must be 10.0.16 or newer
sudo apt -y install aspnetcore-runtime-10.0
dotnet --list-runtimes                          # must list Microsoft.AspNetCore.App 10.0.16 or newer
```

If `apt-cache policy` shows `Candidate: (none)`, follow Microsoft's install guide for your Ubuntu version
(<https://learn.microsoft.com/dotnet/core/install/linux>) and install the **ASP.NET Core 10 runtime, 10.0.16 or newer**, then continue.
Older 10.0 runtimes have a login security hole (decision 029); `sudo apt update && sudo apt -y upgrade` keeps it current.

Firewall (allow SSH **first**, or you lock yourself out):

```bash
sudo ufw default deny incoming && sudo ufw default allow outgoing
sudo ufw allow OpenSSH && sudo ufw allow 80/tcp && sudo ufw allow 443/tcp
sudo ufw --force enable && sudo ufw status
sudo systemctl enable --now fail2ban unattended-upgrades
```

SSH keys only, no root login. **First confirm in a second terminal that `ssh deploy@SERVER_IP` works with your key**, then:

```bash
echo -e "PasswordAuthentication no\nPermitRootLogin no" | sudo tee /etc/ssh/sshd_config.d/99-hardening.conf
sudo sshd -t && sudo systemctl reload ssh
```

**Check:** a new SSH session still works; `sudo ufw status` shows OpenSSH, 80 and 443 allowed.

## 3. Database

```bash
DB_PASS=$(openssl rand -hex 24)
sudo -u postgres psql -v ON_ERROR_STOP=1 <<SQL
CREATE USER cityguide WITH PASSWORD '$DB_PASS';
CREATE DATABASE cityguide OWNER cityguide;
SQL
sudo ss -ltnp | grep 5432          # must show 127.0.0.1:5432 only
```

**Check:** `PGPASSWORD=$DB_PASS psql -h localhost -U cityguide cityguide -c "select 1"` prints a row.

## 4. Service user and folders

```bash
sudo useradd --system --home /opt/cityguide --shell /usr/sbin/nologin cityguide
sudo mkdir -p /opt/cityguide/app /opt/cityguide/uploads /opt/cityguide/keys
sudo chown -R cityguide:cityguide /opt/cityguide
sudo chmod 700 /opt/cityguide/keys
```

## 5. The settings file (secrets live here, nowhere else)

```bash
ADMIN_PASS=$(openssl rand -base64 24 | tr -d '/+=')
echo "SAVE THIS ADMIN PASSWORD NOW: $ADMIN_PASS"

sudo tee /opt/cityguide/cityguide.env >/dev/null <<EOF
ConnectionStrings__Default=Host=localhost;Database=cityguide;Username=cityguide;Password=$DB_PASS
Site__CityName=$CITY_NAME
Site__BaseUrl=https://$DOMAIN
Site__WhatsApp=
Admin__Email=$ADMIN_EMAIL
Admin__Password=$ADMIN_PASS
Images__UploadPath=/opt/cityguide/uploads
DataProtection__KeysPath=/opt/cityguide/keys
Turnstile__SiteKey=
Turnstile__SecretKey=
EOF
sudo chown cityguide:cityguide /opt/cityguide/cityguide.env && sudo chmod 600 /opt/cityguide/cityguide.env
sudo ls -l /opt/cityguide/cityguide.env        # -rw------- cityguide cityguide
```

The city name and WhatsApp number are only starting values; you change them later at `/admin/settings`.

> **If your SSH session dropped** before this step, generate new values the same way; the database user already exists, so
> reset its password first: `sudo -u postgres psql -c "ALTER USER cityguide PASSWORD 'NEW_HEX_VALUE';"` and use that value as `DB_PASS`.

The app refuses to start in production if `Admin__Password` is shorter than 12 characters or contains `ChangeMe`; the
generated one is about 32 characters.

## 6. Build and upload the app *(your PC, in the project folder)*

```powershell
dotnet test
dotnet publish src/CityGuide.Web -c Release -o publish
ssh deploy@SERVER_IP "rm -rf /tmp/cityguide-publish /tmp/cityguide-deploy"
scp -r publish deploy@SERVER_IP:/tmp/cityguide-publish
scp -r deploy deploy@SERVER_IP:/tmp/cityguide-deploy
```

(The `rm` line matters: copying a folder onto one that already exists would nest it inside. `deploy` is both the user
name and the name of the repo's server-files folder.)

On the server:

```bash
sudo rsync -a --delete /tmp/cityguide-publish/ /opt/cityguide/app/
sudo chown -R cityguide:cityguide /opt/cityguide/app
sudo cp /tmp/cityguide-deploy/cityguide.service /etc/systemd/system/
sudo systemctl daemon-reload && sudo systemctl enable --now cityguide
sleep 5 && sudo journalctl -u cityguide -n 40 --no-pager
curl -s http://127.0.0.1:5000/healthz ; echo
```

**Check:** the last command prints `ok`. In the log, one `Failed executing DbCommand ... __EFMigrationsHistory` line right
before `Applying migration` is normal on a brand-new database, and a warning about unprotected keys is expected
(`docs/SECURITY.md`, step 7). If the log shows `Admin:Password` problems, fix the env file and run `sudo systemctl restart cityguide`.

## 7. nginx

```bash
sed "s/example.com/$DOMAIN/g" /tmp/cityguide-deploy/nginx.conf | sudo tee /etc/nginx/sites-available/cityguide >/dev/null
sudo ln -sf /etc/nginx/sites-available/cityguide /etc/nginx/sites-enabled/cityguide
sudo rm -f /etc/nginx/sites-enabled/default
sudo nginx -t && sudo systemctl reload nginx
```

**Check:** `curl -s -H "Host: $DOMAIN" -A "Mozilla/5.0" http://127.0.0.1/healthz` prints `ok` (through nginx).

## 8. DNS (grey cloud first) and HTTPS

In Cloudflare: **DNS → Add record**: type `A`, name `@`, content `SERVER_IP`, **Proxy status: DNS only (grey cloud)**.
Wait a few minutes, then on the server:

```bash
dig +short $DOMAIN                  # must print SERVER_IP (install with: sudo apt -y install dnsutils)
sudo certbot --nginx -d $DOMAIN -m $ADMIN_EMAIL --agree-tos --no-eff-email --redirect
```

(`--agree-tos` accepts Let's Encrypt's terms of service on your behalf; read them at <https://letsencrypt.org/repository/>.)

Certbot **edits** `/etc/nginx/sites-available/cityguide` (adds the HTTPS parts). Later, never copy the repo's
`nginx.conf` over it again; apply changes by hand or re-run `certbot --nginx` afterwards.

**Check:** `curl -sI https://$DOMAIN/healthz | head -1` shows `HTTP/2 200`, and `sudo certbot renew --dry-run` succeeds.

## 9. Backups (nightly) and one restore test

```bash
sudo install -m 755 /tmp/cityguide-deploy/backup.sh /usr/local/bin/cityguide-backup
sudo install -d -m 700 -o postgres -g postgres /var/backups/cityguide
sudo cp /tmp/cityguide-deploy/cityguide-backup.service /tmp/cityguide-deploy/cityguide-backup.timer /etc/systemd/system/
sudo systemctl daemon-reload && sudo systemctl enable --now cityguide-backup.timer
sudo systemctl start cityguide-backup.service
sudo ls -lh /var/backups/cityguide ; systemctl list-timers cityguide-backup.timer
```

Copy backups off the server too (a backup on the same disk is not a backup): set `COPY_TO` in `/etc/default/cityguide-backup`
(see `docs/SECURITY.md`, "Nightly backup"). Do the **restore test** from that section on a spare database name once, before launch.

**Check:** a `cityguide-DATE.sql.gz` file of a sensible size exists, and the timer shows a next run time.

## 10. Cloudflare (turn the orange cloud on, in this order)

1. **SSL/TLS → Overview:** set the mode to **Full (strict)** (the server now has a valid certificate).
2. **DNS:** switch the `A` record to **Proxied (orange cloud)**.
3. **SSL/TLS → Edge Certificates:** turn on **Always Use HTTPS**.
4. **Security → Bots:** turn on **Bot Fight Mode**.
5. **Security → WAF → Rate limiting rules:** one rule for URI paths starting with `/directory` or `/search`, for example 30 requests per 10 seconds per IP, action *Block* for 10 seconds.
6. **Tell nginx the real visitor address** (otherwise every visitor looks like one IP and the app's rate limits block real people):

```bash
{ for ip in $(curl -s https://www.cloudflare.com/ips-v4) $(curl -s https://www.cloudflare.com/ips-v6); do echo "set_real_ip_from $ip;"; done; echo "real_ip_header CF-Connecting-IP;"; } | sudo tee /etc/nginx/conf.d/cloudflare-realip.conf >/dev/null
grep -c set_real_ip_from /etc/nginx/conf.d/cloudflare-realip.conf       # about 22 lines
sudo nginx -t && sudo systemctl reload nginx
```

Cloudflare's address lists change rarely; re-run this command every few months.

**Check (real visitor address):** on your phone using **mobile data** (not your home Wi-Fi), open `https://DOMAIN`.
Then on the server run `sudo tail -n 5 /var/log/nginx/access.log`: the first column of your request must be your phone's
public address (look it up at any "what is my IP" site), **not** a Cloudflare address such as `104.16...`, `172.64...` or
`173.245...`. If it shows Cloudflare's addresses, the file above is not being read: re-check the `nginx -t` output.

## 11. Spam check (Turnstile)

Cloudflare dashboard → **Turnstile → Add widget**: domain `DOMAIN`, mode *Managed*. Copy the **site key** and **secret key**:

```bash
sudo nano /opt/cityguide/cityguide.env        # fill Turnstile__SiteKey= and Turnstile__SecretKey=
sudo systemctl restart cityguide
```

**Check:** open `https://DOMAIN/places/add`: the Cloudflare check widget appears above the send button, and the browser
console has no red "Content Security Policy" errors.

## 12. First login, security and real data

1. Open `https://DOMAIN/admin/login` and log in with `ADMIN_EMAIL` and the saved admin password.
2. **`/admin/security`:** turn on 2-step login (scan the QR code, enter the first code) and **save the 10 recovery codes**.
3. **`/admin/settings`:** set the city name and the WhatsApp number; decide whether **Properties** (real estate), **Photos** and **Suggestions** are on. Real estate and photos are off by default.
4. **`/admin/taxonomy`:** replace the placeholder districts with the official list; adjust categories if needed.
5. **`/admin/import`:** download the template, fill it with the real places, upload, read the preview, confirm. (**Undo** is on the same page.) Imported places are published immediately and not marked verified.
6. Open a few place pages on your phone: call button, WhatsApp button, opening hours, share button, and the **"طلب حذف الرقم"** button in the report form.
7. Optional but wise: now blank the `Admin__Password=` line in `/opt/cityguide/cityguide.env` and `sudo systemctl restart cityguide`, so the password is not left on the server's disk (the account already exists). To reset a lost password later you put a value back (see the end of this file).

**Check:** logging out and in again asks for the 6-digit code; `/admin/log` shows your first actions.

## 13. Monitoring and search engines

- **Uptime monitor** on `https://DOMAIN/healthz` every 5 minutes, then **test the alert** (stop the service, wait for the alert, start it): steps in `docs/SECURITY.md`, "Monitoring and backups".
- **Google Search Console:** add the property as a *Domain*, verify with the DNS TXT record in Cloudflare, then submit `https://DOMAIN/sitemap.xml`.
- **Rich Results Test** (<https://search.google.com/test/rich-results>): paste one place page address; it should find a "Local business".
- On a phone: open the site, use the browser menu **Add to Home screen**; the teal pin icon and the city name should appear.

## 14. Final go-live checklist

Tick every line before telling anyone the site exists.

- [ ] `https://DOMAIN/healthz` says `ok`; `http://DOMAIN` redirects to HTTPS.
- [ ] Security headers present (commands in `docs/SECURITY.md`, "Check it works").
- [ ] The app's protections work. Run these **on the server** (they talk to your own site over the loopback address, so Cloudflare's bot protection does not interfere):
  ```bash
  curl -s -o /dev/null -w "%{http_code}\n" --resolve $DOMAIN:443:127.0.0.1 -A "python-requests/2.0" https://$DOMAIN/        # 403
  for i in $(seq 1 25); do curl -s -o /dev/null -w "%{http_code} " --resolve $DOMAIN:443:127.0.0.1 -A "Mozilla/5.0" "https://$DOMAIN/search?q=a"; done; echo   # 429 appears near the end
  ```
  Wait a minute afterwards, then open the site on your phone: it must **not** be blocked (limits are per visitor address).
- [ ] Ports 5000 and 5432 are not reachable from outside (`sudo ss -ltnp | grep -E ":5000|:5432"` shows `127.0.0.1` only; test from your PC with `Test-NetConnection SERVER_IP -Port 5432` → `False`).
- [ ] Admin 2-step login on, recovery codes saved somewhere other than the server.
- [ ] City name, WhatsApp number, districts set; first places imported; no placeholder text like `[اسم المدينة]` left on the home page.
- [ ] Turnstile widget shows on the add-place form and a test submission arrives in `/admin`.
- [ ] Backup ran, copy-off-server configured, **restore tested once**.
- [ ] Uptime alert tested (both "down" and "up" messages received).
- [ ] Sitemap submitted to Search Console; one place page passes the Rich Results Test.
- [ ] `docs/SECURITY.md` "Before the site goes live" list is fully ticked.

---

## Updating the site later

*(your PC)* publish and upload as in step 6, then on the server (keeps the previous version for a quick rollback):

```bash
sudo systemctl stop cityguide
sudo rm -rf /opt/cityguide/app.prev && sudo cp -a /opt/cityguide/app /opt/cityguide/app.prev
sudo rsync -a --delete /tmp/cityguide-publish/ /opt/cityguide/app/
sudo chown -R cityguide:cityguide /opt/cityguide/app
sudo systemctl start cityguide && sleep 5 && curl -s http://127.0.0.1:5000/healthz ; echo
sudo journalctl -u cityguide -n 20 --no-pager
```

Database changes apply automatically on start (the log shows `Applying migration ...`). **Take a backup first** when a
release contains a new migration: `sudo systemctl start cityguide-backup.service`.

**Rollback** (the previous program files; a migration that already ran is not undone):

```bash
sudo systemctl stop cityguide
sudo rm -rf /opt/cityguide/app && sudo mv /opt/cityguide/app.prev /opt/cityguide/app
sudo systemctl start cityguide
```

## If you lose the admin password

There is no "change password" page yet, and the admin account is only created when it does not exist. To reset, delete the
account and let the app recreate it from the settings file (this also clears its 2-step login):

```bash
sudo nano /opt/cityguide/cityguide.env       # set Admin__Email and a NEW Admin__Password (12+ characters)
sudo -u postgres psql cityguide -c "DELETE FROM \"AspNetUsers\" WHERE \"Email\" = 'you@example.com';"
sudo systemctl restart cityguide
```

Log in with the new password, set up 2-step login again, and blank the password line again.
