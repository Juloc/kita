-- The parts of the other three kinds (songs, finger games, books), the ticked material of an offer, the words the search finds and the state an AI change can be taken back to.
create table kt_songs (
  entry_id  uuid primary key references kt_entries (id) on delete cascade,
  song_key  text not null default '',
  capo      int check (capo between 0 and 12),
  chordpro  text not null default ''
);

create table kt_fingergames (
  entry_id  uuid primary key references kt_entries (id) on delete cascade,
  form      text not null check (form in ('finger', 'knee', 'movement'))
);

create table kt_finger_lines (
  entry_id  uuid not null references kt_entries (id) on delete cascade,
  position  int not null,
  text      text not null,
  movement  text not null default '',
  primary key (entry_id, position)
);

create table kt_books (
  entry_id  uuid primary key references kt_entries (id) on delete cascade,
  author    text not null default ''
);

alter table kt_offer_parts add column ready boolean not null default false;

-- words: the words of a song or finger game and the author of a book, without chords, for the search
alter table kt_entries add column words text not null default '';
drop index kt_entries_search_idx;
alter table kt_entries drop column search;
alter table kt_entries add column search tsvector generated always as (to_tsvector('german', title || ' ' || goal || ' ' || notes || ' ' || words)) stored;
-- the same without the notes: what the tools search, so a note can never be found (and so read) by an AI
alter table kt_entries add column search_open tsvector generated always as (to_tsvector('german', title || ' ' || goal || ' ' || words)) stored;
create index kt_entries_search_idx on kt_entries using gin (search);

-- the state before the last change of an AI, for its Undo
alter table kt_entries add column undo_change jsonb, add column undo_favourite boolean, add column undo_material jsonb;
alter table kt_themes add column undo jsonb;
