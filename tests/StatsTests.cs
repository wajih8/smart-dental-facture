using SmartDental.Core;

namespace Tests;

public sealed class StatsTests : IDisposable
{
    readonly Lab _lab = new(":memory:", 2027);
    readonly Doctor _a, _b;
    public StatsTests()
    {
        Seed.Defaults(_lab);
        (_a, _b) = (_lab.AddDoctor("Docteur A"), _lab.AddDoctor("Docteur B"));
        _lab.SetPrice(null, _lab.FindType("CCM")!, 65);
    }
    public void Dispose() => _lab.Dispose();
    Line Put(Doctor d, int y, int m, string desc, decimal qty, decimal price)
    {
        var l = _lab.AddWithoutFiche(d.Id, y, m);
        (l.Desc, l.Qty, l.Price) = (desc, qty, price);
        _lab.Save(l);
        return l;
    }

    [Fact]
    public void Totals_by_month_doctor_and_work()
    {
        Put(_a, 2026, 1, "CCM", 2, 70); Put(_a, 2026, 1, "CIV Céramique", 1, 45); Put(_a, 2026, 3, "ccm", 1, 65);
        Put(_b, 2026, 3, "PPA < 6 dents", 1, 50); Put(_b, 2025, 12, "CC", 4, 25);
        _lab.SetCancelled(Put(_b, 2026, 3, "CCM", 9, 70), true);
        _lab.SetAvances(_a.Id, 2026, 1, [new("1/26", 30)]);

        var y = _lab.Stats(2026);
        Assert.Equal((300m, 150m, 4, 30m, 100m), (y.Total, y.Average, y.Fiches, y.Paid, y.Before));
        Assert.Equal((185m, 0m, 115m), (y.Months[0], y.Months[1], y.Months[2]));
        Assert.Equal(["Docteur A", "Docteur B"], y.Doctors.Select(d => d.Doctor.Name));
        Assert.Equal(new WorkStat("CCM", 3, 205, 68.3m, 65, 70), y.Works[0]);
        Assert.Equal(new PriceGap(_a, "CCM", 65, 70, 1), Assert.Single(y.Gaps));
        Assert.Equal(y.Total, y.Works.Sum(w => w.Total));
        Assert.Equal(y.Total, y.Doctors.Sum(d => d.Total));

        var ccm = y.Counts.Single(c => c.Name == "CCM");             // la ligne annulée (9) ne compte pas
        Assert.Equal((2m, 0m, 1m, 3m), (ccm.Months[0], ccm.Months[1], ccm.Months[2], ccm.Total));
        Assert.Equal(1, y.Counts.Single(c => c.Name == "PPA").Total); // une PPA de 6 dents est une pièce
        Assert.Equal(["CCM", "CIV"], _lab.Stats(2026, 3, _a.Id).Counts.Select(c => c.Name));

        var march = _lab.Stats(2026, 3, _a.Id);
        Assert.Equal((65m, 0m, 1), (march.Total, march.Before, march.Fiches));
        Assert.Equal(185, march.Months[0]);                          // le graphique garde toute l'année
        Assert.Equal(100, _lab.Stats(2026, 1).Before);               // janvier se compare à décembre
        Assert.Equal(2026, _lab.LastBusyYear);
        Assert.Equal(0, _lab.Stats(2027).Total);
    }

    [Theory]
    [InlineData("PPA > 3 dents", "PPA")] [InlineData("PPA 1 dent + crochet", "PPA")] [InlineData("Flexit 6 dents", "PPA Flexite")] [InlineData("stellite inf 11 dents", "Stilitte")]
    [InlineData("full Zirconne", "Zircone")] [InlineData("CCC Zirconne", "Zircone")] [InlineData("CIV  Céramique", "CIV")] [InlineData("CCM Implent", "CCM")] [InlineData("CC", "CC")]
    [InlineData("PT > et < + PEI", "PT")] [InlineData("PT > + PPA < 6 dents", WorkFamily.Mixed)] [InlineData("Réparation PPA <", "Réparation")] [InlineData("PPA 1 dent + Réparation", WorkFamily.Mixed)]
    [InlineData("Implan", "Implant")] [InlineData("jaket", "Jaquette")] [InlineData("Maquette", WorkFamily.Other)]
    public void Works_are_grouped(string desc, string family) => Assert.Equal(family, WorkFamily.Of(desc));
}
