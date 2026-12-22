# State (hand-over)

This repository starts on 22 December 2026 from the state of the app at that day; the earlier history is archived.

## Done

- Step 1: frame, themes, offers, the ChordPro format.
- Step 2 (branch `collection`): songs, finger games and picture books beside the offers (one input and one pattern of services for all kinds), themes-first collection with filters, cards and table, pages per kind, the tools for an AI (without notes, drafts, undo; delete for good keeps a copy for the person).

- Step 3, first part (branch `week`): weeks and templates (`kt_weeks`, `kt_week_items`), services with Undo, `/week` with the five days as lists, `/week/{date}/{day}`, "In die Woche", the week tools; entry pages with facts beside the text.

- Step 4 (branch `year`): `/jahr` (September to August, themes per month, rituals below), theme pages under `/jahr/themen` with `delete_theme` (archive and restore), built-in themes keep their names; `/ideen` (three drafts through `HubAi`, purpose `kita.ideas`, strict parser `Data/Ideas/IdeaAnswer.cs`, nothing stored until the form's save; titles of at most ten entries of the theme go along).

## Next

- The board of the whole week, when base has its part.
- Rest of step 3 of [PLAN.md](PLAN.md): Vorführen, the offline week.
- A template cannot be deleted yet.
- The start of the collection says "changed last", not "used last": a page view writes nothing.

## Base parts waited for

- A grid of cards with 1 column on a phone and 3 to 4 from 900 px (the year nests `WidgetGrid`s); a way to show the current month first on a phone without autofocus.

- `DayBoard` (the week as five columns with lines to move) and the kind Week of `PeriodStepper`; until then `/week` has plain links and the days as lists.
- Sound as a file kind (base decision 921): switch on `Sound | Video`, because many phones write a recording as a general MP4.
- A print sheet; keeping the screen on; the offline part (base decision 908).
- A song sheet (chords above the words, with and without chords); until then a song shows its words and lists its chords.
- A picture tile for themes and entries (plain `MediaCard` tiles until then).
