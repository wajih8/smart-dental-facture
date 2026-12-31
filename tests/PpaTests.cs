using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using SmartDental.Core;

namespace Tests;

public sealed class PpaTests : IDisposable
{
    readonly Lab _lab = new(":memory:", 2026);
    readonly Doctor _d;

    public PpaTests()
    {
        Seed.Defaults(_lab);
        _d = _lab.AddDoctor("Docteur A", phone: " 20 000 000 ");
        foreach (var (t, p) in new[] { ("PPA 1 dent", 25m), ("PPA dent suppl.", 5m), ("PPA Flexite 1 à 3", 120m), ("PPA Flexite 4 à 6", 150m), ("PPA Flexite 7 à 9", 180m), ("PPA Flexite Total", 220m), ("Stilitte", 150m), ("Stilitte dent suppl.", 10m), ("CIV Céramique", 45m) })
            _lab.SetPrice(null, _lab.FindType(t)!, p);
        _lab.AssignBook(2026, 1, _d.Id);
    }
    public void Dispose() => _lab.Dispose();
    Line New() => _lab.AddNext(_d.Id, 2026, 1).Line!;

    [Theory]
    [InlineData(PpaKind.Resine, 1, 0, 25)] [InlineData(PpaKind.Resine, 8, 0, 60)] [InlineData(PpaKind.Resine, 8, 9, 125)]
    [InlineData(PpaKind.Flexite, 3, 0, 120)] [InlineData(PpaKind.Flexite, 4, 0, 150)] [InlineData(PpaKind.Flexite, 0, 10, 220)]
    [InlineData(PpaKind.Stilitte, 9, 0, 240)] [InlineData(PpaKind.Stilitte, 0, 11, 260)]
    public void Price_depends_on_teeth_arch_and_material(PpaKind k, int up, int low, int price) => Assert.Equal(price, _lab.PpaPrice(_d.Id, k, up, low).Price);

    [Fact]
    public void Doctor_prices_and_flexite_per_tooth()
    {
        _lab.SetPrice(_d, _lab.FindType("PPA dent suppl.")!, 7);
        Assert.Equal(25 + 3 * 7, _lab.PpaPrice(_d.Id, PpaKind.Resine, 4, 0).Price);
        _lab.SetPrice(_d, _lab.AddType("PPA Flexite base", null)!, 100);
        Assert.Equal((null, "PPA Flexite dent suppl."), (_lab.PpaPrice(_d.Id, PpaKind.Flexite, 4, 0).Price, _lab.PpaPrice(_d.Id, PpaKind.Flexite, 4, 0).Missing));
        _lab.SetPrice(_d, _lab.AddType("chaque dent", null)!, 10);   // ancien nom
        Assert.Equal(140, _lab.PpaPrice(_d.Id, PpaKind.Flexite, 4, 0).Price);
    }

    [Theory]
    [InlineData("ppa", PpaKind.Resine, 0, 0)] [InlineData("PPA 4 dents", PpaKind.Resine, 4, 0)] [InlineData("PPA < 6 dents", PpaKind.Resine, 0, 6)]
    [InlineData("PPA > Flexite 1 dent", PpaKind.Flexite, 1, 0)] [InlineData("Ppa 4 dents flexit", PpaKind.Flexite, 4, 0)] [InlineData("PPA Flexite", PpaKind.Flexite, 0, 0)]
    [InlineData("stellite inf 11 dents", PpaKind.Stilitte, 0, 11)]
    public void Written_ppa_is_understood(string text, PpaKind k, int up, int low)
    {
        Assert.True(Ppa.TryParse(text, out var kind, out var u, out var l));
        Assert.Equal((k, up, low), (kind, u, l));
    }

    [Theory, InlineData("PPA 1 dent + crochet"), InlineData("PPA > et <"), InlineData("Réparation PPA <"), InlineData("PT > + PPA < 6 dents"), InlineData("PPA 40 dents"), InlineData("CCM"), InlineData("")]
    public void Other_text_stays_text(string text) => Assert.False(Ppa.TryParse(text, out _, out _, out _));

    [Fact]
    public void Ppa_is_one_piece_and_writes_only_the_number_of_teeth()
    {
        var l = New();
        _lab.SetTeeth(l, "13-14-15-34", true);
        _lab.SetWork(l, "ppa");
        Assert.Equal((1m, 35m + 25m, "PPA", "> 3 + < 1", "13-14-15-34"), (l.Qty, l.Price, l.Desc, l.TeethText, l.Teeth));
        _lab.SetWork(l, "PPA 8 dents");
        Assert.Equal((1m, 60m, "8 dents", "PPA 8 dents"), (l.Qty, l.Price, l.TeethText, l.FullDesc));
        _lab.SetPpa(l, PpaKind.Flexite, "", 8, 0);
        Assert.Equal((180m, "PPA Flexite 8 dents"), (l.Price, Lab.GroupLines([l]).Single().Desc));
        _lab.SetWork(l, "CIV Céramique");
        Assert.Equal((PpaKind.None, 45m, ""), (l.Ppa, l.Price, l.TeethText));
    }

    [Fact]
    public void Crowns_are_counted_per_tooth()
    {
        var l = New();
        _lab.SetTeeth(l, "13-12-11", Teeth.CountsPerTooth("CIV Céramique"));
        _lab.SetWork(l, "CIV Céramique");
        Assert.Equal((3m, 135m, "13-12-11"), (l.Qty, l.Amount, l.TeethText));
        Assert.All(new[] { "CCM", "CC", "Full Zircone", "Zirconne", "Provisoire", "Facette", "C I V Résine" }, t => Assert.True(Teeth.CountsPerTooth(t)));
        Assert.All(new[] { "PT > et <", "Réparation", "Gouttiere", "PEI", "Adjonction 2 dents" }, t => Assert.False(Teeth.CountsPerTooth(t)));
    }

    [Theory, InlineData("21-11-12", "12-11-21"), InlineData("13 à 23", "13-12-11-21-22-23"), InlineData("33à 43", "43-42-41-31-32-33"), InlineData("11-21 à 25", "11-21-22-23-24-25"), InlineData("", "")]
    public void Teeth_are_read_and_sorted(string text, string expected) { Assert.True(Teeth.TryParse(text, out var t)); Assert.Equal(expected, Teeth.Format(t)); }

    [Theory, InlineData("A2"), InlineData("19"), InlineData("21-2-23"), InlineData("13 à 33")]
    public void Not_teeth(string text) => Assert.False(Teeth.TryParse(text, out _));

    [Fact]
    public void Client_name_of_second_invoice()
    {
        var v = new Vente(_d.Id, 2026, 1, 1, new(2026, 1, 31));
        Assert.Equal("Dr Docteur A", _lab.ClientName(v));
        _lab.SaveVente(v with { Client = "Docteur passager" });
        Assert.Equal("Docteur passager", _lab.ClientName(_lab.FindVente(_d.Id, 2026, 1)!));
    }

    [Fact]
    public void Old_file_gets_new_columns_and_keeps_its_data()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".db");
        try
        {
            using (var c = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                c.Open();
                using var k = c.CreateCommand();
                k.CommandText = """
                    CREATE TABLE doctors(id INTEGER PRIMARY KEY, name TEXT NOT NULL, city TEXT NOT NULL DEFAULT '', place TEXT NOT NULL DEFAULT '');
                    CREATE TABLE lines(id INTEGER PRIMARY KEY, doctor_id INTEGER NOT NULL REFERENCES doctors(id), year INTEGER NOT NULL, month INTEGER NOT NULL, book_year INTEGER NOT NULL, num INTEGER, sf TEXT, date TEXT,
                        qty TEXT, descr TEXT NOT NULL DEFAULT '', teeth TEXT NOT NULL DEFAULT '', shade TEXT NOT NULL DEFAULT '', price TEXT, cancelled INTEGER NOT NULL DEFAULT 0, picked INTEGER NOT NULL DEFAULT 0, pos REAL NOT NULL);
                    CREATE TABLE ventes(doctor_id INTEGER NOT NULL, year INTEGER NOT NULL, month INTEGER NOT NULL, num INTEGER NOT NULL, date TEXT NOT NULL, PRIMARY KEY(doctor_id, year, month));
                    INSERT INTO doctors(id, name) VALUES(1, 'Docteur A');
                    INSERT INTO lines(id, doctor_id, year, month, book_year, num, qty, descr, price, pos) VALUES(1, 1, 2026, 1, 2026, 7, '1', 'PPA 3 dents', '35', 1);
                    INSERT INTO ventes VALUES(1, 2026, 1, 4, '2026-01-31');
                    """;
                k.ExecuteNonQuery();
            }
            for (int i = 0; i < 2; i++)
            {
                using var lab = new Lab(path, 2026);
                var l = lab.Lines.Single();
                if (i == 0) { Assert.Equal((35m, "PPA 3 dents", 4), (l.Amount, l.FullDesc, lab.FindVente(1, 2026, 1)!.Num)); lab.SetPpa(l, PpaKind.Resine, "11", 0, 0); lab.Doctors[0].Phone = "20"; lab.SaveDoctor(lab.Doctors[0]); }
                else Assert.Equal((PpaKind.Resine, "1 dent", "11", "20"), (l.Ppa, l.TeethText, l.Teeth, lab.Doctors[0].Phone));
            }
        }
        finally { File.Delete(path); }
    }

    // ------------------------------------------------------------ Excel
    static MemoryStream Workbook(Action<IXLWorksheet> fill, string stamp = "Tunis le 31/03/2026", string sheet = "ALPHA Mariem Tunis 2026")
    {
        using var wb = new XLWorkbook();
        var w = wb.AddWorksheet(sheet);
        w.Cell(10, 2).Value = "Docteur:"; w.Cell(10, 5).Value = "Mariam ALPHA"; w.Cell(11, 8).Value = stamp;
        string[] h = ["Date", "N°", "Qte", "description", "designation", "teinte", "P U", "P T"];
        for (int i = 0; i < 8; i++) w.Cell(13, 2 + i).Value = h[i];
        fill(w);
        var p = wb.AddWorksheet("Dr2026");
        p.Cell(1, 6).Value = "ALPHA Mariam"; p.Cell(2, 6).Value = "Désignation"; p.Cell(3, 6).Value = "C C M"; p.Cell(3, 7).Value = 70; p.Cell(4, 6).Value = "Stilitte Ch dent +"; p.Cell(4, 7).Value = 10;
        var m = new MemoryStream();
        wb.SaveAs(m); m.Position = 0;
        return m;
    }
    static void Put(IXLWorksheet w, int r, params object?[] v) { for (int i = 0; i < v.Length; i++) if (v[i] != null) w.Cell(r, 2 + i).Value = XLCellValue.FromObject(v[i]); }

    [Fact]
    public void Import_adds_what_is_missing_and_never_twice()
    {
        void Fill(IXLWorksheet w)
        {
            Put(w, 14, new DateTime(2026, 3, 5), 101, 2, "CCM", "11-12", "A2", 70, 140);
            Put(w, 15, "3*2026", 102, 1, "Annulé");
            Put(w, 16, null, "SF01", 1, "Réparation", null, null, 25, 25);
            Put(w, 17, null, 103);
            Put(w, 18, null, null, null, "CC", null, null, null, 0);     // modèle vidé
            Put(w, 20, null, null, null, null, null, null, "Total", 165);
            Put(w, 21, null, null, null, null, null, null, "Reste 2/26", 100);
            Put(w, 22, null, null, null, null, null, null, "Av 3/26", 40);
        }
        var book = ExcelImport.Read(Workbook(Fill));
        var plan = _lab.PlanImport(book);
        Assert.Equal((4, 1), (plan.Added, plan.DoctorsAdded));
        _lab.ApplyImport(plan);
        var d = _lab.Doctors.Single(x => x.Name == "ALPHA Mariam");
        Assert.Equal((165m, 225m, 70m), (_lab.MonthTotal(d.Id, 2026, 3), _lab.Balance(d.Id, 2026, 3).Due, d.Prices[_lab.FindType("CCM")!.Id]));
        Assert.Null(_lab.FindType("Stilitte Ch dent +"));            // même tarif que « Stilitte dent suppl. »
        Assert.Equal(d.Id, _lab.BookOwner(2026, 101));
        Assert.Equal(103, Assert.Single(_lab.Held(d.Id)).Num);
        Assert.True(_lab.PlanImport(book).Empty);

        // un prix changé dans le programme reste ; une fiche en attente est remplie
        _lab.SetPrice(d, _lab.FindType("CCM")!, 80);
        plan = _lab.PlanImport(ExcelImport.Read(Workbook(w => { Fill(w); Put(w, 17, null, 103, 1, "CCM", null, null, 70, 70); })));
        Assert.Equal((0, 1), (plan.Added, plan.Filled));
        _lab.ApplyImport(plan);
        Assert.Equal((235m, 80m), (_lab.MonthTotal(d.Id, 2026, 3), d.Prices[_lab.FindType("CCM")!.Id]));
        Assert.Empty(_lab.Held(d.Id));
    }

    [Fact]
    public void Exported_invoice_can_be_read_again()
    {
        var a = New(); _lab.SetTeeth(a, "11-21", true); _lab.SetWork(a, "CIV Céramique"); a.Shade = "A2"; a.Date = new(2026, 1, 4); a.Picked = true; _lab.Save(a);
        var b = New(); _lab.SetWork(b, "PPA 8 dents"); b.Picked = true; _lab.Save(b);
        var c = New(); _lab.SetWork(c, "CIV Céramique"); _lab.SetCancelled(c, true);
        _lab.SetAvances(_d.Id, 2026, 1, [new("1/26", 50)]);
        using var full = new MemoryStream();
        ExcelExport.Full(_lab, _d.Id, 2026, 1, null, full);
        var block = ExcelImport.Read(full).Blocks.Single();
        Assert.Equal(("Docteur A", 2026, 1, 150m, 150m), (block.DoctorName, block.Year, block.Month, block.Sum, block.Total!.Value));
        Assert.Equal((1, 2m, "CIV Céramique", "11-21", "A2", 45m), (block.Rows[0].Num!.Value, block.Rows[0].Qty!.Value, block.Rows[0].Desc, block.Rows[0].Teeth, block.Rows[0].Shade, block.Rows[0].Price!.Value));
        Assert.Equal(("PPA", "8 dents", true), (block.Rows[1].Desc, block.Rows[1].Teeth, block.Rows[2].Cancelled));

        using var second = new MemoryStream();
        ExcelExport.Second(_lab, new Vente(_d.Id, 2026, 1, 3, new(2026, 1, 31), "Docteur passager"), null, second);
        using var wb = new XLWorkbook(second);
        var w = wb.Worksheet(1);
        Assert.Equal("Client : Docteur passager", w.Cell(9, 4).GetString());
        Assert.Equal("PPA 8 dents", w.Cell(13, 3).GetString());
        var total = w.CellsUsed(x => x.Address.ColumnNumber == 4 && x.GetString() == "Total").Single();
        Assert.Equal(151, total.CellRight().CachedValue.GetNumber());
    }
}
