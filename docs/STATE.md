# kita: state (2026-12-13, 23:00)

**Phase:** building. The owner said yes on 13 Dec (through the coordinator). Repository made from base 2.0.1-dev.9 (`new-app.sh --pre`), private on GitHub, branches `main` and `dev`.

- `docs/PLAN.md`: purpose, data, base parts, base gaps, the owner's answers, the comparable apps and the 9 chosen features, 8 slices.
- Mockups: `docs/mockup/*.html` (the app's `base/` copy of `tokens.css` + `kit.css`, own `mockup.css`, made by `docs/mockup/make.py`); pictures `docs/mockup-*-phone.png` and `-wide.png` once rendered through devq.
- Rules: full check through devq before every merge into `dev`; at most 2 builders; no release, deploy or new package without the owner.
- Next: slice 1 (app frame, themes, entries table), then slice 2. Base slices A1 (audio) and A2 (print) to the base chief.
