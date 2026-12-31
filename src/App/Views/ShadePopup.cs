using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using SmartDental.Core;

namespace SmartDental.App.Views;

/// <summary>Teintier Vita (A1…D4), teintes déjà utilisées et « autre teinte ».</summary>
public static class ShadePopup
{
    public static void Open(FrameworkElement under, string current, Action<string> choose)
    {
        Brush R(string k) => (Brush)Application.Current.FindResource(k);
        Style St(object k) => (Style)Application.Current.FindResource(k);
        var pop = new Popup { PlacementTarget = under, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, HorizontalOffset = -10 };
        void Pick(string s) { pop.IsOpen = false; choose(s); }

        Button Tile(string name, Brush? color)
        {
            var inside = new StackPanel();
            if (color != null) inside.Children.Add(new Border { Background = color, Height = 20, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 0, 4), BorderBrush = R("Line"), BorderThickness = new Thickness(1) });
            inside.Children.Add(new TextBlock { Text = name, TextAlignment = TextAlignment.Center, FontWeight = FontWeights.SemiBold });
            var b = new Button { Content = inside, Width = color != null ? 62 : double.NaN, Margin = new Thickness(0, 0, 6, 6), Padding = color != null ? new Thickness(5) : new Thickness(10, 6, 10, 6), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            if (name == current) { b.BorderBrush = R("Accent"); b.Background = R("AccentSoft"); b.BorderThickness = new Thickness(2); }
            AutomationProperties.SetName(b, "Teinte " + name);
            b.Click += (_, _) => Pick(name);
            return b;
        }

        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = "Teinte", Style = St("H2"), Margin = new Thickness(0, 0, 0, 8) });
        foreach (var family in Shades.Vita)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var (name, color) in family) row.Children.Add(Tile(name, (Brush)new BrushConverter().ConvertFromInvariantString(color)!));
            body.Children.Add(row);
        }
        if (App.Lab.OtherShades(8) is { Count: > 0 } others)
        {
            body.Children.Add(new TextBlock { Text = "Déjà utilisées", Style = St("Small"), Margin = new Thickness(0, 6, 0, 6) });
            var wrap = new WrapPanel { MaxWidth = 345 };
            foreach (var s in others) wrap.Children.Add(Tile(s, null));
            body.Children.Add(wrap);
        }
        var box = new TextBox { Width = 130, Text = Shades.IsVita(current) ? "" : current };
        AutomationProperties.SetName(box, "Autre teinte");
        var ok = new Button { Content = "OK", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(12, 6, 12, 6) };
        ok.Click += (_, _) => { if (box.Text.Trim() != "") Pick(box.Text.Trim()); };
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter && box.Text.Trim() != "") { e.Handled = true; Pick(box.Text.Trim()); } };
        var none = new Button { Content = "Enlever", Style = St("Ghost"), Foreground = R("Danger"), Margin = new Thickness(6, 0, 0, 0), Visibility = current == "" ? Visibility.Collapsed : Visibility.Visible };
        none.Click += (_, _) => Pick("");
        body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0), Children = { new TextBlock { Text = "Autre", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) }, box, ok, none } });

        pop.Child = new Border { Style = St("Panel"), Padding = new Thickness(16, 14, 10, 14), Margin = new Thickness(10, 4, 10, 14), Child = body,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Opacity = 0.2 } };
        pop.Child.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { pop.IsOpen = false; e.Handled = true; } };
        pop.IsOpen = true;
        pop.Child.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }
}
