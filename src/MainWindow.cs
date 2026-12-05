// Fenner Control - janela principal e páginas
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace FennerControl
{
    public class MainWindow : Window
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);

        public bool AllowClose;
        Grid layoutRoot;
        ContentControl host;
        ScrollViewer scroller;
        string page = "overview";
        readonly Dictionary<string, RadioButton> navButtons = new Dictionary<string, RadioButton>();

        // barra lateral
        TextBlock sideBattery, sideBatteryState, sideConn;
        System.Windows.Shapes.Ellipse sideDot;
        // barra de ações
        TextBlock pendingText; Button applyBtn, discardBtn; System.Windows.Shapes.Ellipse pendingDot;
        Border toast; TextBlock toastText; DispatcherTimer toastTimer;
        // visão geral
        RingGauge ring; TextBlock ovPct, ovState, ovEstimate, ovUpdated, ovConn, ovDpi, ovPoll, ovProfile; HistoryChart chart; WrapPanel ovStages;
        WrapPanel ovPolls; StackPanel ovMacros; string ovStageKey, ovPollKey, ovMacroKey;
        // macros
        bool recording; DateTime lastRecord; Macro recordTarget; Action recordRefresh;
        int selectedMacro = 0;
        int selectedSlot = 0;

        public MainWindow()
        {
            Title = "Fenner Control";
            Width = 1140; Height = 780; MinWidth = 1000; MinHeight = 660;
            Background = Ui.Bg; FontFamily = Ui.Font; Foreground = Ui.Text;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            try
            {
                string ico = Path.Combine(Path.GetDirectoryName(System.Reflection.Assembly.GetEntryAssembly().Location), "fenner.ico");
                if (File.Exists(ico)) Icon = BitmapFrame.Create(new Uri(ico));
            }
            catch { }
            var chrome = new System.Windows.Shell.WindowChrome();
            chrome.CaptionHeight = 44; chrome.ResizeBorderThickness = new Thickness(6);
            chrome.GlassFrameThickness = new Thickness(0); chrome.CornerRadius = new CornerRadius(0); chrome.UseAeroCaptionButtons = false;
            System.Windows.Shell.WindowChrome.SetWindowChrome(this, chrome);

            Build();
            ShowPage("overview");

            State.Changed += () => { RefreshPending(); if (page == "overview") RefreshLive(); };
            State.LiveUpdated += RefreshLive;
            State.ApplyFinished += (m, ok) => ShowToast(m, ok);
            var timer = new DispatcherTimer(); timer.Interval = TimeSpan.FromSeconds(2);
            timer.Tick += (s, e) => RefreshLive(); timer.Start();

            Closing += (s, e) => { if (!AllowClose) { e.Cancel = true; StopRecording(); Hide(); } };
            StateChanged += (s, e) => { layoutRoot.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0); };
            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                try { int v = 2; DwmSetWindowAttribute(h, 33, ref v, 4); } catch { }
                try { int v = 1; DwmSetWindowAttribute(h, 20, ref v, 4); } catch { }
            };
            PreviewKeyDown += OnRecordKey;
            PreviewKeyUp += OnRecordKey;
            KeyDown += (s, e) => { if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control && !recording) State.Apply(false, false); };
        }

        // ============================================================ estrutura
        void Build()
        {
            layoutRoot = new Grid();
            layoutRoot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(236) });
            layoutRoot.ColumnDefinitions.Add(new ColumnDefinition());
            Content = layoutRoot;

            // ---- barra lateral
            var side = new Border(); side.Background = Ui.Side;
            var sideDock = new DockPanel();
            side.Child = sideDock;
            layoutRoot.Children.Add(side);

            var logo = Ui.Stack(Orientation.Vertical,
                Ui.T("FENNER", 22, Ui.Text, FontWeights.Black),
                Ui.T("8K  ·  CONTROL", 10.5, Ui.Accent, FontWeights.Bold));
            logo.Margin = new Thickness(24, 22, 20, 18);
            DockPanel.SetDock(logo, Dock.Top);
            sideDock.Children.Add(logo);

            // mini bateria
            sideBattery = Ui.T("--%", 20, Ui.Text, FontWeights.Bold);
            sideBatteryState = Ui.T("Aguardando o mouse", 11.5, Ui.Muted, FontWeights.Normal);
            var batIcon = Ui.Icon("", 22, Ui.Muted);
            batIcon.Margin = new Thickness(0, 0, 12, 0);
            var batText = Ui.Stack(Orientation.Vertical, sideBattery, sideBatteryState);
            var bat = new Border(); bat.Background = Ui.CardBrush; bat.CornerRadius = new CornerRadius(14); bat.Padding = new Thickness(14, 12, 14, 12);
            bat.Margin = new Thickness(14, 0, 14, 16); bat.Cursor = Cursors.Hand;
            bat.Child = Ui.Stack(Orientation.Horizontal, batIcon, batText);
            bat.MouseLeftButtonUp += (s, e) => ShowPage("overview");
            DockPanel.SetDock(bat, Dock.Top);
            sideDock.Children.Add(bat);

            // conexão (rodapé)
            sideDot = new System.Windows.Shapes.Ellipse(); sideDot.Width = 8; sideDot.Height = 8; sideDot.Fill = Ui.Amber; sideDot.Margin = new Thickness(0, 0, 8, 0);
            sideConn = Ui.T("Procurando receptor...", 11.5, Ui.Muted, FontWeights.Normal);
            var conn = Ui.Stack(Orientation.Horizontal, sideDot, sideConn);
            conn.Margin = new Thickness(26, 10, 20, 18);
            DockPanel.SetDock(conn, Dock.Bottom);
            sideDock.Children.Add(conn);

            var navStack = new StackPanel();
            AddNav(navStack, "overview", "", "Visão geral");
            AddNav(navStack, "dpi", "", "DPI");
            AddNav(navStack, "buttons", "", "Botões");
            AddNav(navStack, "macros", "", "Macros");
            AddNav(navStack, "performance", "", "Desempenho");
            AddNav(navStack, "power", "", "Energia");
            AddNav(navStack, "settings", "", "Configurações");
            sideDock.Children.Add(navStack);

            // ---- área principal
            var main = new Grid();
            main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(44) });
            main.RowDefinitions.Add(new RowDefinition());
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(main, 1);
            layoutRoot.Children.Add(main);

            var chromeBtns = new StackPanel(); chromeBtns.Orientation = Orientation.Horizontal; chromeBtns.HorizontalAlignment = HorizontalAlignment.Right;
            chromeBtns.VerticalAlignment = VerticalAlignment.Top;
            var bMin = new Button(); bMin.Style = Ui.S("ChromeButton"); bMin.Content = ""; bMin.Click += (s, e) => WindowState = WindowState.Minimized;
            var bMax = new Button(); bMax.Style = Ui.S("ChromeButton"); bMax.Content = "";
            bMax.Click += (s, e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            var bClose = new Button(); bClose.Style = Ui.S("CloseButton"); bClose.Content = ""; bClose.Click += (s, e) => Close();
            bClose.ToolTip = "Fechar (continua na bandeja)";
            foreach (var b in new[] { bMin, bMax, bClose }) { System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(b, true); chromeBtns.Children.Add(b); }
            main.Children.Add(chromeBtns);

            scroller = new ScrollViewer(); scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            host = new ContentControl(); host.Margin = new Thickness(36, 0, 36, 28);
            scroller.Content = host;
            Grid.SetRow(scroller, 1);
            main.Children.Add(scroller);

            // barra de ações
            var bar = new Border(); bar.Background = Ui.Side; bar.BorderBrush = Ui.Line; bar.BorderThickness = new Thickness(0, 1, 0, 0);
            bar.Padding = new Thickness(28, 12, 28, 12);
            var barGrid = new Grid();
            barGrid.ColumnDefinitions.Add(new ColumnDefinition());
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            pendingDot = new System.Windows.Shapes.Ellipse(); pendingDot.Width = 8; pendingDot.Height = 8; pendingDot.Margin = new Thickness(0, 0, 10, 0);
            pendingText = Ui.T("", 13, Ui.Muted, FontWeights.Normal); pendingText.VerticalAlignment = VerticalAlignment.Center;
            var left = Ui.Stack(Orientation.Horizontal, pendingDot, pendingText); left.VerticalAlignment = VerticalAlignment.Center;
            barGrid.Children.Add(left);
            discardBtn = Ui.Ghost("Descartar", (s, e) => { State.Discard(); ShowPage(page); });
            discardBtn.Margin = new Thickness(0, 0, 10, 0);
            applyBtn = Ui.Primary("Aplicar no mouse", (s, e) => State.Apply(false, false));
            applyBtn.ToolTip = "Grava as alterações no mouse (Ctrl+S)";
            var right = Ui.Stack(Orientation.Horizontal, discardBtn, applyBtn);
            Grid.SetColumn(right, 1);
            barGrid.Children.Add(right);
            bar.Child = barGrid;
            Grid.SetRow(bar, 2);
            main.Children.Add(bar);

            // aviso flutuante
            toastText = Ui.T("", 13, Ui.Text, FontWeights.Normal); toastText.MaxWidth = 560;
            toast = new Border(); toast.Background = Ui.B("#23262E"); toast.BorderBrush = Ui.Line; toast.BorderThickness = new Thickness(1);
            toast.CornerRadius = new CornerRadius(12); toast.Padding = new Thickness(16, 11, 16, 11);
            toast.HorizontalAlignment = HorizontalAlignment.Center; toast.VerticalAlignment = VerticalAlignment.Bottom; toast.Margin = new Thickness(0, 0, 0, 16);
            toast.Child = toastText; toast.Visibility = Visibility.Collapsed;
            toast.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 0, Opacity = 0.5 };
            Grid.SetRow(toast, 1);
            main.Children.Add(toast);
            toastTimer = new DispatcherTimer(); toastTimer.Interval = TimeSpan.FromSeconds(6);
            toastTimer.Tick += (s, e) => { toast.Visibility = Visibility.Collapsed; toastTimer.Stop(); };

            RefreshPending();
            RefreshLive();
        }

        void AddNav(StackPanel p, string key, string glyph, string text)
        {
            var r = new RadioButton(); r.Style = Ui.S("NavItem"); r.GroupName = "nav";
            var icon = Ui.Icon(glyph, 15, null); icon.Margin = new Thickness(0, 0, 14, 0);
            icon.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("Foreground") { Source = r });
            var label = Ui.T(text, 13.5, null, FontWeights.SemiBold);
            label.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("Foreground") { Source = r });
            r.Content = Ui.Stack(Orientation.Horizontal, icon, label);
            r.Checked += (s, e) => { if (page != key) ShowPage(key); };
            navButtons[key] = r;
            p.Children.Add(r);
        }

        void ShowPage(string key)
        {
            if (key != "macros") StopRecording();
            page = key;
            RadioButton nb;
            if (navButtons.TryGetValue(key, out nb) && nb.IsChecked != true) nb.IsChecked = true;
            ring = null; chart = null; ovPolls = null; ovMacros = null; ovStageKey = ovPollKey = ovMacroKey = null;
            FrameworkElement content;
            try
            {
                switch (key)
                {
                    case "dpi": content = PageDpi(); break;
                    case "buttons": content = PageButtons(); break;
                    case "macros": content = PageMacros(); break;
                    case "performance": content = PagePerformance(); break;
                    case "power": content = PagePower(); break;
                    case "settings": content = PageSettings(); break;
                    default: content = PageOverview(); break;
                }
            }
            catch (Exception ex)
            {
                Log.W("Erro ao montar página " + key + ": " + ex);
                content = Ui.T("Erro ao abrir esta página: " + ex.Message, 13, Ui.Red, FontWeights.Normal);
            }
            host.Content = content;
            scroller.ScrollToTop();
            RefreshLive();
            RefreshPending();
        }

        void RefreshCurrentPageLight()
        {
            if (page == "overview") RefreshLive();
            else if (page == "settings" || page == "performance" || page == "power") ShowPage(page);
        }

        FrameworkElement Header(string title, string subtitle)
        {
            var t = Ui.T(title, 28, Ui.Text, FontWeights.Bold);
            var s = Ui.T(subtitle, 13.5, Ui.Muted, FontWeights.Normal); s.Margin = new Thickness(0, 4, 0, 22);
            return Ui.Stack(Orientation.Vertical, t, s);
        }

        // ============================================================ atualização ao vivo
        void RefreshLive()
        {
            bool ok = State.LinkUp && !State.Stale;
            if (sideBattery != null)
            {
                sideBattery.Text = State.Battery >= 0 ? State.Battery + "%" : "--%";
                sideBattery.Foreground = State.Battery >= 0 && ok ? Ui.B(Ui.LevelColor(State.Battery, State.Charging)) : Ui.Text;
                sideBatteryState.Text = !State.LinkUp ? "Sem receptor" : State.Battery < 0 ? "Aguardando o mouse" : State.Stale ? "Mouse em repouso" :
                    State.Charging ? (State.Battery >= 100 ? "Carregado" : "Carregando") : "Na bateria";
                sideConn.Text = State.LinkUp ? State.LinkText + (ok ? " · conectado" : " · mouse em repouso") : State.LinkText;
                sideDot.Fill = !State.LinkUp ? Ui.Red : ok ? Ui.Green : Ui.Amber;
            }
            if (State.Busy) { pendingText.Text = State.BusyText; pendingDot.Fill = Ui.Blue; applyBtn.IsEnabled = false; discardBtn.IsEnabled = false; }
            else RefreshPending();

            if (ring != null)
            {
                bool has = State.Battery >= 0;
                ring.Target = has ? State.Battery : 0;
                ring.Color = has ? Ui.LevelColor(State.Battery, State.Charging) : Ui.C("#5A5F6B");
                if (has && State.Stale) ring.Color = Color.FromArgb(140, ring.Color.R, ring.Color.G, ring.Color.B);
                ring.Animating = has && ok && State.Charging && State.Battery < 100;
                ring.InvalidateVisual();
                ovPct.Text = has ? State.Battery.ToString() : "--";
                ovState.Text = !has ? "Sem leitura" : State.Stale ? "Última leitura" : State.Charging ? (State.Battery >= 100 ? "Carregado" : "Carregando") : "Na bateria";
                ovState.Foreground = has && ok ? Ui.B(ring.Color) : Ui.Muted;
                ovEstimate.Text = !has || State.Stale ? "—" : State.Estimate;
                ovUpdated.Text = !has ? "—" : Ago(State.LastReport);
                ovConn.Text = State.LinkUp ? State.LinkText : State.LinkText;
                ovDpi.Text = State.Config.Dpi[State.Config.CurrentStage].ToString("N0");
                ovPoll.Text = MouseConfig.PollingRates[State.Config.PollingHs] + " Hz";
                ovProfile.Text = State.Config.Name;
                FillStageChips(ovStages);
                FillPollChips(ovPolls);
                FillMacros(ovMacros);
            }
            if (chart != null) chart.InvalidateVisual();
        }

        static string Ago(DateTime t)
        {
            double s = (DateTime.Now - t).TotalSeconds;
            if (s < 10) return "Agora";
            if (s < 60) return (int)s + " s atrás";
            if (s < 3600) return (int)(s / 60) + " min atrás";
            return t.ToString("HH:mm");
        }

        void RefreshPending()
        {
            if (pendingText == null || State.Busy) return;
            var p = State.PendingLabels();
            if (p.Count == 0)
            {
                pendingText.Text = "Tudo sincronizado com o mouse";
                pendingDot.Fill = Ui.Green;
                applyBtn.IsEnabled = true; discardBtn.IsEnabled = false;
                applyBtn.Content = "Aplicar no mouse";
            }
            else
            {
                pendingText.Text = "Alterações não aplicadas: " + string.Join(", ", p.ToArray());
                pendingDot.Fill = Ui.Amber;
                applyBtn.IsEnabled = true; discardBtn.IsEnabled = true;
                applyBtn.Content = "Aplicar no mouse";
            }
        }

        void ShowToast(string msg, bool ok)
        {
            toastText.Text = msg;
            toast.BorderBrush = ok ? Ui.B("#2F6B55") : Ui.B("#7A2B31");
            toast.Visibility = Visibility.Visible;
            toastTimer.Stop(); toastTimer.Start();
        }

        // ============================================================ VISÃO GERAL
        FrameworkElement PageOverview()
        {
            var root = new StackPanel();
            root.Children.Add(Header("Visão geral", "Bateria, conexão e configuração ativa do seu PCYES Fenner 8K."));

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());

            // bateria
            ring = new RingGauge(); ring.Width = 220; ring.Height = 220;
            ovPct = Ui.T("--", 54, Ui.Text, FontWeights.Bold); ovPct.TextAlignment = TextAlignment.Center;
            var pctSign = Ui.T("%", 20, Ui.Muted, FontWeights.SemiBold); pctSign.Margin = new Thickness(2, 14, 0, 0);
            var pctRow = Ui.Stack(Orientation.Horizontal, ovPct, pctSign); pctRow.HorizontalAlignment = HorizontalAlignment.Center;
            ovState = Ui.T("Sem leitura", 13, Ui.Muted, FontWeights.SemiBold); ovState.TextAlignment = TextAlignment.Center;
            var center = Ui.Stack(Orientation.Vertical, pctRow, ovState);
            center.HorizontalAlignment = HorizontalAlignment.Center; center.VerticalAlignment = VerticalAlignment.Center;
            var ringBox = new Grid(); ringBox.Width = 220; ringBox.Height = 220;
            ringBox.Children.Add(ring); ringBox.Children.Add(center);

            ovEstimate = Ui.T("—", 15, Ui.Text, FontWeights.SemiBold);
            ovUpdated = Ui.T("—", 15, Ui.Text, FontWeights.SemiBold);
            ovConn = Ui.T("—", 15, Ui.Text, FontWeights.SemiBold);
            var info = Ui.Stack(Orientation.Vertical,
                Ui.Caption("Estimativa"), ovEstimate, Ui.Spacer(18),
                Ui.Caption("Última leitura"), ovUpdated, Ui.Spacer(18),
                Ui.Caption("Conexão"), ovConn);
            info.VerticalAlignment = VerticalAlignment.Center; info.Margin = new Thickness(32, 0, 0, 0);
            var batRow = Ui.Stack(Orientation.Horizontal, ringBox, info);
            var batCard = Ui.Card(Ui.Stack(Orientation.Vertical, Ui.Caption("Bateria"), batRow), 24);
            grid.Children.Add(batCard);

            // configuração ativa
            ovDpi = Ui.T("—", 40, Ui.Text, FontWeights.Bold);
            var dpiUnit = Ui.T("DPI", 14, Ui.Muted, FontWeights.SemiBold); dpiUnit.Margin = new Thickness(8, 22, 0, 0);
            ovStages = new WrapPanel(); ovStages.Margin = new Thickness(0, 10, 0, 2);
            var stageHint = Ui.T("Clique em um estágio para usar na hora.", 11.5, Ui.Dim, FontWeights.Normal); stageHint.Margin = new Thickness(0, 0, 0, 18);
            ovPoll = Ui.T("—", 15, Ui.Text, FontWeights.SemiBold);
            ovProfile = Ui.T("—", 15, Ui.Text, FontWeights.SemiBold);
            var editDpi = Ui.Ghost("Ajustar DPI", (s, e) => ShowPage("dpi")); editDpi.Margin = new Thickness(0, 0, 8, 0);
            var editBtns = Ui.Ghost("Botões", (s, e) => ShowPage("buttons"));
            var cfg = Ui.Stack(Orientation.Vertical,
                Ui.Caption("DPI ativo"), Ui.Stack(Orientation.Horizontal, ovDpi, dpiUnit), ovStages, stageHint,
                Ui.Caption("Perfil"), ovProfile, Ui.Spacer(20),
                Ui.Stack(Orientation.Horizontal, editDpi, editBtns));
            var cfgCard = Ui.Card(cfg, 24);
            Grid.SetColumn(cfgCard, 2);
            grid.Children.Add(cfgCard);
            root.Children.Add(grid);

            // polling e macros
            var grid2 = new Grid(); grid2.Margin = new Thickness(0, 16, 0, 0);
            grid2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
            grid2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            grid2.ColumnDefinitions.Add(new ColumnDefinition());
            ovPolls = new WrapPanel(); ovPolls.Margin = new Thickness(0, 0, 0, 8);
            var pollHint = Ui.T("Clique para trocar na hora. 4000 e 8000 Hz gastam bem mais bateria; 1000 Hz é um bom equilíbrio no dia a dia.", 12, Ui.Muted, FontWeights.Normal);
            var pollCard = Ui.Card(Ui.Stack(Orientation.Vertical, Ui.Caption("Taxa de polling"), ovPolls, pollHint), 24);
            grid2.Children.Add(pollCard);
            ovMacros = new StackPanel();
            var macroCard = Ui.Card(Ui.Stack(Orientation.Vertical, Ui.Caption("Macros"), ovMacros), 24);
            Grid.SetColumn(macroCard, 2);
            grid2.Children.Add(macroCard);
            root.Children.Add(grid2);

            chart = new HistoryChart(); chart.Height = 150;
            var chartHead = new Grid();
            chartHead.ColumnDefinitions.Add(new ColumnDefinition());
            chartHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            chartHead.Children.Add(Ui.Caption("Bateria nas últimas 24 horas"));
            var chartNote = Ui.T("Novo ponto a cada mudança de 1% ou a cada 10 min", 11, Ui.Dim, FontWeights.Normal);
            Grid.SetColumn(chartNote, 1); chartHead.Children.Add(chartNote);
            var chartCard = Ui.Card(Ui.Stack(Orientation.Vertical, chartHead, chart), 24);
            chartCard.Margin = new Thickness(0, 16, 0, 0);
            root.Children.Add(chartCard);
            return root;
        }

        Border Chip(string text, Brush dotColor, bool selected, bool enabled, Action click)
        {
            var t = Ui.T(text, 12.5, selected ? Ui.Text : Ui.Muted, selected ? FontWeights.Bold : FontWeights.SemiBold);
            var chip = new Border(); chip.CornerRadius = new CornerRadius(9); chip.Padding = new Thickness(11, 6, 12, 6); chip.Margin = new Thickness(0, 0, 6, 6);
            chip.Background = selected ? Ui.B("#33E63946") : Ui.CardHi;
            chip.BorderBrush = selected ? Ui.Accent : Ui.Line; chip.BorderThickness = new Thickness(1);
            var row = new StackPanel(); row.Orientation = Orientation.Horizontal;
            if (dotColor != null)
            {
                var dot = new System.Windows.Shapes.Ellipse(); dot.Width = 8; dot.Height = 8; dot.Fill = dotColor; dot.Margin = new Thickness(0, 0, 7, 0);
                dot.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(dot);
            }
            row.Children.Add(t);
            chip.Child = row;
            if (enabled && !selected)
            {
                chip.Cursor = Cursors.Hand;
                chip.MouseEnter += (s, e) => chip.BorderBrush = Ui.B("#5A5F6B");
                chip.MouseLeave += (s, e) => chip.BorderBrush = Ui.Line;
                chip.MouseLeftButtonUp += (s, e) => click();
            }
            if (!enabled) chip.Opacity = 0.5;
            return chip;
        }

        void FillStageChips(WrapPanel p)
        {
            if (p == null) return;
            var c = State.Config;
            string key = c.CurrentStage + "|" + string.Join(",", Array.ConvertAll(c.Dpi, x => x.ToString())) + "|" + State.Busy;
            for (int i = 0; i < 8; i++) key += c.DpiOn[i] ? "1" : "0";
            if (key == ovStageKey) return;
            ovStageKey = key;
            p.Children.Clear();
            for (int i = 0; i < 8; i++)
            {
                if (!c.DpiOn[i] || c.Dpi[i] <= 0) continue;
                int idx = i;
                p.Children.Add(Chip(c.Dpi[i].ToString("N0"), Ui.B(Ui.Rgb(c.DpiColor[i])), i == c.CurrentStage, !State.Busy, () =>
                {
                    State.Config.CurrentStage = idx; State.SaveConfig();
                    State.QuickApply("dpi");
                    RefreshLive();
                }));
            }
        }

        void FillPollChips(WrapPanel p)
        {
            if (p == null) return;
            var c = State.Config;
            string key = c.PollingHs + "|" + State.Busy;
            if (key == ovPollKey) return;
            ovPollKey = key;
            p.Children.Clear();
            for (int i = 0; i < 7; i++)
            {
                int idx = i;
                p.Children.Add(Chip(MouseConfig.PollingRates[i] + " Hz", null, i == c.PollingHs, !State.Busy, () =>
                {
                    State.Config.PollingHs = idx; State.SaveConfig();
                    State.QuickApply("polling");
                    RefreshLive();
                }));
            }
        }

        void FillMacros(StackPanel p)
        {
            if (p == null) return;
            var c = State.Config;
            string key = State.Busy + "|";
            foreach (var m in c.Macros) key += m.Name + "/" + m.Events.Count + ";";
            foreach (var b in c.Buttons) key += b.Func + ":" + b.MacroName + ";";
            if (key == ovMacroKey) return;
            ovMacroKey = key;
            p.Children.Clear();
            if (c.Macros.Count == 0)
            {
                p.Children.Add(Ui.T("Nenhuma macro criada.", 13, Ui.Muted, FontWeights.Normal));
                var create = Ui.Ghost("Criar macro", (s, e) => { selectedMacro = 0; ShowPage("macros"); });
                create.HorizontalAlignment = HorizontalAlignment.Left; create.Margin = new Thickness(0, 12, 0, 0);
                p.Children.Add(create);
                return;
            }
            bool anyAssigned = false;
            for (int mi = 0; mi < c.Macros.Count; mi++)
            {
                var m = c.Macros[mi]; int idx = mi;
                var on = new List<string>();
                foreach (var pb in MouseConfig.Physical)
                {
                    var b = c.Buttons[pb.Slot];
                    if (b.Func == FuncCatalog.MacroFunc && b.MacroName == m.Name) on.Add(pb.Name.ToLowerInvariant());
                }
                if (on.Count > 0) anyAssigned = true;
                var row = new Grid(); row.Margin = new Thickness(0, 0, 0, 6);
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var name = Ui.Stack(Orientation.Vertical, Ui.T(m.Name, 13.5, Ui.Text, FontWeights.SemiBold),
                    Ui.T(on.Count > 0 ? "No " + string.Join(", ", on.ToArray()) : "Não atribuída a nenhum botão", 11.5, on.Count > 0 ? Ui.Green : Ui.Muted, FontWeights.Normal));
                row.Children.Add(name);
                var edit = Ui.Ghost("Editar", (s, e) => { selectedMacro = idx; ShowPage("macros"); }); edit.Height = 30;
                Grid.SetColumn(edit, 1); row.Children.Add(edit);
                var box = new Border(); box.Background = Ui.CardHi; box.CornerRadius = new CornerRadius(10); box.Padding = new Thickness(12, 8, 8, 8); box.Margin = new Thickness(0, 0, 0, 6);
                box.Child = row;
                p.Children.Add(box);
            }
            var def = Ui.Ghost("Padrão (botões de fábrica, sem macros)", (s, e) =>
            {
                if (!Ui.Confirm(this, "Voltar ao padrão", "Todos os botões voltam para a função de fábrica e nenhuma macro fica ativa. As macros continuam salvas na lista.", "Voltar ao padrão")) return;
                State.ResetButtonsToDefault();
            });
            def.HorizontalAlignment = HorizontalAlignment.Left; def.Margin = new Thickness(0, 6, 0, 0);
            def.IsEnabled = !State.Busy;
            def.ToolTip = anyAssigned ? "Remove as macros dos botões e grava no mouse" : "Os botões já estão sem macros";
            p.Children.Add(def);
        }

        // ============================================================ DPI
        FrameworkElement PageDpi()
        {
            var c = State.Config;
            var root = new StackPanel();
            root.Children.Add(Header("DPI", "Até 6 estágios. O botão de DPI do mouse alterna entre os estágios ligados."));

            var rows = new StackPanel();
            var head = DpiGrid();
            string[] heads = { "Atual", "Estágio", "Sensibilidade", "DPI", "Cor", "Ligado" };
            for (int i = 0; i < heads.Length; i++)
            {
                var h = Ui.Caption(heads[i]); h.Margin = new Thickness(0);
                if (i == 3) h.Margin = new Thickness(12, 0, 0, 0);
                Grid.SetColumn(h, i); head.Children.Add(h);
            }
            head.Margin = new Thickness(0, 0, 0, 8);
            rows.Children.Add(head);

            var dots = new RadioButton[6];
            for (int i = 0; i < 6; i++)
            {
                int idx = i;
                var g = DpiGrid(); g.Margin = new Thickness(0, 6, 0, 6);
                var dot = new RadioButton(); dot.Style = Ui.S("Dot"); dot.GroupName = "stage"; dot.IsChecked = c.CurrentStage == i;
                dot.ToolTip = "Usar este estágio agora";
                dots[i] = dot;
                var name = Ui.T("Estágio " + (i + 1), 14, Ui.Text, FontWeights.SemiBold); name.VerticalAlignment = VerticalAlignment.Center;
                var box = Ui.Box(c.Dpi[i] > 0 ? c.Dpi[i].ToString() : "800", 90); box.Margin = new Thickness(12, 0, 0, 0); box.TextAlignment = TextAlignment.Right;
                bool sync = false;
                var slider = Ui.NewSlider(50, 26000, c.Dpi[i] > 0 ? c.Dpi[i] : 800, 50, v =>
                {
                    if (sync) return;
                    c.Dpi[idx] = (int)v; sync = true; box.Text = ((int)v).ToString(); sync = false;
                    State.Edited();
                });
                slider.VerticalAlignment = VerticalAlignment.Center; slider.Margin = new Thickness(0, 0, 4, 0);
                Action commit = () =>
                {
                    int v;
                    if (!int.TryParse(box.Text.Replace(".", "").Trim(), out v)) v = c.Dpi[idx];
                    v = Math.Max(50, Math.Min(26000, (int)Math.Round(v / 50.0) * 50));
                    box.Text = v.ToString(); c.Dpi[idx] = v;
                    sync = true; slider.Value = v; sync = false;
                    State.Edited();
                };
                box.LostFocus += (s, e) => commit();
                box.KeyDown += (s, e) => { if (e.Key == Key.Enter) commit(); };
                var sw = Ui.ColorSwatch(c.DpiColor[i], col => { c.DpiColor[idx] = col; State.Edited(); });
                var on = Ui.Switch(c.DpiOn[i] && c.Dpi[i] > 0, v =>
                {
                    if (!v && c.EnabledStageCount <= 1) { ShowToast("Pelo menos um estágio precisa ficar ligado.", false); ShowPage("dpi"); return; }
                    c.DpiOn[idx] = v;
                    if (v && c.Dpi[idx] <= 0) c.Dpi[idx] = (int)slider.Value;
                    if (!v && c.CurrentStage == idx) { c.Sanitize(); }
                    State.Edited();
                    ShowPage("dpi");
                });
                dot.Checked += (s, e) => { if (c.CurrentStage != idx) { c.CurrentStage = idx; State.Edited(); } };
                bool enabled = c.DpiOn[i] && c.Dpi[i] > 0;
                dot.IsEnabled = enabled; slider.IsEnabled = enabled; box.IsEnabled = enabled;
                if (!enabled) { name.Foreground = Ui.Dim; slider.Opacity = 0.35; box.Opacity = 0.5; sw.Opacity = 0.5; }
                UIElement[] cells = { dot, name, slider, box, sw, on };
                for (int k = 0; k < cells.Length; k++) { Grid.SetColumn(cells[k], k); g.Children.Add(cells[k]); }
                rows.Children.Add(g);
                if (i < 5) rows.Children.Add(Ui.Divider());
            }
            root.Children.Add(Ui.Card(rows, 24));

            var presets = new WrapPanel(); presets.Margin = new Thickness(0, 8, 0, 0);
            Action<string, int[]> preset = (label, vals) =>
            {
                var b = Ui.Ghost(label, (s, e) =>
                {
                    for (int i = 0; i < 6; i++) { c.Dpi[i] = vals[i]; c.DpiOn[i] = true; }
                    c.Sanitize(); State.Edited(); ShowPage("dpi");
                });
                b.Margin = new Thickness(0, 0, 8, 8);
                presets.Children.Add(b);
            };
            preset("Padrão (800 – 26000)", new[] { 800, 1600, 2400, 3200, 4800, 26000 });
            preset("Jogos FPS (400 – 3200)", new[] { 400, 800, 1200, 1600, 2400, 3200 });
            preset("Escritório (800 – 6400)", new[] { 800, 1200, 1600, 2400, 3200, 6400 });
            preset("Alta resolução (1600 – 26000)", new[] { 1600, 3200, 6400, 12800, 19200, 26000 });
            var presetCard = Ui.Card(Ui.Stack(Orientation.Vertical, Ui.Caption("Predefinições"), presets), 24);
            presetCard.Margin = new Thickness(0, 16, 0, 0);
            root.Children.Add(presetCard);
            return root;
        }

        Grid DpiGrid()
        {
            var g = new Grid();
            foreach (var w in new double[] { 56, 110, -1, 104, 56, 60 })
                g.ColumnDefinitions.Add(w < 0 ? new ColumnDefinition() : new ColumnDefinition { Width = new GridLength(w) });
            return g;
        }

        // ============================================================ BOTÕES
        FrameworkElement PageButtons()
        {
            var c = State.Config;
            var root = new StackPanel();
            root.Children.Add(Header("Botões", "Clique em um botão no desenho ou na lista e escolha o que ele faz."));

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(330) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());

            var diagram = new MouseDiagram(); diagram.Selected = selectedSlot; diagram.HorizontalAlignment = HorizontalAlignment.Center;
            var reset = Ui.Ghost("Restaurar botões padrão", (s, e) =>
            {
                if (!Ui.Confirm(this, "Restaurar botões", "Todos os botões voltam para a função de fábrica. As macros salvas não são apagadas.", "Restaurar")) return;
                var d = new MouseConfig();
                for (int i = 0; i < 18; i++) c.Buttons[i] = d.Buttons[i];
                State.Edited(); ShowPage("buttons");
            });
            reset.Margin = new Thickness(0, 12, 0, 0); reset.HorizontalAlignment = HorizontalAlignment.Center;
            var leftCard = Ui.Card(Ui.Stack(Orientation.Vertical, diagram, reset), 20);
            grid.Children.Add(leftCard);

            var list = new StackPanel();
            var editorHost = new ContentControl();
            var rowsBySlot = new Dictionary<int, Border>();
            Action<int> select = null;
            select = slot =>
            {
                selectedSlot = slot; diagram.Selected = slot; diagram.InvalidateVisual();
                foreach (var kv in rowsBySlot)
                {
                    kv.Value.Background = kv.Key == slot ? Ui.B("#33E63946") : Ui.CardHi;
                    kv.Value.BorderBrush = kv.Key == slot ? Ui.Accent : Ui.Line;
                }
                editorHost.Content = ButtonEditor(slot, () => select(slot));
            };
            foreach (var pb in MouseConfig.Physical)
            {
                var p = pb;
                var b = c.Buttons[p.Slot];
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                var nm = Ui.Stack(Orientation.Vertical, Ui.T(p.Name, 13.5, Ui.Text, FontWeights.SemiBold), Ui.T(p.Hint, 11, Ui.Muted, FontWeights.Normal));
                var val = Ui.T(b.Describe(), 13, Ui.Text, FontWeights.Normal); val.VerticalAlignment = VerticalAlignment.Center;
                val.TextTrimming = TextTrimming.CharacterEllipsis; val.TextWrapping = TextWrapping.NoWrap;
                Grid.SetColumn(val, 1);
                g.Children.Add(nm); g.Children.Add(val);
                var row = new Border(); row.CornerRadius = new CornerRadius(10); row.Padding = new Thickness(14, 9, 14, 9); row.Margin = new Thickness(0, 0, 0, 6);
                row.BorderThickness = new Thickness(1); row.Cursor = Cursors.Hand; row.Child = g;
                row.MouseLeftButtonUp += (s, e) => select(p.Slot);
                rowsBySlot[p.Slot] = row;
                list.Children.Add(row);
            }
            diagram.SlotClicked += slot => select(slot);
            var rightStack = Ui.Stack(Orientation.Vertical, Ui.Card(Ui.Stack(Orientation.Vertical, Ui.Caption("Botões do mouse"), list), 20), Ui.Spacer(16), editorHost);
            Grid.SetColumn(rightStack, 2);
            grid.Children.Add(rightStack);
            root.Children.Add(grid);
            if (!rowsBySlot.ContainsKey(selectedSlot)) selectedSlot = 0;
            select(selectedSlot);
            return root;
        }

        FrameworkElement ButtonEditor(int slot, Action reselect)
        {
            var c = State.Config;
            var b = c.Buttons[slot];
            PhysicalButton pb = null; foreach (var x in MouseConfig.Physical) if (x.Slot == slot) pb = x;
            var stack = new StackPanel();
            stack.Children.Add(Ui.Caption("Função do " + (pb != null ? pb.Name.ToLowerInvariant() : "botão")));

            var cur = FuncCatalog.Get(b.Func);
            string curCat = cur != null ? cur.Category : "Mouse";
            var funcCombo = new ComboBox(); funcCombo.FontFamily = Ui.Font; funcCombo.Width = 300;
            var catCombo = Ui.Combo(new List<object>(FuncCatalog.Categories), curCat, sel =>
            {
                string cat = (string)sel;
                funcCombo.Items.Clear();
                foreach (var f in FuncCatalog.InCategory(cat)) funcCombo.Items.Add(f);
                var keep = FuncCatalog.Get(c.Buttons[slot].Func);
                if (keep != null && keep.Category == cat) funcCombo.SelectedItem = keep;
                else if (funcCombo.Items.Count == 1) funcCombo.SelectedIndex = 0;
            });
            catCombo.Width = 220; catCombo.Margin = new Thickness(0, 0, 10, 0);
            foreach (var f in FuncCatalog.InCategory(curCat)) funcCombo.Items.Add(f);
            if (cur != null) funcCombo.SelectedItem = cur;
            funcCombo.SelectionChanged += (s, e) =>
            {
                var f = funcCombo.SelectedItem as FuncDef;
                if (f == null || f.Id == c.Buttons[slot].Func) return;
                if (slot == 0 && f.Id != 1 && !HasLeftClickElsewhere(c, slot))
                {
                    if (!Ui.Confirm(this, "Remover o clique esquerdo?", "Nenhum outro botão vai fazer clique esquerdo. Você ainda poderá usar o teclado para voltar aqui, mas o mouse fica sem clique principal.", "Alterar mesmo assim"))
                    { reselect(); return; }
                }
                c.Buttons[slot].Func = f.Id;
                if (f.Id == FuncCatalog.MacroFunc && string.IsNullOrEmpty(c.Buttons[slot].MacroName) && c.Macros.Count > 0) c.Buttons[slot].MacroName = c.Macros[0].Name;
                State.Edited();
                ShowPage("buttons");
            };
            stack.Children.Add(Ui.Stack(Orientation.Horizontal, catCombo, funcCombo));

            if (b.Func == FuncCatalog.Shortcut)
            {
                stack.Children.Add(Ui.Spacer(16));
                stack.Children.Add(Ui.Caption("Combinação de teclas"));
                var cap = Ui.Box(HidKeys.ComboText(b.Mod, b.Key), 300); cap.IsReadOnly = true; cap.Cursor = Cursors.Hand;
                cap.ToolTip = "Clique aqui e pressione a combinação desejada";
                cap.GotKeyboardFocus += (s, e) => { cap.Text = "Pressione a combinação..."; };
                cap.LostKeyboardFocus += (s, e) => { cap.Text = HidKeys.ComboText(c.Buttons[slot].Mod, c.Buttons[slot].Key); };
                cap.PreviewKeyDown += (s, e) =>
                {
                    e.Handled = true;
                    Key k = e.Key == Key.System ? e.SystemKey : e.Key;
                    int hid = HidKeys.FromVk(KeyInterop.VirtualKeyFromKey(k));
                    int mod = 0;
                    if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) mod |= 1;
                    if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) mod |= 2;
                    if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0) mod |= 4;
                    if ((Keyboard.Modifiers & ModifierKeys.Windows) != 0) mod |= 8;
                    if (hid == 0) return;
                    if (HidKeys.IsModifier(hid)) { cap.Text = HidKeys.ComboText(mod, 0) + " + ..."; return; }
                    c.Buttons[slot].Mod = mod; c.Buttons[slot].Key = hid;
                    cap.Text = HidKeys.ComboText(mod, hid);
                    State.Edited();
                    Keyboard.ClearFocus();
                    reselect();
                };
                stack.Children.Add(cap);
                var hint = Ui.T("Funciona com Ctrl, Shift, Alt e Win combinados com uma tecla.", 12, Ui.Muted, FontWeights.Normal); hint.Margin = new Thickness(0, 6, 0, 0);
                stack.Children.Add(hint);
            }
            else if (b.Func == FuncCatalog.MacroFunc)
            {
                stack.Children.Add(Ui.Spacer(16));
                if (Protocol.MacroBase[slot] == 0)
                {
                    stack.Children.Add(Ui.T("Este botão não aceita macro no Fenner 8K. Use um dos botões 1 a 5.", 13, Ui.Amber, FontWeights.Normal));
                }
                else if (c.Macros.Count == 0)
                {
                    stack.Children.Add(Ui.T("Você ainda não tem macros.", 13, Ui.Muted, FontWeights.Normal));
                    var go = Ui.Primary("Criar uma macro", (s, e) => ShowPage("macros")); go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 10, 0, 0);
                    stack.Children.Add(go);
                }
                else
                {
                    stack.Children.Add(Ui.Caption("Macro"));
                    var names = new List<object>(); foreach (var m in c.Macros) names.Add(m.Name);
                    object selName = c.FindMacro(b.MacroName) != null ? (object)b.MacroName : null;
                    var mc = Ui.Combo(names, selName, sel => { c.Buttons[slot].MacroName = (string)sel; State.Edited(); reselect(); });
                    mc.Width = 300; mc.HorizontalAlignment = HorizontalAlignment.Left;
                    stack.Children.Add(mc);
                    stack.Children.Add(Ui.Spacer(16));
                    stack.Children.Add(Ui.Caption("Como reproduzir"));
                    var loops = Ui.Box(b.MacroLoops.ToString(), 70);
                    stack.Children.Add(Ui.Segmented(new[] { "Repetir N vezes", "Até apertar outra tecla", "Enquanto segurar" }, b.MacroMode, i => { c.Buttons[slot].MacroMode = i; State.Edited(); }));
                    var loopRow = Ui.Stack(Orientation.Horizontal, Ui.T("Repetições:", 13, Ui.Muted, FontWeights.Normal), loops);
                    ((TextBlock)loopRow.Children[0]).VerticalAlignment = VerticalAlignment.Center; loops.Margin = new Thickness(10, 0, 0, 0);
                    loops.LostFocus += (s, e) =>
                    {
                        int n; if (!int.TryParse(loops.Text, out n)) n = 1;
                        n = Math.Max(1, Math.Min(255, n)); loops.Text = n.ToString();
                        c.Buttons[slot].MacroLoops = n; State.Edited();
                    };
                    stack.Children.Add(loopRow);
                }
            }
            else if (cur != null)
            {
                var d = Ui.T(DescribeFunc(b.Func), 12.5, Ui.Muted, FontWeights.Normal); d.Margin = new Thickness(0, 12, 0, 0);
                stack.Children.Add(d);
            }
            return Ui.Card(stack, 20);
        }

        static bool HasLeftClickElsewhere(MouseConfig c, int except)
        {
            for (int i = 0; i < 18; i++) if (i != except && c.Buttons[i].Func == 1) return true;
            return false;
        }

        static string DescribeFunc(int id)
        {
            switch (id)
            {
                case 6: return "Alterna para o próximo estágio de DPI ligado.";
                case 7: return "Sobe um estágio de DPI.";
                case 8: return "Desce um estágio de DPI.";
                case 10: return "Repete cliques esquerdos enquanto o botão está pressionado.";
                case 22: return "Reduz o DPI temporariamente enquanto o botão está pressionado (modo sniper).";
                case 0: return "O botão não faz nada.";
            }
            return "";
        }

        // ============================================================ MACROS
        FrameworkElement PageMacros()
        {
            var c = State.Config;
            var root = new StackPanel();
            root.Children.Add(Header("Macros", "Grave sequências de teclas e depois atribua a um botão na página Botões."));
            if (selectedMacro >= c.Macros.Count) selectedMacro = c.Macros.Count - 1;

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(280) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());

            // lista
            var lb = new ListBox(); lb.MinHeight = 300; lb.MaxHeight = 460;
            foreach (var m in c.Macros)
            {
                var it = Ui.Stack(Orientation.Vertical, Ui.T(m.Name, 13.5, Ui.Text, FontWeights.SemiBold),
                    Ui.T(m.Events.Count + " eventos · " + m.TotalMs + " ms", 11, Ui.Muted, FontWeights.Normal));
                lb.Items.Add(it);
            }
            if (selectedMacro >= 0) lb.SelectedIndex = selectedMacro;
            lb.SelectionChanged += (s, e) => { if (lb.SelectedIndex >= 0 && lb.SelectedIndex != selectedMacro) { selectedMacro = lb.SelectedIndex; StopRecording(); ShowPage("macros"); } };
            var add = Ui.Primary("+ Nova macro", (s, e) =>
            {
                var m = new Macro(); m.Name = UniqueMacroName("Macro");
                c.Macros.Add(m); selectedMacro = c.Macros.Count - 1; State.Edited(); ShowPage("macros");
            });
            add.HorizontalAlignment = HorizontalAlignment.Stretch;
            var dup = Ui.Ghost("Duplicar", (s, e) =>
            {
                if (selectedMacro < 0) return;
                var m = c.Macros[selectedMacro].Clone(); m.Name = UniqueMacroName(m.Name + " (cópia)");
                c.Macros.Add(m); selectedMacro = c.Macros.Count - 1; State.Edited(); ShowPage("macros");
            });
            var del = Ui.Ghost("Excluir", (s, e) =>
            {
                if (selectedMacro < 0) return;
                var m = c.Macros[selectedMacro];
                if (!Ui.Confirm(this, "Excluir macro", "Excluir \"" + m.Name + "\"? Botões que usam esta macro passam a ficar desativados.", "Excluir")) return;
                c.Macros.RemoveAt(selectedMacro);
                foreach (var b in c.Buttons) if (b.Func == FuncCatalog.MacroFunc && b.MacroName == m.Name) { b.Func = 0; b.MacroName = ""; }
                selectedMacro = Math.Min(selectedMacro, c.Macros.Count - 1);
                State.Edited(); ShowPage("macros");
            });
            dup.Margin = new Thickness(0, 0, 8, 0);
            var listButtons = Ui.Stack(Orientation.Horizontal, dup, del); listButtons.Margin = new Thickness(0, 10, 0, 0);
            var leftCard = Ui.Card(Ui.Stack(Orientation.Vertical, Ui.Caption("Suas macros"), add, Ui.Spacer(10),
                c.Macros.Count == 0 ? (UIElement)Ui.T("Nenhuma macro ainda.", 12.5, Ui.Muted, FontWeights.Normal) : lb, listButtons), 18);
            grid.Children.Add(leftCard);

            // editor
            FrameworkElement editor;
            if (selectedMacro < 0 || selectedMacro >= c.Macros.Count)
            {
                editor = Ui.Card(Ui.Stack(Orientation.Vertical,
                    Ui.T("Crie uma macro para começar", 16, Ui.Text, FontWeights.SemiBold), Ui.Spacer(6),
                    Ui.T("Use \"Gravar\" e digite a sequência no teclado. Os atrasos entre as teclas são gravados também.", 13, Ui.Muted, FontWeights.Normal)), 24);
            }
            else editor = MacroEditor(c.Macros[selectedMacro]);
            Grid.SetColumn(editor, 2);
            grid.Children.Add(editor);
            root.Children.Add(grid);
            return root;
        }

        string UniqueMacroName(string baseName)
        {
            string n = baseName; int i = 2;
            while (State.Config.FindMacro(n) != null) n = baseName + " " + (i++);
            return n;
        }

        FrameworkElement MacroEditor(Macro m)
        {
            var c = State.Config;
            var stack = new StackPanel();
            stack.Children.Add(Ui.Caption("Nome"));
            var name = Ui.Box(m.Name, 320); name.HorizontalAlignment = HorizontalAlignment.Left;
            name.LostFocus += (s, e) =>
            {
                string nn = name.Text.Trim(); if (nn.Length == 0 || nn == m.Name) { name.Text = m.Name; return; }
                if (c.FindMacro(nn) != null) nn = UniqueMacroName(nn);
                foreach (var b in c.Buttons) if (b.MacroName == m.Name) b.MacroName = nn;
                m.Name = nn; State.Edited(); ShowPage("macros");
            };
            stack.Children.Add(name);
            stack.Children.Add(Ui.Spacer(16));

            var events = new ListBox(); events.MinHeight = 240; events.MaxHeight = 380;
            var summary = Ui.T("", 12, Ui.Muted, FontWeights.Normal);
            var recBtn = Ui.Primary("● Gravar", null);
            bool realDelays = true;
            Action fill = null;
            fill = () =>
            {
                int keep = events.SelectedIndex;
                events.Items.Clear();
                for (int i = 0; i < m.Events.Count; i++)
                {
                    var ev = m.Events[i]; int idx = i;
                    var g = new Grid();
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
                    g.ColumnDefinitions.Add(new ColumnDefinition());
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var icon = Ui.T(ev.Type == 1 ? "↓" : ev.Type == 2 ? "↑" : "↔", 14, ev.Type == 1 ? Ui.Accent : Ui.Muted, FontWeights.Bold);
                    var desc = Ui.T(ev.Describe(), 13, Ui.Text, FontWeights.Normal); desc.VerticalAlignment = VerticalAlignment.Center;
                    var delay = Ui.Box(ev.Delay.ToString(), 70); delay.Height = 28; delay.TextAlignment = TextAlignment.Right;
                    delay.LostFocus += (s, e) =>
                    {
                        int d; if (!int.TryParse(delay.Text, out d)) d = ev.Delay;
                        d = Math.Max(0, Math.Min(25000, d)); delay.Text = d.ToString();
                        if (d != ev.Delay) { ev.Delay = d; State.Edited(); UpdateSummary(m, summary); }
                    };
                    var ms = Ui.T("ms", 12, Ui.Muted, FontWeights.Normal); ms.VerticalAlignment = VerticalAlignment.Center; ms.Margin = new Thickness(6, 0, 0, 0);
                    var right = Ui.Stack(Orientation.Horizontal, delay, ms);
                    Grid.SetColumn(desc, 1); Grid.SetColumn(right, 2);
                    g.Children.Add(icon); g.Children.Add(desc); g.Children.Add(right);
                    events.Items.Add(g);
                }
                if (keep >= 0 && keep < events.Items.Count) events.SelectedIndex = keep;
                if (recording && events.Items.Count > 0) events.ScrollIntoView(events.Items[events.Items.Count - 1]);
                UpdateSummary(m, summary);
            };

            recBtn.Click += (s, e) =>
            {
                if (recording) { StopRecording(); recBtn.Content = "● Gravar"; fill(); State.Edited(); return; }
                recording = true; recordTarget = m; lastRecord = DateTime.MinValue; recordRefresh = fill; recordRealDelays = realDelays;
                recBtn.Content = "■ Parar gravação";
                Keyboard.Focus(recBtn);
                ShowToast("Gravando: digite no teclado. Clique em \"Parar gravação\" quando terminar.", true);
            };
            var delayToggle = Ui.Switch(true, v => { realDelays = v; recordRealDelays = v; });
            var delayLabel = Ui.T("Gravar atrasos reais", 12.5, Ui.Muted, FontWeights.Normal); delayLabel.VerticalAlignment = VerticalAlignment.Center; delayLabel.Margin = new Thickness(8, 0, 0, 0);
            Func<string, RoutedEventHandler, Button> tool = (label, h) => { var b = Ui.Ghost(label, h); b.Margin = new Thickness(0, 0, 8, 8); return b; };
            var tools = new WrapPanel();
            recBtn.Margin = new Thickness(0, 0, 8, 8);
            tools.Children.Add(recBtn);
            tools.Children.Add(tool("Remover", (s, e) =>
            {
                int i = events.SelectedIndex; if (i < 0) return;
                m.Events.RemoveAt(i); State.Edited(); fill();
                if (events.Items.Count > 0) events.SelectedIndex = Math.Min(i, events.Items.Count - 1);
            }));
            tools.Children.Add(tool("↑ Subir", (s, e) =>
            {
                int i = events.SelectedIndex; if (i <= 0) return;
                var x = m.Events[i]; m.Events.RemoveAt(i); m.Events.Insert(i - 1, x); State.Edited(); fill(); events.SelectedIndex = i - 1;
            }));
            tools.Children.Add(tool("↓ Descer", (s, e) =>
            {
                int i = events.SelectedIndex; if (i < 0 || i >= m.Events.Count - 1) return;
                var x = m.Events[i]; m.Events.RemoveAt(i); m.Events.Insert(i + 1, x); State.Edited(); fill(); events.SelectedIndex = i + 1;
            }));
            tools.Children.Add(tool("Atrasos = 20 ms", (s, e) => { foreach (var ev in m.Events) ev.Delay = 20; State.Edited(); fill(); }));
            tools.Children.Add(tool("Limpar", (s, e) =>
            {
                if (m.Events.Count == 0 || !Ui.Confirm(this, "Limpar macro", "Apagar todos os eventos desta macro?", "Limpar")) return;
                m.Events.Clear(); State.Edited(); fill();
            }));
            stack.Children.Add(tools);
            var opt = Ui.Stack(Orientation.Horizontal, delayToggle, delayLabel); opt.Margin = new Thickness(0, 0, 0, 12);
            stack.Children.Add(opt);
            var evFrame = new Border(); evFrame.Background = Ui.B("#15171C"); evFrame.CornerRadius = new CornerRadius(12); evFrame.Padding = new Thickness(6); evFrame.Child = events;
            stack.Children.Add(evFrame);
            summary.Margin = new Thickness(0, 10, 0, 0);
            stack.Children.Add(summary);

            fill();
            return Ui.Card(stack, 22);
        }

        bool recordRealDelays = true;

        void UpdateSummary(Macro m, TextBlock t)
        {
            bool trunc;
            var packets = Protocol.Macro(m, 0, 1, 1, out trunc);
            int used = Math.Min(packets.Count, Protocol.MacroPagesPerSlot);
            string mem = trunc ? "longa demais: será cortada ao gravar" : "usa " + used + " de " + Protocol.MacroPagesPerSlot + " páginas de memória";
            t.Text = m.Events.Count + " eventos · " + m.TotalMs + " ms no total · " + mem;
            t.Foreground = trunc ? Ui.Amber : Ui.Muted;
        }

        void OnRecordKey(object sender, KeyEventArgs e)
        {
            if (!recording || recordTarget == null) return;
            if (e.IsRepeat) { e.Handled = true; return; }
            Key k = e.Key == Key.System ? e.SystemKey : e.Key;
            int hid = HidKeys.FromVk(KeyInterop.VirtualKeyFromKey(k));
            e.Handled = true;
            if (hid == 0) return;
            if (recordTarget.Events.Count >= 180) { ShowToast("Limite de eventos atingido.", false); return; }
            var now = DateTime.Now;
            if (recordTarget.Events.Count > 0 && lastRecord != DateTime.MinValue)
            {
                var prev = recordTarget.Events[recordTarget.Events.Count - 1];
                prev.Delay = recordRealDelays ? Math.Max(2, Math.Min(25000, (int)(now - lastRecord).TotalMilliseconds)) : 20;
            }
            var ev = new MacroEvent(); ev.Type = e.IsDown ? 1 : 2; ev.Key = hid; ev.Delay = 20;
            recordTarget.Events.Add(ev);
            lastRecord = now;
            if (recordRefresh != null) recordRefresh();
        }

        void StopRecording()
        {
            if (!recording) return;
            recording = false; recordTarget = null;
            State.Edited();
        }

        // ============================================================ DESEMPENHO
        FrameworkElement PagePerformance()
        {
            var c = State.Config;
            var root = new StackPanel();
            root.Children.Add(Header("Desempenho", "Sensor, taxa de polling e resposta dos botões."));

            var poll = new StackPanel();
            poll.Children.Add(Ui.Caption("Taxa de polling"));
            var rates = new string[7]; for (int i = 0; i < 7; i++) rates[i] = MouseConfig.PollingRates[i] + " Hz";
            poll.Children.Add(Ui.Segmented(rates, c.PollingHs, i => { c.PollingHs = i; State.Edited(); }));
            poll.Children.Add(Ui.T("Acima de 1000 Hz só funciona no receptor 8K, com mais uso de CPU e de bateria.", 12, Ui.Muted, FontWeights.Normal));
            root.Children.Add(Ui.Card(poll, 24));

            var sensor = new StackPanel();
            sensor.Children.Add(Ui.Caption("Sensor"));
            sensor.Children.Add(Ui.SettingRow("Distância de levantamento (LOD)", "Altura em que o sensor para de ler ao levantar o mouse.",
                Ui.Segmented(new[] { "1 mm", "2 mm" }, c.Lod, i => { c.Lod = i; State.Edited(); })));
            sensor.Children.Add(Ui.Divider());
            sensor.Children.Add(Ui.SettingRow("Controle de ondulação (ripple control)", "Suaviza o tremor do sensor em DPIs altos.",
                Ui.Switch(c.Ripple == 1, v => { c.Ripple = v ? 1 : 0; State.Edited(); })));
            sensor.Children.Add(Ui.Divider());
            sensor.Children.Add(Ui.SettingRow("Correção de linha (angle snapping)", "Endireita movimentos quase retos. Costuma atrapalhar em jogos.",
                Ui.Switch(c.AngleSnap == 1, v => { c.AngleSnap = v ? 1 : 0; State.Edited(); })));
            sensor.Children.Add(Ui.Divider());
            sensor.Children.Add(Ui.SettingRow("Sincronização de movimento (motion sync)", "Alinha as leituras do sensor com o polling, deixando o movimento mais consistente.",
                Ui.Switch(c.MotionSync == 1, v => { c.MotionSync = v ? 1 : 0; State.Edited(); })));
            var sensorCard = Ui.Card(sensor, 24); sensorCard.Margin = new Thickness(0, 16, 0, 0);
            root.Children.Add(sensorCard);

            var deb = new StackPanel();
            deb.Children.Add(Ui.Caption("Tempo de resposta dos botões (debounce)"));
            var val = Ui.T((c.Debounce * 2) + " ms", 22, Ui.Text, FontWeights.Bold);
            var sl = Ui.NewSlider(1, 25, c.Debounce, 1, v => { c.Debounce = (int)v; val.Text = ((int)v * 2) + " ms"; State.Edited(); });
            sl.Margin = new Thickness(0, 8, 0, 4);
            deb.Children.Add(val); deb.Children.Add(sl);
            deb.Children.Add(Ui.T("Valores baixos respondem mais rápido; valores altos evitam cliques duplos acidentais.", 12, Ui.Muted, FontWeights.Normal));
            var debCard = Ui.Card(deb, 24); debCard.Margin = new Thickness(0, 16, 0, 0);
            root.Children.Add(debCard);
            return root;
        }

        // ============================================================ ENERGIA
        static string HalfMinutes(int v)
        {
            double min = v * 0.5;
            if (min < 1) return "30 s";
            return (min % 1 == 0 ? ((int)min).ToString() : min.ToString("0.0")) + " min";
        }

        FrameworkElement PagePower()
        {
            var c = State.Config; var s = State.Settings;
            var root = new StackPanel();
            root.Children.Add(Header("Energia", "Tempo para o mouse dormir e avisos de bateria."));

            var sleep = new StackPanel();
            sleep.Children.Add(Ui.Caption("Economia de energia"));
            var lightVal = Ui.T(HalfMinutes(c.SleepLight), 18, Ui.Text, FontWeights.Bold);
            var l1 = Ui.NewSlider(1, 60, c.SleepLight, 1, v => { c.SleepLight = (int)v; lightVal.Text = HalfMinutes((int)v); State.Edited(); });
            sleep.Children.Add(Ui.SettingRow("Repouso leve", "Tempo parado até o mouse entrar no primeiro nível de economia.", lightVal));
            sleep.Children.Add(l1);
            sleep.Children.Add(Ui.Divider());
            var deepVal = Ui.T(c.SleepDeep + " min", 18, Ui.Text, FontWeights.Bold);
            var l2 = Ui.NewSlider(1, 60, c.SleepDeep, 1, v => { c.SleepDeep = (int)v; deepVal.Text = (int)v + " min"; State.Edited(); });
            sleep.Children.Add(Ui.SettingRow("Repouso profundo", "Tempo parado até o mouse dormir de vez (acorda com um clique).", deepVal));
            sleep.Children.Add(l2);
            root.Children.Add(Ui.Card(sleep, 24));

            var notif = new StackPanel();
            notif.Children.Add(Ui.Caption("Avisos de bateria"));
            int[] th = { 10, 15, 20, 30 };
            int sel = Array.IndexOf(th, s.LowThreshold); if (sel < 0) sel = 2;
            notif.Children.Add(Ui.SettingRow("Avisar quando chegar a", "Uma notificação do Windows aparece uma vez por descarga.",
                Ui.Segmented(new[] { "10%", "15%", "20%", "30%" }, sel, i =>
                {
                    s.LowThreshold = th[i]; s.CriticalThreshold = Math.Min(10, th[i] - 5); s.Save();
                })));
            notif.Children.Add(Ui.Divider());
            notif.Children.Add(Ui.SettingRow("Avisar quando terminar de carregar", null,
                Ui.Switch(s.NotifyFull, v => { s.NotifyFull = v; s.Save(); })));
            notif.Children.Add(Ui.Divider());
            var test = Ui.Ghost("Testar notificação", (o, e) => { if (State.Notify != null) State.Notify("Teste do Fenner Control", "As notificações estão funcionando.", 0); });
            notif.Children.Add(Ui.SettingRow("Testar", "Mostra uma notificação de exemplo.", test));
            var nCard = Ui.Card(notif, 24); nCard.Margin = new Thickness(0, 16, 0, 0);
            root.Children.Add(nCard);
            return root;
        }

        // ============================================================ CONFIGURAÇÕES
        FrameworkElement PageSettings()
        {
            var c = State.Config;
            var root = new StackPanel();
            root.Children.Add(Header("Configurações", "Perfis, sincronização com o mouse e preferências do aplicativo."));

            // perfis
            var prof = new StackPanel();
            prof.Children.Add(Ui.Caption("Perfil"));
            var names = new List<object>(); foreach (var n in State.ProfileNames()) names.Add(n);
            if (!names.Contains(c.Name)) names.Add(c.Name);
            var combo = Ui.Combo(names, c.Name, sel =>
            {
                string n = (string)sel; if (n == State.Config.Name) return;
                State.SwitchProfile(n); ShowToast("Perfil \"" + n + "\" carregado. Clique em Aplicar no mouse para gravar.", true); ShowPage("settings");
            });
            combo.Width = 320; combo.HorizontalAlignment = HorizontalAlignment.Left;
            prof.Children.Add(combo);
            var pb = new WrapPanel(); pb.Margin = new Thickness(0, 12, 0, 0);
            Func<string, RoutedEventHandler, Button> btn = (t, h) => { var b = Ui.Ghost(t, h); b.Margin = new Thickness(0, 0, 8, 8); return b; };
            pb.Children.Add(btn("Novo", (s, e) =>
            {
                var n = Ui.Prompt(this, "Novo perfil", "Nome do perfil (começa com as configurações de fábrica):", "Novo perfil");
                if (string.IsNullOrWhiteSpace(n)) return;
                State.NewProfile(n.Trim(), false); ShowPage("settings");
            }));
            pb.Children.Add(btn("Duplicar", (s, e) =>
            {
                var n = Ui.Prompt(this, "Duplicar perfil", "Nome da cópia:", c.Name + " (cópia)");
                if (string.IsNullOrWhiteSpace(n)) return;
                State.NewProfile(n.Trim(), true); ShowPage("settings");
            }));
            pb.Children.Add(btn("Renomear", (s, e) =>
            {
                var n = Ui.Prompt(this, "Renomear perfil", "Novo nome:", c.Name);
                if (string.IsNullOrWhiteSpace(n)) return;
                State.RenameProfile(n); ShowPage("settings");
            }));
            pb.Children.Add(btn("Excluir", (s, e) =>
            {
                if (!Ui.Confirm(this, "Excluir perfil", "Excluir o perfil \"" + c.Name + "\"?", "Excluir")) return;
                if (!State.DeleteProfile()) ShowToast("Não dá para excluir o único perfil.", false);
                ShowPage("settings");
            }));
            pb.Children.Add(btn("Exportar...", (s, e) =>
            {
                var d = new Microsoft.Win32.SaveFileDialog(); d.FileName = c.Name + ".fenner"; d.Filter = "Perfil do Fenner Control (*.fenner)|*.fenner";
                if (d.ShowDialog(this) == true) { c.SaveTo(d.FileName); ShowToast("Perfil exportado.", true); }
            }));
            pb.Children.Add(btn("Importar arquivo...", (s, e) =>
            {
                var d = new Microsoft.Win32.OpenFileDialog(); d.Filter = "Perfil do Fenner Control (*.fenner;*.ini)|*.fenner;*.ini";
                if (d.ShowDialog(this) != true) return;
                try
                {
                    var imp = MouseConfig.LoadFrom(d.FileName);
                    imp.Name = State.UniqueProfileName(imp.Name);
                    imp.SaveTo(State.ProfilePath(imp.Name));
                    State.SwitchProfile(imp.Name); ShowPage("settings");
                }
                catch (Exception ex) { Ui.Info(this, "Não foi possível importar", ex.Message); }
            }));
            pb.Children.Add(btn("Importar do software original", (s, e) =>
            {
                var list = MouseConfig.ImportLegacy(AppPaths.LegacyProfiles);
                if (list.Count == 0) { Ui.Info(this, "Nada encontrado", "Não encontrei perfis em " + AppPaths.LegacyProfiles + "."); return; }
                string last = null;
                foreach (var p in list) { p.Name = State.UniqueProfileName(p.Name + " (original)"); p.SaveTo(State.ProfilePath(p.Name)); last = p.Name; }
                State.SwitchProfile(last); ShowToast(list.Count + " perfil(is) importado(s).", true); ShowPage("settings");
            }));
            prof.Children.Add(pb);
            root.Children.Add(Ui.Card(prof, 24));

            // mouse
            var mouse = new StackPanel();
            mouse.Children.Add(Ui.Caption("Mouse"));
            mouse.Children.Add(Ui.SettingRow("Enviar tudo de novo", "Grava todas as configurações deste perfil no mouse, mesmo as que não mudaram.",
                Ui.Ghost("Enviar tudo", (s, e) => State.Apply(true, false))));
            mouse.Children.Add(Ui.Divider());
            mouse.Children.Add(Ui.SettingRow("Restaurar padrão de fábrica", "Volta o mouse e este perfil para as configurações originais. As macros salvas continuam na lista.",
                Ui.Ghost("Restaurar", (s, e) =>
                {
                    if (!Ui.Confirm(this, "Restaurar padrão de fábrica", "O mouse volta às configurações de fábrica e este perfil também. Continuar?", "Restaurar")) return;
                    var d = new MouseConfig(); d.Name = c.Name; d.Macros = c.Macros;
                    State.Config = d; State.SaveConfig();
                    State.Apply(true, true);
                    ShowPage("settings");
                })));
            mouse.Children.Add(Ui.Divider());
            mouse.Children.Add(Ui.SettingRow("Software original", "Abre o programa da PCYES (pede permissão de administrador).",
                Ui.Ghost("Abrir", (s, e) =>
                {
                    try { Process.Start(AppPaths.LegacyExe); }
                    catch (Exception ex) { Ui.Info(this, "Não foi possível abrir", ex.Message); }
                })));
            var mCard = Ui.Card(mouse, 24); mCard.Margin = new Thickness(0, 16, 0, 0);
            root.Children.Add(mCard);

            // app
            var app = new StackPanel();
            app.Children.Add(Ui.Caption("Aplicativo"));
            app.Children.Add(Ui.SettingRow("Iniciar com o Windows", "Abre minimizado na bandeja, perto do relógio.",
                Ui.Switch(AppSettings.StartWithWindows, v => { AppSettings.StartWithWindows = v; })));
            app.Children.Add(Ui.Divider());
            app.Children.Add(Ui.SettingRow("Pasta de dados", "Perfis, histórico de bateria e registro de comunicação com o mouse.",
                Ui.Ghost("Abrir pasta", (s, e) => { try { Process.Start("explorer.exe", "\"" + AppPaths.Dir + "\""); } catch { } })));
            var aCard = Ui.Card(app, 24); aCard.Margin = new Thickness(0, 16, 0, 0);
            root.Children.Add(aCard);

            var about = Ui.T("Fenner Control 2.0 · projeto pessoal, sem vínculo com a PCYES. O protocolo foi mapeado a partir do software original para uso próprio.", 11.5, Ui.Dim, FontWeights.Normal);
            about.Margin = new Thickness(4, 18, 0, 0);
            root.Children.Add(about);
            return root;
        }
    }
}
