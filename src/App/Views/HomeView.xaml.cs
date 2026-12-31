using System.Windows;
using System.Windows.Controls;
using SmartDental.Core;

namespace SmartDental.App.Views;

public partial class HomeView : UserControl
{
    sealed record Card(long Id, string Name, string City, string Initials, string Total, string Held, Visibility HeldVisibility);

    public HomeView()
    {
        InitializeComponent();
        Fill();
    }

    void Fill()
    {
        var q = Text.Norm(Search.Text);
        int year = DateTime.Today.Year;
        Cards.ItemsSource = App.Lab.Doctors.Where(d => Text.Norm($"{d.Name} {d.City} {d.Phone}").Contains(q)).OrderBy(d => Text.Norm(d.Name)).Select(d =>
        {
            int held = App.Lab.Held(d.Id).Count;
            var initials = string.Concat(d.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: > 0 } p ? (p.Length > 1 ? $"{p[0][0]}{p[^1][0]}" : $"{p[0][0]}") : "?").ToUpperInvariant();
            return new Card(d.Id, d.Name, string.Join(" · ", new[] { d.City, d.Phone }.Where(x => x != "")), initials, $"{year} : {Text.Money(App.Lab.YearTotal(d.Id, year))} DT", $"{held} en attente", held > 0 ? Visibility.Visible : Visibility.Collapsed);
        }).ToList();
        Hint.Visibility = Search.Text == "" ? Visibility.Visible : Visibility.Collapsed;
    }

    static long IdOf(object s) => ((Card)((FrameworkElement)s).DataContext).Id;
    void Search_Changed(object s, TextChangedEventArgs e) => Fill();
    void Card_Click(object s, RoutedEventArgs e) => MainWindow.Current.ShowDoctor(IdOf(s));
    void Edit_Click(object s, RoutedEventArgs e) { if (DoctorDialog.Edit(App.Lab.Doctor(IdOf(s)))) Fill(); }
    void Add_Click(object s, RoutedEventArgs e) { if (DoctorDialog.Edit(null)) Fill(); }
}
