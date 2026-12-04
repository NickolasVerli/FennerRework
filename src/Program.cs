// FennerControl - painel de bateria para o PCYES Fenner 8K (uso pessoal)
// Compila com o csc do .NET Framework 4 (C# 5): veja build.cmd
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace FennerControl
{
    // ------------------------------------------------------------------ HID
    public enum ChargeState { Unknown, Discharging, Charging, Full }

    public class BatteryReading
    {
        public int Percent;
        public ChargeState State;
        public DateTime Time;
    }

    public class HidBattery
    {
        const ushort VID = 0x1D57;

        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("setupapi.dll", SetLastError = true)]
        static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr h, int flags);
        [StructLayout(LayoutKind.Sequential)]
        struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid g; public int flags; public IntPtr r; }
        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr d, ref Guid g, int i, ref SP_DEVICE_INTERFACE_DATA data);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr s, ref SP_DEVICE_INTERFACE_DATA d, IntPtr detail, int size, out int req, IntPtr info);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern SafeFileHandle CreateFile(string n, uint acc, uint share, IntPtr sec, uint disp, uint flags, IntPtr t);
        [StructLayout(LayoutKind.Sequential)]
        struct HIDD_ATTRIBUTES { public int Size; public ushort VendorID; public ushort ProductID; public ushort Version; }
        [DllImport("hid.dll")] static extern bool HidD_GetAttributes(SafeFileHandle h, ref HIDD_ATTRIBUTES a);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);
        [StructLayout(LayoutKind.Sequential)]
        struct HIDP_CAPS
        {
            public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
            public ushort n1, n2, n3, n4, n5, n6, n7, n8, n9, n10;
        }
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, ref HIDP_CAPS c);

        public event Action<BatteryReading> Reading;
        public event Action<bool, string> ConnectionChanged; // conectado?, descricao

        Thread worker;
        volatile bool running;
        FileStream current;

        public void Start()
        {
            running = true;
            worker = new Thread(Loop);
            worker.IsBackground = true;
            worker.Start();
        }

        public void Stop()
        {
            running = false;
            try { if (current != null) current.Dispose(); } catch { }
        }

        static List<string> Paths()
        {
            var list = new List<string>();
            Guid g; HidD_GetHidGuid(out g);
            IntPtr set = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);
            for (int i = 0; ; i++)
            {
                var d = new SP_DEVICE_INTERFACE_DATA(); d.cbSize = Marshal.SizeOf(d);
                if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref d)) break;
                int req; SetupDiGetDeviceInterfaceDetail(set, ref d, IntPtr.Zero, 0, out req, IntPtr.Zero);
                IntPtr buf = Marshal.AllocHGlobal(req);
                Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                if (SetupDiGetDeviceInterfaceDetail(set, ref d, buf, req, out req, IntPtr.Zero))
                    list.Add(Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4)));
                Marshal.FreeHGlobal(buf);
            }
            SetupDiDestroyDeviceInfoList(set);
            return list;
        }

        // Procura a colecao que envia os eventos de bateria (Usage Page 0x000A, 5 bytes)
        static string FindBatteryInterface(out int inputLen, out ushort pid)
        {
            inputLen = 0; pid = 0;
            foreach (var p in Paths())
            {
                var h = CreateFile(p, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (h.IsInvalid) continue;
                try
                {
                    var a = new HIDD_ATTRIBUTES(); a.Size = Marshal.SizeOf(a);
                    if (!HidD_GetAttributes(h, ref a) || a.VendorID != VID) continue;
                    IntPtr pp; var c = new HIDP_CAPS();
                    if (!HidD_GetPreparsedData(h, out pp)) continue;
                    HidP_GetCaps(pp, ref c); HidD_FreePreparsedData(pp);
                    if ((c.UsagePage == 0x000A || c.UsagePage >= 0xFF00) && c.InputReportByteLength >= 5)
                    {
                        inputLen = c.InputReportByteLength; pid = a.ProductID;
                        return p;
                    }
                }
                finally { h.Close(); }
            }
            return null;
        }

        void Fire(bool ok, string text)
        {
            var e = ConnectionChanged; if (e != null) e(ok, text);
        }

        void Loop()
        {
            bool lastOk = true; bool first = true;
            while (running)
            {
                int len; ushort pid;
                string path = null;
                try { path = FindBatteryInterface(out len, out pid); } catch { len = 0; pid = 0; }
                if (path == null)
                {
                    if (lastOk || first) Fire(false, "Receptor não encontrado");
                    lastOk = false; first = false;
                    Thread.Sleep(3000);
                    continue;
                }
                var h = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (h.IsInvalid)
                {
                    if (lastOk || first) Fire(false, "Sem acesso ao receptor");
                    lastOk = false; first = false;
                    Thread.Sleep(3000);
                    continue;
                }
                string mode = pid == 0x205C ? "Sem fio 8K" : (pid == 0xFA60 ? "Com fio" : "PID " + pid.ToString("X4"));
                Fire(true, mode);
                lastOk = true; first = false;
                var buf = new byte[len];
                try
                {
                    using (var fs = new FileStream(h, FileAccess.ReadWrite, Math.Max(len, 1), false))
                    {
                        current = fs;
                        while (running)
                        {
                            int n = fs.Read(buf, 0, len);
                            if (n <= 0) break;
                            if (n >= 5 && buf[1] == 0x8C && buf[2] == 0x40)
                            {
                                int pct = buf[4];
                                if (pct < 0 || pct > 100) continue;
                                var r = new BatteryReading();
                                r.Percent = pct; r.Time = DateTime.Now;
                                r.State = buf[3] == 3 ? ChargeState.Charging : (buf[3] == 2 ? ChargeState.Full : ChargeState.Discharging);
                                var ev = Reading; if (ev != null) ev(r);
                            }
                        }
                    }
                }
                catch { }
                current = null;
                if (running) { Fire(false, "Receptor desconectado"); lastOk = false; Thread.Sleep(1500); }
            }
        }
    }

    // ------------------------------------------------------------- Settings
    public class Settings
    {
        public int LowThreshold = 20;
        public int CriticalThreshold = 10;
        public bool NotifyFull = true;
        public bool StartMinimized = false;

        public static string Dir
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FennerControl");
                if (!Directory.Exists(d)) Directory.CreateDirectory(d);
                return d;
            }
        }

        static string FilePath { get { return Path.Combine(Dir, "settings.ini"); } }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    int i = line.IndexOf('='); if (i < 0) continue;
                    string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                    if (k == "LowThreshold") int.TryParse(v, out s.LowThreshold);
                    else if (k == "CriticalThreshold") int.TryParse(v, out s.CriticalThreshold);
                    else if (k == "NotifyFull") s.NotifyFull = v == "1";
                    else if (k == "StartMinimized") s.StartMinimized = v == "1";
                }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                File.WriteAllText(FilePath,
                    "LowThreshold=" + LowThreshold + "\r\n" +
                    "CriticalThreshold=" + CriticalThreshold + "\r\n" +
                    "NotifyFull=" + (NotifyFull ? "1" : "0") + "\r\n" +
                    "StartMinimized=" + (StartMinimized ? "1" : "0") + "\r\n");
            }
            catch { }
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static bool StartWithWindows
        {
            get
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k != null && k.GetValue("FennerControl") != null;
            }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue("FennerControl", "\"" + Application.ExecutablePath + "\" --tray");
                    else k.DeleteValue("FennerControl", false);
                }
            }
        }
    }

    // -------------------------------------------------------------- History
    public class History
    {
        public List<KeyValuePair<DateTime, int>> Points = new List<KeyValuePair<DateTime, int>>();
        static string FilePath { get { return Path.Combine(Settings.Dir, "history.csv"); } }
        DateTime lastSaved = DateTime.MinValue; int lastPct = -1;

        public void Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                DateTime limit = DateTime.Now.AddHours(-48);
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    var p = line.Split(';'); if (p.Length < 2) continue;
                    DateTime t; int v;
                    if (DateTime.TryParse(p[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out t) && int.TryParse(p[1], out v) && t > limit)
                        Points.Add(new KeyValuePair<DateTime, int>(t, v));
                }
                // compacta o arquivo
                var sb = new StringBuilder();
                foreach (var kv in Points) sb.Append(kv.Key.ToString("s", CultureInfo.InvariantCulture)).Append(';').Append(kv.Value).Append("\r\n");
                File.WriteAllText(FilePath, sb.ToString());
            }
            catch { }
        }

        public void Add(int pct)
        {
            var now = DateTime.Now;
            if (pct == lastPct && (now - lastSaved).TotalMinutes < 10) return;
            lastPct = pct; lastSaved = now;
            Points.Add(new KeyValuePair<DateTime, int>(now, pct));
            try { File.AppendAllText(FilePath, now.ToString("s", CultureInfo.InvariantCulture) + ";" + pct + "\r\n"); } catch { }
        }
    }

    // -------------------------------------------------------------- Theme
    static class Theme
    {
        public static Color Bg = Color.FromArgb(14, 15, 18);
        public static Color Card = Color.FromArgb(24, 26, 31);
        public static Color CardHi = Color.FromArgb(34, 37, 44);
        public static Color Line = Color.FromArgb(44, 47, 56);
        public static Color Text = Color.FromArgb(236, 238, 243);
        public static Color Muted = Color.FromArgb(140, 146, 160);
        public static Color Green = Color.FromArgb(52, 211, 153);
        public static Color Amber = Color.FromArgb(251, 191, 36);
        public static Color Red = Color.FromArgb(248, 90, 90);
        public static Color Blue = Color.FromArgb(56, 189, 248);
        public static Color Accent = Color.FromArgb(230, 57, 70); // vermelho Fenner

        public static Color ForLevel(int pct, bool charging)
        {
            if (charging) return Blue;
            if (pct <= 15) return Red;
            if (pct <= 35) return Amber;
            return Green;
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath(); float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static string family;
        public static Font F(float size, FontStyle st)
        {
            if (family == null)
            {
                family = "Segoe UI";
                using (var fc = new InstalledFontCollection())
                    foreach (var f in fc.Families)
                        if (f.Name == "Segoe UI Variable Display") { family = f.Name; break; }
            }
            return new Font(family, size, st, GraphicsUnit.Point);
        }
    }

    // ------------------------------------------------------------- MainForm
    public class MainForm : Form
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        HidBattery hid = new HidBattery();
        Settings settings = Settings.Load();
        History history = new History();
        NotifyIcon tray = new NotifyIcon();
        System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer();
        System.Windows.Forms.Timer watchdog = new System.Windows.Forms.Timer();

        bool connected; string connText = "Procurando receptor...";
        BatteryReading last; DateTime lastReport = DateTime.MinValue;
        float shownPct = 0; float phase = 0;
        bool notifiedLow, notifiedCritical, notifiedFull;
        bool reallyClose;
        IntPtr trayIconHandle = IntPtr.Zero;
        int trayIconKey = -2;

        // estimativa
        ChargeState estState = ChargeState.Unknown;
        DateTime estStart; int estStartPct;
        string estimate = "Calculando...";

        // areas clicaveis
        Rectangle rClose, rMin, rLegacy, rToggleStartup, rToggleFull;
        Rectangle[] rLow = new Rectangle[4];
        int[] lowOptions = { 10, 15, 20, 30 };
        Point hover = new Point(-1, -1);

        const int W = 420, H = 720;

        public MainForm(bool startHidden)
        {
            Text = "Fenner Control";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(W, H);
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            ShowInTaskbar = true;
            Icon = MakeAppIcon();

            history.Load();

            tray.Text = "Fenner Control";
            tray.Icon = Icon;
            tray.Visible = true;
            tray.DoubleClick += delegate { ShowMain(); };
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowMain(); };
            var menu = new ContextMenuStrip();
            menu.Items.Add("Abrir painel", null, delegate { ShowMain(); });
            var startup = new ToolStripMenuItem("Iniciar com o Windows");
            startup.Click += delegate { Settings.StartWithWindows = !Settings.StartWithWindows; Invalidate(); };
            menu.Opening += delegate { startup.Checked = Settings.StartWithWindows; };
            menu.Items.Add(startup);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Sair", null, delegate { reallyClose = true; Close(); });
            tray.ContextMenuStrip = menu;

            anim.Interval = 30;
            anim.Tick += delegate { Animate(); };
            anim.Start();

            watchdog.Interval = 2000;
            watchdog.Tick += delegate { Invalidate(); };
            watchdog.Start();

            hid.Reading += r => { try { BeginInvoke(new Action(() => OnReading(r))); } catch { } };
            hid.ConnectionChanged += (ok, t) => { try { BeginInvoke(new Action(() => { connected = ok; connText = t; UpdateTray(); Invalidate(); })); } catch { } };

            if (startHidden)
            {
                WindowState = FormWindowState.Minimized;
                ShowInTaskbar = false;
                Opacity = 0;
            }
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; } // sombra
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int v = 2; DwmSetWindowAttribute(Handle, 33, ref v, 4); } catch { } // cantos arredondados (Win11)
            try { int v = 1; DwmSetWindowAttribute(Handle, 20, ref v, 4); } catch { } // modo escuro
            hid.Start();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (Opacity == 0) { Hide(); WindowState = FormWindowState.Normal; Opacity = 1; ShowInTaskbar = true; }
        }

        void ShowMain()
        {
            Show(); WindowState = FormWindowState.Normal; Activate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!reallyClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true; Hide();
                return;
            }
            hid.Stop();
            tray.Visible = false;
            base.OnFormClosing(e);
        }

        // --------------------------------------------------------- logica
        void OnReading(BatteryReading r)
        {
            var prev = last;
            last = r; lastReport = r.Time;
            history.Add(r.Percent);
            if (prev == null) shownPct = 0;

            bool charging = r.State == ChargeState.Charging || r.State == ChargeState.Full;

            // estimativa de tempo
            ChargeState mode = charging ? ChargeState.Charging : ChargeState.Discharging;
            if (estState != mode) { estState = mode; estStart = r.Time; estStartPct = r.Percent; estimate = "Calculando..."; }
            else
            {
                int delta = r.Percent - estStartPct;
                double hours = (r.Time - estStart).TotalHours;
                if (charging && r.Percent >= 100) estimate = "Carga completa";
                else if (Math.Abs(delta) >= 2 && hours > 0)
                {
                    double ratePerHour = Math.Abs(delta) / hours;
                    double remain = charging ? (100 - r.Percent) / ratePerHour : r.Percent / ratePerHour;
                    estimate = FormatDuration(remain) + (charging ? " até 100%" : " restantes");
                }
            }

            // notificacoes
            if (charging)
            {
                notifiedLow = false; notifiedCritical = false;
                if (r.Percent >= 100 && !notifiedFull && settings.NotifyFull && prev != null)
                {
                    notifiedFull = true;
                    Notify("Carga completa", "O mouse chegou a 100%. Já pode desconectar o cabo.", ToolTipIcon.Info);
                }
            }
            else
            {
                if (r.Percent < 95) notifiedFull = false;
                if (r.Percent <= settings.CriticalThreshold && !notifiedCritical)
                {
                    notifiedCritical = true; notifiedLow = true;
                    Notify("Bateria crítica: " + r.Percent + "%", "Conecte o cabo de carga do Fenner agora.", ToolTipIcon.Error);
                }
                else if (r.Percent <= settings.LowThreshold && !notifiedLow)
                {
                    notifiedLow = true;
                    Notify("Bateria baixa: " + r.Percent + "%", "Hora de carregar o mouse.", ToolTipIcon.Warning);
                }
                if (r.Percent > settings.LowThreshold + 3) notifiedLow = false;
                if (r.Percent > settings.CriticalThreshold + 3) notifiedCritical = false;
            }

            UpdateTray();
            Invalidate();
        }

        static string FormatDuration(double hours)
        {
            if (hours > 99) return "+99h";
            int h = (int)hours; int m = (int)Math.Round((hours - h) * 60);
            if (m == 60) { h++; m = 0; }
            if (h == 0) return "~" + m + " min";
            return "~" + h + "h " + m.ToString("00") + "min";
        }

        void Notify(string title, string text, ToolTipIcon icon)
        {
            tray.ShowBalloonTip(8000, title, text, icon);
        }

        bool Stale { get { return last == null || (DateTime.Now - lastReport).TotalSeconds > 12; } }

        void Animate()
        {
            bool changed = false;
            float target = last == null ? 0 : last.Percent;
            if (Math.Abs(shownPct - target) > 0.05f) { shownPct += (target - shownPct) * 0.12f; changed = true; }
            else if (shownPct != target) { shownPct = target; changed = true; }
            bool charging = last != null && !Stale && last.State != ChargeState.Discharging;
            if (charging && Visible) { phase += 0.018f; if (phase > 1) phase -= 1; changed = true; }
            if (changed && Visible && WindowState != FormWindowState.Minimized) Invalidate();
        }

        // ------------------------------------------------------- bandeja
        void UpdateTray()
        {
            int pct = last == null ? -1 : last.Percent;
            bool charging = last != null && last.State != ChargeState.Discharging;
            int key = connected && !Stale ? pct * 2 + (charging ? 1 : 0) : -1;
            string tip;
            if (!connected) tip = "Fenner: " + connText;
            else if (last == null) tip = "Fenner: aguardando o mouse...";
            else tip = "Fenner: " + last.Percent + "%" + (charging ? (last.Percent >= 100 ? " (carregado)" : " (carregando)") : "");
            tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
            if (key == trayIconKey) return;
            trayIconKey = key;

            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);
                Color c = key < 0 ? Theme.Muted : Theme.ForLevel(pct, charging);
                // anel
                using (var pen = new Pen(Color.FromArgb(70, c), 3.5f)) g.DrawEllipse(pen, 2.5f, 2.5f, 27, 27);
                if (key >= 0)
                    using (var pen = new Pen(c, 3.5f)) { pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; g.DrawArc(pen, 2.5f, 2.5f, 27, 27, -90, Math.Max(4, 360f * pct / 100f)); }
                string s = key < 0 ? "–" : (pct >= 100 ? "F" : pct.ToString());
                using (var f = new Font("Segoe UI", s.Length > 1 ? 10.5f : 12f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(s, f, Brushes.White, new RectangleF(0, 1, 32, 32), sf);
                IntPtr h = bmp.GetHicon();
                tray.Icon = Icon.FromHandle(h);
                if (trayIconHandle != IntPtr.Zero) DestroyIcon(trayIconHandle);
                trayIconHandle = h;
            }
        }

        static Icon MakeAppIcon()
        {
            try
            {
                string ico = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "fenner.ico");
                if (File.Exists(ico)) return new Icon(ico);
            }
            catch { }
            return SystemIcons.Application;
        }

        // ------------------------------------------------------- mouse
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (rClose.Contains(e.Location)) { Hide(); return; }
            if (rMin.Contains(e.Location)) { WindowState = FormWindowState.Minimized; return; }
            if (rLegacy.Contains(e.Location)) { OpenLegacy(); return; }
            if (rToggleStartup.Contains(e.Location)) { Settings.StartWithWindows = !Settings.StartWithWindows; Invalidate(); return; }
            if (rToggleFull.Contains(e.Location)) { settings.NotifyFull = !settings.NotifyFull; settings.Save(); Invalidate(); return; }
            for (int i = 0; i < rLow.Length; i++)
                if (rLow[i].Contains(e.Location))
                {
                    settings.LowThreshold = lowOptions[i];
                    settings.CriticalThreshold = Math.Min(10, lowOptions[i] - 5);
                    settings.Save(); notifiedLow = false; Invalidate(); return;
                }
            if (e.Y < 64)
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            hover = e.Location;
            bool hand = rClose.Contains(hover) || rMin.Contains(hover) || rLegacy.Contains(hover) || rToggleStartup.Contains(hover) || rToggleFull.Contains(hover);
            foreach (var r in rLow) if (r.Contains(hover)) hand = true;
            Cursor = hand ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = new Point(-1, -1); Invalidate(); }

        void OpenLegacy()
        {
            string exe = @"C:\Program Files (x86)\Fenner\Mouse.exe";
            try { System.Diagnostics.Process.Start(exe); }
            catch (Exception ex) { MessageBox.Show(this, "Não foi possível abrir o software original:\n" + ex.Message, "Fenner Control"); }
        }

        // ------------------------------------------------------- pintura
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Theme.Bg);

            bool stale = Stale;
            bool hasData = last != null;
            bool charging = hasData && last.State != ChargeState.Discharging;
            int pct = hasData ? last.Percent : 0;
            Color lvl = hasData ? Theme.ForLevel(pct, charging) : Theme.Muted;
            if (hasData && stale) lvl = Color.FromArgb(150, lvl);

            // ---- cabecalho
            using (var f = Theme.F(13, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Text))
                g.DrawString("FENNER 8K", f, b, 24, 20);
            string sub = !connected ? connText : (hasData ? (stale ? "Mouse em repouso ou desligado" : connText + " · conectado") : connText + " · aguardando o mouse");
            Color dot = !connected ? Theme.Red : (hasData && !stale ? Theme.Green : Theme.Amber);
            using (var b = new SolidBrush(dot)) g.FillEllipse(b, 26, 50, 8, 8);
            using (var f = Theme.F(9, FontStyle.Regular)) using (var b = new SolidBrush(Theme.Muted))
                g.DrawString(sub, f, b, 38, 45);

            rMin = new Rectangle(W - 84, 16, 30, 30);
            rClose = new Rectangle(W - 48, 16, 30, 30);
            DrawWinButton(g, rMin, false);
            DrawWinButton(g, rClose, true);

            // ---- medidor
            var center = new PointF(W / 2f, 210);
            float R = 112, thick = 16;
            var ring = new RectangleF(center.X - R, center.Y - R, R * 2, R * 2);
            using (var glow = new GraphicsPath())
            {
                glow.AddEllipse(center.X - R - 30, center.Y - R - 30, (R + 30) * 2, (R + 30) * 2);
                using (var pgb = new PathGradientBrush(glow))
                {
                    pgb.CenterColor = Color.FromArgb(hasData ? 38 : 0, lvl);
                    pgb.SurroundColors = new[] { Color.FromArgb(0, lvl) };
                    g.FillPath(pgb, glow);
                }
            }
            using (var pen = new Pen(Theme.CardHi, thick)) g.DrawEllipse(pen, ring);
            float sweep = 360f * shownPct / 100f;
            if (hasData && sweep > 0.5f)
            {
                using (var pen = new Pen(lvl, thick))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    g.DrawArc(pen, ring, -90, sweep);
                }
                if (charging && !stale && pct < 100)
                {
                    // brilho percorrendo o anel enquanto carrega
                    float a = -90 + sweep * phase;
                    using (var pen = new Pen(Color.FromArgb(170, Color.White), thick - 6))
                    {
                        pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                        g.DrawArc(pen, ring, a, Math.Min(18, sweep));
                    }
                }
            }

            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                string big = hasData ? ((int)Math.Round(shownPct)).ToString() : "--";
                using (var f = Theme.F(50, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Text))
                {
                    var sz = g.MeasureString(big, f);
                    g.DrawString(big, f, b, new RectangleF(center.X - 100 - 8, center.Y - 50, 200, 80), sf);
                    using (var f2 = Theme.F(16, FontStyle.Bold)) using (var b2 = new SolidBrush(Theme.Muted))
                        g.DrawString("%", f2, b2, center.X + sz.Width / 2 - 14, center.Y - 22);
                }
                string state = !hasData ? "Sem leitura" : (stale ? "Última leitura" : (charging ? (pct >= 100 ? "Carregado" : "Carregando") : "Na bateria"));
                using (var f = Theme.F(11, FontStyle.Regular)) using (var b = new SolidBrush(hasData && !stale ? lvl : Theme.Muted))
                    g.DrawString(state, f, b, new RectangleF(center.X - 100, center.Y + 28, 200, 26), sf);
                if (charging && hasData && !stale) DrawBolt(g, center.X, center.Y - 62, lvl);
            }

            // ---- cartoes
            int ty = 358, tw = (W - 48 - 16) / 3, th = 76;
            string t1 = !hasData ? "—" : (charging ? (pct >= 100 ? "Completa" : "No cabo") : "Sem fio");
            bool full = hasData && charging && pct >= 100;
            string t2 = !hasData || stale ? "—" : (full ? "Pode tirar o cabo" : (estState == ChargeState.Unknown ? "Calculando..." : estimate));
            string t3 = !hasData ? "—" : Ago(lastReport);
            DrawTile(g, new Rectangle(24, ty, tw, th), "ENERGIA", t1);
            DrawTile(g, new Rectangle(24 + tw + 8, ty, tw, th), full ? "STATUS" : (charging ? "PARA COMPLETAR" : "AUTONOMIA"), t2);
            DrawTile(g, new Rectangle(24 + (tw + 8) * 2, ty, tw, th), "ATUALIZADO", t3);

            // ---- grafico
            var chart = new Rectangle(24, 450, W - 48, 118);
            using (var p = Theme.Round(chart, 14)) using (var b = new SolidBrush(Theme.Card)) g.FillPath(b, p);
            using (var f = Theme.F(8, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Muted))
                g.DrawString("ÚLTIMAS 24 HORAS", f, b, chart.X + 14, chart.Y + 10);
            DrawChart(g, new Rectangle(chart.X + 14, chart.Y + 32, chart.Width - 28, chart.Height - 44));

            // ---- configuracoes
            int sy = 584;
            using (var f = Theme.F(9.5f, FontStyle.Regular)) using (var b = new SolidBrush(Theme.Text))
                g.DrawString("Aviso de bateria baixa", f, b, 24, sy);
            int cx = W - 24 - 4 * 44 - 3 * 6;
            for (int i = 0; i < 4; i++)
            {
                rLow[i] = new Rectangle(cx + i * 50, sy - 4, 44, 26);
                bool sel = settings.LowThreshold == lowOptions[i];
                bool hv = rLow[i].Contains(hover);
                using (var p = Theme.Round(rLow[i], 8))
                using (var b = new SolidBrush(sel ? Theme.Accent : (hv ? Theme.CardHi : Theme.Card)))
                    g.FillPath(b, p);
                using (var f = Theme.F(9, FontStyle.Bold)) using (var b = new SolidBrush(sel ? Color.White : Theme.Muted))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(lowOptions[i] + "%", f, b, rLow[i], sf);
            }
            rToggleFull = DrawToggleRow(g, sy + 36, "Avisar quando terminar de carregar", settings.NotifyFull);
            rToggleStartup = DrawToggleRow(g, sy + 70, "Iniciar com o Windows (na bandeja)", Settings.StartWithWindows);

            // ---- rodape
            rLegacy = new Rectangle(24, H - 40, W - 48, 26);
            using (var f = Theme.F(8.5f, FontStyle.Regular))
            using (var b = new SolidBrush(rLegacy.Contains(hover) ? Theme.Text : Theme.Muted))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString("Botões, DPI e macros  →  abrir software original", f, b, rLegacy, sf);
        }

        static string Ago(DateTime t)
        {
            double s = (DateTime.Now - t).TotalSeconds;
            if (s < 10) return "Agora";
            if (s < 60) return (int)s + " s atrás";
            if (s < 3600) return (int)(s / 60) + " min atrás";
            return t.ToString("HH:mm");
        }

        void DrawWinButton(Graphics g, Rectangle r, bool close)
        {
            bool hv = r.Contains(hover);
            if (hv) using (var p = Theme.Round(r, 8)) using (var b = new SolidBrush(close ? Color.FromArgb(200, 60, 60) : Theme.CardHi)) g.FillPath(b, p);
            using (var pen = new Pen(hv ? Color.White : Theme.Muted, 1.6f))
            {
                float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
                if (close) { g.DrawLine(pen, cx - 5, cy - 5, cx + 5, cy + 5); g.DrawLine(pen, cx + 5, cy - 5, cx - 5, cy + 5); }
                else g.DrawLine(pen, cx - 6, cy, cx + 6, cy);
            }
        }

        void DrawTile(Graphics g, Rectangle r, string label, string value)
        {
            using (var p = Theme.Round(r, 14)) using (var b = new SolidBrush(Theme.Card)) g.FillPath(b, p);
            using (var f = Theme.F(7.5f, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Muted))
                g.DrawString(label, f, b, r.X + 12, r.Y + 12);
            using (var f = Theme.F(value.Length > 12 ? 9.5f : 11.5f, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Text))
                g.DrawString(value, f, b, new RectangleF(r.X + 11, r.Y + 32, r.Width - 16, r.Height - 34));
        }

        Rectangle DrawToggleRow(Graphics g, int y, string label, bool on)
        {
            using (var f = Theme.F(9.5f, FontStyle.Regular)) using (var b = new SolidBrush(Theme.Text))
                g.DrawString(label, f, b, 24, y);
            var r = new Rectangle(W - 24 - 44, y - 2, 44, 24);
            using (var p = Theme.Round(r, 12)) using (var b = new SolidBrush(on ? Theme.Accent : Theme.CardHi)) g.FillPath(b, p);
            float kx = on ? r.Right - 21 : r.X + 3;
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, kx, r.Y + 3, 18, 18);
            return new Rectangle(24, y - 4, W - 48, 28);
        }

        static void DrawBolt(Graphics g, float x, float y, Color c)
        {
            var pts = new[] {
                new PointF(x + 2, y - 9), new PointF(x - 6, y + 2), new PointF(x - 0.5f, y + 2),
                new PointF(x - 2, y + 10), new PointF(x + 6, y - 1), new PointF(x + 0.5f, y - 1) };
            using (var b = new SolidBrush(c)) g.FillPolygon(b, pts);
        }

        void DrawChart(Graphics g, Rectangle r)
        {
            DateTime end = DateTime.Now, start = end.AddHours(-24);
            using (var pen = new Pen(Theme.Line, 1) { DashStyle = DashStyle.Dot })
                for (int i = 0; i <= 2; i++) { float y = r.Y + r.Height * i / 2f; g.DrawLine(pen, r.X, y, r.Right, y); }
            using (var f = Theme.F(7, FontStyle.Regular)) using (var b = new SolidBrush(Theme.Muted))
            {
                g.DrawString("-24h", f, b, r.X - 2, r.Bottom + 0);
                g.DrawString("agora", f, b, r.Right - 26, r.Bottom + 0);
            }
            var pts = new List<PointF>();
            foreach (var kv in history.Points)
            {
                if (kv.Key < start) continue;
                float x = r.X + (float)((kv.Key - start).TotalSeconds / (end - start).TotalSeconds) * r.Width;
                float y = r.Bottom - r.Height * kv.Value / 100f;
                pts.Add(new PointF(x, y));
            }
            if (last != null) pts.Add(new PointF(r.Right, r.Bottom - r.Height * last.Percent / 100f));
            if (pts.Count < 2)
            {
                using (var f = Theme.F(8.5f, FontStyle.Regular)) using (var b = new SolidBrush(Theme.Muted))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString("O histórico aparece conforme o app coleta leituras", f, b, r, sf);
                return;
            }
            // degraus (o nivel so muda em saltos)
            var step = new List<PointF>();
            for (int i = 0; i < pts.Count; i++)
            {
                if (i > 0) step.Add(new PointF(pts[i].X, pts[i - 1].Y));
                step.Add(pts[i]);
            }
            Color c = last != null ? Theme.ForLevel(last.Percent, last.State != ChargeState.Discharging) : Theme.Green;
            using (var area = new GraphicsPath())
            {
                area.AddLines(step.ToArray());
                area.AddLine(step[step.Count - 1], new PointF(step[step.Count - 1].X, r.Bottom));
                area.AddLine(new PointF(step[step.Count - 1].X, r.Bottom), new PointF(step[0].X, r.Bottom));
                area.CloseFigure();
                using (var lg = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), Color.FromArgb(70, c), Color.FromArgb(0, c), 90f))
                    g.FillPath(lg, area);
            }
            using (var pen = new Pen(c, 2f)) { pen.LineJoin = LineJoin.Round; g.DrawLines(pen, step.ToArray()); }
        }
    }

    // ---------------------------------------------------------------- Main
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool created;
            using (var mutex = new Mutex(true, "FennerControl_SingleInstance", out created))
            {
                if (!created) return;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                bool tray = Array.IndexOf(args, "--tray") >= 0;
                Application.Run(new MainForm(tray));
            }
        }
    }
}
