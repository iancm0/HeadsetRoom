// driver-a50gen4.cs
// "Dono unico" do fone Astro A50 Gen 4 (base 9886:002C) no Windows.
// Protocolo baseado no A50 Control (github.com/demoriaan/astro-a50-control, MIT, (c) 2026 demoriaan).
//
// Abre a base UMA vez (HID vendor page 0xFF32, report ID 2) e fala com ela um pedido por vez.
// Sem dependencias externas (estilo C# 5, herdado do projeto original).
//
// Pedido  (63 bytes + report ID 2 no byte 0): [cmd][seq<<6 | len][payload...][0...]
// Resposta (idem):                            [status][seq<<6 | len][dados...]
//   status 2 = ok, 0 = ok sem dados (brilho), 1 = erro (u32 codigo + texto ASCII com NUL).
// Comandos com bit 7 (so 0xD6 e 0xDA aqui) levam 0x0A na frente do payload.
//
// REGRAS DE SEGURANCA (de proposito):
//  - So existem os comandos do A50 Control. NAO ha 0x83, 0x6B, varredura de comandos, firmware, DFU ou reset.
//  - SalvarNaBase (0x61) so roda quando chamado explicitamente; nunca sozinho, nunca em loop.
//    No maximo uma nova tentativa quando a base responde "ocupado" (codigo 2), como no A50 Control.
//
// Convencao de falha em LerTudo: campo numerico = -1, texto/vetor = null. Um preset de EQ inteiro
// fica null se o ganho das bandas nao puder ser lido; se so uma banda falhar, FreqHz/Largura = -1.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace HeadsetRoom.Modelos.A50Gen4
{
    public sealed class EqBanda
    {
        public int GanhoDb;      // -12..12
        public int FreqHz;       // 80..15000
        public double Largura;   // so bandas 2..4 (indices 1..3); 0 nas pontas (shelf)
    }

    public sealed class EqPreset
    {
        public int Slot;         // 1..3
        public string Nome;
        public EqBanda[] Bandas; // 5
    }

    public sealed class EstadoA50
    {
        public bool NaBase, FoneLigado, Carregando;
        public int Bateria;          // 0..100, -1 desconhecido
        public int Mix;              // 0 (voz) .. 255 (jogo), -1 desconhecido
        public int PresetAtivo;      // 1..3
        public EqPreset[] Presets;   // 3
        public int MicVolume, Sidetone;      // 0..100
        public int[] StreamVolumes;          // 4: [0]=Game [1]=Chat [2]=Mic [3]=AUX, 0..100
        public int FiltroRuido;      // 0 Streaming, 1 Night, 2 Home, 3 Tournament
        public int EqMic;            // 0 Bright, 1 Airy, 2 Warm
        public int BalancePadrao;    // 0..255
        public int VolumeAlertas;    // 0..100
        public int Brilho;           // 20..70
        public int AutoOffMin;       // 10,15,20,25,30
        public string FirmwareBase, FirmwareFone, InfoBase;

        public EstadoA50()
        {
            Bateria = -1; Mix = -1; PresetAtivo = -1;
            MicVolume = -1; Sidetone = -1;
            FiltroRuido = -1; EqMic = -1; BalancePadrao = -1; VolumeAlertas = -1; Brilho = -1; AutoOffMin = -1;
            Presets = new EqPreset[3];
            StreamVolumes = new int[] { -1, -1, -1, -1 };
        }
    }

    // ------------------------------------------------------------------------------------------
    // Codificacao dos pacotes (publica para poder ser testada sem hardware)
    // ------------------------------------------------------------------------------------------
    public static class ProtocoloA50
    {
        public const int VendorId = 0x9886;
        public const int ProductId = 0x002C;
        public const int UsagePage = 0xFF32;
        public const byte ReportId = 0x02;
        public const int TamDados = 63;       // sem o report ID
        public const int MaxPayload = 61;
        public const byte PrefixoRemoto = 0x0A;

        // Igual ao encodeRequest do protocol.js: devolve 63 bytes (sem o report ID).
        public static byte[] CodificarPedido(byte cmd, byte[] payload, int seq)
        {
            int n = (payload == null) ? 0 : payload.Length;
            bool remoto = (cmd & 0x80) != 0;
            int total = n + (remoto ? 1 : 0);
            if (total > MaxPayload) throw new ArgumentException("payload grande demais");
            byte[] o = new byte[TamDados];
            o[0] = cmd;
            o[1] = (byte)(((seq & 3) << 6) | total);
            int p = 2;
            if (remoto) { o[p] = PrefixoRemoto; p++; }
            if (n > 0) Buffer.BlockCopy(payload, 0, o, p, n);
            return o;
        }

        public static string Hex(byte[] b, int comecoReportId)
        {
            StringBuilder sb = new StringBuilder();
            if (comecoReportId >= 0) sb.Append(comecoReportId.ToString("x2"));
            for (int i = 0; i < b.Length; i++)
            {
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(b[i].ToString("x2"));
            }
            return sb.ToString();
        }
    }

    // ------------------------------------------------------------------------------------------
    // Win32
    // ------------------------------------------------------------------------------------------
    internal static class Nativo
    {
        public const uint GENERIC_READ = 0x80000000;
        public const uint GENERIC_WRITE = 0x40000000;
        public const uint FILE_SHARE_READ = 1;
        public const uint FILE_SHARE_WRITE = 2;
        public const uint OPEN_EXISTING = 3;
        public const uint FILE_FLAG_OVERLAPPED = 0x40000000;
        public const uint DIGCF_PRESENT = 2;
        public const uint DIGCF_DEVICEINTERFACE = 0x10;
        public const int ERROR_IO_PENDING = 997;
        public const int ERROR_OPERATION_ABORTED = 995;
        public const uint WAIT_OBJECT_0 = 0;
        public const uint WAIT_TIMEOUT = 258;
        public const int HIDP_STATUS_SUCCESS = 0x110000;

        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDD_ATTRIBUTES
        {
            public int Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDP_CAPS
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct OVERLAPPED
        {
            public IntPtr Internal;
            public IntPtr InternalHigh;
            public uint Offset;
            public uint OffsetHigh;
            public IntPtr hEvent;
        }

        [DllImport("hid.dll")]
        public static extern void HidD_GetHidGuid(out Guid guid);
        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_GetAttributes(SafeFileHandle h, ref HIDD_ATTRIBUTES a);
        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr data);
        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")]
        public static extern int HidP_GetCaps(IntPtr preparsed, out HIDP_CAPS caps);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr enumerator, IntPtr hwnd, uint flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr devInfo, ref Guid g, uint index, ref SP_DEVICE_INTERFACE_DATA data);
        [DllImport("setupapi.dll", EntryPoint = "SetupDiGetDeviceInterfaceDetailW", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, uint size, out uint required, IntPtr devInfo);
        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ReadFile(SafeFileHandle h, IntPtr buf, uint n, IntPtr read, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool WriteFile(SafeFileHandle h, IntPtr buf, uint n, IntPtr written, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetOverlappedResult(SafeFileHandle h, IntPtr overlapped, out uint n, bool wait);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CancelIoEx(SafeFileHandle h, IntPtr overlapped);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateEvent(IntPtr attrs, bool manual, bool initial, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ResetEvent(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr h);
    }

    // ------------------------------------------------------------------------------------------
    // Simulador (porte do demo-base.js)
    // ------------------------------------------------------------------------------------------
    internal sealed class ErroBaseSimulada : Exception
    {
        public int Codigo;
        public ErroBaseSimulada(int codigo, string msg) : base(msg) { Codigo = codigo; }
    }

    internal sealed class ConfigSimulada
    {
        public int[][] Ganhos = new int[4][];        // [slot][banda] em dB
        public int[][] Largura = new int[4][];       // [slot][banda] cru (Q12)
        public int[][] Freq = new int[4][];          // [slot][banda] Hz
        public string[] Nomes = new string[4];
        public int[] Sliders = new int[6];
        public int FiltroRuido, EqMic, Balance, Alerta, Brilho, AutoOff;

        public ConfigSimulada Clonar()
        {
            ConfigSimulada c = new ConfigSimulada();
            for (int i = 0; i < 4; i++)
            {
                c.Ganhos[i] = (int[])Ganhos[i].Clone();
                c.Largura[i] = (int[])Largura[i].Clone();
                c.Freq[i] = (int[])Freq[i].Clone();
                c.Nomes[i] = Nomes[i];
            }
            c.Sliders = (int[])Sliders.Clone();
            c.FiltroRuido = FiltroRuido; c.EqMic = EqMic; c.Balance = Balance;
            c.Alerta = Alerta; c.Brilho = Brilho; c.AutoOff = AutoOff;
            return c;
        }
    }

    internal sealed class BaseSimulada
    {
        public ConfigSimulada Vivo = new ConfigSimulada();
        public ConfigSimulada Gravado;
        public int Ativo = 3;

        public BaseSimulada()
        {
            int[][] g = new int[][] {
                null,
                new int[] { 6, -5, 0, 7, 7 },
                new int[] { -5, 7, -5, 6, 1 },
                new int[] { -5, -5, -2, 7, 7 } };
            int[] bw = new int[] { 0, 8192, 8192, 8192, 0 };
            int[] fr = new int[] { 90, 406, 783, 4001, 7001 };
            string[] nomes = new string[] { null, "ASTRO+", "PRO", "STUDIO+" };
            Vivo.Ganhos[0] = new int[5]; Vivo.Largura[0] = new int[5]; Vivo.Freq[0] = new int[5];
            for (int s = 1; s <= 3; s++)
            {
                Vivo.Ganhos[s] = (int[])g[s].Clone();
                Vivo.Largura[s] = (int[])bw.Clone();
                Vivo.Freq[s] = (int[])fr.Clone();
                Vivo.Nomes[s] = nomes[s];
            }
            Vivo.Sliders = new int[] { 100, 81, 65, 0, 99, 0 };
            Vivo.FiltroRuido = 1; Vivo.EqMic = 2; Vivo.Balance = 159; Vivo.Alerta = 100; Vivo.Brilho = 70; Vivo.AutoOff = 15;
            Gravado = Vivo.Clonar();
        }

        private static byte[] U16(int v) { return new byte[] { (byte)(v & 0xff), (byte)((v >> 8) & 0xff) }; }
        private static byte[] Juntar(params byte[][] partes)
        {
            int n = 0;
            for (int i = 0; i < partes.Length; i++) n += partes[i].Length;
            byte[] o = new byte[n];
            int p = 0;
            for (int i = 0; i < partes.Length; i++) { Buffer.BlockCopy(partes[i], 0, o, p, partes[i].Length); p += partes[i].Length; }
            return o;
        }
        private static byte[] B(params int[] v)
        {
            byte[] o = new byte[v.Length];
            for (int i = 0; i < v.Length; i++) o[i] = (byte)v[i];
            return o;
        }
        private static int P(byte[] pl, int i) { return (pl != null && i < pl.Length) ? pl[i] : 0; }

        public byte[] Tratar(byte cmd, byte[] pl)
        {
            ConfigSimulada lv = Vivo;
            ConfigSimulada pick = (P(pl, 0) == 1) ? Gravado : Vivo;
            int t = Environment.TickCount;
            int slot = P(pl, 0);
            switch (cmd)
            {
                case 0x03:
                    {
                        byte[] info = new byte[38];
                        Buffer.BlockCopy(U16(0x9886), 0, info, 4, 2);
                        Buffer.BlockCopy(U16(0x2c), 0, info, 6, 2);
                        Buffer.BlockCopy(U16(2022), 0, info, 8, 2);
                        info[10] = 4; info[11] = 20; info[12] = 9; info[13] = 4; info[14] = 39;
                        int v = 40372;
                        info[0x15] = (byte)(v & 0xff); info[0x16] = (byte)((v >> 8) & 0xff);
                        info[0x17] = (byte)((v >> 16) & 0xff); info[0x18] = (byte)((v >> 24) & 0xff);
                        return info;
                    }
                case 0x55: case 0xd6: return B(0x2b);
                case 0xda: return B(0x1c, 0x9c, 0x00, 0x00); // 39964
                case 0x54: return B(0x02);
                case 0x7c:
                    {
                        int bat = 78 + (int)Math.Round(4.0 * Math.Sin(t / 45000.0));
                        return B(bat);
                    }
                case 0x72:
                    {
                        int mix = 190 + (int)Math.Round(60.0 * Math.Sin(t / 4000.0));
                        if (mix < 0) mix = 0; if (mix > 255) mix = 255;
                        return B(mix);
                    }
                case 0x6c: return B(Ativo);
                case 0x67: Ativo = slot; return B(cmd, slot);
                case 0x69:
                    {
                        byte[] o = new byte[12];
                        o[0] = cmd; o[1] = (byte)slot;
                        for (int i = 0; i < 5; i++) { o[2 + i] = (byte)(lv.Ganhos[slot][i] + 12); o[7 + i] = (byte)(Gravado.Ganhos[slot][i] + 12); }
                        return o;
                    }
                case 0x63:
                    for (int i = 0; i < 5; i++) lv.Ganhos[slot][i] = P(pl, 1 + i) - 12;
                    return B(cmd, slot);
                case 0x70:
                    {
                        int b = P(pl, 1) - 1;
                        return Juntar(B(cmd, slot, b + 1), U16(lv.Largura[slot][b]), U16(Gravado.Largura[slot][b]),
                                      U16(lv.Freq[slot][b]), U16(Gravado.Freq[slot][b]));
                    }
                case 0x6f:
                    {
                        int b = P(pl, 1) - 1;
                        lv.Largura[slot][b] = P(pl, 2) | (P(pl, 3) << 8);
                        lv.Freq[slot][b] = P(pl, 4) | (P(pl, 5) << 8);
                        return B(cmd, slot, b + 1);
                    }
                case 0x6e:
                    {
                        string nome = (P(pl, 1) == 1) ? Gravado.Nomes[slot] : lv.Nomes[slot];
                        byte[] nb = Encoding.UTF8.GetBytes(nome);
                        byte[] o = new byte[2 + 50];
                        o[0] = cmd; o[1] = (byte)slot;
                        Buffer.BlockCopy(nb, 0, o, 2, Math.Min(nb.Length, 49));
                        return o;
                    }
                case 0x6d:
                    {
                        int n = P(pl, 1) - 1;
                        byte[] nb = new byte[Math.Max(0, n)];
                        if (n > 0) Buffer.BlockCopy(pl, 2, nb, 0, n);
                        lv.Nomes[slot] = Encoding.UTF8.GetString(nb);
                        return B(cmd, slot);
                    }
                case 0x68: return B(cmd, slot, lv.Sliders[slot], Gravado.Sliders[slot]);
                case 0x62: lv.Sliders[slot] = P(pl, 1); return B(cmd, slot);
                case 0x6a: return B(cmd, lv.FiltroRuido, Gravado.FiltroRuido);
                case 0x64: lv.FiltroRuido = slot; return B(slot);
                case 0x7b: return B(pick.EqMic);
                case 0x77: return B(pick.Balance);
                case 0x7a: return B(pick.Alerta);
                case 0x78: return B(pick.AutoOff);
                case 0x79: return B(pick.Brilho, pick.Brilho, pick.Brilho, pick.Brilho, pick.Brilho, pick.Brilho, pick.Brilho, pick.Brilho, pick.Brilho);
                case 0x71: lv.EqMic = slot; return B(cmd);
                case 0x73: lv.Balance = slot; return B(cmd);
                case 0x76: lv.Alerta = slot; return B(cmd);
                case 0x74: lv.AutoOff = slot; return B(cmd);
                case 0x75: lv.Brilho = slot; return new byte[0];
                case 0x61: Gravado = Vivo.Clonar(); return B(cmd, 0);
                default:
                    throw new ErroBaseSimulada(1, "HID_ERROR_UNHANDLED_PACKET");
            }
        }
    }

    // ------------------------------------------------------------------------------------------
    // O dono do fone
    // ------------------------------------------------------------------------------------------
    public sealed class DonoA50 : IDisposable
    {
        private sealed class Resposta
        {
            public bool Ok;
            public byte[] Dados;
            public string Erro;
            public bool Perdeu;     // base sumiu (desconectou)
            public int CodigoBase;  // se a base respondeu com status 1
        }

        private static readonly int[] MinutosAutoOff = new int[] { 10, 15, 20, 25, 30 };
        private static readonly int[] SliderDoCanal = new int[] { 2, 1, 0, 3 }; // Game, Chat, Mic, AUX
        private const int SliderMicUsb = 4;
        private const int SliderSidetone = 5;

        private readonly object fila = new object();
        private volatile bool conectado;
        private bool demo;
        private BaseSimulada simulada;

        // hardware
        private SafeFileHandle handle;
        private IntPtr evLeitura = IntPtr.Zero, evEscrita = IntPtr.Zero;
        private IntPtr bufLeitura = IntPtr.Zero, bufEscrita = IntPtr.Zero;
        private IntPtr ovLeitura = IntPtr.Zero, ovEscrita = IntPtr.Zero;
        private int tamEntrada, tamSaida;
        private int proxSeq;
        private int timeoutsSeguidos;
        private readonly List<int[]> expirados = new List<int[]>(); // {seq, tick}
        private int ultimoLogEstranha;

        public event Action<string> Log;
        public event EventHandler ConexaoMudou;

        private static readonly DonoA50 instancia = new DonoA50();
        private DonoA50() { }
        public static DonoA50 Instancia { get { return instancia; } }

        public bool ModoDemo
        {
            get { return demo; }
            set
            {
                lock (fila)
                {
                    if (demo == value) return;
                    if (conectado) Desconectar();
                    demo = value;
                }
            }
        }

        public bool Conectado { get { return conectado; } }

        // ---------------------------------------------------------------- utilidades
        private void Registrar(string s)
        {
            Action<string> h = Log;
            if (h == null) return;
            try { h(s); } catch (Exception) { }
        }

        private void AvisarMudou()
        {
            EventHandler h = ConexaoMudou;
            if (h == null) return;
            ThreadPool.QueueUserWorkItem(delegate(object o)
            {
                try { h(this, EventArgs.Empty); } catch (Exception) { }
            });
        }

        private static int Agora() { return Environment.TickCount; }
        private static int Decorrido(int desde) { return unchecked(Environment.TickCount - desde); }
        private static string Hx(int b) { return (b & 0xff).ToString("x2"); }

        // ---------------------------------------------------------------- abrir / fechar
        public bool Conectar()
        {
            lock (fila)
            {
                if (conectado) return true;
                if (demo)
                {
                    simulada = new BaseSimulada();
                    conectado = true;
                    Registrar("driver: modo demonstracao ligado (sem hardware)");
                    AvisarMudou();
                    return true;
                }
                try
                {
                    if (!AbrirHardware()) return false;
                }
                catch (Exception ex)
                {
                    Registrar("driver: erro ao abrir a base: " + ex.Message);
                    LiberarHardware();
                    return false;
                }
                proxSeq = 0;
                timeoutsSeguidos = 0;
                expirados.Clear();
                conectado = true;
                Esvaziar();
                AvisarMudou();
                return true;
            }
        }

        private bool AbrirHardware()
        {
            Guid guid;
            Nativo.HidD_GetHidGuid(out guid);
            IntPtr set = Nativo.SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, Nativo.DIGCF_PRESENT | Nativo.DIGCF_DEVICEINTERFACE);
            if (set == IntPtr.Zero || set == new IntPtr(-1))
            {
                Registrar("driver: SetupDiGetClassDevs falhou (erro " + Marshal.GetLastWin32Error() + ")");
                return false;
            }
            SafeFileHandle melhor = null;
            string melhorCaminho = null;
            int melhorEnt = 0, melhorSai = 0, melhorUsage = 0;
            bool achouAlgum = false;
            try
            {
                for (uint i = 0; ; i++)
                {
                    Nativo.SP_DEVICE_INTERFACE_DATA did = new Nativo.SP_DEVICE_INTERFACE_DATA();
                    did.cbSize = Marshal.SizeOf(typeof(Nativo.SP_DEVICE_INTERFACE_DATA));
                    if (!Nativo.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref did)) break;

                    string caminho = CaminhoDaInterface(set, ref did);
                    if (caminho == null) continue;
                    string baixo = caminho.ToLowerInvariant();
                    if (baixo.IndexOf("vid_9886") < 0 || baixo.IndexOf("pid_002c") < 0) continue;
                    achouAlgum = true;

                    SafeFileHandle h = Nativo.CreateFile(caminho, Nativo.GENERIC_READ | Nativo.GENERIC_WRITE,
                        Nativo.FILE_SHARE_READ | Nativo.FILE_SHARE_WRITE, IntPtr.Zero, Nativo.OPEN_EXISTING,
                        Nativo.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
                    if (h == null || h.IsInvalid)
                    {
                        Registrar("driver: nao consegui abrir " + caminho + " (erro " + Marshal.GetLastWin32Error() + ")");
                        continue;
                    }

                    bool fica = false;
                    try
                    {
                        Nativo.HIDD_ATTRIBUTES at = new Nativo.HIDD_ATTRIBUTES();
                        at.Size = Marshal.SizeOf(typeof(Nativo.HIDD_ATTRIBUTES));
                        if (!Nativo.HidD_GetAttributes(h, ref at)) continue;
                        if (at.VendorID != ProtocoloA50.VendorId || at.ProductID != ProtocoloA50.ProductId) continue;

                        IntPtr prep;
                        if (!Nativo.HidD_GetPreparsedData(h, out prep)) continue;
                        Nativo.HIDP_CAPS caps;
                        int st;
                        try { st = Nativo.HidP_GetCaps(prep, out caps); }
                        finally { Nativo.HidD_FreePreparsedData(prep); }
                        if (st != Nativo.HIDP_STATUS_SUCCESS) continue;
                        if (caps.UsagePage != ProtocoloA50.UsagePage) continue;
                        if (caps.InputReportByteLength < 3 || caps.OutputReportByteLength < 3) continue;

                        if (caps.Usage == 0x74)
                        {
                            if (melhor != null) melhor.Dispose();
                            melhor = h; fica = true;
                            melhorCaminho = caminho; melhorEnt = caps.InputReportByteLength; melhorSai = caps.OutputReportByteLength; melhorUsage = caps.Usage;
                            break;
                        }
                        if (melhor == null)
                        {
                            melhor = h; fica = true;
                            melhorCaminho = caminho; melhorEnt = caps.InputReportByteLength; melhorSai = caps.OutputReportByteLength; melhorUsage = caps.Usage;
                        }
                    }
                    finally
                    {
                        if (!fica) h.Dispose();
                    }
                }
            }
            finally
            {
                Nativo.SetupDiDestroyDeviceInfoList(set);
            }

            if (melhor == null)
            {
                Registrar(achouAlgum ? "driver: base encontrada mas nenhuma colecao 0xFF32 utilizavel" : "driver: base A50 Gen 4 nao encontrada");
                return false;
            }

            handle = melhor;
            tamEntrada = melhorEnt;
            tamSaida = melhorSai;
            bufLeitura = Marshal.AllocHGlobal(tamEntrada);
            bufEscrita = Marshal.AllocHGlobal(tamSaida);
            int tov = Marshal.SizeOf(typeof(Nativo.OVERLAPPED));
            ovLeitura = Marshal.AllocHGlobal(tov);
            ovEscrita = Marshal.AllocHGlobal(tov);
            evLeitura = Nativo.CreateEvent(IntPtr.Zero, true, false, null);
            evEscrita = Nativo.CreateEvent(IntPtr.Zero, true, false, null);
            if (evLeitura == IntPtr.Zero || evEscrita == IntPtr.Zero)
            {
                Registrar("driver: CreateEvent falhou");
                LiberarHardware();
                return false;
            }
            Registrar("driver: base aberta (usage 0x" + melhorUsage.ToString("x2") + ", entrada " + tamEntrada + ", saida " + tamSaida + ") " + melhorCaminho);
            return true;
        }

        private static string CaminhoDaInterface(IntPtr set, ref Nativo.SP_DEVICE_INTERFACE_DATA did)
        {
            uint necessario;
            Nativo.SetupDiGetDeviceInterfaceDetail(set, ref did, IntPtr.Zero, 0, out necessario, IntPtr.Zero);
            if (necessario < 8) return null;
            IntPtr det = Marshal.AllocHGlobal((int)necessario);
            try
            {
                // cbSize: 8 em 64 bits, 6 em 32 bits (4 do cbSize + 2 de um WCHAR)
                Marshal.WriteInt32(det, IntPtr.Size == 8 ? 8 : 6);
                uint req2;
                if (!Nativo.SetupDiGetDeviceInterfaceDetail(set, ref did, det, necessario, out req2, IntPtr.Zero)) return null;
                return Marshal.PtrToStringUni(new IntPtr(det.ToInt64() + 4));
            }
            finally { Marshal.FreeHGlobal(det); }
        }

        private void LiberarHardware()
        {
            if (handle != null) { try { handle.Dispose(); } catch (Exception) { } handle = null; }
            if (evLeitura != IntPtr.Zero) { Nativo.CloseHandle(evLeitura); evLeitura = IntPtr.Zero; }
            if (evEscrita != IntPtr.Zero) { Nativo.CloseHandle(evEscrita); evEscrita = IntPtr.Zero; }
            if (bufLeitura != IntPtr.Zero) { Marshal.FreeHGlobal(bufLeitura); bufLeitura = IntPtr.Zero; }
            if (bufEscrita != IntPtr.Zero) { Marshal.FreeHGlobal(bufEscrita); bufEscrita = IntPtr.Zero; }
            if (ovLeitura != IntPtr.Zero) { Marshal.FreeHGlobal(ovLeitura); ovLeitura = IntPtr.Zero; }
            if (ovEscrita != IntPtr.Zero) { Marshal.FreeHGlobal(ovEscrita); ovEscrita = IntPtr.Zero; }
        }

        public void Desconectar()
        {
            lock (fila)
            {
                bool estava = conectado;
                conectado = false;
                LiberarHardware();
                simulada = null;
                if (estava)
                {
                    Registrar("driver: base fechada");
                    AvisarMudou();
                }
            }
        }

        public void Dispose() { Desconectar(); }

        private void BaseSumiu(string motivo)
        {
            // chamado dentro do lock
            bool estava = conectado;
            conectado = false;
            LiberarHardware();
            if (estava)
            {
                Registrar("driver: base desconectada (" + motivo + ")");
                AvisarMudou();
            }
        }

        // ---------------------------------------------------------------- E/S bruta (dentro do lock)
        private void PrepararOverlapped(IntPtr ov, IntPtr ev)
        {
            Nativo.OVERLAPPED o = new Nativo.OVERLAPPED();
            o.hEvent = ev;
            Marshal.StructureToPtr(o, ov, false);
            Nativo.ResetEvent(ev);
        }

        private bool Escrever(byte[] dados63)
        {
            for (int i = 0; i < tamSaida; i++) Marshal.WriteByte(bufEscrita, i, 0);
            Marshal.WriteByte(bufEscrita, 0, ProtocoloA50.ReportId);
            int n = Math.Min(dados63.Length, tamSaida - 1);
            for (int i = 0; i < n; i++) Marshal.WriteByte(bufEscrita, 1 + i, dados63[i]);

            PrepararOverlapped(ovEscrita, evEscrita);
            bool ok = Nativo.WriteFile(handle, bufEscrita, (uint)tamSaida, IntPtr.Zero, ovEscrita);
            int err = Marshal.GetLastWin32Error();
            if (!ok && err != Nativo.ERROR_IO_PENDING)
            {
                Registrar("driver: WriteFile falhou (erro " + err + ")");
                return false;
            }
            uint w = Nativo.WaitForSingleObject(evEscrita, 1000);
            if (w != Nativo.WAIT_OBJECT_0)
            {
                Nativo.CancelIoEx(handle, ovEscrita);
                uint x;
                Nativo.GetOverlappedResult(handle, ovEscrita, out x, true);
                Registrar("driver: escrita travou (timeout)");
                return false;
            }
            uint escritos;
            if (!Nativo.GetOverlappedResult(handle, ovEscrita, out escritos, false))
            {
                Registrar("driver: escrita falhou (erro " + Marshal.GetLastWin32Error() + ")");
                return false;
            }
            return true;
        }

        // 0 = leu um relatorio, 1 = tempo esgotado, 2 = erro de E/S (base sumiu)
        private int LerUma(int timeoutMs, out byte[] rep)
        {
            rep = null;
            PrepararOverlapped(ovLeitura, evLeitura);
            bool ok = Nativo.ReadFile(handle, bufLeitura, (uint)tamEntrada, IntPtr.Zero, ovLeitura);
            int err = Marshal.GetLastWin32Error();
            uint n = 0;
            if (!ok && err != Nativo.ERROR_IO_PENDING)
            {
                Registrar("driver: ReadFile falhou (erro " + err + ")");
                return 2;
            }
            if (ok)
            {
                if (!Nativo.GetOverlappedResult(handle, ovLeitura, out n, false)) return 2;
            }
            else
            {
                uint w = Nativo.WaitForSingleObject(evLeitura, (uint)Math.Max(0, timeoutMs));
                if (w == Nativo.WAIT_OBJECT_0)
                {
                    if (!Nativo.GetOverlappedResult(handle, ovLeitura, out n, false))
                    {
                        Registrar("driver: leitura falhou (erro " + Marshal.GetLastWin32Error() + ")");
                        return 2;
                    }
                }
                else
                {
                    Nativo.CancelIoEx(handle, ovLeitura);
                    if (!Nativo.GetOverlappedResult(handle, ovLeitura, out n, true))
                    {
                        int e2 = Marshal.GetLastWin32Error();
                        if (e2 == Nativo.ERROR_OPERATION_ABORTED) return 1;
                        Registrar("driver: leitura cancelada com erro " + e2);
                        return 2;
                    }
                    // terminou junto com o cancelamento: aproveita os dados
                }
            }
            if (n == 0) return 1;
            rep = new byte[n];
            Marshal.Copy(bufLeitura, rep, 0, (int)n);
            return 0;
        }

        // Joga fora o que estiver pendente (sem bloquear).
        private void Esvaziar()
        {
            int descartados = 0, estranhos = 0;
            for (int k = 0; k < 16; k++)
            {
                byte[] rep;
                int r = LerUma(1, out rep);
                if (r != 0) break;
                descartados++;
                if (rep.Length >= 3 && rep[0] == ProtocoloA50.ReportId && FoiExpirado(rep[2] >> 6)) continue;
                estranhos++;
            }
            if (estranhos > 0) LogEstranha("relatorios pendentes descartados antes do pedido: " + estranhos);
        }

        private bool FoiExpirado(int seq)
        {
            for (int i = expirados.Count - 1; i >= 0; i--)
            {
                if (Decorrido(expirados[i][1]) > 5000) { expirados.RemoveAt(i); continue; }
                if (expirados[i][0] == seq) { expirados.RemoveAt(i); return true; }
            }
            return false;
        }

        private void LogEstranha(string s)
        {
            int agora = Agora();
            if (ultimoLogEstranha != 0 && Decorrido(ultimoLogEstranha) < 2000) return;
            ultimoLogEstranha = agora;
            Registrar("driver: resposta estranha: " + s);
        }

        private static bool EcoOk(byte[] dados, byte[] eco)
        {
            if (eco == null) return true;
            if (dados.Length < eco.Length) return false;
            for (int i = 0; i < eco.Length; i++) if (dados[i] != eco[i]) return false;
            return true;
        }

        // ---------------------------------------------------------------- um pedido por vez
        private Resposta Trocar(byte cmd, byte[] payload, int timeoutMs, int retries, byte[] eco)
        {
            lock (fila)
            {
                Resposta res = new Resposta();
                if (!conectado) { res.Erro = "desconectado"; return res; }

                if (demo)
                {
                    try
                    {
                        byte[] d = simulada.Tratar(cmd, payload);
                        res.Ok = true; res.Dados = d;
                    }
                    catch (ErroBaseSimulada es) { res.Erro = es.Message; res.CodigoBase = es.Codigo; }
                    return res;
                }

                for (int tentativa = 0; tentativa <= retries; tentativa++)
                {
                    int seq = proxSeq;
                    proxSeq = (proxSeq + 1) & 3;
                    Esvaziar();
                    if (!conectado) { res.Erro = "desconectado"; return res; }

                    byte[] pedido = ProtocoloA50.CodificarPedido(cmd, payload, seq);
                    if (!Escrever(pedido))
                    {
                        res.Erro = "falha ao enviar"; res.Perdeu = true;
                        BaseSumiu("erro de escrita no comando 0x" + Hx(cmd));
                        return res;
                    }

                    int inicio = Agora();
                    bool expirou = false;
                    while (true)
                    {
                        int restante = timeoutMs - Decorrido(inicio);
                        if (restante <= 0) { expirou = true; break; }
                        byte[] rep;
                        int r = LerUma(restante, out rep);
                        if (r == 1) { expirou = true; break; }
                        if (r == 2)
                        {
                            res.Erro = "falha ao ler"; res.Perdeu = true;
                            BaseSumiu("erro de leitura no comando 0x" + Hx(cmd));
                            return res;
                        }
                        if (rep.Length < 3 || rep[0] != ProtocoloA50.ReportId)
                        {
                            LogEstranha("relatorio sem report ID 2 (cmd 0x" + Hx(cmd) + ")");
                            continue;
                        }
                        int status = rep[1];
                        int seqResp = rep[2] >> 6;
                        int len = rep[2] & 0x3f;
                        if (seqResp != seq)
                        {
                            if (!FoiExpirado(seqResp)) LogEstranha("seq " + seqResp + " esperada " + seq + " (cmd 0x" + Hx(cmd) + ")");
                            continue;
                        }
                        int disp = rep.Length - 3;
                        if (len > disp) len = disp;
                        byte[] dados = new byte[len];
                        Buffer.BlockCopy(rep, 3, dados, 0, len);

                        if (status == 0x02 || status == 0x00)
                        {
                            if (!EcoOk(dados, eco))
                            {
                                LogEstranha("eco nao confere no cmd 0x" + Hx(cmd));
                                continue;
                            }
                            timeoutsSeguidos = 0;
                            res.Ok = true; res.Dados = dados;
                            return res;
                        }
                        // status de erro da base (sem nova tentativa, como no A50 Control)
                        int codigo = -1;
                        if (dados.Length >= 4) codigo = dados[0] | (dados[1] << 8) | (dados[2] << 16) | (dados[3] << 24);
                        int fim = 4;
                        while (fim < dados.Length && dados[fim] != 0) fim++;
                        string msg = dados.Length > 4 ? Encoding.ASCII.GetString(dados, 4, fim - 4) : ("status 0x" + Hx(status));
                        res.Erro = msg; res.CodigoBase = codigo;
                        Registrar("driver: a base recusou o comando 0x" + Hx(cmd) + ": " + msg);
                        timeoutsSeguidos = 0;
                        return res;
                    }

                    if (expirou)
                    {
                        expirados.Add(new int[] { seq, Agora() });
                        timeoutsSeguidos++;
                        Registrar("driver: timeout no comando 0x" + Hx(cmd) + " (tentativa " + (tentativa + 1) + " de " + (retries + 1) + ")");
                        if (timeoutsSeguidos == 3) Registrar("driver: a base nao esta respondendo (3 timeouts seguidos)");
                    }
                }
                res.Erro = "sem resposta ao comando 0x" + Hx(cmd);
                return res;
            }
        }

        private Resposta Ler(byte cmd, byte[] payload, byte[] eco)
        {
            return Trocar(cmd, payload, 1000, 1, eco);
        }

        private bool Escrita(byte cmd, byte[] payload, byte[] eco)
        {
            return Trocar(cmd, payload, 1000, 2, eco).Ok;
        }

        private static int Clamp(int v, int lo, int hi) { return v < lo ? lo : (v > hi ? hi : v); }
        private static byte[] A(params int[] v)
        {
            byte[] o = new byte[v.Length];
            for (int i = 0; i < v.Length; i++) o[i] = (byte)v[i];
            return o;
        }

        // ---------------------------------------------------------------- leituras rapidas
        public int LerBateria(out bool carregando)
        {
            carregando = false;
            Resposta r = Ler(0x7c, null, null);
            if (!r.Ok || r.Dados.Length < 1) return -1;
            carregando = (r.Dados[0] & 0x80) != 0;
            return Math.Min(r.Dados[0] & 0x7f, 100);
        }

        public int LerMix()
        {
            Resposta r = Ler(0x72, null, null);
            if (!r.Ok || r.Dados.Length < 1) return -1;
            return r.Dados[0];
        }

        public bool LerStatus(out bool naBase, out bool foneLigado)
        {
            naBase = false; foneLigado = false;
            Resposta r = Ler(0x54, null, null);
            if (!r.Ok) return false;
            int raw = r.Dados.Length > 0 ? r.Dados[0] : 0;
            naBase = (raw & 0x01) != 0;      // bit0 = no dock
            foneLigado = (raw & 0x02) != 0;  // bit1 = ligado
            return true;
        }

        // ---------------------------------------------------------------- leitura completa
        private static int U16(byte[] b, int o) { return b[o] | (b[o + 1] << 8); }
        private static uint U32(byte[] b, int o)
        {
            return (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24));
        }
        private static double BwDeRaw(int raw) { return Math.Floor((raw / 4096.0) * 10 + 0.5) / 10.0; }

        private int LerUmByte(byte cmd, byte[] payload, byte[] eco)
        {
            Resposta r = Ler(cmd, payload, eco);
            if (!r.Ok || r.Dados.Length < 1) return -1;
            return r.Dados[0];
        }

        public EstadoA50 LerTudo(bool gravado)
        {
            EstadoA50 s = new EstadoA50();
            try
            {
                if (!conectado) return s;
                int sel = gravado ? 1 : 0;

                // base: info e firmware
                int fwBase = -1;
                Resposta r = Ler(0x03, null, null);
                if (r.Ok && r.Dados.Length >= 0x19)
                {
                    byte[] d = r.Dados;
                    s.InfoBase = String.Format("{0:X4}:{1:X4} build {2:D4}-{3:D2}-{4:D2} {5:D2}:{6:D2}:{7:D2}",
                        U16(d, 4), U16(d, 6), U16(d, 8), d[10], d[11], d[12], d[13], d[14]);
                    fwBase = (int)U32(d, 0x15);
                }
                int minor = LerUmByte(0x55, null, null);
                if (fwBase >= 0) s.FirmwareBase = (minor >= 0) ? (fwBase + "." + minor) : fwBase.ToString();

                // status
                bool nb, fl;
                if (LerStatus(out nb, out fl)) { s.NaBase = nb; s.FoneLigado = fl; }
                bool car;
                s.Bateria = LerBateria(out car);
                s.Carregando = car;
                s.Mix = LerUmByte(0x72, null, null);
                int ativo = LerUmByte(0x6c, null, null);
                if (ativo >= 0) s.PresetAtivo = Clamp(ativo, 1, 3);

                // firmware do fone (so se estiver ligado; timeout longo e sem nova tentativa, como no A50 Control)
                if (s.FoneLigado && conectado)
                {
                    Resposta rm = Trocar(0xda, null, 2500, 0, null);
                    if (rm.Ok && rm.Dados.Length >= 4)
                    {
                        Resposta rn = Trocar(0xd6, null, 2500, 0, null);
                        if (rn.Ok && rn.Dados.Length >= 1) s.FirmwareFone = U32(rm.Dados, 0) + "." + rn.Dados[0];
                    }
                }

                // presets de EQ
                for (int i = 0; i < 3 && conectado; i++)
                {
                    int slot = i + 1;
                    Resposta rg = Ler(0x69, A(slot), A(0x69, slot));
                    if (!rg.Ok || rg.Dados.Length < 2 + 10) continue;
                    EqPreset p = new EqPreset();
                    p.Slot = slot;
                    p.Bandas = new EqBanda[5];
                    for (int b = 0; b < 5; b++)
                    {
                        EqBanda eb = new EqBanda();
                        eb.GanhoDb = rg.Dados[2 + (gravado ? 5 : 0) + b] - 12;
                        eb.FreqHz = -1; eb.Largura = -1;
                        p.Bandas[b] = eb;
                    }
                    Resposta rn = Ler(0x6e, A(slot, sel), A(0x6e, slot));
                    if (rn.Ok)
                    {
                        int fim = 2;
                        while (fim < rn.Dados.Length && rn.Dados[fim] != 0) fim++;
                        p.Nome = Encoding.UTF8.GetString(rn.Dados, 2, fim - 2);
                    }
                    for (int b = 0; b < 5 && conectado; b++)
                    {
                        Resposta rb = Ler(0x70, A(slot, b + 1), A(0x70, slot, b + 1));
                        if (!rb.Ok || rb.Dados.Length < 3 + 8) continue;
                        byte[] d = rb.Dados;
                        int bwLive = U16(d, 3), bwSaved = U16(d, 5), fLive = U16(d, 7), fSaved = U16(d, 9);
                        p.Bandas[b].Largura = BwDeRaw(gravado ? bwSaved : bwLive);
                        p.Bandas[b].FreqHz = gravado ? fSaved : fLive;
                    }
                    s.Presets[i] = p;
                }

                // sliders 0..5
                for (int sid = 0; sid <= 5 && conectado; sid++)
                {
                    Resposta rs = Ler(0x68, A(sid), A(0x68, sid));
                    if (!rs.Ok || rs.Dados.Length < 4) continue;
                    int v = rs.Dados[2 + sel];
                    if (sid == SliderMicUsb) s.MicVolume = v;
                    else if (sid == SliderSidetone) s.Sidetone = v;
                    else
                    {
                        for (int c = 0; c < 4; c++) if (SliderDoCanal[c] == sid) s.StreamVolumes[c] = v;
                    }
                }

                // filtro de ruido
                Resposta rf = Ler(0x6a, null, A(0x6a));
                if (rf.Ok && rf.Dados.Length >= 3) s.FiltroRuido = rf.Dados[1 + sel];

                if (conectado)
                {
                    int v;
                    v = LerUmByte(0x7b, A(sel), null); if (v >= 0) s.EqMic = Math.Min(v, 2);
                    v = LerUmByte(0x77, A(sel), null); s.BalancePadrao = v;
                    v = LerUmByte(0x7a, A(sel), null); if (v >= 0) s.VolumeAlertas = Math.Min(v, 100);
                    Resposta rbri = Ler(0x79, A(sel), null);
                    if (rbri.Ok)
                    {
                        int n = Math.Min(rbri.Dados.Length, 9);
                        if (n > 0)
                        {
                            int soma = 0;
                            for (int k = 0; k < n; k++) soma += rbri.Dados[k];
                            s.Brilho = (int)Math.Floor((double)soma / n + 0.5);
                        }
                    }
                    v = LerUmByte(0x78, A(sel), null);
                    if (v >= 0) s.AutoOffMin = MinutoMaisProximo(v);
                }
            }
            catch (Exception ex)
            {
                Registrar("driver: erro inesperado em LerTudo: " + ex.Message);
            }
            return s;
        }

        private static int MinutoMaisProximo(int m)
        {
            int melhor = 0;
            for (int i = 0; i < MinutosAutoOff.Length; i++)
                if (Math.Abs(MinutosAutoOff[i] - m) < Math.Abs(MinutosAutoOff[melhor] - m)) melhor = i;
            return MinutosAutoOff[melhor];
        }

        // ---------------------------------------------------------------- escritas
        private bool DefinirSlider(int slider, int v)
        {
            v = Clamp(v, 0, 100);
            return Escrita(0x62, A(slider, v), A(0x62, slider));
        }

        public bool DefinirMicVolume(int v) { return DefinirSlider(SliderMicUsb, v); }
        public bool DefinirSidetone(int v) { return DefinirSlider(SliderSidetone, v); }

        public bool DefinirStreamVolume(int canal, int v)
        {
            if (canal < 0 || canal > 3) return false;
            return DefinirSlider(SliderDoCanal[canal], v);
        }

        public bool DefinirFiltroRuido(int modo)
        {
            modo = Clamp(modo, 0, 3);
            // este comando ecoa o valor, nao o comando
            return Escrita(0x64, A(modo), A(modo));
        }

        public bool DefinirEqMic(int modo)
        {
            modo = Clamp(modo, 0, 2);
            return Escrita(0x71, A(modo), A(0x71));
        }

        public bool DefinirBalancePadrao(int v)
        {
            v = Clamp(v, 0, 255);
            return Escrita(0x73, A(v), A(0x73));
        }

        public bool DefinirVolumeAlertas(int v)
        {
            v = Clamp(v, 0, 100);
            return Escrita(0x76, A(v), A(0x76));
        }

        public bool DefinirBrilho(int v)
        {
            v = Clamp(v, 20, 70);
            // resposta de status 0 sem dados, sem eco
            return Escrita(0x75, A(v, v, v, v, v, v, v, v, v), null);
        }

        public bool DefinirAutoOff(int minutos)
        {
            int m = MinutoMaisProximo(minutos);
            return Escrita(0x74, A(m), A(0x74));
        }

        public bool DefinirPresetAtivo(int slot)
        {
            if (slot < 1 || slot > 3) return false;
            return Escrita(0x67, A(slot), A(0x67, slot));
        }

        public bool DefinirEqGanhos(int slot, int[] ganhosDb)
        {
            if (slot < 1 || slot > 3 || ganhosDb == null || ganhosDb.Length != 5) return false;
            byte[] p = new byte[6];
            p[0] = (byte)slot;
            for (int i = 0; i < 5; i++) p[1 + i] = (byte)(Clamp(ganhosDb[i], -12, 12) + 12);
            return Escrita(0x63, p, A(0x63, slot));
        }

        public bool DefinirEqBanda(int slot, int banda, int freqHz, double largura)
        {
            if (slot < 1 || slot > 3 || banda < 0 || banda > 4) return false;
            double bw = 0;
            if (banda >= 1 && banda <= 3)
            {
                double l = largura < 0.1 ? 0.1 : (largura > 3.0 ? 3.0 : largura);
                bw = Math.Floor(l * 10 + 0.5) / 10.0;
            }
            int raw = ((int)Math.Floor(bw * 4096 + 0.5)) & 0xffff;
            int f = Clamp(freqHz, 80, 15000);
            return Escrita(0x6f, A(slot, banda + 1, raw & 0xff, raw >> 8, f & 0xff, f >> 8), A(0x6f, slot, banda + 1));
        }

        public bool DefinirNomePreset(int slot, string nome)
        {
            if (slot < 1 || slot > 3 || nome == null) return false;
            // corta em 49 bytes UTF-8 sem partir um caractere
            StringBuilder sb = new StringBuilder();
            int bytes = 0;
            for (int i = 0; i < nome.Length; i++)
            {
                string ch = nome.Substring(i, 1);
                if (Char.IsHighSurrogate(nome[i]) && i + 1 < nome.Length) { ch = nome.Substring(i, 2); i++; }
                int tam = Encoding.UTF8.GetByteCount(ch);
                if (bytes + tam > 49) break;
                sb.Append(ch);
                bytes += tam;
            }
            byte[] raw = Encoding.UTF8.GetBytes(sb.ToString());
            if (raw.Length == 0) return false;
            byte[] p = new byte[2 + raw.Length + 1];
            p[0] = (byte)slot;
            p[1] = (byte)(raw.Length + 1);
            Buffer.BlockCopy(raw, 0, p, 2, raw.Length);
            p[p.Length - 1] = 0;
            return Escrita(0x6d, p, A(0x6d, slot));
        }

        // ---------------------------------------------------------------- salvar / reverter
        // Grava os ajustes ao vivo na memoria da base (permanente, ~2 s). So por clique do usuario.
        public bool SalvarNaBase()
        {
            for (int tentativa = 0; tentativa < 2; tentativa++)
            {
                Resposta r = Trocar(0x61, null, 5000, 0, A(0x61));
                if (!r.Ok) return false;
                int codigo = r.Dados.Length >= 2 ? r.Dados[1] : -1;
                if (codigo == 0)
                {
                    Registrar("driver: ajustes gravados na base (0x61)");
                    return true;
                }
                if (codigo == 2 && tentativa == 0)
                {
                    Registrar("driver: base ocupada ao gravar; uma nova tentativa em 1,5 s");
                    Thread.Sleep(1500);
                    continue;
                }
                Registrar("driver: a base recusou gravar (codigo " + codigo + ")");
                return false;
            }
            return false;
        }

        // Reescreve a copia gravada nos ajustes ao vivo (como o "Revert" do A50 Control).
        public bool Reverter()
        {
            EstadoA50 s = LerTudo(true);
            bool tudo = true;
            for (int i = 0; i < 3; i++)
            {
                EqPreset p = s.Presets[i];
                if (p == null) { tudo = false; continue; }
                int[] g = new int[5];
                for (int b = 0; b < 5; b++) g[b] = p.Bandas[b].GanhoDb;
                tudo &= DefinirEqGanhos(p.Slot, g);
                for (int b = 0; b < 5; b++)
                {
                    if (p.Bandas[b].FreqHz < 0) { tudo = false; continue; }
                    tudo &= DefinirEqBanda(p.Slot, b, p.Bandas[b].FreqHz, p.Bandas[b].Largura);
                }
                if (!String.IsNullOrEmpty(p.Nome)) tudo &= DefinirNomePreset(p.Slot, p.Nome);
            }
            tudo &= Aplicar(s.StreamVolumes[2], 0);   // Mic (stream)
            tudo &= Aplicar(s.StreamVolumes[1], 1);   // Chat
            tudo &= Aplicar(s.StreamVolumes[0], 2);   // Game
            tudo &= Aplicar(s.StreamVolumes[3], 3);   // AUX
            tudo &= Aplicar(s.MicVolume, SliderMicUsb);
            tudo &= Aplicar(s.Sidetone, SliderSidetone);
            tudo &= (s.FiltroRuido >= 0) && DefinirFiltroRuido(s.FiltroRuido);
            tudo &= (s.EqMic >= 0) && DefinirEqMic(s.EqMic);
            tudo &= (s.BalancePadrao >= 0) && DefinirBalancePadrao(s.BalancePadrao);
            tudo &= (s.VolumeAlertas >= 0) && DefinirVolumeAlertas(s.VolumeAlertas);
            tudo &= (s.Brilho >= 0) && DefinirBrilho(s.Brilho);
            tudo &= (s.AutoOffMin >= 0) && DefinirAutoOff(s.AutoOffMin);
            Registrar(tudo ? "driver: ajustes revertidos para a copia gravada" : "driver: reverter incompleto (algum campo nao pode ser lido ou escrito)");
            return tudo;
        }

        private bool Aplicar(int valor, int sliderId)
        {
            if (valor < 0) return false;
            return DefinirSlider(sliderId, valor);
        }
    }
}
