namespace SmartDental.Core;

public sealed class Doctor
{
    public long Id { get; init; }
    public string Name { get; set; } = "";
    public string City { get; set; } = "";
    /// <summary>Ville écrite devant la date sur la facture (« Zaghouan le 31/01/2026 »).</summary>
    public string Place { get; set; } = "";
    public string Phone { get; set; } = "";
    public Dictionary<long, decimal> Prices { get; } = new();
}

public sealed class WorkType
{
    public long Id { get; init; }
    public string Name { get; set; } = "";
    public decimal? Price { get; set; }
}

/// <summary>Une ligne d'un mois. Plusieurs lignes peuvent porter le même numéro de fiche.</summary>
public sealed class Line
{
    public long Id { get; set; }
    public long DoctorId { get; init; }
    public int Year { get; init; }
    public int Month { get; init; }
    /// <summary>Année du carnet : différente de Year si une fiche de l'an dernier arrive en retard.</summary>
    public int BookYear { get; set; }
    public int? Num { get; set; }
    public string? Sf { get; set; }
    public DateTime? Date { get; set; }
    public decimal? Qty { get; set; }
    public string Desc { get; set; } = "";
    public string Teeth { get; set; } = "";
    public string Shade { get; set; } = "";
    public decimal? Price { get; set; }
    /// <summary>Matière si le travail est une PPA. Teeth garde alors les numéros, mais on écrit seulement le nombre.</summary>
    public PpaKind Ppa { get; set; }
    public int PpaUp { get; set; }
    public int PpaLow { get; set; }
    public bool Cancelled { get; set; }
    /// <summary>Choisie avec « + » pour la facture secondaire.</summary>
    public bool Picked { get; set; }
    public double Pos { get; set; }

    /// <summary>La fiche est arrivée (un travail est écrit) ou elle a été déchirée.</summary>
    public bool IsDone => Cancelled || !string.IsNullOrWhiteSpace(Desc);
    public decimal Amount => Cancelled || !IsDone ? 0 : Math.Round((Qty ?? 0) * (Price ?? 0), 3);
    public int Period => Year * 12 + Month;
    /// <summary>Ce qui est écrit dans la colonne des dents : les numéros, ou « 8 dents » pour une PPA.</summary>
    public string TeethText => Ppa == PpaKind.None ? Teeth : Core.Ppa.CountText(PpaUp, PpaLow, false);
    /// <summary>Le travail sans la colonne des dents : « PPA 8 dents ».</summary>
    public string FullDesc => Ppa == PpaKind.None ? Desc.Trim() : $"{Desc} {Core.Ppa.CountText(PpaUp, PpaLow)}".Trim();
}

public sealed record Avance(string Label, decimal Amount);
/// <summary>Deuxième facture. Client vide : le nom du docteur ; sinon « Docteur passager » ou un autre nom.</summary>
public sealed record Vente(long DoctorId, int Year, int Month, int Num, DateTime Date, string Client = "");
public sealed record Group(string Desc, decimal Qty, decimal Price, decimal Amount);
public sealed record Balance(decimal Total, decimal Reste, IReadOnlyList<Avance> Avances, decimal Paid, decimal Due)
{
    public bool IsPlain => Reste == 0 && Avances.Count == 0;
}

public enum BookState
{
    Free,      // personne ne l'a
    Mine,      // à ce docteur, encore des pages
    Late,      // dernière page utilisée, mais des fiches ne sont pas arrivées
    Complete,  // tout est rempli
    Other,     // à un autre docteur
}

public sealed record Book(int Year, int Start, long? Owner, int Used, int? Last, IReadOnlyList<int> Held, BookState State)
{
    public int End => Start + Lab.Pages - 1;
    public bool Ended => Last == End;
    public int? Next => Ended ? null : (Last ?? Start - 1) + 1;
    public string Label => $"{Start} – {End}";
}

/// <summary>Fiche utilisée par le docteur mais jamais arrivée au laboratoire.</summary>
public sealed record HeldPage(int Num, int BookYear, long DoctorId, int Year, int Month);

public enum AddResult { Added, NeedBook, NeedHeld }
public enum NumberCheck { Ok, Invalid, OtherDoctor, AlreadyUsed, FreeBook }
