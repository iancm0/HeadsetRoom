// volume-unico.cs - volume unico do Astro A50 no Windows. Compilar com Add-Type (Windows PowerShell 5.1, C# 5).
// So Core Audio (endpoints). Nao mexe em dispositivo padrao, microfone, sessoes de app (mixer), HID nem headsetcontrol.
// So toca em saidas (render) ativas cujo nome contem "Astro A50" (Game e Voice). Qualquer outro dispositivo e ignorado.
//
// DOIS MODOS (decisao de 06/12/2026: o Windows manda no volume, a roda do fone fica no maximo):
//   "sincronizar" (PADRAO): quando o volume (master) de uma saida A50 muda por acao externa (tecla de volume, mixer,
//       Configuracoes), copia o mesmo nivel para a(s) outra(s) saida(s) A50, nos dois sentidos (Game<->Voice).
//       Usa um GUID de contexto proprio nos Set para ignorar o eco (sem laco, sem pingue-pongue). Opcionalmente o mudo
//       tambem acompanha. Ao iniciar (e quando uma saida A50 aparece/reconecta) alinha as outras pelo nivel da saida
//       padrao multimidia (se ela for A50; senao pela Game). Funciona mesmo que o A50 nao seja o padrao.
//       Reconferencia a cada 5 s: se os niveis ficarem diferentes ha mais de ~5 s sem evento, alinha e registra no log.
//   "travar" (guardado, so roda se pedido): mantem o volume do Windows das saidas A50 no alvo (ex.: 100%).
//
// API (classe HeadsetRoom.Audio.VolumeUnico, sem dependencia de PowerShell; serve em Add-Type ou compilada num app C#/WinForms):
//   VolumeUnico.Iniciar(string modo, double alvo01, bool permitirMudo, bool soQuandoPadrao, bool sincronizarMudo, string caminhoLog)
//        modo = "sincronizar" | "travar" (qualquer outro texto = sincronizar). alvo01 (0..1), permitirMudo e soQuandoPadrao
//        so valem em "travar"; sincronizarMudo so vale em "sincronizar".
//   VolumeUnico.Iniciar(double alvo01, bool permitirMudo, bool soQuandoPadrao, string caminhoLog)   // antiga = modo "travar"
//   VolumeUnico.Parar();   VolumeUnico.Estado()  // texto curto
//   Evento (so em "sincronizar"): public static event Action<int,bool> VolumeMudou  // (nivel 0-100, mudo)
//        Dispara UMA vez por mudanca externa (nao pela copia feita pela peca), da thread de fundo da peca, dentro de
//        try/catch (excecao do assinante nao derruba a peca). Em WinForms use control.BeginInvoke dentro do handler.
//        Tambem dispara quando SO o mudo muda (nivel igual) e a cada passo da tecla (uma vez por passo). O filtro de eco ignora
//        SO o GUID de contexto da propria peca: qualquer outra mudanca (outro programa, outro GUID) conta como externa.
//        ATENCAO PowerShell: NAO assine o evento com scriptblock (vem de thread de fundo, sem runspace, e derruba o PowerShell).
//        Na bandeja use Mudancas/Nivel/Mudo num timer, ou uma ponte C# compilada.
//   Consulta em vez de assinar: VolumeUnico.Mudancas (long, +1 a cada mudanca externa), VolumeUnico.Nivel (int), VolumeUnico.Mudo (bool).
// App C#: chame Iniciar no Load do formulario e Parar no FormClosing/Application.ApplicationExit.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace HeadsetRoom.Audio {

public static class VolumeUnico
{
    // ---------------- COM (todos nested, nomes com sufixo U para nao colidir com outras classes) ----------------
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    public class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMDeviceEnumeratorU
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollectionU devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDeviceU device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDeviceU device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClientU client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClientU client);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMDeviceCollectionU
    {
        [PreserveSig] int GetCount(out int n);
        [PreserveSig] int Item(int i, out IMMDeviceU d);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMDeviceU
    {
        [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStoreU ps);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PROPERTYKEY { public Guid fmtid; public int pid; }

    [StructLayout(LayoutKind.Explicit)]
    public struct PROPVARIANT
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public IntPtr p;
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPropertyStoreU
    {
        [PreserveSig] int GetCount(out int c);
        [PreserveSig] int GetAt(int i, out PROPERTYKEY k);
        [PreserveSig] int GetValue(ref PROPERTYKEY k, out PROPVARIANT v);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioEndpointVolumeU
    {
        [PreserveSig] int RegisterControlChangeNotify(IAudioEndpointVolumeCallbackU n);
        [PreserveSig] int UnregisterControlChangeNotify(IAudioEndpointVolumeCallbackU n);
        [PreserveSig] int GetChannelCount(out int c);
        [PreserveSig] int SetMasterVolumeLevel(float l, ref Guid ctx);
        [PreserveSig] int SetMasterVolumeLevelScalar(float l, ref Guid ctx);
        [PreserveSig] int GetMasterVolumeLevel(out float l);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float l);
        [PreserveSig] int SetChannelVolumeLevel(uint c, float l, ref Guid ctx);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint c, float l, ref Guid ctx);
        [PreserveSig] int GetChannelVolumeLevel(uint c, out float l);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint c, out float l);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid ctx);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
        [PreserveSig] int GetVolumeStepInfo(out uint step, out uint count);
        [PreserveSig] int VolumeStepUp(ref Guid ctx);
        [PreserveSig] int VolumeStepDown(ref Guid ctx);
        [PreserveSig] int QueryHardwareSupport(out uint mask);
        [PreserveSig] int GetVolumeRange(out float min, out float max, out float inc);
    }

    [ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioEndpointVolumeCallbackU
    {
        void OnNotify(IntPtr pNotify);
    }

    [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMNotificationClientU
    {
        void OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int newState);
        void OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string deviceId);
        void OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string deviceId);
        void OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string defaultDeviceId);
        void OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string deviceId, PROPERTYKEY key);
    }

    [DllImport("ole32.dll")]
    static extern int PropVariantClear(ref PROPVARIANT pv);

    // ---------------- callbacks ----------------
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public class VolCb : IAudioEndpointVolumeCallbackU
    {
        public void OnNotify(IntPtr pNotify)
        {
            try
            {
                if (pNotify != IntPtr.Zero)
                {
                    Guid g = (Guid)Marshal.PtrToStructure(pNotify, typeof(Guid));
                    if (g == CtxProprio) return; // eco do proprio ajuste
                }
            }
            catch { }
            try { acordar.Set(); } catch { }
        }
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public class NotifCli : IMMNotificationClientU
    {
        public void OnDeviceStateChanged(string deviceId, int newState) { Reenumerar(); }
        public void OnDeviceAdded(string deviceId) { Reenumerar(); }
        public void OnDeviceRemoved(string deviceId) { Reenumerar(); }
        public void OnDefaultDeviceChanged(int flow, int role, string defaultDeviceId) { Reenumerar(); }
        public void OnPropertyValueChanged(string deviceId, PROPERTYKEY key) { }
        static void Reenumerar()
        {
            precisaEnum = true;
            try { acordar.Set(); } catch { }
        }
    }

    // ---------------- estado ----------------
    class Disp
    {
        public string Id;
        public string Nome;
        public IMMDeviceU Dev;
        public IAudioEndpointVolumeU Ev;
        public VolCb Cb;
        public bool Padrao;
        public bool Travando;
        public float V;      // leitura atual
        public bool M;
        public float UltV;   // ultimo valor conhecido (para detectar mudanca externa)
        public bool UltM;
    }

    static readonly Guid CtxProprio = new Guid("6f1b3c52-7a0e-4d57-9c1e-2a50a50a0001");
    static readonly object trava = new object();
    static readonly object travaLog = new object();
    static readonly ManualResetEvent parar = new ManualResetEvent(false);
    static readonly AutoResetEvent acordar = new AutoResetEvent(false);
    static volatile bool precisaEnum;
    static volatile string estado = "parado";
    static Thread thread;

    static bool modoSync = true;
    static bool sincronizarMudo = true;
    static volatile bool alinhar;
    static DateTime difDesde = DateTime.MinValue;
    static long mudancas = 0;
    static volatile int nivel = -1;
    static volatile bool mudoUlt = false;

    public static event Action<int, bool> VolumeMudou;
    public static long Mudancas { get { return Interlocked.Read(ref mudancas); } }
    public static int Nivel { get { return nivel; } }
    public static bool Mudo { get { return mudoUlt; } }

    static float alvo = 1.0f;
    static bool permitirMudo = true;
    static bool soQuandoPadrao = true;
    static string caminhoLog = "";

    static IMMDeviceEnumeratorU enumerador;
    static NotifCli notif;
    static readonly Dictionary<string, Disp> disp = new Dictionary<string, Disp>();
    static readonly Dictionary<string, bool> ehA50 = new Dictionary<string, bool>();

    static DateTime janelaIni = DateTime.MinValue;
    static int janelaN = 0;
    static int suprimidas = 0;

    // ---------------- API publica ----------------
    public static void Iniciar(double alvoVol, bool permitirMudoP, bool soQuandoPadraoP, string caminhoLogP)
    {
        Iniciar("travar", alvoVol, permitirMudoP, soQuandoPadraoP, false, caminhoLogP);
    }

    public static void Iniciar(string modo, double alvoVol, bool permitirMudoP, bool soQuandoPadraoP, bool sincronizarMudoP, string caminhoLogP)
    {
        try
        {
            lock (trava)
            {
                if (thread != null && thread.IsAlive) return;
                double a = alvoVol;
                if (a < 0.0) a = 0.0;
                if (a > 1.0) a = 1.0;
                alvo = (float)a;
                modoSync = !(modo != null && modo.Trim().Equals("travar", StringComparison.OrdinalIgnoreCase));
                sincronizarMudo = sincronizarMudoP;
                alinhar = true;
                difDesde = DateTime.MinValue;
                permitirMudo = permitirMudoP;
                soQuandoPadrao = soQuandoPadraoP;
                caminhoLog = caminhoLogP == null ? "" : caminhoLogP;
                parar.Reset();
                acordar.Reset();
                estado = "iniciando";
                thread = new Thread(Run);
                thread.IsBackground = true;
                thread.Name = "VolumeUnico";
                thread.SetApartmentState(ApartmentState.MTA);
                thread.Start();
            }
        }
        catch (Exception e)
        {
            try { Log("erro ao iniciar: " + e.Message); } catch { }
        }
    }

    public static void Parar()
    {
        try
        {
            Thread t;
            lock (trava)
            {
                t = thread;
                thread = null;
            }
            if (t == null) return;
            parar.Set();
            t.Join(5000);
        }
        catch { }
    }

    public static string Estado()
    {
        return estado;
    }

    // HeadsetRoom: o enumerador e criado com CoCreateInstance + GetObjectForIUnknown (igual ao TeclasVolume) em vez de
    // "new MMDeviceEnumeratorCom()". Motivo (achado em teste): no .NET moderno, se outra parte do processo ja obteve o mesmo
    // objeto COM como __ComObject, o "new" da classe ComImport devolve esse mesmo objeto e o cast para a classe falha
    // ("Unable to cast System.__ComObject to MMDeviceEnumeratorCom"), de forma intermitente conforme quem chega primeiro.
    [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, int ctx, ref Guid iid, out IntPtr p);
    static IMMDeviceEnumeratorU NovoEnumerador()
    {
        Guid clsid = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"), iid = new Guid("A95664D2-9614-4F35-A746-DE8DB63617E6");
        IntPtr p;
        int hr = CoCreateInstance(ref clsid, IntPtr.Zero, 23, ref iid, out p);   // CLSCTX_ALL
        if (hr != 0 || p == IntPtr.Zero) Marshal.ThrowExceptionForHR(hr);
        try { return (IMMDeviceEnumeratorU)Marshal.GetObjectForIUnknown(p); }
        finally { Marshal.Release(p); }
    }

    // ---------------- thread COM (MTA) ----------------
    static void Run()
    {
        try
        {
            if (modoSync) Log("inicio: modo=sincronizar sincronizar_mudo=" + sincronizarMudo);
            else Log("inicio: modo=travar alvo=" + (int)Math.Round(alvo * 100) + "% mudo_permitido=" + permitirMudo + " so_quando_padrao=" + soQuandoPadrao);
            enumerador = NovoEnumerador();
            notif = new NotifCli();
            try { enumerador.RegisterEndpointNotificationCallback(notif); }
            catch (Exception e) { Log("aviso: sem notificacao de dispositivos (" + e.Message + "); so a checagem de 5 s"); }
            precisaEnum = true;
            WaitHandle[] esperas = new WaitHandle[] { parar, acordar };
            while (true)
            {
                try { Reconciliar(); }
                catch (Exception e) { Log("erro: " + e.Message); }
                int i = WaitHandle.WaitAny(esperas, 5000);
                if (i == 0) break;
                if (i == WaitHandle.WaitTimeout) precisaEnum = true;
                else if (parar.WaitOne(30)) break; // limita a ~30 reacoes/s se algo brigar com a peca
            }
        }
        catch (Exception e)
        {
            Log("erro fatal na thread: " + e.Message);
        }
        finally
        {
            try { Limpar(); } catch { }
            estado = "parado";
            Log("parada");
        }
    }

    static void Reconciliar()
    {
        bool completo = precisaEnum;
        precisaEnum = false;
        if (completo) Enumerar();
        if (modoSync) { ReconciliarSync(); return; }

        Dictionary<string, bool> padroes = Padroes();
        StringBuilder sb = new StringBuilder();
        List<Disp> lista = new List<Disp>(disp.Values);
        foreach (Disp d in lista)
        {
            bool padrao = padroes.ContainsKey(d.Id);
            if (padrao != d.Padrao)
            {
                d.Padrao = padrao;
                Log(d.Nome + (padrao ? ": virou dispositivo padrao" : ": deixou de ser dispositivo padrao"));
            }
            bool ativo = (!soQuandoPadrao) || padrao;
            if (ativo != d.Travando)
            {
                d.Travando = ativo;
                Log(d.Nome + (ativo ? ": travando o volume" : ": liberado (nao e padrao, nao mexo)"));
            }

            float v = 0f;
            bool mudo = false;
            int hr1 = -1, hr2 = -1;
            try
            {
                hr1 = d.Ev.GetMasterVolumeLevelScalar(out v);
                hr2 = d.Ev.GetMute(out mudo);
            }
            catch { }
            if (hr1 != 0 || hr2 != 0)
            {
                Log("dispositivo sem resposta, removendo da lista: " + d.Nome);
                Remover(d);
                precisaEnum = true;
                continue;
            }

            if (ativo)
            {
                if (Math.Abs(v - alvo) > 0.004f)
                {
                    Guid ctx = CtxProprio;
                    int hr = d.Ev.SetMasterVolumeLevelScalar(alvo, ref ctx);
                    LogCorrecao(d.Nome, v, alvo, hr);
                    v = alvo;
                }
                if (!permitirMudo && mudo)
                {
                    Guid ctx2 = CtxProprio;
                    d.Ev.SetMute(false, ref ctx2);
                    Log(d.Nome + ": mudo desfeito");
                    mudo = false;
                }
            }

            if (sb.Length > 0) sb.Append("; ");
            sb.Append(d.Nome).Append(' ').Append((int)Math.Round(v * 100)).Append('%');
            sb.Append(padrao ? " padrao" : " nao-padrao");
            sb.Append(ativo ? " TRAVANDO" : " livre");
            if (mudo) sb.Append(" mudo");
        }
        if (disp.Count == 0)
            estado = "rodando; nenhuma saida A50 ativa (esperando); alvo " + (int)Math.Round(alvo * 100) + "%";
        else
            estado = "rodando; alvo " + (int)Math.Round(alvo * 100) + "%; " + disp.Count + " saida(s) A50: " + sb.ToString();
    }

    static void LogCorrecao(string nome, float de, float para, int hr)
    {
        LogLimitado(nome + ": volume corrigido de " + (int)Math.Round(de * 100) + "% para " + (int)Math.Round(para * 100) + "%" + (hr != 0 ? " (falhou hr=0x" + hr.ToString("X") + ")" : ""));
    }

    static void LogLimitado(string msg)
    {
        DateTime agora = DateTime.Now;
        if ((agora - janelaIni).TotalSeconds > 60)
        {
            if (suprimidas > 0) Log("(" + suprimidas + " correcoes de volume nao registradas no minuto anterior)");
            janelaIni = agora;
            janelaN = 0;
            suprimidas = 0;
        }
        janelaN++;
        if (janelaN <= 40)
            Log(msg);
        else
            suprimidas++;
    }

    // ---------------- modo sincronizar ----------------
    static string Pct(float v) { return ((int)Math.Round(v * 100)).ToString() + "%"; }

    static void ReconciliarSync()
    {
        List<Disp> vivos = new List<Disp>();
        List<Disp> lista = new List<Disp>(disp.Values);
        foreach (Disp d in lista)
        {
            float v = 0f; bool m = false;
            int hr1 = -1, hr2 = -1;
            try { hr1 = d.Ev.GetMasterVolumeLevelScalar(out v); hr2 = d.Ev.GetMute(out m); }
            catch { }
            if (hr1 != 0 || hr2 != 0)
            {
                Log("dispositivo sem resposta, removendo da lista: " + d.Nome);
                Remover(d);
                precisaEnum = true;
                continue;
            }
            d.V = v; d.M = m;
            vivos.Add(d);
        }

        string estadoTxt;
        if (vivos.Count == 0)
        {
            estado = "rodando (sincronizar); nenhuma saida A50 ativa (esperando)";
            return;
        }

        // 1) mudanca externa em alguma saida A50
        Disp mudou = null;
        foreach (Disp d in vivos)
        {
            if (Math.Abs(d.V - d.UltV) > 0.004f || d.M != d.UltM) { mudou = d; break; }
        }
        if (mudou != null)
        {
            Propagar(mudou, vivos);
            long n = Interlocked.Increment(ref mudancas);
            int nv = (int)Math.Round(mudou.V * 100);
            nivel = nv;
            mudoUlt = mudou.M;
            LogLimitado("mudanca externa em " + mudou.Nome + ": " + nv + "%" + (mudou.M ? " mudo" : "") + " (copiado para " + (vivos.Count - 1) + " saida(s))");
            Disparar(nv, mudou.M);
            difDesde = DateTime.MinValue;
        }
        else if (alinhar)
        {
            alinhar = false;
            AlinharPelaPadrao(vivos, "alinhamento inicial");
            difDesde = DateTime.MinValue;
        }
        else
        {
            bool dif = false;
            for (int i = 1; i < vivos.Count; i++)
            {
                if (Math.Abs(vivos[i].V - vivos[0].V) > 0.015f) dif = true;
                if (sincronizarMudo && vivos[i].M != vivos[0].M) dif = true;
            }
            if (!dif) difDesde = DateTime.MinValue;
            else if (difDesde == DateTime.MinValue) difDesde = DateTime.Now;
            else if ((DateTime.Now - difDesde).TotalSeconds >= 4.5)
            {
                AlinharPelaPadrao(vivos, "niveis diferentes ha mais de 5 s sem evento");
                difDesde = DateTime.MinValue;
            }
        }

        // quem nao foi alvo de escrita: guarda como ultimo valor conhecido
        foreach (Disp d in vivos) { d.UltV = d.V; d.UltM = d.M; }

        StringBuilder sb = new StringBuilder();
        foreach (Disp d in vivos)
        {
            if (sb.Length > 0) sb.Append("; ");
            sb.Append(d.Nome).Append(' ').Append(Pct(d.V));
            if (d.M) sb.Append(" mudo");
        }
        estadoTxt = "rodando (sincronizar); " + vivos.Count + " saida(s) A50: " + sb.ToString() + "; mudancas externas: " + Mudancas;
        estado = estadoTxt;
    }

    // copia o nivel (e o mudo, se pedido) de src para as outras saidas A50, com o contexto proprio (sem eco)
    static void Propagar(Disp src, List<Disp> vivos)
    {
        foreach (Disp o in vivos)
        {
            if (o == src) continue;
            try
            {
                Guid ctx = CtxProprio;
                if (Math.Abs(o.V - src.V) > 0.002f)
                {
                    int hr = o.Ev.SetMasterVolumeLevelScalar(src.V, ref ctx);
                    if (hr != 0) Log(o.Nome + ": falhou ao copiar volume hr=0x" + hr.ToString("X"));
                }
                if (sincronizarMudo && o.M != src.M)
                {
                    int hr = o.Ev.SetMute(src.M, ref ctx);
                    if (hr != 0) Log(o.Nome + ": falhou ao copiar mudo hr=0x" + hr.ToString("X"));
                }
                float v; bool m;
                if (o.Ev.GetMasterVolumeLevelScalar(out v) == 0) o.V = v;
                if (o.Ev.GetMute(out m) == 0) o.M = m;
            }
            catch (Exception e) { Log("erro ao copiar para " + o.Nome + ": " + e.Message); }
        }
    }

    static void AlinharPelaPadrao(List<Disp> vivos, string motivo)
    {
        if (vivos.Count < 2)
        {
            if (vivos.Count == 1) { nivel = (int)Math.Round(vivos[0].V * 100); mudoUlt = vivos[0].M; }
            return;
        }
        string pid = PadraoMultimidia();
        Disp r = null;
        foreach (Disp d in vivos) if (d.Id == pid) { r = d; break; }
        if (r == null)
            foreach (Disp d in vivos) if (d.Nome.IndexOf("Game", StringComparison.OrdinalIgnoreCase) >= 0) { r = d; break; }
        if (r == null) r = vivos[0];
        Propagar(r, vivos);
        nivel = (int)Math.Round(r.V * 100);
        mudoUlt = r.M;
        LogLimitado(motivo + ": alinhado pelo nivel de " + r.Nome + " (" + Pct(r.V) + (r.M ? " mudo" : "") + ")");
    }

    static void Disparar(int nv, bool mudo)
    {
        Action<int, bool> ev = VolumeMudou;
        if (ev == null) return;
        foreach (Delegate h in ev.GetInvocationList())
        {
            try { ((Action<int, bool>)h)(nv, mudo); }
            catch (Exception e) { Log("excecao no assinante de VolumeMudou: " + e.Message); }
        }
    }

    static void Enumerar()
    {
        IMMDeviceCollectionU col = null;
        Dictionary<string, bool> vistos = new Dictionary<string, bool>();
        try
        {
            if (enumerador.EnumAudioEndpoints(0, 1, out col) != 0 || col == null) return; // 0 = render, 1 = ativos
            int n;
            if (col.GetCount(out n) != 0) return;
            for (int i = 0; i < n; i++)
            {
                IMMDeviceU d = null;
                bool guardou = false;
                try
                {
                    if (col.Item(i, out d) != 0 || d == null) continue;
                    string id;
                    if (d.GetId(out id) != 0 || id == null) continue;
                    vistos[id] = true;
                    if (disp.ContainsKey(id)) continue;
                    bool a50;
                    if (!ehA50.TryGetValue(id, out a50))
                    {
                        string nomeProc = Prop(d, new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);
                        if (nomeProc == "") continue; // sem nome ainda: tenta de novo na proxima
                        a50 = nomeProc.IndexOf("Astro A50", StringComparison.OrdinalIgnoreCase) >= 0;
                        ehA50[id] = a50;
                    }
                    if (!a50) continue;

                    string nome = Prop(d, new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);
                    Guid iid = typeof(IAudioEndpointVolumeU).GUID;
                    object o;
                    if (d.Activate(ref iid, 23, IntPtr.Zero, out o) != 0 || o == null) continue;
                    Disp novo = new Disp();
                    novo.Id = id;
                    novo.Nome = nome;
                    novo.Dev = d;
                    novo.Ev = (IAudioEndpointVolumeU)o;
                    novo.Cb = new VolCb();
                    try { novo.Ev.RegisterControlChangeNotify(novo.Cb); }
                    catch (Exception e) { Log("aviso: sem callback de volume em " + nome + " (" + e.Message + ")"); }
                    try
                    {
                        float v0; bool m0;
                        if (novo.Ev.GetMasterVolumeLevelScalar(out v0) == 0 && novo.Ev.GetMute(out m0) == 0) { novo.V = v0; novo.UltV = v0; novo.M = m0; novo.UltM = m0; }
                    }
                    catch { }
                    disp[id] = novo;
                    guardou = true;
                    alinhar = true;
                    Log("saida A50 achada: " + nome);
                }
                catch (Exception e)
                {
                    Log("erro ao examinar dispositivo: " + e.Message);
                }
                finally
                {
                    if (!guardou && d != null) { try { Marshal.ReleaseComObject(d); } catch { } }
                }
            }
        }
        finally
        {
            if (col != null) { try { Marshal.ReleaseComObject(col); } catch { } }
        }

        List<Disp> sumidos = new List<Disp>();
        foreach (KeyValuePair<string, Disp> kv in disp)
            if (!vistos.ContainsKey(kv.Key)) sumidos.Add(kv.Value);
        foreach (Disp d in sumidos)
        {
            Log("saida A50 perdida (desconectada/desligada): " + d.Nome);
            Remover(d);
        }
    }

    static Dictionary<string, bool> Padroes()
    {
        Dictionary<string, bool> r = new Dictionary<string, bool>();
        for (int role = 0; role <= 2; role++) // console, multimedia, comunicacao
        {
            IMMDeviceU d = null;
            try
            {
                if (enumerador.GetDefaultAudioEndpoint(0, role, out d) == 0 && d != null)
                {
                    string id;
                    if (d.GetId(out id) == 0 && id != null) r[id] = true;
                }
            }
            catch { }
            finally { if (d != null) { try { Marshal.ReleaseComObject(d); } catch { } } }
        }
        return r;
    }

    static string PadraoMultimidia()
    {
        IMMDeviceU d = null;
        try
        {
            string id;
            if (enumerador.GetDefaultAudioEndpoint(0, 1, out d) == 0 && d != null && d.GetId(out id) == 0 && id != null) return id;
        }
        catch { }
        finally { if (d != null) { try { Marshal.ReleaseComObject(d); } catch { } } }
        return "";
    }

    static void Remover(Disp d)
    {
        disp.Remove(d.Id);
        try { d.Ev.UnregisterControlChangeNotify(d.Cb); } catch { }
        try { Marshal.ReleaseComObject(d.Ev); } catch { }
        try { Marshal.ReleaseComObject(d.Dev); } catch { }
    }

    static void Limpar()
    {
        List<Disp> lista = new List<Disp>(disp.Values);
        foreach (Disp d in lista) Remover(d);
        if (enumerador != null)
        {
            try { if (notif != null) enumerador.UnregisterEndpointNotificationCallback(notif); } catch { }
            try { Marshal.ReleaseComObject(enumerador); } catch { }
            enumerador = null;
        }
        notif = null;
        ehA50.Clear();
    }

    static string Prop(IMMDeviceU d, Guid fmt, int pid)
    {
        IPropertyStoreU ps = null;
        try
        {
            if (d.OpenPropertyStore(0, out ps) != 0 || ps == null) return "";
            PROPERTYKEY k = new PROPERTYKEY();
            k.fmtid = fmt;
            k.pid = pid;
            PROPVARIANT v;
            if (ps.GetValue(ref k, out v) != 0) return "";
            string s = (v.vt == 31 && v.p != IntPtr.Zero) ? Marshal.PtrToStringUni(v.p) : "";
            PropVariantClear(ref v);
            return s == null ? "" : s;
        }
        catch { return ""; }
        finally { if (ps != null) { try { Marshal.ReleaseComObject(ps); } catch { } } }
    }

    // ---------------- log ----------------
    // HeadsetRoom: se SaidaLog estiver definido, as linhas vao para o log unico do app (em vez de arquivo proprio).
    public static Action<string> SaidaLog;

    static void Log(string msg)
    {
        try
        {
            Action<string> saida = SaidaLog;
            if (saida != null) { saida("volume: " + msg); return; }
            string caminho = caminhoLog;
            if (string.IsNullOrEmpty(caminho)) return;
            lock (travaLog)
            {
                string prefixo = "";
                FileInfo fi = new FileInfo(caminho);
                if (fi.Exists && fi.Length > 200 * 1024)
                {
                    File.Delete(caminho);
                    prefixo = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " (log passou de 200 KB, recomecado)\r\n";
                }
                File.AppendAllText(caminho, prefixo + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + msg + "\r\n", new UTF8Encoding(false));
            }
        }
        catch { }
    }
}

}
