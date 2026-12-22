-- A built-in theme has a text key, so each language shows its own word; a theme of the person's own has none and shows its name.
alter table kt_themes add column key text;
update kt_themes set key = case name
  when 'Frühling' then 'spring' when 'Sommer' then 'summer' when 'Herbst' then 'autumn' when 'Winter' then 'winter'
  when 'Begrüßung' then 'greeting' when 'Abschied' then 'farewell' when 'Geburtstag' then 'birthday'
  when 'Wickeln' then 'changing' when 'Schlafen' then 'sleeping' when 'Eingewöhnung' then 'settling' end;
