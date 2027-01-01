using System.Text.RegularExpressions;

namespace SmartDental.Core;

public sealed record DoctorStat(Doctor Doctor, decimal Total, IReadOnlyList<decimal> Months);
/// <summary>Average, Low et High : prix réellement facturés à l'unité.</summary>
public sealed record WorkStat(string Name, decimal Qty, decimal Total, decimal Average, decimal Low, decimal High);
/// <summary>Nombre de pièces d'un travail, mois par mois (la quantité des lignes, pas le montant).</summary>
public sealed record WorkCount(string Name, IReadOnlyList<decimal> Months, decimal Total);
public sealed record PriceGap(Doctor Doctor, string Work, decimal Tariff, decimal Charged, int Lines);

/// <summary>Chiffres du tableau de bord. Month et Doctor vides : toute l'année, tous les docteurs.</summary>
public sealed record Stats(int Year, int? Month, long? DoctorId, decimal Total, decimal Average, int Fiches, int Held, decimal Paid,
    decimal Before, IReadOnlyList<decimal> Months, IReadOnlyList<DoctorStat> Doctors, IReadOnlyList<WorkStat> Works, IReadOnlyList<PriceGap> Gaps, IReadOnlyList<WorkCount> Counts);

public static partial class WorkFamily
{
    public const string Mixed = "Travaux combinés", Other = "Autres";
    static readonly (string Name, Regex Is)[] All =
    [
        ("PPA Flexite", Flex()), ("Stilitte", Metal()), ("Zircone", Zir()), ("CIV", Civ()), ("CCM", Ccm()), ("CC", Cc()), ("PT", Pt()), ("Réparation", Repair()),
        ("Adjonction", Adj()), ("Provisoire", Prov()), ("Rebasage", Reb()), ("Jaquette", Jak()), ("Facette", Fac()), ("Gouttière", Gout()), ("PMMA", Pmma()), ("PPA", PpaWord()),
    ];

    /// <summary>« PPA &lt; 6 dents » → PPA, « full Zirconne » → Zircone, « PT + PPA » → Travaux combinés.</summary>
    public static string Of(string desc)
    {
        var s = Text.Norm(desc);
        var hits = All.Where(f => f.Is.IsMatch(s)).Select(f => f.Name).ToList();
        if (hits.Contains("PPA Flexite") || hits.Contains("Stilitte")) hits.Remove("PPA");
        if (hits.Contains("Réparation")) { if (!s.Contains('+')) return "Réparation"; }      // « Réparation PPA »
        if (hits.Contains("Zircone")) hits.Remove("CC");
        return hits.Count == 1 ? hits[0] : hits.Count > 1 ? Mixed : Implant().IsMatch(s) ? "Implant" : Pei().IsMatch(s) ? "PEI" : Other;
    }

    [GeneratedRegex(@"\bflex")] private static partial Regex Flex();
    [GeneratedRegex(@"\bst[ie]l+it|\bchas+i")] private static partial Regex Metal();
    [GeneratedRegex(@"\bzir")] private static partial Regex Zir();
    [GeneratedRegex(@"\bc ?i ?v")] private static partial Regex Civ();
    [GeneratedRegex(@"\bccm")] private static partial Regex Ccm();
    [GeneratedRegex(@"\bcc[rc]?\b")] private static partial Regex Cc();
    [GeneratedRegex(@"\bpt\b|^total")] private static partial Regex Pt();
    [GeneratedRegex(@"\brepar")] private static partial Regex Repair();
    [GeneratedRegex(@"\bad(j|onc)")] private static partial Regex Adj();
    [GeneratedRegex(@"\bprovi")] private static partial Regex Prov();
    [GeneratedRegex(@"\breba[sz]")] private static partial Regex Reb();
    [GeneratedRegex(@"\bja[ck]")] private static partial Regex Jak();
    [GeneratedRegex(@"\bfacet")] private static partial Regex Fac();
    [GeneratedRegex(@"\bgout")] private static partial Regex Gout();
    [GeneratedRegex(@"\bpmma")] private static partial Regex Pmma();
    [GeneratedRegex(@"\bppa")] private static partial Regex PpaWord();
    [GeneratedRegex(@"\bimplan")] private static partial Regex Implant();
    [GeneratedRegex(@"\bpei\b")] private static partial Regex Pei();
}

public sealed partial class Lab
{
    /// <summary>La dernière année qui a des montants : en janvier, l'année neuve est encore vide.</summary>
    public int LastBusyYear => _lines.Where(l => l.Amount != 0).Select(l => l.Year).DefaultIfEmpty(Years.Max()).Max();

    public Stats Stats(int year, int? month = null, long? doctorId = null)
    {
        var ofYear = _lines.Where(l => l.Year == year).ToList();
        var mine = ofYear.Where(l => doctorId == null || l.DoctorId == doctorId).ToList();
        var scope = mine.Where(l => month == null || l.Month == month).ToList();
        var done = scope.Where(l => l.IsDone && !l.Cancelled).ToList();
        decimal[] ByMonth(IEnumerable<Line> lines) { var t = new decimal[12]; foreach (var l in lines) t[l.Month - 1] += l.Amount; return t; }

        var months = ByMonth(mine);
        decimal total = scope.Sum(l => l.Amount);
        int busy = months.Count(m => m != 0);
        // comparaison : l'année d'avant, ou le mois d'avant
        int before = month is { } m0 ? year * 12 + m0 - 1 : 0;
        decimal previous = _lines.Where(l => (doctorId == null || l.DoctorId == doctorId) && (month == null ? l.Year == year - 1 : l.Period == before)).Sum(l => l.Amount);

        var doctors = ofYear.GroupBy(l => l.DoctorId).Select(g => new DoctorStat(Doctor(g.Key), g.Where(l => month == null || l.Month == month).Sum(l => l.Amount), ByMonth(g)))
            .Where(d => d.Months.Any(x => x != 0)).OrderByDescending(d => d.Total).ThenBy(d => d.Doctor.Name).ToList();

        var works = done.GroupBy(l => WorkFamily.Of(l.FullDesc)).Where(g => g.Any(l => l.Amount != 0)).Select(g =>
        {
            var paidFor = g.Where(l => l.Amount != 0).ToList();      // une ligne sans prix compte comme pièce, pas dans la moyenne
            decimal q = paidFor.Sum(l => l.Qty ?? 0), sum = g.Sum(l => l.Amount);
            return new WorkStat(g.Key, g.Sum(l => l.Qty ?? 0), sum, q == 0 ? 0 : Math.Round(sum / q, 1), paidFor.Min(l => l.Price ?? 0), paidFor.Max(l => l.Price ?? 0));
        }).OrderBy(w => w.Name == WorkFamily.Other).ThenByDescending(w => w.Total).ToList();

        var gaps = done.Where(l => l.Price is > 0).Select(l => (Line: l, Tariff: TariffOf(l))).Where(x => x.Tariff is { } t && t != x.Line.Price)
            .GroupBy(x => (x.Line.DoctorId, Name: Core.Ppa.TryParse(x.Line.FullDesc, out _, out _, out _) ? x.Line.FullDesc : FindType(x.Line.Desc)!.Name, x.Tariff, x.Line.Price))
            .Select(g => new PriceGap(Doctor(g.Key.DoctorId), g.Key.Name, g.Key.Tariff!.Value, g.Key.Price!.Value, g.Count()))
            .OrderByDescending(g => g.Lines).ThenBy(g => g.Doctor.Name).ToList();

        // toute l'année, même si un mois est choisi ; les fiches annulées ou en attente ne comptent pas
        var counts = mine.Where(l => l.IsDone && !l.Cancelled && l.Qty is > 0).GroupBy(l => WorkFamily.Of(l.FullDesc)).Select(g =>
        {
            var t = new decimal[12];
            foreach (var l in g) t[l.Month - 1] += l.Qty!.Value;
            return new WorkCount(g.Key, t, t.Sum());
        }).OrderBy(w => w.Name == WorkFamily.Other).ThenByDescending(w => w.Total).ThenBy(w => w.Name).ToList();

        decimal paid = _avances.Where(a => a.Key.Item2 == year && (month == null || a.Key.Item3 == month) && (doctorId == null || a.Key.Item1 == doctorId)).Sum(a => a.Value.Sum(x => x.Amount));
        int fiches = done.Select(l => (l.DoctorId, l.Month, l.BookYear, l.Num, l.Sf)).Distinct().Count();
        var held = Doctors.Where(d => doctorId == null || d.Id == doctorId).SelectMany(d => Held(d.Id)).Count(h => h.Year == year && (month == null || h.Month == month));
        return new(year, month, doctorId, total, busy == 0 ? 0 : Math.Round(months.Sum() / busy), fiches, held, paid, previous, months, doctors, works, gaps, counts);
    }

    /// <summary>Le prix que donnent les tarifs d'aujourd'hui pour cette ligne, ou null si son travail n'est pas dans les tarifs.</summary>
    decimal? TariffOf(Line l)
    {
        if (l.Ppa != PpaKind.None) return PpaPrice(l.DoctorId, l.Ppa, l.PpaUp, l.PpaLow).Price;
        if (Core.Ppa.TryParse(l.Desc, out var k, out var up, out var low)) return up + low == 0 ? null : PpaPrice(l.DoctorId, k, up, low).Price;
        return FindType(l.Desc) is { } t ? PriceFor(l.DoctorId, t) : null;
    }
}
