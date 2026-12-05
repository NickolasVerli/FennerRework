// Fenner Control - modelo de configuração, catálogo de funções, teclas, perfis e importação
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace FennerControl
{
    // ------------------------------------------------------------ funções dos botões
    public class FuncDef
    {
        public int Id; public string Name; public string Category;
        public FuncDef(int id, string name, string cat) { Id = id; Name = name; Category = cat; }
        public override string ToString() { return Name; }
    }

    public static class FuncCatalog
    {
        public const int Shortcut = 16;
        public const int MacroFunc = 17;
        public const int Disabled = 0;

        // id interno -> bytes enviados ao mouse (tabela extraída do software original)
        static readonly int[,] wire = {
            {0,1,0,0},{1,2,0,0},{2,3,0,0},{3,4,0,0},{4,6,0,0},{5,5,0,0},{9,7,0,0},{10,8,0,0},{11,9,0,0},{12,10,0,0},
            {13,11,0,0},{14,12,0,0},{6,13,0,0},{7,14,0,0},{8,15,0,0},{16,17,0,0},{17,18,0,0},{19,19,0,0},{115,20,0,0},{21,43,0,0},
            {22,16,0,3},{23,41,0,3},{54,52,0,0},{55,53,0,0},{56,54,0,0},{52,60,0,0},{24,40,0,0},{64,21,0,0},{67,22,0,0},{68,23,0,0},
            {65,24,0,0},{66,25,0,0},{71,26,0,0},{69,27,0,0},{70,28,0,0},{88,29,0,0},{87,30,0,0},{81,17,3,18},{82,32,0,0},{83,33,0,0},
            {84,34,0,0},{89,35,0,0},{85,36,0,0},{80,37,0,0},{86,38,0,0},{32,17,1,27},{33,17,1,6},{34,17,1,25},{35,17,1,18},{47,17,1,17},
            {36,17,1,22},{41,17,1,19},{37,17,1,9},{38,17,1,28},{39,17,1,29},{48,17,1,46},{49,17,1,45},{40,17,1,4},{43,17,4,43},{44,17,8,7},
            {42,17,4,61},{45,17,8,21},{46,17,8,15},{50,17,10,22}
        };

        public static int[] Wire(int id)
        {
            for (int i = 0; i < wire.GetLength(0); i++)
                if (wire[i, 0] == id) return new[] { wire[i, 1], wire[i, 2], wire[i, 3] };
            return null;
        }

        public static readonly string[] Categories = { "Mouse", "DPI", "Multimídia", "Navegador e sistema", "Atalhos prontos", "Teclado", "Macro", "Desativado" };

        public static readonly FuncDef[] All = {
            new FuncDef(1, "Clique esquerdo", "Mouse"),
            new FuncDef(2, "Clique direito", "Mouse"),
            new FuncDef(3, "Clique do meio", "Mouse"),
            new FuncDef(4, "Avançar", "Mouse"),
            new FuncDef(5, "Voltar", "Mouse"),
            new FuncDef(9, "Duplo clique", "Mouse"),
            new FuncDef(10, "Disparo rápido", "Mouse"),
            new FuncDef(11, "Rolar para cima", "Mouse"),
            new FuncDef(12, "Rolar para baixo", "Mouse"),
            new FuncDef(13, "Inclinar para a esquerda", "Mouse"),
            new FuncDef(14, "Inclinar para a direita", "Mouse"),
            new FuncDef(22, "Mira fácil (sniper)", "Mouse"),
            new FuncDef(6, "Ciclo de DPI", "DPI"),
            new FuncDef(7, "DPI +", "DPI"),
            new FuncDef(8, "DPI −", "DPI"),
            new FuncDef(23, "Ciclo do LED", "DPI"),
            new FuncDef(65, "Reproduzir / pausar", "Multimídia"),
            new FuncDef(66, "Parar", "Multimídia"),
            new FuncDef(67, "Faixa anterior", "Multimídia"),
            new FuncDef(68, "Próxima faixa", "Multimídia"),
            new FuncDef(69, "Volume +", "Multimídia"),
            new FuncDef(70, "Volume −", "Multimídia"),
            new FuncDef(71, "Mudo", "Multimídia"),
            new FuncDef(64, "Abrir player", "Multimídia"),
            new FuncDef(80, "Página inicial", "Navegador e sistema"),
            new FuncDef(83, "Voltar (navegador)", "Navegador e sistema"),
            new FuncDef(82, "Avançar (navegador)", "Navegador e sistema"),
            new FuncDef(85, "Atualizar", "Navegador e sistema"),
            new FuncDef(84, "Parar carregamento", "Navegador e sistema"),
            new FuncDef(86, "Pesquisar", "Navegador e sistema"),
            new FuncDef(81, "Favoritos", "Navegador e sistema"),
            new FuncDef(87, "E-mail", "Navegador e sistema"),
            new FuncDef(88, "Calculadora", "Navegador e sistema"),
            new FuncDef(89, "Este computador", "Navegador e sistema"),
            new FuncDef(33, "Copiar (Ctrl+C)", "Atalhos prontos"),
            new FuncDef(34, "Colar (Ctrl+V)", "Atalhos prontos"),
            new FuncDef(32, "Recortar (Ctrl+X)", "Atalhos prontos"),
            new FuncDef(39, "Desfazer (Ctrl+Z)", "Atalhos prontos"),
            new FuncDef(38, "Refazer (Ctrl+Y)", "Atalhos prontos"),
            new FuncDef(40, "Selecionar tudo (Ctrl+A)", "Atalhos prontos"),
            new FuncDef(36, "Salvar (Ctrl+S)", "Atalhos prontos"),
            new FuncDef(35, "Abrir (Ctrl+O)", "Atalhos prontos"),
            new FuncDef(47, "Novo (Ctrl+N)", "Atalhos prontos"),
            new FuncDef(37, "Localizar (Ctrl+F)", "Atalhos prontos"),
            new FuncDef(41, "Imprimir (Ctrl+P)", "Atalhos prontos"),
            new FuncDef(48, "Zoom + (Ctrl+=)", "Atalhos prontos"),
            new FuncDef(49, "Zoom − (Ctrl+-)", "Atalhos prontos"),
            new FuncDef(43, "Alternar janelas (Alt+Tab)", "Atalhos prontos"),
            new FuncDef(42, "Fechar janela (Alt+F4)", "Atalhos prontos"),
            new FuncDef(44, "Mostrar área de trabalho (Win+D)", "Atalhos prontos"),
            new FuncDef(45, "Executar (Win+R)", "Atalhos prontos"),
            new FuncDef(46, "Bloquear o PC (Win+L)", "Atalhos prontos"),
            new FuncDef(50, "Captura de tela (Win+Shift+S)", "Atalhos prontos"),
            new FuncDef(16, "Combinação de teclas", "Teclado"),
            new FuncDef(17, "Macro", "Macro"),
            new FuncDef(0, "Desativado", "Desativado")
        };

        public static FuncDef Get(int id)
        {
            foreach (var f in All) if (f.Id == id) return f;
            return null;
        }

        public static List<FuncDef> InCategory(string cat)
        {
            var l = new List<FuncDef>();
            foreach (var f in All) if (f.Category == cat) l.Add(f);
            return l;
        }
    }

    // ------------------------------------------------------------ teclas (HID)
    public static class HidKeys
    {
        // virtual-key do Windows -> uso HID de teclado
        static readonly Dictionary<int, int> vkToHid = new Dictionary<int, int>();
        static readonly Dictionary<int, string> names = new Dictionary<int, string>();

        static void Add(int vk, int hid, string name) { if (vk >= 0) vkToHid[vk] = hid; names[hid] = name; }

        static HidKeys()
        {
            for (int i = 0; i < 26; i++) Add(0x41 + i, 4 + i, ((char)('A' + i)).ToString());
            for (int i = 1; i <= 9; i++) Add(0x30 + i, 29 + i, i.ToString());
            Add(0x30, 39, "0");
            Add(0x0D, 40, "Enter"); Add(0x1B, 41, "Esc"); Add(0x08, 42, "Backspace"); Add(0x09, 43, "Tab"); Add(0x20, 44, "Espaço");
            Add(0xBD, 45, "-"); Add(0xBB, 46, "="); Add(0xDB, 47, "´"); Add(0xDD, 48, "["); Add(0xDC, 50, "]");
            Add(0xBA, 51, "Ç"); Add(0xDE, 52, "~"); Add(0xC0, 53, "'"); Add(0xBC, 54, ","); Add(0xBE, 55, "."); Add(0xBF, 56, ";");
            Add(0xC1, 135, "/"); Add(0xE2, 100, "\\");
            Add(0x14, 57, "Caps Lock");
            for (int i = 0; i < 12; i++) Add(0x70 + i, 58 + i, "F" + (i + 1));
            Add(0x2C, 70, "Print Screen"); Add(0x91, 71, "Scroll Lock"); Add(0x13, 72, "Pause");
            Add(0x2D, 73, "Insert"); Add(0x24, 74, "Home"); Add(0x21, 75, "Page Up"); Add(0x2E, 76, "Delete");
            Add(0x23, 77, "End"); Add(0x22, 78, "Page Down");
            Add(0x27, 79, "→"); Add(0x25, 80, "←"); Add(0x28, 81, "↓"); Add(0x26, 82, "↑");
            Add(0x90, 83, "Num Lock"); Add(0x6F, 84, "Num /"); Add(0x6A, 85, "Num *"); Add(0x6D, 86, "Num -"); Add(0x6B, 87, "Num +");
            for (int i = 1; i <= 9; i++) Add(0x60 + i, 88 + i, "Num " + i);
            Add(0x60, 98, "Num 0"); Add(0x6E, 99, "Num ,");
            Add(0x5D, 101, "Menu");
            Add(0xA2, 224, "Ctrl"); Add(0xA0, 225, "Shift"); Add(0xA4, 226, "Alt"); Add(0x5B, 227, "Win");
            Add(0xA3, 228, "Ctrl dir."); Add(0xA1, 229, "Shift dir."); Add(0xA5, 230, "AltGr"); Add(0x5C, 231, "Win dir.");
            Add(0x11, 224, "Ctrl"); Add(0x10, 225, "Shift"); Add(0x12, 226, "Alt");
            names[224] = "Ctrl"; names[225] = "Shift"; names[226] = "Alt"; names[227] = "Win";
        }

        public static int FromVk(int vk) { int h; return vkToHid.TryGetValue(vk, out h) ? h : 0; }
        public static string Name(int hid) { string n; return names.TryGetValue(hid, out n) ? n : ("Tecla " + hid); }
        public static bool IsModifier(int hid) { return hid >= 224 && hid <= 231; }
        public static int ModBit(int hid)
        {
            switch (hid) { case 224: case 228: return 1; case 225: case 229: return 2; case 226: case 230: return 4; case 227: case 231: return 8; }
            return 0;
        }
        public static string ComboText(int mod, int key)
        {
            var parts = new List<string>();
            if ((mod & 1) != 0) parts.Add("Ctrl");
            if ((mod & 2) != 0) parts.Add("Shift");
            if ((mod & 4) != 0) parts.Add("Alt");
            if ((mod & 8) != 0) parts.Add("Win");
            if (key != 0) parts.Add(Name(key));
            return parts.Count == 0 ? "(nenhuma)" : string.Join(" + ", parts.ToArray());
        }
    }

    // ------------------------------------------------------------ macros
    public class MacroEvent
    {
        public int Type;   // 0 = mover cursor, 1 = pressionar, 2 = soltar
        public int Key;    // uso HID
        public int Delay;  // ms após o evento
        public int Dx, Dy;
        public MacroEvent Clone() { var e = new MacroEvent(); e.Type = Type; e.Key = Key; e.Delay = Delay; e.Dx = Dx; e.Dy = Dy; return e; }
        public string Describe()
        {
            if (Type == 0) return "Mover cursor (" + Dx + ", " + Dy + ")";
            return (Type == 1 ? "Pressionar " : "Soltar ") + HidKeys.Name(Key);
        }
    }

    public class Macro
    {
        public string Name = "Nova macro";
        public List<MacroEvent> Events = new List<MacroEvent>();
        public Macro Clone()
        {
            var m = new Macro(); m.Name = Name;
            foreach (var e in Events) m.Events.Add(e.Clone());
            return m;
        }
        public int TotalMs { get { int t = 0; foreach (var e in Events) t += e.Delay; return t; } }
    }

    // ------------------------------------------------------------ botões
    public class ButtonAssign
    {
        public int Func;
        public int Key;          // combinação: tecla HID
        public int Mod;          // combinação: 1 Ctrl, 2 Shift, 4 Alt, 8 Win
        public string MacroName = "";
        public int MacroMode;    // 0 = repetir N vezes, 1 = até apertar outra tecla, 2 = enquanto segurar
        public int MacroLoops = 1;
        public ButtonAssign Clone()
        {
            var b = new ButtonAssign(); b.Func = Func; b.Key = Key; b.Mod = Mod; b.MacroName = MacroName; b.MacroMode = MacroMode; b.MacroLoops = MacroLoops;
            return b;
        }
        public string Describe()
        {
            if (Func == FuncCatalog.Shortcut) return HidKeys.ComboText(Mod, Key);
            if (Func == FuncCatalog.MacroFunc) return "Macro: " + (string.IsNullOrEmpty(MacroName) ? "(nenhuma)" : MacroName);
            var f = FuncCatalog.Get(Func);
            return f == null ? "Função " + Func : f.Name;
        }
    }

    public class PhysicalButton
    {
        public int Slot; public string Name; public string Hint;
        public PhysicalButton(int slot, string name, string hint) { Slot = slot; Name = name; Hint = hint; }
    }

    // ------------------------------------------------------------ configuração do mouse
    public class MouseConfig
    {
        public string Name = "Perfil 1";
        public int[] Dpi = { 800, 1600, 2400, 3200, 4800, 26000, 0, 0 };
        public bool[] DpiOn = { true, true, true, true, true, true, false, false };
        public int[] DpiColor = { 0xFF0000, 0x00FF00, 0x0000FF, 0xFFFF00, 0xFF00FF, 0x00FFFF, 0xFFFFFF, 0xFF8000 };
        public int CurrentStage = 2;
        public int PollingHs = 3;        // 0..6 = 125,250,500,1000,2000,4000,8000 Hz
        public int Lod = 0;              // 0 = 1 mm, 1 = 2 mm
        public int Ripple = 1;
        public int AngleSnap = 0;
        public int MotionSync = 1;
        public int Debounce = 4;         // unidades de 2 ms (2..25)
        public int SleepLight = 1;       // unidades de 0,5 min (1..60)
        public int SleepDeep = 10;       // minutos (1..60)
        public int LightMode = 0, LightBrightness = 8, LightSpeed = 6;
        public byte[] LightColor = { 0x00, 0x00, 0xFF };
        public ButtonAssign[] Buttons = new ButtonAssign[18];
        public List<Macro> Macros = new List<Macro>();

        public static readonly int[] PollingRates = { 125, 250, 500, 1000, 2000, 4000, 8000 };
        // Botões configuráveis. O botão de DPI (slot 3) e a rolagem da roda (16/17) ficam com a função de fábrica.
        public static readonly PhysicalButton[] Physical = {
            new PhysicalButton(0, "Botão esquerdo", "Botão 1"),
            new PhysicalButton(1, "Botão direito", "Botão 2"),
            new PhysicalButton(2, "Clique da roda", "Botão 3"),
            new PhysicalButton(6, "Lateral frontal", "Botão 4"),
            new PhysicalButton(7, "Lateral traseiro", "Botão 5")
        };

        public MouseConfig()
        {
            int[] def = { 1, 2, 3, 6, 7, 8, 4, 5, 0, 0, 0, 0, 0, 0, 0, 0, 11, 12 };
            for (int i = 0; i < 18; i++) { Buttons[i] = new ButtonAssign(); Buttons[i].Func = def[i]; }
        }

        public MouseConfig Clone()
        {
            var c = new MouseConfig();
            c.Load(Serialize());
            return c;
        }

        public Macro FindMacro(string name)
        {
            foreach (var m in Macros) if (m.Name == name) return m;
            return null;
        }

        public int EnabledStageCount { get { int n = 0; for (int i = 0; i < 8; i++) if (DpiOn[i] && Dpi[i] > 0) n++; return n; } }

        // ------------------------------------------------ serialização simples (chave=valor)
        static string Esc(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "").Replace("|", "\\p").Replace(";", "\\s"); }
        static string Unesc(string s)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char n = s[++i];
                    sb.Append(n == 'n' ? '\n' : n == 'p' ? '|' : n == 's' ? ';' : n);
                }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }
        static string Join(int[] a) { var p = new string[a.Length]; for (int i = 0; i < a.Length; i++) p[i] = a[i].ToString(CultureInfo.InvariantCulture); return string.Join(",", p); }
        static int[] Ints(string s, int n)
        {
            var r = new int[n]; var p = s.Split(',');
            for (int i = 0; i < n && i < p.Length; i++) int.TryParse(p[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out r[i]);
            return r;
        }

        public string Serialize()
        {
            var sb = new StringBuilder();
            sb.Append("name=").Append(Esc(Name)).Append("\r\n");
            sb.Append("dpi=").Append(Join(Dpi)).Append("\r\n");
            var on = new int[8]; for (int i = 0; i < 8; i++) on[i] = DpiOn[i] ? 1 : 0;
            sb.Append("dpiOn=").Append(Join(on)).Append("\r\n");
            sb.Append("dpiColor=").Append(Join(DpiColor)).Append("\r\n");
            sb.Append("stage=").Append(CurrentStage).Append("\r\n");
            sb.Append("polling=").Append(PollingHs).Append("\r\n");
            sb.Append("lod=").Append(Lod).Append("\r\n");
            sb.Append("ripple=").Append(Ripple).Append("\r\n");
            sb.Append("angle=").Append(AngleSnap).Append("\r\n");
            sb.Append("motion=").Append(MotionSync).Append("\r\n");
            sb.Append("debounce=").Append(Debounce).Append("\r\n");
            sb.Append("sleepLight=").Append(SleepLight).Append("\r\n");
            sb.Append("sleepDeep=").Append(SleepDeep).Append("\r\n");
            sb.Append("light=").Append(Join(new[] { LightMode, LightBrightness, LightSpeed, LightColor[0], LightColor[1], LightColor[2] })).Append("\r\n");
            for (int i = 0; i < 18; i++)
            {
                var b = Buttons[i];
                sb.Append("btn").Append(i).Append('=').Append(Join(new[] { b.Func, b.Key, b.Mod, b.MacroMode, b.MacroLoops })).Append('|').Append(Esc(b.MacroName)).Append("\r\n");
            }
            for (int i = 0; i < Macros.Count; i++)
            {
                var m = Macros[i];
                sb.Append("macro").Append(i).Append('=').Append(Esc(m.Name)).Append('|');
                var evs = new List<string>();
                foreach (var e in m.Events) evs.Add(Join(new[] { e.Type, e.Key, e.Delay, e.Dx, e.Dy }));
                sb.Append(string.Join(";", evs.ToArray())).Append("\r\n");
            }
            return sb.ToString();
        }

        public void Load(string text)
        {
            Macros.Clear();
            var macroLines = new SortedDictionary<int, string>();
            foreach (var raw in text.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                int eq = line.IndexOf('='); if (eq <= 0) continue;
                string k = line.Substring(0, eq), v = line.Substring(eq + 1);
                int n;
                switch (k)
                {
                    case "name": Name = Unesc(v); break;
                    case "dpi": Dpi = Ints(v, 8); break;
                    case "dpiOn": { var a = Ints(v, 8); for (int i = 0; i < 8; i++) DpiOn[i] = a[i] != 0; break; }
                    case "dpiColor": DpiColor = Ints(v, 8); break;
                    case "stage": int.TryParse(v, out CurrentStage); break;
                    case "polling": int.TryParse(v, out PollingHs); break;
                    case "lod": int.TryParse(v, out Lod); break;
                    case "ripple": int.TryParse(v, out Ripple); break;
                    case "angle": int.TryParse(v, out AngleSnap); break;
                    case "motion": int.TryParse(v, out MotionSync); break;
                    case "debounce": int.TryParse(v, out Debounce); break;
                    case "sleepLight": int.TryParse(v, out SleepLight); break;
                    case "sleepDeep": int.TryParse(v, out SleepDeep); break;
                    case "light":
                        {
                            var a = Ints(v, 6);
                            LightMode = a[0]; LightBrightness = a[1]; LightSpeed = a[2];
                            LightColor = new[] { (byte)a[3], (byte)a[4], (byte)a[5] };
                            break;
                        }
                    default:
                        if (k.StartsWith("btn") && int.TryParse(k.Substring(3), out n) && n >= 0 && n < 18)
                        {
                            int bar = v.IndexOf('|');
                            var a = Ints(bar >= 0 ? v.Substring(0, bar) : v, 5);
                            var b = new ButtonAssign();
                            b.Func = a[0]; b.Key = a[1]; b.Mod = a[2]; b.MacroMode = a[3]; b.MacroLoops = a[4] <= 0 ? 1 : a[4];
                            b.MacroName = bar >= 0 ? Unesc(v.Substring(bar + 1)) : "";
                            Buttons[n] = b;
                        }
                        else if (k.StartsWith("macro") && int.TryParse(k.Substring(5), out n)) macroLines[n] = v;
                        break;
                }
            }
            foreach (var kv in macroLines)
            {
                string v = kv.Value;
                int bar = v.IndexOf('|');
                var m = new Macro();
                m.Name = Unesc(bar >= 0 ? v.Substring(0, bar) : v);
                if (bar >= 0)
                    foreach (var es in v.Substring(bar + 1).Split(';'))
                    {
                        if (es.Trim().Length == 0) continue;
                        var a = Ints(es, 5);
                        var e = new MacroEvent(); e.Type = a[0]; e.Key = a[1]; e.Delay = a[2]; e.Dx = a[3]; e.Dy = a[4];
                        m.Events.Add(e);
                    }
                Macros.Add(m);
            }
            Sanitize();
        }

        public void Sanitize()
        {
            for (int i = 0; i < 8; i++)
            {
                if (Dpi[i] != 0) Dpi[i] = Math.Max(50, Math.Min(26000, (Dpi[i] / 50) * 50));
            }
            if (EnabledStageCount == 0) { Dpi[0] = Math.Max(Dpi[0], 800); DpiOn[0] = true; }
            if (CurrentStage < 0 || CurrentStage > 7 || !DpiOn[CurrentStage] || Dpi[CurrentStage] == 0)
            {
                CurrentStage = 0;
                for (int i = 0; i < 8; i++) if (DpiOn[i] && Dpi[i] > 0) { CurrentStage = i; break; }
            }
            PollingHs = Math.Max(0, Math.Min(6, PollingHs));
            Lod = Lod == 1 ? 1 : 0; Ripple = Ripple != 0 ? 1 : 0; AngleSnap = AngleSnap != 0 ? 1 : 0; MotionSync = MotionSync != 0 ? 1 : 0;
            Debounce = Math.Max(1, Math.Min(25, Debounce));
            SleepLight = Math.Max(1, Math.Min(60, SleepLight));
            SleepDeep = Math.Max(1, Math.Min(60, SleepDeep));
            for (int i = 0; i < 18; i++) if (Buttons[i] == null) { Buttons[i] = new ButtonAssign(); }
        }

        public void SaveTo(string path) { File.WriteAllText(path, Serialize(), Encoding.UTF8); }
        public static MouseConfig LoadFrom(string path) { var c = new MouseConfig(); c.Load(File.ReadAllText(path, Encoding.UTF8)); return c; }

        // ------------------------------------------------ importação do software original (pro.data)
        const int ProfileSize = 0x18CA8;

        public static List<MouseConfig> ImportLegacy(string path)
        {
            var list = new List<MouseConfig>();
            if (!File.Exists(path)) return list;
            byte[] d = File.ReadAllBytes(path);
            int count = (d.Length - 4) / ProfileSize;
            for (int p = 0; p < count; p++)
            {
                int o = 4 + p * ProfileSize;
                bool any = false;
                for (int i = 0; i < 64 && !any; i++) if (d[o + i] != 0) any = true;
                if (!any) continue;
                list.Add(ParseLegacy(d, o));
            }
            return list;
        }

        static int I32(byte[] d, int o) { return BitConverter.ToInt32(d, o); }

        static MouseConfig ParseLegacy(byte[] d, int P)
        {
            var c = new MouseConfig();
            c.Name = WStr(d, P, 32);
            if (c.Name.Length == 0) c.Name = "Importado";
            for (int i = 0; i < 8; i++)
            {
                c.Dpi[i] = I32(d, P + 0x8C4 + i * 4) * 50;
                c.DpiOn[i] = I32(d, P + 0x904 + i * 4) == 1;
                int o = P + 0x968 + i * 4;
                c.DpiColor[i] = (d[o] << 16) | (d[o + 1] << 8) | d[o + 2];
            }
            c.CurrentStage = I32(d, P + 0x930);
            c.PollingHs = I32(d, P + 0x938);
            c.Lod = I32(d, P + 0x8B4);
            c.Ripple = I32(d, P + 0x940);
            c.AngleSnap = I32(d, P + 0x944);
            c.MotionSync = I32(d, P + 0x948);
            c.LightBrightness = I32(d, P + 0x924);
            c.LightSpeed = I32(d, P + 0x928);
            c.SleepDeep = I32(d, P + 0x92C);
            c.SleepLight = I32(d, P + 0x94C);
            c.LightMode = I32(d, P + 0x950);
            c.Debounce = I32(d, P + 0x95C);
            c.LightColor = new[] { d[P + 0x964], d[P + 0x965], d[P + 0x966] };
            for (int i = 0; i < 18; i++)
            {
                int K = P + 0x9A8 + i * 0x1020;
                var b = new ButtonAssign();
                b.Func = d[K + 1];
                b.Key = d[K + 3];
                b.Mod = d[K + 7];
                if (b.Func == FuncCatalog.MacroFunc)
                {
                    b.MacroMode = I32(d, K + 0x0C);
                    b.MacroLoops = Math.Max(1, I32(d, K + 0x40));
                    var m = new Macro();
                    m.Name = WStr(d, K + 0x10, 24);
                    if (m.Name.Length == 0) m.Name = "Macro do botão " + (i + 1);
                    int n = BitConverter.ToUInt16(d, K + 0x44);
                    for (int e = 0; e < n && e < 180; e++)
                    {
                        int E = K + 0x440 + e * 16;
                        var ev = new MacroEvent();
                        ev.Key = d[E + 1]; ev.Type = d[E + 2]; ev.Delay = BitConverter.ToUInt16(d, E + 4);
                        ev.Dx = I32(d, E + 8); ev.Dy = I32(d, E + 12);
                        m.Events.Add(ev);
                    }
                    string baseName = m.Name; int suffix = 2;
                    while (c.FindMacro(m.Name) != null) m.Name = baseName + " " + (suffix++);
                    c.Macros.Add(m);
                    b.MacroName = m.Name;
                }
                c.Buttons[i] = b;
            }
            c.Sanitize();
            return c;
        }

        static string WStr(byte[] d, int o, int maxChars)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < maxChars; i++)
            {
                char ch = (char)BitConverter.ToUInt16(d, o + i * 2);
                if (ch == 0) break;
                sb.Append(ch);
            }
            return sb.ToString();
        }
    }

    // ------------------------------------------------------------ preferências do app
    public class AppSettings
    {
        public int LowThreshold = 20;
        public int CriticalThreshold = 10;
        public bool NotifyFull = true;
        public string ActiveProfile = "";
        public bool FirstRunDone = false;

        static string FilePath { get { return Path.Combine(AppPaths.Dir, "settings.ini"); } }

        public static AppSettings Load()
        {
            var s = new AppSettings();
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
                    else if (k == "ActiveProfile") s.ActiveProfile = v;
                    else if (k == "FirstRunDone") s.FirstRunDone = v == "1";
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
                    "LowThreshold=" + LowThreshold + "\r\nCriticalThreshold=" + CriticalThreshold +
                    "\r\nNotifyFull=" + (NotifyFull ? "1" : "0") + "\r\nActiveProfile=" + ActiveProfile +
                    "\r\nFirstRunDone=" + (FirstRunDone ? "1" : "0") + "\r\n");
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
                    string exe = System.Reflection.Assembly.GetEntryAssembly().Location;
                    if (value) k.SetValue("FennerControl", "\"" + exe + "\" --tray");
                    else k.DeleteValue("FennerControl", false);
                }
            }
        }
    }

    // ------------------------------------------------------------ histórico de bateria
    public class HistPoint
    {
        public DateTime Time; public int Pct; public bool Charging;
        public HistPoint(DateTime t, int p, bool c) { Time = t; Pct = p; Charging = c; }
    }

    public class History
    {
        // Um ponto é gravado quando a porcentagem ou o estado de carga mudam, ou a cada 10 min sem mudança.
        public List<HistPoint> Points = new List<HistPoint>();
        static string FilePath { get { return Path.Combine(AppPaths.Dir, "history.csv"); } }
        DateTime lastSaved = DateTime.MinValue; int lastPct = -1; bool lastCharging;

        public void Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                DateTime limit = DateTime.Now.AddDays(-7);
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    var p = line.Split(';'); if (p.Length < 2) continue;
                    DateTime t; int v;
                    if (DateTime.TryParse(p[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out t) && int.TryParse(p[1], out v) && t > limit)
                        Points.Add(new HistPoint(t, v, p.Length > 2 && p[2] == "1"));
                }
                var sb = new StringBuilder();
                foreach (var h in Points) sb.Append(Line(h));
                File.WriteAllText(FilePath, sb.ToString());
            }
            catch { }
        }

        static string Line(HistPoint h)
        {
            return h.Time.ToString("s", CultureInfo.InvariantCulture) + ";" + h.Pct + ";" + (h.Charging ? "1" : "0") + "\r\n";
        }

        public void Add(int pct, bool charging)
        {
            var now = DateTime.Now;
            if (pct == lastPct && charging == lastCharging && (now - lastSaved).TotalMinutes < 10) return;
            lastPct = pct; lastCharging = charging; lastSaved = now;
            var h = new HistPoint(now, pct, charging);
            Points.Add(h);
            try { File.AppendAllText(FilePath, Line(h)); } catch { }
        }

        // Estimativa a partir do trecho contínuo mais recente no mesmo estado (carregando ou descarregando)
        public string Estimate(int pct, bool charging, out bool ready)
        {
            ready = false;
            if (charging && pct >= 100) { ready = true; return "Carga completa"; }
            int i = Points.Count - 1;
            if (i < 0) return "Calculando...";
            int start = -1;
            for (int k = i; k >= 0; k--)
            {
                var p = Points[k];
                if (p.Charging != charging) break;
                if (k < i)
                {
                    var next = Points[k + 1];
                    if ((next.Time - p.Time).TotalHours > 6) break;
                    if (!charging && p.Pct < next.Pct - 1) break;
                    if (charging && p.Pct > next.Pct + 1) break;
                }
                start = k;
            }
            if (start < 0) return "Calculando...";
            var s = Points[start];
            int dp = Math.Abs(pct - s.Pct);
            double hours = (DateTime.Now - s.Time).TotalHours;
            if (dp >= 2 && hours >= 0.15)
            {
                double rate = dp / hours;
                double remain = charging ? (100 - pct) / rate : pct / rate;
                ready = true;
                return State.FormatDuration(remain) + (charging ? " até 100%" : " restantes");
            }
            return charging ? "Calculando (aguardando +2%)" : "Calculando (aguardando −2%)";
        }
    }
}
