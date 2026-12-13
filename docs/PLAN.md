# kita: plan (2026-12-13)

Status: the owner said yes to build on 13 Dec ("Ja, weglassen und bauen", through the coordinator). His answers and the chosen features are at the end.

## What the app is for

An educator (Erzieherin) in a Kita keeps her own collection of everything she does with the children, and plans her week from it:

- **Morgenkreis and Angebote**: her offers with goal, age, duration, group size, material, steps, theme and season, notes and photos.
- **Lieder**: her own song sheets: text with chords above the lines, key, an own audio recording to learn the tune.
- **Fingerspiele**: text line by line, the movement beside each line, optionally a small photo per line.
- **Wochenplan**: per day the Morgenkreis (song, finger game, offer) and further offers, under a theme ("Herbst", "Igel"); a week can be saved as a template and used again next year.
- **Drucken**: the week as an A4 notice for the group room, a song or finger game as a card.
- **Ideen**: on a button, the AI (through the base's hub) proposes offers for a theme, and on request also writes a song text or a finger game. Everything comes as a marked AI draft and is saved only after she checks it.

What she gets: everything in one place, found in seconds by theme, age or season, on her phone in the group room and wide at home when planning.

**Copyright**: the app ships no song texts, melodies or finger games of others. It stores what she enters herself and AI drafts she accepted (marked `ai_draft` with the date). The AI is told to write new texts, never to reproduce known songs. Examples in mockups and seeds are made up.

## Who uses it (the owner, 13 Dec: "Eine, teilt einzeln")

One educator owns her collection. She can share single entries or a whole collection (for example "Herbst") with colleagues of her group (base groups, decision of 13 Dec: a person sees only names in her own group). A shared entry is read-only for the others; they can copy it into their own collection. A whole team with one common collection is a later step, not built ahead.

## Krippe and Kindergarten (the owner, 13 Dec: "Und Krippe und normale Kindergarten bedacht?")

Both age groups are first-class:

- **Age bands**: every entry keeps `age_from` and `age_to` in years; the app shows them as the bands **Krippe** (0–3) and **Kindergarten** (3–6). An entry for 2 to 4 belongs to both. The Sammlung, the week and the search have a band filter.
- **The person's group**: a person setting `kita.group` (Krippe, Kindergarten, beides) opens every list on her band and is the default age of a new entry, of the week and of the AI.
- **Krippe content**: very short circle times (5–10 min) are normal; finger games have a form: Fingerspiel, Kniereiter, Sing- und Bewegungsspiel; offers have the education area "Sinne" for sensory offers; the fixed ritual themes include Begrüßung, Abschied, Geburtstag, Wickeln, Schlafen and Eingewöhnung.
- **Week and AI**: the week has the group's band; the AI always gets the age band and is told what fits (Krippe: short, repetitive, sensory, no small parts that can be swallowed).

## Neighbours

- **calendar**: the week plan can send its days as entries (one door, later slice). Optional.
- **files** (base part): photos and audio are base files of the person.
- **ai**: only through the base's hub (`HubAi`, AI-01), never a model of its own.
- **school-notes**: no overlap (that app is for school notes of a family).

## Main screens (mockups `docs/mockup-*.png`, sources in `docs/mockup/`)

1. **Sammlung** (`1-sammlung`): themes are the main way to sort (the owner: seasons and other themes): theme chips first (Herbst, Winter, Frühling, Sommer, Morgenkreis, St. Martin, ...), the kind (Angebote, Lieder, Fingerspiele) as a segmented choice below; search over title, lines and material; cards show kind, title, age and theme.
2. **Angebot** (`2-angebot`): facts (age, duration, group, place), goal, material as a tick list, steps, notes, photos; "In die Woche", "Drucken", "Teilen".
3. **Lied** (`3-lied`): text with chords above the syllables, key and capo, the audio player of the own recording, a bigger "Singen" view (wake lock, large type) for the circle.
4. **Fingerspiel** (`4-fingerspiel`): two columns (line | movement), on the phone stacked per line.
5. **Woche** (`5-woche`): theme of the week, five days Monday to Friday, each with Morgenkreis (Lied, Fingerspiel, Angebot) and more offers; "Als Vorlage speichern", "Drucken".
6. **Ideen** (`6-ideen`): a theme, an age and a kind (Angebot, Bewegung, Kreativ, Liedtext, Fingerspiel) in, three proposals out, each marked "KI-Entwurf"; "Übernehmen" opens the new entry filled, saved only by her.

Phone: bottom pill with Sammlung, Woche, Ideen and the add button (Angebot, Lied, Fingerspiel). Wide: side navigation.

## Data (plain SQL, PostgreSQL, rows belong to a person)

- `entries` (id, owner, kind `offer|song|fingergame`, title, theme, season, ai_draft (date or null), age_from, age_to, duration_min, group_size, place, goal, notes, favourite, created, changed). One table for the shared fields, so search and the collection are one query.
- `offer_parts` (entry, kind `material|step`, position, text, done).
- `song_lines` (entry, position, text, chords as a small own notation `[C]Text [G]weiter`, verse/chorus mark); `songs` (entry, key, capo, audio file id).
- `finger_lines` (entry, position, text, movement, photo file id); `entries.form` for finger games: finger, knee (Kniereiter), movement song.
- `entry_files` (entry, file id, position): photos of an offer.
- `tags` (entry, word) for free words besides theme and season.
- `weeks` (id, owner, start date, theme, template flag, title); `week_items` (week, day 1..5, slot `circle|offer`, position, entry, free text).
- `shares` (entry or collection, group, since): read-only sharing inside a base group.
- Search: one `tsvector` column over title, theme, goal, lines (German), shown by the base's search and the tool door (everything searchable, same permissions).

## Base parts it uses (catalogue `base/docs/MAP.md`, `GUIDE-CONTENTS.md`, base 2.0.1-dev.9)

Pages and kit (`PageHead`, `Card`, `Chips`, `Tabs`, `Form`, `FormSegmented`, `EmptyState`, `Steps`), page templates (decision 412), the shell with places and the pill (add bar, decisions 731/732), files (FILE-01 to FILE-06: photos, shared links), the AI through the hub (`AskAi`), the tool door with freed writes and undo (TOOL-01 to TOOL-06), notifications (not needed at first), installable app (offline page), deferred parts for the counts, `JobPanel` not needed.

## What base lacks (C-14: built directly in base on its own branch, checked by the base chief, used through a base dev tag)

1. **Audio files**: `FileKinds` knows images and PDF only. Needs sniffing and inline playing of MP3, M4A/AAC, Ogg/Opus and WebM audio (a phone's recorder makes M4A or WebM), and a small `AudioPlayer` part (the browser's own `<audio>`, no library). Also useful for others (voice notes).
2. **Print**: `kit.css` has no `@media print`. A base print sheet: hide shell and pill, black on white, A4 margins, cards without shadow, page breaks between days. Every app gains from it.
3. **Groups**: planned for base dev.5 (an own-group directory). Sharing waits for it; slices 1 to 5 do not need it.
4. **Wake lock** for the "Singen" view: maybe the same small part as cook's cooking view; if cook builds it in base first, kita uses it.

## Doors

- **Tool door** (TOOL-01..06): `search_entries`, `read_entry`, `read_week`, and freed writes `add_offer` (preview, undo), `plan_week_item`. Lets JulOS's assistant answer "Was mache ich nächste Woche zum Thema Igel?" with her own entries.
- **Calendar**: the week sends one entry per day ("Morgenkreis: ...") through a connect (CONTRACT-03), only when she switches it on. Later slice.

## Slices of building (Sonnet builds, Opus checks)

Each slice is small, ends checked at 375 px and wide, light and dark (C-10), and goes to `dev` after a full check through devq.

1. **App from base**: name "Kita", places Sammlung / Woche / Jahr / Ideen, settings, what the app is for, empty states. Data: `themes` (name, season, months, colour, fixed "Rituale"), `entries` with kind `offer|song|fingergame|book`, education areas.
2. **Angebote**: collection with theme chips and kind choice, search, detail, new/edit/delete, material and steps, education areas, favourite, photos; "Wie lief es?" notes (`entry_notes`: date, one text, no child names).
3. **Lieder**: song lines with chords (own small ChordPro parser and renderer), key, capo, transpose, the "Singen" view (large, optional autoscroll), ChordPro import and export. Audio after base slice A1.
4. **Fingerspiele und Bilderbücher**: line and movement with photo per line; books as title, author, own note.
5. **Woche und Jahr**: the year wheel (months with themes), the week under a theme, per day the Morgenkreis as an ordered list (greeting, finger game, story, offer, goodbye) and further offers, templates, copy a week.
6. **Drucken**: week as A4 notice, song and finger game as a card (after base slice A2).
7. **Ideen**: AI drafts through the hub: offers, song texts, finger games, marked `ai_draft`; then a whole themed week from her collection plus new drafts.
8. **Teilen and doors**: share inside the group (after base groups), tool door tools, calendar delivery.

Base slices (C-14, in base on their own branch, merged by the base chief): A1 audio files and player, A2 print sheet.

## The owner's decisions (2026-12-13, one form through the coordinator)

1. Users: "Eine, teilt einzeln": one educator, shares single entries or collections with colleagues.
2. Offer: "Ausführlich": the full field list above.
3. Songs: "Text, Akkorde, Audio".
4. Finger games: "Zwei Spalten" (line | movement, optional photo).
5. Planning: week by theme; "Thema Winter Sommer Herbst also so alles bisschen": themes and seasons are the main sorting; weeks reusable as templates.
6. Print: "Plan und Karten".
7. AI: "Auch Texte schreiben": also song and finger game texts on request, as marked drafts, saved only after her check.
8. Name `kita` / "Kita" for now.

## Comparable apps and their features (the owner's standing rule of 13 Dec: look at comparable apps, decide with him which features fit)

Looked at on 2026-12-13 from store pages and articles (not installed): the "Morgenkreis App" (an idea collection: songs, finger games, stories, dances, sorted by season, with search), the book series for the Kita year (Morgenkreis by seasons with rituals), Kita administration apps (Leandoo Kita, CARE Kita App, kitos, Kindy, MeerKita: absences, group diary, parent messages, the year plan for parents, duty rosters), preschool platforms (brightwheel, Lillio: weekly lesson plan, activity library, development areas, shareable plans), AI planners (Kuraplan, Taskade: a whole themed week or a circle time script from one prompt), songbook apps (SongbookPro, SongBook ChordPro: ChordPro import, transpose, autoscroll, set lists, metronome, pedal), and printable planners (circle time sheet with songs, stories, talk; theme packs with books, songs and skills).

Fits our family (the owner chose all nine on 13 Dec):

| Feature | From | Proposal |
|---|---|---|
| Year wheel: the Kita year by month with its themes, the week plan hangs on it | Morgenkreis App, the book series | yes |
| Education areas per offer (Sprache, Bewegung, Musik, Natur, Mathe, Kreativ, Soziales) | brightwheel, German education plans | yes |
| Rituals (greeting, goodbye, birthday) as a theme of their own | the book series | yes, a fixed theme "Rituale" |
| Morgenkreis order per day (greeting song, finger game, story, offer, goodbye) like a set list | songbook set lists, circle time sheets | yes, the day's Morgenkreis is an ordered list |
| Transpose chords; large "Singen" view, optional autoscroll | songbook apps | yes, pure logic, small |
| ChordPro import and export (plain text) | songbook apps | yes, she can bring her own songs from other apps |
| Picture books and stories as a fourth kind (title, author, own note, no text of the book) | theme packs, circle time sheets | yes, small |
| AI: a whole themed week from her own collection plus new drafts | Kuraplan, Taskade | yes, after slice 7 |
| "Wie lief es?": a short note after an offer was done, shown next time | group diary | yes, one line per use, no child names |

Left out (the owner, 13 Dec: "Ja, weglassen"):

| Feature | From | Why not |
|---|---|---|
| Parent messages, absences, group diary, duty roster, time tracking | Kita administration apps | another job (the Kita's administration), runs on the employer's system |
| Children's records, portfolios, observations with names or photos of children | Kita platforms | personal data of other people's children; the app keeps no child data |
| A bundled idea collection with songs and games | Morgenkreis App, books | copyright and upkeep; the AI drafts and her own entries replace it |
| Sheet music (notes) | songbook apps | chords and her own recording are enough; notation is a large part |
| Metronome, foot pedal, external screen | songbook apps | made for musicians on stage, not for a Morgenkreis |
| Material shop or orders | publishers | money and outside shops are not the app's job |
