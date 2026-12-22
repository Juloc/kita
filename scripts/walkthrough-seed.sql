-- Rows for the walkthrough (tools/walkthrough.sh): run once in its throwaway database, after the test account exists.
-- Made-up data only (SEC-06). Every list and table is walked with rows in it, one title long enough to wrap on a phone, and notes on some.
-- The collection of the first person: ten made-up themes and fourteen made-up offers and six songs, finger games and books (all invented), some long enough to wrap on a phone, a favourite, one with material and steps.
insert into kt_themes (id, user_id, name, season, months, colour, is_ritual, position, key)
select ('00000000-0000-7000-8000-0000000001' || lpad(t.pos::text, 2, '0'))::uuid, u.id, t.name, t.season, t.months, t.colour, t.ritual, t.pos, t.key
from (select id from users order by created_at limit 1) u, (values
  ('Frühling', 'spring', array[3,4,5], 4, false, 1, 'spring'), ('Sommer', 'summer', array[6,7,8], 2, false, 2, 'summer'), ('Herbst', 'autumn', array[9,10,11], 1, false, 3, 'autumn'), ('Winter', 'winter', array[12,1,2], 6, false, 4, 'winter'),
  ('Begrüßung', null, array[]::int[], 8, true, 5, 'greeting'), ('Abschied', null, array[]::int[], 9, true, 6, 'farewell'), ('Geburtstag', null, array[]::int[], 3, true, 7, 'birthday'),
  ('Wickeln', null, array[]::int[], 5, true, 8, 'changing'), ('Schlafen', null, array[]::int[], 7, true, 9, 'sleeping'), ('Eingewöhnung', null, array[]::int[], 0, true, 10, 'settling'),
  ('Ankommen', null, array[9], 0, false, 11, null), ('Waldtiere', null, array[10,11], 9, false, 12, null), ('Laternenfest', null, array[11], 5, false, 13, null), ('Fasching', null, array[2], 3, false, 14, null),
  ('Zukunft mit einem längeren Themennamen', null, array[]::int[], 4, false, 15, null)
) as t(name, season, months, colour, ritual, pos, key);
insert into kt_entries (id, user_id, kind, title, theme_id, age_from, age_to, duration_min, group_size, place, goal, notes, favourite, areas, created_at, changed_at)
select ('00000000-0000-7000-8000-0000000000' || lpad(n::text, 2, '0'))::uuid, u.id, 'offer',
       (array['Kastanien zählen und sortieren', 'Laternen aus Transparentpapier', 'Wir backen Sterne', 'Schneemann aus Watte', 'Ein sehr langer Titel, der auf dem Telefon umbrechen muss, weil er deutlich mehr sagt als ein Titel sonst'])[1 + n % 5],
       ('00000000-0000-7000-8000-0000000001' || lpad((1 + n % 10)::text, 2, '0'))::uuid, 1 + n % 4, 3 + n % 4, 10 + n * 3, '4–6', 'Gruppenraum',
       'Ein Ziel, so kurz, dass es zur Seite passt.', case when n % 3 = 0 then 'Eine Notiz mit ein paar Worten.' else '' end, n % 5 = 0,
       array['sprache', 'natur', 'sinne'], now() - make_interval(hours => n * 30), now() - make_interval(hours => n * 30)
from generate_series(1, 14) as n, (select id from users order by created_at limit 1) as u;
insert into kt_offer_parts (entry_id, kind, position, title, text)
select '00000000-0000-7000-8000-000000000001'::uuid, p.kind, p.pos, p.title, p.text
from (values ('material', 0, 'Kastanien (ca. 60)', ''), ('material', 1, 'Fünf Schalen', ''), ('material', 2, 'Ein Tuch', ''),
  ('step', 0, 'Ankommen', 'Die Kinder sitzen im Kreis, unter dem Tuch liegt etwas.'), ('step', 1, 'Sortieren', 'Gemeinsam in Schalen sortieren.')) as p(kind, pos, title, text);

-- Two songs, two finger games and two picture books, every word invented for this file.
insert into kt_entries (id, user_id, kind, title, theme_id, age_from, age_to, favourite, areas, words, created_at, changed_at)
select ('00000000-0000-7000-8000-0000000000' || t.n)::uuid, u.id, t.kind, t.title, ('00000000-0000-7000-8000-0000000001' || t.theme)::uuid, t.age_from, t.age_to, t.fav, array['musik', 'sprache'], t.words,
       now() - make_interval(hours => t.hours), now() - make_interval(hours => t.hours)
from (select id from users order by created_at limit 1) u, (values
  ('15', 'song', 'Berta die Schnecke', '03', 2, 6, true, 'Berta die Schnecke kriecht langsam durch das Beet', 1),
  ('16', 'song', 'Guten Morgen, kleiner Knopf, ein Lied mit einem langen Titel zum Umbrechen', '05', 1, 4, false, 'Guten Morgen kleiner Knopf', 4),
  ('17', 'fingergame', 'Fünf Frösche am Teich', '01', 2, 5, false, 'Der erste hüpft ins Gras', 2),
  ('18', 'fingergame', 'Kutsche nach Pusteblume', '02', 1, 3, false, 'Die Kutsche rollt hinaus', 6),
  ('19', 'book', 'Der Mondkäfer sucht sein Licht', '09', 3, 6, false, 'Pia Beispiel', 3),
  ('20', 'book', 'Wo wohnt der Regen?', '03', 2, 5, false, 'Timo Muster', 8)
) as t(n, kind, title, theme, age_from, age_to, fav, words, hours);
insert into kt_songs (entry_id, song_key, capo, chordpro) values
  ('00000000-0000-7000-8000-000000000015', 'C', 2, E'{start_of_verse}\n[C]Die Schnecke [G]Berta kriecht\n[Am]langsam durch das [F]Beet,\n[C]sie trägt ihr Häuschen [G]mit sich fort,\n[F]solang die Sonne [C]steht.\n{end_of_verse}\n{start_of_chorus}\n[F]Kriech, [C]kriech, [G]kleine [C]Berta.\n{end_of_chorus}\n'),
  ('00000000-0000-7000-8000-000000000016', 'G', null, E'[G]Guten Morgen, [D]kleiner Knopf,\n[G]wackel einmal [D]mit dem [G]Kopf.\n');
insert into kt_fingergames (entry_id, form) values ('00000000-0000-7000-8000-000000000017', 'finger'), ('00000000-0000-7000-8000-000000000018', 'knee');
insert into kt_finger_lines (entry_id, position, text, movement) values
  ('00000000-0000-7000-8000-000000000017', 0, 'Der erste Frosch hüpft in das Gras,', 'Daumen hochstrecken'),
  ('00000000-0000-7000-8000-000000000017', 1, 'der zweite ruft: Was ist denn das?', 'Zeigefinger dazu'),
  ('00000000-0000-7000-8000-000000000018', 0, 'Die Kutsche rollt zum Tor hinaus,', 'auf den Knien wippen');
insert into kt_books (entry_id, author) values ('00000000-0000-7000-8000-000000000019', 'Pia Beispiel'), ('00000000-0000-7000-8000-000000000020', 'Timo Muster');

-- Three more people for the people pages: one active, one blocked, one invited who has no link any more (a link is a secret nobody can write into a file). Made-up names, no password and no key that anybody could use.
insert into users (id, name, password_hash, totp_secret, totp_confirmed, roles, state) values
  ('00000000-0000-7000-8000-0000000000a1', 'ines', '', '', true, array['member'], 'active'),
  ('00000000-0000-7000-8000-0000000000a2', 'noor', '', '', true, array['viewer'], 'blocked'),
  ('00000000-0000-7000-8000-0000000000a3', 'omar', '', '', false, array['member'], 'invited');

-- Two connected apps for the list of connected apps (CONTRACT-03; the page exists only when the start app runs with --connect-demo): one live, one taken back. Made-up names and addresses; the key hashes are filler no key hashes to.
insert into connected_apps (id, origin, name, return_uri, scopes, key_hash, linked_at, revoked_at) values
  ('00000000-0000-7000-8000-0000000000c1', 'https://calendar.example', 'Calendar', 'https://calendar.example/connect/return', array['demo.read'], 'seed-filler-hash-not-a-key-1', now() - interval '3 days', null),
  ('00000000-0000-7000-8000-0000000000c2', 'https://notes.example', 'Notes', 'https://notes.example/connect/return', array['demo.read'], null, now() - interval '9 days', now() - interval '2 days');

-- What this app is connected to (CONTRACT-03, the asking half; the page /settings/connect): the hub (with the sign-in client and the AI connection its connect made) and another app. Made-up names and addresses; no key (the hub's key is the hub's setting).
insert into app_connections (id, origin, kind, name, base_url, key_sealed, scopes, app_id, signin_issuer, ai_base, linked_at) values
  ('00000000-0000-7000-8000-0000000000d1', 'https://hub.example', 'hub', 'hub.example', 'https://hub.example', null, array['ai', 'signin'], 'app-seed-1', 'https://hub.example', 'https://ai.example', now() - interval '2 days'),
  ('00000000-0000-7000-8000-0000000000d2', 'https://notes.example', 'app', 'notes.example', 'https://notes.example', null, array['notes.read'], 'app-seed-2', null, null, now() - interval '5 hours');

-- Four access tokens for the page of the tokens (1.3): a live one with all rights that was used, a live read-only one made by the administrator for another person, one that has ended, one that was taken back. Made-up names; the hashes are filler no token hashes to.
insert into access_tokens (id, user_id, name, hash, read_only, created_at, created_by, expires_at, last_used_at, revoked_at)
select t.id::uuid, coalesce(t.person_id, u.id), t.name, 'seed-filler-hash-not-a-token-' || t.n, t.read_only, now() - interval '20 days', u.id, now() + t.ends, t.used, t.revoked
from (values
  (1, '00000000-0000-7000-8000-0000000000e1', null::uuid, 'Claude on the laptop, with a name long enough to wrap on a phone', false, interval '70 days', now() - interval '3 hours', null::timestamptz),
  (2, '00000000-0000-7000-8000-0000000000e2', '00000000-0000-7000-8000-0000000000a1'::uuid, 'Reading list sync', true, interval '160 days', null::timestamptz, null::timestamptz),
  (3, '00000000-0000-7000-8000-0000000000e3', null::uuid, 'Old script', false, interval '-2 days', now() - interval '12 days', null::timestamptz),
  (4, '00000000-0000-7000-8000-0000000000e4', null::uuid, 'Test token', true, interval '30 days', null::timestamptz, now() - interval '1 day')
) as t(n, id, person_id, name, read_only, ends, used, revoked)
cross join (select id from users order by created_at limit 1) as u;

-- Notifications of the first person (SHELL-05, decision 399): three apps, one read, a warning and a danger one, a link and one without, one long body, so the page, the centre and the sheet are walked with a list in it. Made-up text.
insert into notifications (user_id, app, kind, title, body, link, level, created_at, read_at)
select u.id, t.app, t.kind, t.title, t.body, t.link, t.level, now() - t.ago, t.read_at
from (select id from users order by created_at limit 1) as u, (values
  ('kita', 'offer.new', 'A new offer', 'Made up for the walkthrough.', '/', 'ok', interval '5 minutes', null::timestamptz),
  ('kita', 'backup.late', 'The backup is late', 'It has not run since yesterday evening; a long line so the row has to wrap on a phone and still reads well.', '/settings', 'warn', interval '3 hours', null),
  ('calendar', 'sync.failed', 'The calendar could not be read', 'The address answered with an error.', 'https://calendar.example/status', 'danger', interval '1 day', null),
  ('notes', 'note.shared', 'A note was shared with you', '', null, 'info', interval '2 days', now() - interval '1 day')
) as t(app, kind, title, body, link, level, ago, read_at);

-- This week of the first person with a theme and lines on most days (one free text, one entry in the circle twice), and one template. Made-up data.
insert into kt_weeks (id, user_id, monday, name, theme_id, title)
select t.id::uuid, u.id, t.monday, t.name, '00000000-0000-7000-8000-000000000103'::uuid, t.title
from (select id from users order by created_at limit 1) u, (values
  ('00000000-0000-7000-8000-000000000201', date_trunc('week', now())::date, null::text, 'Igel und Herbst'),
  ('00000000-0000-7000-8000-000000000202', null::date, 'Herbstwoche mit einem längeren Namen', '')
) as t(id, monday, name, title);
insert into kt_week_items (id, week_id, user_id, day, slot, position, entry_id, text)
select gen_random_uuid(), w.id, w.user_id, t.day, t.slot, t.position, t.entry::uuid, coalesce(e.title, t.words)
from kt_weeks w
cross join (values
  (1, 'circle', 1, '00000000-0000-7000-8000-000000000015', ''), (1, 'circle', 2, '00000000-0000-7000-8000-000000000017', ''), (1, 'offer', 1, '00000000-0000-7000-8000-000000000001', ''),
  (2, 'circle', 1, '00000000-0000-7000-8000-000000000016', ''), (2, 'circle', 2, '00000000-0000-7000-8000-000000000018', ''), (2, 'circle', 3, '00000000-0000-7000-8000-000000000019', ''),
  (2, 'offer', 1, '00000000-0000-7000-8000-000000000004', ''), (2, 'offer', 2, null, 'Spaziergang zum Laubhaufen'),
  (3, 'circle', 1, '00000000-0000-7000-8000-000000000015', ''), (4, 'offer', 1, '00000000-0000-7000-8000-000000000002', ''), (5, 'offer', 1, null, 'Wochenrückblick')
) as t(day, slot, position, entry, words)
left join kt_entries e on e.id = t.entry::uuid;
