using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using SmartDental.Core;
using static SmartDental.App.Views.Ui;

namespace SmartDental.App.Views;

/// <summary>Stock des matières premières : matières, à commander, achats, consommation, mouvements, bons de commande, fournisseurs.</summary>
public sealed class StockView : UserControl
{
    enum Part { Materials, Needs, Purchases, Use, Moves, Orders, Suppliers }
    const int Many = 100;
    const int AllYears = 0;

    // les choix restent quand on change d'onglet
    static Part _part;
    static long? _supplier;
    static long? _material;
    static int? _year;
    static string _search = "";
    static List<Draft> _use = [new()];
    static string? _useDate;
    readonly HashSet<string> _full = [];
    readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

    static Stock S => App.Lab.Stock;

    public StockView()
    {
        Content = _scroll;
        Draw();
    }

    void Set(Action change) { double y = _scroll.VerticalOffset; change(); Draw(); _scroll.UpdateLayout(); _scroll.ScrollToVerticalOffset(y); }
    void Go(Part p) { _part = p; _material = null; Draw(); _scroll.ScrollToTop(); }
    void OpenMaterial(long id) { _material = id; _part = Part.Materials; Draw(); _scroll.ScrollToTop(); }

    void Draw()
    {
        if (_supplier is { } s && S.AllSuppliers.All(x => x.Id != s)) _supplier = null;
        if (_material is { } m && S.Materials.All(x => x.Id != m)) _material = null;
        var page = new StackPanel { Margin = new Thickness(32, 24, 32, 16) };
        page.Children.Add(Top());
        if (_material is { } id) MaterialPage(page, S.Material(id));
        else switch (_part)
        {
            case Part.Materials: MaterialsPage(page); break;
            case Part.Needs: NeedsPage(page); break;
            case Part.Purchases: PurchasesPage(page); break;
            case Part.Use: UsePage(page); break;
            case Part.Moves: page.Children.Add(Card(Titled("Mouvements", "Toutes les entrées et sorties. « Stock après » compte tous les fournisseurs.", MoveTable(S.Moves().Where(Mine), true, "moves")))); break;
            case Part.Orders: OrdersPage(page); break;
            case Part.Suppliers: SuppliersPage(page); break;
        }
        _scroll.Content = page;
    }

    bool Mine(Move m) => _supplier == null || m.Suppliers.Contains(_supplier);
    static string Day(DateTime d) => d.ToString("dd/MM/yyyy", Text.Fr);
    static TextBlock None(string t) => Small(t);
    static UniformGrid TileRow(params Border[] tiles)
    {
        var g = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, -16, 0) };
        foreach (var t in tiles) g.Children.Add(t);
        return g;
    }

    /// <summary>Les longues listes montrent leurs premières lignes, avec un bouton pour le reste.</summary>
    UIElement Long<X>(IEnumerable<X> all, string key, string none, Func<IEnumerable<X>, StackPanel> table)
    {
        var list = all.ToList();
        if (list.Count == 0) return None(none);
        bool cut = list.Count > Many && !_full.Contains(key);
        var t = table(cut ? list.Take(Many) : list);
        if (cut) { var b = Btn($"Tout afficher ({list.Count})", () => Set(() => _full.Add(key))); b.Margin = new Thickness(0, 12, 0, 0); b.HorizontalAlignment = HorizontalAlignment.Left; t.Children.Add(b); }
        return t;
    }

    // ------------------------------------------------------------ haut de page
    UIElement Top()
    {
        int needs = S.Needs().Count;
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 16), MinHeight = 36 };
        if (_part != Part.Suppliers && _material == null)
        {
            var who = Combo("Fournisseur", S.AllSuppliers.Select(s => new Pick<long?>(s.Id, s.Name + (s.Archived ? " (retiré)" : ""))).Prepend(new Pick<long?>(null, "Tous les fournisseurs")), _supplier, v => Dispatcher.BeginInvoke(() => Set(() => _supplier = v)), 250);
            DockPanel.SetDock(who, Dock.Right);
            head.Children.Add(who);
        }
        head.Children.Add(T("Stock", "H1"));
        var pills = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        foreach (var (p, name) in new[] { (Part.Materials, "Matières"), (Part.Needs, needs == 0 ? "À commander" : $"À commander ({needs})"), (Part.Purchases, "Achats"), (Part.Use, "Consommation"), (Part.Moves, "Mouvements"), (Part.Orders, "Bons de commande"), (Part.Suppliers, "Fournisseurs") })
        {
            var b = Btn(name, () => Go(p), _part == p ? "Primary" : null);
            b.Margin = new Thickness(0, 0, 8, 8);
            pills.Children.Add(b);
        }
        return new StackPanel { Children = { head, pills } };
    }

    static UIElement LevelTag(Material m)
    {
        var (text, back, ink) = S.Level(m) switch { Level.Out => ("Rupture", "DangerSoft", "Danger"), Level.Low => ("Stock bas", "WarnSoft", "Warn"), _ => ("OK", "AccentSoft", "AccentDark") };
        return Badge(text, back, ink);
    }
    static Border Badge(string text, string back, string ink) => new() { Background = R(back), CornerRadius = new CornerRadius(5), Padding = new Thickness(8, 2, 8, 3), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = text, Foreground = R(ink), FontSize = 12, FontWeight = FontWeights.SemiBold } };
    static string Split(Material m) => string.Join(",  ", S.BySupplier(m.Id).Select(x => $"{S.SupplierName(x.SupplierId)} {Text.Number(x.Qty)}"));

    // ------------------------------------------------------------ matières
    void MaterialsPage(StackPanel page)
    {
        var mine = S.Materials.Where(m => _supplier == null || S.Lots(m.Id, _supplier).Any() || S.UsualSupplier(m) == _supplier).ToList();
        int low = mine.Count(m => S.Level(m) == Level.Low), gone = mine.Count(m => S.Level(m) == Level.Out);
        page.Children.Add(TileRow(
            Tile("Matières", mine.Count.ToString(), _supplier == null ? "tous fournisseurs" : "de ce fournisseur"),
            Tile("Stock bas", low.ToString(), "sous le seuil minimum", low > 0 ? "Warn" : "Ink"),
            Tile("Rupture", gone.ToString(), "plus rien en stock", gone > 0 ? "Danger" : "Ink"),
            Tile("Valeur du stock HT", Exact(S.Value(null, _supplier)), "au prix payé", "Accent")));

        var host = new ContentControl { Focusable = false };
        void List()
        {
            var found = mine.Where(m => Text.Norm(m.Name).Contains(Text.Norm(_search)));
            (string, GridLength, bool)[] cols = [("Matière", Star(3), false), ("État", Px(110), false), .. _supplier == null ? Array.Empty<(string, GridLength, bool)>() : [("Chez ce fournisseur", Px(110), true)],
                ("Stock total", Px(100), true), ("Seuil", Px(70), true), ("Unité", Px(90), false), ("Par fournisseur", Star(3), false), ("Dernier prix HT", Px(110), true), ("Valeur HT", Px(110), true)];
            host.Content = Long(found, "materials", mine.Count == 0 && _supplier != null ? "Aucune matière de ce fournisseur." : mine.Count == 0 ? "Aucune matière pour le moment. Ajoutez vos fournisseurs, puis vos matières ou directement une facture d'achat." : "Aucune matière avec ce nom.", some => Rows(cols, some.Select(m => new Row([
                Cut(m.Name, true), LevelTag(m), .. _supplier == null ? Array.Empty<UIElement>() : [Right(Text.Number(S.Qty(m.Id, _supplier)), true)],
                Right(Text.Number(S.Qty(m.Id)), true), Right(Text.Number(m.Min)), Cut(m.Unit), Cut(Split(m)),
                Right(S.LastPrice(m.Id, _supplier) is { } p ? Text.Money(p) : "–"), Right(Text.Money(S.Value(m.Id, _supplier)))], () => OpenMaterial(m.Id), false, m.Name))));
        }
        List();
        var tools = new DockPanel { Margin = new Thickness(0, 0, 0, 12), LastChildFill = false };
        var search = Field("Chercher une matière", _search, v => { _search = v; List(); }, 220);
        var add = new StackPanel { Orientation = Orientation.Horizontal, Children = {
            Btn("Nouvelle matière", () => { if (StockDialogs.EditMaterial(null, true) != null) Set(() => { }); }, null, "\uE710"), Btn("Nouvel achat", () => NewPurchase(), "Primary", "\uE710") } };
        DockPanel.SetDock(add, Dock.Left); DockPanel.SetDock(search, Dock.Right);
        var find = T("Chercher", "Small"); find.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(find, Dock.Right);
        tools.Children.Add(add); tools.Children.Add(search); tools.Children.Add(find);
        page.Children.Add(Card(new StackPanel { Children = { tools, host } }));
    }

    void MaterialPage(StackPanel page, Material m)
    {
        var bar = new DockPanel { Margin = new Thickness(0, 4, 0, 14), LastChildFill = false };
        var left = new StackPanel { Orientation = Orientation.Horizontal, Children = { IconBtn("\uE72B", "Retour aux matières", () => Set(() => _material = null)), new TextBlock { Text = m.Name, FontSize = 20, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 14, 0) }, LevelTag(m) } };
        var right = new StackPanel { Orientation = Orientation.Horizontal, Children = { Btn("Corriger le stock", () => { StockDialogs.Count(m); Set(() => { }); }), Btn("Modifier", () => { StockDialogs.EditMaterial(m); Set(() => { }); }) } };
        DockPanel.SetDock(left, Dock.Left); DockPanel.SetDock(right, Dock.Right);
        bar.Children.Add(left); bar.Children.Add(right);
        page.Children.Add(bar);
        var ordered = S.OnOrder(m.Id);
        page.Children.Add(TileRow(
            Tile("Stock total", $"{Stock.Say(S.Qty(m.Id), m.Unit)}", Split(m) is { Length: > 0 } sp ? sp : "vide", S.Level(m) switch { Level.Out => "Danger", Level.Low => "Warn", _ => "Accent" }),
            Tile("Seuil minimum", Text.Number(m.Min), ordered > 0 ? $"{Text.Number(ordered)} déjà commandé" : "rien en commande"),
            Tile("Dernier prix HT", S.LastPrice(m.Id) is { } p ? Exact(p) : "–", "à l'unité"),
            Tile("Valeur du stock HT", Exact(S.Value(m.Id)), "au prix payé")));
        page.Children.Add(Card(Titled("Entrées par fournisseur", "D'où vient chaque quantité, et combien elle a coûté.", Long(S.Lots(m.Id).Where(l => l.Qty > 0).Reverse(), "lots", "Aucune entrée.", some => Rows(
            [("Date", Px(90), false), ("Fournisseur", Star(1), false), ("Facture", Px(130), false), ("Entré", Px(70), true), ("Reste", Px(70), true), ("Prix unité HT", Px(100), true), ("Total HT", Px(100), true), ("TVA %", Px(64), true), ("TVA", Px(90), true), ("Total TTC", Px(104), true)],
            some.Select(l => new Row([T(Day(l.Date)), Cut(S.SupplierName(l.SupplierId)), Cut(l.PurchaseId is { } pid ? S.Purchase(pid).Ref : "sans facture"), Right(Text.Number(l.Qty)), Right(Text.Number(S.Left(l)), true), .. Money(l)])))))));
        page.Children.Add(Card(Titled("Mouvements", null, MoveTable(S.Moves(m.Id), false, "one"))));
    }

    static UIElement[] Money(Lot l) => l.Price is not { } p ? [Right("–"), Right("–"), Right("–"), Right("–"), Right("–")]
        : [Right(Text.Money(p)), Right(Text.Money(l.Cost.Ht)), Right(Text.Number(l.Vat)), Right(Text.Money(l.Cost.Vat)), Right(Text.Money(l.Cost.Ttc), true)];

    // ------------------------------------------------------------ mouvements
    UIElement MoveTable(IEnumerable<Move> moves, bool withName, string key) => Long(moves, key, "Aucun mouvement.", some => Rows(
        [("Date", Px(90), false), ("Mouvement", Px(150), false), .. withName ? [("Matière", Star(3), false)] : Array.Empty<(string, GridLength, bool)>(), ("Quantité", Px(80), true), ("Stock après", Px(90), true), ("Fournisseur", Star(2), false), ("Facture", Px(130), false), ("", Px(44), true)],
        some.Select(m =>
        {
            var kind = m.Kind switch { MoveKind.Purchase => "Achat", MoveKind.Start => "Ajout sans facture", MoveKind.Use => "Consommation", _ => "Correction" };
            var mat = S.Material(m.MaterialId);
            UIElement undo = m.Use is { Cancelled: false } u ? IconBtn("\uE7A7", "Annuler cette sortie", () =>
            {
                if (Ask.Confirm("Annuler cette sortie ?", $"{Stock.Say(u.Qty, mat.Unit)} de « {mat.Name} » reviennent dans le stock. La ligne reste visible, barrée.", "Annuler la sortie")) Set(() => Try(() => S.CancelUse(u)));
            }) : new TextBlock();
            UIElement[] cells = [T(Day(m.Date)), Cut(kind + (m.Cancelled ? " (annulé)" : "")), .. withName ? [Cut(mat.Name)] : Array.Empty<UIElement>(), Right((m.Qty > 0 ? "+" : "–") + Text.Number(Math.Abs(m.Qty)), true), Right(Text.Number(m.After)), Cut(string.Join(", ", m.Suppliers.Select(S.SupplierName))), Cut(m.Ref), undo];
            if (m.Cancelled) foreach (var t in cells.OfType<TextBlock>()) { t.Foreground = R("Muted"); t.TextDecorations = TextDecorations.Strikethrough; }
            return new Row(cells);
        })));

    // ------------------------------------------------------------ à commander
    void NeedsPage(StackPanel page)
    {
        var needs = S.Needs().Where(n => _supplier == null || n.SupplierId == _supplier).ToList();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0), Children = {
            Btn(_supplier is { } s ? $"Bon de commande pour {S.SupplierName(s)}" : "Bon de commande global", () => NewOrder(_supplier), "Primary") } };
        if (_supplier == null) buttons.Children.Add(Btn("Bon pour un seul fournisseur", () => NewOrder(needs.FirstOrDefault(n => n.ToOrder > 0 && n.SupplierId != null)?.SupplierId ?? S.Suppliers.FirstOrDefault()?.Id)));
        page.Children.Add(Card(Titled("À commander", "Les matières dont le stock est passé sous leur seuil minimum.", new StackPanel { Children = {
            Long(needs, "needs", "Rien à commander : toutes les matières sont au-dessus de leur seuil.", some => Rows(
                [("Matière", Star(3), false), ("État", Px(110), false), ("En stock", Px(90), true), ("Seuil", Px(80), true), ("Il manque", Px(90), true), ("Déjà commandé", Px(110), true), ("Unité", Px(90), false), ("Fournisseur habituel", Star(2), false)],
                some.Select(n => new Row([Cut(n.Material.Name, true), LevelTag(n.Material), Right(Text.Number(n.Qty)), Right(Text.Number(n.Material.Min)), Right(Text.Number(n.Missing), true), Right(n.OnOrder == 0 ? "–" : Text.Number(n.OnOrder)), Cut(n.Material.Unit), Cut(n.SupplierId is { } id ? S.SupplierName(id) : "–")],
                    () => OpenMaterial(n.Material.Id), false, n.Material.Name)))), buttons } })));
    }

    void NewOrder(long? to)
    {
        if (StockDialogs.NewOrder(to) is not { } o) return;
        Go(Part.Orders);
        new PreviewWindow(o).ShowDialog();
    }

    // ------------------------------------------------------------ achats
    void NewPurchase(Order? from = null)
    {
        if (!StockDialogs.EditPurchase(null, from, _supplier)) return;
        _year = null;
        Set(() => { });
        MainWindow.Current.Toast("Achat enregistré, le stock est à jour.");
    }

    void PurchasesPage(StackPanel page)
    {
        var all = S.Purchases;
        var years = all.Select(p => p.Date.Year).Distinct().ToList();
        if (_year is not { } y || (y != AllYears && !years.Contains(y))) _year = y = years.FirstOrDefault(AllYears);
        var shown = all.Where(p => (_supplier == null || p.SupplierId == _supplier) && (y == AllYears || p.Date.Year == y)).ToList();
        var valid = shown.Where(p => !p.Cancelled).ToList();
        var total = Cost.Sum(valid.Select(p => S.PurchaseCost(p.Id)));

        var tools = new DockPanel { Margin = new Thickness(0, 0, 0, 16), LastChildFill = false };
        var add = Btn("Nouvel achat", () => NewPurchase(), "Primary", "\uE710");
        var when = Combo("Année", years.Select(v => new Pick<int>(v, v.ToString())).Prepend(new Pick<int>(AllYears, "Toutes les années")), y, v => Dispatcher.BeginInvoke(() => Set(() => _year = v)), 180);
        DockPanel.SetDock(add, Dock.Left); DockPanel.SetDock(when, Dock.Right);
        tools.Children.Add(add); tools.Children.Add(when);
        page.Children.Add(tools);
        page.Children.Add(TileRow(Tile("Factures d'achat", valid.Count.ToString(), y == AllYears ? "toutes les années" : $"en {y}"), Tile("Total HT", Exact(total.Ht), "hors taxe"), Tile("TVA", Exact(total.Vat), " "), Tile("Total TTC", Exact(total.Ttc), "sans le timbre fiscal", "Accent")));

        page.Children.Add(Card(Titled("Factures", "Cliquez une facture pour la voir ou la corriger.", Long(shown, "purchases", "Aucun achat pour ce choix.", some => Rows(
            [("Date", Px(90), false), ("N°", Px(130), false), ("Fournisseur", Star(2), false), ("Matières", Star(3), false), ("Total HT", Px(110), true), ("TVA", Px(100), true), ("Total TTC", Px(110), true)],
            some.Select(p =>
            {
                var c = S.PurchaseCost(p.Id);
                UIElement[] cells = [T(Day(p.Date)), Cut(p.Ref + (p.Cancelled ? " (annulée)" : ""), true), Cut(S.SupplierName(p.SupplierId)), Cut(string.Join(", ", S.PurchaseLots(p.Id).Select(l => $"{S.Material(l.MaterialId).Name} × {Text.Number(l.Qty)}"))), Right(Text.Money(c.Ht)), Right(Text.Money(c.Vat)), Right(Text.Money(c.Ttc), true)];
                if (!p.Cancelled) return new Row(cells, () => { if (StockDialogs.EditPurchase(p)) { Set(() => { }); MainWindow.Current.Toast("Le stock est à jour."); } }, false, "Facture " + p.Ref);
                foreach (var t in cells.OfType<TextBlock>()) { t.Foreground = R("Muted"); t.TextDecorations = TextDecorations.Strikethrough; }
                return new Row(cells);
            }))))));

        if (valid.Count == 0) return;
        page.Children.Add(Card(Titled("Détail par matière", null, Long(valid.SelectMany(p => S.PurchaseLots(p.Id).Select(l => (p, l))), "detail", "", some => Rows(
            [("Date", Px(90), false), ("N°", Px(110), false), ("Fournisseur", Star(2), false), ("Matière", Star(3), false), ("Quantité", Px(76), true), ("Prix unité HT", Px(96), true), ("Total HT", Px(96), true), ("TVA %", Px(60), true), ("TVA", Px(84), true), ("Total TTC", Px(100), true)],
            some.Select(x => new Row([T(Day(x.p.Date)), Cut(x.p.Ref), Cut(S.SupplierName(x.p.SupplierId)), Cut(S.Material(x.l.MaterialId).Name), Right(Text.Number(x.l.Qty)), .. Money(x.l)])))))));

        UIElement Sums(string head, IEnumerable<(string Name, Cost Cost)> rows) => Rows([(head, Star(1), false), ("Total HT", Px(100), true), ("TVA", Px(90), true), ("Total TTC", Px(104), true)], rows.Select(r => new Row([Cut(r.Name), Right(Text.Money(r.Cost.Ht)), Right(Text.Money(r.Cost.Vat)), Right(Text.Money(r.Cost.Ttc), true)])));
        Cost Of(IEnumerable<Purchase> ps) => Cost.Sum(ps.Select(p => S.PurchaseCost(p.Id)));
        var two = Cols(Star(1), Px(16), Star(1));
        two.Children.Add(At(Card(Titled("Par fournisseur", null, Sums("Fournisseur", valid.GroupBy(p => p.SupplierId).Select(g => (S.SupplierName(g.Key), Of(g))).OrderByDescending(x => x.Item2.Ttc)))), 0));
        two.Children.Add(At(Card(Titled("Par mois", null, Sums("Mois", valid.GroupBy(p => (p.Date.Year, p.Date.Month)).OrderByDescending(g => g.Key).Select(g => (Text.Period(g.Key.Year, g.Key.Month), Of(g)))))), 2));
        page.Children.Add(two);
    }

    // ------------------------------------------------------------ consommation du jour
    void UsePage(StackPanel page)
    {
        var box = new StackPanel();
        var day = Field("Date", _useDate ?? Day(S.Today()), v => _useDate = v, 120);
        var when = T("Date"); when.Margin = new Thickness(0, 0, 10, 0);
        box.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14), Children = { when, day } });
        GridLength[] w = [Star(3), Px(12), Px(100), Px(12), Star(2), Px(16), Star(2), Px(40)];
        var head = Cols(w);
        foreach (var (t, i) in new[] { ("Matière", 0), ("Quantité", 2), ("Prise chez", 4), ("Disponible", 6) }) head.Children.Add(At(Head(t, i == 2), i));
        head.Margin = new Thickness(0, 0, 0, 6);
        box.Children.Add(head);
        foreach (var d in _use.ToList())
        {
            if (d.MaterialId is { } old && S.Materials.All(m => m.Id != old)) d.MaterialId = null;
            if (d.SupplierId is { } os && S.AllSuppliers.All(s => s.Id != os)) d.SupplierId = null;
            var g = Cols(w);
            var left = T("", "Small");
            void Show() => left.Text = d.MaterialId is { } m ? $"{Stock.Say(S.Qty(m, d.SupplierId), S.Material(m).Unit)}" : "";
            Show();
            g.Children.Add(At(StockDialogs.MaterialBox(d.MaterialId, v => { d.MaterialId = v; Show(); }), 0));
            g.Children.Add(At(Field("Quantité", d.Qty, v => d.Qty = v, right: true), 2));
            g.Children.Add(At(Combo("Prise chez", S.AllSuppliers.Select(s => new Pick<long?>(s.Id, s.Name)).Prepend(new Pick<long?>(null, "Le plus ancien d'abord")), d.SupplierId, v => { d.SupplierId = v; Show(); }), 4));
            g.Children.Add(At(left, 6));
            g.Children.Add(At(IconBtn("\uE711", "Enlever la ligne", () => Set(() => { _use.Remove(d); if (_use.Count == 0) _use.Add(new()); })), 7));
            g.Margin = new Thickness(0, 0, 0, 6);
            box.Children.Add(g);
        }
        box.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0), Children = { Btn("Ajouter une matière", () => Set(() => _use.Add(new())), null, "\uE710"), Btn("Valider la consommation", SaveUse, "Primary") } });
        page.Children.Add(Card(Titled("Consommation du jour", "Écrivez ce qui a été utilisé, puis validez : le stock baisse tout seul.", box)));
        page.Children.Add(Card(Titled("Historique", "La flèche annule une ligne écrite par erreur.", MoveTable(S.Moves().Where(m => m.Kind == MoveKind.Use && Mine(m)), true, "uses"))));
    }

    void SaveUse()
    {
        var low = S.Needs().Select(n => n.Material.Id).ToHashSet();
        if (!Try(() =>
        {
            if (!Text.TryDate(_useDate ?? Day(S.Today()), S.Today().Year, S.Today().Month, out var date) || date == null) throw new StockError("Écrivez la date comme 15/03/2026.");
            S.Consume(date.Value, _use.Where(d => !d.IsEmpty).Select(d => new UseLine(d.MaterialId ?? 0, d.ReadQty(), d.SupplierId)).ToList());
        })) return;
        (_use, _useDate) = ([new()], null);
        Set(() => { });
        var now = S.Needs().Where(n => !low.Contains(n.Material.Id)).Select(n => n.Material.Name).ToList();
        MainWindow.Current.Toast(now.Count == 0 ? "Consommation enregistrée, le stock est à jour." : $"Consommation enregistrée. Maintenant à commander : {string.Join(", ", now)}.");
    }

    // ------------------------------------------------------------ bons de commande
    void OrdersPage(StackPanel page)
    {
        var orders = S.Orders.Where(o => _supplier == null || o.SupplierId == _supplier);
        var add = Btn("Nouveau bon de commande", () => NewOrder(_supplier), "Primary", "\uE710");
        add.HorizontalAlignment = HorizontalAlignment.Left;
        add.Margin = new Thickness(0, 0, 0, 12);
        page.Children.Add(Card(Titled("Bons de commande", "« Recevoir » ouvre la facture d'achat déjà remplie avec ce qui manque encore.", new StackPanel { Children = { add, Long(orders, "orders", "Aucun bon de commande.", some => Rows(
            [("N°", Px(84), false), ("Date", Px(100), false), ("Fournisseur", Star(2), false), ("Matières", Star(3), false), ("État", Px(130), false), ("", Px(330), true)],
            some.Select(o =>
            {
                var wait = S.Pending(o);
                bool open = o.State == OrderState.Open && wait.Count > 0;
                var tag = o.State == OrderState.Cancelled ? Badge("Annulé", "DangerSoft", "Danger") : o.State == OrderState.Closed ? Badge("Clôturé", "Bg", "Muted") : !open ? Badge("Reçu", "AccentSoft", "AccentDark")
                    : wait.SequenceEqual(o.Lines) ? Badge("En attente", "WarnSoft", "Warn") : Badge("Reçu en partie", "WarnSoft", "Warn");
                var act = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
                if (open)
                {
                    act.Children.Add(Btn("Recevoir", () => NewPurchase(o)));
                    act.Children.Add(Btn("Fermer", () =>
                    {
                        var a = new Ask($"Fermer le bon N° {o.Name} ?", "Le programme n'attendra plus ces matières. Si elles manquent encore, elles seront de nouveau à commander.");
                        a.AddButton("Garder ouvert", 0);
                        a.AddButton("Annuler le bon", 1);
                        a.AddButton("Clôturer", 2, true);
                        if (a.Run() is var c && c > 0) Set(() => Try(() => S.SetOrderState(o, c == 1 ? OrderState.Cancelled : OrderState.Closed)));
                    }));
                }
                act.Children.Add(Btn("Voir / PDF", () => new PreviewWindow(o).ShowDialog()));
                return new Row([T(o.Name), T(Day(o.Date)), Cut(o.SupplierId is { } id ? S.SupplierName(id) : "Tous (bon global)"), Cut(string.Join(", ", o.Lines.Select(l => $"{S.Material(l.MaterialId).Name} × {Text.Number(l.Qty)}"))), tag, act]);
            }))) } })));
    }

    // ------------------------------------------------------------ fournisseurs
    void SuppliersPage(StackPanel page)
    {
        var add = Btn("Nouveau fournisseur", () => { if (StockDialogs.EditSupplier(null) != null) Set(() => { }); }, "Primary", "\uE710");
        add.HorizontalAlignment = HorizontalAlignment.Left;
        add.Margin = new Thickness(0, 0, 0, 12);
        page.Children.Add(Card(Titled("Fournisseurs", "Cliquez un fournisseur pour le modifier.", new StackPanel { Children = { add, Long(S.Suppliers, "suppliers", "Aucun fournisseur. Ajoutez les sociétés chez qui vous achetez.", some => Rows(
            [("Société", Star(2), false), ("Téléphone", Px(140), false), ("Adresse", Star(2), false), ("Factures", Px(80), true), ("Achats TTC", Px(120), true), ("Valeur en stock HT", Px(130), true)],
            some.Select(s =>
            {
                var mine = S.Purchases.Where(p => p.SupplierId == s.Id && !p.Cancelled).ToList();
                return new Row([Cut(s.Name, true), Cut(s.Phone), Cut(s.Address), Right(mine.Count.ToString()), Right(Text.Money(Cost.Sum(mine.Select(p => S.PurchaseCost(p.Id))).Ttc), true), Right(Text.Money(S.Value(null, s.Id)))],
                    () => { StockDialogs.EditSupplier(s); Set(() => { }); }, false, s.Name);
            }))) } })));
    }
}
