// Fenner Control - núcleo: log, HID e protocolo do PCYES Fenner 8K (uso pessoal)
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace FennerControl
{
    public enum ChargeState { Unknown, Discharging, Charging, Full }

    public static class AppPaths
    {
        public static string Dir
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FennerControl");
                if (!Directory.Exists(d)) Directory.CreateDirectory(d);
                return d;
            }
        }
        public static string ProfilesDir
        {
            get
            {
                string d = Path.Combine(Dir, "profiles");
                if (!Directory.Exists(d)) Directory.CreateDirectory(d);
                return d;
            }
        }
        public const string LegacyExe = @"C:\Program Files (x86)\Fenner\Mouse.exe";
        public const string LegacyProfiles = @"C:\Program Files (x86)\Fenner\Data\ms_1\pro.data";
    }

    public static class Log
    {
        static readonly object lk = new object();
        public static string FilePath { get { return Path.Combine(AppPaths.Dir, "fenner.log"); } }

        public static void W(string s)
        {
            lock (lk)
            {
                try
                {
                    var fi = new FileInfo(FilePath);
                    if (fi.Exists && fi.Length > 2 * 1024 * 1024)
                    {
                        string old = FilePath + ".old";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(FilePath, old);
                    }
                    File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + s + "\r\n");
                }
                catch { }
            }
        }

        public static string Hex(byte[] b, int n)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < n && i < b.Length; i++) sb.Append(b[i].ToString("X2")).Append(' ');
            return sb.ToString().TrimEnd();
        }
    }

    static class Native
    {
        [DllImport("hid.dll")] public static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr h, int flags);
        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid g; public int flags; public IntPtr r; }
        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr d, ref Guid g, int i, ref SP_DEVICE_INTERFACE_DATA data);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr s, ref SP_DEVICE_INTERFACE_DATA d, IntPtr detail, int size, out int req, IntPtr info);
        [DllImport("setupapi.dll")] public static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern SafeFileHandle CreateFile(string n, uint acc, uint share, IntPtr sec, uint disp, uint flags, IntPtr t);
        [StructLayout(LayoutKind.Sequential)]
        public struct HIDD_ATTRIBUTES { public int Size; public ushort VendorID; public ushort ProductID; public ushort Version; }
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)]
        public static extern bool HidD_GetAttributes(SafeFileHandle h, ref HIDD_ATTRIBUTES a);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)]
        public static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)]
        public static extern bool HidD_FreePreparsedData(IntPtr p);
        [StructLayout(LayoutKind.Sequential)]
        public struct HIDP_CAPS
        {
            public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
            public ushort n1, n2, n3, n4, n5, n6, n7, n8, n9, n10;
        }
        [DllImport("hid.dll")] public static extern int HidP_GetCaps(IntPtr p, ref HIDP_CAPS c);
        [DllImport("hid.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)]
        public static extern bool HidD_SetFeature(SafeFileHandle h, byte[] buf, int len);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool WriteFile(SafeFileHandle h, byte[] buf, int len, out int written, IntPtr overlapped);
    }

    public class HidInfo
    {
        public string Path;
        public ushort Pid;
        public ushort UsagePage;
        public ushort Usage;
        public int InLen;
        public int OutLen;
        public int FeatLen;
    }

    // ------------------------------------------------------------ link com o receptor
    public class MouseLink
    {
        public const ushort VID = 0x1D57;

        public event Action<int, ChargeState> BatteryChanged;
        public event Action<int> DpiStageChanged;          // 0..7
        public event Action<int, int> PollingChanged;      // indice normal, indice alto
        public event Action<bool, string> ConnectionChanged;

        volatile bool running;
        Thread reader;
        readonly object sendLock = new object();
        public bool Connected;
        public string ModeText = "";

        public static List<HidInfo> Enumerate()
        {
            var result = new List<HidInfo>();
            Guid g; Native.HidD_GetHidGuid(out g);
            IntPtr set = Native.SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);
            for (int i = 0; ; i++)
            {
                var d = new Native.SP_DEVICE_INTERFACE_DATA(); d.cbSize = Marshal.SizeOf(d);
                if (!Native.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref d)) break;
                int req; Native.SetupDiGetDeviceInterfaceDetail(set, ref d, IntPtr.Zero, 0, out req, IntPtr.Zero);
                IntPtr buf = Marshal.AllocHGlobal(req);
                Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                string path = null;
                if (Native.SetupDiGetDeviceInterfaceDetail(set, ref d, buf, req, out req, IntPtr.Zero))
                    path = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                Marshal.FreeHGlobal(buf);
                if (path == null) continue;
                var h = Native.CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (h.IsInvalid) continue;
                try
                {
                    var a = new Native.HIDD_ATTRIBUTES(); a.Size = Marshal.SizeOf(a);
                    if (!Native.HidD_GetAttributes(h, ref a) || a.VendorID != VID) continue;
                    IntPtr pp; var c = new Native.HIDP_CAPS();
                    if (!Native.HidD_GetPreparsedData(h, out pp)) continue;
                    Native.HidP_GetCaps(pp, ref c); Native.HidD_FreePreparsedData(pp);
                    var info = new HidInfo();
                    info.Path = path; info.Pid = a.ProductID; info.UsagePage = c.UsagePage; info.Usage = c.Usage;
                    info.InLen = c.InputReportByteLength; info.OutLen = c.OutputReportByteLength; info.FeatLen = c.FeatureReportByteLength;
                    result.Add(info);
                }
                finally { h.Close(); }
            }
            Native.SetupDiDestroyDeviceInfoList(set);
            return result;
        }

        public void Start()
        {
            running = true;
            reader = new Thread(MonitorLoop);
            reader.IsBackground = true;
            reader.Start();
        }

        public void Stop()
        {
            running = false;
            lock (streamsLock) { foreach (var f in streams.Values) { try { f.Dispose(); } catch { } } }
        }

        void Fire(bool ok, string text)
        {
            Connected = ok;
            var e = ConnectionChanged; if (e != null) e(ok, text);
        }

        readonly object streamsLock = new object();
        readonly Dictionary<string, FileStream> streams = new Dictionary<string, FileStream>();

        public static string ModeName(ushort pid)
        {
            if (pid == 0x205C) return "Com fio (cabo)";
            if (pid == 0xFA65) return "Sem fio 8K";
            if (pid == 0xFA60) return "Sem fio";
            return "PID " + pid.ToString("X4");
        }

        // Lê ao mesmo tempo de todas as interfaces de eventos (mouse no cabo e receptor)
        void MonitorLoop()
        {
            string lastText = null; bool lastOk = false; bool logged = false;
            while (running)
            {
                List<HidInfo> all = null;
                try { all = Enumerate(); } catch (Exception ex) { Log.W("Erro ao enumerar: " + ex.Message); }
                if (all != null)
                {
                    if (!logged || all.Count != lastCount)
                    {
                        lastCount = all.Count; logged = true;
                        foreach (var i in all)
                            Log.W(string.Format("  interface PID {0:X4} UP {1:X4} U {2:X2} in={3} out={4} feat={5}", i.Pid, i.UsagePage, i.Usage, i.InLen, i.OutLen, i.FeatLen));
                    }
                    foreach (var i in all)
                    {
                        if (!((i.UsagePage == 0x000A || i.UsagePage >= 0xFF00) && i.InLen == 5)) continue;
                        bool have;
                        lock (streamsLock) have = streams.ContainsKey(i.Path);
                        if (!have) StartReader(i);
                    }
                    bool wired = false, dongle8k = false, other = false; ushort otherPid = 0;
                    lock (streamsLock)
                        foreach (var i in all)
                            if (streams.ContainsKey(i.Path))
                            {
                                if (i.Pid == 0x205C) wired = true; else if (i.Pid == 0xFA65) dongle8k = true; else { other = true; otherPid = i.Pid; }
                            }
                    bool ok = wired || dongle8k || other;
                    string text = !ok ? "Receptor não encontrado"
                        : wired ? (dongle8k ? "Com fio (cabo) + receptor 8K" : "Com fio (cabo)")
                        : dongle8k ? "Sem fio 8K" : ModeName(otherPid);
                    WiredPresent = wired;
                    if (text != lastText || ok != lastOk)
                    {
                        lastText = text; lastOk = ok; ModeText = text;
                        Log.W("Conexão: " + text);
                        Fire(ok, text);
                    }
                }
                Thread.Sleep(2000);
            }
        }
        int lastCount = -1;
        public bool WiredPresent;

        void StartReader(HidInfo info)
        {
            var h = Native.CreateFile(info.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (h.IsInvalid) return;
            FileStream fs;
            try { fs = new FileStream(h, FileAccess.ReadWrite, Math.Max(info.InLen, 1), false); }
            catch { h.Close(); return; }
            lock (streamsLock) streams[info.Path] = fs;
            Log.W("Lendo eventos de " + ModeName(info.Pid));
            var t = new Thread(() =>
            {
                var buf = new byte[info.InLen];
                try
                {
                    while (running)
                    {
                        int n = fs.Read(buf, 0, buf.Length);
                        if (n <= 0) break;
                        Handle(buf, n);
                    }
                }
                catch { }
                lock (streamsLock) streams.Remove(info.Path);
                try { fs.Dispose(); } catch { }
                Log.W("Parou de ler " + ModeName(info.Pid));
            });
            t.IsBackground = true;
            t.Start();
        }

        // Relatórios de entrada: [id, 8C, tipo, a, b]
        void Handle(byte[] b, int n)
        {
            if (n < 5 || b[1] != 0x8C) return;
            switch (b[2])
            {
                case 0x40:
                    {
                        int pct = b[4];
                        if (pct > 100) return;
                        ChargeState st = b[3] == 3 ? ChargeState.Charging : (b[3] == 2 ? ChargeState.Full : ChargeState.Discharging);
                        var e = BatteryChanged; if (e != null) e(pct, st);
                        break;
                    }
                case 0x10:
                    {
                        int stage = b[3];
                        if (stage >= 1 && stage <= 8) { var e = DpiStageChanged; if (e != null) e(stage - 1); }
                        Log.W("Evento DPI: " + Log.Hex(b, n));
                        break;
                    }
                case 0x20:
                    {
                        int lo = (b[3] & 0x0F) - 1, hi = ((b[3] >> 4) & 0x0F) - 1;
                        var e = PollingChanged; if (e != null) e(lo, hi);
                        Log.W("Evento polling: " + Log.Hex(b, n));
                        break;
                    }
                default:
                    Log.W("Evento: " + Log.Hex(b, n));
                    break;
            }
        }

        // Envia um comando lógico (04, 05, 06, 08, 0C ou um pacote de macro 09 de 0x6F bytes).
        // Receptor 8K (FA65): relatórios de saída de 65 bytes na interface FF00/01, como a hiddriver_8k.dll.
        // Demais receptores (205C, FA60): feature reports na interface 0x0B, como a hiddriver_1/2.dll.
        public bool Send(byte[] cmd, string label)
        {
            lock (sendLock)
            {
                HidInfo outIf = null, featIf = null;
                try
                {
                    foreach (var i in Enumerate())
                    {
                        if (outIf == null && i.UsagePage == 0xFF00 && i.Usage == 0x01 && i.OutLen >= 64) outIf = i;
                        if (featIf == null && i.UsagePage == 0x000B && i.FeatLen > 0) featIf = i;
                    }
                }
                catch (Exception ex) { Log.W("Erro ao enumerar: " + ex.Message); }

                // mouse no cabo tem prioridade (o receptor não alcança o mouse enquanto ele está no fio)
                if (featIf != null) return SendFeatureFramed(featIf, cmd, label);
                if (outIf != null) return SendReport(outIf, cmd, label);
                Log.W("ENVIO " + label + " falhou: nenhuma interface de configuração encontrada");
                return false;
            }
        }

        static void Sum(byte[] b, int from, int toExclusive, int hiIndex)
        {
            int s = 0;
            for (int i = from; i < toExclusive; i++) s += b[i];
            b[hiIndex] = (byte)((s >> 8) & 0xFF);
            b[hiIndex + 1] = (byte)(s & 0xFF);
        }

        bool SendReport(HidInfo f, byte[] cmd, string label)
        {
            var frames = new List<byte[]>();
            if (cmd[0] == 0x09)
            {
                var src = new byte[120];
                Array.Copy(cmd, src, Math.Min(cmd.Length, 120));
                var a = new byte[f.OutLen];
                a[0] = 0x04; a[1] = 0x40; a[2] = 0x00;
                Array.Copy(src, 0, a, 3, 0x3B);
                Sum(a, 0, 0x3E, 0x3E);
                var b = new byte[f.OutLen];
                b[0] = 0x04; b[1] = 0x39; b[2] = 0x01;
                Array.Copy(src, 0x3B, b, 3, 0x34);
                Sum(b, 0, 0x37, 0x37);
                frames.Add(a); frames.Add(b);
            }
            else
            {
                var a = new byte[f.OutLen];
                int len = Math.Min(cmd.Length, f.OutLen - 5);
                a[0] = 0x04; a[1] = (byte)(len + 5); a[2] = 0x00;
                Array.Copy(cmd, 0, a, 3, len);
                Sum(a, 0, len + 3, len + 3);
                frames.Add(a);
            }
            using (var h = Native.CreateFile(f.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (h.IsInvalid)
                {
                    Log.W("ENVIO " + label + " falhou: não abriu a interface FF00 (erro " + Marshal.GetLastWin32Error() + ")");
                    return false;
                }
                for (int k = 0; k < frames.Count; k++)
                {
                    int written;
                    bool ok = Native.WriteFile(h, frames[k], frames[k].Length, out written, IntPtr.Zero);
                    int err = ok ? 0 : Marshal.GetLastWin32Error();
                    Log.W("ENVIO " + label + " [saída " + frames[k].Length + "] " + (ok ? "OK" : "FALHOU erro " + err) + ": " + Log.Hex(frames[k], Math.Min(frames[k].Length, 64)));
                    if (!ok) return false;
                    if (k < frames.Count - 1) Thread.Sleep(200);
                }
            }
            return true;
        }

        bool SendFeatureFramed(HidInfo f, byte[] cmd, string label)
        {
            var frames = new List<byte[]>();
            if (cmd[0] == 0x09) frames.AddRange(Protocol.SplitMacroPacket(cmd));
            else frames.Add(cmd);
            using (var h = Native.CreateFile(f.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (h.IsInvalid)
                {
                    Log.W("ENVIO " + label + " falhou: não abriu a interface 0x0B (erro " + Marshal.GetLastWin32Error() + ")");
                    return false;
                }
                for (int k = 0; k < frames.Count; k++)
                {
                    var data = frames[k];
                    bool ok = Native.HidD_SetFeature(h, data, data.Length);
                    int err = ok ? 0 : Marshal.GetLastWin32Error();
                    if (!ok && data.Length < f.FeatLen)
                    {
                        var pad = new byte[f.FeatLen];
                        Array.Copy(data, pad, data.Length);
                        ok = Native.HidD_SetFeature(h, pad, pad.Length);
                        if (!ok) err = Marshal.GetLastWin32Error();
                    }
                    Log.W("ENVIO " + label + " [feature " + data.Length + "] " + (ok ? "OK" : "FALHOU erro " + err) + ": " + Log.Hex(data, data.Length));
                    if (!ok) return false;
                    if (k < frames.Count - 1) Thread.Sleep(200);
                }
            }
            return true;
        }
    }

    // ------------------------------------------------------------ protocolo
    public static class Protocol
    {
        static void Checksum(byte[] b, int from, int toExclusive, int hiIndex)
        {
            int s = 0;
            for (int i = from; i < toExclusive; i++) s += b[i];
            b[hiIndex] = (byte)((s >> 8) & 0xFF);
            b[hiIndex + 1] = (byte)(s & 0xFF);
        }

        // 04: DPI + atributos do sensor (56 bytes)
        public static byte[] Dpi(MouseConfig c)
        {
            var b = new byte[0x38];
            b[0] = 0x04; b[1] = 0x38; b[2] = 0x01;
            b[3] = (byte)c.Lod;
            b[4] = (byte)c.Ripple;
            int mask = 0;
            for (int i = 0; i < 8; i++) if (c.DpiOn[i] && c.Dpi[i] > 0) mask |= 1 << i;
            b[5] = (byte)mask;
            b[6] = (byte)c.AngleSnap;
            b[7] = (byte)c.MotionSync;
            for (int i = 0; i < 8; i++)
            {
                int raw = c.Dpi[i] / 50 - 1;
                if (raw < 0) continue;
                b[8 + i] = (byte)(raw & 0xFF);
                b[16 + i] = (byte)((raw >> 8) & 0xFF);
            }
            b[24] = (byte)(c.CurrentStage + 1);
            for (int i = 0; i < 8; i++)
            {
                int rgb = c.DpiColor[i];
                b[25 + i * 3] = (byte)((rgb >> 16) & 0xFF);
                b[26 + i * 3] = (byte)((rgb >> 8) & 0xFF);
                b[27 + i * 3] = (byte)(rgb & 0xFF);
            }
            b[49] = 0x01;
            Checksum(b, 3, 50, 50);
            return b;
        }

        // 05: energia, debounce e LED (15 bytes)
        public static byte[] Power(MouseConfig c)
        {
            var b = new byte[0x0F];
            b[0] = 0x05; b[1] = 0x0F; b[2] = 0x01;
            b[3] = (byte)((c.LightMode << 4) & 0xFF);
            b[4] = (byte)((c.SleepDeep & 0xF0) | ((9 - c.LightSpeed) & 0x0F));
            int low = (c.LightMode == 1 || c.LightMode == 5) ? c.LightBrightness : 8;
            b[5] = (byte)(((c.SleepDeep << 4) & 0xF0) | (low & 0x0F));
            b[6] = c.LightColor[0]; b[7] = c.LightColor[1]; b[8] = c.LightColor[2];
            b[9] = (byte)c.SleepLight;
            b[10] = (byte)c.Debounce;
            Checksum(b, 3, 11, 11);
            return b;
        }

        // 06: taxa de polling (9 bytes)
        public static byte[] Polling(MouseConfig c)
        {
            var b = new byte[9];
            b[0] = 0x06; b[1] = 0x09; b[2] = 0x01;
            int normal = Math.Min(c.PollingHs, 3);
            byte x = (byte)((((c.PollingHs + 1) & 0x0F) << 4) | ((normal + 1) & 0x0F));
            b[3] = x; b[4] = (byte)~x;
            return b;
        }

        // 08: mapeamento dos 18 botões (59 bytes)
        public static byte[] Keys(MouseConfig c)
        {
            var b = new byte[0x3B];
            b[0] = 0x08; b[1] = 0x3B; b[2] = 0x01;
            for (int i = 0; i < 18; i++)
            {
                var k = c.Buttons[i];
                byte b0 = 0, b1 = 0, b2 = 0;
                int[] w = FuncCatalog.Wire(k.Func);
                if (w != null) { b0 = (byte)w[0]; b1 = (byte)w[1]; b2 = (byte)w[2]; }
                if (k.Func == FuncCatalog.Shortcut) { b1 = (byte)k.Mod; b2 = (byte)k.Key; }
                else if (k.Func == FuncCatalog.MacroFunc) { b1 = 0; b2 = (byte)MacroBase[i]; }
                b[3 + i * 3] = b0; b[4 + i * 3] = b1; b[5 + i * 3] = b2;
            }
            Checksum(b, 3, 0x39, 0x39);
            return b;
        }

        // Página inicial de macro de cada slot (0 = slot sem macro)
        public static readonly int[] MacroBase = { 1, 5, 9, 0, 0, 0, 13, 17, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
        public const int MacroPagesPerSlot = 4;

        // 09: macro. Retorna os pacotes lógicos de 0x6F bytes.
        public static List<byte[]> Macro(Macro m, int mode, int loops, int basePage, out bool truncated)
        {
            var packets = new List<byte[]>();
            truncated = false;
            var ev = m.Events;
            int idx = 0, page = basePage;
            while (true)
            {
                var b = new byte[0x6F];
                b[0] = 0x09; b[1] = 0x6F; b[2] = (byte)page;
                if (idx == 0)
                {
                    b[3] = (byte)mode;
                    b[7] = (byte)(loops <= 0 ? 1 : Math.Min(loops, 255));
                }
                int c = 0, units = 0;
                bool more = false;
                while (idx < ev.Count)
                {
                    var e = ev[idx];
                    var enc = new List<byte>();
                    int u;
                    int d = Math.Max(0, Math.Min(e.Delay, 25599));
                    if (d > 0x7F)
                    {
                        int q = d / 100, r = d % 100; if (r < 2) r = 2;
                        if (e.Type == 0)
                        {
                            enc.Add((byte)r); enc.Add(0xF6);
                            enc.Add((byte)(e.Dx >> 8)); enc.Add((byte)e.Dx); enc.Add((byte)(e.Dy >> 8)); enc.Add((byte)e.Dy);
                            enc.Add((byte)q); enc.Add(0x03); u = 4;
                        }
                        else
                        {
                            enc.Add((byte)(e.Type == 1 ? r : (r | 0x80))); enc.Add((byte)e.Key);
                            enc.Add((byte)q); enc.Add(0x03); u = 2;
                        }
                    }
                    else
                    {
                        int bl = d < 2 ? 2 : d;
                        if (e.Type == 0)
                        {
                            enc.Add((byte)bl); enc.Add(0xF6);
                            enc.Add((byte)(e.Dx >> 8)); enc.Add((byte)e.Dx); enc.Add((byte)(e.Dy >> 8)); enc.Add((byte)e.Dy);
                            u = 3;
                        }
                        else
                        {
                            enc.Add((byte)(e.Type == 1 ? bl : (bl | 0x80))); enc.Add((byte)e.Key);
                            u = 1;
                        }
                    }
                    if (c + enc.Count > 0x62)
                    {
                        // continua na próxima página
                        b[9 + c] = (byte)(page + 1); b[10 + c] = 0xFE;
                        units += 1;
                        more = true;
                        break;
                    }
                    for (int k = 0; k < enc.Count; k++) b[9 + c + k] = enc[k];
                    c += enc.Count; units += u; idx++;
                }
                b[8] = (byte)units;
                Checksum(b, 3, 0x6D, 0x6D);
                packets.Add(b);
                if (!more) break;
                page++;
                if (packets.Count >= MacroPagesPerSlot) { truncated = true; break; }
            }
            return packets;
        }

        // Divide um pacote 09 em dois relatórios de 64 bytes, como o software original faz no receptor 8K
        public static List<byte[]> SplitMacroPacket(byte[] p)
        {
            var list = new List<byte[]>();
            var src = new byte[120];
            Array.Copy(p, 3, src, 0, Math.Min(p.Length - 3, 118));
            for (int k = 0; k < 2; k++)
            {
                var r = new byte[0x40];
                r[0] = 0x09; r[1] = 0x40; r[2] = p[2]; r[3] = (byte)k;
                Array.Copy(src, k * 60, r, 4, 60);
                list.Add(r);
            }
            return list;
        }

        // 0C: restaurar padrão de fábrica
        public static byte[] FactoryReset()
        {
            var b = new byte[10];
            b[0] = 0x0C; b[1] = 0x0A; b[2] = 0x01; b[3] = 0xFE; b[4] = 0x01; b[5] = 0xFE;
            return b;
        }
    }
}
