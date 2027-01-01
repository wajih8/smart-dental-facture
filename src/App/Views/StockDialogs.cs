using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SmartDental.Core;
using static SmartDental.App.Views.Ui;

namespace SmartDental.App.Views;

/// <summary>Une ligne en cours d'écriture : achat, consommation ou commande.</summary>
sealed class Draft
{
    public long? MaterialId;
    public long? SupplierId;
    public string Qty = "", Price = "";
    public decimal Vat;
    public long LotId;
    public bool On = true;
    public bool IsEmpty => MaterialId == null && Qty.Trim() == "" && Price.Trim() == "";

    public static decimal Number(string text, string what, long? materialId)
    {
        if (materialId is not { } id) throw new StockError("Choisissez une matière sur chaque ligne.");
        return Text.TryAmount(text, out var v) && v is { } n ? n : throw new StockError($"Écrivez {what} de « {App.Lab.Stock.Material(id).Name} ».");
    }
    public decimal ReadQty() => Number(Qty, "la quantité", MaterialId);
}

/// <summary>Les petites fenêtres du stock.</summary>
static class StockDialogs
{
    static Stock S => App.Lab.Stock;

    public static IEnumerable<Pick<long?>> SupplierPicks(string none) => S.Suppliers.Select(s => new Pick<long?>(s.Id, s.Name)).Prepend(new Pick<long?>(null, none));

    /// <summary>Liste des matières où l'on peut écrire les premières lettres.</summary>
    public static ComboBox MaterialBox(long? selected, Action<long?> changed, double width = double.NaN)
    {
        var all = S.Materials.ToList();
        if (selected is { } id && all.All(m => m.Id != id)) all.Add(S.Material(id));
        var items = all.Select(m => new Pick<long?>(m.Id, m.Name)).ToList();
        var c = new ComboBox { Width = width, Height = 36, IsEditable = true, StaysOpenOnEdit = true, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(8, 6, 8, 6), Foreground = R("Ink"), ItemsSource = items };
        System.Windows.Automation.AutomationProperties.SetName(c, "Matière");
        c.SelectedItem = items.Find(p => p.Value == selected);
        c.SelectionChanged += (_, _) => changed((c.SelectedItem as Pick<long?>)?.Value);
        return c;
    }

    static void Labeled(Ask a, string label, UIElement e)
    {
        a.AddExtra(new TextBlock { Text = label, Margin = new Thickness(0, 14, 0, 5) });
        a.AddExtra(e);
    }

    // ------------------------------------------------------------ fournisseur et matière
    public static Supplier? EditSupplier(Supplier? s)
    {
        var a = new Ask(s == null ? "Nouveau fournisseur" : "Modifier le fournisseur");
        var name = a.AddField("Nom de la société", s?.Name ?? "");
        var phone = a.AddField("Téléphone", s?.Phone ?? "");
        var address = a.AddField("Adresse", s?.Address ?? "");
        if (s is { Archived: false }) a.AddButton("Supprimer", 2).Foreground = R("Danger");
        a.AddButton("Annuler", 0);
        a.AddButton("Enregistrer", 1, true, () => Try(() => { if (s == null) s = S.AddSupplier(name.Text, phone.Text, address.Text); else S.EditSupplier(s, name.Text, phone.Text, address.Text); }));
        a.Loaded += (_, _) => name.Focus();
        var choice = a.Run();
        if (choice == 2 && Ask.Confirm("Supprimer ce fournisseur ?", $"{s!.Name} ne sera plus proposé. Ses achats et son stock restent dans l'historique.", "Supprimer")) S.RemoveSupplier(s);
        return choice == 1 ? s : null;
    }

    /// <summary>withStart : propose d'écrire ce qui est déjà en stock.</summary>
    public static Material? EditMaterial(Material? m, bool withStart = false)
    {
        var a = new Ask(m == null ? "Nouvelle matière" : "Modifier la matière");
        var name = a.AddField("Nom", m?.Name ?? "");
        var unit = a.AddField("Unité (pièce, kg, boîte…)", m?.Unit ?? Stock.DefaultUnit);
        var min = a.AddField("Seuil minimum : en dessous, la matière est à commander", Text.Number(m?.Min ?? Stock.DefaultMin));
        long? supplier = m?.SupplierId;
        if (supplier is { } sid && S.Supplier(sid).Archived) supplier = null;
        Labeled(a, "Fournisseur habituel", Combo("Fournisseur habituel", SupplierPicks("Automatique (celui du dernier achat)"), supplier, v => supplier = v));
        TextBox? qty = null, price = null;
        if (withStart)
        {
            qty = a.AddField("Quantité déjà en stock, sans facture (facultatif)", "");
            price = a.AddField("Prix d'achat HT à l'unité de ce stock (facultatif)", "");
        }
        if (m != null) a.AddButton("Supprimer", 2).Foreground = R("Danger");
        a.AddButton("Annuler", 0);
        a.AddButton("Enregistrer", 1, true, () => Try(() =>
        {
            if (!Text.TryAmount(min.Text, out var n) || n == null) throw new StockError("Écrivez le seuil minimum, par exemple 2.");
            decimal? q = null, p = null;
            if (qty != null && !Text.TryAmount(qty.Text, out q)) throw new StockError("La quantité en stock n'est pas un nombre.");
            if (price != null && !Text.TryAmount(price.Text, out p)) throw new StockError("Le prix d'achat n'est pas un nombre.");
            if (q < 0 || p < 0) throw new StockError("Un nombre négatif n'est pas possible.");
            if (m != null) { S.EditMaterial(m, name.Text, unit.Text, n.Value, supplier); return; }
            App.Lab.InTransaction(() =>
            {
                m = S.AddMaterial(name.Text, unit.Text, n.Value, supplier);
                if (q > 0) S.AddStart(m.Id, q.Value, supplier, p);
            });
        }));
        a.Loaded += (_, _) => name.Focus();
        var choice = a.Run();
        if (choice == 2 && Ask.Confirm("Supprimer cette matière ?", $"« {m!.Name} » ne sera plus proposée. Son historique reste.", "Supprimer")) Try(() => S.RemoveMaterial(m));
        return choice == 1 ? m : null;
    }

    public static void Count(Material m)
    {
        var now = S.Qty(m.Id);
        var a = new Ask("Corriger le stock", $"Le programme compte {Stock.Say(now, m.Unit)} de « {m.Name} ». Écrivez ce qu'il y a vraiment : la différence est gardée dans l'historique.");
        var qty = a.AddField("Quantité réelle, tous fournisseurs ensemble", Text.Number(now));
        long? supplier = null;
        Labeled(a, "Fournisseur de la différence", Combo("Fournisseur de la différence", SupplierPicks("Pas précisé"), supplier, v => supplier = v));
        var price = a.AddField("S'il y en a plus : prix d'achat HT à l'unité (facultatif)", "");
        a.AddButton("Annuler", 0);
        a.AddButton("Corriger", 1, true, () => Try(() =>
        {
            if (!Text.TryAmount(qty.Text, out var q) || q == null) throw new StockError("Écrivez la quantité réelle.");
            if (!Text.TryAmount(price.Text, out var p)) throw new StockError("Le prix d'achat n'est pas un nombre.");
            S.SetCounted(m.Id, q.Value, supplier, p);
        }));
        a.Loaded += (_, _) => { qty.Focus(); qty.SelectAll(); };
        a.Run();
    }

    // ------------------------------------------------------------ facture d'achat
    /// <summary>edit = null : nouvelle facture, remplie avec ce qui reste à recevoir de « from ». Vrai si le stock a changé.</summary>
    public static bool EditPurchase(Purchase? edit, Order? from = null, long? supplierId = null)
    {
        var rates = S.VatRates;
        var rows = edit != null ? S.PurchaseLots(edit.Id).Select(l => new Draft { MaterialId = l.MaterialId, Qty = Text.Number(l.Qty), Price = Text.Number(l.Price), Vat = l.Vat, LotId = l.Id }).ToList()
            : from != null ? S.Pending(from).Select(l => new Draft { MaterialId = l.MaterialId, Qty = Text.Number(l.Qty), Vat = rates[0] }).ToList()
            : [new Draft { Vat = rates[0] }];
        long? supplier = edit?.SupplierId ?? from?.SupplierId ?? supplierId;
        bool dirty = false, done = false;

        var a = new Ask(edit != null ? $"Facture d'achat {edit.Ref}" : from != null ? $"Recevoir le bon N° {from.Name}" : "Nouvelle facture d'achat", null, 1020);
        string reference = edit?.Ref ?? "", date = (edit?.Date ?? S.Today()).ToString("dd/MM/yyyy", Text.Fr);

        var top = Cols(Star(1), Px(16), Px(190), Px(16), Px(130));
        var supplierHost = new ContentControl { Focusable = false };
        void DrawSupplier()
        {
            var items = S.Suppliers.Select(s => new Pick<long?>(s.Id, s.Name)).ToList();
            if (supplier is { } cur && items.All(i => i.Value != cur)) items.Add(new(cur, S.SupplierName(cur)));
            var add = Btn("Nouveau", () => { if (EditSupplier(null) is { } s) { supplier = s.Id; DrawSupplier(); } });
            add.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(add, Dock.Right);
            supplierHost.Content = new DockPanel { Children = { add, Combo("Fournisseur", items, supplier, v => { supplier = v; dirty = true; }) } };
        }
        DrawSupplier();
        StackPanel Lab(string t, UIElement e) => new() { Children = { new TextBlock { Text = t, Margin = new Thickness(0, 14, 0, 5) }, e } };
        top.Children.Add(At(Lab("Fournisseur", supplierHost), 0));
        top.Children.Add(At(Lab("N° de la facture", Field("N° de la facture", reference, v => { reference = v; dirty = true; })), 2));
        top.Children.Add(At(Lab("Date d'achat", Field("Date d'achat", date, v => { date = v; dirty = true; })), 4));
        a.AddExtra(top);

        var list = new StackPanel();
        var total = new TextBlock { TextAlignment = TextAlignment.Right, Margin = new Thickness(0, 14, 0, 0), FontSize = 15 };
        Cost CostOf(Draft d) => Text.TryAmount(d.Qty, out var q) && Text.TryAmount(d.Price, out var p) ? Cost.Of(q ?? 0, p ?? 0, d.Vat) : default;
        void Totals()
        {
            var c = Cost.Sum(rows.Select(CostOf));
            total.Inlines.Clear();
            total.Inlines.Add($"Total HT {Exact(c.Ht)}     TVA {Exact(c.Vat)}     ");
            total.Inlines.Add(new System.Windows.Documents.Run($"Total TTC {Exact(c.Ttc)}") { FontWeight = FontWeights.SemiBold, Foreground = R("Accent") });
        }
        void DrawRows()
        {
            list.Children.Clear();
            GridLength[] w = [Star(1), Px(8), Px(86), Px(8), Px(100), Px(8), Px(86), Px(100), Px(90), Px(104), Px(40)];
            var head = Cols(w);
            foreach (var (t, i) in new[] { ("Matière", 0), ("Quantité", 2), ("Prix unité HT", 4), ("TVA %", 6), ("Total HT", 7), ("TVA", 8), ("Total TTC", 9) }) head.Children.Add(At(Head(t, i > 0), i));
            head.Margin = new Thickness(0, 0, 0, 6);
            list.Children.Add(head);
            foreach (var d in rows.ToList())
            {
                var g = Cols(w);
                TextBlock ht = Right(""), vat = Right(""), ttc = Right("", true);
                void Sum() { var c = CostOf(d); (ht.Text, vat.Text, ttc.Text) = (Text.Money(c.Ht), Text.Money(c.Vat), Text.Money(c.Ttc)); Totals(); }
                void Changed() { dirty = true; Sum(); }
                var price = Field("Prix unité HT", d.Price, v => { d.Price = v; Changed(); }, right: true);
                void Hint() => price.ToolTip = d.MaterialId is { } m && S.LastPrice(m) is { } last ? $"Dernier prix payé : {Exact(last)}" : null;
                Hint();
                g.Children.Add(At(MaterialBox(d.MaterialId, v => { d.MaterialId = v; dirty = true; Hint(); }), 0));
                g.Children.Add(At(Field("Quantité", d.Qty, v => { d.Qty = v; Changed(); }, right: true), 2));
                g.Children.Add(At(price, 4));
                g.Children.Add(At(Combo("TVA", rates.Append(d.Vat).Distinct().Select(r => new Pick<decimal>(r, Text.Number(r) + " %")), d.Vat, v => { d.Vat = v; Changed(); }), 6));
                g.Children.Add(At(ht, 7)); g.Children.Add(At(vat, 8)); g.Children.Add(At(ttc, 9));
                g.Children.Add(At(IconBtn("\uE711", "Enlever la ligne", () => { rows.Remove(d); dirty = true; DrawRows(); }), 10));
                g.Margin = new Thickness(0, 0, 0, 6);
                list.Children.Add(g);
                Sum();
            }
            Totals();
        }
        DrawRows();
        var scroll = new ScrollViewer { MaxHeight = 330, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 20, 0, 0), Content = list };
        a.AddExtra(scroll);
        void Add(long? material) { rows.RemoveAll(r => material != null && r.IsEmpty); rows.Add(new Draft { MaterialId = material, Vat = rates[0] }); DrawRows(); scroll.ScrollToEnd(); }
        a.AddExtra(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0), Children = {
            Btn("Ajouter une ligne", () => Add(null), icon: "\uE710"), Btn("Nouvelle matière…", () => { if (EditMaterial(null) is { } m) { Add(m.Id); dirty = true; } }) } });
        a.AddExtra(total);

        if (edit != null) a.AddButton("Annuler cette facture", 2).Foreground = R("Danger");
        a.AddButton("Fermer", 0);
        a.AddButton(edit == null ? "Valider l'achat" : "Enregistrer", 1, true, () => done = Try(() =>
        {
            if (!Text.TryDate(date, S.Today().Year, S.Today().Month, out var day) || day == null) throw new StockError("Écrivez la date comme 15/03/2026.");
            var lines = rows.Where(r => !r.IsEmpty).Select(r => new PurchaseLine(r.MaterialId ?? 0, r.ReadQty(), Draft.Number(r.Price, "le prix", r.MaterialId), r.Vat, r.LotId)).ToList();
            S.SavePurchase(edit, supplier ?? 0, reference, day.Value, lines, from?.Id);
        })).IsDefault = false;                                       // Entrée dans une case ne valide pas la facture
        a.Closing += (_, e) => { if (!done && dirty && a.Choice != 2 && !Ask.Confirm("Quitter sans enregistrer ?", "Ce que vous avez écrit dans cette facture sera perdu.", "Quitter")) e.Cancel = true; };
        if (a.Run() == 2 && Ask.Confirm("Annuler cette facture ?", $"Ses quantités sortent du stock. La facture {edit!.Ref} reste visible, barrée.", "Annuler la facture")) done = Try(() => S.CancelPurchase(edit));
        return done;
    }

    // ------------------------------------------------------------ bon de commande
    /// <summary>to = null : bon global. Rien ici ne parle de prix.</summary>
    public static Order? NewOrder(long? to)
    {
        var needs = S.Needs();
        var rows = needs.Select(n => new Draft { MaterialId = n.Material.Id, Qty = Text.Number(n.ToOrder > 0 ? n.ToOrder : n.Missing) }).ToList();
        void Check() { foreach (var (r, n) in rows.Zip(needs)) r.On = n.ToOrder > 0 && (to == null || n.SupplierId == to); }
        Check();
        var a = new Ask("Nouveau bon de commande", "Cochez les matières et changez les quantités si besoin. Les prix ne sont jamais sur le bon.", 860);
        var list = new StackPanel();
        string note = "";
        Order? made = null;
        void DrawRows()
        {
            list.Children.Clear();
            GridLength[] w = [Px(30), Star(3), Px(70), Px(64), Px(116), Px(14), Px(96), Px(14), Star(2)];
            var head = Cols(w);
            foreach (var (t, i) in new[] { ("Matière", 1), ("En stock", 2), ("Seuil", 3), ("Déjà commandé", 4), ("À commander", 6), ("Fournisseur habituel", 8) }) head.Children.Add(At(Head(t, i is > 1 and < 8), i));
            head.Margin = new Thickness(0, 0, 0, 6);
            list.Children.Add(head);
            if (rows.Count == 0) list.Children.Add(Small("Aucune matière sous son seuil. Vous pouvez en ajouter une ci-dessous."));
            foreach (var d in rows)
            {
                var m = S.Material(d.MaterialId!.Value);
                var g = Cols(w);
                var on = new CheckBox { IsChecked = d.On, VerticalAlignment = VerticalAlignment.Center };
                System.Windows.Automation.AutomationProperties.SetName(on, m.Name);
                on.Click += (_, _) => d.On = on.IsChecked == true;
                decimal ordered = S.OnOrder(m.Id);
                g.Children.Add(At(on, 0));
                g.Children.Add(At(Cut(m.Name), 1));
                g.Children.Add(At(Right(Text.Number(S.Qty(m.Id))), 2));
                g.Children.Add(At(Right(Text.Number(m.Min)), 3));
                g.Children.Add(At(Right(ordered == 0 ? "–" : Text.Number(ordered)), 4));
                g.Children.Add(At(Field("À commander", d.Qty, v => { d.Qty = v; d.On = true; on.IsChecked = true; }, right: true), 6));
                g.Children.Add(At(Cut(S.UsualSupplier(m) is { } s ? S.SupplierName(s) : "–"), 8));
                g.Margin = new Thickness(0, 0, 0, 6);
                list.Children.Add(g);
            }
        }
        DrawRows();
        Labeled(a, "Pour", Combo("Pour", SupplierPicks("Tous les fournisseurs (bon global)"), to, v => { to = v; Check(); DrawRows(); }));
        a.AddExtra(new ScrollViewer { MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 18, 0, 0), Content = list });
        var adder = new ContentControl { Focusable = false };
        void DrawAdder() => adder.Content = Combo("Ajouter une autre matière", S.Materials.Where(m => rows.All(r => r.MaterialId != m.Id)).Select(m => new Pick<long?>(m.Id, m.Name)).Prepend(new Pick<long?>(null, "Ajouter une autre matière…")), (long?)null, v =>
        {
            if (v == null) return;
            rows.Add(new Draft { MaterialId = v });
            DrawRows();
            a.Dispatcher.BeginInvoke(DrawAdder);
        }, 300);
        DrawAdder();
        adder.HorizontalAlignment = HorizontalAlignment.Left;
        adder.Margin = new Thickness(0, 8, 0, 0);
        a.AddExtra(adder);
        Labeled(a, "Remarque sur le bon (facultatif)", Field("Remarque", "", v => note = v));
        a.AddButton("Annuler", 0);
        a.AddButton("Créer le bon", 1, true, () => Try(() => made = S.AddOrder(to, S.Today(), rows.Where(r => r.On).Select(r => new OrderLine(r.MaterialId!.Value, r.ReadQty())).ToList(), note))).IsDefault = false;
        a.Run();
        return made;
    }
}
