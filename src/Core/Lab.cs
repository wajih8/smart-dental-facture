using System.Globalization;
using System.Text.RegularExpressions;

namespace SmartDental.Core;

/// <summary>Toutes les règles du laboratoire : docteurs, prix, carnets, fiches, totaux.</summary>
public sealed partial class Lab : IDisposable
{
    public const int Pages = 50;
    const int FirstYear = 2018;

    readonly Store _db;
    readonly Dictionary<string, string> _settings;
    readonly Dictionary<int, int> _years;              // année → carnets ajoutés
    readonly Dictionary<(int Year, int Start), long> _books;
    readonly List<Line> _lines;
    readonly Dictionary<(long, int, int), decimal> _reste;
    readonly Dictionary<(long, int, int), List<Avance>> _avances;
    readonly List<Vente> _ventes;

    public List<Doctor> Doctors { get; }
    public List<WorkType> Types { get; }
    public IReadOnlyList<Line> Lines => _lines;
    /// <summary>Matières premières : fournisseurs, achats, consommation, bons de commande.</summary>
    public Stock Stock { get; }

    public Lab(string path, int currentYear)
    {
        _db = new Store(path);
        _settings = _db.Query("SELECT key, value FROM settings", r => (r.GetString(0), r.GetString(1))).ToDictionary(x => x.Item1, x => x.Item2);
        _years = _db.Query("SELECT year, extra_books FROM years", r => (r.GetInt32(0), r.GetInt32(1))).ToDictionary(x => x.Item1, x => x.Item2);
        for (int y = FirstYear; y <= currentYear; y++) EnsureYear(y);
        Doctors = _db.Query("SELECT id, name, city, place, phone FROM doctors ORDER BY id", r => new Doctor { Id = r.GetInt64(0), Name = r.GetString(1), City = r.GetString(2), Place = r.GetString(3), Phone = r.GetString(4) });
        foreach (var (d, t, p) in _db.Query("SELECT doctor_id, type_id, price FROM prices", r => (r.GetInt64(0), r.GetInt64(1), Store.Dec(r, 2)!.Value)))
            Doctors.First(x => x.Id == d).Prices[t] = p;
        Types = _db.Query("SELECT id, name, price FROM types ORDER BY id", r => new WorkType { Id = r.GetInt64(0), Name = r.GetString(1), Price = Store.Dec(r, 2) });
        _books = _db.Query("SELECT year, start, doctor_id FROM books", r => (r.GetInt32(0), r.GetInt32(1), r.GetInt64(2))).ToDictionary(x => (x.Item1, x.Item2), x => x.Item3);
        _lines = _db.Query("SELECT id, doctor_id, year, month, book_year, num, sf, date, qty, descr, teeth, shade, price, cancelled, picked, pos, ppa, ppa_up, ppa_low FROM lines ORDER BY pos, id", r => new Line
        {
            Id = r.GetInt64(0), DoctorId = r.GetInt64(1), Year = r.GetInt32(2), Month = r.GetInt32(3), BookYear = r.GetInt32(4),
            Num = r.IsDBNull(5) ? null : r.GetInt32(5), Sf = r.IsDBNull(6) ? null : r.GetString(6), Date = Store.Day(r, 7), Qty = Store.Dec(r, 8),
            Desc = r.GetString(9), Teeth = r.GetString(10), Shade = r.GetString(11), Price = Store.Dec(r, 12),
            Cancelled = r.GetInt32(13) != 0, Picked = r.GetInt32(14) != 0, Pos = r.GetDouble(15),
            Ppa = (PpaKind)r.GetInt32(16), PpaUp = r.GetInt32(17), PpaLow = r.GetInt32(18),
        });
        _reste = _db.Query("SELECT doctor_id, year, month, reste FROM months", r => ((r.GetInt64(0), r.GetInt32(1), r.GetInt32(2)), Store.Dec(r, 3)!.Value)).ToDictionary(x => x.Item1, x => x.Item2);
        _avances = _db.Query("SELECT doctor_id, year, month, label, amount FROM avances ORDER BY id", r => ((r.GetInt64(0), r.GetInt32(1), r.GetInt32(2)), new Avance(r.GetString(3), Store.Dec(r, 4)!.Value)))
            .GroupBy(x => x.Item1).ToDictionary(g => g.Key, g => g.Select(x => x.Item2).ToList());
        _ventes = _db.Query("SELECT doctor_id, year, month, num, date, client FROM ventes", r => new Vente(r.GetInt64(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3), Store.Day(r, 4)!.Value, r.GetString(5)));
        Stock = new Stock(_db, this);
    }

    public void Dispose() => _db.Dispose();
    public void Backup(string path) => _db.BackupTo(path);
    public void InTransaction(Action work) => _db.InTransaction(work);

    // ================================================================ réglages
    public string Setting(string key, string fallback = "") => _settings.GetValueOrDefault(key, fallback);
    public void SetSetting(string key, string value)
    {
        _settings[key] = value;
        _db.Exec("INSERT INTO settings VALUES($k,$v) ON CONFLICT(key) DO UPDATE SET value=$v", ("$k", key), ("$v", value));
    }
    public decimal Timbre => decimal.Parse(Setting("timbre", "1"), CultureInfo.InvariantCulture);
    public int BooksPerYear => int.Parse(Setting("books", "60"), CultureInfo.InvariantCulture);

    // ================================================================ années
    public IReadOnlyList<int> Years => _years.Keys.Order().ToList();
    void EnsureYear(int y)
    {
        if (!_years.TryAdd(y, 0)) return;
        _db.Exec("INSERT INTO years(year) VALUES($y)", ("$y", y));
    }
    public int AddYear()
    {
        int y = _years.Keys.Max() + 1;
        EnsureYear(y);
        return y;
    }

    // ================================================================ docteurs et prix
    public Doctor Doctor(long id) => Doctors.First(d => d.Id == id);

    public Doctor AddDoctor(string name, string city = "", string place = "", string phone = "")
    {
        var id = _db.Insert("INSERT INTO doctors(name, city, place, phone) VALUES($n,$c,$p,$t)", ("$n", name.Trim()), ("$c", city.Trim()), ("$p", place.Trim()), ("$t", phone.Trim()));
        var d = new Doctor { Id = id, Name = name.Trim(), City = city.Trim(), Place = place.Trim(), Phone = phone.Trim() };
        Doctors.Add(d);
        return d;
    }

    public void SaveDoctor(Doctor d) => _db.Exec("UPDATE doctors SET name=$n, city=$c, place=$p, phone=$t WHERE id=$i", ("$n", d.Name), ("$c", d.City), ("$p", d.Place), ("$t", d.Phone), ("$i", d.Id));

    /// <summary>Un docteur qui a déjà des fiches ne peut pas être supprimé.</summary>
    public bool RemoveDoctor(Doctor d)
    {
        if (_lines.Any(l => l.DoctorId == d.Id)) return false;
        _db.InTransaction(() =>
        {
            _db.Exec("DELETE FROM books WHERE doctor_id=$i", ("$i", d.Id));
            _db.Exec("DELETE FROM doctors WHERE id=$i", ("$i", d.Id));
        });
        foreach (var k in _books.Where(b => b.Value == d.Id).Select(b => b.Key).ToList()) _books.Remove(k);
        Doctors.Remove(d);
        return true;
    }

    public WorkType? FindType(string? name) => Text.Norm(name) is { Length: > 0 } n ? Types.FirstOrDefault(t => Text.Norm(t.Name) == n) : null;

    public WorkType? AddType(string name, decimal? price)
    {
        if (string.IsNullOrWhiteSpace(name) || FindType(name) != null) return null;
        var id = _db.Insert("INSERT INTO types(name, price) VALUES($n,$p)", ("$n", name.Trim()), ("$p", price));
        var t = new WorkType { Id = id, Name = name.Trim(), Price = price };
        Types.Add(t);
        return t;
    }

    /// <summary>Les lignes déjà écrites gardent leur texte et leur prix.</summary>
    public void RemoveType(WorkType t)
    {
        _db.Exec("DELETE FROM types WHERE id=$i", ("$i", t.Id));
        Types.Remove(t);
        foreach (var d in Doctors) d.Prices.Remove(t.Id);
    }

    /// <summary>doctor = null : tarif général. price = null : enlever (le tarif général s'applique au docteur).</summary>
    public void SetPrice(Doctor? doctor, WorkType t, decimal? price)
    {
        if (doctor == null)
        {
            t.Price = price;
            _db.Exec("UPDATE types SET price=$p WHERE id=$i", ("$p", price), ("$i", t.Id));
        }
        else if (price is { } p)
        {
            doctor.Prices[t.Id] = p;
            _db.Exec("INSERT INTO prices VALUES($d,$t,$p) ON CONFLICT(doctor_id, type_id) DO UPDATE SET price=$p", ("$d", doctor.Id), ("$t", t.Id), ("$p", p));
        }
        else
        {
            doctor.Prices.Remove(t.Id);
            _db.Exec("DELETE FROM prices WHERE doctor_id=$d AND type_id=$t", ("$d", doctor.Id), ("$t", t.Id));
        }
    }

    public decimal? PriceFor(long doctorId, WorkType t) => Doctor(doctorId).Prices.TryGetValue(t.Id, out var p) ? p : t.Price;

    // ================================================================ carnets
    public static int BookStart(int num) => (num - 1) / Pages * Pages + 1;
    public long? BookOwner(int year, int start) => _books.TryGetValue((year, start), out var d) ? d : null;
    IEnumerable<Line> BookLines(int year, int start) => _lines.Where(l => l.BookYear == year && l.Num is { } n && BookStart(n) == start);

    Book MakeBook(int year, int start, long doctorId, IEnumerable<Line> lines)
    {
        var used = new HashSet<int>();
        var done = new HashSet<int>();
        foreach (var l in lines) { used.Add(l.Num!.Value); if (l.IsDone) done.Add(l.Num.Value); }
        int? last = used.Count > 0 ? used.Max() : null;
        var held = used.Where(n => !done.Contains(n)).Order().ToList();
        var owner = BookOwner(year, start);
        var state = owner == null ? BookState.Free
            : owner != doctorId ? BookState.Other
            : last != start + Pages - 1 ? BookState.Mine
            : held.Count > 0 ? BookState.Late : BookState.Complete;
        return new Book(year, start, owner, used.Count, last, held, state);
    }

    public Book GetBook(int year, int start, long doctorId) => MakeBook(year, start, doctorId, BookLines(year, start));

    public List<Book> Books(int year, long doctorId)
    {
        var byBook = _lines.Where(l => l.BookYear == year && l.Num != null).ToLookup(l => BookStart(l.Num!.Value));
        int count = BooksPerYear + _years.GetValueOrDefault(year);
        return Enumerable.Range(0, count).Select(i => i * Pages + 1)
            .Union(_books.Keys.Where(k => k.Year == year).Select(k => k.Start)).Order()
            .Select(s => MakeBook(year, s, doctorId, byBook[s])).ToList();
    }

    public void AddBooks(int year, int count)
    {
        _years[year] += count;
        _db.Exec("UPDATE years SET extra_books=$n WHERE year=$y", ("$n", _years[year]), ("$y", year));
    }

    /// <summary>Faux si le carnet est déjà à un autre docteur.</summary>
    public bool AssignBook(int year, int start, long doctorId)
    {
        if (BookOwner(year, start) is { } o) return o == doctorId;
        _books[(year, start)] = doctorId;
        _db.Exec("INSERT INTO books VALUES($y,$s,$d)", ("$y", year), ("$s", start), ("$d", doctorId));
        return true;
    }

    /// <summary>Rend un carnet choisi par erreur. Impossible dès qu'une page est utilisée.</summary>
    public bool ReleaseBook(int year, int start)
    {
        if (BookLines(year, start).Any()) return false;
        _books.Remove((year, start));
        _db.Exec("DELETE FROM books WHERE year=$y AND start=$s", ("$y", year), ("$s", start));
        return true;
    }

    static string CurrentKey(long doctorId, int year) => $"book:{doctorId}:{year}";
    public void SetCurrentBook(long doctorId, int year, int start) => SetSetting(CurrentKey(doctorId, year), start.ToString(CultureInfo.InvariantCulture));

    /// <summary>Le carnet ouvert : le dernier choisi, sinon le dernier utilisé qui n'est pas terminé.</summary>
    public Book? CurrentBook(long doctorId, int year)
    {
        if (int.TryParse(Setting(CurrentKey(doctorId, year)), out var s) && BookOwner(year, s) == doctorId) return GetBook(year, s, doctorId);
        return _books.Where(b => b.Key.Year == year && b.Value == doctorId).Select(b => GetBook(year, b.Key.Start, doctorId))
            .OrderBy(b => b.State != BookState.Mine)
            .ThenByDescending(b => BookLines(year, b.Start).Select(l => l.Period).DefaultIfEmpty().Max())
            .ThenByDescending(b => b.Start).FirstOrDefault();
    }

    // ================================================================ lignes
    public List<Line> MonthLines(long doctorId, int year, int month) =>
        _lines.Where(l => l.DoctorId == doctorId && l.Year == year && l.Month == month).OrderBy(l => l.Pos).ThenBy(l => l.Id).ToList();

    Line Add(Line l, double? pos = null)
    {
        l.Pos = pos ?? (MonthLines(l.DoctorId, l.Year, l.Month).LastOrDefault()?.Pos ?? 0) + 1;
        l.Id = _db.Insert("INSERT INTO lines(doctor_id, year, month, book_year, pos) VALUES($d,$y,$m,$b,$p)",
            ("$d", l.DoctorId), ("$y", l.Year), ("$m", l.Month), ("$b", l.BookYear), ("$p", l.Pos));
        _lines.Add(l);
        Save(l);
        return l;
    }

    public void Save(Line l) => _db.Exec("""
        UPDATE lines SET book_year=$b, num=$n, sf=$sf, date=$d, qty=$q, descr=$de, teeth=$t, shade=$s, price=$p, cancelled=$c, picked=$pi, pos=$po, ppa=$k, ppa_up=$ku, ppa_low=$kl WHERE id=$i
        """, ("$b", l.BookYear), ("$n", l.Num), ("$sf", l.Sf), ("$d", l.Date), ("$q", l.Qty), ("$de", l.Desc), ("$t", l.Teeth), ("$s", l.Shade),
        ("$p", l.Price), ("$c", l.Cancelled), ("$pi", l.Picked), ("$po", l.Pos), ("$k", (int)l.Ppa), ("$ku", l.PpaUp), ("$kl", l.PpaLow), ("$i", l.Id));

    public void Remove(Line l)
    {
        _db.Exec("DELETE FROM lines WHERE id=$i", ("$i", l.Id));
        _lines.Remove(l);
    }

    /// <summary>Bouton « Ajouter une ligne » : page suivante du carnet ouvert.</summary>
    public (AddResult Result, Line? Line) AddNext(long doctorId, int year, int month, DateTime? date = null)
    {
        var book = CurrentBook(doctorId, year);
        if (book == null) return (AddResult.NeedBook, null);
        if (book.Next is { } next)
            return (AddResult.Added, Add(new Line { DoctorId = doctorId, Year = year, Month = month, BookYear = year, Num = next, Date = date }));
        return (book.State == BookState.Late ? AddResult.NeedHeld : AddResult.NeedBook, null);
    }

    /// <summary>Travail reçu sans fiche : SF01, SF02…</summary>
    public Line AddWithoutFiche(long doctorId, int year, int month, DateTime? date = null)
    {
        int last = MonthLines(doctorId, year, month).Select(l => SfNumber().Match(l.Sf ?? "")).Where(m => m.Success).Select(m => int.Parse(m.Groups[1].Value)).DefaultIfEmpty().Max();
        return Add(new Line { DoctorId = doctorId, Year = year, Month = month, BookYear = year, Sf = $"SF{last + 1:00}", Date = date });
    }

    double PosAfter(Line l)
    {
        var next = MonthLines(l.DoctorId, l.Year, l.Month).FirstOrDefault(x => x.Pos > l.Pos);
        return next == null ? l.Pos + 1 : (l.Pos + next.Pos) / 2;
    }

    /// <summary>Deuxième travail sur la même fiche (ex. CIV + Provisoire).</summary>
    public Line AddSameFiche(Line l) => Add(new Line { DoctorId = l.DoctorId, Year = l.Year, Month = l.Month, BookYear = l.BookYear, Num = l.Num, Sf = l.Sf, Date = l.Date, Picked = l.Picked }, PosAfter(l));

    /// <summary>Fiches déchirées : toutes les lignes de la fiche deviennent « Annulé ».</summary>
    public void SetCancelled(Line l, bool on) => _db.InTransaction(() =>
    {
        foreach (var x in SameFiche(l)) { x.Cancelled = on; if (on) x.Picked = false; Save(x); }
    });

    public List<Line> SameFiche(Line l) => l.Num == null ? [l]
        : _lines.Where(x => x.Num == l.Num && x.BookYear == l.BookYear && x.DoctorId == l.DoctorId && x.Period == l.Period).ToList();

    // ================================================================ fiches en attente
    public List<HeldPage> Held(long doctorId, int? bookYear = null, int? start = null) =>
        _lines.Where(l => l.DoctorId == doctorId && l.Num != null && (bookYear == null || l.BookYear == bookYear) && (start == null || BookStart(l.Num!.Value) == start))
            .GroupBy(l => (l.BookYear, l.Num)).Where(g => !g.Any(l => l.IsDone))
            .Select(g => g.MinBy(l => l.Period)!).Select(l => new HeldPage(l.Num!.Value, l.BookYear, doctorId, l.Year, l.Month))
            .OrderBy(h => h.BookYear).ThenBy(h => h.Num).ToList();

    /// <summary>La fiche arrive enfin : elle entre dans le mois ouvert, l'ancien mois garde sa ligne vide.</summary>
    public Line Receive(HeldPage h, int year, int month, DateTime? date = null) =>
        _lines.FirstOrDefault(l => l.DoctorId == h.DoctorId && l.Year == year && l.Month == month && l.Num == h.Num && l.BookYear == h.BookYear)
        ?? Add(new Line { DoctorId = h.DoctorId, Year = year, Month = month, BookYear = h.BookYear, Num = h.Num, Date = date });

    /// <summary>La fiche en attente a en fait été déchirée : le mois d'origine affiche « Annulé ».</summary>
    public void CancelHeld(HeldPage h) =>
        SetCancelled(_lines.First(l => l.DoctorId == h.DoctorId && l.Year == h.Year && l.Month == h.Month && l.Num == h.Num && l.BookYear == h.BookYear), true);

    /// <summary>Pour une ligne vide : le mois où la fiche a finalement été facturée.</summary>
    public (int Year, int Month)? ReceivedElsewhere(Line l)
    {
        if (l.Num == null || l.IsDone) return null;
        var o = _lines.FirstOrDefault(x => x.Num == l.Num && x.BookYear == l.BookYear && x.Period != l.Period && x.IsDone);
        return o == null ? null : (o.Year, o.Month);
    }

    // ================================================================ numéro tapé à la main
    public (NumberCheck Check, long? Owner, Line? Clash) CheckNumber(Line l, int num)
    {
        if (num < 1) return (NumberCheck.Invalid, null, null);
        var owner = BookOwner(l.BookYear, BookStart(num));
        if (owner != null && owner != l.DoctorId) return (NumberCheck.OtherDoctor, owner, null);
        var clash = _lines.FirstOrDefault(x => x != l && x.Num == num && x.BookYear == l.BookYear && x.IsDone && (x.Period != l.Period || x.Cancelled));
        if (clash != null) return (NumberCheck.AlreadyUsed, owner, clash);
        return (owner == null ? NumberCheck.FreeBook : NumberCheck.Ok, owner, null);
    }

    /// <summary>Pages sautées entre la dernière page connue du carnet et ce numéro.</summary>
    public List<int> Skipped(Line l, int num)
    {
        int start = BookStart(num);
        var seen = BookLines(l.BookYear, start).Where(x => x != l).Select(x => x.Num!.Value).ToList();
        var below = seen.Where(n => n < num).ToList();
        int from = below.Count > 0 ? below.Max() + 1 : seen.Count > 0 ? num : start;
        return Enumerable.Range(from, Math.Max(0, num - from)).ToList();
    }

    public void SetNumber(Line l, int num) { l.Num = num; l.Sf = null; Save(l); }

    /// <summary>Met les pages sautées en attente, juste avant la ligne.</summary>
    public void HoldPages(Line before, IReadOnlyList<int> nums) => _db.InTransaction(() =>
    {
        var prev = MonthLines(before.DoctorId, before.Year, before.Month).LastOrDefault(x => x.Pos < before.Pos)?.Pos ?? before.Pos - 1;
        for (int i = 0; i < nums.Count; i++)
            Add(new Line { DoctorId = before.DoctorId, Year = before.Year, Month = before.Month, BookYear = before.BookYear, Num = nums[i] },
                prev + (before.Pos - prev) * (i + 1) / (nums.Count + 1));
    });

    // ================================================================ totaux
    public static List<Group> GroupLines(IEnumerable<Line> lines) => lines.Where(l => l.IsDone && !l.Cancelled)
        .GroupBy(l => (Text.Norm(l.FullDesc), l.Price ?? 0))
        .Select(g => new Group(g.First().FullDesc, g.Sum(l => l.Qty ?? 0), g.Key.Item2, g.Sum(l => l.Amount))).ToList();

    public decimal MonthTotal(long doctorId, int year, int month) => _lines.Where(l => l.DoctorId == doctorId && l.Year == year && l.Month == month).Sum(l => l.Amount);
    public decimal YearTotal(long doctorId, int year) => _lines.Where(l => l.DoctorId == doctorId && l.Year == year).Sum(l => l.Amount);

    public Balance Balance(long doctorId, int year, int month)
    {
        var k = (doctorId, year, month);
        var total = MonthTotal(doctorId, year, month);
        var reste = _reste.GetValueOrDefault(k);
        IReadOnlyList<Avance> av = _avances.TryGetValue(k, out var a) ? a : [];
        var paid = av.Sum(x => x.Amount);
        return new Balance(total, reste, av, paid, total + reste - paid);
    }

    public void SetReste(long doctorId, int year, int month, decimal reste)
    {
        _reste[(doctorId, year, month)] = reste;
        _db.Exec("INSERT INTO months VALUES($d,$y,$m,$r) ON CONFLICT(doctor_id, year, month) DO UPDATE SET reste=$r", ("$d", doctorId), ("$y", year), ("$m", month), ("$r", reste));
    }

    public void SetAvances(long doctorId, int year, int month, IReadOnlyList<Avance> list) => _db.InTransaction(() =>
    {
        _avances[(doctorId, year, month)] = [.. list];
        _db.Exec("DELETE FROM avances WHERE doctor_id=$d AND year=$y AND month=$m", ("$d", doctorId), ("$y", year), ("$m", month));
        foreach (var a in list)
            _db.Exec("INSERT INTO avances(doctor_id, year, month, label, amount) VALUES($d,$y,$m,$l,$a)", ("$d", doctorId), ("$y", year), ("$m", month), ("$l", a.Label), ("$a", a.Amount));
    });

    // ================================================================ facture secondaire
    public Vente? FindVente(long doctorId, int year, int month) => _ventes.FirstOrDefault(v => v.DoctorId == doctorId && v.Year == year && v.Month == month);
    /// <summary>Le nom écrit sur la deuxième facture.</summary>
    public string ClientName(Vente v) => v.Client != "" ? v.Client : "Dr " + Doctor(v.DoctorId).Name;
    public int NextVenteNum(int year) => _ventes.Where(v => v.Year == year).Select(v => v.Num).DefaultIfEmpty().Max() + 1;
    public bool VenteNumTaken(Vente v) => _ventes.Any(x => x.Year == v.Year && x.Num == v.Num && (x.DoctorId != v.DoctorId || x.Month != v.Month));

    public void SaveVente(Vente v)
    {
        _ventes.RemoveAll(x => x.DoctorId == v.DoctorId && x.Year == v.Year && x.Month == v.Month);
        _ventes.Add(v);
        _db.Exec("INSERT INTO ventes(doctor_id, year, month, num, date, client) VALUES($d,$y,$m,$n,$t,$c) ON CONFLICT(doctor_id, year, month) DO UPDATE SET num=$n, date=$t, client=$c",
            ("$d", v.DoctorId), ("$y", v.Year), ("$m", v.Month), ("$n", v.Num), ("$t", v.Date), ("$c", v.Client));
    }

    [GeneratedRegex(@"^SF ?(\d+)$", RegexOptions.IgnoreCase)]
    private static partial Regex SfNumber();

    internal Line Import(Line l) => Add(l, _lines.Count + 1);
}
