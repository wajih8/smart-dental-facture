using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SmartDental.Core;

namespace SmartDental.App.Views;

public sealed record TypeItem(string Name, string Price);

/// <summary>Champ « Travail » : liste des tarifs filtrée, mais tout autre texte est accepté.</summary>
public partial class TypeBox : UserControl
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(TypeBox),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, e) => ((TypeBox)d).Push((string)e.NewValue)));
    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(nameof(Source), typeof(IReadOnlyList<TypeItem>), typeof(TypeBox));

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public IReadOnlyList<TypeItem>? Source { get => (IReadOnlyList<TypeItem>?)GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
    bool _silent;

    public TypeBox() => InitializeComponent();

    void Push(string value) { _silent = true; Box.Text = value ?? ""; _silent = false; }
    public new bool Focus() => Box.Focus();

    void Fill(string filter)
    {
        var q = Core.Text.Norm(filter);
        var list = (Source ?? []).Where(t => Core.Text.Norm(t.Name).Contains(q))
            .OrderBy(t => Core.Text.Norm(t.Name) == q ? 0 : Core.Text.Norm(t.Name).StartsWith(q) ? 1 : 2).ToList();
        Items.ItemsSource = list;
        Items.SelectedIndex = q != "" && list.Count > 0 ? 0 : -1;
        Pop.IsOpen = list.Count > 0;
    }

    void Choose(TypeItem t) { Push(t.Name); Box.CaretIndex = Box.Text.Length; Pop.IsOpen = false; Text = t.Name; }

    void Box_TextChanged(object s, TextChangedEventArgs e) { if (!_silent && Box.IsKeyboardFocused) Fill(Box.Text); }
    void Box_LostFocus(object s, KeyboardFocusChangedEventArgs e) { Pop.IsOpen = false; Text = Box.Text.Trim(); }
    void Open_Click(object s, RoutedEventArgs e) { Box.Focus(); Fill(""); }
    void Items_Click(object s, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(Items, (DependencyObject)e.OriginalSource) is ListBoxItem { DataContext: TypeItem t }) Choose(t);
    }

    void Box_KeyDown(object s, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down or Key.Up:
                if (!Pop.IsOpen) Fill("");
                else if (Items.Items.Count > 0)
                {
                    Items.SelectedIndex = Math.Clamp(Items.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, Items.Items.Count - 1);
                    Items.ScrollIntoView(Items.SelectedItem);
                }
                e.Handled = true;
                break;
            case Key.Enter when Pop.IsOpen && Items.SelectedItem is TypeItem t: Choose(t); break; // puis champ suivant
            case Key.Escape when Pop.IsOpen: Pop.IsOpen = false; e.Handled = true; break;
        }
    }
}
