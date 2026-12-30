"""Finds and repairs the characters INFORM's ISO-8859-1 export turned into "?".

Shared by build_inform_review.py (which shows the client each proposed fix) and
prepare_inform_package.py (which applies it), so what was reviewed is what gets imported.
"""

import re

CONTRACTION = re.compile(r"(s|t|m|d|ll|ve|re)\b", re.I)
RANGE_WORDS = re.compile(r"(mon|tues|wednes|thurs|fri|satur|sun)day|jan(uary)?|feb(ruary)?|mar(ch)?|apr(il)?|may|june?"
                         r"|july?|aug(ust)?|sept?(ember)?|oct(ober)?|nov(ember)?|dec(ember)?", re.I)
FIX = {  # kind -> (replacement, label used in the Proposed fix column)
    "apostrophe": ("’", "apostrophe ’"),
    "dash": ("–", "dash –"),
    "open": ("“", "quote “”"),
    "close": ("”", "quote “”"),
    "bullet": ("•", "bullet •"),
    "lost": (None, "lost text (other script or emoji)"),
    "unclear": (None, "check by eye"),
    "genuine": (None, "genuine ?"),
}


def classify(text):
    """[(start, end, kind)] for every run of '?' in text."""
    out, quote_open = [], None  # position of an unclosed opening quote
    for m in re.finditer(r"\?+", text):
        s, e, run = m.start(), m.end(), m.end() - m.start()
        b = text[s - 1] if s else "\n"
        a = text[e] if e < len(text) else "\n"
        window = text[max(0, s - 12):e + 12]
        if "\n" in text[max(0, s - 1):s]:
            quote_open = None
        density = window.count("?")
        if re.match(r"[\w.-]+=", text[e:]) and "/" in text[max(0, s - 60):s]:
            kind = "genuine"                                   # ?domain= in a link
        elif run > 1:
            kind = "genuine" if (b.isalnum() or b == ")") and (a in " \n\r\t.,!)" and density <= run + 1) else "lost"
        elif density >= 4:
            kind = "lost"                                      # a single ? inside other-script text
        elif (b.isdigit() or text[max(0, s - 2):s].lower() in ("am", "pm")) and (a.isdigit() or a in "£$"):
            kind = "dash"                                      # 5?7, 9am?5pm, £300?£400
        elif b.isdigit() and re.match(r"s\b", text[e:]):
            kind = "apostrophe"                                # 20?s
        elif b.isalpha() and a.isalpha() and RANGE_WORDS.fullmatch(re.search(r"\w*$", text[:s]).group()) \
                and RANGE_WORDS.fullmatch(re.match(r"\w*", text[e:]).group()):
            kind = "dash"                                      # Monday?Friday, Jan?Mar
        elif b.isalpha() and a.isalpha():
            kind = "apostrophe" if CONTRACTION.match(text[e:]) or text[max(0, s - 2):e + 2].lower() == "ma?am" else "unclear"
        elif b.isalpha() and a.isdigit():
            kind = "apostrophe" if re.match(r"\d\d\b", text[e:]) and not re.match(r"\d\d\d", text[e:]) else "unclear"
        elif b in " \t" and a in " \t":
            after = text[e + 1:e + 2]
            if a == "\t" or (b == " " and text[max(0, s - 2):s - 1] in (" ", "\t", ":")):
                kind = "bullet"                                # "  ? item" after a line gap
            elif after and not after.isspace():
                kind = "dash"                                  # Mood ? he says -> Mood – he says
            else:
                kind = "lost"                                  # "session ?   Take care": an emoji or symbol
        elif b in "\n\r" and a in " \t":
            kind = "bullet"
        elif b in " \n\r\t(\"'" and a.isdigit():
            kind = "unclear"                                   # ?50.00: probably a currency sign
        elif b in " \n\r\t(\"'" and a.isalpha():
            kind, quote_open = "open", s
        elif (b.isalnum() or b in ".!,)") and (a in " .,;:)!\n\r\t-\"'"):
            nxt = text[e:].lstrip(" ")
            if quote_open is not None and a != "\t" and s - quote_open < 160:
                kind, quote_open = "close", None
            elif b in ".!,":
                kind = "close"
            elif a in ".;,":
                kind = "close"
            elif a == " " and b == "s" and nxt[:1].islower() and not text[e:].startswith("  "):
                kind = "apostrophe"                            # weeks? minimum -> weeks’ minimum
            elif a == " " and nxt[:1].islower() and not text[e:].startswith("  "):
                kind = "unclear"
            else:
                kind = "genuine"                               # ? then capital, end, tab, ':', '-'
        else:
            kind = "unclear"
        out.append((s, e, kind))
    return out


def repair(text):
    """Applies the proposed fixes. Lost passages become a marker; unclear and genuine "?" stay."""
    out, pos = [], 0
    for s, e, kind in classify(text):
        out.append(text[pos:s])
        if FIX[kind][0]:
            out.append(FIX[kind][0] * (e - s))
        elif kind == "lost":
            out.append("\u27e8lost\u27e9")
        else:
            out.append(text[s:e])
        pos = e
    out.append(text[pos:])
    # Other-script text exports as many short runs of "?"; one marker says as much as twenty.
    return re.sub("\u27e8lost\u27e9(?:[\\s.,;:!-]*\u27e8lost\u27e9)*", "[text lost in the INFORM export]", "".join(out))
