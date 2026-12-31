using System.Text.RegularExpressions;

namespace SmartDental.Core;

/// <summary>Numéros des dents (18…11 21…28 en haut, 48…41 31…38 en bas).</summary>
public static partial class Teeth
{
    public static readonly IReadOnlyList<int> Upper = [18, 17, 16, 15, 14, 13, 12, 11, 21, 22, 23, 24, 25, 26, 27, 28];
    public static readonly IReadOnlyList<int> Lower = [48, 47, 46, 45, 44, 43, 42, 41, 31, 32, 33, 34, 35, 36, 37, 38];
    static readonly List<int> All = [.. Upper, .. Lower];

    public static bool IsUpper(int tooth) => tooth / 10 is 1 or 2;
    public static string Format(IEnumerable<int> teeth) => string.Join("-", teeth.Distinct().OrderBy(All.IndexOf));

    /// <summary>Lit « 11-12 », « 13 à 23 », « 11-21 à 25 ». Faux si le texte contient autre chose que des dents.</summary>
    public static bool TryParse(string? text, out List<int> teeth)
    {
        teeth = [];
        var s = Text.Norm(text);
        if (!Shape().IsMatch(s)) return s.Length == 0;
        int? last = null;
        bool range = false;
        foreach (Match m in Token().Matches(s))
        {
            if (m.Value == "a") { range = true; continue; }
            int t = int.Parse(m.Value), to = All.IndexOf(t);
            if (to < 0) return false;
            if (range && last is { } l)
            {
                int from = All.IndexOf(l);
                if (IsUpper(l) != IsUpper(t)) return false;
                teeth.AddRange(All.GetRange(Math.Min(from, to), Math.Abs(to - from) + 1));
            }
            else teeth.Add(t);
            (last, range) = (t, false);
        }
        teeth = teeth.Distinct().OrderBy(All.IndexOf).ToList();
        return true;
    }

    /// <summary>Travaux comptés à la dent : la quantité est le nombre de dents.</summary>
    public static bool CountsPerTooth(string? work) => PerTooth().IsMatch(Text.Norm(work));

    [GeneratedRegex(@"^\d\d( ?(a|-|,|/|\+| ) ?\d\d)*$")] private static partial Regex Shape();
    [GeneratedRegex(@"\d\d|a")] private static partial Regex Token();
    [GeneratedRegex(@"^(c ?i ?v|c ?c ?[mrc]?\b|zir|full? zir|facet|jac?k|provis|pmma|implan|inlay)")] private static partial Regex PerTooth();
}

/// <summary>Couleurs du teintier Vita, et une couleur d'écran proche de chacune.</summary>
public static class Shades
{
    public static readonly IReadOnlyList<(string Name, string Color)[]> Vita =
    [
        [("A1", "#F1E6CF"), ("A2", "#ECDCBB"), ("A3", "#E6D0A6"), ("A3.5", "#DDC08F"), ("A4", "#CFAE82")],
        [("B1", "#F3ECD6"), ("B2", "#EEE1BD"), ("B3", "#E5CF9B"), ("B4", "#DEC48A")],
        [("C1", "#E6DCC4"), ("C2", "#DCCDAC"), ("C3", "#D0BE9B"), ("C4", "#BFA883")],
        [("D2", "#E6D9C2"), ("D3", "#DDCBAE"), ("D4", "#D8C6A0")],
    ];
    public static bool IsVita(string s) => Vita.Any(c => c.Any(x => x.Name == s));
}
