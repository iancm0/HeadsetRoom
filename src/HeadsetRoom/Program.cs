// HeadsetRoom - controle nao oficial para fones na bandeja do Windows (compativel com Astro A50 Gen 4).
// Projeto pessoal, open source (MIT). Sem vinculo com Logitech/ASTRO.
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace HeadsetRoom
{
    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static int Main(string[] args)
        {
            if (args == null) args = new string[0];

            // DPI: igual ao app original (sem manifesto): o proprio processo se declara "ciente por monitor v2"
            // antes de criar qualquer janela; se o Windows nao aceitar, cai para o DPI do sistema.
            bool dpiOk = false;
            try { dpiOk = SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch (Exception) { }
            if (!dpiOk) { try { SetProcessDPIAware(); } catch (Exception) { } }

            bool novo;
            Mutex mtx = new Mutex(true, @"Local\HeadsetRoom", out novo);
            if (!novo) { mtx.Dispose(); return 2; }   // ja existe uma copia rodando

            try { return Aplicativo.Executar(args); }
            finally
            {
                try { mtx.ReleaseMutex(); } catch (Exception) { }
                mtx.Dispose();
            }
        }
    }
}
