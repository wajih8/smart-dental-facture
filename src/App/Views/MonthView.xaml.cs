using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SmartDental.Core;

namespace SmartDental.App.Views;

public partial class MonthView : UserControl
{
    sealed record RecapVm(string Desc, string Calc, string Amount);
    sealed record HeldVm(HeldPage Page, string Num, string When);
    sealed record AvanceVm(int Index, string Label, string Amount);
    sealed record BookVm(Book Book, string Label, string Info, bool Enabled, Brush Back, Brush Edge, Brush Fore, Visibility Release);

    readonly long _id;
    readonly int _year, _month;
    readonly ObservableCollection<RowVm> _rows = [];
    Popup? _books;
    static Lab Lab => App.Lab;
    static void Toast(string t) => MainWindow.Current.Toast(t);
    public IReadOnlyList<TypeItem> TypeItems { get; }

    public MonthView(long id, int year, int month)
    {
        (_id, _year, _month) = (id, year, month);
        // les tarifs « 1 dent », « dent suppl. »… servent au calcul : dans la liste, une PPA est un seul travail
        var ppa = new[] { PpaKind.Resine, PpaKind.Flexite, PpaKind.Stilitte }.Select(k => new TypeItem(Ppa.Name(k), Lab.PpaPrice(id, k, 1, 0).Price is { } p ? $"dès {Text.Money(p)} DT" : ""));
        TypeItems = Lab.Types.Where(t => !Ppa.IsPart(t.Name)).Select(t => new TypeItem(t.Name, Lab.PriceFor(id, t) is { } p ? Text.Money(p) + " DT" : "")).Concat(ppa).ToList();
        InitializeComponent();
        var d = Lab.Doctor(id);
        Title.Text = "Dr " + d.Name;
        SubTitle.Text = string.Join(" · ", new[] { d.City, d.Phone }.Where(x => x != ""));
        if (SubTitle.Text == "") SubTitle.Visibility = Visibility.Collapsed;
        PeriodText.Text = Text.Period(year, month);
        Rows.ItemsSource = _rows;
        Reload();
        Loaded += (_, _) => Scroll.ScrollToEnd();
    }

    // ------------------------------------------------------------ affichage
    void Reload(Line? focus = null)
    {
        _rows.Clear();
        foreach (var l in Lab.MonthLines(_id, _year, _month)) _rows.Add(new RowVm(l, this));
        RefreshTotals();
        RefreshBook();
        if (focus != null) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => FocusRow(focus));
    }

    void FocusRow(Line l)
    {
        if (_rows.FirstOrDefault(r => r.Line == l) is not { } vm || Rows.ItemContainerGenerator.ContainerFromItem(vm) is not FrameworkElement c) return;
        c.BringIntoView();
        if (Find(c, "QtyBox") is TextBox box) { box.Focus(); box.SelectAll(); }
        if (vm == _rows[^1]) Scroll.ScrollToEnd();   // la nouvelle ligne est visible en entier
    }

    static FrameworkElement? Find(DependencyObject root, string name)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is FrameworkElement f && f.Name == name) return f;
            if (Find(c, name) is { } hit) return hit;
        }
        return null;
    }

    public void RefreshTotals()
    {
        var lines = Lab.MonthLines(_id, _year, _month);
        Recap.ItemsSource = Lab.GroupLines(lines).OrderByDescending(g => g.Amount).Select(g => new RecapVm(g.Desc, $"{Text.Number(g.Qty)} × {Text.Money(g.Price)}", Text.Money(g.Amount))).ToList();
        var b = Lab.Balance(_id, _year, _month);
        TotalText.Text = BottomTotal.Text = Text.Money(b.Total) + " DT";
        ResteBox.Text = b.Reste == 0 ? "" : Text.Number(b.Reste);
        AvanceList.ItemsSource = b.Avances.Select((a, i) => new AvanceVm(i, ("Avance " + a.Label).Trim(), "– " + Text.Money(a.Amount))).ToList();
        DueText.Text = Text.Money(b.Due) + " DT";
        DueRow.Visibility = b.IsPlain ? Visibility.Collapsed : Visibility.Visible;
        var (py, pm) = Shift(-1);
        var due = Lab.Balance(_id, py, pm).Due;
        TakeReste.Content = $"Reprendre {Text.Money(due)} DT de {Text.Months[pm - 1].ToLower(Text.Fr)}";
        TakeReste.Visibility = b.Reste == 0 && due > 0 ? Visibility.Visible : Visibility.Collapsed;
        int fiches = lines.Where(l => l.IsDone && !l.Cancelled).Select(l => (l.BookYear, l.Num, l.Sf)).Distinct().Count(), picked = lines.Count(l => l.Picked);
        CountText.Text = $"{fiches} fiche{(fiches > 1 ? "s" : "")}" + (picked > 0 ? $" · {picked} ligne{(picked > 1 ? "s" : "")} choisie{(picked > 1 ? "s" : "")} (+)" : "");
    }

    public void RefreshBook()
    {
        var b = Lab.CurrentBook(_id, _year);
        BookText.Text = b == null ? "Choisir un carnet" : $"Carnet {b.Label}";
        BookBtn.ToolTip = b == null ? null : $"{b.Used} pages utilisées sur {Lab.Pages}";
        EndedBar.Visibility = b?.Ended == true ? Visibility.Visible : Visibility.Collapsed;
        if (b?.Ended == true)
            EndedText.Text = $"Le carnet {b.Label} est terminé." + (b.Held.Count > 0 ? $" En attente : {string.Join(", ", b.Held)}." : "");
        EmptyText.Text = b == null ? "Choisissez d'abord un carnet en haut à droite, puis ajoutez une ligne." : "Aucune fiche ce mois-ci." + (b.Next is { } n ? $" Le bouton « Ajouter une ligne » prend la fiche {n}." : "");
        EmptyText.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        int now = _year * 12 + _month;
        var here = _rows.Where(r => r.Line.Num != null).Select(r => (r.Line.BookYear, r.Line.Num!.Value)).ToHashSet();
        HeldList.ItemsSource = Lab.Held(_id).Where(h => h.Year * 12 + h.Month < now && !here.Contains((h.BookYear, h.Num)))
            .Select(h => new HeldVm(h, "N° " + h.Num, "depuis " + Text.Period(h.Year, h.Month).ToLower(Text.Fr))).ToList();
        HeldBox.Visibility = HeldList.HasItems ? Visibility.Visible : Visibility.Collapsed;
    }

    (int Year, int Month) Shift(int by) { var d = new DateTime(_year, _month, 1).AddMonths(by); return (d.Year, d.Month); }
    void Go(int by)
    {
        var (y, m) = Shift(by);
        if (!Lab.Years.Contains(y)) { Toast($"L'année {y} n'est pas encore ajoutée."); return; }
        MainWindow.Current.ShowMonth(_id, y, m);
    }
    void Prev_Click(object s, RoutedEventArgs e) => Go(-1);
    void Next_Click(object s, RoutedEventArgs e) => Go(1);
    void Back_Click(object s, RoutedEventArgs e) => MainWindow.Current.ShowDoctor(_id, _year);

    // ------------------------------------------------------------ lignes
    DateTime? DefaultDate => DateTime.Today is var t && t.Year == _year && t.Month == _month ? t : null;
    static T Vm<T>(object s) => (T)((FrameworkElement)s).DataContext;

    void Add_Click(object s, RoutedEventArgs e) => AddLine();
    void AddLine()
    {
        MainWindow.Current.CommitFocus();
        var (res, line) = Lab.AddNext(_id, _year, _month, DefaultDate);
        switch (res)
        {
            case AddResult.Added: Reload(line); break;
            case AddResult.NeedHeld: AskHeld(Lab.CurrentBook(_id, _year)!, true); break;
            default:
                var b = Lab.CurrentBook(_id, _year);
                Toast(b == null ? "Choisissez un carnet pour ce docteur." : $"Le carnet {b.Label} est complet. Choisissez un nouveau carnet.");
                OpenBooks();
                break;
        }
    }

    void AddSf_Click(object s, RoutedEventArgs e) => Reload(Lab.AddWithoutFiche(_id, _year, _month, DefaultDate));
    void Same_Click(object s, RoutedEventArgs e) => Reload(Lab.AddSameFiche(Vm<RowVm>(s).Line));

    void Teeth_Click(object s, RoutedEventArgs e)
    {
        MainWindow.Current.CommitFocus();
        Vm<RowVm>(s).EditTeeth();
        ((Button)s).Focus();
    }
    void Shade_Click(object s, RoutedEventArgs e)
    {
        var (b, vm) = ((Button)s, Vm<RowVm>(s));
        ShadePopup.Open(b, vm.Shade, v => { vm.SetShade(v); b.Focus(); });
    }

    void Cancel_Click(object s, RoutedEventArgs e)
    {
        var l = Vm<RowVm>(s).Line;
        if (Lab.ReceivedElsewhere(l) is { } o) { Toast($"Cette fiche est facturée en {Text.Period(o.Year, o.Month).ToLower(Text.Fr)}."); return; }
        Lab.SetCancelled(l, !l.Cancelled);
        Reload();
    }

    void Delete_Click(object s, RoutedEventArgs e)
    {
        var l = Vm<RowVm>(s).Line;
        if (l.IsDone && !Ask.Confirm("Effacer cette ligne ?", $"{l.Num?.ToString() ?? l.Sf}  {l.Desc}\n\nPour une fiche déchirée, utilisez plutôt « Annulé » : le numéro reste écrit.", "Effacer")) return;
        Lab.Remove(l);
        Reload();
    }

    void Rows_KeyDown(object s, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.FocusedElement is not TextBox box) return;
        e.Handled = true;
        // laisse la liste des travaux prendre le choix avant de passer au champ suivant
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (box.Tag as string == "Last" && Vm<RowVm>(box) == _rows.LastOrDefault()) AddLine();
            else box.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
        });
    }

    internal void ChangeNumber(RowVm vm, string text) => Dispatcher.BeginInvoke(() =>
    {
        var l = vm.Line;
        if (text.StartsWith("SF", StringComparison.OrdinalIgnoreCase)) { l.Num = null; l.Sf = text.ToUpperInvariant(); Lab.Save(l); Reload(); return; }
        if (!int.TryParse(text, out var num)) { Toast("Écrivez un numéro de fiche, ou SF pour un travail sans fiche."); vm.Refresh(); return; }
        var (check, owner, clash) = Lab.CheckNumber(l, num);
        var label = $"{Lab.BookStart(num)} – {Lab.BookStart(num) + Lab.Pages - 1}";
        switch (check)
        {
            case NumberCheck.Invalid: Toast("Numéro impossible."); vm.Refresh(); return;
            case NumberCheck.OtherDoctor: Ask.Tell("Carnet d'un autre docteur", $"Le numéro {num} est dans le carnet {label}, donné à Dr {Lab.Doctor(owner!.Value).Name}."); vm.Refresh(); return;
            case NumberCheck.AlreadyUsed: Ask.Tell("Numéro déjà utilisé", $"La fiche {num} est déjà {(clash!.Cancelled ? "annulée" : "écrite")} en {Text.Period(clash.Year, clash.Month).ToLower(Text.Fr)}."); vm.Refresh(); return;
            case NumberCheck.FreeBook:
                if (!Ask.Confirm("Nouveau carnet ?", $"Le numéro {num} est dans le carnet {label}, encore libre. Le donner à Dr {Lab.Doctor(_id).Name} ?", "Donner le carnet")) { vm.Refresh(); return; }
                Lab.AssignBook(l.BookYear, Lab.BookStart(num), _id);
                Lab.SetCurrentBook(_id, l.BookYear, Lab.BookStart(num));
                break;
        }
        var skipped = Lab.Skipped(l, num);
        Lab.SetNumber(l, num);
        if (skipped.Count > 0)
        {
            var list = skipped.Count > 6 ? $"{skipped[0]} à {skipped[^1]}" : string.Join(", ", skipped);
            if (Ask.Confirm("Fiches sautées", $"Avant {num}, ces fiches ne sont pas écrites : {list}.\n\nLe docteur les a utilisées mais ne les a pas encore envoyées ?", "Oui, mettre en attente", "Non, ignorer")) Lab.HoldPages(l, skipped);
        }
        Reload(l);
    });

    // ------------------------------------------------------------ fiches en attente
    void Receive_Click(object s, RoutedEventArgs e) => Reload(Lab.Receive(Vm<HeldVm>(s).Page, _year, _month, DefaultDate));
    void HeldCancel_Click(object s, RoutedEventArgs e)
    {
        var h = Vm<HeldVm>(s).Page;
        if (!Ask.Confirm("Fiche déchirée ?", $"La fiche {h.Num} sera marquée « Annulé » en {Text.Period(h.Year, h.Month).ToLower(Text.Fr)}.", "Mettre « Annulé »")) return;
        Lab.CancelHeld(h);
        Reload();
    }

    /// <summary>Carnet terminé mais avec des fiches manquantes : on ne peut écrire que celles-là.</summary>
    void AskHeld(Book b, bool offerNew)
    {
        var pages = Lab.Held(_id, b.Year, b.Start);
        var a = new Ask($"Carnet {b.Label} terminé", "Ces fiches ne sont jamais arrivées. Laquelle avez-vous reçue ?");
        var wrap = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        HeldPage? pick = null;
        foreach (var p in pages)
        {
            var btn = new Button { Content = $"N° {p.Num}", Margin = new Thickness(0, 0, 8, 8) };
            btn.Click += (_, _) => { pick = p; a.Close(); };
            wrap.Children.Add(btn);
        }
        a.AddExtra(wrap);
        a.AddButton("Fermer", 0);
        if (offerNew) a.AddButton("Choisir un nouveau carnet", 1, true);
        int choice = a.Run();
        if (pick != null) Reload(Lab.Receive(pick, _year, _month, DefaultDate));
        else if (choice == 1) OpenBooks();
    }

    // ------------------------------------------------------------ carnets
    void BookBtn_Click(object s, RoutedEventArgs e) { MainWindow.Current.CommitFocus(); OpenBooks(); }

    void OpenBooks()
    {
        Brush R(string k) => (Brush)FindResource(k);
        var current = Lab.CurrentBook(_id, _year)?.Start;
        var tiles = Lab.Books(_year, _id).Select(b =>
        {
            var (info, on, back, fore) = b.State switch
            {
                BookState.Free => ("Libre", true, "Card", "Muted"),
                BookState.Mine => ($"{b.Used} / {Lab.Pages} pages", true, "AccentSoft", "AccentDark"),
                BookState.Late => ($"{b.Held.Count} fiche{(b.Held.Count > 1 ? "s" : "")} en attente", true, "WarnSoft", "Warn"),
                BookState.Complete => ("Complet", false, "AccentSoft", "Muted"),
                _ => (Lab.Doctor(b.Owner!.Value).Name, false, "Bg", "Muted"),
            };
            return new BookVm(b, b.Label, info, on, R(back), R(b.Start == current ? "Accent" : "Line"), R(fore), b.State == BookState.Mine && b.Used == 0 ? Visibility.Visible : Visibility.Collapsed);
        }).ToList();

        var items = new ItemsControl { ItemsSource = tiles, ItemTemplate = (DataTemplate)Resources["BookTile"], Focusable = false, ItemsPanel = new ItemsPanelTemplate(Uniform(4)) };
        var scroll = new ScrollViewer { Content = items, MaxHeight = 430, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var more = new Button { Content = "+  10 carnets", Padding = new Thickness(10, 6, 10, 6) };
        more.Click += (_, _) => { Lab.AddBooks(_year, 10); OpenBooks(); };
        var head = new DockPanel { Margin = new Thickness(0, 0, 8, 12) };
        DockPanel.SetDock(more, Dock.Right);
        head.Children.Add(more);
        head.Children.Add(new StackPanel { Children = {
            new TextBlock { Text = $"Carnets {_year}", Style = (Style)FindResource("H2") },
            new TextBlock { Text = "Les carnets complets ou d'un autre docteur ne sont pas cliquables.", Style = (Style)FindResource("Small") } } });
        if (_books != null) _books.IsOpen = false;
        _books = new Popup
        {
            PlacementTarget = BookBtn, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, HorizontalOffset = -200,
            Child = new Border { Style = (Style)FindResource("Panel"), Width = 660, Padding = new Thickness(18, 16, 10, 12), Margin = new Thickness(10, 6, 10, 14),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Opacity = 0.2 },
                Child = new StackPanel { Children = { head, scroll } } },
        };
        _books.IsOpen = true;
        if (tiles.FindIndex(t => t.Book.Start == current) is var i and > 11) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => scroll.ScrollToVerticalOffset(i / 4 * 68 - 68));
    }

    static FrameworkElementFactory Uniform(int columns)
    {
        var f = new FrameworkElementFactory(typeof(UniformGrid));
        f.SetValue(UniformGrid.ColumnsProperty, columns);
        return f;
    }

    void Book_Click(object s, RoutedEventArgs e)
    {
        var b = Vm<BookVm>(s).Book;
        _books!.IsOpen = false;
        if (b.State == BookState.Late) { AskHeld(b, false); return; }
        if (!Lab.AssignBook(_year, b.Start, _id)) return;
        Lab.SetCurrentBook(_id, _year, b.Start);
        RefreshBook();
        Toast(b.State == BookState.Free ? $"Carnet {b.Label} donné à Dr {Lab.Doctor(_id).Name}." : $"Carnet {b.Label} ouvert.");
    }

    void Release_Click(object s, RoutedEventArgs e)
    {
        Lab.ReleaseBook(_year, Vm<BookVm>(s).Book.Start);
        RefreshBook();
        OpenBooks();
    }

    // ------------------------------------------------------------ reste et avances
    void Reste_Key(object s, KeyEventArgs e) { if (e.Key == Key.Enter) MainWindow.Current.CommitFocus(); }
    void Reste_Lost(object s, KeyboardFocusChangedEventArgs e)
    {
        if (!Text.TryAmount(ResteBox.Text, out var v)) Toast("Ce montant n'est pas compris.");
        else if ((v ?? 0) != Lab.Balance(_id, _year, _month).Reste) Lab.SetReste(_id, _year, _month, v ?? 0);
        RefreshTotals();
    }
    void TakeReste_Click(object s, RoutedEventArgs e)
    {
        var (y, m) = Shift(-1);
        Lab.SetReste(_id, _year, _month, Lab.Balance(_id, y, m).Due);
        RefreshTotals();
    }
    void AvanceAdd_Click(object s, RoutedEventArgs e)
    {
        var a = new Ask("Ajouter une avance");
        var amount = a.AddField("Montant (DT)", "");
        var label = a.AddField("Date ou note", DateTime.Today.ToString("dd/MM/yy", Text.Fr));
        a.AddButton("Annuler", 0);
        a.AddButton("Ajouter", 1, true, () => (Text.TryAmount(amount.Text, out var v) && v > 0) || !amount.Focus());
        a.Loaded += (_, _) => amount.Focus();
        if (a.Run() != 1 || !Text.TryAmount(amount.Text, out var value)) return;
        Lab.SetAvances(_id, _year, _month, [.. Lab.Balance(_id, _year, _month).Avances, new Avance(label.Text.Trim(), value!.Value)]);
        RefreshTotals();
    }
    void AvanceDel_Click(object s, RoutedEventArgs e)
    {
        int i = Vm<AvanceVm>(s).Index;
        Lab.SetAvances(_id, _year, _month, Lab.Balance(_id, _year, _month).Avances.Where((_, k) => k != i).ToList());
        RefreshTotals();
    }

    // ------------------------------------------------------------ factures
    void PdfBtn_Click(object s, RoutedEventArgs e)
    {
        MainWindow.Current.CommitFocus();
        int picked = Lab.MonthLines(_id, _year, _month).Count(l => l.Picked);
        var pop = new Popup { PlacementTarget = PdfBtn, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, HorizontalOffset = -190 };
        Button Item(string title, string text, bool on, Action act)
        {
            var b = new Button { Style = (Style)FindResource("CardButton"), IsEnabled = on, Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(14, 11, 14, 11),
                Content = new StackPanel { Children = { new TextBlock { Text = title, FontWeight = FontWeights.SemiBold }, new TextBlock { Text = text, Style = (Style)FindResource("Small"), TextWrapping = TextWrapping.Wrap } } } };
            System.Windows.Automation.AutomationProperties.SetName(b, title);
            b.Click += (_, _) => { pop.IsOpen = false; act(); };
            return b;
        }
        pop.Child = new Border { Style = (Style)FindResource("Panel"), Width = 350, Padding = new Thickness(12, 12, 12, 4), Margin = new Thickness(10, 6, 10, 14),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Opacity = 0.2 },
            Child = new StackPanel { Children = {
                Item("Facture complète", "Toutes les fiches du mois : PDF, Excel ou imprimante", _rows.Count > 0, () => new PreviewWindow(_id, _year, _month, false).ShowDialog()),
                Item("Deuxième facture", picked == 0 ? "Choisissez d'abord des lignes avec +" : $"Seulement les {picked} ligne{(picked > 1 ? "s" : "")} choisie{(picked > 1 ? "s" : "")} avec +", picked > 0, () => new PreviewWindow(_id, _year, _month, true).ShowDialog()) } } };
        pop.IsOpen = true;
    }
}
