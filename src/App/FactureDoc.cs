using System.IO;
using System.Windows;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SmartDental.Core;

namespace SmartDental.App;

/// <summary>Les deux factures et le bon de commande. Le même document sert à l'aperçu, au PDF et à l'impression.</summary>
public static class FactureDoc
{
    const string Ink = "#22384F", Muted = "#5F7386", Rule = "#C9D4DC", Accent = "#14808A", Soft = "#E8F5F6";
    public static readonly byte[] Logo = ReadLogo();

    static byte[] ReadLogo()
    {
        using var s = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/logo.png")).Stream;
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    static Document Page(Action<ColumnDescriptor> body, bool showMf) => Document.Create(doc => doc.Page(p =>
    {
        p.Size(PageSizes.A4);
        p.MarginHorizontal(36);
        p.MarginVertical(28);
        p.DefaultTextStyle(t => t.FontFamily("Segoe UI").FontSize(10).FontColor(Ink));
        p.Header().PaddingBottom(14).Row(r =>
        {
            r.ConstantItem(130).Image(Logo).FitWidth();
            r.RelativeItem().AlignRight().AlignBottom().Column(c =>
            {
                if (App.Lab.Setting("owner") is { Length: > 0 } o) c.Item().AlignRight().Text(o).FontSize(14).Italic();
                if (showMf && App.Lab.Setting("mf") is { Length: > 0 } mf) c.Item().AlignRight().Text("MF : " + mf).FontColor(Muted);
            });
        });
        p.Content().Column(body);
        p.Footer().AlignRight().Text(t => { t.DefaultTextStyle(x => x.FontSize(8).FontColor(Muted)); t.CurrentPageNumber(); t.Span(" / "); t.TotalPages(); });
    }));

    static void HeadCells(TableDescriptor t, params (string Text, bool Right)[] cells) => t.Header(h =>
    {
        foreach (var (text, right) in cells)
        {
            var c = h.Cell().Background(Ink).PaddingVertical(6).PaddingHorizontal(5);
            (right ? c.AlignRight() : c).Text(text).FontColor("#FFFFFF").SemiBold().FontSize(9);
        }
    });

    static IContainer Cell(TableDescriptor t, float pad = 3.2f) => t.Cell().BorderBottom(0.5f).BorderColor(Rule).PaddingVertical(pad).PaddingHorizontal(5);

    static void Sum(ColumnDescriptor c, string label, decimal v, bool strong = false) => c.Item().Background(strong ? Soft : "#FFFFFF").PaddingVertical(4).PaddingHorizontal(8).Row(r =>
    {
        var a = r.RelativeItem().Text(label);
        var b = r.AutoItem().Text(Core.Text.Money(v) + " DT");
        if (strong) { a.Bold().FontSize(12); b.Bold().FontSize(12).FontColor(Accent); }
    });

    /// <summary>Facture complète : toutes les fiches du mois, comme les feuilles « facture sam ».</summary>
    public static Document Full(long doctorId, int year, int month)
    {
        var lab = App.Lab;
        var d = lab.Doctor(doctorId);
        var lines = lab.MonthLines(doctorId, year, month);
        var b = lab.Balance(doctorId, year, month);
        return Page(col =>
        {
            col.Item().AlignCenter().Text("Facture").FontSize(20).Bold();
            col.Item().PaddingTop(10).PaddingBottom(12).Row(r =>
            {
                r.RelativeItem().Text(t => { t.Span("Docteur : ").FontColor(Muted); t.Span(d.Name).FontSize(13).SemiBold(); });
                r.AutoItem().AlignBottom().Text((d.Place == "" ? "Le " : d.Place + " le ") + Core.Text.LastDay(year, month).ToString("dd/MM/yyyy", Core.Text.Fr));
            });
            col.Item().Table(t =>
            {
                t.ColumnsDefinition(c => { c.ConstantColumn(66); c.ConstantColumn(40); c.ConstantColumn(30); c.RelativeColumn(3); c.RelativeColumn(2); c.ConstantColumn(72); c.ConstantColumn(44); c.ConstantColumn(52); });
                HeadCells(t, ("Date", false), ("N° f", false), ("Qté", true), ("Description", false), ("Désignation", false), ("Teinte", false), ("P U", true), ("P T", true));
                // un mois chargé reste sur une page, avec son total
                float pad = lines.Count is > 22 and <= 32 ? 1.7f : 3.2f;
                foreach (var l in lines)
                {
                    bool show = l.IsDone && !l.Cancelled;
                    Cell(t, pad).Text(l.Date?.ToString("dd/MM/yyyy", Core.Text.Fr) ?? $"{l.Month:00}/{l.Year}");
                    Cell(t, pad).Text(l.Num?.ToString() ?? l.Sf ?? "").SemiBold();
                    Cell(t, pad).AlignRight().Text(show ? Core.Text.Number(l.Qty) : "");
                    var desc = Cell(t, pad);
                    if (l.Cancelled) desc.Text(t2 => { t2.Span("Annulé").Bold().FontColor("#B3363A"); if (l.Desc != "") t2.Span("  " + l.Desc).Strikethrough().FontColor(Muted); });
                    else desc.Text(l.Desc);
                    Cell(t, pad).Text(show ? l.TeethText : "");
                    Cell(t, pad).Text(show ? l.Shade : "");
                    Cell(t, pad).AlignRight().Text(show ? Core.Text.Money(l.Price ?? 0) : "");
                    Cell(t, pad).AlignRight().Text(show ? Core.Text.Money(l.Amount) : "");
                }
            });
            col.Item().PaddingTop(12).AlignRight().Width(230).ShowEntire().Column(c =>
            {
                Sum(c, "Total", b.Total, true);
                if (b.IsPlain) return;
                if (b.Reste != 0) Sum(c, "Reste du mois passé", b.Reste);
                foreach (var a in b.Avances) Sum(c, ("Avance " + a.Label).Trim(), -a.Amount);
                Sum(c, "Reste à payer", b.Due, true);
            });
        }, false);
    }

    /// <summary>Deuxième facture : seulement les lignes choisies avec « + », comme « vente 2026 ».</summary>
    public static Document Second(Vente v)
    {
        var lab = App.Lab;
        var groups = Lab.GroupLines(lab.MonthLines(v.DoctorId, v.Year, v.Month).Where(l => l.Picked));
        decimal net = groups.Sum(g => g.Amount), timbre = lab.Timbre;
        return Page(col =>
        {
            col.Item().PaddingTop(6).AlignCenter().Text($"Facture N° {v.Num:000}/{v.Year}").FontSize(20).Bold();
            col.Item().PaddingTop(16).PaddingBottom(18).Row(r =>
            {
                r.RelativeItem().Text("Date : " + v.Date.ToString("dd/MM/yyyy", Core.Text.Fr));
                r.AutoItem().Text(t => { t.Span("Client : ").FontColor(Muted); t.Span(lab.ClientName(v)).FontSize(13).SemiBold(); });
            });
            col.Item().Table(t =>
            {
                t.ColumnsDefinition(c => { c.ConstantColumn(40); c.ConstantColumn(50); c.RelativeColumn(); c.ConstantColumn(80); c.ConstantColumn(90); });
                HeadCells(t, ("N°", false), ("Qté", true), ("Désignation", false), ("P U", true), ("P T", true));
                for (int i = 0; i < groups.Count; i++)
                {
                    var g = groups[i];
                    Cell(t).Text($"{i + 1}");
                    Cell(t).AlignRight().Text(Core.Text.Number(g.Qty));
                    Cell(t).Text(g.Desc);
                    Cell(t).AlignRight().Text(Core.Text.Money(g.Price));
                    Cell(t).AlignRight().Text(Core.Text.Money(g.Amount));
                }
            });
            col.Item().ShowEntire().Column(end =>
            {
                end.Item().PaddingTop(16).AlignRight().Width(240).Column(c =>
                {
                    Sum(c, "Montant hors taxe", net);
                    if (timbre != 0) Sum(c, "Timbre fiscal", timbre);
                    Sum(c, "Total", net + timbre, true);
                });
                end.Item().PaddingTop(26).Text($"Arrêtée la présente facture à la somme de {Core.Text.Dinars(net + timbre)}.");
                end.Item().PaddingTop(30).AlignRight().Text("Cachet et signature").FontColor(Muted);
            });
        }, true);
    }

    /// <summary>Bon de commande : matières et quantités seulement, jamais de prix. Un bon global dit le fournisseur habituel de chaque matière.</summary>
    public static Document Order(Order o)
    {
        var stock = App.Lab.Stock;
        var to = o.SupplierId is { } id ? stock.Supplier(id) : null;
        return Page(col =>
        {
            col.Item().PaddingTop(6).AlignCenter().Text($"Bon de commande N° {o.Name}").FontSize(20).Bold();
            col.Item().PaddingTop(16).PaddingBottom(18).Row(r =>
            {
                r.RelativeItem().Text("Date : " + o.Date.ToString("dd/MM/yyyy", Core.Text.Fr));
                r.RelativeItem().AlignRight().Column(c =>
                {
                    c.Item().AlignRight().Text(t => { t.Span("Fournisseur : ").FontColor(Muted); t.Span(to?.Name ?? "Tous les fournisseurs").FontSize(13).SemiBold(); });
                    if (to is { Phone.Length: > 0 }) c.Item().AlignRight().Text("Tél : " + to.Phone);
                    if (to is { Address.Length: > 0 }) c.Item().AlignRight().Text(to.Address);
                });
            });
            col.Item().Table(t =>
            {
                t.ColumnsDefinition(c => { c.ConstantColumn(40); c.RelativeColumn(3); c.ConstantColumn(80); c.ConstantColumn(90); if (to == null) c.RelativeColumn(2); });
                (string, bool)[] heads = [("N°", false), ("Matière", false), ("Quantité", true), ("Unité", false)];
                HeadCells(t, to == null ? [.. heads, ("Fournisseur habituel", false)] : heads);
                for (int i = 0; i < o.Lines.Count; i++)
                {
                    var m = stock.Material(o.Lines[i].MaterialId);
                    Cell(t, 5).Text($"{i + 1}");
                    Cell(t, 5).Text(m.Name);
                    Cell(t, 5).AlignRight().Text(Core.Text.Number(o.Lines[i].Qty)).SemiBold();
                    Cell(t, 5).Text(m.Unit);
                    if (to == null) Cell(t, 5).Text(stock.UsualSupplier(m) is { } s ? stock.SupplierName(s) : "");
                }
            });
            col.Item().ShowEntire().Column(end =>
            {
                if (o.Note != "") end.Item().PaddingTop(16).Text(t => { t.Span("Remarque : ").FontColor(Muted); t.Span(o.Note); });
                end.Item().PaddingTop(30).AlignRight().Text("Cachet et signature").FontColor(Muted);
            });
        }, true);
    }
}
