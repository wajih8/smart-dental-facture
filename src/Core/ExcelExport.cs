using ClosedXML.Excel;

namespace SmartDental.Core;

/// <summary>Les deux factures en Excel, avec les mêmes colonnes que les classeurs du laboratoire (relisibles par l'import).</summary>
public static class ExcelExport
{
    static readonly XLColor Ink = XLColor.FromHtml("#22384F"), Rule = XLColor.FromHtml("#C9D4DC"), Soft = XLColor.FromHtml("#E8F5F6");

    static IXLWorksheet Sheet(XLWorkbook wb, string name, byte[]? logo, double[] widths)
    {
        wb.Style.Font.FontName = "Segoe UI";
        wb.Style.Font.FontSize = 10;
        var w = wb.AddWorksheet(name);
        for (int i = 0; i < widths.Length; i++) w.Column(i + 1).Width = widths[i];
        if (logo != null) using (var m = new MemoryStream(logo)) { var p = w.AddPicture(m).MoveTo(w.Cell(1, 1)); p.Scale(Math.Min(1, 78.0 / p.OriginalHeight)); }
        w.PageSetup.PaperSize = XLPaperSize.A4Paper;
        w.PageSetup.FitToPages(1, 0);
        w.ShowGridLines = false;
        return w;
    }

    static void Head(IXLWorksheet w, int row, string[] names)
    {
        for (int i = 0; i < names.Length; i++) w.Cell(row, i + 1).Value = names[i];
        var r = w.Range(row, 1, row, names.Length);
        r.Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(Ink);
        w.SheetView.FreezeRows(row);
        w.PageSetup.SetRowsToRepeatAtTop(row, row);
    }

    static void Money(IXLCell c) => c.Style.NumberFormat.Format = "#,##0.###";
    static void Sum(IXLWorksheet w, int row, int col, string label, string formula, bool strong)
    {
        w.Cell(row, col - 1).Value = label;
        w.Cell(row, col).FormulaA1 = formula;
        Money(w.Cell(row, col));
        if (strong) { var r = w.Range(row, col - 1, row, col); r.Style.Font.SetBold().Fill.SetBackgroundColor(Soft); }
    }
    static string F(decimal v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
    static void Save(XLWorkbook wb, Stream to) => wb.SaveAs(to, new SaveOptions { EvaluateFormulasBeforeSaving = true });

    public static void Full(Lab lab, long doctorId, int year, int month, byte[]? logo, Stream to)
    {
        var d = lab.Doctor(doctorId);
        var lines = lab.MonthLines(doctorId, year, month);
        var b = lab.Balance(doctorId, year, month);
        using var wb = new XLWorkbook();
        var w = Sheet(wb, $"{Text.Months[month - 1]} {year}", logo, [12, 9, 6, 34, 22, 13, 21, 11]);
        w.Cell(7, 4).Value = "Facture";
        w.Cell(7, 4).Style.Font.SetBold().Font.SetFontSize(18);
        w.Cell(9, 1).Value = "Docteur:";
        w.Cell(9, 4).Value = d.Name;
        w.Cell(9, 4).Style.Font.SetBold().Font.SetFontSize(12);
        w.Cell(10, 7).Value = $"{d.Place} le {Text.LastDay(year, month).ToString("dd/MM/yyyy", Text.Fr)}".Trim();
        const int head = 12;
        Head(w, head, ["Date", "N° f", "Qte", "description", "designation", "teinte", "P U", "P T"]);
        int r = head;
        foreach (var l in lines)
        {
            r++;
            bool show = l.IsDone && !l.Cancelled;
            if (l.Date is { } day) { w.Cell(r, 1).Value = day; w.Cell(r, 1).Style.DateFormat.Format = "dd/mm/yyyy"; } else w.Cell(r, 1).Value = $"{month}*{year}";
            if (l.Num is { } n) w.Cell(r, 2).Value = n; else w.Cell(r, 2).Value = l.Sf;
            w.Cell(r, 4).Value = l.Cancelled ? $"Annulé {l.Desc}".Trim() : l.Desc;
            if (!show) continue;
            w.Cell(r, 3).Value = l.Qty;
            w.Cell(r, 5).Value = l.TeethText;
            w.Cell(r, 6).Value = l.Shade;
            w.Cell(r, 7).Value = l.Price;
            w.Cell(r, 8).FormulaA1 = $"C{r}*G{r}";
        }
        Finish(w, head, r, 8, [1, 2], 3, [7, 8]);
        int t = r + 1;
        Sum(w, t, 8, "Total", r > head ? $"SUM(H{head + 1}:H{r})" : "0", true);
        if (!b.IsPlain)
        {
            int k = t;
            if (b.Reste != 0) Sum(w, ++k, 8, "Reste du mois passé", F(b.Reste), false);
            foreach (var a in b.Avances) Sum(w, ++k, 8, ("Avance " + a.Label).Trim(), F(-a.Amount), false);
            Sum(w, k + 1, 8, "Reste à payer", $"SUM(H{t}:H{k})", true);
        }
        Save(wb, to);
    }

    public static void Second(Lab lab, Vente v, byte[]? logo, Stream to)
    {
        var groups = Lab.GroupLines(lab.MonthLines(v.DoctorId, v.Year, v.Month).Where(l => l.Picked));
        using var wb = new XLWorkbook();
        var w = Sheet(wb, $"Facture {v.Num:000}-{v.Year}", logo, [8, 8, 44, 24, 14]);
        w.Cell(7, 3).Value = $"Facture N° {v.Num:000}/{v.Year}";
        w.Cell(7, 3).Style.Font.SetBold().Font.SetFontSize(18);
        w.Cell(9, 1).Value = "Date : " + v.Date.ToString("dd/MM/yyyy", Text.Fr);
        w.Cell(9, 4).Value = "Client : " + lab.ClientName(v);
        w.Cell(9, 4).Style.Font.SetBold();
        if (lab.Setting("mf") is { Length: > 0 } mf) w.Cell(3, 4).Value = "MF : " + mf;
        if (lab.Setting("owner") is { Length: > 0 } owner) w.Cell(2, 4).Value = owner;
        const int head = 11;
        Head(w, head, ["N°", "Qté", "Désignation", "P U", "P T"]);
        int r = head;
        foreach (var g in groups)
        {
            r++;
            w.Cell(r, 1).Value = r - head;
            w.Cell(r, 2).Value = g.Qty;
            w.Cell(r, 3).Value = g.Desc;
            w.Cell(r, 4).Value = g.Price;
            w.Cell(r, 5).FormulaA1 = $"B{r}*D{r}";
        }
        Finish(w, head, r, 5, [1], 2, [4, 5]);
        int t = r + 2;
        Sum(w, t, 5, "Montant hors taxe", r > head ? $"SUM(E{head + 1}:E{r})" : "0", false);
        if (lab.Timbre != 0) Sum(w, ++t, 5, "Timbre fiscal", F(lab.Timbre), false);
        Sum(w, t + 1, 5, "Total", $"SUM(E{r + 2}:E{t})", true);
        w.Cell(t + 3, 1).Value = $"Arrêtée la présente facture à la somme de {Text.Dinars(groups.Sum(g => g.Amount) + lab.Timbre)}.";
        Save(wb, to);
    }

    static void Finish(IXLWorksheet w, int head, int last, int cols, int[] left, int qty, int[] money)
    {
        w.Range(head, qty, last, qty).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
        foreach (int c in money) w.Cell(head, c).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);
        if (last == head) return;
        var body = w.Range(head + 1, 1, last, cols);
        body.Style.Border.SetInsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetInsideBorderColor(Rule).Border.SetOutsideBorderColor(Rule);
        body.Style.Alignment.SetVertical(XLAlignmentVerticalValues.Center);
        foreach (int c in left) w.Range(head + 1, c, last, c).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Left);
        foreach (int c in money) w.Range(head + 1, c, last, c).Style.NumberFormat.Format = "#,##0.###";
    }
}
