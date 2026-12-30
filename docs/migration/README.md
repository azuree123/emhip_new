# Moving INFORM data to EMHIP

Three steps: prepare a package from the INFORM export, check it, load it. The package holds client health
data: keep it in `docs/migration/review/` (git ignores it) and share it only over a secure channel.

## Decisions

| No. | Question | What the import does | Status |
|---|---|---|---|
| 1 | Lost characters ("?") | Repairs them when the export is not UTF-8 | UTF-8 re-export still to do |
| 2 | No date of birth | Leaves it blank; listed under Data quality for staff to fill in | RM chose a placeholder, Darren asked for blank; built as blank |
| 3 | Duplicates | Keeps them separate and lists them on the INFORM Review page, where a manager merges them or keeps them separate | Reviewed in EMHIP |
| 4 | No consent | "Not recorded"; staff confirm on the Demographics tab | Agreed for now; DPO advice pending |
| 5 | "Invited" to a session | On hold: 7,470 entries, plus 15 with no status | RM said treat as attended; Darren is checking with staff |
| 6 | Programmes and hubs | Everyone joins the one hub; programme names are kept in a pinned note and the history PDF, with Hubs 3 and 4 shown as Hub 1 | New hub name to be confirmed |
| 7 | More than one programme | Covered by the single hub | Agreed |
| 8 | Staff who left | Credited to "INFORM (legacy)"; each note names its author | Agreed; staff emails needed |
| 9 | Forms with no EMHIP screen | One read-only "INFORM history" PDF per guest | Darren agreed; RM may still ask for screens |
| 10 | Cut-over | INFORM read-only from 1 January 2027 | Check for records added after 15 December 2026 |
| 11 | Open but no recent activity | Imported as Active; EMHIP moves them to Inactive after 90 days without activity | List to be reviewed |
| 12 | Records with no client (web forms, safeguarding, incidents) | Listed on the INFORM Review page to attach to a guest or leave out | Reviewed in EMHIP |
| 13–14 | Spare files, wording | Files left out; values mapped to the nearest EMHIP option | Not answered; our suggestion applied |

## 1. Prepare

```bash
python3 -m venv .venv && .venv/bin/pip install "reportlab<4" openpyxl
.venv/bin/python docs/migration/prepare_inform_package.py <export-folder> docs/migration/review/package
```

- `--invited attended` or `--invited skip` once question 5 is settled.
- `--duplicates all`, or a CSV of the reviewed "Duplicates" sheet (delete the two rows above the headings first).

It writes `report.md` (counts only), `review_lists.xlsx` (the same lists as a workbook) and the package itself.

## 2. Check

```bash
dotnet run --project tools/Emhip.InformImport -- --package docs/migration/review/package
INFORM_PACKAGE=$PWD/docs/migration/review/package dotnet test tests/Emhip.UnitTests
```

Neither touches a real database.

## 3. Load

Do this on a trial copy of the database first. This was done on 30 December 2026 in
`Emhip_Trial` on the production server: the load took about six minutes and every count matched `report.md`.

Staff keep their name and caseload only if their EMHIP account exists before the load, in the same hub, with the
email address INFORM has for them. In the trial none matched.

1. Deploy the app version that has the `InformReviewItems` database change.
2. Take a backup (`deploy/backup.sh pre-inform`) and stop the workers so nothing runs mid-load.
3. Open an SSH tunnel to SQL Server, set `EMHIP_CONNECTION`, and load into an empty local folder:

   ```bash
   dotnet run --project tools/Emhip.InformImport -- --package docs/migration/review/package --load \
     --documents <empty-folder> --replace-guest-data <database-name>
   ```

   `--replace-guest-data` permanently deletes every guest and their records from that database. Staff, settings,
   lookups, templates and hub documents stay. Leave it out to add to what is there. Loading again
   never repeats or overwrites a guest: it adds new guests, plus any notes that were missing. So a package made later
   with `--invited attended` adds the held-back session entries, also to guests merged in the meantime. Other
   changes to a guest already loaded are not picked up.
4. Copy the folder's contents into the server's document storage, matching the owner of the files already there.
5. Start the workers, then compare the guest list and reports with `report.md`.

## 4. Review in EMHIP

Hub managers and admins see **INFORM Review** in the menu while anything is undecided (`guests.migration.review`).

- **Possible duplicates:** choose the record to keep. Everything on the others moves to it and blanks are filled in.
  A merge cannot be undone. It is refused when both records have clinical details, an initial conversation or a
  CPN initial assessment, or when the record being merged has an open urgent case.
- **Records with no client:** attaching files the record as a text document on the guest. It cannot be undone here.
- "Keep separate" and "Leave out" can be reviewed again.
