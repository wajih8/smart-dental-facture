using System.Diagnostics;
using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using SmartDental.Core;
using Image = System.Windows.Controls.Image;
using Size = System.Windows.Size;

namespace SmartDental.App.Views;

public partial class PreviewWindow : Window
{
    readonly long _id;
    readonly int _year, _month;
    Vente? _vente;
    readonly Order? _order;

    public PreviewWindow(long id, int year, int month, bool second)
    {
        (_id, _year, _month) = (id, year, month);
        InitializeComponent();
        Owner = MainWindow.Current;
        Title = (second ? "Deuxième facture" : "Facture complète") + $" · Dr {App.Lab.Doctor(id).Name} · {Text.Period(year, month)}";
        Fields.Visibility = second ? Visibility.Visible : Visibility.Hidden;
        ClientBar.Visibility = second ? Visibility.Visible : Visibility.Collapsed;
        DoctorBtn.Content = "Dr " + App.Lab.Doctor(id).Name;
        if (second)
        {
            _vente = App.Lab.FindVente(id, year, month) ?? new Vente(id, year, month, App.Lab.NextVenteNum(year), Text.LastDay(year, month));
            ShowFields();
        }
        Render();
    }

    /// <summary>Aperçu d'un bon de commande.</summary>
    public PreviewWindow(Order order)
    {
        (_order, _year, _month) = (order, order.Year, order.Date.Month);
        InitializeComponent();
        Owner = MainWindow.Current;
        Title = "Bon de commande N° " + order.Name;
        Fields.Visibility = Visibility.Hidden;
        ClientBar.Visibility = ExcelBtn.Visibility = Visibility.Collapsed;
        Render();
    }

    Document Doc => _order != null ? FactureDoc.Order(_order) : _vente == null ? FactureDoc.Full(_id, _year, _month) : FactureDoc.Second(_vente);

    static BitmapImage Bitmap(byte[] png)
    {
        var b = new BitmapImage();
        b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = new MemoryStream(png); b.EndInit();
        b.Freeze();
        return b;
    }

    List<BitmapImage> Images(int dpi) => Doc.GenerateImages(new ImageGenerationSettings { ImageFormat = ImageFormat.Png, RasterDpi = dpi }).Select(Bitmap).ToList();

    void Render()
    {
        Pages.Children.Clear();
        foreach (var img in Images(150))
        {
            var i = new Image { Source = img, Width = 760 };
            RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            Pages.Children.Add(new Border { Background = Brushes.White, HorizontalAlignment = System.Windows.HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 16), Child = i, Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 1, Opacity = 0.18 } });
        }
        var taken = _vente != null && App.Lab.VenteNumTaken(_vente);
        NoteBar.Visibility = taken ? Visibility.Visible : Visibility.Collapsed;
        if (taken) NoteText.Text = $"Le numéro {_vente!.Num:000}/{_vente.Year} est déjà sur une autre facture.";
    }

    const string Passing = "Docteur passager";
    void Doctor_Click(object s, RoutedEventArgs e) => SetClient("");
    void Passing_Click(object s, RoutedEventArgs e) => SetClient(Passing);
    void SetClient(string name)
    {
        ReadFields();
        if (_vente == null || _vente.Client == name) return;
        _vente = _vente with { Client = name };
        ShowFields();
        Render();
    }

    void ShowFields() { ClientBox.Text = App.Lab.ClientName(_vente!); NumBox.Text = _vente!.Num.ToString("000"); DateBox.Text = _vente.Date.ToString("dd/MM/yyyy", Text.Fr); }
    void Fields_Key(object s, KeyEventArgs e) { if (e.Key == Key.Enter) ReadFields(); }
    void Fields_Lost(object s, KeyboardFocusChangedEventArgs e) => ReadFields();
    void ReadFields()
    {
        if (_vente == null) return;
        var next = _vente;
        if (int.TryParse(NumBox.Text, out var n) && n > 0) next = next with { Num = n };
        if (Text.TryDate(DateBox.Text, _year, _month, out var d) && d != null) next = next with { Date = d.Value };
        var client = ClientBox.Text.Trim();
        next = next with { Client = client == App.Lab.ClientName(next with { Client = "" }) ? "" : client };
        bool changed = next != _vente;
        _vente = next;
        ShowFields();
        if (changed) Render();
    }

    /// <summary>Le numéro de la deuxième facture est réservé quand elle est imprimée ou enregistrée.</summary>
    void Reserve() { ReadFields(); if (_vente != null) App.Lab.SaveVente(_vente); }

    void Pdf_Click(object s, RoutedEventArgs e) => SaveAs("pdf", "PDF (*.pdf)|*.pdf", _order == null ? "Factures PDF" : "Bons de commande", path => Doc.GeneratePdf(path));
    void Excel_Click(object s, RoutedEventArgs e) => SaveAs("xlsx", "Excel (*.xlsx)|*.xlsx", "Factures Excel", path =>
    {
        using var m = new MemoryStream();
        if (_vente == null) ExcelExport.Full(App.Lab, _id, _year, _month, FactureDoc.Logo, m); else ExcelExport.Second(App.Lab, _vente, FactureDoc.Logo, m);
        File.WriteAllBytes(path, m.ToArray());
    });

    void SaveAs(string ext, string filter, string folder, Action<string> write)
    {
        ReadFields();
        var dir = Directory.CreateDirectory(Path.Combine(App.DataDir, folder, _year.ToString())).FullName;
        var name = _order != null ? $"Bon de commande {_order.Year}-{_order.Num:000}{(_order.SupplierId is { } to ? " - " + App.Lab.Stock.SupplierName(to) : "")}.{ext}" : $"{App.Lab.Doctor(_id).Name} - {_year}-{_month:00} - {(_vente == null ? "facture" : $"facture N{_vente.Num:000}")}.{ext}";
        var dlg = new SaveFileDialog { InitialDirectory = dir, FileName = string.Concat(name.Split(Path.GetInvalidFileNameChars())), Filter = filter };
        if (dlg.ShowDialog(this) != true) return;
        try { write(dlg.FileName); }
        catch (IOException) { Ask.Tell("Fichier pas enregistré", "Ce fichier est ouvert dans un autre programme. Fermez-le, puis recommencez."); return; }
        Reserve();
        try { Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { Ask.Tell("Fichier enregistré", $"Aucun programme de ce PC ne peut l'ouvrir. Il est ici :\n{dlg.FileName}"); }
        Close();
    }

    void Print_Click(object s, RoutedEventArgs e)
    {
        ReadFields();
        var dlg = new PrintDialog();
        dlg.PrintTicket.PageMediaSize = new PageMediaSize(PageMediaSizeName.ISOA4);
        if (dlg.ShowDialog() != true) return;
        const double w = 210 / 25.4 * 96, h = 297 / 25.4 * 96;
        var fixedDoc = new FixedDocument();
        fixedDoc.DocumentPaginator.PageSize = new Size(w, h);
        foreach (var img in Images(300))
        {
            var page = new FixedPage { Width = w, Height = h };
            page.Children.Add(new Image { Source = img, Width = w, Height = h, Stretch = Stretch.Fill });
            fixedDoc.Pages.Add(new PageContent { Child = page });
        }
        dlg.PrintDocument(fixedDoc.DocumentPaginator, Title);
        Reserve();
        Close();
    }
}
