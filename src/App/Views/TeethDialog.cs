using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using SmartDental.Core;

namespace SmartDental.App.Views;

/// <summary>Choix des dents d'une ligne. Pour une PPA : matière, nombre de dents par arcade et prix calculé.</summary>
public static class TeethDialog
{
    static Brush R(string k) => (Brush)Application.Current.FindResource(k);
    static Style St(object k) => (Style)Application.Current.FindResource(k);

    /// <summary>Vrai si la ligne a été changée.</summary>
    public static bool Edit(Line line)
    {
        var lab = App.Lab;
        // une ligne importée « PPA 3 dents » s'ouvre déjà comme PPA
        var kind = line.Ppa;
        int up = line.PpaUp, low = line.PpaLow;
        if (kind == PpaKind.None && Ppa.TryParse(line.Desc, out var k0, out var u0, out var l0)) (kind, up, low) = (k0, u0, l0);

        Action refresh = () => { };
        var a = new Ask($"Dents · fiche {line.Num?.ToString() ?? line.Sf}", null, 800);
        var chart = new TeethChart { Margin = new Thickness(0, 0, 24, 0) };
        var side = new StackPanel { Width = 312 };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0), Children = { chart, side } };
        a.AddExtra(row);

        // ---- travail ou matière
        side.Children.Add(new TextBlock { Text = "Travail", Style = St("H2") });
        var kinds = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        side.Children.Add(kinds);
        var chips = new List<(PpaKind Kind, Button Button)>();
        void Chip(PpaKind k, string text)
        {
            var b = new Button { Content = text, Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(12, 7, 12, 7) };
            b.Click += (_, _) => { kind = k; refresh(); };
            chips.Add((k, b));
            kinds.Children.Add(b);
        }
        if (kind == PpaKind.None) Chip(PpaKind.None, line.Desc == "" ? "Pas une PPA" : line.Desc.Length > 26 ? line.Desc[..25] + "…" : line.Desc);
        Chip(PpaKind.Resine, "PPA résine");
        Chip(PpaKind.Flexite, "PPA Flexite");
        Chip(PpaKind.Stilitte, "Stilitte");

        // ---- couronnes, bridges… : les numéros
        var numbers = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        numbers.Children.Add(new TextBlock { Text = "Dents écrites sur la facture" });
        var box = new TextBox { Margin = new Thickness(0, 5, 0, 0) };
        AutomationProperties.SetName(box, "Dents écrites");
        numbers.Children.Add(box);
        var qty = new CheckBox { Margin = new Thickness(0, 12, 0, 0), Foreground = R("Ink"), IsChecked = Teeth.CountsPerTooth(line.Desc), Visibility = line.Desc == "" ? Visibility.Collapsed : Visibility.Visible };
        numbers.Children.Add(qty);
        side.Children.Add(numbers);

        // ---- PPA : le nombre
        var ppa = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        ppa.Children.Add(new TextBlock { Text = "Cliquez les dents, ou écrivez seulement le nombre.", Style = St("Small"), TextWrapping = TextWrapping.Wrap });
        TextBlock Counter(string label, Action<int> add)
        {
            var n = new TextBlock { FontSize = 18, FontWeight = FontWeights.SemiBold, Width = 44, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Button B(string t, int by, string name) { var b = new Button { Content = t, Width = 38, Height = 36, Padding = new Thickness(0), FontSize = 18 }; AutomationProperties.SetName(b, name); b.Click += (_, _) => add(by); return b; }
            ppa.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0), Children = {
                new TextBlock { Text = label, Width = 120, VerticalAlignment = VerticalAlignment.Center }, B("–", -1, label + " moins"), n, B("+", 1, label + " plus") } });
            return n;
        }
        var upText = Counter("Dents en haut", d => Count(ref up, d));
        var lowText = Counter("Dents en bas", d => Count(ref low, d));
        var calc = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };
        ppa.Children.Add(new Border { Background = R("AccentSoft"), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 16, 0, 0), Child = calc });
        side.Children.Add(ppa);

        var clear = new Button { Content = "Effacer le choix", Style = St("Ghost"), Foreground = R("Accent"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-8, 12, 0, 0) };
        clear.Click += (_, _) => { (up, low) = (0, 0); box.Text = ""; chart.Select([]); };
        side.Children.Add(clear);

        // compté à la main : les dents dessinées ne correspondent plus
        void Count(ref int n, int by)
        {
            int next = Math.Clamp(n + by, 0, 16);
            if (chart.Selected.Any()) { var (u, l) = (up, low); chart.Select([]); (up, low) = (u, l); }
            n = next;
            refresh();
        }

        bool typing = false;
        chart.Changed += () =>
        {
            var t = chart.Selected.ToList();
            (up, low) = (t.Count(Teeth.IsUpper), t.Count(x => !Teeth.IsUpper(x)));
            if (!typing) box.Text = Teeth.Format(t);
            refresh();
        };
        box.TextChanged += (_, _) =>
        {
            if (!box.IsKeyboardFocused) return;
            typing = true;
            if (Teeth.TryParse(box.Text, out var t)) chart.Select(t);
            typing = false;
        };

        refresh = () =>
        {
            bool isPpa = kind != PpaKind.None;
            foreach (var (k, b) in chips) { b.Background = R(k == kind ? "Accent" : "Card"); b.Foreground = k == kind ? Brushes.White : R("Ink"); b.BorderBrush = R(k == kind ? "Accent" : "Line"); }
            numbers.Visibility = isPpa ? Visibility.Collapsed : Visibility.Visible;
            ppa.Visibility = isPpa ? Visibility.Visible : Visibility.Collapsed;
            int count = chart.Selected.Count();
            qty.Content = count == 0 ? "Quantité = nombre de dents" : $"Quantité = {count} dent{(count > 1 ? "s" : "")}";
            (upText.Text, lowText.Text) = (up.ToString(), low.ToString());
            calc.Children.Clear();
            if (!isPpa) return;
            void Say(string t, bool strong = false) => calc.Children.Add(new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal, FontSize = strong ? 16 : 13, Margin = new Thickness(0, strong ? 4 : 0, 0, 2) });
            var p = lab.PpaPrice(line.DoctorId, kind, up, low);
            if (p.Missing != null) Say($"Le prix « {p.Missing} » manque dans Tarifs. Vous pourrez écrire le prix à la main.");
            else if (p.Price == null) Say("Choisissez les dents pour calculer le prix.");
            else
            {
                foreach (var d in p.Detail) Say(d);
                Say($"{Ppa.Name(kind)} {Ppa.CountText(up, low)} : {Text.Money(p.Price.Value)} DT", true);
            }
        };

        // ---- état de départ
        var (startUp, startLow) = (up, low);
        if (Teeth.TryParse(line.Teeth, out var now)) chart.Select(now);
        if (now.Count == 0 || kind != PpaKind.None && startUp + startLow > 0) (up, low) = (startUp, startLow);
        box.Text = line.Teeth;
        refresh();

        a.AddButton("Annuler", 0);
        a.AddButton("Valider", 1, true, () => kind == PpaKind.None || up + low > 0);
        if (a.Run() != 1) return false;
        if (kind != PpaKind.None) lab.SetPpa(line, kind, Teeth.Format(chart.Selected), up, low);
        else lab.SetTeeth(line, Teeth.TryParse(box.Text, out var typed) ? Teeth.Format(typed) : box.Text, qty.IsChecked == true);
        return true;
    }
}
