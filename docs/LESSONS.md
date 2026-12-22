# Lessons

What went wrong in this app, so it happens once (DOC-06). Three lines each: what happened, why, what prevents it now. Read this and `base/LESSONS.md` before work. Nothing private (SEC-06).

- **A seed with two statements failed the budget test** (13 Dec): `budget-seed.sql` had two inserts with `$1`, and Npgsql runs a parameterised seed as one prepared statement. Why: the start app's seed had one statement. Now: a seed with `$1` is one statement (a CTE for the rows the next insert needs).
- **`git diff dev` is ambiguous in an app** (13 Dec): the folder `dev/` (screenshots.sh) has the same name as the branch `dev`. Now: write `git diff dev --` or `refs/heads/dev`; the base template could rename the folder.
