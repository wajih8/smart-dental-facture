using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SmartDental.Core;

namespace SmartDental.App.Views;

public partial class DoctorView : UserControl
{
    sealed record MonthCard(int Month, string Name, string Total, string Held, Brush Border);
    readonly long _id;
    int Year => (int)Years.Value;

    public DoctorView(long id, int? year)
    {
        _id = id;
        InitializeComponent();
        var d = App.Lab.Doctor(id);
        Title.Text = "Dr " + d.Name + (d.City == "" ? "" : " · " + d.City);
        Phone.Text = d.Phone == "" ? "" : "Tél. " + d.Phone;
        SetRange(year ?? Math.Min(DateTime.Today.Year, App.Lab.Years.Max()));
    }

    void SetRange(int year)
    {
        var all = App.Lab.Years;
        Years.Maximum = all.Max();
        Years.Minimum = all.Min();
        Years.Value = year;
        MinYear.Text = all.Min().ToString();
        MaxYear.Text = all.Max().ToString();
        AddYear.Content = $"+  Ajouter {all.Max() + 1}";
        Fill();
    }

    void Fill()
    {
        if (Months == null) return;
        YearText.Text = Year.ToString();
        YearTotal.Text = $"Total {Text.Money(App.Lab.YearTotal(_id, Year))} DT";
        var held = App.Lab.Held(_id);
        Months.ItemsSource = Enumerable.Range(1, 12).Select(m =>
        {
            bool any = App.Lab.MonthLines(_id, Year, m).Count > 0, now = Year == DateTime.Today.Year && m == DateTime.Today.Month;
            int h = held.Count(x => x.Year == Year && x.Month == m);
            return new MonthCard(m, Text.Months[m - 1], any ? Text.Money(App.Lab.MonthTotal(_id, Year, m)) + " DT" : "Vide", h > 0 ? $"{h} en attente" : "", (Brush)FindResource(now ? "Accent" : "Line"));
        }).ToList();
    }

    void Years_Changed(object s, RoutedPropertyChangedEventArgs<double> e) { if (IsInitialized) Fill(); }
    void Back_Click(object s, RoutedEventArgs e) => MainWindow.Current.ShowHome();
    void AddYear_Click(object s, RoutedEventArgs e)
    {
        int y = App.Lab.AddYear();
        SetRange(y);
        MainWindow.Current.Toast($"Année {y} ajoutée. Tous les carnets de {y} sont libres.");
    }
    void Month_Click(object s, RoutedEventArgs e) => MainWindow.Current.ShowMonth(_id, Year, ((MonthCard)((FrameworkElement)s).DataContext).Month);
}
