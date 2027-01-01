using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SmartDental.App.Views;

namespace SmartDental.App;

public partial class MainWindow : Window
{
    readonly DispatcherTimer _toast = new() { Interval = TimeSpan.FromSeconds(4.5) };
    public static MainWindow Current => (MainWindow)Application.Current.MainWindow;

    public MainWindow()
    {
        InitializeComponent();
        Application.Current.MainWindow = this;
        _toast.Tick += (_, _) => { _toast.Stop(); ToastBox.Visibility = Visibility.Collapsed; };
        UpdateStockAlert();
        ShowHome();
        if (SystemParameters.WorkArea.Width < 1400) WindowState = WindowState.Maximized;
    }

    void Show(UserControl view, RadioButton tab)
    {
        CommitFocus();
        tab.IsChecked = true;
        Host.Content = view;
    }

    /// <summary>Le champ en cours d'écriture est enregistré avant de changer d'écran.</summary>
    public void CommitFocus() => TabHome.Focus();

    public void ShowHome() => Show(new HomeView(), TabHome);
    public void ShowDoctor(long id, int? year = null) => Show(new DoctorView(id, year), TabHome);
    public void ShowMonth(long id, int year, int month) => Show(new MonthView(id, year, month), TabHome);

    void Home_Click(object s, RoutedEventArgs e) => ShowHome();
    void Stats_Click(object s, RoutedEventArgs e) => Show(new DashboardView(), TabStats);
    void Prices_Click(object s, RoutedEventArgs e) => Show(new PricesView(), TabPrices);
    void Stock_Click(object s, RoutedEventArgs e) => Show(new StockView(), TabStock);
    void Settings_Click(object s, RoutedEventArgs e) => Show(new SettingsView(), TabSettings);

    /// <summary>Le nombre de matières à commander est visible depuis tous les écrans.</summary>
    public void UpdateStockAlert()
    {
        int n = App.Lab.Stock.Needs().Count;
        TabStock.Content = n == 0 ? "Stock" : $"Stock ({n})";
        TabStock.ToolTip = n == 0 ? null : n == 1 ? "1 matière à commander" : $"{n} matières à commander";
    }

    public void Toast(string text)
    {
        ToastText.Text = text;
        ToastBox.Visibility = Visibility.Visible;
        _toast.Stop();
        _toast.Start();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e) { CommitFocus(); base.OnClosing(e); }
}
