using SmartDental.Core;

namespace Tests;

public sealed class LabTests : IDisposable
{
    readonly Lab _lab = new(":memory:", 2026);
    readonly Doctor _a, _b;

    public LabTests()
    {
        Seed.Defaults(_lab);
        _a = _lab.AddDoctor("Docteur A");
        _b = _lab.AddDoctor("Docteur B");
    }
    public void Dispose() => _lab.Dispose();

    Line Next(Doctor d, int month, string desc = "", int year = 2026)
    {
        var (res, line) = _lab.AddNext(d.Id, year, month);
        Assert.Equal(AddResult.Added, res);
        line!.Desc = desc; line.Qty = 1; line.Price = 10;
        _lab.Save(line);
        return line;
    }
    void Open(Doctor d, int start, int year = 2026) { Assert.True(_lab.AssignBook(year, start, d.Id)); _lab.SetCurrentBook(d.Id, year, start); }
    BookState State(Doctor d, int start, int year = 2026) => _lab.Books(year, d.Id).First(b => b.Start == start).State;

    [Theory, InlineData(1, 1), InlineData(50, 1), InlineData(51, 51), InlineData(1500, 1451), InlineData(1501, 1501), InlineData(1550, 1501), InlineData(1551, 1551)]
    public void Books_have_50_pages(int num, int start) => Assert.Equal(start, Lab.BookStart(num));

    [Fact]
    public void Without_book_the_program_asks_for_one() => Assert.Equal(AddResult.NeedBook, _lab.AddNext(_a.Id, 2026, 1).Result);

    [Fact]
    public void Numbers_follow_and_book_is_locked_for_others()
    {
        Open(_a, 1501);
        Assert.Equal([1501, 1502, 1503], new[] { Next(_a, 1, "CCM"), Next(_a, 1, "CCM"), Next(_a, 2, "CC") }.Select(l => l.Num!.Value));
        Assert.False(_lab.AssignBook(2026, 1501, _b.Id));
        Assert.Equal(BookState.Other, State(_b, 1501));
        Assert.Equal(BookState.Mine, State(_a, 1501));
        Assert.Equal(BookState.Free, State(_b, 1551));
        Assert.False(_lab.ReleaseBook(2026, 1501));
    }

    [Fact]
    public void Books_restart_every_year()
    {
        Open(_a, 1);
        Next(_a, 1, "CCM");
        Assert.Equal(2027, _lab.AddYear());
        Assert.All(_lab.Books(2027, _b.Id), b => Assert.Equal(BookState.Free, b.State));
        Open(_b, 1, 2027);
        Assert.Equal(1, Next(_b, 1, "CC", 2027).Num);
    }

    /// <summary>Le cas décrit : 1549 manque, 1550 est remplie, 1549 arrive le mois suivant.</summary>
    [Fact]
    public void Late_fiche_reopens_a_finished_book_only_for_that_fiche()
    {
        Open(_a, 1501);
        for (int n = 1501; n <= 1550; n++) Next(_a, 1, n == 1549 ? "" : "CCM");
        Assert.Equal(BookState.Late, State(_a, 1501));
        Assert.Equal(490, _lab.MonthTotal(_a.Id, 2026, 1));
        Assert.Equal(AddResult.NeedHeld, _lab.AddNext(_a.Id, 2026, 2).Result);

        var held = Assert.Single(_lab.Held(_a.Id));
        Assert.Equal((1549, 1), (held.Num, held.Month));

        Open(_a, 1551);
        Assert.Equal(1551, Next(_a, 2, "CC").Num);

        var late = _lab.Receive(held, 2026, 2);
        late.Desc = "Zircone"; late.Qty = 1; late.Price = 150; _lab.Save(late);
        Assert.Empty(_lab.Held(_a.Id));
        Assert.Equal(BookState.Complete, State(_a, 1501));
        Assert.Equal(490, _lab.MonthTotal(_a.Id, 2026, 1));   // janvier ne change pas
        Assert.Equal(160, _lab.MonthTotal(_a.Id, 2026, 2));   // facturée en février
        var empty = _lab.MonthLines(_a.Id, 2026, 1).Single(l => l.Num == 1549);
        Assert.Equal((2026, 2), _lab.ReceivedElsewhere(empty));

        _lab.Remove(late);                                    // effacée par erreur : elle redevient en attente
        Assert.Single(_lab.Held(_a.Id));
        Assert.Equal(BookState.Late, State(_a, 1501));
    }

    [Fact]
    public void Complete_book_asks_for_a_new_one()
    {
        Open(_a, 1);
        for (int i = 0; i < 50; i++) Next(_a, 3, "CC");
        Assert.Equal(AddResult.NeedBook, _lab.AddNext(_a.Id, 2026, 3).Result);
    }

    [Fact]
    public void December_fiche_can_arrive_in_january()
    {
        Open(_a, 1);
        Next(_a, 12);
        _lab.AddYear();
        var l = _lab.Receive(_lab.Held(_a.Id).Single(), 2027, 1);
        l.Desc = "CCM"; l.Qty = 2; l.Price = 70; _lab.Save(l);
        Assert.Equal((2026, 2027), (l.BookYear, l.Year));
        Assert.Equal(140, _lab.MonthTotal(_a.Id, 2027, 1));
        Assert.Equal(BookState.Free, State(_a, 1, 2027));
    }

    [Fact]
    public void Ripped_fiche_costs_nothing_and_is_not_waiting()
    {
        Open(_a, 1);
        var l = Next(_a, 1, "CCM");
        var second = _lab.AddSameFiche(l);
        second.Desc = "Provisoire"; second.Qty = 1; second.Price = 5; _lab.Save(second);
        Assert.Equal(15, _lab.MonthTotal(_a.Id, 2026, 1));
        _lab.SetCancelled(l, true);
        Assert.True(second.Cancelled);
        Assert.Equal(0, _lab.MonthTotal(_a.Id, 2026, 1));
        var blank = Next(_a, 1);
        _lab.CancelHeld(_lab.Held(_a.Id).Single());
        Assert.True(blank.Cancelled);
        Assert.Empty(_lab.Held(_a.Id));
    }

    [Fact]
    public void Typed_numbers_are_checked()
    {
        Open(_a, 1501); Open(_b, 1551);
        var first = Next(_a, 1, "CCM");
        var l = Next(_a, 2, "CC");
        Assert.Equal(NumberCheck.OtherDoctor, _lab.CheckNumber(l, 1560).Check);
        Assert.Equal(NumberCheck.AlreadyUsed, _lab.CheckNumber(l, 1501).Check);
        Assert.Equal(NumberCheck.FreeBook, _lab.CheckNumber(l, 1601).Check);
        Assert.Equal(NumberCheck.Invalid, _lab.CheckNumber(l, 0).Check);
        Assert.Equal(NumberCheck.Ok, _lab.CheckNumber(l, 1505).Check);
        var skipped = _lab.Skipped(l, 1505);
        Assert.Equal([1502, 1503, 1504], skipped);
        _lab.SetNumber(l, 1505);
        _lab.HoldPages(l, skipped);
        Assert.Equal([1502, 1503, 1504, 1505], _lab.MonthLines(_a.Id, 2026, 2).Select(x => x.Num!.Value));
        Assert.Equal(3, _lab.Held(_a.Id).Count);
        Assert.Equal(1506, Next(_a, 2).Num);
        Assert.Equal(1501, first.Num);
    }

    [Fact]
    public void Prices_general_and_per_doctor()
    {
        var civ = _lab.FindType("civ ceramique")!;
        _lab.SetPrice(null, civ, 45);
        _lab.SetPrice(_a, civ, 90);
        Assert.Equal(90, _lab.PriceFor(_a.Id, civ));
        Assert.Equal(45, _lab.PriceFor(_b.Id, civ));
        Assert.Equal(270, new Line { Desc = "CIV", Qty = 3, Price = 90 }.Amount);
        _lab.SetPrice(_a, civ, null);
        Assert.Equal(45, _lab.PriceFor(_a.Id, civ));
        Assert.Null(_lab.AddType("CIV  CÉRAMIQUE", 1));
    }

    [Fact]
    public void Without_fiche_numbers_and_second_invoice()
    {
        Assert.Equal("SF01", _lab.AddWithoutFiche(_a.Id, 2026, 1).Sf);
        Assert.Equal("SF02", _lab.AddWithoutFiche(_a.Id, 2026, 1).Sf);
        Assert.Equal(1, _lab.NextVenteNum(2026));
        _lab.SaveVente(new Vente(_a.Id, 2026, 1, 1, new(2026, 1, 31)));
        Assert.Equal(2, _lab.NextVenteNum(2026));
        Assert.True(_lab.VenteNumTaken(new Vente(_b.Id, 2026, 1, 1, new(2026, 1, 31))));
        Assert.Equal(1, _lab.NextVenteNum(2027));
    }

    [Fact]
    public void Everything_is_still_there_after_reopening()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".db");
        try
        {
            using (var lab = new Lab(path, 2026))
            {
                Seed.Defaults(lab);
                var d = lab.AddDoctor("Été", "Zriba", "Zaghouan");
                lab.SetPrice(d, lab.FindType("CCM")!, 70.5m);
                lab.AssignBook(2026, 101, d.Id); lab.SetCurrentBook(d.Id, 2026, 101);
                var l = lab.AddNext(d.Id, 2026, 4, new(2026, 4, 9)).Line!;
                l.Desc = "CCM"; l.Qty = 2; l.Price = 70.5m; l.Picked = true; l.Shade = "2A/130"; lab.Save(l);
                lab.SetReste(d.Id, 2026, 4, 100); lab.SetAvances(d.Id, 2026, 4, [new("4/26", 41)]);
            }
            using (var lab = new Lab(path, 2027))
            {
                var d = lab.Doctors.Single();
                var l = lab.MonthLines(d.Id, 2026, 4).Single();
                Assert.Equal((101, 141m, true, "2A/130", new DateTime(2026, 4, 9)), (l.Num!.Value, l.Amount, l.Picked, l.Shade, l.Date!.Value));
                Assert.Equal(200, lab.Balance(d.Id, 2026, 4).Due);
                Assert.Equal(102, lab.CurrentBook(d.Id, 2026)!.Next);
                Assert.Equal(2027, lab.Years.Max());
            }
        }
        finally { File.Delete(path); }
    }
}
