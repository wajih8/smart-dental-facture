using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using SmartDental.Core;

namespace SmartDental.App.Views;

/// <summary>Tableau de bord : revenus par mois, par docteur et par travail, et comparaison des prix. Cliquer un mois ou un docteur filtre tout.</summary>
public sealed class DashboardView : UserControl
{
    sealed record Who(long? Id, string Name) { public override string ToString() => Name; }

    // les choix restent quand on change d'onglet
    static int? _year;
    static int? _month;
    static long? _doctor;
    static string _work = "Zircone";
    readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

    public DashboardView()
    {
        if (_year is { } y && !App.Lab.Years.Contains(y)) _year = null;
        if (_doctor is { } d && App.Lab.Doctors.All(x => x.Id != d)) _doctor = null;
        Content = _scroll;
        Draw();
    }

    static Brush R(string k) => (Brush)Application.Current.FindResource(k);
    static Style St(object k) => (Style)Application.Current.FindResource(k);
    static readonly Brush Pale = Frozen("#A5D0D4");
    static Brush Frozen(string c) { var b = (Brush)new BrushConverter().ConvertFromInvariantString(c)!; b.Freeze(); return b; }
    static string Dt(decimal v) => Text.Money(Math.Round(v)) + " DT";
    static TextBlock T(string text, string? style = null) { var t = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center }; if (style != null) t.Style = St(style); return t; }
    static T At<T>(T e, int col, int row = 0) where T : UIElement { Grid.SetColumn(e, col); Grid.SetRow(e, row); return e; }
    static Border Panel(UIElement child, Thickness? margin = null) => new() { Style = St("Panel"), Padding = new Thickness(20, 16, 20, 18), Margin = margin ?? new Thickness(0, 0, 0, 16), Child = child };
    static StackPanel Titled(string title, string? hint, UIElement body)
    {
        var s = new StackPanel { Children = { T(title, "H2") } };
        if (hint != null) s.Children.Add(new TextBlock { Text = hint, Style = St("Small"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        s.Children.Add(new Border { Margin = new Thickness(0, 12, 0, 0), Child = body });
        return s;
    }

    // la page est redessinée sans remonter en haut
    void Set(Action change) { double y = _scroll.VerticalOffset; change(); Draw(); _scroll.UpdateLayout(); _scroll.ScrollToVerticalOffset(y); }

    void Draw()
    {
        int year = _year ??= App.Lab.LastBusyYear;
        var s = App.Lab.Stats(year, _month, _doctor);
        var page = new StackPanel { Margin = new Thickness(32, 24, 32, 16) };
        page.Children.Add(Filters(s));
        page.Children.Add(Tiles(s));
        page.Children.Add(Panel(Titled($"Revenu par mois, {year}", "Montant facturé. Cliquez un mois pour voir son détail.", MonthBars(s, s.Months, "DT", m => _month = m))));
        page.Children.Add(Panel(Titled($"Nombre de pièces par travail, {year}", "Combien de Zircone, CCM, CIV… chaque mois, d'après les quantités des fiches. Choisissez un travail. Une PPA compte pour 1.", Counts(s))));
        var two = new Grid();
        two.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        two.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        two.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        two.Children.Add(At(Panel(Titled("Par docteur", "Cliquez un docteur pour filtrer.", DoctorBars(s))), 0));
        two.Children.Add(At(Panel(Titled("Par travail", "Prix facturés à l'unité : moyenne, et du plus bas au plus haut.", WorkTable(s))), 2));
        page.Children.Add(two);
        page.Children.Add(Panel(Titled($"Mois par docteur, {year}", "Cliquez un montant pour ouvrir le mois.", Matrix(s))));
        page.Children.Add(Panel(Titled("Tarifs par docteur", "Prix actuels en DT, à changer dans l'onglet Tarifs. En gris : tarif général.", Prices())));
        if (s.Gaps.Count > 0) page.Children.Add(Panel(Titled("Prix facturé différent du tarif", "Lignes dont le prix n'est pas celui des tarifs actuels.", Gaps(s))));
        _scroll.Content = page;
    }

    string Scope(Stats s) => s.Month is { } m ? Text.Period(s.Year, m) : $"Année {s.Year}";

    // ------------------------------------------------------------ filtres
    UIElement Filters(Stats s)
    {
        var years = App.Lab.Years;
        Button Arrow(string icon, string name, int by)
        {
            var b = new Button { Style = St("Ghost"), Content = new TextBlock { Style = St("Icon"), Text = icon }, IsEnabled = years.Contains(s.Year + by), ToolTip = name };
            AutomationProperties.SetName(b, name);
            b.Click += (_, _) => Set(() => { _year = s.Year + by; _month = null; });
            return b;
        }
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (s.Month != null)
        {
            var all = new Button { Content = "Toute l'année", Margin = new Thickness(0, 0, 12, 0), Padding = new Thickness(12, 7, 12, 7) };
            all.Click += (_, _) => Set(() => _month = null);
            right.Children.Add(all);
        }
        var who = new ComboBox { Width = 230, Height = 36, Padding = new Thickness(10, 7, 10, 7), VerticalContentAlignment = VerticalAlignment.Center, Foreground = R("Ink"), Margin = new Thickness(0, 0, 12, 0),
            ItemsSource = App.Lab.Doctors.OrderBy(d => Text.Norm(d.Name)).Select(d => new Who(d.Id, "Dr " + d.Name)).Prepend(new Who(null, "Tous les docteurs")).ToList() };
        AutomationProperties.SetName(who, "Docteur");
        who.SelectedItem = ((List<Who>)who.ItemsSource).Find(w => w.Id == _doctor);
        who.SelectionChanged += (_, _) => { if (who.SelectedItem is Who w && w.Id != _doctor) Set(() => _doctor = w.Id); };
        right.Children.Add(who);
        right.Children.Add(Arrow("\uE76B", "Année précédente", -1));
        right.Children.Add(new TextBlock { Text = s.Year.ToString(), FontSize = 18, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0) });
        right.Children.Add(Arrow("\uE76C", "Année suivante", 1));
        DockPanel.SetDock(right, Dock.Right);
        return new DockPanel { Margin = new Thickness(0, 0, 0, 18), Children = { right, new StackPanel { Children = { T("Tableau de bord", "H1"), T(Scope(s) + (s.DoctorId is { } id ? " · Dr " + App.Lab.Doctor(id).Name : ""), "Small") } } } };
    }

    // ------------------------------------------------------------ chiffres
    UIElement Tiles(Stats s)
    {
        var g = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, -16, 0) };
        void Tile(string label, string value, string note, bool strong = false) => g.Children.Add(Panel(new StackPanel { Children = {
            T(label, "Small"), new TextBlock { Text = value, FontSize = 25, FontWeight = FontWeights.SemiBold, Foreground = R(strong ? "Accent" : "Ink"), Margin = new Thickness(0, 3, 0, 2) },
            new TextBlock { Text = note, Style = St("Small"), FontSize = 12, TextWrapping = TextWrapping.Wrap } } }, new Thickness(0, 0, 16, 16)));
        var beforeName = s.Month is { } m ? Text.Period(m == 1 ? s.Year - 1 : s.Year, m == 1 ? 12 : m - 1) : (s.Year - 1).ToString();
        Tile("Total facturé", Dt(s.Total), s.Before == 0 ? " " : $"{beforeName} : {Dt(s.Before)}", true);
        Tile("Moyenne par mois", Dt(s.Average), $"mois avec des factures, {s.Year}");
        int best = s.Months.ToList().IndexOf(s.Months.Max());
        Tile("Meilleur mois", s.Months[best] == 0 ? "–" : Text.Months[best], s.Months[best] == 0 ? " " : Dt(s.Months[best]));
        Tile("Fiches facturées", s.Fiches.ToString(), s.Held > 0 ? $"+ {s.Held} en attente" : "aucune en attente");
        Tile("Avances reçues", Dt(s.Paid), "écrites dans les mois");
        return g;
    }

    // ------------------------------------------------------------ mois
    UIElement MonthBars(Stats s, IReadOnlyList<decimal> values, string unit, Action<int?> pick)
    {
        const double H = 170;
        var g = new UniformGrid { Rows = 1 };
        decimal max = Math.Max(1, values.Max());
        string Say(decimal v) => unit == "DT" ? Dt(v) : $"{Text.Number(v)} {unit}";
        for (int i = 0; i < 12; i++)
        {
            int m = i + 1;
            var v = values[i];
            bool on = s.Month == m, dim = s.Month != null && !on;
            var bar = new Border { Height = v <= 0 ? 0 : Math.Max(3, (double)(v / max) * H), Width = 34, CornerRadius = new CornerRadius(4, 4, 0, 0), Background = dim ? Pale : R("Accent") };
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Children = {
                new TextBlock { Text = v == 0 ? "" : Text.Money(Math.Round(v)), FontSize = 12, FontWeight = on ? FontWeights.Bold : FontWeights.Normal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) }, bar } };
            var body = new StackPanel { Children = {
                new Border { Height = H + 22, BorderBrush = R("Line"), BorderThickness = new Thickness(0, 0, 0, 1), Child = stack },
                new TextBlock { Text = Text.Months[i], Style = St("Small"), FontWeight = on ? FontWeights.Bold : FontWeights.Normal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) } } };
            var b = new Button { Style = St("Ghost"), Padding = new Thickness(0, 4, 0, 4), HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = body, Background = on ? R("AccentSoft") : Brushes.Transparent, ToolTip = $"{Text.Period(s.Year, m)} : {Say(v)}" };
            AutomationProperties.SetName(b, $"{Text.Months[i]} {Say(v)}");
            b.Click += (_, _) => Set(() => pick(on ? null : m));
            g.Children.Add(b);
        }
        return g;
    }

    // ------------------------------------------------------------ nombre de pièces
    UIElement Counts(Stats s)
    {
        if (s.Counts.Count == 0) return Nothing();
        var chosen = s.Counts.FirstOrDefault(c => c.Name == _work) ?? s.Counts[0];
        var box = new StackPanel();

        var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        foreach (var c in s.Counts)
        {
            bool on = c == chosen;
            var b = new Button { Content = c.Name, Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(12, 6, 12, 6), Background = R(on ? "Accent" : "Card"), Foreground = on ? Brushes.White : R("Ink"), BorderBrush = R(on ? "Accent" : "Line") };
            b.Click += (_, _) => Set(() => _work = c.Name);
            chips.Children.Add(b);
        }
        box.Children.Add(chips);

        // le mois choisi, sinon le dernier mois travaillé de l'année
        int month = s.Month ?? Enumerable.Range(1, 12).LastOrDefault(m => s.Counts.Any(c => c.Months[m - 1] != 0), 1);
        box.Children.Add(new TextBlock { Margin = new Thickness(0, 4, 0, 8), Inlines = {
            new System.Windows.Documents.Run($"{Text.Number(chosen.Months[month - 1])} {chosen.Name}") { FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = R("Accent") },
            new System.Windows.Documents.Run($"  en {Text.Period(s.Year, month).ToLower(Text.Fr)},  {Text.Number(chosen.Total)} sur l'année") { Foreground = R("Muted") } } });
        box.Children.Add(MonthBars(s, chosen.Months, "pièces", m => _month = m));

        var rows = s.Counts.Select(c => ((UIElement[])[Label(c.Name, c == chosen), .. c.Months.Select((v, i) =>
        {
            var t = Right(v == 0 ? "–" : Text.Number(v), s.Month == i + 1);
            if (v == 0) t.Foreground = R("Muted");
            return (UIElement)t;
        }), Right(Text.Number(c.Total), true)], c == chosen));
        box.Children.Add(new Border { Margin = new Thickness(0, 18, 0, 0), Child = Table(["Travail", .. MonthHeads, "Total"], 170, 0, rows) });
        return box;
    }

    static readonly string[] MonthHeads = ["Janv", "Févr", "Mars", "Avr", "Mai", "Juin", "Juil", "Août", "Sept", "Oct", "Nov", "Déc"];

    static Grid Cols(params GridLength[] widths)
    {
        var g = new Grid();
        foreach (var w in widths) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        return g;
    }
    static GridLength Px(double v) => new(v);
    static GridLength Star(double v) => new(v, GridUnitType.Star);

    /// <summary>Barre horizontale qui suit la largeur de sa colonne.</summary>
    static UIElement Bar(decimal v, decimal max, Brush color)
    {
        double part = max <= 0 ? 0 : Math.Clamp((double)(v / max), 0, 1);
        var g = Cols(Star(part), Star(1 - part));
        g.Children.Add(new Border { Height = 12, MinWidth = v > 0 ? 3 : 0, Background = color, CornerRadius = new CornerRadius(0, 4, 4, 0) });
        g.VerticalAlignment = VerticalAlignment.Center;
        g.Margin = new Thickness(0, 0, 10, 0);
        return g;
    }
    static TextBlock Right(string text, bool strong = false) => new() { Text = text, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal };
    static TextBlock Head(string text, bool right = true) => new() { Text = text, Style = St("Small"), FontSize = 12, TextAlignment = right ? TextAlignment.Right : TextAlignment.Left, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Bottom };
    static UIElement Nothing() => new TextBlock { Text = "Aucun montant pour ce choix.", Style = St("Small") };

    // ------------------------------------------------------------ docteurs
    UIElement DoctorBars(Stats s)
    {
        if (s.Doctors.All(d => d.Total == 0)) return Nothing();
        var list = new StackPanel();
        decimal max = s.Doctors.Max(d => d.Total), all = s.Doctors.Sum(d => d.Total);
        foreach (var d in s.Doctors.Where(d => d.Total != 0))
        {
            bool on = s.DoctorId == d.Doctor.Id, dim = s.DoctorId != null && !on;
            var top = new DockPanel();
            var value = new TextBlock { Text = $"{Dt(d.Total)}  ·  {d.Total / all * 100:0} %", FontWeight = FontWeights.SemiBold };
            DockPanel.SetDock(value, Dock.Right);
            top.Children.Add(value);
            top.Children.Add(new TextBlock { Text = d.Doctor.Name, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 4) });
            var b = new Button { Style = St("Ghost"), Padding = new Thickness(8, 6, 8, 8), Margin = new Thickness(-8, 0, -8, 2), HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = on ? R("AccentSoft") : Brushes.Transparent,
                Content = new StackPanel { Children = { top, Bar(d.Total, max, dim ? Pale : R("Accent")) } } };
            AutomationProperties.SetName(b, $"{d.Doctor.Name} {Dt(d.Total)}");
            b.Click += (_, _) => Set(() => _doctor = on ? null : d.Doctor.Id);
            list.Children.Add(b);
        }
        return list;
    }

    // ------------------------------------------------------------ travaux
    UIElement WorkTable(Stats s)
    {
        if (s.Works.Count == 0) return Nothing();
        var list = new StackPanel();
        decimal max = s.Works.Max(w => w.Total);
        void Row(UIElement[] cells, bool line = true)
        {
            var g = Cols(Px(132), Star(1), Px(84), Px(52), Px(64), Px(96));
            for (int i = 0; i < cells.Length; i++) g.Children.Add(At(cells[i], i));
            list.Children.Add(new Border { BorderBrush = R("Line"), BorderThickness = new Thickness(0, line ? 1 : 0, 0, 0), Padding = new Thickness(0, 7, 0, 7), Child = g });
        }
        Row([Head("Travail", false), new TextBlock(), Head("Total (DT)"), Head("Qté"), Head("Moyenne"), Head("Bas – haut")], false);
        foreach (var w in s.Works)
            Row([T(w.Name), Bar(w.Total, max, R("Accent")), Right(Text.Money(w.Total), true), Right(Text.Number(w.Qty)), Right(Text.Number(w.Average)),
                Right(w.Low == w.High ? Text.Number(w.Low) : $"{Text.Number(w.Low)} – {Text.Number(w.High)}")]);
        return list;
    }

    // ------------------------------------------------------------ tableaux
    static UIElement Table(string[] heads, double first, double minWidth, IEnumerable<(UIElement[] Cells, bool Strong)> rows)
    {
        var list = new StackPanel { MinWidth = minWidth };
        void Row(UIElement[] cells, bool line, bool strong)
        {
            var g = Cols([Px(first), .. Enumerable.Repeat(Star(1), heads.Length - 1)]);
            for (int i = 0; i < cells.Length; i++) g.Children.Add(At(cells[i], i));
            list.Children.Add(new Border { BorderBrush = R("Line"), BorderThickness = new Thickness(0, line ? 1 : 0, 0, 0), Background = strong ? R("AccentSoft") : Brushes.Transparent, Padding = new Thickness(6, 6, 6, 6), Child = g });
        }
        Row(heads.Select((h, i) => (UIElement)Head(h, i > 0)).ToArray(), false, false);
        foreach (var (cells, strong) in rows) Row(cells, true, strong);
        return list;
    }
    static TextBlock Label(string n, bool strong = false) => new() { Text = n, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal, ToolTip = n };

    UIElement Matrix(Stats s)
    {
        if (s.Doctors.Count == 0) return Nothing();
        UIElement Cell(Doctor d, int month, decimal v)
        {
            if (v == 0) { var t = Right("–"); t.Foreground = R("Muted"); return t; }
            var b = new Button { Style = St("Ghost"), Padding = new Thickness(4, 2, 0, 2), Margin = new Thickness(0, -2, 0, -2), FontSize = 13, HorizontalAlignment = HorizontalAlignment.Right, Content = Text.Money(Math.Round(v)), ToolTip = $"Ouvrir {Text.Period(s.Year, month)}" };
            AutomationProperties.SetName(b, $"{d.Name} {Text.Months[month - 1]} {Dt(v)}");
            b.Click += (_, _) => MainWindow.Current.ShowMonth(d.Id, s.Year, month);
            return b;
        }
        var rows = s.Doctors.OrderByDescending(d => d.Months.Sum()).Select(d => ((UIElement[])[Label(d.Doctor.Name), .. d.Months.Select((v, i) => Cell(d.Doctor, i + 1, v)), Right(Text.Money(Math.Round(d.Months.Sum())), true)], false)).ToList();
        var sums = Enumerable.Range(0, 12).Select(i => s.Doctors.Sum(d => d.Months[i])).ToList();
        rows.Add(([Label("Total", true), .. sums.Select(v => Right(v == 0 ? "–" : Text.Money(Math.Round(v)), true)), Right(Text.Money(Math.Round(sums.Sum())), true)], true));
        return Table(["Docteur", .. MonthHeads, "Total"], 170, 0, rows);
    }

    UIElement Prices()
    {
        // les tarifs que le plus de docteurs ont, dans l'ordre de l'onglet Tarifs
        var lab = App.Lab;
        var skip = Ppa.FlexTiers.Skip(1).SelectMany(t => t.Names).ToHashSet();   // une seule tranche Flexite, pour garder la place
        var types = lab.Types.Where(t => !skip.Contains(t.Name)).Select((t, i) => (t, i, n: lab.Doctors.Count(d => lab.PriceFor(d.Id, t) != null))).Where(x => x.n > 0).OrderByDescending(x => x.n).ThenBy(x => x.i).Take(14).OrderBy(x => x.i).Select(x => x.t).ToList();
        if (types.Count == 0 || lab.Doctors.Count == 0) return new TextBlock { Text = "Aucun prix pour le moment.", Style = St("Small") };
        var rows = lab.Doctors.Where(d => _doctor == null || d.Id == _doctor).OrderBy(d => Text.Norm(d.Name)).Select(d => ((UIElement[])[Label(d.Name), .. types.Select(t =>
        {
            var c = Right(lab.PriceFor(d.Id, t) is { } p ? Text.Number(p) : "–");
            if (!d.Prices.ContainsKey(t.Id)) c.Foreground = R("Muted");
            return (UIElement)c;
        })], false));
        return Table(["Docteur", .. types.Select(t => t.Name)], 170, 0, rows);
    }

    UIElement Gaps(Stats s)
    {
        const int Max = 20;
        var box = new StackPanel { Children = { Table(["Docteur", "Travail", "Tarif (DT)", "Facturé (DT)", "Écart", "Lignes"], 230, 0, s.Gaps.Take(Max).Select(g =>
            ((UIElement[])[Label(g.Doctor.Name), Right(g.Work), Right(Text.Number(g.Tariff)), Right(Text.Number(g.Charged), true), Right((g.Charged > g.Tariff ? "+" : "–") + Text.Number(Math.Abs(g.Charged - g.Tariff))), Right(g.Lines.ToString())], false))) } };
        if (s.Gaps.Count > Max) box.Children.Add(new TextBlock { Text = $"et {s.Gaps.Count - Max} autres.", Style = St("Small"), Margin = new Thickness(6, 8, 0, 0) });
        return box;
    }
}
