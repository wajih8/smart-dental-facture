using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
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
        Head("Achats de matières");
        Field("Taux de TVA en %, séparés par « ; » (le premier est proposé d'abord)", "vat", "19;13;7;0", s => Stock.ParseRates(s) is { } r ? string.Join(";", r.Select(x => x.ToString(CultureInfo.InvariantCulture))) : null);
        Head("Carnets");
        Field("Nombre de carnets par an (50 fiches chacun)", "books", "60", s => int.TryParse(s, out var n) && n is > 0 and <= 400 ? n.ToString(CultureInfo.InvariantCulture) : null);
        Head("Importer depuis Excel");
        _body.Children.Add(new TextBlock { Text = "Prend les docteurs, prix, fiches, restes et avances d'un classeur « facture ». Ce qui est déjà dans le programme n'est ni changé ni ajouté deux fois.", Style = (Style)FindResource("Small"), TextWrapping = TextWrapping.Wrap, LineHeight = 20 });
        _body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0), Children = { Btn("Choisir un fichier Excel…", Import) } });
        Head("Vos données");
        _body.Children.Add(new TextBlock { Text = $"Tout est enregistré tout seul dans :\n{App.DataDir}\nUne copie est gardée chaque jour dans le dossier « Sauvegardes ».", Style = (Style)FindResource("Small"), TextWrapping = TextWrapping.Wrap, LineHeight = 20 });
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        row.Children.Add(Btn("Ouvrir le dossier", () => Process.Start(new ProcessStartInfo(App.DataDir) { UseShellExecute = true })));
        row.Children.Add(Btn("Copier vers une clé USB…", Copy));
        _body.Children.Add(row);
    }

    static void Import()
    {
        var d = new OpenFileDialog { Filter = "Excel (*.xlsx;*.xlsm)|*.xlsx;*.xlsm" };
        if (d.ShowDialog() != true) return;
        ImportPlan plan;
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            using var file = new FileStream(d.FileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);   // même s'il est ouvert dans Excel
            var book = ExcelImport.Read(file);
            if (book.Blocks.Count + book.Prices.Count == 0) { Ask.Tell("Rien à importer", "Ce fichier n'a pas de feuilles « Date | N° | Qte | description… » ni de feuille de prix « Dr2026 »."); return; }
            plan = App.Lab.PlanImport(book);
        }
        catch (Exception x)
        {
            App.Log(x);
            Ask.Tell("Fichier illisible", "Ce fichier Excel n'a pas pu être lu. Ouvrez-le dans Excel, enregistrez-le en .xlsx, puis recommencez.\n\n" + x.Message);
            return;
        }
        finally { Mouse.OverrideCursor = null; }

        var notes = plan.Notes.Count == 0 ? "" : "\n\nÀ savoir :\n" + string.Join("\n", plan.Notes.Select(n => "• " + n));
        void Text(Ask a, string t) => a.AddExtra(new ScrollViewer { MaxHeight = 380, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 12, 0, 0), Content = new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, LineHeight = 21, Margin = new Thickness(0, 0, 12, 0) } });
        if (plan.Empty)
        {
            var none = new Ask("Rien de nouveau", null, 620);
            Text(none, "Tout ce qui peut être importé est déjà dans le programme." + notes);
            none.AddButton("OK", 1, true);
            none.Run();
            return;
        }
        var a = new Ask("Importer ce fichier ?", null, 620);
        var parts = new List<string>();
        if (plan.Added > 0) parts.Add($"{plan.Added} nouvelles lignes");
        if (plan.Filled > 0) parts.Add($"{plan.Filled} fiches en attente remplies");
        if (plan.DoctorsAdded > 0) parts.Add($"{plan.DoctorsAdded} nouveaux docteurs");
        if (plan.PricesAdded > 0) parts.Add($"{plan.PricesAdded} prix manquants");
        if (parts.Count == 0) parts.Add("Restes, avances ou noms de travaux");
        Text(a, string.Join(", ", parts) + "." + (plan.Known > 0 ? $"\n{plan.Known} lignes sont déjà dans le programme : elles ne changent pas." : "") + "\n\n" + string.Join("\n", plan.Summary) + notes);
        a.AddButton("Annuler", 0);
        a.AddButton("Importer", 1, true);
        if (a.Run() != 1) return;
        // une copie juste avant, pour pouvoir revenir en arrière
        var dir = Directory.CreateDirectory(Path.Combine(App.DataDir, "Sauvegardes")).FullName;
        App.Lab.Backup(Path.Combine(dir, $"avant-import-{DateTime.Now:yyyy-MM-dd-HHmmss}.db"));
        App.Lab.ApplyImport(plan);
        MainWindow.Current.Toast("Import terminé.");
    }

    static void Copy()
    {
        var d = new SaveFileDialog { FileName = $"facture-{DateTime.Today:yyyy-MM-dd}.db", Filter = "Sauvegarde (*.db)|*.db" };
        if (d.ShowDialog() != true) return;
        if (string.Equals(d.FileName, Path.Combine(App.DataDir, "facture.db"), StringComparison.OrdinalIgnoreCase)) { MainWindow.Current.Toast("Choisissez un autre endroit : c'est le fichier utilisé par le programme."); return; }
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
        var box = new TextBox { Text = App.Lab.Setting(key, fallback).Replace('.', key is "timbre" or "vat" ? ',' : '.'), Width = 230 };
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
