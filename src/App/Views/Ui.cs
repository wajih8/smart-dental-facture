using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using SmartDental.Core;

namespace SmartDental.App.Views;

/// <summary>Petites pièces d'écran partagées par le tableau de bord et le stock.</summary>
static class Ui
{
    public static Brush R(string k) => (Brush)Application.Current.FindResource(k);
    public static Style St(object k) => (Style)Application.Current.FindResource(k);
    public static readonly Brush Pale = Frozen("#A5D0D4");
    static Brush Frozen(string c) { var b = (Brush)new BrushConverter().ConvertFromInvariantString(c)!; b.Freeze(); return b; }
    public static string Dt(decimal v) => Text.Money(Math.Round(v)) + " DT";
    /// <summary>Montant exact, avec ses millimes.</summary>
    public static string Exact(decimal v) => Text.Money(v) + " DT";

    public static TextBlock T(string text, string? style = null) { var t = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center }; if (style != null) t.Style = St(style); return t; }
    public static TextBlock Small(string text) => new() { Text = text, Style = St("Small"), TextWrapping = TextWrapping.Wrap };
    public static TextBlock Right(string text, bool strong = false) => new() { Text = text, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal };
    public static TextBlock Head(string text, bool right = true) => new() { Text = text, Style = St("Small"), FontSize = 12, TextAlignment = right ? TextAlignment.Right : TextAlignment.Left, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Bottom };
    /// <summary>Texte coupé par « … » s'il est trop long ; entier dans la bulle.</summary>
    public static TextBlock Cut(string n, bool strong = false) => new() { Text = n, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal, ToolTip = n };

    public static T At<T>(T e, int col, int row = 0) where T : UIElement { Grid.SetColumn(e, col); Grid.SetRow(e, row); return e; }
    public static GridLength Px(double v) => new(v);
    public static GridLength Star(double v) => new(v, GridUnitType.Star);
    public static Grid Cols(params GridLength[] widths)
    {
        var g = new Grid();
        foreach (var w in widths) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        return g;
    }

    public static Border Card(UIElement child, Thickness? margin = null) => new() { Style = St("Panel"), Padding = new Thickness(20, 16, 20, 18), Margin = margin ?? new Thickness(0, 0, 0, 16), Child = child };
    public static StackPanel Titled(string title, string? hint, UIElement body)
    {
        var s = new StackPanel { Children = { T(title, "H2") } };
        if (hint != null) s.Children.Add(new TextBlock { Text = hint, Style = St("Small"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        s.Children.Add(new Border { Margin = new Thickness(0, 12, 0, 0), Child = body });
        return s;
    }
    public static Border Tile(string label, string value, string note, string ink = "Ink") => Card(new StackPanel { Children = {
        T(label, "Small"), new TextBlock { Text = value, FontSize = 25, FontWeight = FontWeights.SemiBold, Foreground = R(ink), Margin = new Thickness(0, 3, 0, 2) },
        new TextBlock { Text = note, Style = St("Small"), FontSize = 12, TextWrapping = TextWrapping.Wrap } } }, new Thickness(0, 0, 16, 16));

    /// <summary>Barre horizontale qui suit la largeur de sa colonne.</summary>
    public static UIElement Bar(decimal v, decimal max, Brush color)
    {
        double part = max <= 0 ? 0 : Math.Clamp((double)(v / max), 0, 1);
        var g = Cols(Star(part), Star(1 - part));
        g.Children.Add(new Border { Height = 12, MinWidth = v > 0 ? 3 : 0, Background = color, CornerRadius = new CornerRadius(0, 4, 4, 0) });
        g.VerticalAlignment = VerticalAlignment.Center;
        g.Margin = new Thickness(0, 0, 10, 0);
        return g;
    }

    public static UIElement Table(string[] heads, double first, double minWidth, IEnumerable<(UIElement[] Cells, bool Strong)> rows)
    {
        var t = Rows([(heads[0], Px(first), false), .. heads.Skip(1).Select(h => (h, Star(1), true))], rows.Select(r => new Row(r.Cells, null, r.Strong)));
        t.MinWidth = minWidth;
        return t;
    }

    /// <summary>Open : la ligne entière est un bouton.</summary>
    public sealed record Row(UIElement[] Cells, Action? Open = null, bool Strong = false, string Name = "");
    public static StackPanel Rows((string Head, GridLength Width, bool Right)[] cols, IEnumerable<Row> rows)
    {
        var list = new StackPanel();
        Grid Line(UIElement[] cells)
        {
            var g = Cols(cols.Select(c => c.Width).ToArray());
            for (int i = 0; i < cells.Length; i++)
            {
                if (i > 0 && !cols[i].Right && cells[i] is FrameworkElement { Margin.Left: 0 } e) e.Margin = new Thickness(14, e.Margin.Top, e.Margin.Right, e.Margin.Bottom);
                g.Children.Add(At(cells[i], i));
            }
            return g;
        }
        list.Children.Add(new Border { Padding = new Thickness(6), Child = Line(cols.Select(c => (UIElement)Head(c.Head, c.Right)).ToArray()) });
        foreach (var r in rows)
        {
            UIElement line = Line(r.Cells);
            if (r.Open is { } open)
            {
                var b = new Button { Style = St("Ghost"), Padding = new Thickness(5), HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = line };
                AutomationProperties.SetName(b, r.Name);
                b.Click += (_, _) => open();
                line = b;
            }
            list.Children.Add(new Border { BorderBrush = R("Line"), BorderThickness = new Thickness(0, 1, 0, 0), Background = r.Strong ? R("AccentSoft") : Brushes.Transparent, Padding = new Thickness(r.Open == null ? 6 : 0), Child = line });
        }
        return list;
    }

    public static Button Btn(string text, Action act, string? style = null, string? icon = null)
    {
        var b = new Button { Margin = new Thickness(0, 0, 10, 0), Style = St(style ?? (object)typeof(Button)), VerticalAlignment = VerticalAlignment.Center };
        var label = new TextBlock { Text = text, Style = St("BtnText") };
        b.Content = icon == null ? label : new StackPanel { Orientation = Orientation.Horizontal, Children = { new TextBlock { Style = St("Icon"), Text = icon, Margin = new Thickness(0, 0, text == "" ? 0 : 9, 0) }, label } };
        AutomationProperties.SetName(b, text);
        b.Click += (_, _) => act();
        return b;
    }
    public static Button IconBtn(string icon, string name, Action act)
    {
        var b = new Button { Style = St("Ghost"), Content = new TextBlock { Style = St("Icon"), Text = icon }, ToolTip = name, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(b, name);
        b.Click += (_, _) => act();
        return b;
    }

    /// <summary>Un choix dans une liste ; Value est ce que le programme garde.</summary>
    public sealed record Pick<V>(V Value, string Name) { public override string ToString() => Name; }
    public static ComboBox Combo<V>(string name, IEnumerable<Pick<V>> items, V selected, Action<V> changed, double width = double.NaN)
    {
        var list = items.ToList();
        var c = new ComboBox { Width = width, Height = 36, Padding = new Thickness(10, 7, 10, 7), VerticalContentAlignment = VerticalAlignment.Center, Foreground = R("Ink"), ItemsSource = list };
        AutomationProperties.SetName(c, name);
        c.SelectedItem = list.Find(p => EqualityComparer<V>.Default.Equals(p.Value, selected));
        c.SelectionChanged += (_, _) => { if (c.SelectedItem is Pick<V> p) changed(p.Value); };
        return c;
    }
    public static TextBox Field(string name, string text, Action<string> changed, double width = double.NaN, bool right = false)
    {
        var b = new TextBox { Text = text, Width = width, Height = 36, TextAlignment = right ? TextAlignment.Right : TextAlignment.Left };
        AutomationProperties.SetName(b, name);
        b.TextChanged += (_, _) => changed(b.Text);
        return b;
    }

    /// <summary>Fait une opération du stock ; si elle est refusée, montre la raison.</summary>
    public static bool Try(Action act)
    {
        try { act(); }
        catch (StockError e) { Ask.Tell("Pas possible", e.Message); return false; }
        MainWindow.Current.UpdateStockAlert();
        return true;
    }
}
