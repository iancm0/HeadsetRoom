// Popup "Liquid Glass" do mix Voz/Jogo do Astro A50 Gen 4.
// Vidro: tecnicas da biblioteca backdrop (Kyant0), usada pelo LastWave-Native: refracao de lente nas bordas,
// dispersao cromatica, desfoque leve, vibracao, aro especular; bolinha = lente que amplia o trilho.
// A rodinha e lida pelo ModuloPopups (ctx.Fone.LerMix, ~2x/s); aqui so se anima suavemente ate cada leitura.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HeadsetRoom.Interface
{
    public class VidroOsd : Form
    {
        static readonly StringFormat sfMedida = new StringFormat(StringFormat.GenericTypographic);
        // ---------------- Win32: janela em camadas ----------------
        [StructLayout(LayoutKind.Sequential)] struct PT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] struct SZ { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int l, t, r, b; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref PT pDst, ref SZ size, IntPtr src, ref PT pSrc, int key, ref BLEND blend, int flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
        [DllImport("user32.dll")] static extern bool SystemParametersInfo(int a, int b, ref RECT r, int c);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
        [DllImport("user32.dll")] static extern uint GetDpiForSystem();
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr OpenInputDesktop(uint flags, bool herda, uint acesso);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr d);

        // ---------------- paleta e tipografia ----------------
        static readonly Color cVoz = Color.FromArgb(125, 185, 255);   // azul-ceu
        static readonly Color cJogo = Color.FromArgb(165, 139, 255);  // violeta suave
        static readonly Color cTexto = Color.FromArgb(236, 255, 255, 255);
        static readonly Color cTexto2 = Color.FromArgb(170, 255, 255, 255);

        static readonly Color cVolume = Color.FromArgb(255, 164, 91);  // laranja #FFA45B
        static readonly Color cMudo = Color.FromArgb(255, 176, 184, 196);  // cinza azulado apagado
        static readonly Color cBat50 = Color.FromArgb(255, 209, 102);  // amarelo #FFD166
        static readonly Color cBat20 = Color.FromArgb(255, 107, 107);  // vermelho #FF6B6B
        static readonly Color cBat10 = Color.FromArgb(255, 59, 78);    // vermelho forte #FF3B4E

        const int MODO_VOZJOGO = 0, MODO_VOLUME = 1, MODO_BATERIA = 2;
        int modo = MODO_VOZJOGO, batPct;
        bool mudo;
        DateTime inicioModo = DateTime.MinValue;
        Font fIconeG;

        static VidroOsd inst;
        // Diagnostico (definido pelos modulos): popup exibido, falhas de captura/desenho, com pilha completa.
        public static Action<string> Log;
        static void L(string t) { Action<string> f = Log; if (f != null) { try { f("popup: " + t); } catch { } } }
        int falhasCaptura; DateTime ultimoLogFalha = DateTime.MinValue;
        bool logarPrimeiroQuadro; bool ulwFalhou;
        double s; int PW, PH, M, W, H, winX, winY;
        int[] vidro;
        Bitmap quadro;
        System.Windows.Forms.Timer relogio;
        System.Diagnostics.Stopwatch cron = new System.Diagnostics.Stopwatch();
        double ultimoT;
        bool podeRecapturar, visivel, sujo;
        double alvo = 0.5, pos = 0.5, vel = 0, aparece = 0;
        DateTime ate = DateTime.MinValue;
        int quadros;
        Font fNumero, fRotulo, fIcone;

        // ================= API para o PowerShell =================
        public static void Iniciar()
        {
            if (inst != null) return;
            IntPtr old = Ciente();
            try { inst = new VidroOsd(); IntPtr h = inst.Handle; inst.Preparar(); }
            finally { Restaurar(old); }
        }

        // Chamadas de outra thread (ex.: evento de audio do Windows) sao repassadas com BeginInvoke para a thread da interface.
        // Devolve true se a chamada ja foi tratada aqui (ignorada ou repassada); false = estamos na thread da interface, seguir direto.
        static bool Repassar(MethodInvoker acao)
        {
            VidroOsd i = inst;
            if (i == null || !i.IsHandleCreated) return true;
            if (!i.InvokeRequired) return false;
            try { i.BeginInvoke(acao); } catch { }
            return true;
        }

        // posVisual: 0 = tudo Voz (esquerda), 0.5 = equilibrado, 1 = tudo Jogo (direita)
        public static void MostrarVisual(double posVisual, int ms)
        {
            if (Repassar(delegate { MostrarVisual(posVisual, ms); })) return;
            inst.MostrarModo(MODO_VOZJOGO, Math.Max(0.0, Math.Min(1.0, posVisual)), ms);
        }

        // dadoPos: 0 = tudo Jogo, 0.5 = equilibrado, 1 = tudo Voz
        public static void Mostrar(double dadoPos, int ms) { MostrarVisual(1.0 - dadoPos, ms); }

        // Volume: barra de um lado so, de 0 (mudo) a 1 (100%)
        public static void MostrarVolume(double frac0a1, int ms) { MostrarVolume(frac0a1, false, ms); }

        // Volume do Windows; mudo = icone de mudo, texto "Mudo" e barra apagada (nivel continua visivel)
        public static void MostrarVolume(double frac0a1, bool mudo, int ms)
        {
            if (Repassar(delegate { MostrarVolume(frac0a1, mudo, ms); })) return;
            inst.mudo = mudo;
            inst.MostrarModo(MODO_VOLUME, Math.Max(0.0, Math.Min(1.0, frac0a1)), ms);
        }

        // Aviso rapido de bateria (sem barra, sem interacao)
        public static void MostrarBateria(int pct, int ms)
        {
            if (Repassar(delegate { MostrarBateria(pct, ms); })) return;
            inst.batPct = Math.Max(0, Math.Min(100, pct));
            inst.MostrarModo(MODO_BATERIA, 0, ms);
        }

        public static void SalvarQuadro(string caminho) { if (inst != null && inst.quadro != null) inst.quadro.Save(caminho, ImageFormat.Png); }
        // ================= janela =================
        VidroOsd() { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { CreateParams p = base.CreateParams; p.ExStyle |= 0x80000 | 0x20 | 0x8000000 | 0x80 | 0x8; return p; }
        }
        static IntPtr Ciente() { try { return SetThreadDpiAwarenessContext(new IntPtr(-4)); } catch { return IntPtr.Zero; } }
        static void Restaurar(IntPtr old) { if (old == IntPtr.Zero) return; try { SetThreadDpiAwarenessContext(old); } catch { } }

        static Font NovaFonte(string[] familias, float px)
        {
            foreach (string f in familias)
            {
                try { Font t = new Font(f, px, FontStyle.Regular, GraphicsUnit.Pixel); if (t.Name == f) return t; t.Dispose(); } catch { }
            }
            return new Font("Segoe UI", px, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        void Preparar()
        {
            uint dpi = 96; try { dpi = GetDpiForSystem(); } catch { }
            s = dpi / 96.0;
            PW = (int)(400 * s); PH = (int)(76 * s); M = (int)(26 * s);
            W = PW + 2 * M; H = PH + 2 * M;
            quadro = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
            fNumero = NovaFonte(new string[] { "Inter SemiBold", "Segoe UI Variable Text Semibold", "Segoe UI Semibold" }, (float)(13.5 * s));
            fRotulo = NovaFonte(new string[] { "Inter Medium", "Segoe UI Variable Text", "Segoe UI" }, (float)(12 * s));
            fIcone = NovaFonte(new string[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" }, (float)(15 * s));
            fIconeG = NovaFonte(new string[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" }, (float)(32 * s));
            try { podeRecapturar = SetWindowDisplayAffinity(Handle, 0x11); } catch { podeRecapturar = false; }
            cron.Start();
            relogio = new System.Windows.Forms.Timer(); relogio.Interval = 15; relogio.Tick += Passo; relogio.Start();
        }

        void CalcularPosicao()
        {
            RECT wa = new RECT();
            SystemParametersInfo(0x30, 0, ref wa, 0);
            winX = wa.l + (wa.r - wa.l - W) / 2;
            winY = wa.b - H - (int)(64 * s);
        }

        void MostrarModo(int m, double p, int ms)
        {
            DateTime agora = DateTime.Now;
            if (visivel && m != modo)
            {
                // bateria nao e atropelada por outro popup nos primeiros 1,5 s; depois a troca e direta
                if (modo == MODO_BATERIA && (agora - inicioModo).TotalMilliseconds < 1500) return;
                // troca com o popup ja visivel: igual a uma aparicao nova (pos = alvo = p, sem deslizar do zero), sem refazer o fade
                modo = m; inicioModo = agora;
                pos = p; vel = 0; alvo = p; sujo = true;
                ate = agora.AddMilliseconds(ms);
                return;
            }
            if (m == MODO_BATERIA) inicioModo = agora;   // novo aviso de bateria reinicia a janela de protecao
            alvo = p;
            ate = agora.AddMilliseconds(ms);
            if (visivel) { if (m == MODO_BATERIA) sujo = true; return; }
            IntPtr old = Ciente();
            try
            {
                modo = m; inicioModo = agora;
                pos = p; vel = 0; aparece = 0;
                CalcularPosicao();
                System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                Capturar();
                long msCaptura = sw.ElapsedMilliseconds; sw.Restart();
                visivel = true;
                ultimoT = cron.Elapsed.TotalSeconds;
                Desenhar();
                long msDesenho = sw.ElapsedMilliseconds;
                ShowWindow(Handle, 4);
                SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
                logarPrimeiroQuadro = true;
                RECT r; GetWindowRect(Handle, out r);
                L("exibido (" + (m == MODO_BATERIA ? "bateria " + batPct + "%" : m == MODO_VOLUME ? "volume " + (int)Math.Round(p * 100) + "%" + (mudo ? " mudo" : "") : "mix") + ") em " + r.l + "," + r.t + " tamanho " + (r.r - r.l) + "x" + (r.b - r.t)
                  + "; IsWindowVisible=" + IsWindowVisible(Handle) + "; ms=" + ms + "; captura=" + msCaptura + "ms desenho=" + msDesenho + "ms");
            }
            catch (Exception ex) { visivel = false; try { ShowWindow(Handle, 0); } catch { } L("ERRO ao exibir: " + ex); }
            finally { Restaurar(old); }
        }

        void Passo(object o, EventArgs e)
        {
            if (!visivel) return;
            IntPtr old = Ciente();
            try
            {
                double agora = cron.Elapsed.TotalSeconds;
                double dt = Math.Max(0.001, Math.Min(0.05, agora - ultimoT));
                ultimoT = agora;
                // mola criticamente amortecida e macia: entre uma leitura e outra (~0,5 s) a bolinha desliza sem parar, sem balanco
                double k = 55, c = 2 * Math.Sqrt(k);
                int sub = 4;
                for (int i = 0; i < sub; i++)
                {
                    double h = dt / sub;
                    double a = k * (alvo - pos) - c * vel;
                    vel += a * h; pos += vel * h;
                }
                bool mexendo = Math.Abs(alvo - pos) > 0.0003 || Math.Abs(vel) > 0.002;
                if (!mexendo) { pos = alvo; vel = 0; }

                double alvoAp = DateTime.Now < ate ? 1.0 : 0.0;
                double antes = aparece;
                double taxa = alvoAp > aparece ? 9.0 : 6.0;
                aparece += (alvoAp - aparece) * (1 - Math.Exp(-taxa * dt));
                if (Math.Abs(aparece - alvoAp) < 0.01) aparece = alvoAp;
                if (aparece == 0 && alvoAp == 0) { ShowWindow(Handle, 0); visivel = false; return; }

                quadros++;
                if (podeRecapturar && quadros % 8 == 0) { Capturar(); sujo = true; }
                if (mexendo || sujo || antes != aparece) { Desenhar(); sujo = false; }
                if (logarPrimeiroQuadro && aparece >= 0.99) { logarPrimeiroQuadro = false; RECT r; GetWindowRect(Handle, out r); L("totalmente visivel em " + r.l + "," + r.t + "; IsWindowVisible=" + IsWindowVisible(Handle) + (ulwFalhou ? "; UpdateLayeredWindow FALHOU" : "")); }
            }
            catch (Exception ex) { L("ERRO ao animar: " + ex); }
            finally { Restaurar(old); }
        }

        // ================= fundo de vidro =================
        void Capturar()
        {
            try
            {
                using (Bitmap b = new Bitmap(W, H, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(winX, winY, 0, 0, new Size(W, H));
                    BitmapData d = b.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    int[] bruto = new int[W * H];
                    Marshal.Copy(d.Scan0, bruto, 0, bruto.Length);
                    b.UnlockBits(d);
                    ConstruirVidro(bruto);
                }
                if (falhasCaptura > 0) { L("captura de tela voltou ao normal (" + falhasCaptura + " falha(s) antes)"); falhasCaptura = 0; }
            }
            catch (Exception ex)
            {
                // A captura de tela do Windows pode falhar de vez em quando (ex.: "Identificador invalido" quando a area de trabalho
                // de entrada muda, como na tela do UAC/bloqueio, ou numa troca de modo de video). Nao pode derrubar o popup:
                // fica com o ultimo fundo, ou com um fundo liso escuro, e tenta de novo no proximo ciclo.
                falhasCaptura++;
                if ((DateTime.Now - ultimoLogFalha).TotalSeconds >= 5 || falhasCaptura == 1)
                {
                    ultimoLogFalha = DateTime.Now;
                    string desk;
                    try { IntPtr dk = OpenInputDesktop(0, false, 0x1); if (dk == IntPtr.Zero) desk = "NAO (Win32 " + Marshal.GetLastWin32Error() + ")"; else { desk = "sim"; CloseDesktop(dk); } }
                    catch (Exception) { desk = "?"; }
                    L("captura de tela falhou (falha " + falhasCaptura + "; area de trabalho de entrada acessivel: " + desk + "; usando fundo anterior/liso): " + ex);
                }
                if (vidro == null)
                {
                    int[] liso = new int[W * H];
                    int cinza = unchecked((int)0xFF282C34);
                    for (int i = 0; i < liso.Length; i++) liso[i] = cinza;
                    ConstruirVidro(liso);
                }
            }
        }

        static int Lim(int v, int a, int b) { return v < a ? a : (v > b ? b : v); }
        static double Lim(double v, double a, double b) { return v < a ? a : (v > b ? b : v); }

        static int[] Desfocar(int[] src, int w, int h, int r, int passes)
        {
            int[] a = (int[])src.Clone(), t = new int[src.Length];
            for (int p = 0; p < passes; p++) { Horizontal(a, t, w, h, r); Vertical(t, a, w, h, r); }
            return a;
        }
        static void Horizontal(int[] s, int[] d, int w, int h, int r)
        {
            int win = 2 * r + 1;
            for (int y = 0; y < h; y++)
            {
                int row = y * w, sr = 0, sg = 0, sb = 0;
                for (int i = -r; i <= r; i++) { int c = s[row + Lim(i, 0, w - 1)]; sr += (c >> 16) & 255; sg += (c >> 8) & 255; sb += c & 255; }
                for (int x = 0; x < w; x++)
                {
                    d[row + x] = unchecked((int)0xFF000000) | ((sr / win) << 16) | ((sg / win) << 8) | (sb / win);
                    int co = s[row + Lim(x - r, 0, w - 1)], ci = s[row + Lim(x + r + 1, 0, w - 1)];
                    sr += ((ci >> 16) & 255) - ((co >> 16) & 255); sg += ((ci >> 8) & 255) - ((co >> 8) & 255); sb += (ci & 255) - (co & 255);
                }
            }
        }
        static void Vertical(int[] s, int[] d, int w, int h, int r)
        {
            int win = 2 * r + 1;
            for (int x = 0; x < w; x++)
            {
                int sr = 0, sg = 0, sb = 0;
                for (int i = -r; i <= r; i++) { int c = s[Lim(i, 0, h - 1) * w + x]; sr += (c >> 16) & 255; sg += (c >> 8) & 255; sb += c & 255; }
                for (int y = 0; y < h; y++)
                {
                    d[y * w + x] = unchecked((int)0xFF000000) | ((sr / win) << 16) | ((sg / win) << 8) | (sb / win);
                    int co = s[Lim(y - r, 0, h - 1) * w + x], ci = s[Lim(y + r + 1, 0, h - 1) * w + x];
                    sr += ((ci >> 16) & 255) - ((co >> 16) & 255); sg += ((ci >> 8) & 255) - ((co >> 8) & 255); sb += (ci & 255) - (co & 255);
                }
            }
        }

        double Canal(int[] px, double x, double y, int ch)
        {
            x = Lim(x, 0, W - 1.001); y = Lim(y, 0, H - 1.001);
            int x0 = (int)x, y0 = (int)y; double fx = x - x0, fy = y - y0;
            int sh = 16 - ch * 8;
            double a = (px[y0 * W + x0] >> sh) & 255, b = (px[y0 * W + x0 + 1] >> sh) & 255;
            double c = (px[(y0 + 1) * W + x0] >> sh) & 255, d = (px[(y0 + 1) * W + x0 + 1] >> sh) & 255;
            return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy;
        }

        // retangulo de cantos arredondados: distancia com sinal (negativo = dentro) e normal para fora
        void Forma(double px, double py, double cyOff, out double sdf, out double nx, out double ny)
        {
            double R = 18 * s;
            double cx = W / 2.0, cy = H / 2.0 + cyOff, hw = PW / 2.0, hh = PH / 2.0;
            double dx = px - cx, dy = py - cy;
            double sx = dx < 0 ? -1 : 1, sy = dy < 0 ? -1 : 1;
            double qx = Math.Abs(dx) - (hw - R), qy = Math.Abs(dy) - (hh - R);
            if (qx > 0 && qy > 0)
            {
                double len = Math.Sqrt(qx * qx + qy * qy);
                sdf = len - R; nx = qx / len * sx; ny = qy / len * sy;
            }
            else
            {
                sdf = Math.Max(qx, qy) - R;
                if (qx > qy) { nx = sx; ny = 0; } else { nx = 0; ny = sy; }
            }
        }

        void ConstruirVidro(int[] bruto)
        {
            int[] liso = Desfocar(bruto, W, H, Math.Max(2, (int)(2.5 * s)), 2);
            if (vidro == null) vidro = new int[W * H];
            double banda = 22 * s, forca = 11 * s, aroW = 1.6 * s, sombraBlur = 10 * s;
            double Lx = -0.42, Ly = -0.91;
            double topo = H / 2.0 - PH / 2.0;
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    double sdf, nx, ny; Forma(x + 0.5, y + 0.5, 0, out sdf, out nx, out ny);
                    double sdfS, snx, sny; Forma(x + 0.5, y + 0.5, 6 * s, out sdfS, out snx, out sny);
                    double sa = sdfS <= 0 ? 0.30 : 0.30 * Math.Exp(-(sdfS * sdfS) / (2 * sombraBlur * sombraBlur));
                    double cob = Lim(0.5 - sdf, 0, 1);
                    if (cob <= 0) { vidro[y * W + x] = ((int)(sa * 255)) << 24; continue; }
                    double d = -sdf;
                    double t = Lim(1 - d / banda, 0, 1);
                    double off = forca * t * t;
                    double r = Canal(liso, x + nx * off * 1.15, y + ny * off * 1.15, 0);
                    double g = Canal(liso, x + nx * off, y + ny * off, 1);
                    double b = Canal(liso, x + nx * off * 0.85, y + ny * off * 0.85, 2);
                    double l = 0.299 * r + 0.587 * g + 0.114 * b;
                    r = l + (r - l) * 1.45; g = l + (g - l) * 1.45; b = l + (b - l) * 1.45;
                    r = r * 0.74 + 15 * 0.26; g = g * 0.74 + 18 * 0.26; b = b * 0.74 + 24 * 0.26;
                    double yy = (y - topo) / PH;
                    double veu = yy < 0.45 ? 0.12 * (1 - yy / 0.45) * (1 - yy / 0.45) : 0;
                    double aro = 0;
                    if (d < aroW)
                    {
                        double f = 1 - Math.Max(d, 0) / aroW;
                        double k = nx * Lx + ny * Ly;
                        aro = f * (0.16 + 0.60 * Math.Max(0, k) + 0.22 * Math.Max(0, -k));
                    }
                    double brilho = Lim(veu + aro, 0, 1);
                    r = r + (255 - r) * brilho; g = g + (255 - g) * brilho; b = b + (255 - b) * brilho;
                    double aTot = cob + sa * (1 - cob);
                    int AA = (int)(Lim(aTot, 0, 1) * 255);
                    int RR = (int)(Lim(r, 0, 255) * cob), GG = (int)(Lim(g, 0, 255) * cob), BB = (int)(Lim(b, 0, 255) * cob);
                    vidro[y * W + x] = (AA << 24) | (RR << 16) | (GG << 8) | BB;
                }
            }
        }

        // ================= desenho de cada quadro =================
        static GraphicsPath Capsula(float x, float y, float w, float h)
        {
            GraphicsPath p = new GraphicsPath();
            if (w < h) w = h;
            p.AddArc(x, y, h, h, 90, 180); p.AddArc(x + w - h, y, h, h, 270, 180); p.CloseFigure();
            return p;
        }

        void Texto(Graphics g, string t, Font f, Color c, float x, float y, StringAlignment al)
        {
            StringFormat sf = new StringFormat(StringFormat.GenericTypographic);
            sf.Alignment = al; sf.LineAlignment = StringAlignment.Center; sf.FormatFlags |= StringFormatFlags.NoWrap;
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.DrawString(t, f, sb, x, y + (float)(1 * s), sf);
            using (SolidBrush cb = new SolidBrush(c)) g.DrawString(t, f, cb, x, y, sf);
        }

        // Segoe Fluent Icons: E74F mudo, E992 sem ondas, E993/E994/E995 ondas crescentes
        static string IconeVolume(double f)
        {
            if (f < 0.005) return "";
            if (f < 0.34) return "";
            if (f < 0.67) return "";
            return "";
        }

        // E850..E859 = bateria 0..90%, E83F = cheia
        static string IconeBateria(int pct)
        {
            int i = (int)Math.Round(pct / 10.0, MidpointRounding.AwayFromZero);
            return i >= 10 ? "" : ((char)(0xE850 + i)).ToString();
        }

        static void TextoBateria(int pct, out Color cor, out string linha)
        {
            if (pct <= 10) { cor = cBat10; linha = "Coloque o fone na base"; }
            else if (pct <= 20) { cor = cBat20; linha = "Bateria baixa"; }
            else { cor = cBat50; linha = "Metade da carga"; }
        }

        void DesenharBateria(float S)
        {
            Color cor; string linha;
            TextoBateria(batPct, out cor, out linha);
            string t1 = string.Format("Bateria {0}%", batPct), ic = IconeBateria(batPct);
            float yc = H / 2f, gap = 14 * S;
            using (Graphics g = Graphics.FromImage(quadro))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.CompositingQuality = CompositingQuality.HighQuality; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                StringFormat mf = sfMedida;
                float w1 = g.MeasureString(t1, fNumero, 1000, mf).Width, w2 = g.MeasureString(linha, fRotulo, 1000, mf).Width;
                float wi = 30 * S, wt = Math.Max(w1, w2), x0 = (W - (wi + gap + wt)) / 2f;
                Texto(g, ic, fIconeG, cor, x0 + wi / 2, yc, StringAlignment.Center);
                Texto(g, t1, fNumero, cTexto, x0 + wi + gap, yc - 10 * S, StringAlignment.Near);
                Texto(g, linha, fRotulo, Color.FromArgb(215, cor), x0 + wi + gap, yc + 10 * S, StringAlignment.Near);
            }
            double e = 1 - Math.Pow(1 - aparece, 3);
            Atualizar((byte)(255 * e), winY + (int)((1 - e) * 10 * s));
        }

        void Desenhar()
        {
            Rectangle tudo = new Rectangle(0, 0, W, H);
            BitmapData bd = quadro.LockBits(tudo, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            Marshal.Copy(vidro, 0, bd.Scan0, vidro.Length);
            quadro.UnlockBits(bd);

            float S = (float)s;
            if (modo == MODO_BATERIA) { DesenharBateria(S); return; }
            bool vol = modo == MODO_VOLUME;
            float topo = M, yNum = topo + 23 * S, yBarra = topo + 51 * S;
            float tL = M + 88 * S, tR = W - M - 88 * S, tW = tR - tL, meio = tL + tW / 2;
            if (vol) { tL = M + 104 * S; tR = W - M - 30 * S; tW = tR - tL; }
            double pv = Lim(pos, -0.03, 1.03);
            float kx = tL + tW * (float)pv;
            double esticar = Math.Min(0.18, Math.Abs(vel) * 0.25);
            float rk = 10.5f * S, rx = rk * (float)(1 + esticar), ry = rk * (float)(1 / Math.Sqrt(1 + esticar));

            using (Graphics g = Graphics.FromImage(quadro))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.CompositingQuality = CompositingQuality.HighQuality; g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                // numero central
                double pn = Lim(pos, 0, 1);
                string rot;
                if (vol) rot = mudo ? "Mudo" : string.Format("{0}%", (int)Math.Round(Lim(alvo, 0, 1) * 100));   // numero = valor real (alvo); so a bolinha/barra seguem a mola
                else if (Math.Abs(pn - 0.5) < 0.015) rot = "Equilibrado";
                else if (pn > 0.5) rot = string.Format("Jogo {0}%", (int)Math.Round(pn * 100));
                else rot = string.Format("Voz {0}%", (int)Math.Round((1 - pn) * 100));
                Texto(g, rot, fNumero, cTexto, W / 2f, yNum, StringAlignment.Center);

                // lados: icone + palavra
                if (vol)
                {
                    Texto(g, mudo ? "" : IconeVolume(pn), fIcone, cTexto, M + 22 * S, yBarra, StringAlignment.Center);
                    Texto(g, "Volume", fRotulo, cTexto2, M + 34 * S, yBarra, StringAlignment.Near);
                }
                else
                {
                Texto(g, "", fIcone, cTexto, M + 22 * S, yBarra, StringAlignment.Center);
                Texto(g, "Voz", fRotulo, cTexto2, M + 34 * S, yBarra, StringAlignment.Near);
                Texto(g, "", fIcone, cTexto, W - M - 22 * S, yBarra, StringAlignment.Center);
                Texto(g, "Jogo", fRotulo, cTexto2, W - M - 34 * S, yBarra, StringAlignment.Far);
                }

                // trilho fino
                float th = 4.5f * S;
                using (GraphicsPath tp = Capsula(tL, yBarra - th / 2, tW, th))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(46, 255, 255, 255))) g.FillPath(tb, tp);
                // preenchimento: do branco no centro ate a cor do lado na bolinha
                float ini = Math.Min(kx, meio), fim = Math.Max(kx, meio);
                if (vol) { ini = tL; fim = Math.Min(kx, tR); }
                if (fim - ini > 1.5f)
                {
                    Color cor = vol ? (mudo ? cMudo : cVolume) : (kx < meio ? cVoz : cJogo);
                    int aIni = mudo && vol ? 60 : 150, aFim = mudo && vol ? 110 : 255;
                    PointF pa = new PointF(meio, 0), pb = new PointF(kx < meio ? meio - 0.01f - (meio - kx) : meio + 0.01f + (kx - meio), 0);
                    if (vol) { pa = new PointF(tL, 0); pb = new PointF(Math.Max(kx, tL + 1f), 0); }
                    for (int i = 2; i >= 1; i--)
                        using (GraphicsPath gp = Capsula(ini - i * 2 * S, yBarra - th / 2 - i * 2 * S, fim - ini + i * 4 * S, th + i * 4 * S))
                        using (SolidBrush br = new SolidBrush(Color.FromArgb(16, cor))) g.FillPath(br, gp);
                    using (GraphicsPath fp = Capsula(ini, yBarra - th / 2, fim - ini, th))
                    using (LinearGradientBrush lb = new LinearGradientBrush(pa, pb, Color.FromArgb(aIni, 255, 255, 255), Color.FromArgb(aFim, cor)))
                        g.FillPath(lb, fp);
                }
                if (!vol) using (SolidBrush mb = new SolidBrush(Color.FromArgb(120, 255, 255, 255))) g.FillRectangle(mb, meio - 0.75f * S, yBarra - 6 * S, 1.5f * S, 12 * S);
                // sombra da bolinha
                for (int i = 4; i >= 1; i--)
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(14, 0, 0, 0)))
                        g.FillEllipse(sb, kx - rx - i * S, yBarra - ry + 2.5f * S - i * S, 2 * rx + 2 * i * S, 2 * ry + 2 * i * S);
            }

            // bolinha = lente que amplia o trilho
            BitmapData ld = quadro.LockBits(tudo, ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            int[] buf = new int[W * H];
            Marshal.Copy(ld.Scan0, buf, 0, buf.Length);
            int[] copia = (int[])buf.Clone();
            int x0 = Math.Max(0, (int)(kx - rx - 2)), x1 = Math.Min(W - 2, (int)(kx + rx + 2));
            int y0 = Math.Max(0, (int)(yBarra - ry - 2)), y1 = Math.Min(H - 2, (int)(yBarra + ry + 2));
            double rmin = Math.Min(rx, ry);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    double u = (x + 0.5 - kx) / rx, v = (y + 0.5 - yBarra) / ry;
                    double rr = Math.Sqrt(u * u + v * v);
                    double cob = Lim((1 - rr) * rmin + 0.5, 0, 1);
                    if (cob <= 0) continue;
                    double m = 0.58 + 0.30 * rr * rr;
                    if (rr > 0.74) m += (rr - 0.74) * 1.3;
                    double sx = kx + (x + 0.5 - kx) * m - 0.5, sy = yBarra + (y + 0.5 - yBarra) * m - 0.5;
                    double r = Canal(copia, sx, sy, 0), g = Canal(copia, sx, sy, 1), b = Canal(copia, sx, sy, 2);
                    double haze = 0.20 + (v < 0 ? 0.20 * v * v : 0);
                    double spot = 0.8 * Math.Exp(-((u + 0.3) * (u + 0.3) + (v + 0.48) * (v + 0.48)) / 0.03);
                    double luz = Lim(haze + spot, 0, 1);
                    r = r + (255 - r) * luz; g = g + (255 - g) * luz; b = b + (255 - b) * luz;
                    if (v > 0.45) { double sh = 1 - 0.18 * (v - 0.45) / 0.55; r *= sh; g *= sh; b *= sh; }
                    int o = copia[y * W + x];
                    double oa = (o >> 24) & 255, or_ = (o >> 16) & 255, og = (o >> 8) & 255, ob = o & 255;
                    double A = oa + (255 - oa) * cob;
                    double R2 = or_ * (1 - cob) + r * cob, G2 = og * (1 - cob) + g * cob, B2 = ob * (1 - cob) + b * cob;
                    buf[y * W + x] = ((int)Lim(A, 0, 255) << 24) | ((int)Lim(R2, 0, 255) << 16) | ((int)Lim(G2, 0, 255) << 8) | (int)Lim(B2, 0, 255);
                }
            Marshal.Copy(buf, 0, ld.Scan0, buf.Length);
            quadro.UnlockBits(ld);

            using (Graphics g = Graphics.FromImage(quadro))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                RectangleF el = new RectangleF(kx - rx, yBarra - ry, 2 * rx, 2 * ry);
                using (LinearGradientBrush ab = new LinearGradientBrush(el, Color.FromArgb(240, 255, 255, 255), Color.FromArgb(50, 255, 255, 255), LinearGradientMode.Vertical))
                using (Pen aro = new Pen(ab, 1.1f * S)) g.DrawEllipse(aro, el);
                using (Pen fora = new Pen(Color.FromArgb(45, 0, 0, 0), 0.8f * S)) g.DrawEllipse(fora, kx - rx - 0.8f * S, yBarra - ry - 0.8f * S, 2 * rx + 1.6f * S, 2 * ry + 1.6f * S);
            }

            double e = 1 - Math.Pow(1 - aparece, 3);
            Atualizar((byte)(255 * e), winY + (int)((1 - e) * 10 * s));
        }

        void Atualizar(byte alpha, int y)
        {
            IntPtr tela = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(tela);
            IntPtr hb = quadro.GetHbitmap(Color.FromArgb(0)), antes = SelectObject(mem, hb);
            SZ sz; sz.cx = W; sz.cy = H; PT src; src.x = 0; src.y = 0; PT dst; dst.x = winX; dst.y = y;
            BLEND bl; bl.Op = 0; bl.Flags = 0; bl.Alpha = alpha; bl.Format = 1;
            bool okU = UpdateLayeredWindow(Handle, tela, ref dst, ref sz, mem, ref src, 0, ref bl, 2);
            if (!okU && !ulwFalhou) { ulwFalhou = true; L("UpdateLayeredWindow falhou (Win32 " + Marshal.GetLastWin32Error() + ")"); }
            SelectObject(mem, antes); DeleteObject(hb); DeleteDC(mem); ReleaseDC(IntPtr.Zero, tela);
        }
    }

    // Logica "uma vez por nivel a cada descarga". Sem relogio nem janela; so estado em memoria.
    public static class AvisoBateria
    {
        static int[] niveis = new int[] { 50, 20, 10 };
        static bool[] avisado = new bool[3];
        const int Histerese = 5;

        public static void Configurar(int[] n)
        {
            if (n == null || n.Length == 0) return;
            niveis = Array.FindAll(n, x => x > 0 && x <= 100);
            if (niveis.Length == 0) niveis = new int[] { 50, 20, 10 };
            Array.Sort(niveis); Array.Reverse(niveis);   // maior -> menor
            avisado = new bool[niveis.Length];
        }


        // HeadsetRoom: igual a Checar, mas SO CONSULTA (nao marca nada como avisado). Serve para o filtro de leitura
        // suspeita saber se esta leitura dispararia um aviso antes de ela ser confirmada.
        public static int Pendente(int pct, bool carregando)
        {
            if (pct < 0 || carregando) return 0;
            int menor = 0;
            for (int i = 0; i < niveis.Length; i++)
                if (pct <= niveis[i] && !(pct >= niveis[i] + Histerese) && !avisado[i]) menor = niveis[i];
            return menor;
        }

        // devolve o nivel a avisar agora (ex.: 50, 20, 10) ou 0
        public static int Checar(int pct, bool carregando)
        {
            if (pct < 0) return 0;                       // fone desligado: nao faz nada
            if (carregando) { for (int i = 0; i < avisado.Length; i++) avisado[i] = false; return 0; }
            int menor = 0;
            for (int i = 0; i < niveis.Length; i++)
            {
                if (pct >= niveis[i] + Histerese) avisado[i] = false;   // subiu 5 pontos acima: rearma
                else if (pct <= niveis[i] && !avisado[i]) { avisado[i] = true; menor = niveis[i]; }   // niveis em ordem decrescente: fica o mais baixo
            }
            return menor;
        }
    }

}
