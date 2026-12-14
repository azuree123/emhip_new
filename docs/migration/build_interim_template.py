"""Builds the EMHIP interim record template (Excel) whose 'New guests' sheet saves straight to
the Data Migration importer's CSV format. Formats are set per column, never per empty cell, so
Excel's CSV export does not emit blank ',,,,' rows that the importer would reject."""
import sys
from openpyxl import Workbook
from openpyxl.styles import Font, PatternFill, Alignment
from openpyxl.worksheet.datavalidation import DataValidation
from openpyxl.utils import get_column_letter
from openpyxl.workbook.defined_name import DefinedName

OUT = sys.argv[1]
MAX_ROW = 2000

LISTS = {
    "Status": ["New", "Active", "Inactive"],
    "Pathway": ["Mental Wellbeing", "Clinical Support", "Community Recovery"],
    "YesNo": ["yes", "no"],
    "ReferralType": ["Primary", "Secondary"],
    "ReferralSource": ["GP referral", "CMHT", "Community organisation", "Self-referral", "Family / carer", "Hospital discharge"],
    "SecondarySub": ["Community mental health team", "Crisis team", "Inpatient discharge", "Talking therapies",
                     "Substance misuse service", "Social services", "Housing service", "Voluntary sector partner",
                     "Police / criminal justice", "Other statutory service"],
    "Gender": ["Female", "Male", "Non-binary", "Prefer to self-describe", "Prefer not to say"],
    "Ethnicity": ["White British", "White Irish", "White other", "Black African", "Black Caribbean", "Black other",
                  "Indian", "Pakistani", "Bangladeshi", "Chinese", "Mixed heritage", "Arab", "Other ethnic group",
                  "Prefer not to say"],
    "Language": ["English", "Arabic", "Bengali", "French", "Gujarati", "Polish", "Portuguese", "Punjabi", "Somali",
                 "Spanish", "Turkish", "Urdu", "Other"],
    "Housing": ["Own home", "Private rented", "Social housing", "Supported accommodation", "Temporary accommodation",
                "Living with family", "Homeless", "Other"],
    "Employment": ["Employed full-time", "Employed part-time", "Self-employed", "Unemployed", "Student", "Retired",
                   "Unable to work", "Volunteering", "Other"],
    "Marital": ["Single", "Married", "Civil partnership", "Cohabiting", "Separated", "Divorced", "Widowed",
                "Prefer not to say"],
    "LivingGroup": ["Lives alone", "Lives with partner", "Lives with family", "Lives with friends",
                    "Shared accommodation", "Supported living", "No fixed abode", "Other"],
    "Country": ["United Kingdom", "Ireland", "Nigeria", "Ghana", "Jamaica", "Somalia", "Eritrea", "Ethiopia", "India",
                "Pakistan", "Bangladesh", "Sri Lanka", "Poland", "Romania", "Portugal", "Italy", "Turkey", "Iran",
                "Iraq", "Afghanistan", "Syria", "Albania", "Brazil", "Colombia", "Other"],
    "ContactType": ["Casework", "Activity", "Hospitality", "AFA", "Meeting"],
    "ContactMethod": ["In person", "Phone call", "Video call", "Text message", "Email"],
    "HubActivity": ["Community lunch", "Coffee morning", "Peer support group", "Wellbeing workshop",
                    "Art and craft session", "Walking group", "Gardening club", "Cooking session", "Music session", "Other"],
    "AfaAdvice": ["Housing advice", "Employment support", "Benefits and financial support", "Food and essentials",
                  "Immigration and legal advice", "Signposting to another service", "Other practical advice"],
    "RiskCheck": ["No risk identified", "Note a concern", "Suicidal ideation or active self-harm",
                  "Risk of harm to others", "Signs of psychosis — not under MH team",
                  "Immediate risk of homelessness", "No access to food", "Safeguarding concern"],
}

# (column, kind, list, prompt). kind: text | date | list | dialog
GUEST_COLS = [
    ("legacy_id", "text", None, "REQUIRED for interim records. Use INT- plus a running number: INT-0001, INT-0002 … Never reuse a number."),
    ("first_name", "text", None, "Required."),
    ("last_name", "text", None, "Required."),
    ("date_of_birth", "date", None, "Required. Shown as yyyy-mm-dd, e.g. 1988-03-14."),
    ("gender", "list", "Gender", "Pick from the list."),
    ("phone", "text", None, "Keep the leading 0."),
    ("email", "text", None, ""),
    ("address_line1", "text", None, ""),
    ("address_line2", "text", None, ""),
    ("post_code", "text", None, ""),
    ("registered_at", "date", None, "Date you registered the guest. yyyy-mm-dd."),
    ("status", "list", "Status", "New = not yet had initial conversation. Active = being supported."),
    ("pathway", "list", "Pathway", "Leave blank if not yet allocated."),
    ("afa_support", "list", "YesNo", "yes if practical support (AFA) is needed. Only saved when pathway is filled."),
    ("referral_source", "list", "ReferralSource", "Pick from the list."),
    ("referral_type", "list", "ReferralType", "Primary or Secondary."),
    ("referral_subcategory", "list", "SecondarySub", "Only for Secondary referrals."),
    ("ethnicity", "list", "Ethnicity", "Pick from the list."),
    ("nationality", "text", None, ""),
    ("preferred_language", "list", "Language", "Pick from the list."),
    ("housing_status", "list", "Housing", "Pick from the list."),
    ("employment_status", "list", "Employment", "Pick from the list."),
    ("marital_status", "list", "Marital", "Pick from the list."),
    ("living_group", "list", "LivingGroup", "Pick from the list."),
    ("country_of_origin", "list", "Country", "Pick from the list."),
    ("gp_name", "text", None, ""),
    ("gp_practice", "text", None, ""),
    ("nhs_number", "text", None, "10 digits, no spaces."),
    ("last_activity_at", "date", None, "Date of the guest's most recent contact. yyyy-mm-dd."),
    ("notes", "text", None, "Becomes ONE note on the guest. Individual contacts go on the Contacts sheet."),
    ("dialog_scores", "dialog", None, "Only if a DIALOG was done: 11 scores 1-7 separated by spaces, e.g. 4 5 3 6 2 5 4 6 3 5 4"),
    ("dialog_assessed_at", "date", None, "Date of that DIALOG. yyyy-mm-dd."),
]

CONTACT_COLS = [
    ("guest_ref", "text", None, "INFORM ID for existing guests, or the INT- number from New guests."),
    ("first_name", "text", None, ""),
    ("last_name", "text", None, ""),
    ("date_of_birth", "date", None, "yyyy-mm-dd. Lets us match the guest safely."),
    ("contact_date", "date", None, "yyyy-mm-dd."),
    ("contact_time", "text", None, "24-hour, e.g. 14:30."),
    ("contact_type", "list", "ContactType", "Casework, Activity, Hospitality, AFA or Meeting."),
    ("contact_method", "list", "ContactMethod", ""),
    ("staff_member", "text", None, "Who had the contact."),
    ("activity", "list", "HubActivity", "Only for Activity contacts."),
    ("afa_advice_type", "list", "AfaAdvice", "Only for AFA contacts."),
    ("risk_check", "list", "RiskCheck", "Any risk on this list must ALSO be escalated now under the usual procedure. Do not wait for EMHIP."),
    ("summary", "text", None, "What happened / what was discussed."),
    ("actions_next_steps", "text", None, "Agreed actions and follow-up."),
]

HEAD_FILL = PatternFill("solid", fgColor="1F4E79")
HEAD_FONT = Font(bold=True, color="FFFFFF")
TEXT, DATE = "@", "yyyy-mm-dd"

wb = Workbook()

# ---- Read me ----
ws = wb.active
ws.title = "Read me"
readme = [
    ("EMHIP — interim record template", "title"),
    ("Use this workbook from the day you stop entering data in INFORM until EMHIP goes live. Both the 'New guests' and 'Contacts' sheets upload straight into EMHIP (Settings > Data migration) with no re-typing.", None),
    ("", None),
    ("Which sheet to use", "h"),
    ("New guests — ONLY people registered during the interim period who are NOT already on INFORM. One row per guest. This sheet uploads automatically.", None),
    ("Contacts — every contact during the interim period, with new AND existing guests. One row per contact. This sheet also uploads automatically, after the guests.", None),
    ("Lists — the allowed values behind the drop-downs. Please do not edit.", None),
    ("", None),
    ("Rules for the New guests sheet", "h"),
    ("1. Do not rename, reorder, add or delete columns, and do not add a second heading row. The first row must stay exactly as it is.", None),
    ("2. Give every guest a legacy_id of INT- plus a running number (INT-0001, INT-0002 …). Never reuse a number. This stops duplicates if the file is uploaded twice.", None),
    ("3. Do not add existing INFORM guests here, even to update their details. Their record comes across in the INFORM migration; a row here would overwrite it. Put their contacts on the Contacts sheet instead.", None),
    ("4. Use the drop-downs wherever there is one. Values outside the lists will not match EMHIP's filters and reports.", None),
    ("5. Dates are shown as yyyy-mm-dd (e.g. 2026-12-14). You can type 14/12/2026 and Excel will convert it.", None),
    ("6. First name, last name and date of birth are required. Leave other cells blank if unknown.", None),
    ("7. Do not leave fully blank rows between guests.", None),
    ("8. Only add a guest if their consent has been recorded; EMHIP marks every imported guest as consented.", None),
    ("", None),
    ("Rules for the Contacts sheet", "h"),
    ("1. guest_ref is the INFORM ID for existing guests, or the INT- number for new guests. Also fill name and date of birth: EMHIP checks they match the guest, so a mistyped reference can never attach a contact to the wrong person.", None),
    ("2. Contact type is Casework, Activity, Hospitality, AFA or Meeting. Casework and Meeting need a summary. Activity needs the activity. AFA needs the advice type. If AFA advice was given during a Casework contact, fill afa_advice_type on the same row: EMHIP files the AFA contact as well.", None),
    ("3. Contact method is needed for everything except Activity and Hospitality (those are in person). contact_time is optional: 24-hour UK time, e.g. 14:30.", None),
    ("4. Do not change a row once it has been uploaded. Uploading the file again skips rows already in EMHIP, but an edited row counts as a new contact.", None),
    ("5. Any risk on the risk_check list must be escalated straight away under the hub's current procedure, and needs a summary of what happened. This sheet is a record, not an alert: nobody is notified from it, and uploading it does not open urgent cases in EMHIP.", None),
    ("", None),
    ("Handing the file over", "h"),
    ("Send the whole workbook (.xlsx) to the EMHIP team securely. Do not email it unencrypted: it holds personal and health data. The EMHIP team will run a test upload (a 'dry run'), send back any rows that need correcting, then load it.", None),
    ("If you upload it yourselves, guests first, then contacts: open the sheet, File > Save As > 'CSV UTF-8 (Comma delimited)', then Settings > Data migration, choose Guests or Contacts, Validate (dry run), then Import. Contacts only find guests that are already in EMHIP.", None),
]
ws.column_dimensions["A"].width = 120
for i, (text, style) in enumerate(readme, start=1):
    c = ws.cell(row=i, column=1, value=text)
    c.alignment = Alignment(wrap_text=True, vertical="top")
    if style == "title":
        c.font = Font(bold=True, size=16, color="1F4E79")
    elif style == "h":
        c.font = Font(bold=True, size=12, color="1F4E79")

# ---- Lists ----
lists_ws = wb.create_sheet("Lists")
for col, (name, values) in enumerate(LISTS.items(), start=1):
    letter = get_column_letter(col)
    h = lists_ws.cell(row=1, column=col, value=name)
    h.font = HEAD_FONT
    h.fill = HEAD_FILL
    for r, v in enumerate(values, start=2):
        lists_ws.cell(row=r, column=col, value=v)
    lists_ws.column_dimensions[letter].width = max(16, max(len(v) for v in values) + 2)
    wb.defined_names[f"lst_{name}"] = DefinedName(
        f"lst_{name}", attr_text=f"Lists!${letter}$2:${letter}${len(values) + 1}")
lists_ws.protection.sheet = True


def build(title, cols, index):
    sh = wb.create_sheet(title, index)
    for i, (name, kind, lst, prompt) in enumerate(cols, start=1):
        letter = get_column_letter(i)
        c = sh.cell(row=1, column=i, value=name)
        c.font, c.fill = HEAD_FONT, HEAD_FILL
        dim = sh.column_dimensions[letter]
        dim.width = 44 if name in ("notes", "summary", "actions_next_steps") else max(16, len(name) + 4)
        dim.number_format = DATE if kind == "date" else TEXT
        rng = f"{letter}2:{letter}{MAX_ROW}"
        if kind == "list":
            dv = DataValidation(type="list", formula1=f"=lst_{lst}", allow_blank=True,
                                showErrorMessage=True, errorTitle="Not in the list",
                                error="Please pick a value from the drop-down.")
        elif kind == "date":
            dv = DataValidation(type="date", operator="between", formula1="DATE(1900,1,1)",
                                formula2="DATE(2100,12,31)", allow_blank=True, showErrorMessage=True,
                                errorTitle="Not a date", error="Enter a date, e.g. 2026-12-14 or 14/12/2026.")
        else:
            dv = DataValidation(allow_blank=True)
        if prompt:
            dv.promptTitle = name[:32]
            dv.prompt = prompt[:255]
            dv.showInputMessage = True
        dv.add(rng)
        sh.add_data_validation(dv)
    sh.freeze_panes = "B2"
    return sh


build("New guests", GUEST_COLS, 1)
build("Contacts", CONTACT_COLS, 2)
wb.save(OUT)
print("saved", OUT)
