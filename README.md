# JellyWrap for Jellyfin

A Spotify Wrapped-style yearly recap for every user on your Jellyfin server.
Users open **`http://your-server:8096/Wrapped`** and tap through their year:

- Total hours, plays, and the busiest month
- Number one show (with poster) and the top 5 shows
- Top films, top genres and top music artists
- When you watch: peak hour and peak day of the week
- Biggest day, longest streak, and the first thing you played
- A cheeky "telly personality" (Binge Merchant, Night Owl, Superfan...)
- A server leaderboard of everyone's hours (can be turned off)
- A summary card, a year picker and, for admins, a picker to view any user
- An original soundtrack synthesised live in the browser (Web Audio, so no audio files and nothing to license). It builds up layer by layer as you tap through and starts on the first tap. The button in the top-right corner mutes it, and the choice is remembered
- Animations: count-up numbers, growing charts, staggered lists, a poster flip, letter-drop titles, floating emoji, confetti on the big moments and a glow that pulses on the beat. These are toned down if the device asks for reduced motion

Requires **Jellyfin 12.x** (.NET 10).

## Home page banner

From 1 December (you can change this to October or November in the settings) to the end of January, each user sees a full-width
**"Your 2026 JellyWrap is ready!"** strip on the Jellyfin Home tab. It has a sweeping shine and an **Unwrap it** button. It only appears for people who have plays
logged, and each person can dismiss it (it stays dismissed on that device for that year). In January it shows the year that just finished.

The plugin adds the banner script to the web client's page as Jellyfin serves it. No files are changed, so it
works in read-only Docker containers and survives Jellyfin updates. If you have plays logged and still
don't see it, check that the banner is turned on in the plugin settings.

The banner appears in the web app and in apps that use the web client (the official Android app,
desktop). TV apps and third-party clients that draw their own home screen won't show it.

## How it works

- **Live tracking:** the plugin listens to playback events and logs how long each
  user actually watched, with paused time left out. Plays shorter than 60 seconds
  are skipped by default. History is stored in `/config/data/wrapped/history.jsonl`,
  so it survives plugin updates.
- **Backfill:** Jellyfin only remembers the *last* time each item was played. The
  scheduled task **Wrapped → Import existing watch history** turns that into one
  play per item at its full runtime. It's an estimate, but it fills in the time
  before the plugin was installed. Running it again is safe because duplicates are skipped.
  The settings page has a button to delete imported history.

## Install from your own plugin repository

1. Push this repo to GitHub as `wellsey001/jellyfin-wrapped`.
2. Push to `main`. Every push that changes the plugin publishes the next release automatically
   (v1.0.2, v1.0.3…) and updates the plugin list, so Jellyfin shows it as an update.
   Changes to `.md` files alone don't make a release.
   GitHub Actions then builds the plugin, attaches the zip to a release and
   writes `manifest.json` to the `manifest` branch.
3. In Jellyfin, go to **Dashboard → Plugins → Repositories → +** and add:
   `https://raw.githubusercontent.com/wellsey001/jellyfin-wrapped/manifest/manifest.json`
4. Go to **Catalogue**, open **Wrapped**, install it, then restart Jellyfin.
5. Optional: run **Scheduled Tasks → Wrapped → Import existing watch history**.

### Manual install

Download the zip from the Actions run or the release. Unzip it into
`/config/plugins/Wrapped_1.0.0.0/` (in the Unraid appdata folder), then restart Jellyfin.

## Add a link to the Jellyfin menu

In the Jellyfin web `config.json`, add:

```json
"menuLinks": [{ "name": "Wrapped", "icon": "auto_awesome", "url": "/Wrapped" }]
```

## API

| Endpoint | Who | What |
|---|---|---|
| `GET /Wrapped` | anyone | The recap page (it signs in using your Jellyfin web session) |
| `GET /Wrapped/Stats?year=2026` | signed-in user | Your stats as JSON |
| `GET /Wrapped/Stats?userId=…` | admin | Anyone's stats |
| `POST /Wrapped/RemoveImported` | admin | Deletes the backfilled plays |
