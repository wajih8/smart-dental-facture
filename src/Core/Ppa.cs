using System.Text.RegularExpressions;

namespace SmartDental.Core;

public enum PpaKind { None, Resine, Flexite, Stilitte }

/// <summary>Prix d'une PPA : null si un tarif manque (Missing donne son nom). Detail explique le calcul.</summary>
public sealed record PpaPrice(decimal? Price, IReadOnlyList<string> Detail, string? Missing);

/// <summary>
/// Une PPA compte pour 1 : on écrit seulement son nombre de dents.
/// Le prix dépend de la matière, et chaque arcade (haut, bas) est un appareil avec sa propre base.
/// </summary>
public static partial class Ppa
{
    // noms des tarifs ; plusieurs écritures existent dans les anciens classeurs
    public static readonly string[] First = ["PPA 1 dent"], Extra = ["PPA dent suppl.", "PPA chaque dent +", "PPA chaque dt +"];
    public static readonly string[] FlexBase = ["PPA Flexite base"], FlexExtra = ["PPA Flexite dent suppl.", "chaque dent"];
    public static readonly (int Max, string[] Names)[] FlexTiers = [(3, ["PPA Flexite 1 à 3"]), (6, ["PPA Flexite 4 à 6"]), (9, ["PPA Flexite 7 à 9"]), (int.MaxValue, ["PPA Flexite Total"])];
    public static readonly string[] MetalBase = ["Stilitte", "Stellite"], MetalExtra = ["Stilitte dent suppl.", "Stilitte Ch dent +"];

    static readonly HashSet<string> PartNames = new string[][] { First, Extra, FlexBase, FlexExtra, MetalBase, MetalExtra }.Concat(FlexTiers.Select(t => t.Names)).SelectMany(n => n).Select(Text.Norm).ToHashSet();

    /// <summary>Tarif qui sert seulement à calculer une PPA : il n'est pas un travail à choisir.</summary>
    public static bool IsPart(string type) => PartNames.Contains(Text.Norm(type));

    public static string Name(PpaKind k) => k switch { PpaKind.Resine => "PPA", PpaKind.Flexite => "PPA Flexite", PpaKind.Stilitte => "Stilitte", _ => "" };

    /// <summary>« 8 dents », « 1 dent », ou « > 8 + &lt; 5 dents » pour le haut et le bas.</summary>
    public static string CountText(int up, int low, bool unit = true) => up > 0 && low > 0 ? $"> {up} + < {low}" + (unit ? " dents" : "") : up + low is var n && n == 0 ? "" : n == 1 ? "1 dent" : $"{n} dents";

    /// <summary>Lit « PPA », « ppa 4 dents », « PPA &lt; Flexite 3 dents », « stellite sup 9 dents ». Faux pour tout autre texte (« PPA 1 dent + crochet »).</summary>
    public static bool TryParse(string? text, out PpaKind kind, out int up, out int low)
    {
        (kind, up, low) = (PpaKind.None, 0, 0);
        var m = Written().Match(Text.Norm(text));
        if (!m.Success) return false;
        kind = m.Groups["metal"].Success ? PpaKind.Stilitte : m.Groups["flex"].Success ? PpaKind.Flexite : PpaKind.Resine;
        if (m.Groups["n"].Success)
        {
            int n = int.Parse(m.Groups["n"].Value);
            if (n is < 1 or > 16) return false;
            if (m.Groups["arch"].Value is "<" or "inf") low = n; else up = n;
        }
        return true;
    }

    [GeneratedRegex(@"^(ppa|(?<flex>flexite?)|(?<metal>st[ie]l+it+e))( ?(?<flex>flexite?))?( ?(?<arch>>|<|sup|inf))?( ?(?<flex>flexite?))?( ?(?<n>\d{1,2}) ?(d|dt|dents?)?)?( ?(?<flex>flexite?))?$")]
    private static partial Regex Written();
}

public sealed partial class Lab
{
    decimal? PriceOf(long doctorId, string[] names, bool ownOnly = false)
    {
        var found = Types.Where(t => names.Any(n => Text.Norm(n) == Text.Norm(t.Name))).ToList();
        var own = Doctor(doctorId).Prices;
        foreach (var t in found) if (own.TryGetValue(t.Id, out var p)) return p;
        return ownOnly ? null : found.Select(t => t.Price).FirstOrDefault(p => p != null);
    }

    /// <summary>Comme FindType, mais un tarif PPA peut avoir un ancien nom (« Stilitte Ch dent + »).</summary>
    public WorkType? FindTariff(string name) => FindType(name)
        ?? new[] { Ppa.Extra, Ppa.FlexExtra, Ppa.MetalBase, Ppa.MetalExtra }.FirstOrDefault(a => a.Any(n => Text.Norm(n) == Text.Norm(name)))?.Select(FindType).FirstOrDefault(t => t != null);

    public PpaPrice PpaPrice(long doctorId, PpaKind kind, int up, int low)
    {
        decimal total = 0;
        var detail = new List<string>();
        foreach (var (arch, n) in new[] { ("Haut", up), ("Bas", low) })
        {
            if (n <= 0) continue;
            decimal? first, extra = 0;
            string[] firstName, extraName = [];
            int added = 0;
            switch (kind)
            {
                case PpaKind.Resine:                                                    // la base compte déjà une dent
                    (firstName, extraName, added) = (Ppa.First, Ppa.Extra, n - 1);
                    break;
                case PpaKind.Stilitte:                                                  // la base est le châssis, sans dent
                    (firstName, extraName, added) = (Ppa.MetalBase, Ppa.MetalExtra, n);
                    break;
                default:                                                                // Flexite : par tranche, ou base + dents si le docteur a ce tarif
                    var tier = Ppa.FlexTiers.First(t => n <= t.Max).Names;
                    bool perTooth = PriceOf(doctorId, Ppa.FlexBase, true) != null || PriceOf(doctorId, tier) == null && PriceOf(doctorId, Ppa.FlexBase) != null;
                    if (perTooth) (firstName, extraName, added) = (Ppa.FlexBase, Ppa.FlexExtra, n);
                    else firstName = tier;
                    break;
            }
            first = PriceOf(doctorId, firstName);
            if (first == null) return new(null, [], firstName[0]);
            if (added > 0 && (extra = PriceOf(doctorId, extraName)) == null) return new(null, [], extraName[0]);
            var sum = first.Value + added * extra!.Value;
            total += sum;
            detail.Add($"{arch}, {Ppa.CountText(n, 0)} : " + (added > 0 ? $"{Text.Money(first.Value)} + {added} × {Text.Money(extra.Value)} = {Text.Money(sum)}" : Text.Money(sum)));
        }
        return new(detail.Count == 0 ? null : total, detail, null);
    }

    /// <summary>Le travail écrit ou choisi : met le prix du docteur, et reconnaît les PPA.</summary>
    public void SetWork(Line l, string text)
    {
        text = text.Trim();
        if (Ppa.TryParse(text, out var kind, out var up, out var low))
        {
            var teeth = l.Teeth;
            if (up + low > 0) teeth = "";
            else if (l.Ppa != PpaKind.None) (up, low) = (l.PpaUp, l.PpaLow);
            SetPpa(l, kind, teeth, up, low);
            return;
        }
        if (l.Ppa != PpaKind.None) l.Qty = null;   // la quantité 1 était celle de la PPA
        (l.Ppa, l.PpaUp, l.PpaLow, l.Desc) = (PpaKind.None, 0, 0, text);
        if (FindType(text) is { } t)
        {
            l.Desc = t.Name;
            if (PriceFor(l.DoctorId, t) is { } p) l.Price = p;
        }
        if (text != "") l.Qty ??= Teeth.CountsPerTooth(l.Desc) && Teeth.TryParse(l.Teeth, out var list) && list.Count > 0 ? list.Count : 1;
        Save(l);
    }

    /// <summary>PPA : quantité 1, nombre de dents par arcade, prix calculé. Les numéros des dents sont facultatifs.</summary>
    public void SetPpa(Line l, PpaKind kind, string teeth, int up, int low)
    {
        if (up + low == 0 && Teeth.TryParse(teeth, out var list)) (up, low) = (list.Count(Teeth.IsUpper), list.Count(t => !Teeth.IsUpper(t)));
        (l.Ppa, l.PpaUp, l.PpaLow, l.Teeth, l.Desc, l.Qty) = (kind, up, low, teeth.Trim(), Ppa.Name(kind), 1);
        l.Price = PpaPrice(l.DoctorId, kind, up, low).Price;
        Save(l);
    }

    public void SetTeeth(Line l, string teeth, bool countAsQty)
    {
        l.Teeth = teeth.Trim();
        if (countAsQty && Teeth.TryParse(l.Teeth, out var list) && list.Count > 0) l.Qty = list.Count;
        Save(l);
    }

    /// <summary>Teintes déjà écrites qui ne sont pas dans le teintier Vita (2A/130…), au moins deux fois, les plus utilisées d'abord.</summary>
    public List<string> OtherShades(int max) => _lines.Select(l => l.Shade.Trim()).Where(s => s != "" && s.Length <= 12 && !Shades.IsVita(s))
        .GroupBy(s => s).Where(g => g.Count() > 1).OrderByDescending(g => g.Count()).Take(max).Select(g => g.Key).ToList();
}
