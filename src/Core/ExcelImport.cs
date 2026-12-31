using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;

namespace SmartDental.Core;

/// <summary>
/// Lit un classeur « facture » du laboratoire : une feuille par docteur, un bloc par mois
/// (Date | N° | Qte | description | designation | teinte | P U | P T) et une feuille de prix « Dr2026 ».
/// </summary>
public static partial class ExcelImport
{
    public sealed record Row(DateTime? Date, int? Num, string? Sf, decimal? Qty, string Desc, string Teeth, string Shade, decimal? Price, bool Cancelled);
    /// <summary>Un mois d'un docteur. Stamp vide : pas de date lisible.</summary>
    public sealed record Block(string Sheet, string DoctorName, string Place, int Year, int Month, List<Row> Rows, decimal Sum, decimal? Total, decimal Reste, List<Avance> Avances, int Blank);
    public sealed record PriceList(string Doctor, Dictionary<string, decimal> Prices, List<string> Types);
    public sealed record Book(List<PriceList> Prices, List<Block> Blocks);

    static readonly Dictionary<string, string> Rename = new()
    {
        ["c i v ceramique"] = "CIV Céramique", ["c i v resine"] = "CIV Résine", ["c c m"] = "CCM", ["c c"] = "CC", ["c c r"] = "CCR",
        ["p p a 1 dent"] = "PPA 1 dent", ["p p a chaque dent +"] = "PPA dent suppl.", ["p p a chaque dt +"] = "PPA dent suppl.", ["chaque dent"] = "PPA Flexite dent suppl.",
        ["stilitte ch dent +"] = "Stilitte dent suppl.", ["p t <>"] = "PT > et <", ["p t < >"] = "PT > et <", ["p t< >"] = "PT > et <", ["p t"] = "PT", ["o d f"] = "ODF", ["ful zircone"] = "Full Zircone",
    };

    // les valeurs déjà calculées par Excel : aucune formule n'est recalculée ici
    static XLCellValue Val(IXLWorksheet w, int r, int c) => w.Cell(r, c).CachedValue;
    static string Str(IXLWorksheet w, int r, int c) => Val(w, r, c) is var v && (v.IsBlank || v.IsError) ? "" : Spaces().Replace(v.IsNumber ? v.GetNumber().ToString(CultureInfo.InvariantCulture) : v.ToString(CultureInfo.InvariantCulture), " ").Trim();
    static decimal? Num(IXLWorksheet w, int r, int c) => Val(w, r, c) is { IsNumber: true } v && Math.Abs(v.GetNumber()) < 1e9 ? Math.Round((decimal)v.GetNumber(), 3) : null;

    public static Book Read(Stream file)
    {
        using var wb = new XLWorkbook(file);
        var blocks = new List<Block>();
        foreach (var w in wb.Worksheets) blocks.AddRange(Blocks(w));
        // la feuille de prix la plus récente : « Dr2026 » avant « Dr »
        var sheet = wb.Worksheets.Where(w => PriceSheet().IsMatch(w.Name.Trim())).OrderByDescending(w => w.Name.Trim()).FirstOrDefault();
        return new(sheet == null ? [] : Prices(sheet), blocks);
    }

    static List<PriceList> Prices(IXLWorksheet w)
    {
        var list = new List<PriceList>();
        int cols = w.LastColumnUsed()?.ColumnNumber() ?? 0, rows = w.LastRowUsed()?.RowNumber() ?? 0;
        for (int r = 1; r < rows; r++)
            for (int c = 1; c <= cols; c++)
            {
                if (Str(w, r, c) is not { Length: > 0 } name || Text.Norm(name) == "designation" || Text.Norm(Str(w, r + 1, c)) != "designation") continue;
                var (prices, types) = (new Dictionary<string, decimal>(), new List<string>());
                for (int k = r + 2; k <= rows && Str(w, k, c) is { Length: > 0 } t && Text.Norm(Str(w, k + 1, c)) != "designation"; k++)
                {
                    t = Rename.GetValueOrDefault(Text.Norm(t), t);
                    if (!types.Contains(t)) types.Add(t);
                    if (Num(w, k, c + 1) is { } p) prices[t] = p;
                }
                if (types.Count > 0) list.Add(new(name, prices, types));
            }
        return list;
    }

    static IEnumerable<Block> Blocks(IXLWorksheet w)
    {
        int cols = w.LastColumnUsed()?.ColumnNumber() ?? 0, last = w.LastRowUsed()?.RowNumber() ?? 0;
        for (int hr = 1; hr <= Math.Min(40, last); hr++)
        {
            var heads = Enumerable.Range(1, cols).Where(c => Str(w, hr, c) == "Date" && Str(w, hr, c + 1).StartsWith("N°")).ToList();
            if (heads.Count == 0) continue;
            return heads.Select(c => ReadBlock(w, hr, c, last)).ToList();
        }
        return [];
    }

    static Block ReadBlock(IXLWorksheet w, int hr, int c, int last)
    {
        string doctor = "", place = "";
        int year = 0, month = 0;
        for (int r = Math.Max(1, hr - 6); r < hr; r++)
            for (int k = c; k < c + 9; k++)
            {
                var s = Str(w, r, k);
                if (s.StartsWith("Docteur:") || s.StartsWith("Docteur :"))
                    doctor = Enumerable.Range(k + 1, 6).Select(x => Str(w, r, x)).FirstOrDefault(x => x != "") ?? "";
                else if (Stamp().Match(s) is { Success: true } m && int.Parse(m.Groups[2].Value) is >= 1 and <= 12 and var mm)
                    (place, month, year) = (m.Groups[1].Value.Trim(), mm, int.Parse(m.Groups[3].Value));
            }

        var rows = new List<Row>();
        decimal sum = 0;
        decimal? total = null;
        int blank = 0, end = hr + 1, lastUsed = hr;
        for (; end <= Math.Min(last, hr + 61); end++)
        {
            var desc = Str(w, end, c + 3);
            string num = Str(w, end, c + 1), pu = Str(w, end, c + 6);
            decimal? qty = Num(w, end, c + 2), price = Num(w, end, c + 6), amount = Num(w, end, c + 7);
            if (amount is not (null or 0) && num == "" && desc == "" && (pu == "" || Text.Norm(pu) == "total")) { total = amount; break; }
            if (num == "" && desc == "" && qty == null) continue;
            if (num == "" && (amount ?? 0) == 0) { blank++; continue; }   // modèle vidé : ni numéro ni montant
            if (price == null && amount is { } a && a != 0) (qty, price) = (qty is null or 0 ? 1 : qty, Math.Round(a / (qty is null or 0 ? 1 : qty.Value), 3));
            if (num == "" && end - lastUsed > 4) continue;                                  // petit calcul écrit loin sous la facture
            lastUsed = end;
            sum += amount ?? 0;
            var date = Val(w, end, c) is { IsDateTime: true } d ? d.GetDateTime().Date : (DateTime?)null;
            int? n = Num(w, end, c + 1) is { } v && v == Math.Truncate(v) && v is > 0 and < 1_000_000 ? (int)v : null;
            rows.Add(new(date, n, n == null ? (num == "" ? "SF" : num) : null, qty, desc, Str(w, end, c + 4), Str(w, end, c + 5), price, Text.Norm(desc).Contains("annul")));
        }

        // sous le total : « Reste 7/26 » (report), « Av 8/26 » ou « _ » (avances)
        decimal reste = 0;
        var avances = new List<Avance>();
        if (total != null)
            for (int r = end + 1; r <= end + 8; r++)
            {
                var label = Str(w, r, c + 6);
                if (Num(w, r, c + 7) is not { } v || v == 0) continue;
                if (Carry().IsMatch(label)) reste = v;
                else if (Paid().IsMatch(label)) avances.Add(new(Paid().Replace(label, "").Trim(), v));
            }
        return new(w.Name.Trim(), doctor, place, year, month, rows, Math.Round(sum, 3), total, reste, avances, blank);
    }

    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"^Dr ?(20\d\d)?$")] private static partial Regex PriceSheet();
    [GeneratedRegex(@"^(.*?)\s*\ble\s*:?\s*\d+/(\d+)/(\d{4})")] private static partial Regex Stamp();
    [GeneratedRegex(@"^Reste \d")] private static partial Regex Carry();
    [GeneratedRegex(@"^(Av\b|_$)")] private static partial Regex Paid();
}

/// <summary>Ce que l'import va faire. Rien n'est écrit avant Apply.</summary>
public sealed class ImportPlan
{
    internal sealed record MonthPlan(ExcelImport.Block Block, string Doctor, List<ExcelImport.Row> Add, List<(Line Line, ExcelImport.Row Row)> Fill, bool Money);
    internal readonly List<MonthPlan> Months = [];
    internal readonly List<(string Doctor, string City, string Place)> NewDoctors = [];
    internal readonly List<(string Doctor, string Type, decimal? Price)> NewPrices = [];

    public int Added => Months.Sum(m => m.Add.Count);
    public int Filled => Months.Sum(m => m.Fill.Count);
    public int DoctorsAdded => NewDoctors.Count;
    public int PricesAdded => NewPrices.Count(p => p.Price != null);
    public int Known { get; internal set; }
    public bool Empty => Added + Filled + DoctorsAdded + NewPrices.Count == 0 && !Months.Any(m => m.Money);
    /// <summary>Une phrase par docteur et par année.</summary>
    public IEnumerable<string> Summary => Months.Where(m => m.Add.Count + m.Fill.Count > 0).GroupBy(m => (m.Doctor, m.Block.Year)).OrderBy(g => g.Key.Year).ThenBy(g => g.Key.Doctor)
        .Select(g => $"{g.Key.Year}  Dr {g.Key.Doctor} : {g.Sum(m => m.Add.Count + m.Fill.Count)} lignes");
    /// <summary>Ce qui n'est pas importé, et pourquoi.</summary>
    public List<string> Notes { get; } = [];
}

public sealed partial class Lab
{
    static List<string> NameParts(string s) => Letters().Split(Text.Norm(s)).Where(t => t.Length > 2 && t != "dr").ToList();
    static bool Alike(string a, string b)
    {
        if (a == b) return true;
        if (Math.Min(a.Length, b.Length) < 5 || Math.Abs(a.Length - b.Length) > 1) return false;
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
            for (int j = 1; j <= b.Length; j++)
                d[i, j] = Math.Min(Math.Min(d[i - 1, j], d[i, j - 1]) + 1, d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
        return d[a.Length, b.Length] <= 1;
    }

    /// <summary>Les noms ne sont pas toujours écrits pareil (Mariam / Mariem) : la plus grande partie du nom doit correspondre.</summary>
    static string? MatchDoctor(IEnumerable<string> names, string text)
    {
        var words = NameParts(text);
        return names.Select(n => (Name: n, Parts: NameParts(n))).Where(x => x.Parts.Count > 0)
            .Select(x => (x.Name, Score: (double)x.Parts.Where(p => words.Any(w => Alike(p, w))).Sum(p => p.Length) / x.Parts.Sum(p => p.Length)))
            .Where(x => x.Score >= 0.6).OrderByDescending(x => x.Score).Select(x => x.Name).FirstOrDefault();
    }

    static string FicheKey(ExcelImport.Row r) => $"{r.Num}|{Text.Norm(r.Desc)}";

    public ImportPlan PlanImport(ExcelImport.Book book)
    {
        var plan = new ImportPlan();
        var names = Doctors.Select(d => d.Name).ToList();
        foreach (var b in book.Prices)
        {
            var name = MatchDoctor(names, b.Doctor);
            if (name == null) { names.Add(name = b.Doctor); plan.NewDoctors.Add((name, "", "")); }
            var known = Doctors.FirstOrDefault(d => d.Name == name);
            foreach (var t in b.Types)
            {
                var type = FindTariff(t);
                var price = b.Prices.TryGetValue(t, out var p) ? p : (decimal?)null;
                // un prix déjà dans le programme n'est jamais remplacé
                if (type != null && (price == null || known?.Prices.ContainsKey(type.Id) == true)) continue;
                plan.NewPrices.Add((name, t, price));
            }
        }

        // une fiche recopiée dans un mois suivant (facture cumulée) : seule la dernière compte
        var periods = book.Blocks.SelectMany(b => b.Rows.Where(r => r.Num != null && r.Desc != "").Select(r => (Key: (MatchDoctor(names, b.Sheet + " " + b.DoctorName), FicheKey(r)), Period: b.Year * 12 + b.Month)))
            .ToLookup(x => x.Key, x => x.Period);
        foreach (var b in book.Blocks.OrderBy(b => b.Year * 12 + b.Month))
        {
            var title = $"« {b.Sheet} »" + (b.Year > 0 ? $" {b.Month:00}/{b.Year}" : "");
            if (b.Rows.Count == 0) continue;
            if (b.Sum == 0 && b.Rows.All(r => r.Qty == null)) { plan.Notes.Add($"{title} : {b.Rows.Count} numéros sans travail ni montant."); continue; }
            var name = MatchDoctor(names, b.Sheet + " " + b.DoctorName);
            if (name == null && NameParts(b.DoctorName).Count > 0) { names.Add(name = b.DoctorName); plan.NewDoctors.Add((name, "", b.Place)); }
            if (name == null || b.Year < FirstYear) { plan.Notes.Add($"{title} : {b.Rows.Count} lignes sans {(name == null ? "nom de docteur" : "date de facture")}."); continue; }

            var doctor = Doctors.FirstOrDefault(d => d.Name == name);
            var here = doctor == null ? [] : MonthLines(doctor.Id, b.Year, b.Month);
            int period = b.Year * 12 + b.Month, twice = 0;
            var add = new List<ExcelImport.Row>();
            var fill = new List<(Line, ExcelImport.Row)>();
            foreach (var r in b.Rows)
            {
                if (r.Num != null && r.Desc != "" && periods[(name, FicheKey(r))].Any(p => p > period && p - period <= 4)) { twice++; continue; }
                var same = here.Where(l => r.Num != null ? l.Num == r.Num : l.Num == null && l.Sf == r.Sf).ToList();
                if (same.Count == 0) add.Add(r);
                else if (r.Desc != "" && same.Find(l => !l.IsDone && fill.All(f => f.Item1 != l)) is { } waiting && ReceivedElsewhere(waiting) == null) fill.Add((waiting, r));
                else plan.Known++;
            }
            if (twice > 0) plan.Notes.Add($"{title} : {twice} fiches recopiées dans un mois suivant, comptées une seule fois.");
            if (b.Total is { } t && Math.Abs(t - b.Sum) > 0.01m) plan.Notes.Add($"{title} : le total Excel ({Text.Money(t)}) n'est pas la somme des lignes ({Text.Money(b.Sum)}).");
            bool money = (b.Reste != 0 || b.Avances.Count > 0) && (doctor == null || Balance(doctor.Id, b.Year, b.Month).IsPlain);
            plan.Months.Add(new(b, name, add, fill, money));
        }
        if (book.Blocks.Sum(b => b.Blank) is var blank and > 0) plan.Notes.Add($"{blank} lignes d'anciens modèles vidés (ni numéro ni montant).");
        return plan;
    }

    public void ApplyImport(ImportPlan plan) => _db.InTransaction(() =>
    {
        foreach (var (name, city, place) in plan.NewDoctors) AddDoctor(name, city, place);
        foreach (var g in plan.NewPrices.GroupBy(p => p.Type))
        {
            // tarif général d'un nouveau travail = le prix le plus courant entre les docteurs
            var usual = g.Where(p => p.Price != null).GroupBy(p => p.Price).OrderByDescending(x => x.Count()).FirstOrDefault()?.Key;
            var type = FindTariff(g.Key) ?? AddType(g.Key, usual)!;
            if (type.Price == null && usual != null) SetPrice(null, type, usual);
            foreach (var p in g) if (p.Price != null) SetPrice(Doctors.First(d => d.Name == p.Doctor), type, p.Price);
        }
        foreach (var m in plan.Months)
        {
            var (b, d) = (m.Block, Doctors.First(x => x.Name == m.Doctor));
            for (int y = _years.Keys.Max() + 1; y <= b.Year; y++) EnsureYear(y);
            if (d.Place == "" && b.Place != "") { d.Place = b.Place; SaveDoctor(d); }
            foreach (var r in m.Add)
            {
                if (r.Num is { } n) AssignBook(b.Year, BookStart(n), d.Id);
                Add(Fill(new Line { DoctorId = d.Id, Year = b.Year, Month = b.Month, BookYear = b.Year, Num = r.Num, Sf = r.Sf }, r));
            }
            foreach (var (l, r) in m.Fill) Save(Fill(l, r));
            if (!m.Money) continue;
            if (b.Reste != 0) SetReste(d.Id, b.Year, b.Month, b.Reste);
            if (b.Avances.Count > 0) SetAvances(d.Id, b.Year, b.Month, b.Avances);
        }
    });

    static Line Fill(Line l, ExcelImport.Row r)
    {
        (l.Date, l.Qty, l.Desc, l.Teeth, l.Shade, l.Price, l.Cancelled) = (r.Date ?? l.Date, r.Qty, r.Desc, r.Teeth, r.Shade, r.Price, r.Cancelled);
        return l;
    }

    [GeneratedRegex(@"[^\p{L}]+")] private static partial Regex Letters();
}
