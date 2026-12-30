"""Turns an INFORM (Salesforce) Weekly Data Export into the package Emhip.InformImport loads.

    python3 docs/migration/prepare_inform_package.py <export-folder> <package-folder> [options]

      --invited hold|attended|skip   What a session entry still marked "Invited" means (default: hold).
                                     hold leaves them out and counts them, until the client confirms.
      --duplicates none|all|FILE     Which possible duplicates to merge (default: none). FILE is the
                                     "Duplicates" sheet of the review workbook saved as CSV.
      --no-pdf                       Skip the INFORM history PDFs (quick checks only).

Writes package.json, pdf/ and report.md (counts only, no client data), plus review_lists.xlsx for the
client. Needs: pip install "reportlab<4" openpyxl

EVERYTHING EXCEPT report.md IS CLIENT PERSONAL AND HEALTH DATA. Write it under docs/migration/review/,
which git ignores, and share it only over a secure channel.

Decisions applied (client answers, December 2026):
  - no date of birth: left blank for staff to fill in; no placeholder
  - consent missing: "not recorded"
  - every programme moves into the one hub; the original programme stays in the guest's history
  - open INFORM timeline = Active, otherwise Inactive
  - records with no EMHIP screen: one read-only INFORM history PDF per guest
  - INFORM's 191 sample Stars and files not attached to a client are left out
"""

import argparse
import collections
import csv
import datetime as dt
import html
import json
import os
import re
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from inform_text import repair  # noqa: E402

csv.field_size_limit(10**9)
C = collections.Counter

ap = argparse.ArgumentParser()
ap.add_argument("export")
ap.add_argument("package")
ap.add_argument("--invited", choices=["hold", "attended", "skip"], default="hold")
ap.add_argument("--duplicates", default="none")
ap.add_argument("--no-pdf", action="store_true")
args = ap.parse_args()
EXPORT, OUT = os.path.abspath(args.export), os.path.abspath(args.package)

with open(os.path.join(EXPORT, "In_Form__Action__c.csv"), "rb") as fh:
    try:
        fh.read().decode("utf-8")
        ENCODING = "utf-8"
    except UnicodeDecodeError:
        ENCODING = "latin-1"


def fix(value):
    return repair(value) if ENCODING == "latin-1" and "?" in value else value


def load(name):
    path = os.path.join(EXPORT, name + ".csv")
    if not os.path.exists(path):
        return []
    with open(path, newline="", encoding=ENCODING) as fh:
        rows = list(csv.DictReader(line.replace("\0", "") for line in fh))
    return [r for r in rows if r.get("IsDeleted", "0") not in ("1", "true")]


def text(value):
    """Trimmed, repaired plain text, or None. Some INFORM notes are HTML."""
    value = (value or "").strip()
    if re.search(r"<(p|br|div|span|ul|li|b|strong)\b[^>]*>", value, re.I):
        value = re.sub(r"<(br|/p|/div|/li)\b[^>]*>", "\n", value, flags=re.I)
        value = html.unescape(re.sub(r"<[^>]+>", "", value))
    value = fix(value).replace("\r\n", "\n").strip()
    return value or None


def cut(value, limit):
    return value if value is None or len(value) <= limit else value[: limit - 1].rstrip() + "…"


def stamp(value):
    """Salesforce exports date-times in UTC."""
    return value.replace(" ", "T") + "Z" if value else None


def day(value):
    return value[:10] if value else None


NOT_KNOWN = {"did not ask", "not known", "client did not wish to disclose", "not sure", "wcen to supply values",
             "contact in-form support with values"}


def known(value):
    value = text(value)
    return None if value is None or value.lower() in NOT_KNOWN else value


# ------------------------------------------------------------------ value mapping
ETHNICITY = {
    "Black / Black British: Caribbean": "Black Caribbean", "Black / Black British: African": "Black African",
    "Black / Black British: Other": "Black other", "Asian / Asian British: Pakistani": "Pakistani",
    "Asian / Asian British: Indian": "Indian", "Asian / Asian British: Bangladeshi": "Bangladeshi",
    "Asian / Asian British: Chinese": "Chinese", "Asian / Asian British: Other": "Asian other",
    "White: English / Welsh / Scottish / Northern Irish / British": "White British", "White: Irish": "White Irish",
    "Irish": "White Irish", "White: Other": "White other", "Other ethnic group: Arab": "Arab",
    "Other ethnic group: Other": "Other ethnic group", "Mixed / multiple: Other": "Mixed heritage",
    "Mixed / multiple: White & Black Caribbean": "Mixed heritage", "Mixed / multiple: White & Black African": "Mixed heritage",
    "Mixed / multiple: White & Asian": "Mixed heritage", "White and Black African": "Mixed heritage",
    "White and Black Caribbean": "Mixed heritage",
}
COUNTRY = {"England": "United Kingdom", "Northern Ireland": "United Kingdom", "Scotland": "United Kingdom",
           "Wales": "United Kingdom", "Ireland (Republic of)": "Ireland", "Other area / not known - Africa": None}
MARITAL = {"Former / separated civil partnership": "Separated"}
GENDER = {"Genderqueer": "Prefer to self-describe", "Genderfluid": "Prefer to self-describe"}
HOUSING = {
    "Local authority general need tenancy": "Social housing", "HA tenancy": "Social housing",
    "Housing for older people": "Social housing", "Living with family": "Living with family",
    "Supported housing": "Supported accommodation", "Private sector tenancy": "Private rented",
    "Owner occupation - private": "Own home", "Owner occupation - low cost home owner": "Own home",
    "(i) Homeless": "Homeless", "Sofa surfing": "Homeless", "Squat": "Homeless",
    "(ii) Temporary Accommodation": "Temporary accommodation", "Other temporary accommodation": "Temporary accommodation",
    "Bed and breakfast": "Temporary accommodation", "Women's refuge": "Temporary accommodation",
    "Home Office Asylum Support": "Temporary accommodation", "Other": "Other",
}
REFERRAL_SOURCE = {
    "Self": "Self-referral", "GP, hospital or health authority": "GP referral",
    "Community mental health services": "CMHT", "Social Prescribing/PCN": "GP referral",
    "Foodbank": "Community organisation", "Enable": "Community organisation", "Family Action": "Community organisation",
    "Advice agency": "Community organisation",
}
METHOD = {"Phone call": "PhoneCall", "Email": "Email", "Text or instant message": "TextMessage"}
OUTCOME = {
    "Client did not attend / answer the phone": "NoAnswer", "Other parties did not attend / answer the phone": "NoAnswer",
    "Cancelled by client in advance": "Declined", "Cancelled by staff in advance": "Rescheduled", "Other": "Rescheduled",
}
TOPICS = {
    "In_Form__Advocacy__c": "Advocacy", "In_Form__Drug_and_alcohol_misuse__c": "Drug and alcohol misuse",
    "In_Form__Emotional_and_mental_health__c": "Emotional and mental health",
    "In_Form__Managing_money_and_personal_admin__c": "Money and personal admin",
    "In_Form__Managing_tenancy_and_accommodation__c": "Tenancy and accommodation",
    "In_Form__Meaningful_use_of_time__c": "Meaningful use of time",
    "In_Form__Motivation_taking_responsibility__c": "Motivation and taking responsibility",
    "In_Form__Offending__c": "Offending", "In_Form__Physical_health__c": "Physical health",
    "In_Form__Self_care_and_living_skills__c": "Self care and living skills",
    "In_Form__Social_networks_and_relationships__c": "Social networks and relationships",
}
DIALOG = [  # EMHIP's order: DialogAssessment's constructor
    "Satisfied_with_your_mental_health__c", "Satisfied_with_your_physical_health__c", "Satisfied_with_your_job_situation__c",
    "Satisfied_with_your_accommodation__c", "Satisfied_with_your_leisure_activities__c",
    "Satisfied_are_you_with_your_friendships__c", "Satisfied_with_your_relationships__c",
    "Satisfied_with_your_personal_safety__c", "Satisfied_with_practical_help_received__c",
    "Satisfied_are_you_with_your_medication__c", "Satisfied_with_meetings_with_MH_pro_s__c",
]
YES_NO = re.compile(r"(yes|no|y|n|not registered|registered|n/?a|none|unknown|not known|did not ask)[.!]?", re.I)

# ------------------------------------------------------------------ load
record_types = {r["Id"][:15]: r["Name"] for r in load("RecordType")}
accounts = {r["Id"]: text(r["Name"]) for r in load("Account")}
users = {r["Id"]: r for r in load("User")}
agencies = {r["Id"]: text(r["Name"]) for r in load("In_Form__Agency__c")}
contacts = load("Contact")
client = {c["Id"]: c for c in contacts}
timelines, actions, surveys = load("In_Form__Timeline_Event__c"), load("In_Form__Action__c"), load("Satisfaction_Survey__c")
sessions = {s["Id"]: s for s in load("In_Form__Session__c")}
friends = {f["Id"]: f for f in load("In_Form__Friend_Family_Member__c")}
report = C()


def rt(row):
    return record_types.get((row.get("RecordTypeId") or "")[:15], "")


def user_name(uid):
    u = users.get(uid)
    return text(f"{u['FirstName']} {u['LastName']}") if u else None


def client_name(cid):
    return text(f"{client[cid]['FirstName']} {client[cid]['LastName']}")


tl_by_client = collections.defaultdict(list)
for t in timelines:
    tl_by_client[t["In_Form__Client__c"]].append(t)
act_by_client = collections.defaultdict(list)
for a in actions:
    act_by_client[a["In_Form__Client__c"]].append(a)
tl_programme = {t["Id"]: accounts.get(t["In_Form__Project_Lookup__c"]) for t in timelines}
SNAPSHOT = max(r["CreatedDate"] for r in contacts + timelines + actions)


def tl_start(t):
    return t["In_Form__Start_date__c"] or t["In_Form__Referral_date__c"] or t["CreatedDate"]


# ------------------------------------------------------------------ duplicates
def norm(s):
    return re.sub(r"[^a-z]", "", (s or "").lower())


groups = collections.defaultdict(list)
for c in contacts:
    if c["Birthdate"]:
        groups[(norm(c["FirstName"]), norm(c["LastName"]), c["Birthdate"])].append(c)
dupes = [sorted(g, key=lambda c: c["CreatedDate"]) for g in groups.values() if len(g) > 1]
dupes.sort(key=lambda g: g[0]["Id"])
if args.duplicates in ("none", "all"):
    to_merge = dupes if args.duplicates == "all" else []
else:
    with open(args.duplicates, newline="", encoding="utf-8-sig") as fh:
        rows = list(csv.DictReader(fh))
    merge_ids = {r["INFORM ID"] for r in rows if (r.get("Merge?") or "").strip().lower() in ("merge", "yes")}
    undecided = {r["INFORM ID"] for r in rows if not (r.get("Merge?") or "").strip()}
    report["possible duplicate records with no decision yet (kept separate)"] = len(undecided)
    to_merge = [[c for c in g if c["Id"] in merge_ids] for g in dupes]
    to_merge = [g for g in to_merge if len(g) > 1]
canonical = {c["Id"]: g[0]["Id"] for g in to_merge for c in g}
members = collections.defaultdict(list)
for c in contacts:
    members[canonical.get(c["Id"], c["Id"])].append(c["Id"])
report["duplicate groups merged"] = len(to_merge)
report["possible duplicate groups kept separate"] = len(dupes) - len(to_merge)

# ------------------------------------------------------------------ files
latest = {v["ContentDocumentId"]: v for v in load("ContentVersion") if v["IsLatest"] in ("1", "true")}
files_by_client, linked_docs = collections.defaultdict(list), set()
for link in load("ContentDocumentLink"):
    if link["LinkedEntityId"] in client and link["ContentDocumentId"] in latest:
        files_by_client[link["LinkedEntityId"]].append(latest[link["ContentDocumentId"]])
        linked_docs.add(link["ContentDocumentId"])
unlinked_files = [v for k, v in latest.items() if k not in linked_docs]
MIME = {".pdf": "application/pdf", ".docx": "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ".doc": "application/msword", ".jpg": "image/jpeg", ".jpeg": "image/jpeg", ".png": "image/png",
        ".rtf": "application/rtf", ".csv": "text/csv"}  # anything else, HTML included, downloads as plain bytes

# ------------------------------------------------------------------ records with no EMHIP screen
LEGACY = [  # object, heading
    ("In_Form__Address_History__c", "Address history"), ("Mental_Health_Assessment__c", "Mental Health Assessment"),
    ("In_Form__Need_Assessment__c", "Needs assessment"), ("In_Form__Risk_Assessment__c", "Risk assessment"),
    ("In_Form__Risk_Management_Plan__c", "Risk management plan"), ("In_Form__CCIA_Involvement__c", "Complaint or incident"),
    ("In_Form__Safeguarding_Alert_Involvement__c", "Safeguarding involvement"), ("Health_Form__c", "Health check form"),
    ("In_Form__Outcome__c", "Outcome or milestone"), ("In_Form__Homelessness_Outcomes_Star__c", "Homelessness Outcomes Star"),
    ("In_Form__Home_Star__c", "Homelessness Outcomes Star (Home Star)"), ("In_Form__Pathway_Star__c", "Pathway Star"),
    ("In_Form__Family_Star_Early_Years__c", "Family Star (Early Years)"), ("In_Form__Goal__c", "Goal"),
    ("In_Form__Income__c", "Income"), ("In_Form__Client_Alert__c", "Client alert"),
    ("In_Form__Friend_Family_Member__c", "Friend or family member"), ("In_Form__Client_Agency_Link__c", "Support agency link"),
    ("Webform_Client_Timeline_Related_Data__c", "Web referral form"),
]
tl_client = {t["Id"]: t["In_Form__Client__c"] for t in timelines}
act_client = {a["Id"]: a["In_Form__Client__c"] for a in actions}
ra_client = {}
ccia = {r["Id"]: r for r in load("In_Form__CCIA__c")}
legacy_by_client, legacy_unlinked = collections.defaultdict(list), collections.defaultdict(list)
for obj, label in LEGACY:
    for r in load(obj):
        cid = next((v for k, v in r.items() if k.endswith("Client__c") and v in client), None)
        # Some forms carry only their timeline, action or parent assessment, which still names the client.
        cid = cid or next((tl_client.get(v) or act_client.get(v) or ra_client.get(v) for v in r.values()
                           if v in tl_client or v in act_client or v in ra_client), None)
        if obj == "In_Form__Risk_Assessment__c" and cid:
            ra_client[r["Id"]] = cid
        if obj == "In_Form__CCIA_Involvement__c" and r["In_Form__CCIA__c"] in ccia:
            r = {**ccia[r["In_Form__CCIA__c"]], **{k: v for k, v in r.items() if v}}
        (legacy_by_client[cid] if cid else legacy_unlinked[label]).append((label, r))
        report[("history PDF: " if cid else "NOT LOADED, no client on the record: ") + label] += 1
linked_ccia = {r["In_Form__CCIA__c"] for r in load("In_Form__CCIA_Involvement__c") if r["In_Form__Client__c"]}
report["NOT LOADED, no client on the record: Compliment, complaint, incident or accident"] = len(set(ccia) - linked_ccia)
report["NOT LOADED, no client on the record: Safeguarding alert"] = len(load("In_Form__Safeguarding_Alert__c"))

SYSTEM = {"Id", "IsDeleted", "OwnerId", "RecordTypeId", "SystemModstamp", "LastModifiedDate", "LastModifiedById",
          "LastActivityDate", "AccountId", "IndividualId", "MasterRecordId"}
names = {**accounts, **agencies, **{k: user_name(k) for k in users}, **{k: text(f["Name"]) for k, f in friends.items()}}


def label_of(key):
    key = re.sub(r"(?<=[a-z])(?=[A-Z][a-z])", " ", key) if "__c" not in key else key  # MailingCity -> Mailing City
    return re.sub(r"\s+", " ", key.replace("In_Form__", "").replace("__c", "").replace("_HL", "").replace("_", " ")).strip()


def fields(row, skip=()):
    """Every filled field a person would recognise, as (label, value), for the history PDF."""
    out = []
    for k, v in row.items():
        if k in SYSTEM or k in skip or not v or v in client:
            continue
        if k == "CreatedById":
            out.append(("Recorded by", user_name(v)))
            continue
        if re.fullmatch(r"[a-zA-Z0-9]{18}", v):
            v = names.get(v)  # a link: show the name behind it, or nothing if it is a system record
        elif re.fullmatch(r"\d{4}-\d\d-\d\d \d\d:\d\d:\d\d", v):
            v = dt.datetime.fromisoformat(v)
            v = v.strftime("%d %b %Y") if (v.hour, v.minute, v.second) == (0, 0, 0) else v.strftime("%d %b %Y %H:%M UTC")
        elif v in ("0", "false", "0.0"):
            continue
        elif v in ("1", "true") and not re.search(r"(?i)score|rate|number|rating", k):
            v = "Yes"
        else:
            v = text(v)
        if v:
            out.append((label_of(k), v))
    return out


# ------------------------------------------------------------------ guests
def programme_history(name):
    """Client decision: Hubs 3 and 4 count as Hub 1 historically."""
    return "EMHIP Hub 1 (NTA)" if name and name.startswith(("EMHIP Hub 3", "EMHIP Hub 4")) else name


def provenance(a, extra=()):
    bits = [f"INFORM ref {a['Name']}", f"recorded by {user_name(a['CreatedById']) or 'unknown'}", *extra]
    return "Moved from INFORM: " + "; ".join(b for b in bits if b) + "."


def build_action(a, long_text):
    """One INFORM action -> ('note'|'referral'|None, dict)."""
    kind, body = rt(a), text(a["In_Form__Notes__c"])
    programme = tl_programme.get(a["In_Form__Timeline_Event__c"])
    base = {"id": a["Id"], "by": a["CreatedById"], "createdAt": stamp(a["CreatedDate"])}
    occurred = stamp(a["In_Form__Start_date_time__c"] or a["CreatedDate"])

    if kind == "External Referral":
        reason, to = text(a["In_Form__Reason_for_referral__c"]), text(a["Signposting_Referral_to__c"])
        to = to or agencies.get(a["In_Form__Related_agency__c"])
        head = " · ".join(x for x in [f"Referred to: {to}" if to else None, f"Reason: {reason}" if reason else None,
                                      f"Programme: {programme}" if programme else None] if x)
        detail = "\n\n".join(x for x in [head, body, provenance(a)] if x)
        if len(detail) > 2000:
            long_text.append((f"External referral {a['Name']}, {day(occurred)}", body))
            tail = "\n\n[Shortened. The full text is in the INFORM history document.] " + provenance(a)
            detail = cut("\n\n".join(x for x in [head, body] if x), 2000 - len(tail)) + tail
            report["external referrals shortened (full text in the history PDF)"] += 1
        status = {"Referral accepted": "InProgress", "Referral rejected": "Declined"}.get(a["In_Form__Referral_decision__c"], "Referred")
        category = "HousingAdvice" if reason in ("Housing issues", "Relocation due to risk assessment",
                                                 "Local connections to second stage move on") else "OtherPracticalAdvice"
        report["external referrals"] += 1
        return "referral", {**base, "category": category, "detail": detail, "status": status, "at": occurred}

    session = sessions.get(a["In_Form__Session__c"])
    if session or kind == "Drop In":
        attendance = a["In_Form__Attendance__c"] or "(blank)"
        if session and attendance != "Attended":
            if attendance == "Did not attend":
                report["session entries left out: did not attend"] += 1
                return None, None
            if args.invited != "attended":
                report[f"session entries {'on hold' if args.invited == 'hold' else 'left out'}: {attendance}"] += 1
                return None, None
        session = session or {}
        subject = text(session.get("In_Form__Subject__c"))
        activity = text(session.get("Hub_activity__c")) or text(session.get("Activity_type__c")) or subject or kind
        meeting = kind == "Meeting"
        report["meetings" if meeting else "activity contacts"] += 1
        about = text(session.get("In_Form__Details__c"))
        extra = [f"session {session['Name']}" if session else None, programme]
        if session and attendance != "Attended":
            extra.append(f"marked “{attendance}” in INFORM")
        parts = [subject if subject != activity else None, about, body]
        words = "\n\n".join(x for x in parts if x)
        return "note", {**base, "category": "Meeting" if meeting else "Activity", "method": "InPerson", "occurredAt": occurred,
                        "outcome": "Successful", "activity": None if meeting else cut(activity, 200),
                        "assessment": (words or activity) if meeting else None,
                        "additional": provenance(a, extra) if meeting else "\n\n".join(x for x in [words, provenance(a, extra)] if x)}

    method = text(a["In_Form__Communication_method__c"])
    gone = text(a["In_Form__Action_did_not_go_ahead__c"])
    topics = [name for k, name in TOPICS.items() if a.get(k) in ("1", "true")]
    who = text(a["In_Form__Communication_with__c"])
    extra = [programme, f"contact with: {who.lower()}" if who and who != "Client" else None,
             f"method in INFORM: {method.lower()}" if method and method not in METHOD and method != "Face to face" else None,
             "contact method not recorded" if not method else None,
             f"did not go ahead: {gone.lower()}" if gone else None]
    additional = provenance(a, extra) + (f"\nTopics: {', '.join(topics)}." if topics else "")
    report["daily log notes" if kind == "Daily Log" else "casework notes"] += 1
    if not body:
        report["casework and daily log notes with no text in INFORM"] += 1
    return "note", {**base, "category": "DailyLog" if kind == "Daily Log" else "Casework",
                    "method": METHOD.get(method, "InPerson"), "occurredAt": occurred,
                    "outcome": OUTCOME.get(gone, "Rescheduled") if gone else "Successful", "activity": None,
                    "assessment": body or "No notes were recorded in INFORM.", "additional": additional}


def phone_of(c):
    for raw in (c["MobilePhone"], c["Phone"], c["Phone_2__c"]):
        raw = text(raw)
        if not raw:
            continue
        if len(raw) <= 30:
            return raw
        m = re.search(r"\+?\d[\d ()-]{8,18}\d", raw)
        if m:
            return m.group().strip()
    return None


def first(cs, getter):
    """The first filled value across a merged guest's records, newest record first."""
    return next((v for v in (getter(c) for c in reversed(cs)) if v), None)


def mapped(table, limit=100):
    return lambda v: cut(table.get(v, v), limit) if v else None


guests, pdf_jobs = [], []
for gid, ids in members.items():
    cs = [client[i] for i in ids]
    tls = sorted((t for i in ids for t in tl_by_client[i]), key=tl_start)
    acts = sorted((a for i in ids for a in act_by_client[i]), key=lambda a: a["In_Form__Start_date_time__c"])
    open_tls = [t for t in tls if not t["In_Form__End_date__c"]]
    long_text, notes, referrals = [], [], []
    for a in acts:
        kind, item = build_action(a, long_text)
        if kind == "note":
            notes.append(item)
        elif kind == "referral":
            referrals.append(item)

    dialogs, part_dialogs = [], []
    for s in sorted((s for s in surveys if s["Client__c"] in ids), key=lambda s: s["Date__c"] or s["CreatedDate"]):
        scores = [int(s[k][0]) if s[k][:1].isdigit() else None for k in DIALOG]
        if None in scores:
            part_dialogs.append(("DIALOG survey (incomplete)", s))
            report["DIALOG surveys with unanswered questions (history PDF only)"] += 1
        else:
            dialogs.append({"id": s["Id"], "by": s["CreatedById"], "at": stamp(s["Date__c"] or s["CreatedDate"]), "scores": scores})
            report["DIALOG assessments"] += 1

    dob = first(cs, lambda c: day(c["Birthdate"]))
    if dob and not "1905" < dob[:4] <= SNAPSHOT[:4]:
        report["impossible dates of birth treated as missing"] += 1
        dob = None
    consent = [c for c in cs if c["In_Form__Consent__c"].startswith("Yes")]
    consent_at = max((c["In_Form__Date_most_recent_consent_form_signed__c"] for c in consent), default="")
    kin = next((friends[c["In_Form__Next_of_kin__c"]] for c in cs if c["In_Form__Next_of_kin__c"] in friends), {})
    gp = first(cs, lambda c: known(c["Registered_with_a_GP__c"]))
    gp = None if gp and YES_NO.fullmatch(gp) else gp
    gp = gp or first(cs, lambda c: None if "(PCN)" in (c["PCN__c"] or "") else known(c["PCN__c"]))
    nhs = first(cs, lambda c: text(c["In_Form__NHS_number__c"]))
    street = (first(cs, lambda c: text(c["MailingStreet"])) or "").split("\n")
    town = first(cs, lambda c: text(c["MailingCity"]))
    programmes = list(dict.fromkeys(programme_history(accounts.get(t["In_Form__Project_Lookup__c"])) or "Unknown" for t in tls))
    happened = [n["occurredAt"] for n in notes if n["outcome"] == "Successful"] + [r["at"] for r in referrals]
    latest_tl = tls[-1] if tls else {}

    guest = {
        "id": gid, "mergedIds": [i for i in ids if i != gid],
        "firstName": first(cs, lambda c: text(c["FirstName"])), "lastName": first(cs, lambda c: text(c["LastName"])),
        "dateOfBirth": dob, "gender": mapped(GENDER, 50)(first(cs, lambda c: known(c["In_Form__Gender_HL__c"]))),
        "phone": first(cs, phone_of), "email": first(cs, lambda c: text(c["Email"])),
        "address1": cut(street[0], 200) or None,
        "address2": cut(", ".join(x for x in [*(s.strip() for s in street[1:]), town] if x), 200) or None,
        "postCode": first(cs, lambda c: text(c["MailingPostalCode"])),
        "consentGiven": bool(consent), "consentAt": stamp(consent_at),
        "registeredAt": stamp(min([tl_start(t) for t in tls] or [c["CreatedDate"] for c in cs])),
        "registeredBy": cs[0]["CreatedById"], "lastActivityAt": max(happened, default=None),
        "active": bool(open_tls), "keyworker": next((t["In_Form__Keyworker__c"] for t in reversed(open_tls) if t["In_Form__Keyworker__c"]), None),
        "afaSupport": any(accounts.get(t["In_Form__Project_Lookup__c"], "").startswith("Advice First Aid") for t in open_tls),
        "referralSource": mapped(REFERRAL_SOURCE)(next((known(t["In_Form__Source_of_referral_HL__c"]) for t in tls if known(t["In_Form__Source_of_referral_HL__c"])), None)),
        "heardAboutUs": cut(next((known(t["How_did_you_hear_about_us__c"]) for t in tls if known(t["How_did_you_hear_about_us__c"])), None), 200),
        "ethnicity": mapped(ETHNICITY)(first(cs, lambda c: known(c["In_Form__Ethnic_origin_HL__c"]))),
        "nationality": first(cs, lambda c: known(c["In_Form__Primary_nationality__c"])),
        "language": first(cs, lambda c: known(c["In_Form__Preferred_language__c"])),
        "interpreter": any(c["In_Form__Translator_required__c"] == "Yes" for c in cs),
        "marital": mapped(MARITAL, 60)(first(cs, lambda c: known(c["In_Form__Relationship_status__c"]))),
        "country": mapped(COUNTRY)(first(cs, lambda c: known(c["In_Form__Country_of_origin_HL__c"]))),
        "housing": mapped(HOUSING)(next((known(t["In_Form__Housing_situation_HL__c"]) for t in reversed(tls) if known(t["In_Form__Housing_situation_HL__c"])), None)),
        "gpPractice": cut(gp, 200), "nhsNumber": nhs if not nhs or len(nhs) <= 20 else re.sub(r"\D", "", nhs)[:20],
        "kinName": text(kin.get("Name")), "kinPhone": cut(text(kin.get("In_Form__Mobile__c") or kin.get("In_Form__Phone__c")), 30),
        "kinRelationship": cut(text(kin.get("In_Form__Relationship_to_client__c")), 100),
        "notes": notes, "referrals": referrals, "dialogs": dialogs,
        "sticky": ("Moved from INFORM. Programmes: " + (", ".join(programmes) or "none recorded")
                   + ". Referral details, visit summaries and older forms are in “INFORM history” under Documents."),
        "documents": [],
    }
    for v in {v["Id"]: v for i in ids for v in files_by_client[i]}.values():
        ext = os.path.splitext(v["PathOnClient"])[1].lower()
        name = text(v["PathOnClient"]) or "file"
        name = name if len(name) <= 200 else os.path.splitext(name)[0][:190] + ext
        guest["documents"].append({
            "id": f"{v['Id']}-{gid}", "title": cut(text(v["Title"]) or name, 250), "category": "Other", "fileName": name,
            "contentType": MIME.get(ext, "application/octet-stream"), "path": os.path.join(EXPORT, "ContentVersion", v["Id"]),
            "by": v["CreatedById"], "createdAt": stamp(v["CreatedDate"]), "description": "File moved from INFORM."})
        report["files attached to guests"] += 1

    legacy = [x for i in ids for x in legacy_by_client[i]] + part_dialogs
    pdf_path = os.path.join(OUT, "pdf", f"{gid}.pdf")
    pdf_jobs.append((pdf_path, guest, cs, tls, legacy, long_text))
    if not args.no_pdf:
        guest["documents"].append({
            "id": f"history-{gid}", "title": "INFORM history", "category": "Report", "fileName": "INFORM-history.pdf",
            "contentType": "application/pdf", "path": pdf_path, "by": None, "createdAt": None,
            "description": "Read-only copy of the INFORM records that have no screen in EMHIP."})
    guests.append(guest)
    report["guests"] += 1
    report["guests: " + ("Active (open INFORM timeline)" if open_tls else "Inactive")] += 1
    for key, missing in [("no date of birth", not dob), ("consent not recorded", not consent), ("no INFORM timeline", not tls),
                         ("no contact that went ahead", not happened)]:
        report["guests with " + key] += bool(missing)

orphan_actions = [a for a in actions if a["In_Form__Client__c"] not in client]
report["NOT LOADED: actions with no client"] = len(orphan_actions)
report["NOT LOADED: DIALOG surveys with no client"] = sum(s["Client__c"] not in client for s in surveys)
report["NOT LOADED: files not attached to a client"] = len(unlinked_files)


# ------------------------------------------------------------------ history PDFs
def build_pdfs():
    from reportlab.lib.colors import HexColor
    from reportlab.lib.enums import TA_LEFT
    from reportlab.lib.pagesizes import A4
    from reportlab.lib.styles import ParagraphStyle
    from reportlab.lib.units import mm
    from reportlab.pdfbase import pdfmetrics
    from reportlab.pdfbase.ttfonts import TTFont
    from reportlab.platypus import Paragraph, SimpleDocTemplate, Spacer

    font = next((p for p in ["/System/Library/Fonts/Supplemental/Arial Unicode.ttf", "/Library/Fonts/Arial Unicode.ttf",
                             "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"] if os.path.exists(p)), None)
    if not font:
        sys.exit("No Unicode font found for the PDFs: install DejaVu Sans, or edit the font list in this script.")
    pdfmetrics.registerFont(TTFont("Body", font))
    body = ParagraphStyle("b", fontName="Body", fontSize=9, leading=12.5, alignment=TA_LEFT, spaceAfter=3, splitLongWords=1)
    h1 = ParagraphStyle("h1", parent=body, fontSize=16, leading=20, spaceAfter=4)
    h2 = ParagraphStyle("h2", parent=body, fontSize=12, leading=16, spaceBefore=12, spaceAfter=4, textColor=HexColor("#1f3f6e"))
    h3 = ParagraphStyle("h3", parent=body, fontSize=10, leading=14, spaceBefore=8, textColor=HexColor("#444444"))
    os.makedirs(os.path.join(OUT, "pdf"), exist_ok=True)

    def para(value, style=body):
        return Paragraph(html.escape(value).replace("\n", "<br/>"), style)

    def listing(rows):
        flow = []
        for label, value in rows:
            chunks = [value[i:i + 3000] for i in range(0, len(value), 3000)]
            flow.append(Paragraph(f"<font color='#666666'>{html.escape(label)}:</font> "
                                  + html.escape(chunks[0]).replace("\n", "<br/>"), body))
            flow += [para(c) for c in chunks[1:]]
        return flow

    for n, (path, guest, cs, tls, legacy, long_text) in enumerate(pdf_jobs, 1):
        title = f"{guest['firstName']} {guest['lastName']}"
        flow = [para("INFORM history", h1), para(title),
                para(f"Read-only copy of this guest's INFORM records, taken from the export of {SNAPSHOT[:10]}. Contacts, "
                     "notes, referrals, complete DIALOG scores and files are in EMHIP itself and are not repeated here.")]
        for c in cs:
            flow += [para("Client record" + (f" {c['Id']}" if len(cs) > 1 else ""), h2),
                     *listing(fields(c, {"FirstName", "LastName"}))]
        if tls:
            flow.append(para("Referrals and time in each programme", h2))
        for t in tls:
            flow += [para(f"{accounts.get(t['In_Form__Project_Lookup__c']) or 'Programme'} ({t['Name']})", h3),
                     *listing(fields(t, {"Name", "In_Form__Project_Lookup__c", "Project_for_sharing__c"}))]
        for label in dict.fromkeys(l for l, _ in legacy):
            flow.append(para(label, h2))
            for l, r in legacy:
                if l == label:
                    flow += [para(r.get("Name") or "Record", h3), *listing(fields(r, {"Name"}))]
        if long_text:
            flow.append(para("Full text of long referrals", h2))
            for label, value in long_text:
                flow += [para(label, h3), *listing([("Notes", value)])]
        flow.append(Spacer(1, 4 * mm))
        SimpleDocTemplate(path, pagesize=A4, leftMargin=18 * mm, rightMargin=18 * mm, topMargin=16 * mm, bottomMargin=16 * mm,
                          title="INFORM history", author="EMHIP").build(flow)
        if n % 500 == 0:
            print(f"  {n} of {len(pdf_jobs)} history PDFs", flush=True)
    report["INFORM history PDFs"] = len(pdf_jobs)


# ------------------------------------------------------------------ lists for the client
def build_lists():
    from openpyxl import Workbook
    from openpyxl.styles import Alignment, Font, PatternFill
    from openpyxl.utils import get_column_letter
    from openpyxl.worksheet.datavalidation import DataValidation

    wb = Workbook()
    wb.remove(wb.active)

    def sheet(name, intro, head, rows, answer=None, choices=None):
        ws = wb.create_sheet(name)
        ws["A1"] = intro
        ws["A1"].font = Font(bold=True)
        ws.append([])
        ws.append(head)
        for c in ws[3]:
            c.font, c.fill = Font(bold=True), PatternFill("solid", fgColor="DCE6F2")
            c.alignment = Alignment(wrap_text=True, vertical="top")
        for r in rows:
            ws.append(["'" + v if isinstance(v, str) and v[:1] in "=+@" else v for v in r])
        for i, h in enumerate(head, 1):
            width = max([len(str(h))] + [len(str(r[i - 1] or "")) for r in rows])
            ws.column_dimensions[get_column_letter(i)].width = min(max(width + 2, 11), 48)
        ws.freeze_panes = "A4"
        if answer and rows:
            col = get_column_letter(head.index(answer) + 1)
            for row in range(4, 4 + len(rows)):
                ws[f"{col}{row}"].fill = PatternFill("solid", fgColor="FFF6D6")
            if choices:
                dv = DataValidation(type="list", formula1=f'"{choices}"', allow_blank=True)
                ws.add_data_validation(dv)
                dv.add(f"{col}4:{col}{3 + len(rows)}")

    def programmes(cid):
        return ", ".join(sorted({accounts.get(t["In_Form__Project_Lookup__c"]) or "?" for t in tl_by_client[cid]}))

    def last(cid):
        return max((day(a["In_Form__Start_date_time__c"]) for a in act_by_client[cid] if a["In_Form__Start_date_time__c"]), default="")

    sheet("Duplicates", "Same name and date of birth. Choose Merge or Keep separate for each row of a group.",
          ["Group", "Merge?", "First name", "Last name", "Date of birth", "Phone", "Postcode", "Programmes", "Created", "Actions", "Last action", "INFORM ID"],
          [[n, None, text(c["FirstName"]), text(c["LastName"]), day(c["Birthdate"]), text(c["MobilePhone"] or c["Phone"]),
            text(c["MailingPostalCode"]), programmes(c["Id"]), day(c["CreatedDate"]), len(act_by_client[c["Id"]]), last(c["Id"]), c["Id"]]
           for n, g in enumerate(dupes, 1) for c in g], "Merge?", "Merge,Keep separate")

    cutoff = (dt.date.fromisoformat(SNAPSHOT[:10]) - dt.timedelta(days=183)).isoformat()
    stale = [t for t in timelines if not t["In_Form__End_date__c"] and last(t["In_Form__Client__c"]) < cutoff]
    stale.sort(key=lambda t: last(t["In_Form__Client__c"]))
    report["open timelines with no action in 6 months"] = len(stale)
    sheet("Open, no recent activity", "Open in INFORM but no action in 6 months. Are they still being supported?",
          ["Client", "Still active?", "Programme", "Started", "Keyworker", "Last action", "INFORM ID"],
          [[client_name(t["In_Form__Client__c"]), None, accounts.get(t["In_Form__Project_Lookup__c"]), day(t["In_Form__Start_date__c"]),
            user_name(t["In_Form__Keyworker__c"]), last(t["In_Form__Client__c"]) or "none", t["In_Form__Client__c"]] for t in stale],
          "Still active?", "Yes,No")

    wrote = C(a["CreatedById"] for a in actions) + C(t["CreatedById"] for t in timelines)
    staff = [u for u in users.values() if u["UserType"] == "Standard" or wrote[u["Id"]]]
    staff.sort(key=lambda u: (u["IsActive"] not in ("1", "true"), -wrote[u["Id"]]))
    sheet("Staff accounts", "Who still works here, and what email do they use for EMHIP?",
          ["INFORM user", "EMHIP email (blank = has left)", "INFORM email", "Active in INFORM", "Records written"],
          [[user_name(u["Id"]), None, u["Email"], "Yes" if u["IsActive"] in ("1", "true") else "No", wrote[u["Id"]]] for u in staff],
          "EMHIP email (blank = has left)")

    sheet("Files with no client", "Not attached to any client. Left out unless you say Keep.",
          ["File", "Keep?", "Type", "Size (KB)", "Uploaded", "Owner"],
          [[text(v["Title"]), None, v["FileType"], round(int(v["ContentSize"] or 0) / 1024), day(v["CreatedDate"]), user_name(v["OwnerId"])]
           for v in unlinked_files], "Keep?", "Keep,Leave out")

    by_name = collections.defaultdict(list)
    for c in contacts:
        by_name[(norm(c["FirstName"]), norm(c["LastName"]))].append(c)
    forms = []
    for _, r in legacy_unlinked["Web referral form"]:
        hits = by_name.get((norm(r.get("First_name__c")), norm(r.get("Last_name__c"))), [])
        hit = hits[0] if len(hits) == 1 else None
        forms.append([r["Name"], None, text(f"{r.get('First_name__c', '')} {r.get('Last_name__c', '')}"), day(r.get("Date_of_birth__c")),
                      day(r["CreatedDate"]), client_name(hit["Id"]) if hit else f"{len(hits)} possible" if hits else "no match",
                      day(hit["Birthdate"]) if hit else None, hit["Id"] if hit else None])
    forms.sort(key=lambda r: r[7] is None)
    sheet("Web forms with no client", "Referral forms never linked to a client. Attach only if it is the same person.",
          ["Form", "Attach?", "Name on form", "Date of birth on form", "Created", "Client with the same name", "Their date of birth", "INFORM ID"],
          forms, "Attach?", "Attach,Leave out")

    alerts = [["Safeguarding involvement", r["Name"], day(r["CreatedDate"]), user_name(r["CreatedById"])]
              for _, r in legacy_unlinked["Safeguarding involvement"]]
    alerts += [["Safeguarding alert", r["Name"], day(r["CreatedDate"]), user_name(r["CreatedById"])] for r in load("In_Form__Safeguarding_Alert__c")]
    alerts += [[rt(r) or "Complaint or incident", r["Name"], day(r["CreatedDate"]), user_name(r["CreatedById"])]
               for k, r in ccia.items() if k not in linked_ccia]
    sheet("Incidents with no client", "INFORM does not say who these are about, so they cannot go on a guest's record.",
          ["Record", "INFORM ref", "Created", "Created by"], alerts)
    wb.save(os.path.join(OUT, "review_lists.xlsx"))


# ------------------------------------------------------------------ decisions made inside EMHIP
def build_review():
    """Items for EMHIP's INFORM review page. Guest ids are INFORM ids; the loader translates them."""
    items = []
    for g in dupes:
        ids = list(dict.fromkeys(canonical.get(c["Id"], c["Id"]) for c in g))
        if len(ids) > 1:
            items.append({"id": "duplicate-" + g[0]["Id"], "kind": "Duplicate", "title": "Possible duplicate", "reference": None,
                          "detail": None, "recordedAt": None, "guestIds": ids})

    by_name = collections.defaultdict(list)
    for c in contacts:
        by_name[(norm(c["FirstName"]), norm(c["LastName"]))].append(canonical.get(c["Id"], c["Id"]))

    # The page shows the first lines until opened: who it is must come before anything else.
    who = ["First name", "Last name", "Date of birth"]

    def unlinked(title, r, guest_ids=()):
        lines = sorted(fields(r, {"Name", "CreatedDate"}), key=lambda f: who.index(f[0]) if f[0] in who else len(who))
        items.append({"id": r["Id"], "kind": "UnlinkedRecord", "title": title, "reference": r["Name"],
                      "detail": "\n".join(f"{k}: {v}" for k, v in lines) or "Nothing else was recorded in INFORM.",
                      "recordedAt": stamp(r["CreatedDate"]), "guestIds": list(guest_ids)})

    for _, r in legacy_unlinked["Web referral form"]:
        hits = set(by_name.get((norm(r.get("First_name__c")), norm(r.get("Last_name__c"))), []))
        unlinked("Web referral form", r, hits if len(hits) == 1 else ())
    for _, r in legacy_unlinked["Safeguarding involvement"]:
        unlinked("Safeguarding involvement", r)
    for r in load("In_Form__Safeguarding_Alert__c"):
        unlinked("Safeguarding alert", r)
    for k, r in ccia.items():
        if k not in linked_ccia:
            unlinked(rt(r) or "Complaint or incident", r)
    for i in items:
        report["for the INFORM review page: " + ("possible duplicates" if i["kind"] == "Duplicate" else "records with no client")] += 1
    return items


os.makedirs(OUT, exist_ok=True)
build_lists()
if not args.no_pdf:
    build_pdfs()
package = {
    "snapshotAt": stamp(SNAPSHOT), "encoding": ENCODING, "invited": args.invited,
    "users": [{"id": u["Id"], "name": user_name(u["Id"]), "email": u["Email"]} for u in users.values()],
    "guests": guests, "review": build_review(),
}
with open(os.path.join(OUT, "package.json"), "w", encoding="utf-8") as fh:
    json.dump(package, fh, ensure_ascii=False)
lines = [f"# INFORM package, prepared {dt.date.today()}", "",
         f"Export data up to {SNAPSHOT[:10]} · encoding {ENCODING}"
         + (" (lost characters repaired; re-export as UTF-8 for the final run)" if ENCODING == "latin-1" else ""),
         f"Session entries marked Invited: **{args.invited}** · duplicates: **{args.duplicates if args.duplicates in ('none', 'all') else 'from file'}**",
         "", "| Item | Count |", "|---|---:|"]
lines += [f"| {k} | {v:,} |" for k, v in report.items() if v]
with open(os.path.join(OUT, "report.md"), "w", encoding="utf-8") as fh:
    fh.write("\n".join(lines) + "\n")
print("\n".join(lines))
