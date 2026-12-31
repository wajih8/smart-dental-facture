using System.Text.Json;

namespace SmartDental.Core;

/// <summary>Données de départ tirées du classeur Excel (tools/import_excel.py).</summary>
public static class Seed
{
    static readonly string[] DefaultTypes = ["CIV Céramique", "CIV Résine", "CCM", "CC", "PPA 1 dent", "PPA dent suppl.", "PPA Flexite 1 à 3", "PPA Flexite 4 à 6", "PPA Flexite 7 à 9", "PPA Flexite Total", "PT", "PT > et <", "PEI", "Réparation", "Jakette", "Provisoire", "Zircone", "Full Zircone", "Facette", "Stilitte", "Stilitte dent suppl.", "Gouttiere"];

    sealed record SDoctor(string Name, string City, string Place, Dictionary<string, decimal> Prices);
    sealed record SRow(string Doctor, int Year, int Month, string Date, int? Num, string? Sf, decimal? Qty, string Desc, string Dents, string Teinte, decimal? Pu, bool Annule);
    sealed record SMonth(string Doctor, int Year, int Month, decimal Reste, List<SAvance> Avances);
    sealed record SAvance(string Label, decimal Amount);
    sealed record SFile(Dictionary<string, string> Settings, List<string> Types, List<SDoctor> Doctors, List<SRow> Rows, List<SMonth> Months);

    public static void Defaults(Lab lab) => lab.InTransaction(() => { foreach (var t in DefaultTypes) lab.AddType(t, null); });

    public static void Load(Lab lab, Stream json)
    {
        var f = JsonSerializer.Deserialize<SFile>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        lab.InTransaction(() =>
        {
            foreach (var (k, v) in f.Settings) lab.SetSetting(k, v);
            foreach (var t in f.Types)
            {
                // tarif général = le prix le plus courant entre les docteurs
                var usual = f.Doctors.Where(d => d.Prices.ContainsKey(t)).Select(d => d.Prices[t]).GroupBy(p => p).OrderByDescending(g => g.Count()).FirstOrDefault();
                lab.AddType(t, usual?.Key);
            }
            var ids = new Dictionary<string, long>();
            foreach (var d in f.Doctors)
            {
                var doc = lab.AddDoctor(d.Name, d.City, d.Place);
                ids[d.Name] = doc.Id;
                foreach (var (t, p) in d.Prices) lab.SetPrice(doc, lab.FindType(t)!, p);
            }
            foreach (var r in f.Rows)
            {
                if (r.Num is { } n) lab.AssignBook(r.Year, Lab.BookStart(n), ids[r.Doctor]);
                lab.Import(new Line
                {
                    DoctorId = ids[r.Doctor], Year = r.Year, Month = r.Month, BookYear = r.Year, Num = r.Num, Sf = r.Sf,
                    Date = r.Date == "" ? null : DateTime.Parse(r.Date, System.Globalization.CultureInfo.InvariantCulture),
                    Qty = r.Qty, Desc = r.Desc, Teeth = r.Dents, Shade = r.Teinte, Price = r.Pu, Cancelled = r.Annule,
                });
            }
            foreach (var m in f.Months)
            {
                if (m.Reste != 0) lab.SetReste(ids[m.Doctor], m.Year, m.Month, m.Reste);
                if (m.Avances.Count > 0) lab.SetAvances(ids[m.Doctor], m.Year, m.Month, m.Avances.Select(a => new Avance(a.Label, a.Amount)).ToList());
            }
        });
    }
}
