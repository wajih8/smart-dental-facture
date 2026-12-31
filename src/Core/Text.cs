using System.Globalization;
using System.Text;

namespace SmartDental.Core;

public static class Text
{
    public static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
    public static readonly string[] Months = ["Janvier", "Février", "Mars", "Avril", "Mai", "Juin", "Juillet", "Août", "Septembre", "Octobre", "Novembre", "Décembre"];

    public static string Period(int year, int month) => $"{Months[month - 1]} {year}";
    public static DateTime LastDay(int year, int month) => new(year, month, DateTime.DaysInMonth(year, month));

    /// <summary>Sans accents, sans majuscules, espaces simplifiés : pour comparer des noms.</summary>
    public static string Norm(string? s)
    {
        var sb = new StringBuilder();
        foreach (var c in (s ?? "").Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
        return string.Join(' ', sb.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>1840 → « 1 840 », 12.5 → « 12,500 » (millimes).</summary>
    public static string Money(decimal v)
    {
        v = Math.Round(v, 3);
        var s = Math.Abs(v).ToString(v == Math.Truncate(v) ? "#,0" : "#,0.000", CultureInfo.InvariantCulture);
        return (v < 0 ? "-" : "") + s.Replace(',', '\u00a0').Replace('.', ',');
    }

    public static string Number(decimal? v) => v is null ? "" : v.Value.ToString("0.###", CultureInfo.InvariantCulture).Replace('.', ',');

    /// <summary>Accepte un nombre ou un calcul comme dans Excel : « 70*2+10*2 ». Faux si incompréhensible.</summary>
    public static bool TryAmount(string? text, out decimal? value)
    {
        var s = new string((text ?? "").Where(c => !char.IsWhiteSpace(c)).ToArray()).TrimStart('=').Replace(',', '.');
        value = null;
        if (s.Length == 0) return true;
        int i = 0;
        try
        {
            var v = Sum();
            if (i != s.Length || Math.Abs(v) > 10_000_000m) return false;
            value = Math.Round(v, 3);
            return true;
        }
        catch (Exception e) when (e is FormatException or DivideByZeroException or OverflowException) { return false; }

        decimal Sum() { var v = Term(); while (i < s.Length && s[i] is '+' or '-') v = s[i++] == '+' ? v + Term() : v - Term(); return v; }
        decimal Term() { var v = Factor(); while (i < s.Length && s[i] is '*' or '/') v = s[i++] == '*' ? v * Factor() : v / Factor(); return v; }
        decimal Factor()
        {
            if (i >= s.Length || i > 200) throw new FormatException();
            if (s[i] == '-') { i++; return -Factor(); }
            if (s[i] == '(') { i++; var v = Sum(); if (i >= s.Length || s[i++] != ')') throw new FormatException(); return v; }
            int from = i;
            while (i < s.Length && (char.IsAsciiDigit(s[i]) || s[i] == '.')) i++;
            return decimal.Parse(s.AsSpan(from, i - from), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        }
    }

    /// <summary>« 5 », « 5/3 » ou « 5/3/2026 ». Le mois et l'année manquants viennent du mois ouvert.</summary>
    public static bool TryDate(string? text, int year, int month, out DateTime? date)
    {
        date = null;
        var p = (text ?? "").Split(['/', '-', '.', '*', ' '], StringSplitOptions.RemoveEmptyEntries);
        if (p.Length == 0) return true;
        if (p.Length > 3 || !p.All(x => int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out _))) return false;
        int d = int.Parse(p[0]), m = p.Length > 1 ? int.Parse(p[1]) : month, y = p.Length > 2 ? int.Parse(p[2]) : year;
        if (y < 100) y += 2000;
        if (y is < 2000 or > 2100 || m is < 1 or > 12 || d < 1 || d > DateTime.DaysInMonth(y, m)) return false;
        date = new DateTime(y, m, d);
        return true;
    }

    // ------------------------------------------------------------ montant en lettres
    static readonly string[] U = ["zéro", "un", "deux", "trois", "quatre", "cinq", "six", "sept", "huit", "neuf", "dix", "onze", "douze", "treize", "quatorze", "quinze", "seize", "dix-sept", "dix-huit", "dix-neuf"];
    static readonly string[] T = ["", "", "vingt", "trente", "quarante", "cinquante", "soixante", "soixante", "quatre-vingt", "quatre-vingt"];

    static string Below100(int n, bool final)
    {
        if (n < 20) return U[n];
        int t = n / 10, u = n % 10;
        if (t is 7 or 9) return T[t] + (t == 7 && u == 1 ? " et " : "-") + U[10 + u];
        if (u == 0) return T[t] + (t == 8 && final ? "s" : "");
        return T[t] + (u == 1 && t != 8 ? " et " : "-") + U[u];
    }

    static string Below1000(int n, bool final)
    {
        int c = n / 100, r = n % 100;
        if (c == 0) return Below100(r, final);
        var head = c == 1 ? "cent" : U[c] + " cent" + (r == 0 && final ? "s" : "");
        return r == 0 ? head : head + " " + Below100(r, final);
    }

    public static string Words(int n)
    {
        if (n == 0) return U[0];
        var parts = new List<string>();
        int millions = n / 1_000_000, thousands = n / 1000 % 1000, rest = n % 1000;
        if (millions > 0) parts.Add(Below1000(millions, true) + (millions > 1 ? " millions" : " million"));
        if (thousands > 0) parts.Add(thousands == 1 ? "mille" : Below1000(thousands, false) + " mille");
        if (rest > 0) parts.Add(Below1000(rest, true));
        return string.Join(' ', parts);
    }

    public static string Dinars(decimal v)
    {
        var mm = (long)Math.Round(v * 1000);
        int d = (int)(mm / 1000), m = (int)(mm % 1000);
        return $"{Words(d)} dinar{(d > 1 ? "s" : "")} {m:000} millime{(m > 1 ? "s" : "")}";
    }
}
