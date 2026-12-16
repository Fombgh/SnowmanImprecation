# Release checklist (multiplayer)

What has to happen, in order, before players can join each other online.

## 1. Host the lobby server
- [ ] Rent a small Linux server with a public IPv4 address (around $5 a month).
- [ ] Follow [Server/README.md](../Server/README.md) (Docker or systemd). Open TCP 7777 and UDP 7778.
- [ ] Optional: point a domain at it (`lobby.yourgame.com`).

## 2. Point the game at it
- [ ] `NetSettings` > **Release Server Host** = your domain or IP.
- [ ] `NetSettings` > **Build Number**: raise it by 1 for every store release.
- [ ] Android Player Settings: Internet Access = **Require**.

## 3. Test with real headsets (not done yet, nothing has run on hardware)
- [ ] Two headsets on the same Wi-Fi: join the same code on the lobby computer, see and hear each other.
- [ ] One headset on phone hotspot: still connects (it may use the relay, the server log shows relay KB/s).
- [ ] Quest + PC VR / Steam Frame in one room.
- [ ] Take a headset off for a minute and put it back on: it reconnects into the same room.
- [ ] Restart the server while playing: everyone reconnects into their rooms.
- [ ] Players tab: mute, block, report (check `reports.jsonl`).
- [ ] 10+ players if you can, watch frame rate on Quest 2.

## 4. Store requirements
- [ ] **Privacy policy**: fill in [PrivacyPolicy.md](PrivacyPolicy.md), publish it at a public HTTPS
      URL, and put that link in the store listing (Meta VRC.Quest.Privacy.1).
- [ ] **Meta user reporting**: multiplayer apps with voice must be reachable from the headset's Report
      button. Turn on Meta's **User Reporting Service** in the Developer Dashboard (or connect the
      in-game report with the User Reporting Plugin from the Meta Platform SDK).
- [ ] Mention voice chat and online interactions in the store age rating questionnaire.
- [ ] Steam: same privacy policy link in the store page; Steam needs no extra SDK for this multiplayer.

## 5. After launch
- [ ] Read `reports.jsonl` regularly; ban with `bans.json`.
- [ ] Add words to `words.txt` as needed.
- [ ] After an update that changes the network messages, set `MIN_BUILD` to the new build number.
