-- Rows for the page budget test (PageBudgetTests): run once, before the pages are asked, with the id of the test person as $1.
-- Made-up data only (SEC-06). The collection has 10 000 rows, so a page that asks in a loop or draws everything is red.
-- one statement (the seed runs as one prepared statement with $1): the themes in a CTE, the entries take their ids from it
with th as (
insert into kt_themes (id, user_id, name, season, months, colour, is_ritual, position, key)
select gen_random_uuid(), $1, t.name, t.season, t.months, t.colour, t.ritual, t.pos, t.key
from (values ('Herbst', 'autumn', array[9,10,11], 1, false, 1, 'autumn'), ('Winter', 'winter', array[12,1,2], 6, false, 2, 'winter'), ('Begrüßung', null, array[]::int[], 8, true, 3, 'greeting')) as t(name, season, months, colour, ritual, pos, key)
returning id, position
)
insert into kt_entries (id, user_id, kind, title, theme_id, age_from, age_to, duration_min, group_size, place, goal, notes, areas, created_at, changed_at)
select gen_random_uuid(), $1, (array['offer','song','fingergame','book'])[1 + g % 4], 'Angebot ' || g || ' & mehr', (select id from th order by position offset g % 3 limit 1), 3 + g % 3, 6, 10 + g % 40, '4–6', 'Gruppenraum',
       'Ziel ' || g, 'Notiz ' || g, array['sprache', 'natur'], now() - g * interval '1 minute', now() - g * interval '1 minute'
from generate_series(1, 10000) g;
