using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using SmartDental.Core;

namespace SmartDental.App.Views;

/// <summary>Une ligne à l'écran. Chaque champ validé est tout de suite écrit dans SQLite.</summary>
public sealed class RowVm(Line line, MonthView view) : INotifyPropertyChanged
{
    public Line Line { get; } = line;
    public IReadOnlyList<TypeItem> Types => view.TypeItems;
    readonly (int Year, int Month)? _elsewhere = App.Lab.ReceivedElsewhere(line);
    public event PropertyChangedEventHandler? PropertyChanged;
    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));

    void Saved() { App.Lab.Save(Line); Refresh(); view.RefreshTotals(); }
    void Bad(string message) { MainWindow.Current.Toast(message); Refresh(); }

    public string Date
    {
        get => Line.Date?.ToString("dd/MM/yy", Text.Fr) ?? "";
        set
        {
            if (value.Trim() == Date) return;
            if (!Text.TryDate(value, Line.Year, Line.Month, out var d)) { Bad($"« {value} » n'est pas une date. Exemple : 5 ou 5/{Line.Month}."); return; }
            Line.Date = d; Saved();
        }
    }
    public string Num
    {
        get => Line.Num?.ToString() ?? Line.Sf ?? "";
        set { if (value.Trim() != Num) view.ChangeNumber(this, value.Trim()); }
    }
    public string Qty
    {
        get => Text.Number(Line.Qty);
        set
        {
            if (value.Trim() == Qty) return;
            if (!Text.TryAmount(value, out var v) || v < 0) { Bad($"« {value} » n'est pas une quantité."); return; }
            Line.Qty = v; Saved();
        }
    }
    public string Desc
    {
        get => Line.Desc;
        set
        {
            value = (value ?? "").Trim();
            if (value == Line.Desc) return;
            App.Lab.SetWork(Line, value);
            Saved();
            view.RefreshBook();
        }
    }
    bool NeedsTeeth => Line.Ppa != PpaKind.None && Line.TeethText == "";
    public string TeethText => NeedsTeeth ? "Combien ?" : Line.TeethText;
    public Brush TeethBrush => Res(NeedsTeeth ? "Warn" : "Ink");
    public string? TeethTip => Line.Ppa != PpaKind.None && Line.Teeth != "" ? Line.Teeth : Line.TeethText.Length > 14 ? Line.TeethText : null;
    public string Shade => Line.Shade;
    public void EditTeeth() { if (TeethDialog.Edit(Line)) { Saved(); view.RefreshBook(); } }
    public void SetShade(string value) { Line.Shade = value; Saved(); }
    public string Price
    {
        get => Text.Number(Line.Price);
        set
        {
            if (value.Trim() == Price) return;
            if (!Text.TryAmount(value, out var v)) { Bad($"« {value} » n'est pas un prix. Exemples : 45 ou 70*2+10."); return; }
            Line.Price = v; Saved();
        }
    }
    public bool Picked { get => Line.Picked; set { Line.Picked = value; Saved(); } }

    bool Held => !Line.IsDone;
    public bool Editable => !Line.Cancelled && _elsewhere == null;
    public bool CanPick => Line.IsDone && !Line.Cancelled;
    public string AmountText => Line.Cancelled ? "Annulé" : _elsewhere is { } e ? $"Reçue {e.Month:00}/{e.Year}" : Held ? "En attente" : Line.Price == null ? "Prix ?" : Text.Money(Line.Amount);
    static Brush Res(string key) => (Brush)Application.Current.FindResource(key);
    public Brush AmountBrush => Res(Line.Cancelled ? "Danger" : _elsewhere != null ? "Muted" : Held || Line.Price == null ? "Warn" : "Ink");
    public Brush RowBrush => Res(Line.Cancelled ? "DangerSoft" : _elsewhere != null ? "Bg" : Held ? "WarnSoft" : "Card");
    public string CancelTip => Line.Cancelled ? "Enlever « Annulé »" : "Fiche déchirée : mettre « Annulé »";
    public string CancelIcon => Line.Cancelled ? "\uE7A7" : "\uE711";
}
