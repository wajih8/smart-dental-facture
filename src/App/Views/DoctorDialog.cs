using System.Windows;
using SmartDental.Core;

namespace SmartDental.App.Views;

public static class DoctorDialog
{
    public static bool Edit(Doctor? d)
    {
        var a = new Ask(d == null ? "Nouveau docteur" : "Modifier le docteur");
        var name = a.AddField("Nom et prénom", d?.Name ?? "");
        var phone = a.AddField("Téléphone", d?.Phone ?? "");
        var city = a.AddField("Ville du cabinet", d?.City ?? "");
        var place = a.AddField("Lieu écrit devant la date sur la facture (ex. Zaghouan)", d?.Place ?? "Zaghouan");
        if (d != null) a.AddButton("Supprimer", 2).Foreground = (System.Windows.Media.Brush)a.FindResource("Danger");
        a.AddButton("Annuler", 0);
        a.AddButton("Enregistrer", 1, true, () => name.Text.Trim() != "" || !name.Focus());
        a.Loaded += (_, _) => name.Focus();
        switch (a.Run())
        {
            case 1 when d == null:
                App.Lab.AddDoctor(name.Text, city.Text, place.Text, phone.Text);
                return true;
            case 1:
                (d!.Name, d.City, d.Place, d.Phone) = (name.Text.Trim(), city.Text.Trim(), place.Text.Trim(), phone.Text.Trim());
                App.Lab.SaveDoctor(d);
                return true;
            case 2 when App.Lab.Lines.Any(l => l.DoctorId == d!.Id):
                Ask.Tell("Suppression impossible", $"Dr {d!.Name} a déjà des fiches. Ses factures doivent rester dans le programme.");
                return false;
            case 2 when Ask.Confirm("Supprimer ce docteur ?", $"Dr {d!.Name} et ses prix seront supprimés définitivement.", "Supprimer"):
                return App.Lab.RemoveDoctor(d);
            default: return false;
        }
    }
}
