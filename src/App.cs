// Fenner Control - estado do aplicativo, aplicação no mouse, bandeja e ponto de entrada
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;

namespace FennerControl
{
    public static class State
    {
        public static MouseConfig Config;
        public static MouseConfig Applied;      // o que acreditamos estar gravado no mouse
        public static AppSettings Settings;
        public static History History = new History();
        public static MouseLink Link = new MouseLink();
        public static Dispatcher UI;

        public static int Battery = -1;
        public static ChargeState Charge = ChargeState.Unknown;
        public static DateTime LastReport = DateTime.MinValue;
        public static bool LinkUp;
        public static string LinkText = "Procurando receptor...";
        public static int LiveStage = -1;
        public static bool Busy;
        public static string BusyText = "";

        public static event Action Changed;          // configuração editada
        public static event Action LiveUpdated;      // bateria / conexão / estágio
        public static event Action<string, bool> ApplyFinished;

        public static string Estimate = "Calculando...";
        static bool notifiedLow, notifiedCritical, notifiedFull;
        public static Action<string, string, int> Notify;   // título, texto, 0 info 1 aviso 2 erro

        public static bool Stale { get { return Battery < 0 || (DateTime.Now - LastReport).TotalSeconds > 12; } }
        public static bool Charging { get { return Charge == ChargeState.Charging || Charge == ChargeState.Full; } }

        static string ApplyFile { get { return Path.Combine(AppPaths.Dir, "applied.ini"); } }

        public static void Init()
        {
            Settings = AppSettings.Load();
            History.Load();
            LoadActiveProfile();
            Link.BatteryChanged += (p, s) => Post(() => OnBattery(p, s));
            Link.ConnectionChanged += (ok, t) => Post(() => { LinkUp = ok; LinkText = t; Raise(LiveUpdated); });
            Link.DpiStageChanged += st => Post(() =>
            {
                LiveStage = st;
                if (st >= 0 && st < 8 && Config.DpiOn[st])
                {
                    Config.CurrentStage = st; Applied.CurrentStage = st;
                    SaveConfig();
                    Raise(Changed);
                }
                Raise(LiveUpdated);
            });
            Link.PollingChanged += (lo, hi) => Post(() =>
            {
                if (hi >= 0 && hi <= 6) { Config.PollingHs = hi; Applied.PollingHs = hi; SaveConfig(); Raise(Changed); }
            });
            Link.Start();
        }

        static void Post(Action a) { if (UI != null) UI.BeginInvoke(a); }
        static void Raise(Action e) { if (e != null) e(); }

        // ------------------------------------------------ perfis
        public static string ProfilePath(string name)
        {
            foreach (char ch in Path.GetInvalidFileNameChars()) name = name.Replace(ch, '_');
            return Path.Combine(AppPaths.ProfilesDir, name + ".ini");
        }

        public static List<string> ProfileNames()
        {
            var l = new List<string>();
            foreach (var f in Directory.GetFiles(AppPaths.ProfilesDir, "*.ini"))
            {
                try { l.Add(MouseConfig.LoadFrom(f).Name); } catch { }
            }
            l.Sort(StringComparer.CurrentCultureIgnoreCase);
            return l;
        }

        static void LoadActiveProfile()
        {
            MouseConfig cfg = null;
            if (!string.IsNullOrEmpty(Settings.ActiveProfile) && File.Exists(ProfilePath(Settings.ActiveProfile)))
            {
                try { cfg = MouseConfig.LoadFrom(ProfilePath(Settings.ActiveProfile)); } catch (Exception ex) { Log.W("Perfil inválido: " + ex.Message); }
            }
            if (cfg == null)
            {
                // primeira execução: importa a configuração atual do software original
                try
                {
                    var imported = MouseConfig.ImportLegacy(AppPaths.LegacyProfiles);
                    if (imported.Count > 0)
                    {
                        foreach (var c in imported)
                        {
                            if (!File.Exists(ProfilePath(c.Name))) c.SaveTo(ProfilePath(c.Name));
                        }
                        cfg = imported[imported.Count - 1];
                        Log.W("Importados " + imported.Count + " perfil(is) do software original");
                    }
                }
                catch (Exception ex) { Log.W("Falha ao importar pro.data: " + ex.Message); }
            }
            if (cfg == null) cfg = new MouseConfig();
            Config = cfg;
            Settings.ActiveProfile = cfg.Name; Settings.Save();
            SaveConfig();
            try { Applied = File.Exists(ApplyFile) ? MouseConfig.LoadFrom(ApplyFile) : Config.Clone(); }
            catch { Applied = Config.Clone(); }
        }

        public static void SwitchProfile(string name)
        {
            if (!File.Exists(ProfilePath(name))) return;
            SaveConfig();
            Config = MouseConfig.LoadFrom(ProfilePath(name));
            Settings.ActiveProfile = Config.Name; Settings.Save();
            Raise(Changed);
        }

        public static void NewProfile(string name, bool copyCurrent)
        {
            var c = copyCurrent ? Config.Clone() : new MouseConfig();
            c.Name = UniqueProfileName(name);
            SaveConfig();
            Config = c; SaveConfig();
            Settings.ActiveProfile = c.Name; Settings.Save();
            Raise(Changed);
        }

        public static string UniqueProfileName(string name)
        {
            string n = name; int i = 2;
            while (File.Exists(ProfilePath(n))) n = name + " " + (i++);
            return n;
        }

        public static void RenameProfile(string newName)
        {
            newName = newName.Trim(); if (newName.Length == 0 || newName == Config.Name) return;
            string old = ProfilePath(Config.Name);
            newName = UniqueProfileName(newName);
            Config.Name = newName;
            SaveConfig();
            try { if (File.Exists(old)) File.Delete(old); } catch { }
            Settings.ActiveProfile = newName; Settings.Save();
            Raise(Changed);
        }

        public static bool DeleteProfile()
        {
            var names = ProfileNames();
            if (names.Count <= 1) return false;
            try { File.Delete(ProfilePath(Config.Name)); } catch { }
            names.Remove(Config.Name);
            Config = MouseConfig.LoadFrom(ProfilePath(names[0]));
            Settings.ActiveProfile = Config.Name; Settings.Save();
            Raise(Changed);
            return true;
        }

        public static void SaveConfig()
        {
            try { Config.SaveTo(ProfilePath(Config.Name)); } catch (Exception ex) { Log.W("Falha ao salvar perfil: " + ex.Message); }
        }

        public static void Edited()
        {
            SaveConfig();
            Raise(Changed);
        }

        // ------------------------------------------------ diferenças e aplicação
        static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        public class Job { public string Label; public List<byte[]> Reports = new List<byte[]>(); public int DelayBetween; public int DelayAfter; }

        static List<Job> BuildJobs(MouseConfig target, MouseConfig current, bool all, List<string> warnings)
        {
            var jobs = new List<Job>();
            Action<string, byte[], byte[]> single = (label, now, before) =>
            {
                if (all || before == null || !Same(now, before))
                {
                    var j = new Job(); j.Label = label; j.Reports.Add(now); j.DelayAfter = 400;
                    jobs.Add(j);
                }
            };
            single("DPI e sensor", Protocol.Dpi(target), current == null ? null : Protocol.Dpi(current));
            single("Energia e debounce", Protocol.Power(target), current == null ? null : Protocol.Power(current));
            single("Taxa de polling", Protocol.Polling(target), current == null ? null : Protocol.Polling(current));
            single("Botões", Protocol.Keys(target), current == null ? null : Protocol.Keys(current));

            for (int slot = 0; slot < 18; slot++)
            {
                var b = target.Buttons[slot];
                if (b.Func != FuncCatalog.MacroFunc) continue;
                int basePage = Protocol.MacroBase[slot];
                if (basePage == 0) { warnings.Add("O slot " + slot + " não aceita macro."); continue; }
                var m = target.FindMacro(b.MacroName);
                if (m == null) { warnings.Add("Macro \"" + b.MacroName + "\" não encontrada."); continue; }
                bool trunc;
                var packets = Protocol.Macro(m, b.MacroMode, b.MacroLoops, basePage, out trunc);
                if (trunc) warnings.Add("A macro \"" + m.Name + "\" é longa demais e foi cortada.");
                bool changed = all || current == null;
                if (!changed)
                {
                    var cb = current.Buttons[slot];
                    var cm = cb.Func == FuncCatalog.MacroFunc ? current.FindMacro(cb.MacroName) : null;
                    if (cm == null) changed = true;
                    else
                    {
                        bool t2;
                        var old = Protocol.Macro(cm, cb.MacroMode, cb.MacroLoops, basePage, out t2);
                        if (old.Count != packets.Count) changed = true;
                        else for (int i = 0; i < old.Count; i++) if (!Same(old[i], packets[i])) changed = true;
                    }
                }
                if (!changed) continue;
                var j = new Job(); j.Label = "Macro \"" + m.Name + "\""; j.DelayBetween = 200; j.DelayAfter = 500;
                j.Reports.AddRange(packets);
                jobs.Add(j);
            }
            return jobs;
        }

        public static bool IsDirty
        {
            get
            {
                if (Config == null || Applied == null) return false;
                var w = new List<string>();
                return BuildJobs(Config, Applied, false, w).Count > 0;
            }
        }

        public static List<string> PendingLabels()
        {
            var w = new List<string>(); var l = new List<string>();
            foreach (var j in BuildJobs(Config, Applied, false, w)) l.Add(j.Label);
            return l;
        }

        public static void Apply(bool all, bool factoryResetFirst)
        {
            if (Busy) return;
            var warnings = new List<string>();
            var target = Config.Clone();
            var jobs = BuildJobs(target, Applied, all || factoryResetFirst, warnings);
            if (factoryResetFirst)
            {
                var r = new Job(); r.Label = "Restaurar padrão"; r.Reports.Add(Protocol.FactoryReset()); r.DelayAfter = 1000;
                jobs.Insert(0, r);
            }
            if (jobs.Count == 0) { Raise2(ApplyFinished, "Nada para enviar: o mouse já está com estas configurações.", true); return; }
            Busy = true; BusyText = "Enviando..."; Raise(LiveUpdated);
            var t = new Thread(() =>
            {
                bool ok = true; string failed = null;
                try
                {
                    for (int ji = 0; ji < jobs.Count && ok; ji++)
                    {
                        var j = jobs[ji];
                        string label = j.Label;
                        Post(() => { BusyText = "Enviando " + label + "..."; Raise(LiveUpdated); });
                        for (int i = 0; i < j.Reports.Count; i++)
                        {
                            if (!Link.Send(j.Reports[i], j.Label)) { ok = false; failed = j.Label; break; }
                            if (i < j.Reports.Count - 1 && j.DelayBetween > 0) Thread.Sleep(j.DelayBetween);
                        }
                        Thread.Sleep(j.DelayAfter);
                    }
                }
                catch (Exception ex) { ok = false; failed = ex.Message; Log.W("Erro ao aplicar: " + ex); }
                Post(() =>
                {
                    Busy = false;
                    if (ok)
                    {
                        Applied = target;
                        try { Applied.SaveTo(ApplyFile); } catch { }
                    }
                    string msg = ok ? "Configurações gravadas no mouse." : "Falha ao enviar " + failed + ". O mouse está ligado e com o receptor conectado?";
                    if (ok && warnings.Count > 0) msg += " " + string.Join(" ", warnings.ToArray());
                    Raise(LiveUpdated);
                    Raise(Changed);
                    Raise2(ApplyFinished, msg, ok);
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        static void Raise2(Action<string, bool> e, string m, bool ok) { if (e != null) e(m, ok); }

        // Envia na hora um único grupo (usado pelos atalhos da Visão geral)
        public static void QuickApply(string group)
        {
            if (Busy) { Raise2(ApplyFinished, "Aguarde o envio anterior terminar.", false); return; }
            var target = Config.Clone();
            byte[] cmd; string label;
            if (group == "dpi") { cmd = Protocol.Dpi(target); label = "DPI"; }
            else if (group == "polling") { cmd = Protocol.Polling(target); label = "Taxa de polling"; }
            else { cmd = Protocol.Keys(target); label = "Botões"; }
            Busy = true; BusyText = "Enviando " + label + "..."; Raise(LiveUpdated);
            var t = new Thread(() =>
            {
                bool ok = false;
                try { ok = Link.Send(cmd, label); } catch (Exception ex) { Log.W("Erro: " + ex); }
                Post(() =>
                {
                    Busy = false;
                    if (ok)
                    {
                        if (group == "dpi")
                        {
                            Applied.Dpi = (int[])target.Dpi.Clone(); Applied.DpiOn = (bool[])target.DpiOn.Clone();
                            Applied.DpiColor = (int[])target.DpiColor.Clone(); Applied.CurrentStage = target.CurrentStage;
                            Applied.Lod = target.Lod; Applied.Ripple = target.Ripple; Applied.AngleSnap = target.AngleSnap; Applied.MotionSync = target.MotionSync;
                        }
                        else if (group == "polling") Applied.PollingHs = target.PollingHs;
                        else for (int i = 0; i < 18; i++) Applied.Buttons[i] = target.Buttons[i].Clone();
                        try { Applied.SaveTo(ApplyFile); } catch { }
                    }
                    Raise(LiveUpdated); Raise(Changed);
                    Raise2(ApplyFinished, ok ? label + " aplicado no mouse." : "Falha ao enviar " + label + ". O mouse está conectado?", ok);
                });
            });
            t.IsBackground = true; t.Start();
        }

        public static void ResetButtonsToDefault()
        {
            var d = new MouseConfig();
            for (int i = 0; i < 18; i++) Config.Buttons[i] = d.Buttons[i];
            SaveConfig();
            QuickApply("buttons");
        }

        public static void Discard()
        {
            string name = Config.Name;
            Config = Applied.Clone(); Config.Name = name;
            SaveConfig();
            Raise(Changed);
        }

        // ------------------------------------------------ bateria
        static void OnBattery(int pct, ChargeState st)
        {
            bool first = Battery < 0;
            Battery = pct; Charge = st; LastReport = DateTime.Now;
            bool charging = st == ChargeState.Charging || st == ChargeState.Full;
            History.Add(pct, charging);
            bool ready;
            Estimate = History.Estimate(pct, charging, out ready);

            if (Notify != null)
            {
                if (charging)
                {
                    notifiedLow = false; notifiedCritical = false;
                    if (pct >= 100 && !notifiedFull && Settings.NotifyFull && !first)
                    {
                        notifiedFull = true;
                        Notify("Carga completa", "O mouse chegou a 100%. Já pode desconectar o cabo.", 0);
                    }
                }
                else
                {
                    if (pct < 95) notifiedFull = false;
                    if (pct <= Settings.CriticalThreshold && !notifiedCritical)
                    {
                        notifiedCritical = true; notifiedLow = true;
                        Notify("Bateria crítica: " + pct + "%", "Conecte o cabo de carga do Fenner agora.", 2);
                    }
                    else if (pct <= Settings.LowThreshold && !notifiedLow)
                    {
                        notifiedLow = true;
                        Notify("Bateria baixa: " + pct + "%", "Hora de carregar o mouse.", 1);
                    }
                    if (pct > Settings.LowThreshold + 3) notifiedLow = false;
                    if (pct > Settings.CriticalThreshold + 3) notifiedCritical = false;
                }
            }
            Raise(LiveUpdated);
        }

        public static string FormatDuration(double hours)
        {
            if (hours > 99) return "+99h";
            int h = (int)hours; int m = (int)Math.Round((hours - h) * 60);
            if (m == 60) { h++; m = 0; }
            if (h == 0) return "~" + m + " min";
            return "~" + h + "h " + m.ToString("00") + "min";
        }
    }

    // ------------------------------------------------------------ bandeja do Windows
    public class Tray
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        System.Windows.Forms.NotifyIcon icon = new System.Windows.Forms.NotifyIcon();
        IntPtr handle = IntPtr.Zero; int key = -99;
        public Action Open, Quit;

        public Tray()
        {
            icon.Text = "Fenner Control";
            icon.Visible = true;
            icon.MouseClick += (s, e) => { if (e.Button == System.Windows.Forms.MouseButtons.Left && Open != null) Open(); };
            var menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add("Abrir Fenner Control", null, (s, e) => { if (Open != null) Open(); });
            var startup = new System.Windows.Forms.ToolStripMenuItem("Iniciar com o Windows");
            startup.Click += (s, e) => { AppSettings.StartWithWindows = !AppSettings.StartWithWindows; };
            menu.Opening += (s, e) => { startup.Checked = AppSettings.StartWithWindows; };
            menu.Items.Add(startup);
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add("Sair", null, (s, e) => { if (Quit != null) Quit(); });
            icon.ContextMenuStrip = menu;
            Update();
        }

        public void Balloon(string title, string text, int level)
        {
            icon.ShowBalloonTip(8000, title, text, level == 2 ? System.Windows.Forms.ToolTipIcon.Error : level == 1 ? System.Windows.Forms.ToolTipIcon.Warning : System.Windows.Forms.ToolTipIcon.Info);
        }

        public void Dispose() { icon.Visible = false; icon.Dispose(); }

        public void Update()
        {
            bool ok = State.LinkUp && !State.Stale;
            int pct = State.Battery;
            bool charging = State.Charging;
            string tip;
            if (!State.LinkUp) tip = "Fenner: " + State.LinkText;
            else if (State.Battery < 0) tip = "Fenner: aguardando o mouse...";
            else tip = "Fenner: " + pct + "%" + (charging ? (pct >= 100 ? " (carregado)" : " (carregando)") : "");
            icon.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
            int k = ok ? pct * 2 + (charging ? 1 : 0) : -1;
            if (k == key) return;
            key = k;
            using (var bmp = new System.Drawing.Bitmap(32, 32))
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.Clear(System.Drawing.Color.Transparent);
                System.Drawing.Color c = !ok ? System.Drawing.Color.FromArgb(140, 146, 160)
                    : charging ? System.Drawing.Color.FromArgb(56, 189, 248)
                    : pct <= 15 ? System.Drawing.Color.FromArgb(248, 90, 90)
                    : pct <= 35 ? System.Drawing.Color.FromArgb(251, 191, 36)
                    : System.Drawing.Color.FromArgb(52, 211, 153);
                using (var pen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(70, c), 3.5f)) g.DrawEllipse(pen, 2.5f, 2.5f, 27, 27);
                if (ok)
                    using (var pen = new System.Drawing.Pen(c, 3.5f))
                    {
                        pen.StartCap = System.Drawing.Drawing2D.LineCap.Round; pen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                        g.DrawArc(pen, 2.5f, 2.5f, 27, 27, -90, Math.Max(4, 360f * pct / 100f));
                    }
                string s = !ok ? "–" : (pct >= 100 ? "F" : pct.ToString());
                using (var f = new System.Drawing.Font("Segoe UI", s.Length > 1 ? 10.5f : 12f, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Pixel))
                using (var sf = new System.Drawing.StringFormat())
                {
                    sf.Alignment = System.Drawing.StringAlignment.Center; sf.LineAlignment = System.Drawing.StringAlignment.Center;
                    g.DrawString(s, f, System.Drawing.Brushes.White, new System.Drawing.RectangleF(0, 1, 32, 32), sf);
                }
                IntPtr h = bmp.GetHicon();
                icon.Icon = System.Drawing.Icon.FromHandle(h);
                if (handle != IntPtr.Zero) DestroyIcon(handle);
                handle = h;
            }
        }
    }

    // ------------------------------------------------------------ entrada
    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            bool created;
            using (var mutex = new Mutex(true, "FennerControl_SingleInstance_v2", out created))
            {
                if (!created) { BringExistingToFront(); return; }
                try { Run(args); }
                catch (Exception ex)
                {
                    Log.W("ERRO FATAL: " + ex);
                    MessageBox.Show("O Fenner Control encontrou um erro e precisa fechar:\n\n" + ex.Message + "\n\nDetalhes em " + Log.FilePath, "Fenner Control");
                }
            }
        }

        static void BringExistingToFront()
        {
            try
            {
                var h = FindWindow(null, "Fenner Control");
                if (h != IntPtr.Zero) { ShowWindow(h, 9); SetForegroundWindow(h); }
            }
            catch { }
        }
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

        static void Run(string[] args)
        {
            Log.W("Iniciando Fenner Control 2.0");
            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            app.DispatcherUnhandledException += (s, e) =>
            {
                Log.W("Erro não tratado: " + e.Exception);
                MessageBox.Show("Erro: " + e.Exception.Message + "\n\nDetalhes em " + Log.FilePath, "Fenner Control");
                e.Handled = true;
            };
            using (var st = typeof(Program).Assembly.GetManifestResourceStream("FennerControl.Theme.xaml"))
            {
                var dict = (ResourceDictionary)XamlReader.Load(st);
                app.Resources.MergedDictionaries.Add(dict);
            }
            State.UI = app.Dispatcher;
            State.Init();

            var win = new MainWindow();
            var tray = new Tray();
            Action open = () => { win.Show(); if (win.WindowState == WindowState.Minimized) win.WindowState = WindowState.Normal; win.Activate(); };
            tray.Open = open;
            tray.Quit = () => { win.AllowClose = true; State.Link.Stop(); State.SaveConfig(); tray.Dispose(); app.Shutdown(); };
            State.Notify = (t, m, l) => tray.Balloon(t, m, l);
            State.LiveUpdated += () => tray.Update();
            var timer = new DispatcherTimer(); timer.Interval = TimeSpan.FromSeconds(3);
            timer.Tick += (s, e) => tray.Update(); timer.Start();

            bool hidden = Array.IndexOf(args, "--tray") >= 0;
            if (!hidden) win.Show();
            app.Run();
        }
    }
}
