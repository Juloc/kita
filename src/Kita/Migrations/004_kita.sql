-- Kita's own tables (slice 1). The start app's example table goes; the people and their sessions come from the accounts' migrations.
drop table if exists sk_items;

-- a person's themes: the four seasons and the rituals, made on first use by the service; the person may add their own later
create table kt_themes (
  id         uuid primary key,
  user_id    uuid not null references users (id) on delete cascade,
  name       text not null,
  season     text check (season in ('spring', 'summer', 'autumn', 'winter')),
  months     int[] not null default '{}',
  colour     int not null default 0 check (colour between 0 and 9),
  is_ritual  boolean not null default false,
  position   int not null default 0
);
create index kt_themes_user_idx on kt_themes (user_id, position);

-- one table for the shared fields of everything a person collects, so search and the collection are one query
create table kt_entries (
  id            uuid primary key,
  user_id       uuid not null references users (id) on delete cascade,
  kind          text not null check (kind in ('offer', 'song', 'fingergame', 'book')),
  title         text not null,
  theme_id      uuid references kt_themes (id) on delete set null,
  age_from      int,
  age_to        int,
  duration_min  int,
  group_size    text not null default '',
  place         text not null default '',
  goal          text not null default '',
  notes         text not null default '',
  favourite     boolean not null default false,
  ai_draft      date,
  areas         text[] not null default '{}',
  created_at    timestamptz not null default now(),
  changed_at    timestamptz not null default now(),
  deleted_at    timestamptz,
  search        tsvector generated always as (to_tsvector('german', title || ' ' || goal || ' ' || notes)) stored
);
create index kt_entries_user_idx on kt_entries (user_id, id desc) where deleted_at is null;
create index kt_entries_theme_idx on kt_entries (user_id, theme_id, id desc) where deleted_at is null;
create index kt_entries_search_idx on kt_entries using gin (search);
create index kt_entries_bin_idx on kt_entries (deleted_at) where deleted_at is not null;

create table kt_offer_parts (
  entry_id  uuid not null references kt_entries (id) on delete cascade,
  kind      text not null check (kind in ('material', 'step')),
  position  int not null,
  title     text not null,
  text      text not null default '',
  primary key (entry_id, kind, position)
);
