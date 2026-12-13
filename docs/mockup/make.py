#!/usr/bin/env python3
"""Writes the kita mockups (plan only, no app code): base tokens.css + kit.css, own mockup.css.
Run: python3 make.py  (writes 1-sammlung.html .. 6-ideen.html beside this file).
All texts are made up; no song or finger game of others."""
import os, re

HERE = os.path.dirname(os.path.abspath(__file__))
KIT = "../../base/src/Base.Ui/Kit"
ICONS = open(os.path.join(HERE, KIT, "icons.svg"), encoding="utf-8").read()


def ic(name, cls=""):
    c = f"icon {cls}".strip()
    return f'<svg class="{c}" aria-hidden="true"><use href="#{name}"></use></svg>'


KINDS = {  # kind: (label, icon, colour)
    "offer": ("Angebot", "spark", 2),
    "song": ("Lied", "music", 4),
    "finger": ("Fingerspiel", "child", 6),
}

NAV = [("sammlung", "Sammlung", "book"), ("woche", "Woche", "calendar"), ("ideen", "Ideen", "spark")]


def shell(title, current, main):
    side = "".join(
        f'<a class="nav-item" href="#"{" aria-current=page" if k == current else ""}>{ic(i)}<span>{t}</span></a>'
        for k, t, i in NAV)
    tabs = "".join(
        f'<a class="tab" href="#"{" aria-current=page" if k == current else ""}><span class="tab-pill">{ic(i)}</span><span>{t}</span></a>'
        for k, t, i in NAV)
    body = f'''<div class="shell">
<aside class="side"><a class="brand" href="#"><span class="btile">{ic("child")}</span><b>Kita</b></a>
<nav class="nav">{side}</nav>
<nav class="nav nav-foot"><a class="nav-item" href="#">{ic("sliders")}<span>Einstellungen</span></a>
<a class="person" href="#"><span class="avatar">M</span><span class="person-name">Mia Beispiel</span></a></nav></aside>
<div class="shell-body"><header class="shell-head"><a class="head-brand" href="#"><span class="btile">{ic("child")}</span><span>Kita</span></a><span class="grow"></span><a class="person-button" href="#"><span class="avatar">M</span></a></header>
<main class="shell-main" id="main"><div class="page">
{main}
</div></main></div>
<div class="pill"><nav class="shell-tabs"><div class="tabs-scroll">{tabs}</div></nav><div class="pill-act"><a class="btn pill-add" href="#">{ic("plus")}</a></div></div>
</div>'''
    used = sorted(set(re.findall(r'href="#([a-z0-9-]+)"', body)))
    syms = []
    for u in used:
        m = re.search(rf'<symbol id="{u}" .*?</symbol>', ICONS, re.S)
        if m:
            syms.append(m.group(0))
    return f'''<!doctype html><html lang="de" data-scheme="light"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>{title}</title>
<link rel="stylesheet" href="{KIT}/tokens.css"><link rel="stylesheet" href="{KIT}/kit.css"><link rel="stylesheet" href="mockup.css">
</head><body><svg xmlns="http://www.w3.org/2000/svg" style="display:none">{"".join(syms)}</svg>{body}</body></html>
'''


def head(title, sub, actions="", back=False):
    b = f'<a class="btn ghost icon-only page-back" href="#">{ic("left")}</a>' if back else ""
    a = f'<div class="page-actions">{actions}</div>' if actions else ""
    return f'<div class="page-head">{b}<div class="page-head-text"><h1 class="page-title">{title}</h1><p class="page-sub">{sub}</p></div>{a}</div>'


def btn(text, icon, kind="outline", extra=""):
    return f'<a class="btn {kind} {extra}" href="#">{ic(icon)}{text}</a>'


def kindbadge(kind):
    t, i, c = KINDS[kind]
    return f'<span class="badge cat-{c} cat-soft">{ic(i)}{t}</span>'


# 1 Sammlung -----------------------------------------------------------------
ENTRIES = [
    ("song", "Hallo, ihr Sonnenkinder", "Begrüßung · ab 2 J.", "Morgenkreis", True),
    ("finger", "Der Igel und das Laub", "5 Zeilen · ab 2 J.", "Herbst", True),
    ("offer", "Kastanien zählen und sortieren", "20 Min · 3–6 J.", "Herbst", False),
    ("song", "Das Herbstwind-Lied", "C-Dur · ab 3 J.", "Herbst", False),
    ("offer", "Blätterregen-Tanz", "15 Min · 2–6 J.", "Bewegung", True),
    ("finger", "Zehn Finger wachen auf", "6 Zeilen · ab 2 J.", "Morgenkreis", False),
    ("offer", "Igel aus Knete", "30 Min · 3–6 J.", "Herbst", False),
    ("finger", "Regentropfen-Klatschspiel", "4 Zeilen · ab 3 J.", "Wetter", False),
    ("offer", "Fühlsäckchen Herbstschätze", "15 Min · 1–3 J.", "Sinne", False),
    ("song", "Kleine Laterne, geh voran", "G-Dur · ab 3 J.", "St. Martin", True),
    ("offer", "Laternen aus Butterbrotpapier", "40 Min · 4–6 J.", "St. Martin", False),
    ("song", "Schneeflocken-Lied", "F-Dur · ab 2 J.", "Winter", False),
]


def card(e):
    kind, t, meta, theme, fav = e
    label, icon, col = KINDS[kind]
    f = f'<span class="ec-fav">{ic("heart-filled")}</span>' if fav else ""
    return f'''<a class="ec" href="#"><span class="ec-top cat-{col} cat-soft">{ic(icon)}<span class="ec-kind">{label}</span>{f}</span>
<span class="ec-body"><span class="ec-t">{t}</span><span class="ec-m">{meta}</span><span class="ec-foot"><span class="badge tertiary">{ic("tag")}{theme}</span></span></span></a>'''


chips = ["Alle Themen", "Herbst", "Winter", "Frühling", "Sommer", "Morgenkreis", "St. Martin", "Igel", "Wetter", "Lieblinge"]
chiprow = "".join(f'<a class="chip{" on" if i == 1 else ""}" href="#">{c}</a>' for i, c in enumerate(chips))
kindseg = '<div class="seg kseg" role="group"><a class="on" href="#">Alle</a><a href="#">Angebote</a><a href="#">Lieder</a><a href="#">Fingerspiele</a></div>'
week = f'''<a class="wk-now card" href="#"><span class="dot cat-4 cat-soft">{ic("calendar")}</span><span class="g"><b>Diese Woche: Igel und Herbst</b><span class="muted small">Heute Morgenkreis: Hallo, ihr Sonnenkinder · Der Igel und das Laub</span></span>{ic("right", "chev")}</a>'''
p1 = head("Sammlung", "Herbst: 23 von 64 Einträgen",
          f'<span class="wide-only acts">{btn("Neu", "plus", "go")}</span>') + week + f'''
<form class="search-row"><label class="search-box">{ic("search")}<input class="input" placeholder="Suchen: Titel, Liedzeile, Material"></label></form>
<div class="chips swipe fchips">{chiprow}</div>
{kindseg}
<div class="egrid">{"".join(card(e) for e in ENTRIES)}</div>'''

# 2 Angebot -------------------------------------------------------------------
material = [("Kastanien (ca. 60)", True), ("5 Schalen", True), ("Würfel mit Punkten", False), ("Tuch zum Abdecken", True), ("Bildkarten Zahlen 1–6", False)]
steps = [
    ("Ankommen", "Die Kinder sitzen im Kreis. Unter dem Tuch liegt etwas: Wer fühlt, was es ist?"),
    ("Entdecken", "Jedes Kind nimmt eine Hand voll Kastanien. Wir schauen: groß, klein, glatt, mit Schale?"),
    ("Sortieren", "Gemeinsam in Schalen sortieren: nach Größe oder Farbe. Die Kinder entscheiden."),
    ("Zählen", "Reihum würfeln und so viele Kastanien in die Mitte legen. Wer zählt mit?"),
    ("Abschluss", "Alle Kastanien zurück in den Korb. Kurze Runde: Was hat dir gefallen?"),
]
mat = "".join(f'<li class="mat{" on" if d else ""}"><span class="tick">{ic("check") if d else ""}</span>{t}</li>' for t, d in material)
st = "".join(f'<li><span class="sn">{i + 1}</span><div><b>{h}</b><p>{t}</p></div></li>' for i, (h, t) in enumerate(steps))
p2 = head("Kastanien zählen und sortieren", "Angebot · Herbst · zuletzt am 4. Nov",
          f'<a class="btn ghost icon-only" href="#">{ic("heart-filled")}</a><a class="btn ghost icon-only" href="#">{ic("edit")}</a>', back=True) + f'''
<div class="o-top">
<div class="card o-facts"><div class="kv4"><span>{ic("child")}<b>3–6 J.</b><small>Alter</small></span><span>{ic("clock")}<b>20 Min</b><small>Dauer</small></span><span>{ic("user")}<b>4–6</b><small>Kinder</small></span><span>{ic("home")}<b>Gruppenraum</b><small>Ort</small></span></div>
<div class="goal"><span class="ct">Ziel</span><p>Mengen erfassen und vergleichen, Zahlen bis 6 kennenlernen, Feinmotorik beim Greifen üben.</p></div>
<div class="o-cta">{btn("In die Woche", "calendar", "go", "wide")}{btn("Drucken", "file", "outline", "wide")}{btn("Teilen", "share", "outline", "wide")}</div></div>
<div class="o-photos"><span class="ph cat-2 cat-soft">{ic("image")}</span><span class="ph cat-5 cat-soft">{ic("image")}</span><a class="ph add-ph" href="#">{ic("plus")}<span>Foto</span></a></div>
</div>
<div class="o-cols">
<section class="card"><div class="card-head"><h2 class="ct">Material</h2><span class="muted small">3 von 5 bereit</span></div><ul class="mats">{mat}</ul></section>
<section class="card"><div class="card-head"><h2 class="ct">Ablauf</h2></div><ol class="steps">{st}</ol>
<div class="notes">{ic("info")}<p>Für die Kleinen nur bis 3 zählen. Kastanien nicht in den Mund: immer dabeibleiben.</p></div></section>
</div>'''

# 3 Lied ------------------------------------------------------------------------
SONG = [
    ("Strophe 1", ["[C]Der Wind, der [F]weht durchs [C]Blätter[G]haus,", "er [C]pustet alle [F]Lichter [G]aus,", "die [C]Äste wiegen [F]hin und [C]her,", "der [F]Herbst ist [G]da, wir [C]freun uns sehr."]),
    ("Refrain", ["[F]Huii, [C]huii, [G]wir drehn uns [C]mit,", "[F]Huii, [C]huii, [G]ein Schritt, ein [C]Schritt."]),
    ("Strophe 2", ["[C]Die Blätter [F]tanzen [C]rot und [G]gelb,", "sie [C]fliegen übers [F]weite [G]Feld,", "und [C]fällt ein Blatt auf [F]deine [C]Hand,", "dann [F]reist es [G]mit durchs [C]ganze Land."]),
]


def chordline(line):
    parts = re.split(r"\[([^\]]+)\]", line)
    out = []
    if parts[0]:
        out.append(f'<span class="cw"><i>&nbsp;</i>{parts[0]}</span>')
    for i in range(1, len(parts), 2):
        out.append(f'<span class="cw"><i>{parts[i]}</i>{parts[i + 1] or "&nbsp;"}</span>')
    return f'<div class="cl">{"".join(out)}</div>'


verses = "".join(f'<div class="verse{" chorus" if n == "Refrain" else ""}"><span class="vn">{n}</span>{"".join(chordline(l) for l in ls)}</div>' for n, ls in SONG)
p3 = head("Das Herbstwind-Lied", "Lied · Herbst · ab 3 J.",
          f'<a class="btn ghost icon-only" href="#">{ic("heart")}</a><a class="btn ghost icon-only" href="#">{ic("edit")}</a>', back=True) + f'''
<div class="s-top">
<div class="card s-play"><a class="play" href="#">{ic("play-filled")}</a><span class="g"><b>Meine Aufnahme</b><span class="bar"><span style="width:34%"></span></span><span class="muted small">0:35 / 1:42</span></span></div>
<div class="card s-facts"><div class="kv4"><span>{ic("music")}<b>C-Dur</b><small>Tonart</small></span><span>{ic("sliders")}<b>kein</b><small>Kapo</small></span><span>{ic("list")}<b>2 + R</b><small>Strophen</small></span></div>
<div class="seg" role="group"><a class="on" href="#">Mit Akkorden</a><a href="#">Nur Text</a></div></div>
<div class="s-cta">{btn("Singen", "play", "go", "wide")}{btn("Drucken", "file", "outline", "wide")}</div>
</div>
<section class="card song">{verses}
<div class="notes">{ic("child")}<p>Bewegung: beim Refrain im Kreis drehen, bei „ein Schritt“ in die Mitte stampfen.</p></div></section>'''

# 4 Fingerspiel -------------------------------------------------------------------
FG = [
    ("Ein Igel schläft im Blätterhaus,", "Eine Hand zur Faust, die andere deckt sie zu.", True),
    ("er rollt sich rund und klein.", "Faust fest drücken, leicht wiegen.", False),
    ("Da kitzelt ihn ein Sonnenstrahl,", "Finger der freien Hand krabbeln über die Faust.", True),
    ("er streckt die Nase raus.", "Den Daumen aus der Faust schieben.", False),
    ("„Noch nicht!“, sagt er und schläft schnell ein.", "Daumen zurück, flüstern, Hand zudecken.", True),
]
rows = "".join(f'''<li class="fl"><span class="fn">{i + 1}</span><span class="ft">{t}</span><span class="fm">{ic("child")}{m}</span>{f'<span class="fph cat-6 cat-soft">{ic("image")}</span>' if p else '<span class="fph none"></span>'}</li>''' for i, (t, m, p) in enumerate(FG))
p4 = head("Der Igel und das Laub", "Fingerspiel · Herbst · ab 2 J. · 2 Min",
          f'<a class="btn ghost icon-only" href="#">{ic("heart-filled")}</a><a class="btn ghost icon-only" href="#">{ic("edit")}</a>', back=True) + f'''
<div class="f-cta">{btn("Vorführen", "play", "go")}{btn("In die Woche", "calendar")}{btn("Drucken", "file")}{btn("Teilen", "share")}</div>
<section class="card flush"><div class="fhead wide-only"><span></span><span class="ct">Text</span><span class="ct">Bewegung</span><span class="ct">Foto</span></div><ol class="flines">{rows}</ol></section>
<div class="notes">{ic("info")}<p>Langsam sprechen, beim letzten Satz immer leiser werden. Danach Ruhe für das Angebot.</p></div>'''

# 5 Woche ---------------------------------------------------------------------------
DAYS = [
    ("Mo", "16", False, [("song", "Hallo, ihr Sonnenkinder"), ("finger", "Zehn Finger wachen auf")], [("offer", "Fühlsäckchen Herbstschätze")]),
    ("Di", "17", True, [("song", "Das Herbstwind-Lied"), ("finger", "Der Igel und das Laub")], [("offer", "Kastanien zählen und sortieren")]),
    ("Mi", "18", False, [("song", "Hallo, ihr Sonnenkinder"), ("finger", "Der Igel und das Laub")], [("offer", "Blätterregen-Tanz"), ("free", "Spaziergang: Igelhaus suchen")]),
    ("Do", "19", False, [("song", "Das Herbstwind-Lied"), ("finger", "Regentropfen-Klatschspiel")], [("offer", "Igel aus Knete")]),
    ("Fr", "20", False, [("song", "Hallo, ihr Sonnenkinder"), ("finger", "Zehn Finger wachen auf")], [("free", "Wochenrückblick mit Fotos")]),
]


def item(kind, t):
    if kind == "free":
        return f'<a class="wi" href="#"><span class="mdot neutral">{ic("edit")}</span><span class="g"><span class="mk">Notiz</span><span class="mt">{t}</span></span></a>'
    label, icon, col = KINDS[kind]
    return f'<a class="wi" href="#"><span class="mdot cat-{col} cat-soft">{ic(icon)}</span><span class="g"><span class="mk">{label}</span><span class="mt">{t}</span></span></a>'


days = ""
for d, n, today, circle, offers in DAYS:
    days += f'''<div class="day{" today" if today else ""}"><div class="dh">{d} <b>{n}</b></div>
<div class="slot"><span class="sl">{ic("sun")}Morgenkreis</span>{"".join(item(k, t) for k, t in circle)}</div>
<div class="slot"><span class="sl">{ic("spark")}Angebote</span>{"".join(item(k, t) for k, t in offers)}<a class="add" href="#">{ic("plus")}Hinzufügen</a></div></div>'''
p5 = head("Woche 47", "16.–20. November",
          f'{btn("Drucken", "file")}<a class="btn ghost icon-only" href="#">{ic("more")}</a>') + f'''
<div class="wk-bar"><a class="btn ghost icon-only" href="#">{ic("left")}</a><div class="card wk-theme"><span class="dot cat-4 cat-soft">{ic("tag")}</span><span class="g"><span class="muted small">Thema der Woche</span><b>Igel und Herbst</b></span><a class="btn sm quiet" href="#">{ic("edit")}Ändern</a></div><a class="btn ghost icon-only" href="#">{ic("right")}</a></div>
<div class="wgrid">{days}</div>
<div class="wk-foot">{btn("Als Vorlage speichern", "copy")}{btn("Aus Vorlage füllen", "folder")}{btn("Ideen für dieses Thema", "spark", "quiet")}</div>'''

# 6 Ideen -------------------------------------------------------------------------------
IDEAS = [
    ("Igel-Parcours", "Bewegung", "20 Min", "Die Kinder krabbeln als Igel durch einen Parcours aus Kissen und Tüchern und sammeln „Futter“ (Bälle).", "Kissen, Tücher, Bälle, Korb"),
    ("Igelspuren im Sand", "Sinne", "15 Min", "Mit Zahnstochern und Tannenzapfen Spuren in eine Sandschale drücken; wer findet die Igelspur?", "Sandschale, Tannenzapfen, Zahnstocher"),
    ("Igel-Haus bauen", "Natur", "30 Min", "Draußen gemeinsam einen Laubhaufen als Unterschlupf schichten; darüber reden, warum Igel Ruhe brauchen.", "Laub, Rechen, Eimer"),
]
ideas = "".join(f'''<section class="card idea"><div class="card-head"><span class="dot cat-2 cat-soft">{ic("spark")}</span><b class="grow it">{t}</b><span class="badge tertiary">{k}</span><span class="badge accent">KI-Entwurf</span></div>
<p>{d}</p><div class="im"><span>{ic("clock")}{dur}</span><span>{ic("clipboard")}{m}</span></div>
<div class="acts">{btn("Übernehmen", "check", "go", "sm")}{btn("Verwerfen", "x", "quiet", "sm")}</div></section>''' for t, k, dur, d, m in IDEAS)
p6 = head("Ideen", "Vorschläge zu einem Thema, du entscheidest") + f'''
<div class="i-cols"><section class="card i-form"><div class="field"><label>Thema</label><input class="input" value="Igel"></div>
<div class="field"><label>Alter</label></div><div class="seg" role="group"><a href="#">U3</a><a class="on" href="#">3–4 J.</a><a href="#">5–6 J.</a></div>
<div class="field"><label>Art</label></div><div class="chips"><a class="chip on" href="#">Angebot</a><a class="chip on" href="#">Bewegung</a><a class="chip" href="#">Kreativ</a><a class="chip" href="#">Liedtext</a><a class="chip" href="#">Fingerspiel</a></div>
{btn("Ideen holen", "spark", "go", "wide")}
<div class="notice">{ic("info")}<span>Auf Wunsch schreibt die KI auch einen Liedtext oder ein Fingerspiel. Alles kommt als KI-Entwurf und wird erst gespeichert, wenn du es geprüft hast.</span></div></section>
<div class="i-list"><div class="i-h"><span class="ct">3 Vorschläge zu „Igel“</span>{btn("Neue Vorschläge", "refresh", "quiet", "sm")}</div>{ideas}</div></div>'''

PAGES = [("1-sammlung", "Sammlung", "sammlung", p1), ("2-angebot", "Angebot", "sammlung", p2), ("3-lied", "Lied", "sammlung", p3),
         ("4-fingerspiel", "Fingerspiel", "sammlung", p4), ("5-woche", "Woche", "woche", p5), ("6-ideen", "Ideen", "ideen", p6)]
for f, t, cur, m in PAGES:
    open(os.path.join(HERE, f + ".html"), "w", encoding="utf-8").write(shell(t, cur, m))
print("written", len(PAGES))
