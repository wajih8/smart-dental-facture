using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;
using SmartDental.Core;

namespace SmartDental.App.Views;

public sealed class SettingsView : UserControl
{
    readonly StackPanel _body = new() { Margin = new Thickness(24, 20, 24, 24) };

    public SettingsView()
    {
        var page = new StackPanel { Margin = new Thickness(32, 26, 32, 32), MaxWidth = 680, HorizontalAlignment = HorizontalAlignment.Left, Width = 680 };
        page.Children.Add(new TextBlock { Text = "Réglages", Style = (Style)FindResource("H1"), Margin = new Thickness(0, 0, 0, 18) });
        page.Children.Add(new Border { Style = (Style)FindResource("Panel"), Child = _body });
        Content = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

        Head("Sur les factures");
        Field("Responsable du laboratoire", "owner");
        Field("Matricule fiscal (MF)", "mf");
        Field("Timbre fiscal de la deuxième facture (DT)", "timbre", "1", s => Text.TryAmount(s, out var v) && v >= 0 ? (v ?? 0).ToString(CultureInfo.InvariantCulture) : null);
        Head("Carnets");
        Field("Nombre de carnets par an (50 fiches chacun)", "books", "60", s => int.TryParse(s, out var n) && n is > 0 and <= 400 ? n.ToString(CultureInfo.InvariantCulture) : null);
        Head("Vos données");
        _body.Children.Add(new TextBlock { Text = $"Tout est enregistré tout seul dans :\n{App.DataDir}\nUne copie est gardée chaque jour dans le dossier « Sauvegardes ».", Style = (Style)FindResource("Small"), TextWrapping = TextWrapping.Wrap, LineHeight = 20 });
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        row.Children.Add(Btn("Ouvrir le dossier", () => Process.Start(new ProcessStartInfo(App.DataDir) { UseShellExecute = true })));
        row.Children.Add(Btn("Copier vers une clé USB…", Copy));
        _body.Children.Add(row);
    }

    static void Copy()
    {
        var d = new SaveFileDialog { FileName = $"facture-{DateTime.Today:yyyy-MM-dd}.db", Filter = "Sauvegarde (*.db)|*.db" };
        if (d.ShowDialog() != true) return;
        if (string.Equals(d.FileName, System.IO.Path.Combine(App.DataDir, "facture.db"), StringComparison.OrdinalIgnoreCase)) { MainWindow.Current.Toast("Choisissez un autre endroit : c'est le fichier utilisé par le programme."); return; }
        App.Lab.Backup(d.FileName);
        MainWindow.Current.Toast("Sauvegarde copiée.");
    }

    static Button Btn(string text, Action act)
    {
        var b = new Button { Content = text, Margin = new Thickness(0, 0, 10, 0) };
        b.Click += (_, _) => act();
        return b;
    }

    void Head(string text) => _body.Children.Add(new TextBlock { Text = text, Style = (Style)FindResource("H2"), Margin = new Thickness(0, _body.Children.Count == 0 ? 0 : 26, 0, 8) });

    void Field(string label, string key, string fallback = "", Func<string, string?>? check = null)
    {
        var box = new TextBox { Text = App.Lab.Setting(key, fallback).Replace('.', key == "timbre" ? ',' : '.'), Width = 230 };
        AutomationProperties.SetName(box, label);
        box.LostKeyboardFocus += (_, _) =>
        {
            var v = check == null ? box.Text.Trim() : check(box.Text.Trim());
            if (v == null) { MainWindow.Current.Toast("Cette valeur n'est pas possible."); box.Text = App.Lab.Setting(key, fallback); }
            else if (v != App.Lab.Setting(key, fallback)) { App.Lab.SetSetting(key, v); MainWindow.Current.Toast("Enregistré."); }
        };
        var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
        DockPanel.SetDock(box, Dock.Right);
        row.Children.Add(box);
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
        _body.Children.Add(row);
    }
}
