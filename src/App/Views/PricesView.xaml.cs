using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SmartDental.Core;

namespace SmartDental.App.Views;

public partial class PricesView : UserControl
{
    sealed record WhoVm(Doctor? Doctor, string Name);

    public sealed class PriceVm(WorkType type, Doctor? doctor) : INotifyPropertyChanged
    {
        public WorkType Type => type;
        public string Name => type.Name;
        public event PropertyChangedEventHandler? PropertyChanged;
        decimal? Own => doctor == null ? type.Price : doctor.Prices.TryGetValue(type.Id, out var p) ? p : null;
        public string Price
        {
            get => Text.Number(Own);
            set
            {
                if (value.Trim() == Price) return;
                if (Text.TryAmount(value, out var v) && v is null or >= 0) App.Lab.SetPrice(doctor, type, v);
                else MainWindow.Current.Toast($"« {value} » n'est pas un prix.");
                PropertyChanged?.Invoke(this, new(null));
            }
        }
        public string Note => doctor != null && Own == null ? (type.Price is { } g ? $"tarif général : {Text.Money(g)}" : "pas de prix") : "";
        public Visibility RemoveVisibility => doctor == null ? Visibility.Visible : Visibility.Collapsed;
    }

    Doctor? Selected => (Who.SelectedItem as WhoVm)?.Doctor;

    public PricesView()
    {
        InitializeComponent();
        Who.ItemsSource = App.Lab.Doctors.OrderBy(d => Text.Norm(d.Name)).Select(d => new WhoVm(d, d.Name)).Prepend(new WhoVm(null, "Tarif général")).ToList();
        Who.SelectedIndex = 0;
    }

    void Who_Changed(object s, SelectionChangedEventArgs e) => Fill();
    void Fill()
    {
        var d = Selected;
        WhoTitle.Text = d == null ? "Tarif général" : "Dr " + d.Name;
        WhoHint.Text = d == null ? "Utilisé pour les docteurs qui n'ont pas leur propre prix." : "Laissez vide pour utiliser le tarif général.";
        List.ItemsSource = App.Lab.Types.Select(t => new PriceVm(t, d)).ToList();
    }

    void Price_Key(object s, KeyEventArgs e) { if (e.Key == Key.Enter) ((TextBox)s).MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)); }
    void New_Key(object s, KeyEventArgs e) { if (e.Key == Key.Enter) Add_Click(s, e); }

    void Add_Click(object s, RoutedEventArgs e)
    {
        var toast = MainWindow.Current.Toast;
        if (NewName.Text.Trim() == "") { NewName.Focus(); return; }
        if (!Text.TryAmount(NewPrice.Text, out var price) || price < 0) { toast("Ce prix n'est pas compris."); NewPrice.Focus(); return; }
        // ajouté depuis un docteur : le prix écrit est le sien, le tarif général reste vide
        var t = App.Lab.AddType(NewName.Text, Selected == null ? price : null);
        if (t == null) { toast($"« {NewName.Text.Trim()} » existe déjà."); return; }
        if (Selected != null) App.Lab.SetPrice(Selected, t, price);
        toast($"« {t.Name} » ajouté.");
        NewName.Text = NewPrice.Text = "";
        Fill();
        NewName.Focus();
    }

    void Remove_Click(object s, RoutedEventArgs e)
    {
        var t = ((PriceVm)((FrameworkElement)s).DataContext).Type;
        if (!Ask.Confirm("Enlever ce travail ?", $"« {t.Name} » sera enlevé des tarifs de tous les docteurs. Les factures déjà écrites ne changent pas.", "Enlever")) return;
        App.Lab.RemoveType(t);
        Fill();
    }
}
