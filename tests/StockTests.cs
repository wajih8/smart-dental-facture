using SmartDental.Core;

namespace Tests;

public sealed class StockTests : IDisposable
{
    readonly string _file = Path.Combine(Path.GetTempPath(), $"stock-{Guid.NewGuid():N}.db");
    Lab _lab;
    Stock S => _lab.Stock;
    readonly Supplier _x, _y;
    readonly Material _zir, _wax;
    static DateTime D(int day) => new(2026, 3, day);

    public StockTests()
    {
        _lab = Open();
        (_x, _y) = (S.AddSupplier("Société X", "71 000 000"), S.AddSupplier("Société Y"));
        (_zir, _wax) = (S.AddMaterial("Disque zircone"), S.AddMaterial("Cire", "kg", 1));
    }
    Lab Open() { var l = new Lab(_file, 2026); l.Stock.Today = () => D(31); return l; }
    void Reopen() { _lab.Dispose(); _lab = Open(); }
    public void Dispose() { _lab.Dispose(); File.Delete(_file); }

    Purchase Buy(Supplier s, string no, int day, params PurchaseLine[] lines) => S.SavePurchase(null, s.Id, no, D(day), lines);
    static string Refused(Action a) => Assert.Throws<StockError>(a).Message;

    [Fact]
    public void Whole_workflow_survives_a_restart()
    {
        Assert.Equal(2, _zir.Min);
        Assert.Equal(Level.Out, S.Level(_zir));
        Buy(_x, "F-10", 2, new(_zir.Id, 3, 120, 19), new(_wax.Id, 2.5m, 40, 7));
        Buy(_y, "88", 5, new PurchaseLine(_zir.Id, 2, 110.5m, 19));
        Assert.Equal((5m, 3m, 2m), (S.Qty(_zir.Id), S.Qty(_zir.Id, _x.Id), S.Qty(_zir.Id, _y.Id)));
        Assert.Empty(S.Needs());

        S.Consume(D(6), [new(_zir.Id, 4)]);                                   // le plus ancien d'abord : 3 de X, 1 de Y
        Reopen();
        Assert.Equal((1m, 0m, 1m), (S.Qty(_zir.Id), S.Qty(_zir.Id, _x.Id), S.Qty(_zir.Id, _y.Id)));
        Assert.Equal(110.5m, S.Value(_zir.Id));
        var need = Assert.Single(S.Needs());
        Assert.Equal((_zir.Id, 1m, 1m, 0m, (long?)_y.Id), (need.Material.Id, need.Qty, need.Missing, need.OnOrder, need.SupplierId));
        Assert.Equal([1m, 5m, 3m], S.Moves(_zir.Id).Select(m => m.After));
        Assert.Equal([_x.Id, _y.Id], S.Moves(_zir.Id)[0].Suppliers);

        var order = S.AddOrder(_y.Id, D(7), [new(_zir.Id, 4)]);
        Assert.Equal("001/2026", order.Name);
        Assert.Equal(0, S.Needs()[0].ToOrder);                                // déjà commandé
        S.SavePurchase(null, _y.Id, "90", D(8), [new(_zir.Id, 3, 111, 19)], order.Id);
        Assert.Equal([new OrderLine(_zir.Id, 1)], S.Pending(order));
        Reopen();
        Assert.Equal((4m, 1m), (S.Qty(_zir.Id), S.OnOrder(_zir.Id)));
        Assert.Empty(S.Needs());
    }

    [Fact]
    public void Costs_follow_the_formulas()
    {
        var p = Buy(_x, "1", 1, new(_zir.Id, 3, 12.345m, 19), new(_wax.Id, 2, 10, 7));
        Assert.Equal(new Cost(37.035m, 7.037m), Cost.Of(3, 12.345m, 19));
        Assert.Equal((57.035m, 8.437m, 65.472m), (S.PurchaseCost(p.Id).Ht, S.PurchaseCost(p.Id).Vat, S.PurchaseCost(p.Id).Ttc));
    }

    [Fact]
    public void Too_much_is_refused_and_nothing_changes()
    {
        Buy(_x, "1", 10, new(_zir.Id, 3, 1, 0), new(_wax.Id, 5, 1, 0));
        Assert.Contains("il reste 3", Refused(() => S.Consume(D(11), [new(_wax.Id, 1), new(_zir.Id, 3.5m)])));
        Assert.Contains("il reste 1", Refused(() => S.Consume(D(11), [new(_zir.Id, 2), new(_zir.Id, 2)])));   // deux lignes de la même matière
        Assert.Contains("Société Y", Refused(() => S.Consume(D(11), [new(_zir.Id, 1, _y.Id)])));
        Assert.Contains("achetés après", Refused(() => S.Consume(D(9), [new(_zir.Id, 1)])));
        Refused(() => S.Consume(D(31).AddDays(1), [new(_zir.Id, 1)]));
        Refused(() => S.Consume(D(11), [new(_zir.Id, -1)]));
        Refused(() => S.Consume(D(11), []));
        Reopen();
        Assert.Equal((3m, 5m, 0), (S.Qty(_zir.Id), S.Qty(_wax.Id), S.Uses.Count));
    }

    [Fact]
    public void Bad_purchases_are_refused()
    {
        var ok = new PurchaseLine(_zir.Id, 1, 1, 19);
        Buy(_x, "A 1", 1, ok);
        Assert.Contains("déjà", Refused(() => Buy(_x, "a 1", 2, ok)));
        Buy(_y, "A 1", 2, ok);
        Refused(() => Buy(_x, " ", 2, ok));
        Refused(() => Buy(_x, "2", 2));
        Refused(() => Buy(_x, "2", 2, ok with { Qty = 0 }));
        Refused(() => Buy(_x, "2", 2, ok with { Price = -1 }));
        Refused(() => Buy(_x, "2", 2, ok with { Vat = 101 }));
        Assert.Equal(2, S.Qty(_zir.Id));
    }

    [Fact]
    public void A_purchase_can_be_corrected_but_not_below_what_was_used()
    {
        var p = Buy(_x, "1", 1, new(_zir.Id, 5, 100, 19), new(_wax.Id, 1, 10, 19));
        S.Consume(D(3), [new(_zir.Id, 2)]);
        var lot = S.PurchaseLots(p.Id)[0];
        Assert.Contains("déjà consommés", Refused(() => S.CancelPurchase(p)));
        Refused(() => S.SavePurchase(p, _x.Id, "1", D(1), [new(_zir.Id, 1, 100, 19, lot.Id)]));
        Refused(() => S.SavePurchase(p, _x.Id, "1", D(1), [new(_wax.Id, 1, 10, 19)]));
        Assert.Contains("03/03/2026", Refused(() => S.SavePurchase(p, _x.Id, "1", D(4), [new(_zir.Id, 5, 100, 19, lot.Id)])));
        S.SavePurchase(p, _y.Id, "1b", D(2), [new(_zir.Id, 4, 90, 7, lot.Id)]);
        Reopen();
        Assert.Equal((2m, 180m, 0m), (S.Qty(_zir.Id, _y.Id), S.Value(), S.Qty(_wax.Id)));

        S.CancelUse(S.Uses[0]);
        S.CancelPurchase(S.Purchases[0]);
        Reopen();
        Assert.Equal(0, S.Qty(_zir.Id));
        Assert.All(S.Moves(), m => Assert.True(m.Cancelled));                 // l'historique reste
        Buy(_y, "1b", 2, new PurchaseLine(_zir.Id, 1, 1, 0));                 // le numéro annulé peut être réécrit
    }

    [Fact]
    public void Line_whose_use_was_cancelled_can_be_removed()
    {
        var p = Buy(_x, "1", 1, new(_zir.Id, 5, 100, 19), new(_wax.Id, 1, 10, 19));
        S.Consume(D(3), [new(_zir.Id, 2)]);
        S.CancelUse(S.Uses[0]);
        S.SavePurchase(p, _x.Id, "1", D(1), [new(_wax.Id, 1, 10, 19, S.PurchaseLots(p.Id)[1].Id)]);
        Assert.NotEmpty(S.Moves());
        Reopen();
        Assert.Equal(0, S.Qty(_zir.Id));
        Assert.NotEmpty(S.Moves());
    }

    [Fact]
    public void Inventory_count_goes_up_and_down()
    {
        S.SetCounted(_zir.Id, 4, _x.Id, 50);
        Assert.Equal((4m, 200m), (S.Qty(_zir.Id, _x.Id), S.Value(_zir.Id)));
        S.SetCounted(_zir.Id, 1, null);
        Assert.Equal((1m, MoveKind.Fix, -3m), (S.Qty(_zir.Id), S.Moves(_zir.Id)[0].Kind, S.Moves(_zir.Id)[0].Qty));
        S.SetCounted(_zir.Id, 1, null);
        Assert.Equal(2, S.Moves(_zir.Id).Count);
        Refused(() => S.SetCounted(_zir.Id, -1, null));
    }

    [Fact]
    public void Used_suppliers_and_materials_keep_their_history()
    {
        Buy(_x, "1", 1, new PurchaseLine(_zir.Id, 1, 1, 0));
        Refused(() => S.RemoveMaterial(_zir));
        S.Consume(D(2), [new(_zir.Id, 1)]);
        S.RemoveMaterial(_zir); S.RemoveMaterial(_wax); S.RemoveSupplier(_x); S.RemoveSupplier(_y);
        Reopen();
        Assert.Empty(S.Materials); Assert.Empty(S.Suppliers); Assert.Empty(S.Needs());
        Assert.Equal("Société X", Assert.Single(S.AllSuppliers).Name);
        Assert.Equal(_zir.Id, S.AddMaterial("disque ZIRCONE").Id);             // le même nom la fait revenir
        Assert.Equal(2, S.Moves(_zir.Id).Count);
        Refused(() => S.AddMaterial("Disque zircone"));
    }

    [Fact]
    public void Threshold_is_per_material_and_five_suppliers_work()
    {
        foreach (var n in new[] { "C", "D", "E" }) Buy(S.AddSupplier(n), "1", 1, new PurchaseLine(_zir.Id, 1, 1, 0));
        Assert.Equal((5, 3m), (S.Suppliers.Count, S.Qty(_zir.Id)));
        S.EditMaterial(_zir, "Disque", "pièce", 10, _y.Id);
        var n1 = S.Needs().Single(n => n.Material == _zir);
        Assert.Equal((Level.Low, 7m, (long?)_y.Id), (S.Level(_zir), n1.Missing, n1.SupplierId));
        S.EditMaterial(_zir, "Disque", "pièce", 3, null);
        Assert.Equal(Level.Ok, S.Level(_zir));                                // égal au seuil : pas en dessous
    }

    [Fact]
    public void Orders_have_no_price_anywhere()
    {
        var names = new[] { typeof(Order), typeof(OrderLine) }.SelectMany(t => t.GetProperties()).Select(p => p.Name);
        Assert.DoesNotContain(names, n => n.Contains("Price") || n.Contains("Cost") || n.Contains("Vat") || n.Contains("Total") || n.Contains("Ht"));
        Refused(() => S.AddOrder(null, D(1), []));
        Refused(() => S.AddOrder(null, D(1), [new(_zir.Id, 0)]));
        var o = S.AddOrder(null, D(1), [new(_zir.Id, 2), new(_wax.Id, 1)]);
        Assert.Equal(2, S.AddOrder(_x.Id, D(1), [new(_zir.Id, 1)]).Num);
        Assert.Equal(3, S.OnOrder(_zir.Id));
        S.SetOrderState(o, OrderState.Cancelled);
        Assert.Equal(1, S.OnOrder(_zir.Id));
    }

    [Fact]
    public void Units_are_written_in_plural() => Assert.Equal(["1 pièce", "3 pièces", "1,5 boîte", "2,5 kg", "4 litres"], [Stock.Say(1, "pièce"), Stock.Say(3, "pièce"), Stock.Say(1.5m, "boîte"), Stock.Say(2.5m, "kg"), Stock.Say(4, "litres")]);

    [Fact]
    public void Vat_rates_are_a_setting()
    {
        Assert.Equal([19m, 13m, 7m, 0m], S.VatRates);
        Assert.Equal([7.5m, 20m], Stock.ParseRates("7,5 ; 20 % ; 20"));
        Assert.Null(Stock.ParseRates("")); Assert.Null(Stock.ParseRates("abc")); Assert.Null(Stock.ParseRates("120"));
    }
}
