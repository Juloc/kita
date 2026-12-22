# Kita: plan

## What the app is for

An educator keeps the own songs, finger games, offers and picture books, plans the week from them and leads the morning circle with them. One person owns the collection and shares single entries or a theme inside a group. Nursery (0 to 3) and kindergarten (3 to 6) count the same.

What it never does: manage children, write to parents, keep duty or attendance rosters.

## What is never stored

1. No names, birthdays, observations or lists of children; there is no field for them.
2. No pictures of children: pictures are for material and results, and the field says so. The app cannot check it.
3. "How did it go?" is one short line, with the hint to leave names out.
4. Recordings are the own voice only.
5. A picture loses its place and camera facts when it is stored.
6. The AI gets theme, age, title, material and text of entries, never notes, pictures or recordings.
7. Tests, examples and screenshots hold made-up content only; no song text of others ships with the app.
8. Entries are shared inside a group only, never by a public link.

## Pages

- **Woche**: today large (the morning circle in order, then the offers) with the other days beside it; a switch to the whole week in five columns; themes, templates.
- **Vorführen**: full screen, step by step through the circle; the screen stays on.
- **Sammlung**: themes first as tiles, then the last used entries; cards or a table, filter by theme, kind and age.
- **Lied** (text with chords, change of key, own recording), **Fingerspiel** (line and movement), **Angebot** (goal, steps, material to tick, areas), **Bilderbuch** (title, author, own note).
- **Jahr**: twelve months with their themes. **Ideen**: drafts of the AI, stored only after a look.

The current week can be read and shown without a network (base's offline part), without notes and pictures. Every page is looked at at 375, 1280 and 2560 px, light and dark.

## Data

`kt_entries` (kind offer, song, fingergame, book) with parts per kind, themes with season and months, weeks with days and slots, bin and undo. Songs are kept as ChordPro (`Data/Songs`).

## Steps

1. Frame, themes, offers, the song format, current base. Done.
2. Collection with all four kinds, song and finger game pages, filter, table.
3. Week and Vorführen, offline week.
4. Year, templates, tools for the AI.
5. Recordings, pictures, "how did it go?", printing.
6. Ideas, sharing in the group, calendar.
