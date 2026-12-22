# Changelog

Versions follow SemVer. The version stands in `Directory.Build.props`.

## Unreleased

- The year (Jahr): September to August, each month with its themes, their number of entries and a link into the collection; the current month is marked. Themes can be made, renamed, coloured, given months and deleted (their entries stay); built-in themes keep their name.
- Ideas (Ideen): three drafts from the connected AI for a theme or your words, stored only when you save one. Without an AI the page says how to connect one.
- Tools for an AI assistant: delete a theme (with restore); a built-in theme's name cannot be changed.
- Plan a week (Monday to Friday): a theme and title, per day the morning circle in order and the offers, entries from the collection or a short free text. "Put into the week" on every entry. Weeks can be copied and kept as templates; every change of the week has Undo. An entry in the bin stays readable in the week, one deleted for good leaves its title.
- Tools for an AI assistant: read a week, plan, move and remove lines, set the theme, save and use templates, copy a week, and take a change back.
- Entry pages use the width of a computer (facts beside the text); favourite, edit and delete stand in the page's actions, a favourite is a heart, and entries show as tiles with kind, theme and age.
- The collection holds all four kinds: offers, songs, finger games and picture books, each with its page and form. A song is typed as ChordPro text or imported from the text of a file, and can be read in another key.
- The collection starts with the themes and the entries changed last; filter by several themes, kinds and ages, as cards or as a sortable table. Search also finds the words of songs and finger games.
- Tools for an AI assistant: find, read, add and change entries and themes, mark, tick, bin, restore and delete. Notes are never given to it; what it writes is marked as a draft and can be taken back.
- Songs: a small pure ChordPro reader and writer and chord transposing (`Data/Songs`), for the song pages to come.

## 0.1.0

- Slice 1: Kita has its own frame (Sammlung, Woche, Jahr, Ideen; the last three are empty pages for now), tables for themes, entries and offer parts, and a Sammlung of Angebote (list with theme chips, kind, age band and search; detail; new, edit, delete with Undo, favourite). The setting "group" (Krippe, Kindergarten, both) preselects the age band and the ages of a new offer. The start app's list example is gone.
- Made from base 2.0.1-dev.9 with `new-app.sh`.
