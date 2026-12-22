# Kita

Kita is the own collection of an educator, on your own server: songs, finger games, offers and picture books, sorted by themes and seasons, at hand on the phone in the group room.

## What it does

- **Offers with everything in one place.** Goal, age, duration, group size, material to tick off and the steps.
- **Songs, finger games and picture books.** Type a song with its chords (or paste a ChordPro file) and read it in another key; write a finger game line by line with its movement; note the books you like.
- **Themes and seasons.** Start at a theme, or filter by several themes, kinds and ages, as cards or as a table. The search also finds the words of songs and finger games.
- **Plan the week.** For each day: the morning circle in its order, the offers, a free line such as a walk. Add from the collection by search or with "Put into the week" on an entry; give the week a theme, copy it, keep it as a template.
- **The year at a glance.** September to August, each month with its themes and how many entries they hold, the current month first in view; the rituals for the whole year below. Make, rename, colour and delete your own themes; a deleted theme keeps its entries.
- **Ideas from an AI, if you connect one.** Ask for an offer, a movement or creative idea, a song text or a finger game for a theme or your own words; look at a draft and only your save stores it. The AI gets the kind, the age, the theme, your words and up to ten titles, never notes or names.
- **With an AI assistant, if you want.** It can find, add and change entries and plan the week; it never gets your notes, what it writes into the collection is marked as a draft, and its changes can be taken back.
- **Favourites and a bin.** Mark what you use often; a deleted entry can be brought back.
- **No data of children.** The app has no field for names or observations.
- **Use it like an app.** Install it on the home screen of your phone; it follows your light or dark setting and speaks German and English.

The whole week side by side as a board, the full-screen view for the morning circle, chords above the words of a song, recordings, pictures and printing come in later versions.

## Install

You need Docker with Compose. In the folder of this repository:

```bash
docker compose up -d --build
```

```bash
docker compose logs app
```

Open `http://localhost:8080`. At the first start the setup asks for the setup code from the log, then creates the first account
(password, authenticator app, recovery codes). There is nothing to configure in files: the settings live in the app.

For anything but this machine, put a reverse proxy with HTTPS in front and set its address in the app (Settings, Installation, trusted proxies).

**If nobody can sign in** (for example the hub took the administrator's role): create an empty file `emergency` in the data folder and restart the app, `docker compose exec app touch /data/emergency && docker compose restart app`. Read the emergency code in the log (`docker compose logs app`), open `/emergency` within 30 minutes and make a new administrator. The file is deleted at the start and the code works once.

**Update:** get the new version of the repository and run `docker compose up -d --build` again; the database is brought up to date at the start.

**Backup:** everything worth keeping is in two volumes, `db` (the database) and `data` (the server's key file). Back up both.

## More

- Working on Kita: [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)
- What changed in each version: [CHANGELOG.md](CHANGELOG.md)
- The rules of the app family: [base/RULES.md](base/RULES.md)
