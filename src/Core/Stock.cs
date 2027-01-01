
namespace SmartDental.Core;

public sealed class Supplier
{
    public long Id { get; init; }
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Address { get; set; } = "";
    public bool Archived { get; set; }
}

public sealed class Material
{
    public long Id { get; init; }
    public string Name { get; set; } = "";
    public string Unit { get; set; } = Stock.DefaultUnit;
    public decimal Min { get; set; } = Stock.DefaultMin;
    /// <summary>Fournisseur habituel choisi à la main ; vide : celui du dernier achat.</summary>
    public long? SupplierId { get; set; }
    public bool Archived { get; set; }
}

/// <summary>Une entrée de stock : une ligne de facture d'achat, ou (sans PurchaseId) du stock de départ ou une correction.</summary>
public sealed class Lot
{
    public long Id { get; init; }
    public long MaterialId { get; set; }
    public long? SupplierId { get; set; }
    public long? PurchaseId { get; init; }
    public DateTime Date { get; set; }
    public decimal Qty { get; set; }
    /// <summary>Prix d'achat à l'unité hors taxe. Vide : inconnu (stock de départ).</summary>
    public decimal? Price { get; set; }
    public decimal Vat { get; set; }
    public Cost Cost => Cost.Of(Qty, Price ?? 0, Vat);
}

/// <summary>Montants en DT, au millime. Vat = montant de la TVA.</summary>
public readonly record struct Cost(decimal Ht, decimal Vat)
{
    public decimal Ttc => Ht + Vat;
    public static Cost Of(decimal qty, decimal price, decimal rate)
    {
        var ht = Math.Round(qty * price, 3, MidpointRounding.AwayFromZero);
        return new(ht, Math.Round(ht * rate / 100, 3, MidpointRounding.AwayFromZero));
    }
    public static Cost operator +(Cost a, Cost b) => new(a.Ht + b.Ht, a.Vat + b.Vat);
    public static Cost Sum(IEnumerable<Cost> all) => all.Aggregate(default(Cost), (a, b) => a + b);
}

public sealed class Purchase
{
    public long Id { get; init; }
    public long SupplierId { get; set; }
    public string Ref { get; set; } = "";
    public DateTime Date { get; set; }
    public long? OrderId { get; init; }
    public bool Cancelled { get; set; }
}

/// <summary>Une ligne à enregistrer. LotId = 0 : nouvelle ligne.</summary>
public sealed record PurchaseLine(long MaterialId, decimal Qty, decimal Price, decimal Vat, long LotId = 0);
/// <summary>SupplierId vide : prendre d'abord le stock le plus ancien.</summary>
public sealed record UseLine(long MaterialId, decimal Qty, long? SupplierId = null);

/// <summary>Une sortie : consommation du jour, ou correction à la baisse. From dit de quelles entrées elle vient.</summary>
public sealed class StockUse
{
    public long Id { get; init; }
    public long MaterialId { get; init; }
    public DateTime Date { get; init; }
    public bool IsFix { get; init; }
    public bool Cancelled { get; set; }
    public required IReadOnlyList<(long LotId, decimal Qty)> From { get; init; }
    public decimal Qty => From.Sum(f => f.Qty);
}

public enum OrderState { Open, Closed, Cancelled }
/// <summary>Bon de commande : volontairement sans aucun prix. SupplierId vide : bon global.</summary>
public sealed class Order
{
    public long Id { get; init; }
    public int Year { get; init; }
    public int Num { get; init; }
    public DateTime Date { get; init; }
    public long? SupplierId { get; init; }
    public string Note { get; init; } = "";
    public OrderState State { get; set; }
    public required IReadOnlyList<OrderLine> Lines { get; init; }
    public string Name => $"{Num:000}/{Year}";
}
public sealed record OrderLine(long MaterialId, decimal Qty);

public enum Level { Ok, Low, Out }
/// <summary>Missing : ce qui manque pour revenir au seuil. OnOrder : déjà commandé et pas encore reçu.</summary>
public sealed record Need(Material Material, decimal Qty, decimal Missing, decimal OnOrder, long? SupplierId)
{
    public decimal ToOrder => Math.Max(0, Missing - OnOrder);
}
public enum MoveKind { Purchase, Start, Use, Fix }
/// <summary>Qty est négatif pour une sortie. After : stock total de la matière après ce mouvement.</summary>
public sealed record Move(DateTime Date, MoveKind Kind, long MaterialId, decimal Qty, IReadOnlyList<long?> Suppliers, string Ref, decimal After, bool Cancelled, StockUse? Use);

/// <summary>Une opération refusée, avec la raison à montrer. Rien n'a été enregistré.</summary>
public sealed class StockError(string message) : Exception(message);

/// <summary>
/// Stock des matières premières. Chaque quantité reste attachée à son entrée (lot), donc à son fournisseur, sa facture et son prix.
/// Une sortie ne prend que dans des entrées de même date ou plus anciennes : le stock n'est négatif à aucune date.
/// </summary>
public sealed class Stock
{
    public const string DefaultUnit = "pièce";
    public const decimal DefaultMin = 2;

    readonly Store _db;
    readonly Lab _lab;
    readonly List<Supplier> _suppliers;
    readonly List<Material> _materials;
    readonly List<Purchase> _purchases;
    readonly List<Lot> _lots;
    readonly List<StockUse> _uses;
    readonly List<Order> _orders;
    readonly Dictionary<long, decimal> _out = [];      // lot → quantité sortie

    /// <summary>Remplacé dans les tests.</summary>
    public Func<DateTime> Today { get; set; } = () => DateTime.Today;

    internal Stock(Store db, Lab lab)
    {
        (_db, _lab) = (db, lab);
        static long? Id(Microsoft.Data.Sqlite.SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetInt64(i);
        _suppliers = db.Query("SELECT id, name, phone, address, archived FROM suppliers", r => new Supplier { Id = r.GetInt64(0), Name = r.GetString(1), Phone = r.GetString(2), Address = r.GetString(3), Archived = r.GetInt32(4) != 0 });
        _materials = db.Query("SELECT id, name, unit, min_qty, supplier_id, archived FROM materials", r => new Material { Id = r.GetInt64(0), Name = r.GetString(1), Unit = r.GetString(2), Min = Store.Dec(r, 3)!.Value, SupplierId = Id(r, 4), Archived = r.GetInt32(5) != 0 });
        _purchases = db.Query("SELECT id, supplier_id, ref, date, order_id, cancelled FROM purchases", r => new Purchase { Id = r.GetInt64(0), SupplierId = r.GetInt64(1), Ref = r.GetString(2), Date = Store.Day(r, 3)!.Value, OrderId = Id(r, 4), Cancelled = r.GetInt32(5) != 0 });
        _lots = db.Query("SELECT id, material_id, supplier_id, purchase_id, date, qty, price, vat FROM lots ORDER BY id", r => new Lot { Id = r.GetInt64(0), MaterialId = r.GetInt64(1), SupplierId = Id(r, 2), PurchaseId = Id(r, 3), Date = Store.Day(r, 4)!.Value, Qty = Store.Dec(r, 5)!.Value, Price = Store.Dec(r, 6), Vat = Store.Dec(r, 7)!.Value });
        var from = db.Query("SELECT use_id, lot_id, qty FROM use_lots ORDER BY lot_id", r => (Use: r.GetInt64(0), Lot: r.GetInt64(1), Qty: Store.Dec(r, 2)!.Value)).ToLookup(x => x.Use, x => (x.Lot, x.Qty));
        _uses = db.Query("SELECT id, material_id, date, is_fix, cancelled FROM uses ORDER BY id", r => new StockUse { Id = r.GetInt64(0), MaterialId = r.GetInt64(1), Date = Store.Day(r, 2)!.Value, IsFix = r.GetInt32(3) != 0, Cancelled = r.GetInt32(4) != 0, From = from[r.GetInt64(0)].ToList() });
        var lines = db.Query("SELECT order_id, material_id, qty FROM order_lines ORDER BY id", r => (r.GetInt64(0), new OrderLine(r.GetInt64(1), Store.Dec(r, 2)!.Value))).ToLookup(x => x.Item1, x => x.Item2);
        _orders = db.Query("SELECT id, year, num, date, supplier_id, note, state FROM orders ORDER BY id", r => new Order { Id = r.GetInt64(0), Year = r.GetInt32(1), Num = r.GetInt32(2), Date = Store.Day(r, 3)!.Value, SupplierId = Id(r, 4), Note = r.GetString(5), State = (OrderState)r.GetInt32(6), Lines = lines[r.GetInt64(0)].ToList() });
        foreach (var u in _uses.Where(u => !u.Cancelled)) Count(u, 1);
    }

    void Count(StockUse u, int sign) { foreach (var (lot, q) in u.From) _out[lot] = _out.GetValueOrDefault(lot) + sign * q; }
    static string Q(decimal v) => Text.Number(v);
    /// <summary>« 1 pièce », « 3 pièces », « 2,5 kg ».</summary>
    public static string Say(decimal qty, string unit) => $"{Text.Number(qty)} {unit}{(Math.Abs(qty) >= 2 && unit.Length > 3 && unit[^1] is not ('s' or 'x' or 'z' or '.') ? "s" : "")}";
    void CheckDate(DateTime d)
    {
        if (d.Date > Today().Date) throw new StockError("La date est dans le futur.");
    }

    // ================================================================ TVA
    /// <summary>Taux proposés dans les achats, en %. Le premier est celui par défaut. Les achats déjà écrits gardent leur taux.</summary>
    public IReadOnlyList<decimal> VatRates => ParseRates(_lab.Setting("vat", "19;13;7;0"))!;
    public static IReadOnlyList<decimal>? ParseRates(string text)
    {
        var list = new List<decimal>();
        foreach (var p in text.Split([';', ' ', '%'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!Text.TryAmount(p, out var v) || v is null or < 0 or > 100) return null;
            if (!list.Contains(v.Value)) list.Add(v.Value);
        }
        return list.Count == 0 ? null : list;
    }

    // ================================================================ fournisseurs
    public IReadOnlyList<Supplier> Suppliers => _suppliers.Where(s => !s.Archived).OrderBy(s => Text.Norm(s.Name)).ToList();
    /// <summary>Pour filtrer : avec les fournisseurs retirés qui ont encore un historique.</summary>
    public IReadOnlyList<Supplier> AllSuppliers => _suppliers.OrderBy(s => s.Archived).ThenBy(s => Text.Norm(s.Name)).ToList();
    public Supplier Supplier(long id) => _suppliers.First(s => s.Id == id);
    public string SupplierName(long? id) => id is { } i ? Supplier(i).Name : "Sans fournisseur";

    public Supplier AddSupplier(string name, string phone = "", string address = "")
    {
        name = CheckName(name, _suppliers.Where(s => !s.Archived).Select(s => s.Name), "Ce fournisseur existe déjà.");
        if (_suppliers.Find(s => s.Archived && Text.Norm(s.Name) == Text.Norm(name)) is { } old)
        {
            SaveSupplier(old, name, phone, address, false);
            return old;
        }
        var n = new Supplier { Id = _db.Insert("INSERT INTO suppliers(name, phone, address) VALUES($n,$p,$a)", ("$n", name), ("$p", phone.Trim()), ("$a", address.Trim())), Name = name, Phone = phone.Trim(), Address = address.Trim() };
        _suppliers.Add(n);
        return n;
    }
    public void EditSupplier(Supplier s, string name, string phone, string address) =>
        SaveSupplier(s, CheckName(name, _suppliers.Where(x => x != s).Select(x => x.Name), "Un autre fournisseur a déjà ce nom."), phone, address, s.Archived);
    void SaveSupplier(Supplier s, string name, string phone, string address, bool archived)
    {
        _db.Exec("UPDATE suppliers SET name=$n, phone=$p, address=$a, archived=$x WHERE id=$i", ("$n", name), ("$p", phone.Trim()), ("$a", address.Trim()), ("$x", archived), ("$i", s.Id));
        (s.Name, s.Phone, s.Address, s.Archived) = (name, phone.Trim(), address.Trim(), archived);
    }
    /// <summary>Un fournisseur qui a servi est seulement retiré des listes : son historique reste.</summary>
    public void RemoveSupplier(Supplier s)
    {
        if (_lots.Any(l => l.SupplierId == s.Id) || _purchases.Any(p => p.SupplierId == s.Id) || _orders.Any(o => o.SupplierId == s.Id)) { SaveSupplier(s, s.Name, s.Phone, s.Address, true); return; }
        _lab.InTransaction(() =>
        {
            _db.Exec("UPDATE materials SET supplier_id=NULL WHERE supplier_id=$i", ("$i", s.Id));
            _db.Exec("DELETE FROM suppliers WHERE id=$i", ("$i", s.Id));
        });
        foreach (var m in _materials.Where(m => m.SupplierId == s.Id)) m.SupplierId = null;
        _suppliers.Remove(s);
    }
    static string CheckName(string name, IEnumerable<string> others, string taken)
    {
        name = name.Trim();
        if (name == "") throw new StockError("Écrivez un nom.");
        return others.Any(o => Text.Norm(o) == Text.Norm(name)) ? throw new StockError(taken) : name;
    }

    // ================================================================ matières
    public IReadOnlyList<Material> Materials => _materials.Where(m => !m.Archived).OrderBy(m => Text.Norm(m.Name)).ToList();
    public Material Material(long id) => _materials.First(m => m.Id == id);

    public Material AddMaterial(string name, string unit = DefaultUnit, decimal min = DefaultMin, long? supplierId = null)
    {
        name = CheckName(name, _materials.Where(m => !m.Archived).Select(m => m.Name), "Cette matière existe déjà.");
        if (_materials.Find(m => m.Archived && Text.Norm(m.Name) == Text.Norm(name)) is { } old)
        {
            SaveMaterial(old, name, unit, min, supplierId, false);
            return old;
        }
        CheckMin(min);
        unit = unit.Trim() is { Length: > 0 } u ? u : DefaultUnit;
        var n = new Material { Id = _db.Insert("INSERT INTO materials(name, unit, min_qty, supplier_id) VALUES($n,$u,$m,$s)", ("$n", name), ("$u", unit), ("$m", min), ("$s", supplierId)), Name = name, Unit = unit, Min = min, SupplierId = supplierId };
        _materials.Add(n);
        return n;
    }
    public void EditMaterial(Material m, string name, string unit, decimal min, long? supplierId) =>
        SaveMaterial(m, CheckName(name, _materials.Where(x => x != m).Select(x => x.Name), "Une autre matière a déjà ce nom."), unit, min, supplierId, m.Archived);
    static void CheckMin(decimal min) { if (min < 0) throw new StockError("Le seuil ne peut pas être négatif."); }
    void SaveMaterial(Material m, string name, string unit, decimal min, long? supplierId, bool archived)
    {
        CheckMin(min);
        unit = unit.Trim() is { Length: > 0 } u ? u : DefaultUnit;
        _db.Exec("UPDATE materials SET name=$n, unit=$u, min_qty=$m, supplier_id=$s, archived=$x WHERE id=$i", ("$n", name), ("$u", unit), ("$m", min), ("$s", supplierId), ("$x", archived), ("$i", m.Id));
        (m.Name, m.Unit, m.Min, m.SupplierId, m.Archived) = (name, unit, min, supplierId, archived);
    }
    /// <summary>Une matière qui a servi est seulement retirée des listes, et seulement quand son stock est vide.</summary>
    public void RemoveMaterial(Material m)
    {
        if (Qty(m.Id) > 0) throw new StockError($"Il reste {Say(Qty(m.Id), m.Unit)} de « {m.Name} » en stock. Mettez d'abord son stock à 0.");
        if (_lots.Any(l => l.MaterialId == m.Id) || _orders.Any(o => o.Lines.Any(l => l.MaterialId == m.Id))) { SaveMaterial(m, m.Name, m.Unit, m.Min, m.SupplierId, true); return; }
        _db.Exec("DELETE FROM materials WHERE id=$i", ("$i", m.Id));
        _materials.Remove(m);
    }

    // ================================================================ quantités
    bool IsActive(Lot l) => l.PurchaseId is not { } p || !Purchase(p).Cancelled;
    public IEnumerable<Lot> Lots(long? materialId = null, long? supplierId = null) =>
        _lots.Where(l => (materialId == null || l.MaterialId == materialId) && (supplierId == null || l.SupplierId == supplierId) && IsActive(l)).OrderBy(l => l.Date).ThenBy(l => l.Id);
    public decimal Left(Lot l) => l.Qty - _out.GetValueOrDefault(l.Id);
    public decimal Qty(long materialId, long? supplierId = null) => Lots(materialId, supplierId).Sum(Left);
    /// <summary>Le stock actuel de chaque fournisseur, du plus grand au plus petit.</summary>
    public IReadOnlyList<(long? SupplierId, decimal Qty)> BySupplier(long materialId) =>
        Lots(materialId).GroupBy(l => l.SupplierId).Select(g => (g.Key, g.Sum(Left))).Where(x => x.Item2 > 0).OrderByDescending(x => x.Item2).ToList();
    /// <summary>Valeur hors taxe de ce qui reste, au prix payé. Le stock de départ sans prix compte pour 0.</summary>
    public decimal Value(long? materialId = null, long? supplierId = null) => Lots(materialId, supplierId).Sum(l => Math.Round(Left(l) * (l.Price ?? 0), 3, MidpointRounding.AwayFromZero));
    public decimal? LastPrice(long materialId, long? supplierId = null) => Lots(materialId, supplierId).LastOrDefault(l => l.Price != null && l.Qty > 0)?.Price;
    public long? UsualSupplier(Material m) => (m.SupplierId ?? Lots(m.Id).LastOrDefault(l => l.SupplierId != null)?.SupplierId) is { } id && !Supplier(id).Archived ? id : null;
    public Level Level(Material m) => Qty(m.Id) is var q && q <= 0 ? Core.Level.Out : q < m.Min ? Core.Level.Low : Core.Level.Ok;

    /// <summary>Les matières sous leur seuil, les ruptures d'abord.</summary>
    public IReadOnlyList<Need> Needs() => Materials.Select(m => (m, q: Qty(m.Id))).Where(x => x.q < x.m.Min)
        .Select(x => new Need(x.m, x.q, x.m.Min - x.q, OnOrder(x.m.Id), UsualSupplier(x.m))).OrderBy(n => n.Qty > 0).ThenBy(n => Text.Norm(n.Material.Name)).ToList();

    // ================================================================ achats
    /// <summary>Les factures d'achat, la plus récente d'abord, annulées comprises.</summary>
    public IReadOnlyList<Purchase> Purchases => _purchases.OrderByDescending(p => p.Date).ThenByDescending(p => p.Id).ToList();
    public Purchase Purchase(long id) => _purchases.First(p => p.Id == id);
    public IReadOnlyList<Lot> PurchaseLots(long purchaseId) => _lots.Where(l => l.PurchaseId == purchaseId && l.Qty > 0).OrderBy(l => l.Id).ToList();
    public Cost PurchaseCost(long purchaseId) => Cost.Sum(PurchaseLots(purchaseId).Select(l => l.Cost));

    /// <summary>Enregistre une nouvelle facture (edit = null) ou corrige une facture : le stock suit dans les deux cas.</summary>
    public Purchase SavePurchase(Purchase? edit, long supplierId, string reference, DateTime date, IReadOnlyList<PurchaseLine> lines, long? orderId = null)
    {
        reference = reference.Trim();
        date = date.Date;
        if (_suppliers.All(s => s.Id != supplierId)) throw new StockError("Choisissez un fournisseur.");
        if (reference == "") throw new StockError("Écrivez le numéro de la facture.");
        CheckDate(date);
        if (edit?.Cancelled == true) throw new StockError("Cette facture est annulée.");
        if (_purchases.Any(p => p != edit && !p.Cancelled && p.SupplierId == supplierId && p.Date.Year == date.Year && Text.Norm(p.Ref) == Text.Norm(reference)))
            throw new StockError($"La facture {reference} de {SupplierName(supplierId)} est déjà enregistrée.");
        if (lines.Count == 0) throw new StockError("Ajoutez au moins une matière.");
        foreach (var l in lines)
        {
            if (_materials.All(m => m.Id != l.MaterialId)) throw new StockError("Choisissez une matière sur chaque ligne.");
            var n = Material(l.MaterialId).Name;
            if (l.Qty <= 0) throw new StockError($"La quantité de « {n} » doit être plus grande que 0.");
            if (l.Price < 0) throw new StockError($"Le prix de « {n} » ne peut pas être négatif.");
            if (l.Vat is < 0 or > 100) throw new StockError($"Le taux de TVA de « {n} » n'est pas possible.");
        }

        // ce qui est déjà consommé ne peut pas disparaître de la facture
        var old = edit == null ? [] : PurchaseLots(edit.Id);
        if (lines.Any(l => l.LotId != 0 && old.All(o => o.Id != l.LotId))) throw new StockError("Cette ligne n'est pas dans la facture.");
        foreach (var o in old.Where(o => _out.GetValueOrDefault(o.Id) > 0))
        {
            var (name, used) = (Material(o.MaterialId).Name, _out[o.Id]);
            if (lines.FirstOrDefault(l => l.LotId == o.Id) is not { } now || now.MaterialId != o.MaterialId || now.Qty < used)
                throw new StockError($"{Say(used, Material(o.MaterialId).Unit)} de « {name} » de cette facture sont déjà consommés : la ligne doit garder au moins cette quantité.");
            var first = _uses.Where(u => !u.Cancelled && u.From.Any(f => f.LotId == o.Id)).Min(u => u.Date);
            if (date > first) throw new StockError($"« {name} » de cette facture a été consommé le {first:dd/MM/yyyy} : la facture ne peut pas être plus récente.");
        }

        Purchase saved = null!;
        List<Lot> lots = [], emptied = [];
        _lab.InTransaction(() =>
        {
            if (edit == null)
                saved = new Purchase { Id = _db.Insert("INSERT INTO purchases(supplier_id, ref, date, order_id) VALUES($s,$r,$d,$o)", ("$s", supplierId), ("$r", reference), ("$d", date), ("$o", orderId)), SupplierId = supplierId, Ref = reference, Date = date, OrderId = orderId };
            else
            {
                saved = edit;
                _db.Exec("UPDATE purchases SET supplier_id=$s, ref=$r, date=$d WHERE id=$i", ("$s", supplierId), ("$r", reference), ("$d", date), ("$i", edit.Id));
                foreach (var o in old.Where(o => lines.All(l => l.LotId != o.Id)))
                    // une sortie annulée en parle encore : la ligne est vidée au lieu d'être supprimée
                    if (_uses.Any(u => u.From.Any(f => f.LotId == o.Id))) { _db.Exec("UPDATE lots SET qty='0' WHERE id=$i", ("$i", o.Id)); emptied.Add(o); }
                    else _db.Exec("DELETE FROM lots WHERE id=$i", ("$i", o.Id));
            }
            foreach (var l in lines)
            {
                (string, object?)[] args = [("$m", l.MaterialId), ("$s", supplierId), ("$p", saved.Id), ("$d", date), ("$q", l.Qty), ("$u", l.Price), ("$v", l.Vat), ("$i", l.LotId)];
                long id = l.LotId;
                if (id == 0) id = _db.Insert("INSERT INTO lots(material_id, supplier_id, purchase_id, date, qty, price, vat) VALUES($m,$s,$p,$d,$q,$u,$v)", args[..^1]);
                else _db.Exec("UPDATE lots SET material_id=$m, supplier_id=$s, purchase_id=$p, date=$d, qty=$q, price=$u, vat=$v WHERE id=$i", args);
                lots.Add(new Lot { Id = id, MaterialId = l.MaterialId, SupplierId = supplierId, PurchaseId = saved.Id, Date = date, Qty = l.Qty, Price = l.Price, Vat = l.Vat });
            }
        });
        // la mémoire ne change qu'une fois la base écrite
        if (edit == null) _purchases.Add(saved); else (saved.SupplierId, saved.Ref, saved.Date) = (supplierId, reference, date);
        foreach (var e in emptied) e.Qty = 0;
        _lots.RemoveAll(l => old.Contains(l) && !emptied.Contains(l));
        _lots.AddRange(lots);
        return saved;
    }

    /// <summary>La facture reste visible, barrée. Refusé si une partie est déjà consommée.</summary>
    public void CancelPurchase(Purchase p)
    {
        if (PurchaseLots(p.Id).FirstOrDefault(l => _out.GetValueOrDefault(l.Id) > 0) is { } used)
            throw new StockError($"{Say(_out[used.Id], Material(used.MaterialId).Unit)} de « {Material(used.MaterialId).Name} » de cette facture sont déjà consommés. Annulez d'abord cette consommation.");
        _db.Exec("UPDATE purchases SET cancelled=1 WHERE id=$i", ("$i", p.Id));
        p.Cancelled = true;
    }

    // ================================================================ sorties
    public IReadOnlyList<StockUse> Uses => _uses;

    /// <summary>Consommation d'une journée : tout est enregistré, ou rien si une quantité manque.</summary>
    public void Consume(DateTime date, IReadOnlyList<UseLine> lines)
    {
        if (lines.Count == 0) throw new StockError("Ajoutez au moins une matière.");
        TakeOut(date, lines, false);
    }

    void TakeOut(DateTime date, IReadOnlyList<UseLine> lines, bool fix)
    {
        date = date.Date;
        CheckDate(date);
        var taken = new Dictionary<long, decimal>();
        var plan = new List<(long Material, List<(long, decimal)> From)>();
        foreach (var l in lines)
        {
            if (_materials.All(x => x.Id != l.MaterialId)) throw new StockError("Choisissez une matière sur chaque ligne.");
            var m = Material(l.MaterialId);
            if (l.Qty <= 0) throw new StockError($"La quantité de « {m.Name} » doit être plus grande que 0.");
            decimal Free(Lot x) => Left(x) - taken.GetValueOrDefault(x.Id);
            var all = Lots(m.Id, l.SupplierId).Where(x => Free(x) > 0).ToList();
            var from = new List<(long, decimal)>();
            decimal need = l.Qty;
            foreach (var x in all.Where(x => x.Date <= date))
            {
                if (need == 0) break;
                var q = Math.Min(need, Free(x));
                from.Add((x.Id, q));
                need -= q;
            }
            if (need > 0)
            {
                decimal there = all.Where(x => x.Date <= date).Sum(Free), later = all.Where(x => x.Date > date).Sum(Free);
                var who = l.SupplierId == null ? "" : $" de {SupplierName(l.SupplierId)}";
                throw new StockError($"Pas assez de « {m.Name} »{who} : il reste {Say(there, m.Unit)}{(later > 0 ? $" au {date:dd/MM/yyyy} ({Q(later)} achetés après cette date)" : "")}, vous avez écrit {Q(l.Qty)}.");
            }
            foreach (var (id, q) in from) taken[id] = taken.GetValueOrDefault(id) + q;
            plan.Add((m.Id, from));
        }
        var made = new List<StockUse>();
        _lab.InTransaction(() =>
        {
            foreach (var (m, from) in plan)
            {
                var id = _db.Insert("INSERT INTO uses(material_id, date, is_fix) VALUES($m,$d,$f)", ("$m", m), ("$d", date), ("$f", fix));
                foreach (var (lot, q) in from) _db.Exec("INSERT INTO use_lots VALUES($u,$l,$q)", ("$u", id), ("$l", lot), ("$q", q));
                made.Add(new StockUse { Id = id, MaterialId = m, Date = date, IsFix = fix, From = from });
            }
        });
        foreach (var u in made) { _uses.Add(u); Count(u, 1); }
    }

    /// <summary>Remet la quantité dans les entrées d'où elle venait. La ligne reste visible, barrée.</summary>
    public void CancelUse(StockUse u)
    {
        if (u.Cancelled) return;
        if (u.From.Any(f => !IsActive(_lots.First(l => l.Id == f.LotId)))) throw new StockError("La facture d'achat de cette matière est annulée.");
        _db.Exec("UPDATE uses SET cancelled=1 WHERE id=$i", ("$i", u.Id));
        u.Cancelled = true;
        Count(u, -1);
    }

    /// <summary>Stock déjà présent sans facture, ou trouvé en plus à l'inventaire.</summary>
    public void AddStart(long materialId, decimal qty, long? supplierId, decimal? price)
    {
        if (qty <= 0) throw new StockError("La quantité doit être plus grande que 0.");
        if (price < 0) throw new StockError("Le prix ne peut pas être négatif.");
        var date = Today().Date;
        var id = _db.Insert("INSERT INTO lots(material_id, supplier_id, date, qty, price) VALUES($m,$s,$d,$q,$p)", ("$m", materialId), ("$s", supplierId), ("$d", date), ("$q", qty), ("$p", price));
        _lots.Add(new Lot { Id = id, MaterialId = materialId, SupplierId = supplierId, Date = date, Qty = qty, Price = price });
    }

    /// <summary>Inventaire : le stock total devient la quantité comptée, par une entrée ou une sortie « correction ».</summary>
    public void SetCounted(long materialId, decimal counted, long? supplierId, decimal? price = null)
    {
        if (counted < 0) throw new StockError("La quantité ne peut pas être négative.");
        var diff = counted - Qty(materialId);
        if (diff > 0) AddStart(materialId, diff, supplierId, price);
        else if (diff < 0) TakeOut(Today(), [new(materialId, -diff, supplierId)], true);
    }

    /// <summary>Toutes les entrées et sorties avec le stock restant après chacune, la plus récente d'abord.</summary>
    public IReadOnlyList<Move> Moves(long? materialId = null)
    {
        var all = _lots.Where(l => l.Qty > 0 && (materialId == null || l.MaterialId == materialId)).Select(l =>
            {
                var p = l.PurchaseId is { } id ? Purchase(id) : null;
                return new Move(l.Date, p == null ? MoveKind.Start : MoveKind.Purchase, l.MaterialId, l.Qty, [l.SupplierId], p?.Ref ?? "", 0, p?.Cancelled ?? false, null);
            })
            .Concat(_uses.Where(u => materialId == null || u.MaterialId == materialId).Select(u =>
                new Move(u.Date, u.IsFix ? MoveKind.Fix : MoveKind.Use, u.MaterialId, -u.Qty, u.From.Select(f => _lots.First(l => l.Id == f.LotId).SupplierId).Distinct().ToList(), "", 0, u.Cancelled, u)))
            .OrderBy(m => m.Date).ThenBy(m => m.Use != null).ThenBy(m => m.Use?.Id ?? 0).ToList();          // le même jour, les entrées d'abord
        var now = new Dictionary<long, decimal>();
        var done = all.Select(m =>
        {
            var q = now.GetValueOrDefault(m.MaterialId) + (m.Cancelled ? 0 : m.Qty);
            now[m.MaterialId] = q;
            return m with { After = q };
        }).ToList();
        done.Reverse();
        return done;
    }

    // ================================================================ bons de commande
    public IReadOnlyList<Order> Orders => _orders.OrderByDescending(o => o.Date).ThenByDescending(o => o.Id).ToList();
    public Order Order(long id) => _orders.First(o => o.Id == id);

    public Order AddOrder(long? supplierId, DateTime date, IReadOnlyList<OrderLine> lines, string note = "")
    {
        if (lines.Count == 0) throw new StockError("Choisissez au moins une matière.");
        if (lines.FirstOrDefault(l => l.Qty <= 0) is { } bad) throw new StockError($"La quantité de « {Material(bad.MaterialId).Name} » doit être plus grande que 0.");
        lines = lines.GroupBy(l => l.MaterialId).Select(g => new OrderLine(g.Key, g.Sum(l => l.Qty))).ToList();
        int num = _orders.Where(o => o.Year == date.Year).Select(o => o.Num).DefaultIfEmpty().Max() + 1;
        long id = 0;
        _lab.InTransaction(() =>
        {
            id = _db.Insert("INSERT INTO orders(year, num, date, supplier_id, note) VALUES($y,$n,$d,$s,$t)", ("$y", date.Year), ("$n", num), ("$d", date.Date), ("$s", supplierId), ("$t", note.Trim()));
            foreach (var l in lines) _db.Exec("INSERT INTO order_lines(order_id, material_id, qty) VALUES($o,$m,$q)", ("$o", id), ("$m", l.MaterialId), ("$q", l.Qty));
        });
        var o = new Order { Id = id, Year = date.Year, Num = num, Date = date.Date, SupplierId = supplierId, Note = note.Trim(), Lines = lines };
        _orders.Add(o);
        return o;
    }
    public void SetOrderState(Order o, OrderState state)
    {
        _db.Exec("UPDATE orders SET state=$s WHERE id=$i", ("$s", (int)state), ("$i", o.Id));
        o.State = state;
    }
    /// <summary>Ce qui reste à recevoir, d'après les factures d'achat liées au bon. Vide : tout est arrivé.</summary>
    public IReadOnlyList<OrderLine> Pending(Order o)
    {
        var got = _lots.Where(l => l.PurchaseId is { } p && Purchase(p).OrderId == o.Id && IsActive(l)).GroupBy(l => l.MaterialId).ToDictionary(g => g.Key, g => g.Sum(l => l.Qty));
        return o.Lines.Select(l => l with { Qty = l.Qty - got.GetValueOrDefault(l.MaterialId) }).Where(l => l.Qty > 0).ToList();
    }
    public decimal OnOrder(long materialId) => _orders.Where(o => o.State == OrderState.Open && o.Lines.Any(l => l.MaterialId == materialId)).SelectMany(Pending).Where(l => l.MaterialId == materialId).Sum(l => l.Qty);
}
