# FennerProbe.ps1 - teste de leitura da bateria do PCYES Fenner 8K
# So LE dados do mouse; nao envia nenhum comando nem altera configuracoes.
# Uso: feche o software original da Fenner (bandeja tambem) e rode:
#   powershell -ExecutionPolicy Bypass -File .\FennerProbe.ps1
# Deixe rodando ~2 minutos. Mexa o mouse, conecte/desconecte o cabo de carga.

param([int]$Seconds = 180)

$src = @"
using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

public static class FennerProbe
{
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

    static StreamWriter log;
    static object lk = new object();
    static void W(string s)
    {
        lock (lk)
        {
            string line = DateTime.Now.ToString("HH:mm:ss.fff") + "  " + s;
            Console.WriteLine(line);
            if (log != null) { log.WriteLine(line); log.Flush(); }
        }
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

    static string Hex(byte[] b, int n)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < n; i++) sb.Append(b[i].ToString("X2")).Append(' ');
        return sb.ToString().TrimEnd();
    }

    static void Reader(string path, int len, string tag)
    {
        var h = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (h.IsInvalid) { W(tag + " nao abriu para leitura (erro " + Marshal.GetLastWin32Error() + ")"); return; }
        W(tag + " ouvindo...");
        var fs = new FileStream(h, FileAccess.ReadWrite, Math.Max(len, 1), false);
        var buf = new byte[len];
        try
        {
            while (true)
            {
                int n = fs.Read(buf, 0, len);
                if (n <= 0) break;
                string extra = "";
                if (n >= 5 && buf[2] == 0x40)
                {
                    string st = buf[3] == 2 ? "CARREGADA/COMPLETA" : buf[3] == 3 ? "CARREGANDO" : "status " + buf[3];
                    extra = "   <== BATERIA: " + buf[4] + "%  (" + st + ")";
                }
                W(tag + " IN: " + Hex(buf, n) + extra);
            }
        }
        catch (Exception ex) { W(tag + " parou: " + ex.Message); }
    }

    public static void Run(int seconds, string logPath)
    {
        log = new StreamWriter(logPath, false, Encoding.UTF8);
        W("Procurando dispositivos VID 1D57 ...");
        int found = 0;
        foreach (var p in Paths())
        {
            var h = CreateFile(p, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (h.IsInvalid) continue;
            var a = new HIDD_ATTRIBUTES(); a.Size = Marshal.SizeOf(a);
            if (!HidD_GetAttributes(h, ref a) || a.VendorID != 0x1D57) { h.Close(); continue; }
            IntPtr pp; var c = new HIDP_CAPS();
            if (HidD_GetPreparsedData(h, out pp)) { HidP_GetCaps(pp, ref c); HidD_FreePreparsedData(pp); }
            h.Close();
            found++;
            string tag = string.Format("[PID {0:X4} UP {1:X4} U {2:X2}]", a.ProductID, c.UsagePage, c.Usage);
            W(string.Format("{0} in={1} out={2} feat={3}  {4}", tag, c.InputReportByteLength, c.OutputReportByteLength, c.FeatureReportByteLength, p));
            if ((c.UsagePage >= 0xFF00 || c.UsagePage == 0x000A) && c.InputReportByteLength > 0)
            {
                string pth = p; int len = c.InputReportByteLength; string t = tag;
                var th = new Thread(() => Reader(pth, len, t)); th.IsBackground = true; th.Start();
            }
        }
        if (found == 0) W("Nenhum dispositivo 1D57 encontrado. O receptor/mouse esta conectado?");
        W("Ouvindo por " + seconds + "s. Mexa o mouse, ligue/desligue o cabo de carga...");
        Thread.Sleep(4000);
        string exe = @"C:\Program Files (x86)\Fenner\Mouse.exe";
        if (File.Exists(exe)) { W("Abrindo o software original para capturar a leitura inicial..."); try { System.Diagnostics.Process.Start(exe); } catch (Exception ex) { W("Nao abriu: " + ex.Message); } }
        Thread.Sleep(Math.Max(0, seconds * 1000 - 4000));
        W("Fim.");
        log.Close();
    }
}
"@

Add-Type -TypeDefinition $src -Language CSharp
$logPath = Join-Path $PSScriptRoot "FennerProbe-log.txt"
[FennerProbe]::Run($Seconds, $logPath)
Write-Host ""
Write-Host "Log salvo em: $logPath"
Read-Host "Pressione Enter para fechar"
