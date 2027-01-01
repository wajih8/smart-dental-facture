using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SmartDental.App.Views;

/// <summary>Petite fenêtre : un titre, un contenu, des boutons.</summary>
public class Ask : Window
{
    protected readonly StackPanel Body = new() { Margin = new Thickness(26, 22, 26, 20) };
    readonly WrapPanel _buttons = new() { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
    public int Choice { get; private set; } = -1;

    public Ask(string title, string? message = null, double width = 460)
    {
        Title = title;
        Owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? MainWindow.Current;   // une question peut venir d'une autre petite fenêtre
        Width = width;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Brushes.White;
        Foreground = (Brush)FindResource("Ink");
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 14;
        UseLayoutRounding = true;
        Content = new StackPanel { Children = { Body } };
        Body.Children.Add(new TextBlock { Text = title, Style = (Style)FindResource("H2"), FontSize = 18, TextWrapping = TextWrapping.Wrap });
        if (message != null) Body.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), LineHeight = 21 });
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && e.Source is not (ComboBox { IsDropDownOpen: true } or ComboBoxItem)) Close(); };
    }

    public Button AddButton(string text, int choice, bool primary = false, Func<bool>? validate = null)
    {
        var b = new Button { Content = text, Margin = new Thickness(8, 8, 0, 0), IsDefault = primary, Style = (Style)FindResource(primary ? "Primary" : typeof(Button)) };
        b.Click += (_, _) => { if (validate?.Invoke() == false) return; Choice = choice; Close(); };
        _buttons.Children.Add(b);
        return b;
    }

    public int Run()
    {
        Body.Children.Add(_buttons);
        ShowDialog();
        return Choice;
    }

    public static bool Confirm(string title, string message, string yes, string no = "Non")
    {
        var a = new Ask(title, message);
        a.AddButton(no, 0);
        a.AddButton(yes, 1, true);
        return a.Run() == 1;
    }

    public static void Tell(string title, string message)
    {
        var a = new Ask(title, message);
        a.AddButton("OK", 1, true);
        a.Run();
    }

    public void AddExtra(UIElement e) => Body.Children.Add(e);

    public TextBox AddField(string label, string value)
    {
        var box = new TextBox { Text = value, Margin = new Thickness(0, 5, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(box, label);
        Body.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 14, 0, 0) });
        Body.Children.Add(box);
        return box;
    }
}
