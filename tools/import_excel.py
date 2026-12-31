"""Import the lab's yearly 'facture' workbook into seed/local.json (never committed).

usage: python tools/import_excel.py "facture sam (26).xlsx" 2026 seed/local.json "Nom Prénom" "MF"
"""
import calendar, collections, datetime, json, pathlib, re, sys, unicodedata
import openpyxl

# corrections propres au laboratoire (noms collés, orthographes différentes) : fichier local, jamais sur GitHub
names_file = pathlib.Path(sys.argv[3]).with_name("names.local.json")
FIX = json.loads(names_file.read_text(encoding="utf-8")) if names_file.exists() else {}
ALIAS, FIRST, CITIES, CITY_FIX = FIX.get("alias", {}), FIX.get("first_names", []), FIX.get("cities_in_name", []), FIX.get("city_fix", {})

src, YEAR, out = sys.argv[1], int(sys.argv[2]), sys.argv[3]
wb = openpyxl.load_workbook(src, data_only=True)


def clean(v):
    return re.sub(r"\s+", " ", str(v)).strip() if v is not None else ""


def key(s):
    s = unicodedata.normalize("NFD", s.lower())
    return re.sub(r"[^a-z]", "", "".join(c for c in s if not unicodedata.combining(c)))


# ---- price lists: sheet "Dr<year>", blocks of [n, designation, price] under a doctor name
RENAME = {
    "C I V Céramique": "CIV Céramique", "C I V Résine": "CIV Résine", "C C M": "CCM", "C C": "CC", "C C R": "CCR",
    "P P A 1 dent": "PPA 1 dent", "P P A chaque dent +": "PPA dent suppl.", "P P A chaque dt +": "PPA dent suppl.",
    "P T <>": "PT > et <", "P T< >": "PT > et <", "P T": "PT", "O D F": "ODF", "Ful Zircone": "Full Zircone",
}
ws = wb[f"Dr{YEAR}"]
types, doctors = [], []
for name_row in (1, 24):
    for col in range(5, ws.max_column + 1):
        name = clean(ws.cell(name_row, col).value)
        if not name or clean(ws.cell(name_row + 1, col).value) != "Désignation":
            continue
        prices = {}
        for r in range(name_row + 2, name_row + 23):
            t, p = clean(ws.cell(r, col).value), ws.cell(r, col + 1).value
            if not t or t == "Désignation":
                continue
            t = RENAME.get(t, t)
            if t not in types:
                types.append(t)
            if isinstance(p, (int, float)):
                prices[t] = p
        city = ""
        for c in CITIES:  # la ville est parfois collée au nom
            if name.endswith(" " + c):
                name, city = name[: -len(c) - 1], c
        for f in FIRST:  # « Prénom NOM » → « NOM Prénom »
            if name.startswith(f + " "):
                name = name[len(f) + 1 :] + " " + f
        doctors.append({"name": name, "city": city, "place": "", "prices": prices})

# ---- monthly blocks: a header row with Date | N° | Qte | description ...


def find_doctor(full):
    k = key(full)
    for d in doctors:
        toks = [key(t) for t in d["name"].split()]
        hits = sum(1 for t in toks if len(t) > 2 and (t in k or ALIAS.get(t, "~") in k))
        need = 1 if any(len(t) > 5 and t in k for t in toks) else 2
        if hits >= need:
            return d
    return None


rows, months, report = [], [], []
for w in wb.worksheets:
    if not re.search(r"20\d\d|\(2\)", w.title) or re.match(r"(Dr\d|ANNEE|PPA)", w.title):
        continue
    for hr in range(1, 40):
        heads = [c for c in range(1, w.max_column) if clean(w.cell(hr, c).value) == "Date"
                 and clean(w.cell(hr, c + 1).value).startswith("N°")]
        if heads:
            break
    else:
        continue
    for c in heads:
        up = [clean(w.cell(r, k).value) for r in range(max(1, hr - 6), hr) for k in range(c, c + 9)]
        doc_name = next((up[i] for i in range(len(up)) if up[i] and i and "Docteur" in " ".join(up[max(0, i - 4):i])), "")
        stamp = next((m for t in up if (m := re.search(r"^(.*?)\s*le\s+(\d+)/(\d+)/(\d{4})", t))), None)
        d = find_doctor(w.title + " " + doc_name)
        if d and stamp:
            t = re.sub(r"\(.*?\)|20\d\d-?|^Dr", "", w.title).split()
            d["city"] = d["city"] or CITY_FIX.get(t[-1], t[-1])
            d["place"] = d["place"] or stamp[1]
        if not stamp or int(stamp[4]) != YEAR:
            continue
        month, city = int(stamp[3]), stamp[1]
        block, total, blanks = [], None, 0
        for r in range(hr + 1, hr + 62):
            date, num, qty, desc, dents, teinte, pu, pt = [w.cell(r, c + i).value for i in range(8)]
            if isinstance(pt, (int, float)) and num is None and desc is None and pt and pu in (None, "Total", "Total "):
                total = pt
                break
            if num is None and not desc and qty is None:
                continue
            block.append((date, num, qty, clean(desc), clean(dents), clean(teinte), pu, pt))
        used = [b for b in block if b[1] is not None or (b[7] or 0)]
        if not used:
            continue
        s = round(sum((b[7] or 0) for b in used if isinstance(b[7], (int, float))), 3)
        report.append((w.title.strip(), month, len(used), s, total, d["name"] if d else "?? " + doc_name))
        if not d:
            continue
        # sous le total : « Reste 7/26 » (report), « Av 8/26 » ou « _ » (avances)
        reste, avances = 0, []
        for k in range(r + 1, r + 9):
            lab_, v = clean(w.cell(k, c + 6).value), w.cell(k, c + 7).value
            if not isinstance(v, (int, float)) or not v:
                continue
            if re.match(r"Reste \d", lab_):
                reste = v
            elif re.match(r"(Av\b|_$)", lab_):
                avances.append({"label": re.sub(r"^(Av|_)\s*", "", lab_), "amount": v})
        if reste or avances:
            months.append({"doctor": d["name"], "year": YEAR, "month": month, "reste": reste, "avances": avances})
        for date, num, qty, desc, dents, teinte, pu, pt in used:
            iso = date.strftime("%Y-%m-%d") if isinstance(date, datetime.datetime) else ""
            annule = "annul" in desc.lower()
            rows.append({
                "doctor": d["name"], "year": YEAR, "month": month, "date": iso,
                "num": int(num) if isinstance(num, (int, float)) else None,
                "sf": None if isinstance(num, (int, float)) else (clean(num) or "SF"),
                "qty": qty if isinstance(qty, (int, float)) else None, "desc": desc, "dents": dents,
                "teinte": teinte, "pu": pu if isinstance(pu, (int, float)) else None, "annule": annule})

for r in report:
    flag = "" if r[4] is None or abs((r[3] or 0) - r[4]) < .01 else "   <-- total differs"
    print(f"{r[0][:32]:33} m{r[1]:<3} rows {r[2]:<3} sum {r[3]:<8} excel {r[4]}  {r[5]}{flag}")
owners = collections.defaultdict(lambda: collections.Counter())
for r in rows:
    if r["num"]:
        owners[(r["num"] - 1) // 50][r["doctor"]] += 1
print("\nbooks:")
for b in sorted(owners):
    print(f"  {b*50+1}-{b*50+50}", dict(owners[b]), "<-- SHARED" if len(owners[b]) > 1 else "")
print("\ndoctors", len(doctors), [(d["name"], d["city"], len(d["prices"])) for d in doctors])
settings = {"labName": "Smart Dental Concept", "owner": sys.argv[4], "mf": sys.argv[5]}
print("reste/avances", months)
json.dump({"settings": settings, "months": months, "types": types, "doctors": doctors, "rows": rows}, open(out, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
