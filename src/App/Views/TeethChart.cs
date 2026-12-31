using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using SmartDental.Core;

namespace SmartDental.App.Views;

/// <summary>Les 32 dents vues de dessus, en deux arcades. Cliquer, ou glisser pour en prendre plusieurs.</summary>
public sealed class TeethChart : Canvas
{
    public event Action? Changed;
    readonly Dictionary<int, ToggleButton> _teeth = [];
    bool _silent, _paint;

    const double W = 400, ArchH = 236, Gap = 18, A = 138, B = 178;

    public TeethChart()
    {
        (Width, Height, Background) = (W, ArchH * 2 + Gap, Brushes.Transparent);
        Arch(Teeth.Upper, B + 34, -1);
        Arch(Teeth.Lower, ArchH + Gap + 24, 1);
        Label("Haut", B - 24);
        Label("Bas", ArchH + Gap + 44);
        PreviewMouseLeftButtonUp += (_, _) => _paint = false;
        MouseLeave += (_, _) => _paint = false;
    }

    public IEnumerable<int> Selected => _teeth.Where(t => t.Value.IsChecked == true).Select(t => t.Key);

    public void Select(IEnumerable<int> teeth)
    {
        var set = teeth.ToHashSet();
        _silent = true;
        foreach (var (n, b) in _teeth) b.IsChecked = set.Contains(n);
        _silent = false;
        Changed?.Invoke();
    }

    void Label(string text, double y)
    {
        var t = new TextBlock { Text = text, Width = W, TextAlignment = TextAlignment.Center, Style = (Style)Application.Current.FindResource("Small"), IsHitTestVisible = false };
        SetTop(t, y);
        Children.Add(t);
    }

    // largeur de chaque dent (mm) depuis le milieu : 2 incisives, canine, 2 prémolaires, 3 molaires
    static double Wide(int tooth) => tooth / 10 is 1 or 2 ? new[] { 8.6, 6.9, 7.8, 7.2, 7.0, 10.2, 9.8, 8.8 }[tooth % 10 - 1] : new[] { 6.0, 6.4, 7.4, 7.3, 7.4, 11.0, 10.6, 9.8 }[tooth % 10 - 1];
    static double Deep(int tooth) => (tooth % 10) switch { <= 2 => 7, 3 => 8.6, <= 5 => 9.6, _ => 11 };

    /// <summary>side = -1 : arcade du haut (ouverte vers le bas), 1 : arcade du bas.</summary>
    void Arch(IReadOnlyList<int> teeth, double baseY, int side)
    {
        // longueur de l'arc depuis le milieu, pour poser les dents l'une contre l'autre
        const int N = 2000;
        Point P(double a) => new(W / 2 + A * Math.Sin(a), baseY + side * B * Math.Cos(a));
        var len = new double[N + 1];
        for (int i = 1; i <= N; i++) len[i] = len[i - 1] + (P(Math.PI / 2 * i / N) - P(Math.PI / 2 * (i - 1) / N)).Length;
        double scale = len[N] / Enumerable.Range(1, 8).Sum(i => Wide(teeth[7 + i]));
        double at = 0;
        foreach (int right in teeth.Skip(8))
        {
            double w = Wide(right) * scale, mid = at + w / 2;
            at += w;
            double a = Math.PI / 2 * Array.FindIndex(len, x => x >= mid) / N;
            var p = P(a);
            var normal = new Vector(Math.Sin(a) / A, side * Math.Cos(a) / B);
            normal.Normalize();
            Add(right, p, normal, w, Deep(right) * scale);
            Add(teeth[15 - teeth.ToList().IndexOf(right)], new Point(W - p.X, p.Y), new Vector(-normal.X, normal.Y), w, Deep(right) * scale);
        }
    }

    void Add(int tooth, Point at, Vector outward, double w, double d)
    {
        double angle = Math.Atan2(outward.X, -outward.Y) * 180 / Math.PI;
        var (shape, lines) = Draw(tooth % 10, w - 2, d);
        var turn = new RotateTransform(angle);
        var body = new Path { Data = shape, StrokeThickness = 1.2, RenderTransform = turn };
        var marks = new Path { Data = lines, StrokeThickness = 1, Opacity = 0.55, RenderTransform = turn, IsHitTestVisible = false };
        var number = new TextBlock { Text = tooth.ToString(), FontSize = 12, Width = 24, TextAlignment = TextAlignment.Center, IsHitTestVisible = false };
        var n = outward * (d / 2 + 12);
        SetLeft(number, n.X - 12);
        SetTop(number, n.Y - 8);
        var b = new ToggleButton { Content = new Canvas { Children = { body, marks, number } }, Template = Bare, Cursor = Cursors.Hand, FocusVisualStyle = null, ClickMode = ClickMode.Press };
        AutomationProperties.SetName(b, "Dent " + tooth);
        void Paint()
        {
            bool on = b.IsChecked == true, hot = b.IsMouseOver || b.IsKeyboardFocused;
            Brush R(string k) => (Brush)Application.Current.FindResource(k);
            body.Fill = on ? R("Accent") : hot ? R("AccentSoft") : Brushes.White;
            body.Stroke = on ? R("AccentDark") : hot ? R("Accent") : Edge;
            body.StrokeThickness = b.IsKeyboardFocused ? 2.4 : 1.2;
            marks.Stroke = on ? Brushes.White : Edge;
            number.Foreground = on ? R("AccentDark") : R("Muted");
            number.FontWeight = on ? FontWeights.Bold : FontWeights.Normal;
        }
        b.Checked += (_, _) => { Paint(); if (!_silent) Changed?.Invoke(); };
        b.Unchecked += (_, _) => { Paint(); if (!_silent) Changed?.Invoke(); };
        b.IsMouseDirectlyOverChanged += (_, _) => Paint();
        b.IsKeyboardFocusedChanged += (_, _) => Paint();
        b.PreviewMouseLeftButtonDown += (_, e) => { b.Focus(); b.IsChecked = b.IsChecked != true; _paint = b.IsChecked == true; e.Handled = true; };
        b.MouseEnter += (_, e) => { if (_paint && e.LeftButton == MouseButtonState.Pressed) b.IsChecked = true; Paint(); };
        b.MouseLeave += (_, _) => Paint();
        Paint();
        SetLeft(b, at.X);
        SetTop(b, at.Y);
        Children.Add(b);
        _teeth[tooth] = b;
    }

    static readonly Brush Edge = new SolidColorBrush(Color.FromRgb(0x9F, 0xB1, 0xBF));
    static readonly ControlTemplate Bare = new(typeof(ToggleButton)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };

    /// <summary>Contour et sillons d'une dent centrée en 0,0 ; le côté joue est en haut.</summary>
    static (Geometry Shape, Geometry Lines) Draw(int kind, double w, double d)
    {
        string S(FormattableString f) => FormattableString.Invariant(f);
        double x = w / 2, y = d / 2;
        return kind switch
        {
            // incisive : large devant, étroite derrière
            1 or 2 => (Geometry.Parse(S($"M {-x},{-y * .45} C {-x * .8},{-y * 1.05} {x * .8},{-y * 1.05} {x},{-y * .45} C {x * .95},{y * .5} {x * .5},{y} 0,{y} C {-x * .5},{y} {-x * .95},{y * .5} {-x},{-y * .45} Z")),
                       Geometry.Parse(S($"M {-x * .6},{-y * .25} Q 0,{-y * .5} {x * .6},{-y * .25}"))),
            // canine : une pointe
            3 => (Geometry.Parse(S($"M {-x},{-y * .1} C {-x * .8},{-y * .75} {-x * .3},{-y} 0,{-y} C {x * .3},{-y} {x * .8},{-y * .75} {x},{-y * .1} C {x * .9},{y * .6} {x * .4},{y} 0,{y} C {-x * .4},{y} {-x * .9},{y * .6} {-x},{-y * .1} Z")),
                  Geometry.Parse(S($"M {-x * .55},{y * .05} L 0,{-y * .3} L {x * .55},{y * .05}"))),
            // prémolaire : deux cuspides
            4 or 5 => (new RectangleGeometry(new Rect(-x, -y, w, d), x * .8, y * .62), Geometry.Parse(S($"M {-x * .5},{-y * .15} Q 0,{y * .15} {x * .5},{-y * .15}"))),
            // molaire : quatre cuspides
            _ => (new RectangleGeometry(new Rect(-x, -y, w, d), x * .5, y * .5), Geometry.Parse(S($"M {-x * .6},0 Q 0,{y * .22} {x * .6},0 M 0,{-y * .6} Q {x * .12},0 0,{y * .62}"))),
        };
    }
}
