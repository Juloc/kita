-- Weeks and week templates. A week is a row with its Monday; a template is the same shape with a name and no date. Theme and title belong to the whole week.
create table kt_weeks (
  id          uuid primary key,
  user_id     uuid not null references users (id) on delete cascade,
  monday      date check (extract(isodow from monday) = 1),
  name        text,
  theme_id    uuid references kt_themes (id) on delete set null,
  title       text not null default '',
  -- every change raises rev; undo holds the state before the last change and the rev it left
  rev         int not null default 0,
  undo        jsonb,
  created_at  timestamptz not null default now(),
  changed_at  timestamptz not null default now(),
  check ((monday is null) <> (name is null)),
  unique (id, user_id)
);
create unique index kt_weeks_monday_idx on kt_weeks (user_id, monday) where monday is not null;
create index kt_weeks_template_idx on kt_weeks (user_id, name) where monday is null;

-- one line of a day: an entry of the person, or a free text. The text of an entry line holds its title, so a week stays readable when the entry is deleted for good.
create table kt_week_items (
  id        uuid primary key,
  week_id   uuid not null,
  user_id   uuid not null,
  day       int not null check (day between 1 and 5),
  slot      text not null check (slot in ('circle', 'offer')),
  position  int not null,
  entry_id  uuid references kt_entries (id) on delete set null,
  text      text not null default '',
  foreign key (week_id, user_id) references kt_weeks (id, user_id) on delete cascade
);
create index kt_week_items_week_idx on kt_week_items (week_id, day, slot, position);
create index kt_week_items_entry_idx on kt_week_items (entry_id) where entry_id is not null;

-- before an entry goes for good (the person's delete, the purge of the bin, a tool), its lines take the title it has then
create function kt_week_items_keep_title() returns trigger language plpgsql as $$
begin
  update kt_week_items set text = old.title where entry_id = old.id and user_id = old.user_id;
  return old;
end
$$;
create trigger kt_entries_keep_title before delete on kt_entries for each row execute function kt_week_items_keep_title();
