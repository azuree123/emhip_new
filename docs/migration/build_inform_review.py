"""Builds the client-facing INFORM data review page from a Salesforce Weekly Data Export.

    python3 -I docs/migration/build_inform_review.py <export-folder> <output.html>

The page is one self-contained HTML file: an analysis of the export plus every issue we need the
client to act on, each of which opens the affected records for review (search, sort, CSV download).

The OUTPUT CONTAINS CLIENT PERSONAL AND HEALTH DATA. Write it outside git (docs/migration/review/
is ignored) and send it to the client only over a secure channel. This script holds no data.
"""

import collections
import csv
import datetime as dt
import json
import os
import re
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))  # python3 -I leaves it out
from inform_text import FIX, classify  # noqa: E402

csv.field_size_limit(10**9)

EXPORT, OUT = sys.argv[1], sys.argv[2]
ENCODING = "utf-8"  # Switched to latin-1 below when the export is not UTF-8.


def _detect_encoding():
    raw = open(os.path.join(EXPORT, "In_Form__Action__c.csv"), "rb").read()
    try:
        raw.decode("utf-8")
        return "utf-8"
    except UnicodeDecodeError:
        return "latin-1"


ENCODING = _detect_encoding()


def load(name):
    path = os.path.join(EXPORT, name + ".csv")
    if not os.path.exists(path):
        return []
    with open(path, newline="", encoding=ENCODING, errors="replace") as fh:
        return list(csv.DictReader(line.replace("\0", "") for line in fh))


def d(value):
    """Salesforce date or datetime -> YYYY-MM-DD ('' when blank)."""
    return (value or "")[:10]


C = collections.Counter

# ---------------------------------------------------------------- core objects
record_types = {r["Id"][:15]: r["Name"] for r in load("RecordType")}


def rt(row):
    return record_types.get((row.get("RecordTypeId") or "")[:15], "(none)")


accounts = {r["Id"]: r["Name"] for r in load("Account")}
users = {r["Id"]: r for r in load("User")}


def user_name(uid):
    u = users.get(uid)
    return f"{u['FirstName']} {u['LastName']}".strip() if u else ""


contacts = load("Contact")
by_contact = {c["Id"]: c for c in contacts}


def client_name(cid):
    c = by_contact.get(cid)
    return f"{c['FirstName']} {c['LastName']}".strip() if c else ""


actions = load("In_Form__Action__c")
timelines = load("In_Form__Timeline_Event__c")
sessions = load("In_Form__Session__c")

tl_by_client = collections.defaultdict(list)
for t in timelines:
    tl_by_client[t["In_Form__Client__c"]].append(t)

act_by_client = collections.defaultdict(list)
for a in actions:
    act_by_client[a["In_Form__Client__c"]].append(a)


def programmes(cid):
    return ", ".join(sorted({accounts.get(t["In_Form__Project_Lookup__c"], "?") for t in tl_by_client[cid]}))


def last_action(cid):
    dates = [d(a["In_Form__Start_date_time__c"]) for a in act_by_client[cid] if a["In_Form__Start_date_time__c"]]
    return max(dates) if dates else ""


def client_cols():
    return [{"key": "name", "label": "Client", "sub": "id", "subLabel": "INFORM ID"}]


def client_base(c):
    return {"name": f"{c['FirstName']} {c['LastName']}".strip(), "id": c["Id"]}


all_dates = [d(r.get("CreatedDate")) for r in contacts + actions + timelines + sessions]
data_as_of = max(x for x in all_dates if x)
data_from = min(x for x in all_dates if x)

issues = []

# ---------------------------------------------------------------- 1. lost characters
# Every "?" is classified on its own, from the characters around it, because the export mixes
# genuine question marks with characters ISO-8859-1 could not hold. A UTF-8 re-export restores the
# originals exactly; the proposed fix is what we would apply if a re-export is not possible.
OLD_LOST = re.compile(r"[A-Za-z0-9]\?[A-Za-z]| \? |\?{2,}")
def segments(text, occ, start, end, fixed):
    """Excerpt text[start:end] as [[text, kind|None], ...]; fixed=True renders the proposed fix."""
    segs, pos = [], start
    for s, e, kind in occ:
        if e <= start or s >= end:
            continue
        s, e = max(s, start), min(e, end)
        if s > pos:
            segs.append([text[pos:s], None])
        if not fixed:
            segs.append([text[s:e], "ok" if kind == "genuine" else ("unclear" if kind == "unclear" else "lost")])
        elif kind == "genuine":
            segs.append([text[s:e], None])
        elif kind == "lost":
            segs.append(["⟨lost text⟩", "gone"])
        elif kind == "unclear":
            segs.append([text[s:e], "unclear"])
        else:
            segs.append([FIX[kind][0] * (e - s), "fix"])
        pos = e
    if pos < end:
        segs.append([text[pos:end], None])
    segs = [[t.replace("\r", "").replace("\n", " ⏎ ").replace("\t", " "), k] for t, k in segs]
    if start:
        segs.insert(0, ["…", None])
    if end < len(text):
        segs.append(["…", None])
    return segs


def fix_summary(occ):
    c = C(k for _, _, k in occ)
    if all(k == "genuine" for _, _, k in occ):
        return f"No change: genuine question mark{'s' if c['genuine'] > 1 else ''}"
    restore = [f"{c[k]} × {FIX[k][1]}" for k in ["apostrophe", "dash"] if c[k]]
    if c["open"] + c["close"]:
        restore.append(f"{c['open'] + c['close']} × {FIX['open'][1]}")
    if c["bullet"]:
        restore.append(f"{c['bullet']} × {FIX['bullet'][1]}")
    parts = ["Restore " + ", ".join(restore)] if restore else []
    if c["lost"]:
        parts.append(f"Lost text × {c['lost']} (re-export only)")
    if c["unclear"]:
        parts.append(f"Check by eye × {c['unclear']}")
    if c["genuine"]:
        parts.append(f"Keep {c['genuine']} genuine ?")
    return " · ".join(parts)


lost_rows, kind_totals, all_kinds, genuine_only = [], C(), C(), 0


def add_lost(text, base):
    global genuine_only
    occ = classify(text)
    all_kinds.update(k for _, _, k in occ)
    bad = [o for o in occ if o[2] != "genuine"]
    if not bad and not OLD_LOST.search(text):
        return
    if not bad:
        genuine_only += 1
    kind_totals.update(k for _, _, k in occ)
    focus = (bad or occ)[0]
    start, end = max(0, focus[0] - 70), min(len(text), focus[1] + 70)
    lost_rows.append({**base, "hits": len(bad), "fix": fix_summary(occ),
                      "reffield": " · ".join(x for x in [base["ref"], base["field"]] if x),
                      "excerpt": segments(text, occ, start, end, False),
                      "after": segments(text, occ, start, end, True)})


for c in contacts:
    for field, label in [("FirstName", "First name"), ("LastName", "Last name"), ("Description", "Description"),
                         ("MailingStreet", "Address")]:
        v = c.get(field) or ""
        if "?" in v:
            add_lost(v, {**client_base(c), "where": "Client record", "ref": "", "date": d(c["CreatedDate"]), "field": label})
for a in actions:
    v = a["In_Form__Notes__c"] or ""
    if "?" in v:
        add_lost(v, {"name": client_name(a["In_Form__Client__c"]), "id": a["In_Form__Client__c"],
                     "where": f"{rt(a)} action", "ref": a["Name"], "date": d(a["In_Form__Start_date_time__c"]),
                     "field": "Notes"})
TL_TEXT = ["In_Form__Notes__c", "Summary_of_visit_to_NTA_Hub__c", "What_led_to_seeking_help__c",
           "What_support_do_you_need__c", "Summary_of_hub_services_given__c", "Action_plan_agreed_with_MDT__c"]
for t in timelines:
    for field in TL_TEXT:
        v = t.get(field) or ""
        if "?" in v:
            add_lost(v, {"name": client_name(t["In_Form__Client__c"]), "id": t["In_Form__Client__c"],
                         "where": "Timeline", "ref": t["Name"], "date": d(t["In_Form__Start_date__c"]),
                         "field": field.replace("In_Form__", "").replace("__c", "").replace("_", " ")})
lost_rows.sort(key=lambda r: r["date"], reverse=True)
lost_rows.sort(key=lambda r: r["fix"].startswith("No change"))
needs_fix = len(lost_rows) - genuine_only
bad_total = sum(v for k, v in kind_totals.items() if k != "genuine")

issues.append({
    "id": "encoding", "severity": "action", "title": "Characters lost in the export (shown as “?”)",
    "count": needs_fix, "unit": "records with lost characters",
    "summary": (f"The export was saved in Western European (ISO-8859-1) encoding, so every character that encoding "
                f"cannot hold became “?”: curly apostrophes and quotes, long dashes, bullets, emoji and any non-Latin "
                f"script. We checked every “?” in the notes: {all_kinds['genuine']:,} are genuine question marks "
                f"and are left alone; {bad_total:,} are lost characters, in {needs_fix:,} records. "
                f"{genuine_only:,} more records are listed for completeness but need no change.")
    if ENCODING == "latin-1" else "This export is UTF-8; the rows below are “?” patterns worth a glance.",
    "ask": ("Please re-run the export with Setup → Data Export → Export File Encoding: “Unicode (UTF-8)”, keeping "
            "“Include images, documents and attachments” and “Include Salesforce Files” ticked. That restores "
            "everything exactly. If a re-export isn't possible, we would apply the “Proposed fix” column "
            "automatically; text marked “lost text” can only come back through a re-export. Nothing needs "
            "correcting in INFORM."),
    "legend": [["lost", "lost character"], ["unclear", "unclear, check by eye"], ["ok", "genuine question mark"],
               ["fix", "restored character"], ["gone", "text that can't be restored"]],
    "columns": client_cols() + [
        {"key": "where", "label": "Record", "sub": "reffield", "subLabel": "INFORM ref · field"},
        {"key": "date", "label": "Date"}, {"key": "hits", "label": "Lost", "num": True},
        {"key": "fix", "label": "Proposed fix"},
        {"key": "excerpt", "label": "In the export, then after the proposed fix", "segments": True, "wide": True,
         "pairKey": "after", "pairLabel": "After the proposed fix"}],
    "rows": lost_rows,
    "rollup": [{"label": "All", "query": "", "records": len(lost_rows)}] + [
        {"label": label, "query": q, "records": sum(1 for r in lost_rows if q.lower() in r["fix"].lower())}
        for label, q in [("Apostrophes ’", "apostrophe"), ("Dashes –", "dash"), ("Quotes “”", "quote"),
                         ("Bullets •", "bullet"), ("Lost text", "lost text"), ("Check by eye", "check by eye"),
                         ("No change needed", "No change")]],
})

# ---------------------------------------------------------------- 2. no date of birth
no_dob = [c for c in contacts if not c["Birthdate"]]
issues.append({
    "id": "dob", "severity": "decision", "title": "Clients with no date of birth",
    "count": len(no_dob), "unit": "clients",
    "summary": "EMHIP requires a date of birth on every guest record. These INFORM clients have none.",
    "ask": ("Choose one: (a) we import them with a clearly flagged placeholder date (01/01/1900) and staff correct it "
            "on the guest record, or (b) we leave them out. You can also add the dates in INFORM before the final "
            "export and they will come across."),
    "columns": client_cols() + [
        {"key": "type", "label": "INFORM type"}, {"key": "programmes", "label": "Programme(s)"},
        {"key": "created", "label": "Created"}, {"key": "actions", "label": "Actions", "num": True},
        {"key": "last", "label": "Last action"}],
    "rows": [{**client_base(c), "type": rt(c), "programmes": programmes(c["Id"]), "created": d(c["CreatedDate"]),
              "actions": len(act_by_client[c["Id"]]), "last": last_action(c["Id"])}
             for c in sorted(no_dob, key=lambda c: (c["LastName"].lower(), c["FirstName"].lower()))],
})

# ---------------------------------------------------------------- 3. duplicates
def norm(s):
    return re.sub(r"[^a-z]", "", (s or "").lower())


groups = collections.defaultdict(list)
for c in contacts:
    if c["Birthdate"]:
        groups[(norm(c["FirstName"]), norm(c["LastName"]), c["Birthdate"])].append(c)
dupe_groups = [g for g in groups.values() if len(g) > 1]
dupe_groups.sort(key=lambda g: (g[0]["LastName"].lower(), g[0]["FirstName"].lower()))
dupe_rows = []
for i, g in enumerate(dupe_groups, 1):
    for c in sorted(g, key=lambda c: c["CreatedDate"]):
        dupe_rows.append({"group": i, **client_base(c), "dob": d(c["Birthdate"]), "type": rt(c),
                          "programmes": programmes(c["Id"]), "created": d(c["CreatedDate"]),
                          "phone": c["MobilePhone"] or c["Phone"], "postcode": c["MailingPostalCode"],
                          "actions": len(act_by_client[c["Id"]]), "last": last_action(c["Id"])})
issues.append({
    "id": "duplicates", "severity": "decision", "title": "Possible duplicate clients",
    "count": len(dupe_groups), "unit": f"groups ({len(dupe_rows)} records)",
    "summary": ("These records share the same first name, last name and date of birth. Some may be the same person "
                "registered twice (for example once per programme); some may be genuinely different people."),
    "ask": ("For each group, tell us “merge” (we combine them into one EMHIP guest with all history) or “keep "
            "separate”. Download the CSV and add a column, or merge them in INFORM before the final export."),
    "columns": [{"key": "group", "label": "Group", "num": True}] + client_cols() + [
        {"key": "dob", "label": "Date of birth"}, {"key": "type", "label": "INFORM type"},
        {"key": "programmes", "label": "Programme(s)"}, {"key": "created", "label": "Created"},
        {"key": "phone", "label": "Phone"}, {"key": "postcode", "label": "Postcode"},
        {"key": "actions", "label": "Actions", "num": True}, {"key": "last", "label": "Last action"}],
    "rows": dupe_rows, "groupKey": "group",
})

# ---------------------------------------------------------------- 4. consent
no_consent = [c for c in contacts if not c["In_Form__Consent__c"].startswith("Yes")]
consent_counts = C(c["In_Form__Consent__c"] or "(blank)" for c in contacts)
issues.append({
    "id": "consent", "severity": "decision", "title": "Clients with no consent recorded",
    "count": len(no_consent), "unit": "clients",
    "summary": (f"INFORM's consent field is blank for {consent_counts['(blank)']:,} clients and "
                f"“No - not requested” for {consent_counts.get('No - not requested', 0):,}. EMHIP records whether "
                f"consent was given for every guest."),
    "ask": ("Please check with your Data Protection Officer how these should be migrated, for example under a "
            "different lawful basis or with consent marked “not recorded” for staff to confirm at the next contact."),
    "columns": client_cols() + [
        {"key": "consent", "label": "Consent (INFORM)"}, {"key": "signed", "label": "Consent form signed"},
        {"key": "programmes", "label": "Programme(s)"}, {"key": "created", "label": "Created"},
        {"key": "actions", "label": "Actions", "num": True}, {"key": "last", "label": "Last action"}],
    "rows": [{**client_base(c), "consent": c["In_Form__Consent__c"] or "(blank)",
              "signed": d(c["In_Form__Date_most_recent_consent_form_signed__c"]), "programmes": programmes(c["Id"]),
              "created": d(c["CreatedDate"]), "actions": len(act_by_client[c["Id"]]), "last": last_action(c["Id"])}
             for c in sorted(no_consent, key=lambda c: (c["LastName"].lower(), c["FirstName"].lower()))],
})

# ---------------------------------------------------------------- 5. group attendance
att_by_session = collections.defaultdict(C)
for a in actions:
    if a["In_Form__Session__c"]:
        att_by_session[a["In_Form__Session__c"]][a["In_Form__Attendance__c"] or "(blank)"] += 1
session_rows = []
for s in sorted(sessions, key=lambda s: s["In_Form__Start_date_time__c"], reverse=True):
    cnt = att_by_session[s["Id"]]
    session_rows.append({"ref": s["Name"], "date": d(s["In_Form__Start_date_time__c"]), "type": rt(s),
                         "subject": s["In_Form__Subject__c"],
                         "activity": s["Hub_activity__c"] or s["Activity_type__c"],
                         "programme": accounts.get(s["In_Form__Project__c"], ""),
                         "lead": user_name(s["In_Form__Staff_lead__c"]),
                         "invited": cnt["Invited"], "attended": cnt["Attended"],
                         "dna": cnt["Did not attend"], "blank": cnt["(blank)"]})
group_actions = [a for a in actions if a["In_Form__Session__c"]]
att_total = C(a["In_Form__Attendance__c"] or "(blank)" for a in group_actions)
issues.append({
    "id": "attendance", "severity": "decision", "title": "Group sessions: “Invited” or “Attended”?",
    "count": att_total["Invited"], "unit": f"of {len(group_actions):,} session entries are “Invited”",
    "summary": (f"INFORM has {len(sessions):,} group sessions, events, meetings and drop-ins with "
                f"{len(group_actions):,} client entries. Only {att_total['Attended']:,} are marked “Attended” and "
                f"{att_total['Did not attend']:,} “Did not attend”; {att_total['Invited']:,} are still “Invited”. "
                f"In EMHIP each one becomes an activity contact on the guest's history, so this decides whether "
                f"about {att_total['Invited']:,} contacts are created."),
    "ask": ("Did your team leave entries as “Invited” when the client actually came? Tell us to (a) treat “Invited” "
            "as attended, or (b) import only “Attended”. The table shows each session's counts so you can spot-check "
            "sessions you remember."),
    "columns": [{"key": "ref", "label": "INFORM ref", "mono": True}, {"key": "date", "label": "Date"},
                {"key": "type", "label": "Type"}, {"key": "subject", "label": "Subject", "wide": True},
                {"key": "activity", "label": "Activity"}, {"key": "programme", "label": "Programme"},
                {"key": "lead", "label": "Staff lead"}, {"key": "invited", "label": "Invited", "num": True},
                {"key": "attended", "label": "Attended", "num": True},
                {"key": "dna", "label": "Did not attend", "num": True},
                {"key": "blank", "label": "No status", "num": True}],
    "rows": session_rows,
})

# ---------------------------------------------------------------- 6. programme scope
prog = collections.defaultdict(lambda: {"timelines": 0, "open": 0, "clients": set(), "first": "", "last": ""})
for t in timelines:
    p = prog[accounts.get(t["In_Form__Project_Lookup__c"], "?")]
    p["timelines"] += 1
    p["open"] += 0 if t["In_Form__End_date__c"] else 1
    p["clients"].add(t["In_Form__Client__c"])
    sd = d(t["In_Form__Start_date__c"] or t["CreatedDate"])
    p["first"] = min(p["first"] or sd, sd)
    p["last"] = max(p["last"], sd)
acts_by_prog = C()
tl_project = {t["Id"]: accounts.get(t["In_Form__Project_Lookup__c"], "?") for t in timelines}
for a in actions:
    acts_by_prog[tl_project.get(a["In_Form__Timeline_Event__c"], "?")] += 1
prog_rows = []
for name in accounts.values():
    if name == "In-Form":
        continue
    p = prog.get(name, {"timelines": 0, "open": 0, "clients": set(), "first": "", "last": ""})
    prog_rows.append({"programme": name, "hub": "EMHIP hub" if name.startswith("EMHIP Hub") else "Other programme",
                      "timelines": p["timelines"], "open": p["open"], "clients": len(p["clients"]),
                      "actions": acts_by_prog[name], "first": p["first"], "last": p["last"]})
prog_rows.sort(key=lambda r: -r["timelines"])
other_prog = [r for r in prog_rows if r["hub"] != "EMHIP hub" and r["timelines"]]
issues.append({
    "id": "programmes", "severity": "decision", "title": "Which programmes come across?",
    "count": len(other_prog), "unit": "non-hub programmes with data",
    "summary": ("INFORM holds clients for the four EMHIP hubs and for other programmes (AFA, PHP, Black Minds Matter, "
                "LEAP, HPP, Weight Management). EMHIP Hub 3 has very few records and Hub 4 has none. "
                "Please confirm that's right."),
    "ask": ("Tell us which programmes to migrate, and for each non-hub programme, which EMHIP hub its clients "
            "should belong to."),
    "columns": [{"key": "programme", "label": "INFORM programme / project"}, {"key": "hub", "label": "Kind"},
                {"key": "clients", "label": "Clients", "num": True}, {"key": "timelines", "label": "Timelines", "num": True},
                {"key": "open", "label": "Open timelines", "num": True}, {"key": "actions", "label": "Actions", "num": True},
                {"key": "first", "label": "First"}, {"key": "last", "label": "Latest"}],
    "rows": prog_rows,
})

# ---------------------------------------------------------------- 7. multi-programme clients
multi_rows = []
for cid, tls in tl_by_client.items():
    names = {accounts.get(t["In_Form__Project_Lookup__c"], "?") for t in tls}
    if len(names) < 2:
        continue
    ordered = sorted(tls, key=lambda t: d(t["In_Form__Start_date__c"] or t["CreatedDate"]))
    hubs = [t for t in ordered if accounts.get(t["In_Form__Project_Lookup__c"], "").startswith("EMHIP Hub")]
    c = by_contact[cid]
    multi_rows.append({**client_base(c),
                       "history": " → ".join(f"{accounts.get(t['In_Form__Project_Lookup__c'], '?')} "
                                             f"({d(t['In_Form__Start_date__c'] or t['CreatedDate'])})" for t in ordered),
                       "recent": accounts.get(ordered[-1]["In_Form__Project_Lookup__c"], "?"),
                       "proposed": accounts.get(hubs[-1]["In_Form__Project_Lookup__c"], "") if hubs else "(no hub timeline)"})
multi_rows.sort(key=lambda r: r["name"].lower())
issues.append({
    "id": "multihub", "severity": "decision", "title": "Clients in more than one programme",
    "count": len(multi_rows), "unit": "clients",
    "summary": ("In EMHIP a guest belongs to one hub; their history from every programme comes with them. "
                "These clients have timelines in two or more INFORM programmes."),
    "ask": ("We propose the hub of their most recent EMHIP hub timeline (the “Proposed hub” column). Confirm the rule, "
            "or mark any client who should go elsewhere."),
    "columns": client_cols() + [{"key": "history", "label": "Programme history (start date)", "wide": True},
                                {"key": "recent", "label": "Most recent programme"},
                                {"key": "proposed", "label": "Proposed hub"}],
    "rows": multi_rows,
})

# ---------------------------------------------------------------- 8. staff
created_by = C(a["CreatedById"] for a in actions) + C(t["CreatedById"] for t in timelines)
keyworker = C(t["In_Form__Keyworker__c"] for t in timelines if t["In_Form__Keyworker__c"])
staff_rows = []
for uid, u in users.items():
    if u["UserType"] != "Standard" and not created_by[uid] and not keyworker[uid]:
        continue
    staff_rows.append({"staff": user_name(uid), "title": u["Title"], "email": u["Email"],
                       "active": "Yes" if u["IsActive"] in ("1", "true") else "No",
                       "lastlogin": d(u["LastLoginDate"]), "records": created_by[uid], "keyworker": keyworker[uid]})
staff_rows.sort(key=lambda r: -r["records"])
leavers_with_records = sum(1 for r in staff_rows if r["active"] == "No" and r["records"])
issues.append({
    "id": "staff", "severity": "decision", "title": "Staff who wrote records in INFORM",
    "count": leavers_with_records, "unit": "inactive users who wrote records",
    "summary": ("Every migrated note keeps its original author and date. Authors need an EMHIP staff account to be "
                "linked; people who have left will not have one."),
    "ask": ("Confirm the EMHIP account for each active person. For people who have left, we suggest crediting their "
            "records to an “INFORM (legacy)” account with the original author's name kept in the note."),
    "columns": [{"key": "staff", "label": "INFORM user"}, {"key": "title", "label": "Job title"},
                {"key": "email", "label": "Email"}, {"key": "active", "label": "Active in INFORM"},
                {"key": "lastlogin", "label": "Last login"}, {"key": "records", "label": "Records written", "num": True},
                {"key": "keyworker", "label": "Keyworker on timelines", "num": True}],
    "rows": staff_rows,
})

# ---------------------------------------------------------------- 9. open timelines
cutoff = (dt.date.fromisoformat(data_as_of) - dt.timedelta(days=183)).isoformat()
open_rows = []
for t in timelines:
    if t["In_Form__End_date__c"]:
        continue
    cid = t["In_Form__Client__c"]
    la = last_action(cid)
    open_rows.append({**client_base(by_contact[cid]), "programme": accounts.get(t["In_Form__Project_Lookup__c"], ""),
                      "start": d(t["In_Form__Start_date__c"]), "keyworker": user_name(t["In_Form__Keyworker__c"]),
                      "last": la, "stale": "Yes" if (not la or la < cutoff) else ""})
open_rows.sort(key=lambda r: (r["stale"] != "Yes", r["last"]))
stale = sum(1 for r in open_rows if r["stale"])
issues.append({
    "id": "open", "severity": "check", "title": "Open timelines: who is still active?",
    "count": stale, "unit": f"of {len(open_rows)} open timelines have no action in 6 months",
    "summary": ("Clients with an open INFORM timeline will be Active guests in EMHIP; everyone else comes across as "
                "Inactive with full history. Some open timelines look dormant."),
    "ask": "Close any timelines that should have ended in INFORM before the final export, or mark them in the CSV.",
    "columns": client_cols() + [{"key": "programme", "label": "Programme"}, {"key": "start", "label": "Started"},
                                {"key": "keyworker", "label": "Keyworker"}, {"key": "last", "label": "Last action"},
                                {"key": "stale", "label": "No action in 6 months"}],
    "rows": open_rows,
})

# ---------------------------------------------------------------- 10. records with no EMHIP screen
LEGACY = [
    ("In_Form__Home_Star__c", "Homelessness Outcomes Star (Home Star)", "In_Form__Date__c", "In_Form__Home_Star_Status__c"),
    ("Mental_Health_Assessment__c", "Mental Health Assessment (symptom ratings)", "Date__c", None),
    ("In_Form__Address_History__c", "Address history", "In_Form__Date_moved_in__c", "In_Form__Housing_situation__c"),
    ("In_Form__Outcome__c", "Outcome / milestone", "In_Form__Date__c", "In_Form__Outcome_or_Milestone_area__c"),
    ("In_Form__Friend_Family_Member__c", "Friend / family member", None, "In_Form__Relationship_to_client__c"),
    ("In_Form__CCIA__c", "Compliment / complaint / incident / accident", "In_Form__Date__c", "In_Form__Category__c"),
    ("In_Form__CCIA_Involvement__c", "Complaint / incident involvement", None, "In_Form__Involvement__c"),
    ("Health_Form__c", "Health check form", "Date__c", "Venue__c"),
    ("In_Form__Need_Assessment__c", "Needs assessment", "In_Form__Date__c", "In_Form__Form_status__c"),
    ("In_Form__Safeguarding_Alert_Involvement__c", "Safeguarding involvement", None, "In_Form__Involvement__c"),
    ("In_Form__Safeguarding_Alert__c", "Safeguarding alert", None, "In_Form__Status__c"),
    ("In_Form__Risk_Assessment__c", "Risk assessment", "In_Form__Date__c", "In_Form__Overall_risk_level__c"),
    ("In_Form__Risk_Management_Plan__c", "Risk management plan", "In_Form__Date__c", None),
    ("Webform_Client_Timeline_Related_Data__c", "Web referral form", None, None),
    ("In_Form__Client_Agency_Link__c", "Client ↔ support agency link", "In_Form__Start_date__c", None),
    ("In_Form__Agency__c", "Support agency (directory)", None, "In_Form__Type__c"),
    ("In_Form__Agency_Contact__c", "Support agency contact", None, "In_Form__Type__c"),
    ("In_Form__Family__c", "Family group", None, None),
    ("In_Form__Homelessness_Outcomes_Star__c", "Homelessness Outcomes Star (older form)", "In_Form__Date__c", "In_Form__Form_status__c"),
    ("In_Form__Pathway_Star__c", "Pathway Star", "In_Form__Date__c", None),
    ("In_Form__Family_Star_Early_Years__c", "Family Star (Early Years)", "In_Form__Date__c", None),
    ("In_Form__Income__c", "Income", "In_Form__Start_date__c", "In_Form__Type__c"),
    ("In_Form__Goal__c", "Goal", "In_Form__Due_date__c", None),
    ("In_Form__Client_Alert__c", "Client alert", "In_Form__Date__c", "In_Form__Type__c"),
]
agency_names = {r["Id"]: r["Name"] for r in load("In_Form__Agency__c")}
legacy_rows, legacy_summary = [], []
for obj, label, date_col, detail_col in LEGACY:
    rows = load(obj)
    if not rows:
        continue
    client_col = next((k for k in rows[0] if k.endswith("Client__c")
                       and sum(1 for r in rows if (r[k] or "").startswith("003")) > 0), None)
    clients_hit = set()
    for r in rows:
        cid = r.get(client_col, "") if client_col else ""
        if cid:
            clients_hit.add(cid)
        detail = r.get(detail_col, "") if detail_col else ""
        if obj == "In_Form__Client_Agency_Link__c":
            detail = agency_names.get(r["In_Form__Agency__c"], "")
        if obj == "In_Form__CCIA__c":
            detail = " · ".join(x for x in [rt(r), r["In_Form__Category__c"], r["Status__c"]] if x)
        shown = client_name(cid) if cid else "(not linked to a client)"
        legacy_rows.append({"kind": label, "ref": r.get("Name", ""), "name": shown, "id": cid,
                            "date": d(r.get(date_col) if date_col else "") or d(r["CreatedDate"]), "detail": detail})
    legacy_summary.append({"label": label, "query": label, "records": len(rows), "clients": len(clients_hit)})
issues.append({
    "id": "legacy", "severity": "decision", "title": "INFORM records with no matching EMHIP screen",
    "count": len(legacy_rows), "unit": f"records across {len(legacy_summary)} INFORM forms",
    "summary": ("EMHIP has no screen for these INFORM forms. This also covers the health-check fields on PHP "
                "timelines (BMI, blood pressure and so on)."),
    "ask": ("We recommend a read-only “INFORM history” PDF per guest, attached to their Documents, so nothing is lost "
            "and staff can still read it. If you need any of these as working EMHIP screens, tell us which and we "
            "will scope them separately. Use the “Filter by form” buttons to look at one form at a time."),
    "columns": [{"key": "kind", "label": "INFORM form"}, {"key": "ref", "label": "INFORM ref", "mono": True},
                {"key": "name", "label": "Client"}, {"key": "id", "label": "INFORM ID", "mono": True},
                {"key": "date", "label": "Date"}, {"key": "detail", "label": "Detail"}],
    "rows": legacy_rows,
    "rollup": [{"label": "All", "query": "", "records": len(legacy_rows)}] + legacy_summary,
})

# ---------------------------------------------------------------- 10b. records with no client
by_name = collections.defaultdict(list)
for c in contacts:
    by_name[(norm(c["FirstName"]), norm(c["LastName"]))].append(c)
orphan_rows = []
for r in load("In_Form__Home_Star__c"):
    if not r["In_Form__Client__c"] and not r["In_Form__Timeline_Event__c"]:
        orphan_rows.append({"kind": "Homelessness Outcomes Star", "ref": r["Name"], "onform": "",
                            "created": d(r["CreatedDate"]), "date": d(r["In_Form__Date__c"]), "match": "", "id": ""})
for r in load("Webform_Client_Timeline_Related_Data__c"):
    if r.get("Client__c"):
        continue
    nm = f"{r.get('First_name__c', '')} {r.get('Last_name__c', '')}".strip()
    hits = by_name.get((norm(r.get("First_name__c")), norm(r.get("Last_name__c"))), [])
    orphan_rows.append({"kind": "Web referral form", "ref": r["Name"], "onform": nm, "created": d(r["CreatedDate"]),
                        "date": d(r.get("Date_of_Referral__c")),
                        "match": ("Yes" if len(hits) == 1 else f"{len(hits)} possible") if hits else "No",
                        "id": hits[0]["Id"] if len(hits) == 1 else ""})
orphan_rows.sort(key=lambda r: (r["kind"] != "Web referral form", r["match"] != "Yes", r["created"]))
hs_orphans = sum(1 for r in orphan_rows if r["kind"] != "Web referral form")
wf_orphans = len(orphan_rows) - hs_orphans
wf_matched = sum(1 for r in orphan_rows if r["kind"] == "Web referral form" and r["match"] == "Yes")
hs_days = sorted({r["created"] for r in orphan_rows if r["kind"] != "Web referral form"})
issues.append({
    "id": "unlinked", "severity": "check", "title": "Records not linked to any client",
    "count": len(orphan_rows), "unit": "records",
    "summary": (f"{hs_orphans} Homelessness Outcomes Stars have no client or timeline, and were all created on "
                f"{', '.join(hs_days)}, before any real client data. We think they are INFORM's sample data. "
                f"{wf_orphans} web referral forms were never linked to a client record; we matched {wf_matched} "
                f"of them to a client by name."),
    "ask": ("Confirm we can ignore the sample Stars. For the web forms, tell us whether to attach each one to the "
            "matched client's INFORM history, or leave them out."),
    "columns": [{"key": "kind", "label": "INFORM form"}, {"key": "ref", "label": "INFORM ref", "mono": True},
                {"key": "onform", "label": "Name on form"}, {"key": "created", "label": "Created"},
                {"key": "date", "label": "Form date"}, {"key": "match", "label": "Matches a client by name"},
                {"key": "id", "label": "Matched INFORM ID", "mono": True}],
    "rows": orphan_rows,
})

# ---------------------------------------------------------------- 11. files
versions = load("ContentVersion")
links = load("ContentDocumentLink")
linked_client = collections.defaultdict(set)
for l in links:
    if l["LinkedEntityId"].startswith("003"):
        linked_client[l["ContentDocumentId"]].add(l["LinkedEntityId"])
latest = [v for v in versions if v["IsLatest"] in ("1", "true")]
unlinked = [v for v in latest if not linked_client[v["ContentDocumentId"]]]
issues.append({
    "id": "files", "severity": "check", "title": "Files not attached to any client",
    "count": len(unlinked), "unit": f"of {len(latest)} files",
    "summary": (f"{len(latest) - len(unlinked)} files are attached to clients and will go to those guests' "
                f"Documents. The ones below sit only in staff or library folders (templates, guides, forms). "
                f"{len(versions) - len(latest)} older versions of files exist; we will bring the latest version only."),
    "ask": "Tell us which of these, if any, should come across (for example as hub-level documents or templates).",
    "columns": [{"key": "title", "label": "File title", "wide": True}, {"key": "type", "label": "Type"},
                {"key": "kb", "label": "Size (KB)", "num": True}, {"key": "created", "label": "Uploaded"},
                {"key": "owner", "label": "Owner"}],
    "rows": [{"title": v["Title"], "type": v["FileType"], "kb": round(int(v["ContentSize"] or 0) / 1024),
              "created": d(v["CreatedDate"]), "owner": user_name(v["OwnerId"])}
             for v in sorted(unlinked, key=lambda v: v["CreatedDate"], reverse=True)],
})

# ---------------------------------------------------------------- 12. free-text values
FREE = [("Contact", "Registered_with_a_GP__c", "Client: Registered with a GP"),
        ("Contact", "In_Form__Gender_HL__c", "Client: Gender"),
        ("Contact", "In_Form__Ethnic_origin_HL__c", "Client: Ethnic origin"),
        ("Contact", "In_Form__Preferred_language__c", "Client: Preferred language"),
        ("Timeline", "How_did_you_hear_about_us__c", "Timeline: How did you hear about us"),
        ("Timeline", "In_Form__Source_of_referral_HL__c", "Timeline: Source of referral")]
free_rows = []
for src, col, label in FREE:
    rows = contacts if src == "Contact" else timelines
    for value, n in C(r[col] or "(blank)" for r in rows).most_common():
        free_rows.append({"field": label, "value": value, "count": n})
issues.append({
    "id": "values", "severity": "check", "title": "Field values we will map to EMHIP lists",
    "count": len(free_rows), "unit": "distinct values across 6 fields",
    "summary": ("Several INFORM fields hold free text or values that differ from EMHIP's dropdown lists. For example, "
                "“Registered with a GP” mixes “yes” with practice names. We will map each value to the nearest "
                "EMHIP option and keep the original text where it doesn't fit."),
    "ask": "Optional: download the CSV and tell us the EMHIP value you want for any you care about.",
    "columns": [{"key": "field", "label": "Field"}, {"key": "value", "label": "Value in INFORM", "wide": True},
                {"key": "count", "label": "Records", "num": True}],
    "rows": free_rows,
})

# ---------------------------------------------------------------- 13. cut-over (info)
latest_by_obj = [
    {"object": "Clients", "latest": max(d(c["CreatedDate"]) for c in contacts)},
    {"object": "Timelines", "latest": max(d(t["CreatedDate"]) for t in timelines)},
    {"object": "Actions", "latest": max(d(a["CreatedDate"]) for a in actions)},
    {"object": "Sessions", "latest": max(d(s["CreatedDate"]) for s in sessions)},
    {"object": "Files", "latest": max(d(v["CreatedDate"]) for v in versions)},
]
issues.append({
    "id": "cutover", "severity": "info", "title": "Records added after this export",
    "count": None, "unit": f"export taken {data_as_of}",
    "summary": (f"This export contains records up to {data_as_of}. INFORM is still in use, so anything added after "
                f"that date is not included."),
    "ask": ("Agree a cut-over date with us. From that date INFORM becomes read-only and you send one final UTF-8 export. "
            "We will do a trial import on this export first, so the final run is quick."),
    "columns": [{"key": "object", "label": "INFORM data"}, {"key": "latest", "label": "Latest record in this export"}],
    "rows": latest_by_obj,
})

# ---------------------------------------------------------------- overview numbers + charts
act_types = C(rt(a) for a in actions)
FIELDS = [("First & last name", lambda c: c["FirstName"] and c["LastName"]),
          ("Date of birth", lambda c: c["Birthdate"]),
          ("Gender", lambda c: c["In_Form__Gender_HL__c"]),
          ("Ethnicity", lambda c: c["In_Form__Ethnic_origin_HL__c"]),
          ("Phone or mobile", lambda c: c["Phone"] or c["MobilePhone"]),
          ("Email", lambda c: c["Email"]),
          ("Consent", lambda c: c["In_Form__Consent__c"]),
          ("Nationality", lambda c: c["In_Form__Primary_nationality__c"]),
          ("Preferred language", lambda c: c["In_Form__Preferred_language__c"]),
          ("Postcode", lambda c: c["MailingPostalCode"]),
          ("GP", lambda c: c["Registered_with_a_GP__c"]),
          ("NHS number", lambda c: c["In_Form__NHS_number__c"])]
completeness = [{"label": f, "value": round(100 * sum(1 for c in contacts if fn(c)) / len(contacts)),
                 "n": sum(1 for c in contacts if fn(c))} for f, fn in FIELDS]

surveys = load("Satisfaction_Survey__c")
mapping = [
    ("Clients", len(contacts), "Guest records and demographics"),
    ("Timelines (referral or stay per programme)", len(timelines), "Registration date, referral details, hub, status"),
    ("Casework actions", act_types["Casework"], "Casework notes"),
    ("Daily log entries", act_types["Daily Log"], "Daily log notes"),
    ("External referrals / signposting", act_types["External Referral"], "Referrals on the guest record"),
    ("Group work, events, meetings, drop-ins", len(group_actions), "Activity and meeting contacts (see “Invited” question)"),
    ("Group sessions", len(sessions), "Activity details on those contacts"),
    ("Satisfaction surveys (DIALOG)", len(surveys), "DIALOG assessments (direct match)"),
    ("Files attached to clients", len(latest) - len(unlinked), "Documents on each guest's record"),
    ("Other INFORM forms", len(legacy_rows), "Read-only INFORM history PDF per guest (proposed)"),
]
not_migrating = [
    ("Salesforce configuration and system tables", "About 1,000 files in the export, none holding client data"),
    ("Field-change history and audit trail", f"{len(load('EntityHistory')) + len(load('FeedTrackedChange')):,} rows; keep this export archived if you ever need it"),
    ("“Daily backup” notifications", f"{len(load('FeedPost')):,} automated Chatter posts"),
    ("Bank-holiday calendar", f"{len(load('In_Form__Closure_Date__c'))} dates used by INFORM for working-day maths"),
]

page = {
    "generated": dt.date.today().isoformat(), "exportId": os.path.basename(os.path.normpath(EXPORT)),
    "dataFrom": data_from, "dataAsOf": data_as_of, "encoding": ENCODING,
    "tiles": [{"label": "Clients", "value": len(contacts)}, {"label": "Timelines", "value": len(timelines)},
              {"label": "Actions & notes", "value": len(actions)}, {"label": "Group sessions", "value": len(sessions)},
              {"label": "Files", "value": len(latest), "sub": f"{sum(int(v['ContentSize'] or 0) for v in latest) // 1048576} MB"},
              {"label": "INFORM users", "value": len([u for u in users.values() if u['UserType'] == 'Standard'])}],
    "charts": [
        {"title": "Timelines by programme", "unit": "timelines",
         "bars": [{"label": r["programme"], "value": r["timelines"]} for r in prog_rows]},
        {"title": "Actions by type", "unit": "actions",
         "bars": [{"label": k, "value": v} for k, v in act_types.most_common()]},
        {"title": "Client fields filled in", "unit": "%", "max": 100,
         "bars": [{"label": f["label"], "value": f["value"], "note": f"{f['n']:,} of {len(contacts):,} clients"}
                  for f in completeness]},
    ],
    "mapping": [{"what": a, "count": b, "to": c} for a, b, c in mapping],
    "notMigrating": [{"what": a, "note": b} for a, b in not_migrating],
    "issues": issues,
}

template = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "inform_review_template.html"),
                encoding="utf-8").read()
payload = json.dumps(page, ensure_ascii=False, separators=(",", ":")).replace("</", "<\\/")
os.makedirs(os.path.dirname(os.path.abspath(OUT)), exist_ok=True)
with open(OUT, "w", encoding="utf-8") as fh:
    fh.write(template.replace("/*__DATA__*/null", payload))
print(f"wrote {OUT}: {os.path.getsize(OUT) // 1024} KB, {len(issues)} issues, encoding={ENCODING}")
for i in issues:
    print(f"  {i['severity']:8s} {i['id']:11s} count={i['count']} rows={len(i['rows'])}")
