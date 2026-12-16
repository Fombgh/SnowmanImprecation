# Snowman Imprection lobby server

Matches players into rooms by code, swaps addresses so headsets can link directly, relays packets
when a direct link is blocked, and handles moderation (filters, bans, reports). The game itself runs on
the headsets, so a tiny server can carry a lot of players.

## What you need

* A small Linux server with its **own public IPv4 address** (a basic VPS with 1 CPU and 1 GB RAM is plenty).
  It must not sit behind a load balancer, or players' direct links won't work.
* Ports **TCP 7777** and **UDP 7778** open in the provider's firewall.
* A domain name pointing at it is nice (for example `lobby.yourgame.com`) so you can move servers without
  a game update. An IP address works too.

## Option A: Docker (easiest)

```
git clone https://github.com/Fombgh/SnowmanImprecation.git
cd SnowmanImprecation/Server
mkdir data && sudo chown 1000:1000 data
docker compose up -d
docker compose logs -f
```

You should see `lobby TCP 7777` and `lobby UDP 7778`. Every minute it logs how many people are online.

## Option B: systemd (no Docker)

```
sudo apt install nodejs          # needs Node 18 or newer: node --version
sudo mkdir -p /opt/snowman-lobby && sudo cp lobby-server.js package.json /opt/snowman-lobby/
sudo cp snowman-lobby.service /etc/systemd/system/
sudo systemctl enable --now snowman-lobby
journalctl -u snowman-lobby -f
```

Data files then live in `/var/lib/snowman-lobby`.

## Point the game at it

In Unity, open the `NetSettings` asset and set **Release Server Host** to your domain or IP.
Leave **Server Host** at 127.0.0.1 for testing in the editor. Builds on headsets use the release host.

## Settings

| Variable | Default | What it does |
|---|---|---|
| `TCP_PORT` / `UDP_PORT` | 7777 / 7778 | Ports. Change both here and in NetSettings. |
| `MIN_BUILD` | 0 | Builds with a lower `NetSettings.buildNumber` are told "UPDATE THE GAME". |
| `MAX_PER_IP` | 12 | Connections from one internet address (a house can have several headsets). |
| `DATA_DIR` | `./data` | Where the files below live. |
| `ID_SECRET` | made once, saved in `id-secret.txt` | Makes player ids. Keep the file, or ids (and bans) change. |

## Moderation

* **Reports**: each in-game report is one line in `data/reports.jsonl` with time, room, reporter, the
  reported player's name, id and IP, and the reason. Reports also show in the log as `REPORT`.
* **Bans**: create `data/bans.json`:
  ```json
  { "uids": ["d65bcfac557e05a9"], "ips": ["203.0.113.7"] }
  ```
  Use the `pid` from a report. It is re-read every 30 seconds and banned players online are kicked.
* **Word filter**: names and room codes are checked against a built-in list. Add more words, one per
  line, in `data/words.txt`.

## Updating the server

Pull the new `lobby-server.js` and restart (`docker compose up -d --build` or
`sudo systemctl restart snowman-lobby`). Players are told the server is restarting and reconnect
into their rooms by themselves within a few seconds.

## Tests

```
npm test
```
