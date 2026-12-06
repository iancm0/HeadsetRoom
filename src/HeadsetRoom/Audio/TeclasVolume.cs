// teclas-volume.cs - "toma" as teclas de volume do teclado quando a saida de audio padrao e o Astro A50.
// Assim o aviso nativo do Windows 11 nao aparece (ele e disparado pela TECLA, nao pela mudanca de volume);
// quem usa este arquivo mostra o proprio aviso ao receber o evento TeclaUsada.
//
// USO (na thread da interface, a que tem laco de mensagens):
//   Add-Type -Path osd-vidro.cs, teclas-volume.cs -ReferencedAssemblies System.Windows.Forms, System.Drawing
//   [HeadsetRoom.Audio.TeclasVolume]::add_TeclaUsada($acao)   // Action[int,bool]: (nivel 0-100, mudo); disparado na thread da interface
//   [HeadsetRoom.Audio.TeclasVolume]::Ligar()                 // false se o gancho nao foi instalado
// COMO DESLIGAR: [HeadsetRoom.Audio.TeclasVolume]::Desligar()  (solta o gancho, para a thread de trabalho, libera o COM).
//   Se o processo morrer, o Windows solta o gancho sozinho: as teclas voltam ao normal.
// OPCOES: FiltroSaida (padrao: nome da saida padrao contem "Astro A50"); AceitarInjetadas (teclas de software, ex.: G HUB; o app liga por padrao);
//   Reinstalar() refaz o gancho (o Windows remove ganchos lentos; ja e chamado sozinho ao voltar de suspensao/desbloqueio).
// Cada tecla: +2% / -2% (multiplo de 2, 0-100); subir com mudo ligado desliga o mudo; mute alterna. Contexto proprio: Contexto.
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace HeadsetRoom.Audio
{
    public static class TeclasVolume
    {
        // ---------- API publica ----------
        public static readonly Guid Contexto = new Guid("5b0e1a50-a50c-4f6e-9c1d-7a3f2b8d4e61");
        public static Func<string, bool> FiltroSaida;           // nome amigavel da saida padrao -> tratar?
        public static string UltimoErro;                         // ultimo erro da thread de trabalho (diagnostico)
        public static int Chamadas, Tratadas;                   // contadores de diagnostico
        public static bool AceitarInjetadas = false;            // o ModuloVolume define pelo ajustes.json (padrao true)
        public static event Action<int, bool> TeclaUsada;      // (nivel 0-100 apos o ajuste, mudo)

        public static Action<string> Log;                        // linhas de diagnostico (chamado de qualquer thread, nunca de dentro do gancho)

        static void L(string t) { Action<string> f = Log; if (f != null) { try { f("teclas: " + t); } catch { } } }

        public static bool Ligar()
        {
            lock (trava)
            {
                if (threadGancho != null) return true;
                try
                {
                    if (ponte == null) { ponte = new Control(); IntPtr h = ponte.Handle; }   // marshaller da thread da interface
                    IniciarTrabalho();
                    if (!IniciarThreadGancho()) { PararTrabalho(); return false; }
                    try { SystemEvents.PowerModeChanged += AoMudarEnergia; SystemEvents.SessionSwitch += AoMudarSessao; } catch { }
                    return true;
                }
                catch (Exception ex) { L("falha ao ligar: " + ex); try { PararThreadGancho(); PararTrabalho(); } catch { } return false; }
            }
        }

        public static void Desligar()
        {
            lock (trava)
            {
                try { SystemEvents.PowerModeChanged -= AoMudarEnergia; SystemEvents.SessionSwitch -= AoMudarSessao; } catch { }
                PararThreadGancho();
                saidaA50 = false;
                PararTrabalho();
                if (ponte != null) { try { ponte.Dispose(); } catch { } ponte = null; }
            }
        }

        // Refaz o gancho (qualquer thread). Quem refaz e a thread do gancho.
        public static void Reinstalar()
        {
            lock (trava)
            {
                if (trabalho == null || idThreadGancho == 0) return;   // nao esta ligado
                PostThreadMessage(idThreadGancho, WM_REINSTALAR, IntPtr.Zero, IntPtr.Zero);
                BlockingCollection<int> f = fila; if (f != null) { try { f.Add(ACAO_ATUALIZAR); } catch { } }
            }
        }

        // ---------- estado ----------
        const int WH_KEYBOARD_LL = 13, WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;
        const int VK_MUTE = 0xAD, VK_DOWN = 0xAE, VK_UP = 0xAF, LLKHF_INJECTED = 0x10;
        const int ACAO_ATUALIZAR = 0, ACAO_SOBE = 1, ACAO_DESCE = 2, ACAO_MUDO = 3, ACAO_SAIR = 9;
        const int DIAG = 0x1000000;                         // acao de diagnostico: DIAG | tipo<<16 | vk<<8 | extra
        const int D_INJETADA = 1, D_NAO_A50 = 2, D_TRATADA = 3, D_ATRASO = 4;
        const uint WM_QUIT = 0x12, WM_APP = 0x8000, WM_REINSTALAR = WM_APP + 1;

        static readonly object trava = new object();
        static IntPtr gancho = IntPtr.Zero;                 // so a thread do gancho mexe nisto
        static Thread threadGancho;
        static uint idThreadGancho;
        static int diagContagem;
        static int atrasoMax;                               // maior atraso (ms) entre a tecla e o gancho rodar, visto no gancho
        static LowLevelProc procGancho;                     // referencia fixa (evita o coletor apagar o delegate)
        static Control ponte;
        static Thread trabalho;
        static BlockingCollection<int> fila;
        static volatile bool saidaA50;                      // cache lido pelo gancho
        static int ultimaAtualizacao;                       // Environment.TickCount da ultima atualizacao do cache
        static readonly bool[] engolido = new bool[3];      // keydown engolido (mute, down, up) -> engolir o keyup

        delegate IntPtr LowLevelProc(int nCode, IntPtr wParam, IntPtr lParam);

        // O gancho vive numa thread SO dele, com laco de mensagens proprio. Assim a thread da interface (que desenha o popup,
        // faz captura de tela e filtros pesados) nunca atrasa o callback: o Windows (LowLevelHooksTimeout) remove sem aviso
        // ganchos de teclado de baixo nivel cujo callback demora, e as teclas voltariam ao normal sem ninguem perceber.
        static bool IniciarThreadGancho()
        {
            bool[] ok = new bool[1];
            ManualResetEvent pronto = new ManualResetEvent(false);
            Thread t = new Thread(delegate() { LacoGancho(pronto, ok); });
            t.IsBackground = true; t.Name = "TeclasVolume-gancho";
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            bool veio = pronto.WaitOne(5000);
            pronto.Close();
            if (!veio || !ok[0]) { L("gancho NAO instalado (thread respondeu=" + veio + ")"); if (veio) { try { t.Join(2000); } catch { } } return false; }
            threadGancho = t;
            return true;
        }

        static void PararThreadGancho()
        {
            Thread t = threadGancho;
            if (t == null) return;
            threadGancho = null;
            uint id = idThreadGancho;
            if (id != 0) PostThreadMessage(id, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            try { t.Join(3000); } catch { }
            idThreadGancho = 0;
        }

        static void LacoGancho(ManualResetEvent pronto, bool[] ok)
        {
            MSG msg;
            PeekMessage(out msg, IntPtr.Zero, 0, 0, 0);     // cria a fila de mensagens da thread
            idThreadGancho = GetCurrentThreadId();
            ok[0] = InstalarGancho();
            pronto.Set();
            if (!ok[0]) { idThreadGancho = 0; return; }
            while (GetMessage(out msg, IntPtr.Zero, 0, 0) > 0)
            {
                if (msg.message == WM_REINSTALAR) { SoltarGancho(); InstalarGancho(); continue; }
                TranslateMessage(ref msg); DispatchMessage(ref msg);
            }
            SoltarGancho();
        }

        static void SoltarGancho()
        {
            if (gancho != IntPtr.Zero) { UnhookWindowsHookEx(gancho); gancho = IntPtr.Zero; L("gancho solto"); }
        }

        static bool InstalarGancho()
        {
            procGancho = new LowLevelProc(Gancho);
            IntPtr mod = GetModuleHandle(Process.GetCurrentProcess().MainModule.ModuleName);
            gancho = SetWindowsHookEx(WH_KEYBOARD_LL, procGancho, mod, 0);
            if (gancho == IntPtr.Zero) { L("gancho FALHOU: SetWindowsHookEx erro Win32 " + Marshal.GetLastWin32Error()); return false; }
            L("gancho instalado (thread " + idThreadGancho + ", modulo 0x" + mod.ToInt64().ToString("X") + ")");
            return true;
        }

        // ---------- gancho: o minimo possivel ----------
        static IntPtr Gancho(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                Chamadas++;
                int vk = Marshal.ReadInt32(lParam, 0);
                if (vk == VK_UP || vk == VK_DOWN || vk == VK_MUTE)
                {
                    int msg = (int)wParam;
                    int idx = vk == VK_MUTE ? 0 : (vk == VK_DOWN ? 1 : 2);
                    int flags = Marshal.ReadInt32(lParam, 8);
                    bool injetada = (flags & LLKHF_INJECTED) != 0;
                    if (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN)
                    {
                        int atraso = unchecked(Environment.TickCount - Marshal.ReadInt32(lParam, 12));
                        if (atraso > atrasoMax) { atrasoMax = atraso; if (atraso > 100) Diag(D_ATRASO, vk, Math.Min(atraso / 10, 255)); }
                        if (!injetada || AceitarInjetadas)
                        {
                            if (saidaA50)
                            {
                                engolido[idx] = true; Tratadas++;
                                Diag(D_TRATADA, vk, 0);
                                fila.Add(vk == VK_UP ? ACAO_SOBE : (vk == VK_DOWN ? ACAO_DESCE : ACAO_MUDO));
                                return (IntPtr)1;
                            }
                            Diag(D_NAO_A50, vk, 0);
                            // cache diz "nao e o A50": se ficou velho (> 2 s), pede atualizacao para a proxima tecla
                            if (Environment.TickCount - ultimaAtualizacao > 2000) { ultimaAtualizacao = Environment.TickCount; fila.Add(ACAO_ATUALIZAR); }
                        }
                        else Diag(D_INJETADA, vk, 0);
                    }
                    else if (msg == WM_KEYUP || msg == WM_SYSKEYUP)
                    {
                        if (engolido[idx]) { engolido[idx] = false; return (IntPtr)1; }
                    }
                }
            }
            return CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
        }

        // Diagnostico: so enfileira (o log de verdade e escrito pela thread de trabalho, fora do gancho)
        static void Diag(int tipo, int vk, int extra)
        {
            if (tipo != D_ATRASO && Interlocked.Increment(ref diagContagem) > 60) return;   // so as primeiras teclas de cada execucao
            BlockingCollection<int> f = fila;
            if (f != null) { try { f.Add(DIAG | (tipo << 16) | ((vk & 0xFF) << 8) | (extra & 0xFF)); } catch { } }
        }

        static void LogarDiag(int a)
        {
            int tipo = (a >> 16) & 0xFF, vk = (a >> 8) & 0xFF, extra = a & 0xFF;
            string tecla = vk == VK_UP ? "volume+" : (vk == VK_DOWN ? "volume-" : "mudo");
            switch (tipo)
            {
                case D_TRATADA: L("tecla " + tecla + ": TOMADA (saida A50=" + saidaA50 + ")"); break;
                case D_NAO_A50: L("tecla " + tecla + ": nao tomada, a saida padrao nao e A50 (cache=" + saidaA50 + ")"); break;
                case D_INJETADA: L("tecla " + tecla + ": ignorada por ser injetada (software, nao teclado fisico)"); break;
                case D_ATRASO: L("AVISO: o gancho demorou ~" + (extra * 10) + " ms para ser chamado (limite do Windows: LowLevelHooksTimeout)"); break;
            }
        }

        // ---------- thread de trabalho (MTA) ----------
        static void IniciarTrabalho()
        {
            if (trabalho != null) return;
            fila = new BlockingCollection<int>();
            ultimaAtualizacao = Environment.TickCount;
            ManualResetEvent pronto = new ManualResetEvent(false);
            trabalho = new Thread(delegate() { Laco(pronto); });
            trabalho.IsBackground = true;
            trabalho.SetApartmentState(ApartmentState.MTA);
            trabalho.Name = "TeclasVolume";
            trabalho.Start();
            pronto.WaitOne(3000);   // cache inicial pronto antes de ligar o gancho
            pronto.Close();
        }

        static void PararTrabalho()
        {
            Thread t = trabalho;
            if (t == null) return;
            trabalho = null;
            try { fila.Add(ACAO_SAIR); } catch { }
            t.Join(3000);
        }

        sealed class Avisos : IMMNotificationClient
        {
            public void OnDeviceStateChanged(string id, int state) { }
            public void OnDeviceAdded(string id) { }
            public void OnDeviceRemoved(string id) { }
            public void OnDefaultDeviceChanged(int flow, int role, string id)
            {
                if (flow == 0 && role == 1) { BlockingCollection<int> f = fila; if (f != null) { try { f.Add(ACAO_ATUALIZAR); } catch { } } }
            }
            public void OnPropertyValueChanged(string id, PropertyKey key) { }
        }

        static void Laco(ManualResetEvent pronto)
        {
            IMMDeviceEnumerator en = null;
            Avisos avisos = new Avisos();
            bool registrado = false;
            try
            {
                en = NovoEnumerador();
                try { en.RegisterEndpointNotificationCallback(avisos); registrado = true; } catch { }
                Atualizar(en);
            }
            catch (Exception ex) { saidaA50 = false; L("falha ao ler a saida padrao: " + ex); }
            pronto.Set();
            try
            {
                foreach (int acao in fila.GetConsumingEnumerable())
                {
                    if (acao == ACAO_SAIR) break;
                    try
                    {
                        if ((acao & DIAG) != 0) { LogarDiag(acao); continue; }
                        if (en == null) en = NovoEnumerador();
                        if (acao == ACAO_ATUALIZAR) Atualizar(en);
                        else Executar(en, acao);
                    }
                    catch (Exception ex) { UltimoErro = ex.GetType().Name + ": " + ex.Message; L("erro na thread de trabalho: " + ex); }
                }
            }
            finally
            {
                if (en != null)
                {
                    if (registrado) { try { en.UnregisterEndpointNotificationCallback(avisos); } catch { } }
                    try { Marshal.ReleaseComObject(en); } catch { }
                }
            }
        }

        // Nome amigavel da saida padrao (eRender, eMultimedia) ou null
        static string NomeSaida(IMMDeviceEnumerator en)
        {
            IMMDevice dev = null; IPropertyStore ps = null;
            PropVariant pv = new PropVariant();
            try
            {
                if (en.GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null) return null;
                if (dev.OpenPropertyStore(0, out ps) != 0 || ps == null) return null;
                PropertyKey k = new PropertyKey(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);
                if (ps.GetValue(ref k, out pv) != 0) return null;
                return pv.vt == 31 ? Marshal.PtrToStringUni(pv.ptr) : null;
            }
            finally
            {
                try { PropVariantClear(ref pv); } catch { }
                if (ps != null) Marshal.ReleaseComObject(ps);
                if (dev != null) Marshal.ReleaseComObject(dev);
            }
        }

        static bool Trata(string nome)
        {
            if (nome == null) return false;
            Func<string, bool> f = FiltroSaida;
            if (f != null) { try { return f(nome); } catch { return false; } }
            return nome.IndexOf("Astro A50", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static string ultimoNomeLogado = "?"; static bool ultimoResultadoLogado;
        static void Atualizar(IMMDeviceEnumerator en)
        {
            ultimaAtualizacao = Environment.TickCount;
            string nome = NomeSaida(en);
            bool trata = Trata(nome);
            saidaA50 = trata;
            if (nome != ultimoNomeLogado || trata != ultimoResultadoLogado)
            {
                ultimoNomeLogado = nome; ultimoResultadoLogado = trata;
                L("saida padrao: " + (nome == null ? "(nao consegui ler)" : "\"" + nome + "\"") + " -> filtro " + (trata ? "CASOU (teclas serao tomadas)" : "nao casou (teclas ficam com o Windows)"));
            }
        }

        static void Executar(IMMDeviceEnumerator en, int acao)
        {
            IMMDevice dev = null; IAudioEndpointVolume vol = null;
            try
            {
                if (en.GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null) return;
                Guid iid = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
                object o;
                if (dev.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) return;   // CLSCTX_ALL
                vol = (IAudioEndpointVolume)o;
                Guid ctx = Contexto;
                bool mudo; float esc;
                vol.GetMute(out mudo);
                vol.GetMasterVolumeLevelScalar(out esc);
                int pct = (int)Math.Round(esc * 100.0);
                if (acao == ACAO_MUDO)
                {
                    mudo = !mudo; vol.SetMute(mudo, ref ctx);
                }
                else
                {
                    int novo = acao == ACAO_SOBE ? (pct / 2 + 1) * 2 : (pct % 2 == 0 ? pct - 2 : pct - 1);
                    if (novo < 0) novo = 0; if (novo > 100) novo = 100;
                    if (novo != pct) { vol.SetMasterVolumeLevelScalar(novo / 100f, ref ctx); pct = novo; }
                    if (acao == ACAO_SOBE && mudo) { mudo = false; vol.SetMute(false, ref ctx); }
                }
                Disparar(pct, mudo);
            }
            finally
            {
                if (vol != null) Marshal.ReleaseComObject(vol);
                if (dev != null) Marshal.ReleaseComObject(dev);
            }
        }

        static void Disparar(int pct, bool mudo)
        {
            Action<int, bool> h = TeclaUsada;
            Control c = ponte;
            if (h == null || c == null) return;
            try { c.BeginInvoke(new MethodInvoker(delegate { try { h(pct, mudo); } catch (Exception ex) { UltimoErro = "handler: " + ex.Message; } })); } catch (Exception ex2) { UltimoErro = "post: " + ex2.Message; }
        }

        // ---------- suspensao / desbloqueio (eventos vem de outra thread: repassa para a da interface) ----------
        static void Repostar()
        {
            Control c = ponte;
            if (c == null) return;
            try { c.BeginInvoke(new MethodInvoker(delegate { Reinstalar(); })); } catch { }
        }
        static void AoMudarEnergia(object s, PowerModeChangedEventArgs e) { if (e.Mode == PowerModes.Resume) Repostar(); }
        static void AoMudarSessao(object s, SessionSwitchEventArgs e) { if (e.Reason == SessionSwitchReason.SessionUnlock || e.Reason == SessionSwitchReason.ConsoleConnect || e.Reason == SessionSwitchReason.RemoteConnect) Repostar(); }

        // ---------- Win32 ----------
        [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }
        [DllImport("user32.dll")] static extern int GetMessage(out MSG m, IntPtr h, uint min, uint max);
        [DllImport("user32.dll")] static extern bool PeekMessage(out MSG m, IntPtr h, uint min, uint max, uint remove);
        [DllImport("user32.dll")] static extern bool TranslateMessage(ref MSG m);
        [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref MSG m);
        [DllImport("user32.dll", SetLastError = true)] static extern bool PostThreadMessage(uint thread, uint msg, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, LowLevelProc proc, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant pv);

        // ---------- Core Audio (COM) ----------
        [StructLayout(LayoutKind.Sequential)]
        struct PropertyKey
        {
            public Guid fmtid; public uint pid;
            public PropertyKey(Guid g, uint p) { fmtid = g; pid = p; }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct PropVariant { public ushort vt, r1, r2, r3; public IntPtr ptr; public IntPtr ptr2; }

        // CoCreateInstance direto (sem classe COM gerenciada): nao conflita com outro arquivo do mesmo processo que declare o mesmo CLSID
        [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, int ctx, ref Guid iid, out IntPtr p);
        static IMMDeviceEnumerator NovoEnumerador()
        {
            Guid clsid = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"), iid = new Guid("A95664D2-9614-4F35-A746-DE8DB63617E6");
            IntPtr p;
            int hr = CoCreateInstance(ref clsid, IntPtr.Zero, 23, ref iid, out p);   // CLSCTX_ALL
            if (hr != 0 || p == IntPtr.Zero) Marshal.ThrowExceptionForHR(hr);
            try { return (IMMDeviceEnumerator)Marshal.GetObjectForIUnknown(p); }
            finally { Marshal.Release(p); }
        }


        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice dev);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice dev);
            [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient c);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient c);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object itf);
            [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore ps);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetState(out int state);
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [PreserveSig] int GetCount(out int n);
            [PreserveSig] int GetAt(int i, out PropertyKey k);
            [PreserveSig] int GetValue(ref PropertyKey k, out PropVariant v);
            [PreserveSig] int SetValue(ref PropertyKey k, ref PropVariant v);
            [PreserveSig] int Commit();
        }

        [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMNotificationClient
        {
            void OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string id, int state);
            void OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string id);
            void OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string id);
            void OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string id);
            void OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string id, PropertyKey key);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IntPtr n);
            [PreserveSig] int UnregisterControlChangeNotify(IntPtr n);
            [PreserveSig] int GetChannelCount(out uint n);
            [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid ctx);
            [PreserveSig] int SetMasterVolumeLevelScalar(float v, ref Guid ctx);
            [PreserveSig] int GetMasterVolumeLevel(out float db);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
            [PreserveSig] int SetChannelVolumeLevel(uint ch, float db, ref Guid ctx);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint ch, float v, ref Guid ctx);
            [PreserveSig] int GetChannelVolumeLevel(uint ch, out float db);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint ch, out float v);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }
    }
}
