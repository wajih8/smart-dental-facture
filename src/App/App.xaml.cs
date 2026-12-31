using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Markup;
using SmartDental.Core;

namespace SmartDental.App;

public partial class App : Application
{
    public static Lab Lab { get; private set; } = null!;
    public static string DataDir { get; private set; } = "";
    static Mutex? _single;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        QuestPDF.Settings.UseSystemFonts = true; // Segoe UI est dans tous les Windows
        QuestPDF.Settings.ThrowOnMissingFontFamilies = false;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(XmlLanguage.GetLanguage("fr-FR")));
        DispatcherUnhandledException += (_, x) =>
        {
            Log(x.Exception);
            MessageBox.Show("Une erreur est arrivée :\n\n" + x.Exception.Message + "\n\nVos données déjà écrites sont enregistrées.", "Smart Dental Facture", MessageBoxButton.OK, MessageBoxImage.Warning);
            x.Handled = true;
        };

        DataDir = Environment.GetEnvironmentVariable("SDF_DATA") is { Length: > 0 } dir ? dir
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Smart Dental Facture");
        _single = new Mutex(true, "SmartDentalFacture-" + Text.Norm(DataDir).Replace('\\', '_').Replace(':', '_'), out var first);
        if (!first)
        {
            MessageBox.Show("Smart Dental Facture est déjà ouvert.", "Smart Dental Facture");
            Shutdown();
            return;
        }
        try
        {
            Directory.CreateDirectory(DataDir);
            var path = Path.Combine(DataDir, "facture.db");
            Lab = new Lab(path, DateTime.Today.Year);
            if (Lab.Setting("ready") == "")
            {
                Lab.InTransaction(() =>
                {
                    using var seed = Assembly.GetExecutingAssembly().GetManifestResourceStream("seed.json");
                    if (seed != null) Seed.Load(Lab, seed); else Seed.Defaults(Lab);
                    Lab.SetSetting("ready", "1");
                });
            }
            DailyBackup();
        }
        catch (Exception x)
        {
            Log(x);
            MessageBox.Show("Impossible d'ouvrir les données :\n" + DataDir + "\n\n" + x.Message, "Smart Dental Facture", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }
        new MainWindow().Show();
    }

    /// <summary>Une copie par jour, les 30 dernières sont gardées.</summary>
    static void DailyBackup()
    {
        try
        {
            var dir = Directory.CreateDirectory(Path.Combine(DataDir, "Sauvegardes"));
            var file = Path.Combine(dir.FullName, $"facture-{DateTime.Today:yyyy-MM-dd}.db");
            if (!File.Exists(file)) Lab.Backup(file);
            foreach (var old in dir.GetFiles("facture-????-??-??.db").OrderByDescending(f => f.Name).Skip(30)) old.Delete();
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { Log(x); }
    }

    public static void Log(Exception x)
    {
        try { File.AppendAllText(Path.Combine(DataDir, "erreurs.log"), $"{DateTime.Now:s} {x}\n\n"); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    protected override void OnExit(ExitEventArgs e) { Lab?.Dispose(); base.OnExit(e); }
}
