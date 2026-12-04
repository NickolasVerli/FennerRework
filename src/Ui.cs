// Fenner Control - utilitários de interface e controles desenhados (anel, gráfico, mouse)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace FennerControl
{
    public static class Ui
    {
        public static readonly FontFamily Font = new FontFamily("Segoe UI Variable Display, Segoe UI");
        public static readonly FontFamily Icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

        public static Color C(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        public static SolidColorBrush B(string hex) { var b = new SolidColorBrush(C(hex)); b.Freeze(); return b; }
        public static SolidColorBrush B(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        public static Color Rgb(int rgb) { return Color.FromRgb((byte)((rgb >> 16) & 255), (byte)((rgb >> 8) & 255), (byte)(rgb & 255)); }

        public static readonly SolidColorBrush Bg = B("#0F1014"), Side = B("#14161B"), CardBrush = B("#1A1C22"), CardHi = B("#23262E"),
            Line = B("#2C2F38"), Text = B("#ECEEF3"), Muted = B("#8C92A0"), Dim = B("#5A5F6B"), Accent = B("#E63946"),
            Green = B("#34D399"), Amber = B("#FBBF24"), Red = B("#F85A5A"), Blue = B("#38BDF8");

        public static Color LevelColor(int pct, bool charging)
        {
            if (charging) return C("#38BDF8");
            if (pct <= 15) return C("#F85A5A");
            if (pct <= 35) return C("#FBBF24");
            return C("#34D399");
        }

        public static Style S(string key) { return (Style)Application.Current.FindResource(key); }

        public static TextBlock T(string text, double size, Brush fg, FontWeight weight)
        {
            var t = new TextBlock();
            t.Text = text; t.FontSize = size; t.Foreground = fg; t.FontWeight = weight; t.FontFamily = Font;
            t.TextWrapping = TextWrapping.Wrap;
            return t;
        }
        public static TextBlock T(string text, double size) { return T(text, size, Text, FontWeights.Normal); }
        public static TextBlock Caption(string text) { var t = T(text.ToUpperInvariant(), 10.5, Muted, FontWeights.SemiBold); t.Margin = new Thickness(0, 0, 0, 10); return t; }

        public static TextBlock Icon(string glyph, double size, Brush fg)
        {
            var t = new TextBlock(); t.Text = glyph; t.FontFamily = Icons; t.FontSize = size; t.Foreground = fg;
            t.VerticalAlignment = VerticalAlignment.Center;
            return t;
        }

        public static Border Card(UIElement child, double pad = 20)
        {
            var b = new Border();
            b.Background = CardBrush; b.CornerRadius = new CornerRadius(16); b.Padding = new Thickness(pad);
            b.Child = child;
            return b;
        }

        public static StackPanel Stack(Orientation o, params UIElement[] items)
        {
            var s = new StackPanel(); s.Orientation = o;
            foreach (var i in items) if (i != null) s.Children.Add(i);
            return s;
        }

        public static Button Primary(string text, RoutedEventHandler click)
        {
            var b = new Button(); b.Content = text; b.Style = S("PrimaryButton"); b.FontFamily = Font;
            if (click != null) b.Click += click;
            return b;
        }

        public static Button Ghost(string text, RoutedEventHandler click)
        {
            var b = new Button(); b.Content = text; b.Style = S("GhostButton"); b.FontFamily = Font;
            if (click != null) b.Click += click;
            return b;
        }

        public static Button GhostIcon(string glyph, string text, RoutedEventHandler click)
        {
            var b = Ghost(null, click);
            var sp = Stack(Orientation.Horizontal, Icon(glyph, 12, Text), T(text, 13));
            ((TextBlock)sp.Children[1]).Margin = new Thickness(8, 0, 0, 0);
            ((TextBlock)sp.Children[1]).VerticalAlignment = VerticalAlignment.Center;
            b.Content = sp;
            return b;
        }

        public static CheckBox Switch(bool on, Action<bool> changed)
        {
            var c = new CheckBox(); c.Style = S("Switch"); c.IsChecked = on; c.VerticalAlignment = VerticalAlignment.Center;
            c.Checked += (s, e) => changed(true);
            c.Unchecked += (s, e) => changed(false);
            return c;
        }

        // linha de configuração: título + descrição à esquerda, controle à direita
        public static Grid SettingRow(string title, string desc, UIElement control)
        {
            var g = new Grid(); g.Margin = new Thickness(0, 6, 0, 6);
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = Stack(Orientation.Vertical, T(title, 14, Text, FontWeights.SemiBold));
            if (!string.IsNullOrEmpty(desc)) { var d = T(desc, 12, Muted, FontWeights.Normal); d.Margin = new Thickness(0, 3, 24, 0); left.Children.Add(d); }
            left.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(left);
            var fe = control as FrameworkElement;
            if (fe != null) fe.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(control, 1);
            g.Children.Add(control);
            return g;
        }

        public static Border Divider()
        {
            var b = new Border(); b.Height = 1; b.Background = Line; b.Margin = new Thickness(0, 10, 0, 10);
            return b;
        }

        // grupo de opções segmentadas
        public static WrapPanel Segmented(string[] options, int selected, Action<int> changed)
        {
            var w = new WrapPanel();
            string group = "seg" + Guid.NewGuid().ToString("N");
            for (int i = 0; i < options.Length; i++)
            {
                var r = new RadioButton(); r.Style = S("Seg"); r.Content = options[i]; r.GroupName = group; r.FontFamily = Font;
                r.IsChecked = i == selected;
                int idx = i;
                r.Checked += (s, e) => changed(idx);
                w.Children.Add(r);
            }
            return w;
        }

        public static Slider NewSlider(double min, double max, double value, double step, Action<double> changed)
        {
            var s = new Slider(); s.Minimum = min; s.Maximum = max; s.Value = value;
            s.SmallChange = step; s.LargeChange = step; s.TickFrequency = step; s.IsSnapToTickEnabled = true;
            s.ValueChanged += (o, e) => changed(s.Value);
            return s;
        }

        public static ComboBox Combo(IEnumerable<object> items, object selected, Action<object> changed)
        {
            var c = new ComboBox(); c.FontFamily = Font;
            foreach (var i in items) c.Items.Add(i);
            c.SelectedItem = selected;
            c.SelectionChanged += (s, e) => { if (c.SelectedItem != null) changed(c.SelectedItem); };
            return c;
        }

        public static TextBox Box(string text, double width)
        {
            var t = new TextBox(); t.Text = text; t.Width = width; t.FontFamily = Font;
            return t;
        }

        // pequena janela de diálogo no tema do app
        public static string Prompt(Window owner, string title, string label, string value)
        {
            var w = MakeDialog(owner, title, 380);
            var box = Box(value, 320); box.HorizontalAlignment = HorizontalAlignment.Stretch; box.Width = double.NaN;
            string result = null;
            var ok = Primary("OK", (s, e) => { result = box.Text; w.Close(); });
            var cancel = Ghost("Cancelar", (s, e) => w.Close());
            cancel.Margin = new Thickness(0, 0, 8, 0);
            var buttons = Stack(Orientation.Horizontal, cancel, ok); buttons.HorizontalAlignment = HorizontalAlignment.Right; buttons.Margin = new Thickness(0, 16, 0, 0);
            var lbl = T(label, 13, Muted, FontWeights.Normal); lbl.Margin = new Thickness(0, 0, 0, 8);
            ((Border)w.Content).Child = Stack(Orientation.Vertical, T(title, 17, Text, FontWeights.SemiBold), Spacer(10), lbl, box, buttons);
            box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { result = box.Text; w.Close(); } };
            w.Loaded += (s, e) => { box.Focus(); box.SelectAll(); };
            w.ShowDialog();
            return result;
        }

        public static bool Confirm(Window owner, string title, string text, string okText)
        {
            var w = MakeDialog(owner, title, 420);
            bool result = false;
            var ok = Primary(okText, (s, e) => { result = true; w.Close(); });
            var cancel = Ghost("Cancelar", (s, e) => w.Close());
            cancel.Margin = new Thickness(0, 0, 8, 0);
            var buttons = Stack(Orientation.Horizontal, cancel, ok); buttons.HorizontalAlignment = HorizontalAlignment.Right; buttons.Margin = new Thickness(0, 18, 0, 0);
            ((Border)w.Content).Child = Stack(Orientation.Vertical, T(title, 17, Text, FontWeights.SemiBold), Spacer(8), T(text, 13, Muted, FontWeights.Normal), buttons);
            w.ShowDialog();
            return result;
        }

        public static void Info(Window owner, string title, string text)
        {
            var w = MakeDialog(owner, title, 420);
            var ok = Primary("OK", (s, e) => w.Close());
            ok.HorizontalAlignment = HorizontalAlignment.Right; ok.Margin = new Thickness(0, 18, 0, 0);
            ((Border)w.Content).Child = Stack(Orientation.Vertical, T(title, 17, Text, FontWeights.SemiBold), Spacer(8), T(text, 13, Muted, FontWeights.Normal), ok);
            w.ShowDialog();
        }

        static Window MakeDialog(Window owner, string title, double width)
        {
            var w = new Window();
            w.Title = title; w.Owner = owner; w.Width = width; w.SizeToContent = SizeToContent.Height;
            w.WindowStyle = WindowStyle.None; w.ResizeMode = ResizeMode.NoResize; w.AllowsTransparency = true;
            w.Background = Brushes.Transparent; w.WindowStartupLocation = WindowStartupLocation.CenterOwner; w.ShowInTaskbar = false;
            var b = new Border(); b.Background = B("#1B1D23"); b.BorderBrush = Line; b.BorderThickness = new Thickness(1);
            b.CornerRadius = new CornerRadius(14); b.Padding = new Thickness(22);
            b.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 30, ShadowDepth = 0, Opacity = 0.6 };
            b.Margin = new Thickness(16);
            w.Content = b;
            b.MouseLeftButtonDown += (s, e) => { try { w.DragMove(); } catch { } };
            return w;
        }

        public static FrameworkElement Spacer(double h) { var b = new Border(); b.Height = h; return b; }

        // paleta de cores para os estágios de DPI
        static readonly int[] palette = { 0xFF0000, 0xFF8000, 0xFFFF00, 0x80FF00, 0x00FF00, 0x00FFFF, 0x0080FF, 0x0000FF, 0x8000FF, 0xFF00FF, 0xFF0080, 0xFFFFFF };

        public static Border ColorSwatch(int rgb, Action<int> changed)
        {
            var sw = new Border(); sw.Width = 30; sw.Height = 30; sw.CornerRadius = new CornerRadius(8);
            sw.Background = B(Rgb(rgb)); sw.BorderBrush = Line; sw.BorderThickness = new Thickness(2); sw.Cursor = Cursors.Hand;
            sw.ToolTip = "Cor do LED neste estágio";
            var pop = new Popup(); pop.PlacementTarget = sw; pop.Placement = PlacementMode.Bottom; pop.StaysOpen = false; pop.AllowsTransparency = true;
            var wrap = new WrapPanel(); wrap.Width = 6 * 30;
            foreach (var c in palette)
            {
                int col = c;
                var b = new Border(); b.Width = 24; b.Height = 24; b.Margin = new Thickness(3); b.CornerRadius = new CornerRadius(6);
                b.Background = B(Rgb(col)); b.Cursor = Cursors.Hand;
                b.MouseLeftButtonUp += (s, e) => { sw.Background = B(Rgb(col)); pop.IsOpen = false; changed(col); };
                wrap.Children.Add(b);
            }
            var frame = new Border(); frame.Background = B("#1B1D23"); frame.BorderBrush = Line; frame.BorderThickness = new Thickness(1);
            frame.CornerRadius = new CornerRadius(10); frame.Padding = new Thickness(6); frame.Margin = new Thickness(0, 4, 0, 0); frame.Child = wrap;
            pop.Child = frame;
            sw.MouseLeftButtonUp += (s, e) => pop.IsOpen = true;
            return sw;
        }
    }

    // ------------------------------------------------------------ anel da bateria
    public class RingGauge : FrameworkElement
    {
        public double Value;          // 0..100 (exibido)
        public double Target;
        public Color Color = Colors.Gray;
        public bool Animating;
        public double Phase;
        public double Thickness = 16;

        public RingGauge()
        {
            var t = new System.Windows.Threading.DispatcherTimer(); t.Interval = TimeSpan.FromMilliseconds(30);
            t.Tick += (s, e) =>
            {
                bool changed = false;
                if (Math.Abs(Value - Target) > 0.05) { Value += (Target - Value) * 0.12; changed = true; }
                else if (Value != Target) { Value = Target; changed = true; }
                if (Animating && IsVisible) { Phase += 0.015; if (Phase > 1) Phase -= 1; changed = true; }
                if (changed && IsVisible) InvalidateVisual();
            };
            t.Start();
        }

        static Point P(Point c, double r, double deg)
        {
            double a = (deg - 90) * Math.PI / 180;
            return new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a));
        }

        static Geometry Arc(Point c, double r, double fromDeg, double sweep)
        {
            if (sweep >= 359.99) return new EllipseGeometry(c, r, r);
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(P(c, r, fromDeg), false, false);
                ctx.ArcTo(P(c, r, fromDeg + sweep), new Size(r, r), 0, sweep > 180, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            return g;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double size = Math.Min(ActualWidth, ActualHeight);
            var c = new Point(ActualWidth / 2, ActualHeight / 2);
            double r = size / 2 - Thickness / 2 - 2;
            if (r <= 0) return;
            var glow = new RadialGradientBrush(Color.FromArgb(46, Color.R, Color.G, Color.B), Color.FromArgb(0, Color.R, Color.G, Color.B));
            dc.DrawEllipse(glow, null, c, r + 10, r + 10);
            dc.DrawEllipse(null, new Pen(Ui.CardHi, Thickness), c, r, r);
            double sweep = 360 * Value / 100;
            if (sweep > 0.5)
            {
                var pen = new Pen(new SolidColorBrush(Color), Thickness); pen.StartLineCap = PenLineCap.Round; pen.EndLineCap = PenLineCap.Round;
                dc.DrawGeometry(null, pen, Arc(c, r, 0, sweep));
                if (Animating && Value < 99.5)
                {
                    var p2 = new Pen(new SolidColorBrush(Color.FromArgb(170, 255, 255, 255)), Thickness - 6);
                    p2.StartLineCap = PenLineCap.Round; p2.EndLineCap = PenLineCap.Round;
                    dc.DrawGeometry(null, p2, Arc(c, r, sweep * Phase, Math.Min(16, sweep)));
                }
            }
        }
    }

    // ------------------------------------------------------------ gráfico de 24 h
    public class HistoryChart : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight - 16;
            if (w <= 0 || h <= 0) return;
            var dash = new Pen(Ui.Line, 1); dash.DashStyle = DashStyles.Dot;
            for (int i = 0; i <= 2; i++) { double y = h * i / 2.0; dc.DrawLine(dash, new Point(0, y), new Point(w, y)); }
            var tf = new Typeface(Ui.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            Action<string, double, TextAlignment> label = (s, x, al) =>
            {
                var ft = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, tf, 10.5, Ui.Muted, 1.0);
                ft.TextAlignment = al;
                dc.DrawText(ft, new Point(x, h + 2));
            };
            label("−24 h", 0, TextAlignment.Left); label("−12 h", w / 2, TextAlignment.Center); label("agora", w, TextAlignment.Right);

            DateTime end = DateTime.Now, start = end.AddHours(-24);
            var pts = new List<Point>();
            foreach (var kv in State.History.Points)
            {
                if (kv.Key < start) continue;
                pts.Add(new Point(w * (kv.Key - start).TotalSeconds / (end - start).TotalSeconds, h - h * kv.Value / 100.0));
            }
            if (State.Battery >= 0) pts.Add(new Point(w, h - h * State.Battery / 100.0));
            if (pts.Count < 2)
            {
                var ft = new FormattedText("O histórico aparece conforme o app coleta leituras", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, tf, 12, Ui.Muted, 1.0);
                ft.TextAlignment = TextAlignment.Center;
                dc.DrawText(ft, new Point(w / 2, h / 2 - 8));
                return;
            }
            var step = new List<Point>();
            for (int i = 0; i < pts.Count; i++) { if (i > 0) step.Add(new Point(pts[i].X, pts[i - 1].Y)); step.Add(pts[i]); }
            Color c = State.Battery >= 0 ? Ui.LevelColor(State.Battery, State.Charging) : Ui.C("#34D399");
            var area = new StreamGeometry();
            using (var ctx = area.Open())
            {
                ctx.BeginFigure(new Point(step[0].X, h), true, true);
                foreach (var p in step) ctx.LineTo(p, true, false);
                ctx.LineTo(new Point(step[step.Count - 1].X, h), true, false);
            }
            var fill = new LinearGradientBrush(Color.FromArgb(80, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B), 90);
            dc.DrawGeometry(fill, null, area);
            var line = new StreamGeometry();
            using (var ctx = line.Open())
            {
                ctx.BeginFigure(step[0], false, false);
                for (int i = 1; i < step.Count; i++) ctx.LineTo(step[i], true, true);
            }
            var pen = new Pen(new SolidColorBrush(c), 2); pen.LineJoin = PenLineJoin.Round;
            dc.DrawGeometry(null, pen, line);
        }
    }

    // ------------------------------------------------------------ desenho do mouse com os botões
    public class MouseDiagram : FrameworkElement
    {
        public int Selected = 0;
        public event Action<int> SlotClicked;
        readonly Dictionary<int, Rect> hot = new Dictionary<int, Rect>();
        int hover = -1;

        public MouseDiagram() { Width = 260; Height = 380; Cursor = Cursors.Arrow; }

        Point M(double x, double y) { return new Point(x, y); }

        protected override void OnRender(DrawingContext dc)
        {
            hot.Clear();
            double ox = 40, oy = 20;   // corpo do mouse: 180 x 330
            var body = new StreamGeometry();
            using (var g = body.Open())
            {
                g.BeginFigure(M(ox + 90, oy), true, true);
                g.BezierTo(M(ox + 160, oy), M(ox + 180, oy + 60), M(ox + 180, oy + 150), true, true);
                g.BezierTo(M(ox + 180, oy + 260), M(ox + 160, oy + 330), M(ox + 90, oy + 330), true, true);
                g.BezierTo(M(ox + 20, oy + 330), M(ox, oy + 260), M(ox, oy + 150), true, true);
                g.BezierTo(M(ox, oy + 60), M(ox + 20, oy), M(ox + 90, oy), true, true);
            }
            var bodyBrush = new LinearGradientBrush(Ui.C("#2A2D35"), Ui.C("#1C1E24"), 90);
            dc.DrawGeometry(bodyBrush, new Pen(Ui.Line, 1.5), body);
            var linePen = new Pen(Ui.B("#3A3E48"), 1.5);
            dc.DrawLine(linePen, M(ox + 90, oy + 4), M(ox + 90, oy + 130));
            dc.DrawLine(linePen, M(ox + 6, oy + 130), M(ox + 174, oy + 130));
            // roda
            dc.DrawRoundedRectangle(Ui.B("#111216"), new Pen(Ui.B("#3A3E48"), 1.5), new Rect(ox + 80, oy + 38, 20, 50), 10, 10);
            for (int i = 0; i < 6; i++) dc.DrawLine(new Pen(Ui.B("#2C2F38"), 1), M(ox + 84, oy + 46 + i * 7), M(ox + 96, oy + 46 + i * 7));
            // botões laterais (lado esquerdo)
            dc.DrawRoundedRectangle(Ui.B("#24272F"), new Pen(Ui.Line, 1), new Rect(ox - 7, oy + 150, 9, 34), 4, 4);
            dc.DrawRoundedRectangle(Ui.B("#24272F"), new Pen(Ui.Line, 1), new Rect(ox - 7, oy + 190, 9, 34), 4, 4);
            // marca
            var tf = new Typeface(Ui.Font, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
            var brand = new FormattedText("FENNER", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, tf, 12, Ui.Dim, 1.0);
            brand.TextAlignment = TextAlignment.Center;
            dc.DrawText(brand, M(ox + 90, oy + 290));

            Marker(dc, 0, M(ox + 45, oy + 75), "1");
            Marker(dc, 1, M(ox + 135, oy + 75), "2");
            Marker(dc, 2, M(ox + 90, oy + 112), "3");
            Marker(dc, 6, M(ox - 24, oy + 167), "4");
            Marker(dc, 7, M(ox - 24, oy + 207), "5");
            Marker(dc, 3, M(ox + 90, oy + 160), "D");
            Marker(dc, 16, M(ox + 120, oy + 30), "↑");
            Marker(dc, 17, M(ox + 120, oy + 98), "↓");
        }

        void Marker(DrawingContext dc, int slot, Point c, string label)
        {
            bool sel = slot == Selected, hv = slot == hover;
            double r = sel ? 13 : 11;
            Brush fill = sel ? Ui.Accent : hv ? Ui.B("#3A3E48") : Ui.B("#2C2F38");
            dc.DrawEllipse(fill, new Pen(sel ? Ui.B("#FF8A93") : Ui.Line, 1.5), c, r, r);
            var tf = new Typeface(Ui.Font, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
            var ft = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, tf, 11.5, Brushes.White, 1.0);
            ft.TextAlignment = TextAlignment.Center;
            dc.DrawText(ft, new Point(c.X, c.Y - ft.Height / 2));
            hot[slot] = new Rect(c.X - 15, c.Y - 15, 30, 30);
        }

        int HitSlot(Point p) { foreach (var kv in hot) if (kv.Value.Contains(p)) return kv.Key; return -1; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = HitSlot(e.GetPosition(this));
            if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Arrow; InvalidateVisual(); }
        }
        protected override void OnMouseLeave(MouseEventArgs e) { hover = -1; InvalidateVisual(); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            int h = HitSlot(e.GetPosition(this));
            if (h >= 0) { Selected = h; InvalidateVisual(); if (SlotClicked != null) SlotClicked(h); }
        }
        protected override HitTestResult HitTestCore(PointHitTestParameters p) { return new PointHitTestResult(this, p.HitPoint); }
    }
}
