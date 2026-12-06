// Tela do painel do Astro A50 Gen 4 (usa painel-ui.cs e o driver driver-a50gen4.cs).
// Namespace HeadsetRoom.Modelos.A50Gen4.
// Porta as funcoes do app web "A50 Control" (demoriaan, licenca MIT): equalizador, microfone, mix, base, sobre.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using HeadsetRoom.Interface;

namespace HeadsetRoom.Modelos.A50Gen4
{
    // ===================================================================
    // Grafico do equalizador (porte de eq-graph.js e eq-math.js do A50 Control)
    // ===================================================================
    public class EqGrafico : ControleBase
    {
        public static readonly Color[] CoresBanda = new Color[] {
            Color.FromArgb(244, 176, 74), Color.FromArgb(233, 207, 106), Color.FromArgb(168, 208, 141),
            Color.FromArgb(108, 199, 193), Color.FromArgb(122, 167, 236) };
        const double FLo = 20, FHi = 20000, FaixaDb = 15;
        public const int GanhoMin = -12, GanhoMax = 12, FreqMin = 80, FreqMax = 15000;
        public const double LargMin = 0.1, LargMax = 3.0;

        public EqBanda[] Bandas = new EqBanda[0];
        public int Selecionada = 0;
        public event Action<int> BandaMudando;
        public event Action<int> BandaConfirmada;
        public event Action<int> BandaSelecionada;

        int hoverIdx = -1, arrasto = -1;
        bool pendente; int pendenteIdx;
        System.Windows.Forms.Timer espera;
        static double[] pontosF;

        public EqGrafico()
        {
            espera = new System.Windows.Forms.Timer(); espera.Interval = 300; espera.Tick += delegate { espera.Stop(); Confirmar(); };
            if (pontosF == null)
            {
                int n = 240; pontosF = new double[n];
                double passo = Math.Log(FHi / FLo) / (n - 1);
                for (int i = 0; i < n; i++) pontosF[i] = FLo * Math.Exp(i * passo);
            }
        }

        public static EqBanda[] Copiar(EqBanda[] o)
        {
            EqBanda[] r = new EqBanda[o.Length];
            for (int i = 0; i < o.Length; i++) { EqBanda b = new EqBanda(); b.GanhoDb = o[i].GanhoDb; b.FreqHz = o[i].FreqHz; b.Largura = o[i].Largura; r[i] = b; }
            return r;
        }
        public void DefinirBandas(EqBanda[] b) { if (arrasto >= 0) return; Bandas = Copiar(b); if (Selecionada >= Bandas.Length) Selecionada = 0; Invalidate(); }

        // ---------- geometria ----------
        RectangleF Area() { float l = Tema.Pxf(44), r = Tema.Pxf(18), t = Tema.Pxf(16), b = Tema.Pxf(30); return new RectangleF(l, t, Math.Max(1, Width - l - r), Math.Max(1, Height - t - b)); }
        float X(double f) { RectangleF a = Area(); return a.X + (float)(Math.Log(f / FLo) / Math.Log(FHi / FLo)) * a.Width; }
        float Y(double db) { RectangleF a = Area(); db = Math.Max(-FaixaDb, Math.Min(FaixaDb, db)); return a.Y + (float)((FaixaDb - db) / (2 * FaixaDb)) * a.Height; }
        double FreqEm(float px) { RectangleF a = Area(); return FLo * Math.Pow(FHi / FLo, (px - a.X) / a.Width); }
        double DbEm(float py) { RectangleF a = Area(); return FaixaDb - ((py - a.Y) / a.Height) * 2 * FaixaDb; }
        static bool Picos(int i) { return i >= 1 && i <= 3; }

        int Achar(float px, float py)
        {
            int melhor = -1; double dist = Math.Pow(Tema.Pxf(20), 2);
            for (int i = 0; i < Bandas.Length; i++)
            {
                double dx = X(Bandas[i].FreqHz) - px, dy = Y(Bandas[i].GanhoDb) - py, d = dx * dx + dy * dy;
                if (d <= dist) { melhor = i; dist = d; }
            }
            return melhor;
        }

        // ---------- entrada ----------
        void Agendar(int i) { pendente = true; pendenteIdx = i; espera.Stop(); espera.Start(); }
        void Confirmar()
        {
            if (!pendente) return;
            pendente = false;
            if (BandaConfirmada != null) BandaConfirmada(pendenteIdx);
        }
        void Selecionar(int i)
        {
            if (i == Selecionada) return;
            Selecionada = i; Invalidate();
            if (BandaSelecionada != null) BandaSelecionada(i);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e); Focus();
            if (e.Button != MouseButtons.Left) return;
            int i = Achar(e.X, e.Y);
            if (i < 0) return;
            arrasto = i; Capture = true; espera.Stop(); Selecionar(i); Invalidate();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (arrasto < 0)
            {
                int h = Achar(e.X, e.Y);
                if (h != hoverIdx) { hoverIdx = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
                return;
            }
            EqBanda b = Bandas[arrasto];
            int g = (int)Math.Round(Math.Max(GanhoMin, Math.Min(GanhoMax, DbEm(e.Y))));
            int f = (int)Math.Round(Math.Max(FreqMin, Math.Min(FreqMax, FreqEm(e.X))));
            if (g != b.GanhoDb || f != b.FreqHz)
            {
                b.GanhoDb = g; b.FreqHz = f; Invalidate();
                if (BandaMudando != null) BandaMudando(arrasto);
            }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (arrasto < 0) return;
            int i = arrasto; arrasto = -1; Capture = false; Invalidate();
            pendente = true; pendenteIdx = i; espera.Stop(); Confirmar();
        }
        protected override void OnMouseLeave(EventArgs e) { if (arrasto < 0 && hoverIdx != -1) { hoverIdx = -1; Cursor = Cursors.Default; } base.OnMouseLeave(e); }

        public override void RodaDoMouse(int delta)
        {
            int i = hoverIdx;
            if (i < 0 || !Picos(i) || i >= Bandas.Length) return;
            int passos = delta / 120; if (passos == 0) passos = delta > 0 ? 1 : -1;
            MudarLargura(i, passos * 0.1);
        }
        void MudarLargura(int i, double d)
        {
            EqBanda b = Bandas[i];
            double w = Math.Round(Math.Max(LargMin, Math.Min(LargMax, b.Largura + d)) * 10) / 10.0;
            if (w == b.Largura) return;
            b.Largura = w; Invalidate();
            if (BandaMudando != null) BandaMudando(i);
            Agendar(i);
        }
        protected override bool IsInputKey(Keys k)
        {
            Keys t = k & Keys.KeyCode;
            if (t == Keys.Left || t == Keys.Right || t == Keys.Up || t == Keys.Down || t == Keys.PageUp || t == Keys.PageDown) return true;
            return base.IsInputKey(k);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Bandas.Length == 0) return;
            int i = Selecionada; EqBanda b = Bandas[i]; bool shift = e.Shift;
            switch (e.KeyCode)
            {
                case Keys.Left:
                case Keys.Right:
                    if (!shift) { Selecionar(Math.Max(0, Math.Min(Bandas.Length - 1, i + (e.KeyCode == Keys.Left ? -1 : 1)))); }
                    else
                    {
                        double fator = e.KeyCode == Keys.Left ? 0.96 : 1.04;
                        int f = (int)Math.Round(Math.Max(FreqMin, Math.Min(FreqMax, b.FreqHz * fator)));
                        if (f == b.FreqHz) f += e.KeyCode == Keys.Left ? -1 : 1;
                        f = Math.Max(FreqMin, Math.Min(FreqMax, f));
                        if (f != b.FreqHz) { b.FreqHz = f; Invalidate(); if (BandaMudando != null) BandaMudando(i); Agendar(i); }
                    }
                    e.Handled = true; break;
                case Keys.Up:
                case Keys.Down:
                    {
                        int g = Math.Max(GanhoMin, Math.Min(GanhoMax, b.GanhoDb + (e.KeyCode == Keys.Up ? 1 : -1)));
                        if (g != b.GanhoDb) { b.GanhoDb = g; Invalidate(); if (BandaMudando != null) BandaMudando(i); Agendar(i); }
                        e.Handled = true; break;
                    }
                case Keys.PageUp: if (Picos(i)) MudarLargura(i, 0.1); e.Handled = true; break;
                case Keys.PageDown: if (Picos(i)) MudarLargura(i, -0.1); e.Handled = true; break;
            }
        }
        protected override void Dispose(bool d) { if (d && espera != null) espera.Dispose(); base.Dispose(d); }

        // ---------- matematica (aproximacao: filtros RBJ; o desenho exato do firmware nao e conhecido) ----------
        static double[] Coef(int tipo, EqBanda b)
        {
            const double fs = 48000.0;
            double a = Math.Pow(10, b.GanhoDb / 40.0);
            double w0 = 2 * Math.PI * Math.Min((double)b.FreqHz, fs * 0.45) / fs;
            double cw = Math.Cos(w0), sw = Math.Sin(w0);
            if (tipo == 1)
            {
                double bw = Math.Max(b.Largura, 0.05);
                double alpha = sw * Math.Sinh((Math.Log(2) / 2) * bw * (w0 / sw));
                return new double[] { 1 + alpha * a, -2 * cw, 1 - alpha * a, 1 + alpha / a, -2 * cw, 1 - alpha / a };
            }
            double sa = 2 * Math.Sqrt(a) * ((sw / 2) * Math.Sqrt(2));
            if (tipo == 0)
                return new double[] { a * ((a + 1) - (a - 1) * cw + sa), 2 * a * ((a - 1) - (a + 1) * cw), a * ((a + 1) - (a - 1) * cw - sa),
                    (a + 1) + (a - 1) * cw + sa, -2 * ((a - 1) + (a + 1) * cw), (a + 1) + (a - 1) * cw - sa };
            return new double[] { a * ((a + 1) + (a - 1) * cw + sa), -2 * a * ((a - 1) + (a + 1) * cw), a * ((a + 1) + (a - 1) * cw - sa),
                (a + 1) - (a - 1) * cw + sa, 2 * ((a - 1) - (a + 1) * cw), (a + 1) - (a - 1) * cw - sa };
        }

        public static double[] RespostaDb(EqBanda[] bandas, double[] freqs)
        {
            List<double[]> filtros = new List<double[]>();
            for (int i = 0; i < bandas.Length; i++)
                if (bandas[i].GanhoDb != 0) filtros.Add(Coef(i == 0 ? 0 : (i == bandas.Length - 1 ? 2 : 1), bandas[i]));
            double[] r = new double[freqs.Length];
            for (int k = 0; k < freqs.Length; k++)
            {
                double w = 2 * Math.PI * freqs[k] / 48000.0;
                double c1 = Math.Cos(w), s1 = -Math.Sin(w), c2 = Math.Cos(2 * w), s2 = -Math.Sin(2 * w);
                double total = 0;
                foreach (double[] c in filtros)
                {
                    double nr = c[0] + c[1] * c1 + c[2] * c2, ni = c[1] * s1 + c[2] * s2;
                    double dr = c[3] + c[4] * c1 + c[5] * c2, di = c[4] * s1 + c[5] * s2;
                    total += 10 * Math.Log10(Math.Max((nr * nr + ni * ni) / (dr * dr + di * di), 1e-18));
                }
                r[k] = total;
            }
            return r;
        }

        // ---------- desenho ----------
        static string FmtF(double f) { return f >= 1000 ? (f / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + "k" : ((int)f).ToString(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; Tema.Qualidade(g);
            RectangleF tudo = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath p = Tema.Retangulo(tudo, Tema.Pxf(14)))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(46, 0, 0, 0))) g.FillPath(b, p);
                using (Pen pen = new Pen(Tema.BordaCartao, 1f)) g.DrawPath(pen, p);
            }
            RectangleF a = Area();
            Font fp = Tema.Fonte("medio", 11);
            double[] grade = new double[] { 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000 };
            foreach (double f in grade)
            {
                float px = (float)Math.Round(X(f)) + 0.5f;
                using (Pen pen = new Pen(Color.FromArgb(20, 255, 255, 255), 1f)) g.DrawLine(pen, px, a.Y, px, a.Bottom);
                Tema.Escrever(g, FmtF(f), fp, Tema.Texto3, new RectangleF(px - 24, a.Bottom + 4, 48, Tema.Pxf(18)), StringAlignment.Center, StringAlignment.Near, true);
            }
            int[] dbs = new int[] { -12, -6, 0, 6, 12 };
            foreach (int db in dbs)
            {
                float py = (float)Math.Round(Y(db)) + 0.5f;
                using (Pen pen = new Pen(Color.FromArgb(db == 0 ? 70 : 20, 255, 255, 255), 1f)) g.DrawLine(pen, a.X, py, a.Right, py);
                string t = db > 0 ? "+" + db : (db < 0 ? "−" + (-db) : "0");
                Tema.Escrever(g, t, fp, Tema.Texto3, new RectangleF(0, py - Tema.Pxf(9), a.X - Tema.Pxf(7), Tema.Pxf(18)), StringAlignment.Far, StringAlignment.Center, true);
            }
            if (Bandas.Length == 0) return;

            GraphicsState st = g.Save();
            g.SetClip(new RectangleF(a.X - 1, a.Y - 1, a.Width + 2, a.Height + 2));
            for (int i = 0; i < Bandas.Length; i++)
            {
                if (!Picos(i) || !(i == Selecionada || i == hoverIdx || i == arrasto)) continue;
                double meia = Bandas[i].Largura / 2;
                float xa = X(Bandas[i].FreqHz / Math.Pow(2, meia)), xb = X(Bandas[i].FreqHz * Math.Pow(2, meia));
                using (SolidBrush b = new SolidBrush(Color.FromArgb(22, CoresBanda[i]))) g.FillRectangle(b, xa, a.Y, xb - xa, a.Height);
            }
            double[] db2 = RespostaDb(Bandas, pontosF);
            PointF[] pts = new PointF[pontosF.Length];
            for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(X(pontosF[i]), Y(db2[i]));
            float zero = Y(0);
            PointF[] area = new PointF[pts.Length + 2];
            area[0] = new PointF(pts[0].X, zero);
            Array.Copy(pts, 0, area, 1, pts.Length);
            area[area.Length - 1] = new PointF(pts[pts.Length - 1].X, zero);
            using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(a.X, a.Y, a.Width, a.Height), Color.FromArgb(70, Tema.Voz), Color.FromArgb(70, Tema.Voz), LinearGradientMode.Vertical))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new Color[] { Color.FromArgb(72, Tema.Voz), Color.FromArgb(10, Tema.Voz), Color.FromArgb(72, Tema.Voz) };
                cb.Positions = new float[] { 0f, 0.5f, 1f };
                lb.InterpolationColors = cb;
                g.FillPolygon(lb, area);
            }
            using (Pen brilho = new Pen(Color.FromArgb(55, Tema.Voz), Tema.Pxf(7))) { brilho.LineJoin = LineJoin.Round; g.DrawLines(brilho, pts); }
            using (Pen linha = new Pen(Tema.Voz, Tema.Pxf(2.5))) { linha.LineJoin = LineJoin.Round; g.DrawLines(linha, pts); }
            g.Restore(st);

            Font fn = Tema.Fonte("semi", 12);
            for (int i = 0; i < Bandas.Length; i++)
            {
                float px = X(Bandas[i].FreqHz), py = Y(Bandas[i].GanhoDb);
                bool ativo = i == Selecionada || i == hoverIdx || i == arrasto;
                float r = Tema.Pxf(10) + (i == Selecionada ? Tema.Pxf(2) : 0);
                if (ativo)
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(60, CoresBanda[i]))) g.FillEllipse(b, px - r - Tema.Pxf(5), py - r - Tema.Pxf(5), 2 * (r + Tema.Pxf(5)), 2 * (r + Tema.Pxf(5)));
                using (SolidBrush b = new SolidBrush(CoresBanda[i])) g.FillEllipse(b, px - r, py - r, 2 * r, 2 * r);
                using (Pen pen = new Pen(Color.FromArgb(150, 255, 255, 255), 1f)) g.DrawEllipse(pen, px - r, py - r, 2 * r, 2 * r);
                Tema.Escrever(g, (i + 1).ToString(), fn, Color.FromArgb(28, 33, 48), new RectangleF(px - r, py - r, 2 * r, 2 * r), StringAlignment.Center, StringAlignment.Center, true);
                if (i == Selecionada && Focused && focoTeclado)
                    using (Pen pf = new Pen(Color.FromArgb(220, 255, 255, 255), Tema.Pxf(1.5))) g.DrawEllipse(pf, px - r - Tema.Pxf(4), py - r - Tema.Pxf(4), 2 * (r + Tema.Pxf(4)), 2 * (r + Tema.Pxf(4)));
            }
        }
    }

    // ===================================================================
    // Fila de trabalho: um unico fio executa tudo na ordem (leituras e escritas no fone)
    // ===================================================================
    class FilaTrabalho
    {
        readonly Queue<Action> fila = new Queue<Action>();
        readonly object trava = new object();
        Thread fio; bool fim;
        public FilaTrabalho()
        {
            fio = new Thread(Rodar); fio.IsBackground = true; fio.Name = "painel-a50-fila"; fio.Start();
        }
        public void Enfileirar(Action a) { lock (trava) { fila.Enqueue(a); Monitor.Pulse(trava); } }
        public void Parar() { lock (trava) { fim = true; Monitor.Pulse(trava); } }
        void Rodar()
        {
            while (true)
            {
                Action a;
                lock (trava)
                {
                    while (fila.Count == 0 && !fim) Monitor.Wait(trava);
                    if (fim && fila.Count == 0) return;
                    a = fila.Dequeue();
                }
                try { a(); } catch { }
            }
        }
    }

    // ===================================================================
    // Tela do A50 Gen 4
    // ===================================================================
    public class PainelA50Gen4 : PainelJanela
    {
        // ---- dados fixos ----
        static readonly string[] NomesBanda = { "graves", "médio-graves", "médios", "médio-agudos", "agudos" };
        static readonly string[] NomesFiltro = { "Transmissão", "Noturno", "Casa", "Torneio" };
        static readonly string[] DescFiltro = {
            "O mais leve e natural. Deixa passar o barulho do ambiente; bom para lugar silencioso.",
            "Filtro bem leve para falar baixo, ideal para jogar de madrugada.",
            "Padrão de fábrica. Tira a maior parte do barulho de fundo de uma casa comum.",
            "O mais forte, para lugar barulhento. Fica menos natural e também corta o retorno da sua voz." };
        static readonly string[] NomesEqMic = { "Brilhante", "Arejado", "Quente" };
        static readonly string[] DescEqMic = { "Voz mais clara, com mais brilho.", "Voz aberta e leve.", "Voz mais cheia e macia." };
        static readonly int[] MinutosAuto = { 10, 15, 20, 25, 30 };

        class Fabrica { public string Nome; public int[] Ganhos; public int[] Freqs; public double[] Larg; public Fabrica(string n, int[] g, int[] f, double[] l) { Nome = n; Ganhos = g; Freqs = f; Larg = l; } }
        static readonly Fabrica[] Fabricas = new Fabrica[] {
            new Fabrica("ASTRO", new int[] { 5, -2, -1, 7, 1 }, new int[] { 95, 406, 783, 3901, 6339 }, new double[] { 2.0, 2.0, 0.5 }),
            new Fabrica("STUDIO", new int[] { 0, 0, 0, 5, 7 }, new int[] { 95, 419, 783, 3499, 6100 }, new double[] { 1.0, 2.0, 1.0 }),
            new Fabrica("TOURNAMENT", new int[] { 6, -5, 0, 7, 7 }, new int[] { 90, 406, 783, 4001, 7001 }, new double[] { 2.0, 2.0, 2.0 }),
            new Fabrica("BALANCED", new int[] { 2, -3, 4, 3, 5 }, new int[] { 95, 298, 1000, 2600, 6498 }, new double[] { 2.0, 2.0, 2.0 }),
            new Fabrica("MEDIA", new int[] { 0, -3, 0, 2, 4 }, new int[] { 95, 406, 783, 3901, 6339 }, new double[] { 2.0, 2.0, 1.7 }),
            new Fabrica("NATURAL BASS", new int[] { 0, 0, 0, 0, 0 }, new int[] { 95, 271, 783, 2203, 6339 }, new double[] { 2.0, 2.0, 2.0 }),
            new Fabrica("MOD KIT", new int[] { -4, -2, -3, 7, 7 }, new int[] { 95, 419, 600, 3499, 6100 }, new double[] { 1.0, 1.0, 1.6 }) };

        static PainelA50Gen4 inst;
        readonly DonoA50 dono;
        readonly FilaTrabalho fila = new FilaTrabalho();
        readonly List<Action> layouts = new List<Action>();
        EstadoA50 est;
        bool sujo, lendoPoll, salvando, semBase;
        System.Windows.Forms.Timer relogio;
        EventHandler aoMudarConexao;

        // rodape e estrutura
        Abas abas;
        Pagina[] paginas = new Pagina[5];
        Pagina telaSemBase;
        Rotulo lblSemBaseTitulo, lblSemBaseTexto;
        Botao btnTentar, btnSalvar, btnDesfazer;
        Rotulo lblConexao, lblSujo;

        // equalizador
        Seletor segPreset; CampoTexto campoNome; EqGrafico grafico; Rotulo lblBanda, lblDica, lblFabrica;
        Botao btnImportar, btnExportar; Botao[] btnsFabrica = new Botao[7];
        // microfone
        Deslizador slMic, slSide; Seletor segRuido, segEqMic; Rotulo lblRuido, lblEqMic;
        // mix
        Deslizador slBalanco, slAoVivo; Deslizador[] slStream = new Deslizador[4];
        // base
        Deslizador slBrilho, slAlerta; Seletor segAuto;
        // sobre
        Deslizador barBateria; Rotulo vNaBase, vLigado, vFwBase, vFwFone, vInfo, vBatTxt;

        // ---------- abrir ----------
        public static PainelA50Gen4 Criar(DonoA50 dono)
        {
            PainelJanela.IniciarCienteDeDpi();
            PainelA50Gen4 p = new PainelA50Gen4(dono);
            IntPtr h = p.Handle;   // forca a criacao da janela ja com a escala certa
            return p;
        }

        // Mostra uma unica janela; se ja estiver aberta, traz para frente. Chamar da thread que tem o laco de mensagens.
        public static void Abrir(DonoA50 dono)
        {
            if (inst != null && !inst.IsDisposed)
            {
                if (inst.InvokeRequired) inst.BeginInvoke(new Action(inst.TrazParaFrente)); else inst.TrazParaFrente();
                return;
            }
            inst = Criar(dono);
            inst.Show();
            inst.TrazParaFrente();
        }

        public void TrazParaFrente()
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Show(); Activate(); BringToFront();
            bool t = TopMost; TopMost = true; TopMost = t;
        }

        public PainelA50Gen4(DonoA50 dono)
        {
            this.dono = dono;
            TituloJanela = "Painel do Astro A50 Gen 4";
            Text = TituloJanela;
            Construir();
            Organizar();
            aoMudarConexao = delegate { NaTela(AtualizarConexao); };
            dono.ConexaoMudou += aoMudarConexao;
            relogio = new System.Windows.Forms.Timer(); relogio.Interval = 1000; relogio.Tick += Pulso; relogio.Start();
            Shown += delegate { Iniciar(); };
            FormClosed += delegate
            {
                relogio.Stop(); relogio.Dispose();
                try { dono.ConexaoMudou -= aoMudarConexao; } catch { }
                fila.Parar();
                if (inst == this) inst = null;
            };
        }

        // ---------- utilidades de layout (tudo em px de projeto; escala por DPI) ----------
        static void Pos(Control c, double x, double y, double w, double h) { c.SetBounds(Tema.Px(x), Tema.Px(y), Tema.Px(w), Tema.Px(h)); }
        void Fixo(Control c, double x, double y, double w, double h) { Pos(c, x, y, w, h); layouts.Add(delegate { Pos(c, x, y, w, h); }); }
        T Adicionar<T>(Control pai, T c) where T : Control { pai.Controls.Add(c); return c; }

        Rotulo NovoRotulo(Control pai, string tipo, double tam, Color cor, string texto, bool uma)
        {
            Rotulo r = new Rotulo(); r.Tipo = tipo; r.Tam = tam; r.Cor = cor; r.Conteudo = texto; r.UmaLinha = uma;
            pai.Controls.Add(r); return r;
        }
        Cartao NovoCartao(Control pai, string titulo, string icone, double x, double y, double w, double h)
        {
            Cartao c = new Cartao(); c.Titulo = titulo; c.Icone = icone; pai.Controls.Add(c); Fixo(c, x, y, w, h); return c;
        }
        // linha: nome + explicacao a esquerda, controle a direita
        void Linha(Cartao c, double y, double largCartao, string nome, string desc, Deslizador d)
        {
            Rotulo n = NovoRotulo(c, "semi", 13.5, Tema.Texto, nome, true); Fixo(n, 16, y, 240, 20);
            Rotulo t = NovoRotulo(c, "medio", 12, Tema.Texto2, desc, false); Fixo(t, 16, y + 20, 250, 32);
            c.Controls.Add(d); Fixo(d, 276, y + 4, largCartao - 276 - 12, 34);
        }
        Deslizador NovoSlider(int min, int max, Func<int, string> fmt)
        {
            Deslizador d = new Deslizador(); d.Minimo = min; d.Maximo = max; d.Formato = fmt; d.LarguraValor = 52; return d;
        }
        static string Pct(int v) { return v + "%"; }
        static string TextoBalanco(int v)
        {
            double pn = v / 255.0;
            if (Math.Abs(pn - 0.5) < 0.015) return "Equilibrado";
            return pn > 0.5 ? "Jogo " + (int)Math.Round(pn * 100) + "%" : "Voz " + (int)Math.Round((1 - pn) * 100) + "%";
        }
        static string FmtFreq(int f) { return f >= 1000 ? (f / 1000.0).ToString("0.#", new CultureInfo("pt-BR")) + " kHz" : f + " Hz"; }

        // ---------- construcao ----------
        void Construir()
        {
            // abas laterais
            abas = new Abas();
            abas.Adicionar("", "Equalizador");   // controles
            abas.Adicionar("", "Microfone");
            abas.Adicionar("", "Mix");
            abas.Adicionar("", "Base");
            abas.Adicionar("", "Sobre");
            Controls.Add(abas); Fixo(abas, 14, 54, 164, 5 * 48);
            abas.IndiceMudou += delegate { MostrarAba(abas.Indice); };

            for (int i = 0; i < 5; i++)
            {
                paginas[i] = new Pagina(); Controls.Add(paginas[i]); Fixo(paginas[i], 194, 54, 676, 478);
            }
            ConstruirEqualizador(paginas[0]);
            ConstruirMicrofone(paginas[1]);
            ConstruirMix(paginas[2]);
            ConstruirBase(paginas[3]);
            ConstruirSobre(paginas[4]);

            // tela de base nao encontrada
            telaSemBase = new Pagina(); Controls.Add(telaSemBase); Fixo(telaSemBase, 194, 54, 676, 478);
            lblSemBaseTitulo = NovoRotulo(telaSemBase, "semi", 22, Tema.Texto, "Não encontrei a base do fone", true);
            lblSemBaseTitulo.Alinha = StringAlignment.Center; Fixo(lblSemBaseTitulo, 40, 130, 596, 36);
            lblSemBaseTexto = NovoRotulo(telaSemBase, "medio", 14, Tema.Texto2, "", false);
            lblSemBaseTexto.Alinha = StringAlignment.Center; Fixo(lblSemBaseTexto, 90, 176, 496, 90);
            btnTentar = new Botao(); btnTentar.Rotulo = "Tentar de novo"; btnTentar.Primario = true; btnTentar.Icone = "";
            telaSemBase.Controls.Add(btnTentar); Fixo(btnTentar, 238, 284, 200, 42);
            btnTentar.Click += delegate { Iniciar(); };
            telaSemBase.Visible = false;

            // rodape
            lblConexao = NovoRotulo(this, "medio", 12.5, Tema.Texto2, "", true);
            Fixo(lblConexao, 20, 548, 220, 30);
            lblConexao.AlinhaV = StringAlignment.Center;
            lblSujo = NovoRotulo(this, "medio", 12, Tema.Atencao, "", true);
            lblSujo.AlinhaV = StringAlignment.Center; lblSujo.Alinha = StringAlignment.Far;
            Fixo(lblSujo, 250, 548, 190, 30);
            btnDesfazer = new Botao(); btnDesfazer.Rotulo = "Desfazer mudanças"; btnDesfazer.Icone = "";
            Controls.Add(btnDesfazer); Fixo(btnDesfazer, 452, 544, 214, 38);
            btnSalvar = new Botao(); btnSalvar.Rotulo = "Salvar no fone"; btnSalvar.Primario = true; btnSalvar.Icone = "";
            Controls.Add(btnSalvar); Fixo(btnSalvar, 676, 544, 190, 38);
            btnDesfazer.Click += delegate { Desfazer(); };
            btnSalvar.Click += delegate { PedirSalvar(); };

            // aviso discreto, acima do rodape
            layouts.Add(delegate { Toast.Ancora = new Rectangle(Tema.Px(194), Tema.Px(54), Tema.Px(676), Tema.Px(478)); });
            Toast.Ancora = new Rectangle(Tema.Px(194), Tema.Px(54), Tema.Px(676), Tema.Px(478));

            MostrarAba(0);
            AtualizarConexao();
            AtualizarSujo();
        }

        // ============ Equalizador ============
        void ConstruirEqualizador(Pagina p)
        {
            segPreset = new Seletor(); segPreset.Definir("Preset 1", "Preset 2", "Preset 3");
            p.Controls.Add(segPreset); Fixo(segPreset, 0, 0, 300, 38);
            campoNome = new CampoTexto(); campoNome.Caixa.MaxLength = 40;
            p.Controls.Add(campoNome); Fixo(campoNome, 312, 0, 188, 38);
            btnImportar = new Botao(); btnImportar.Rotulo = "Importar"; btnImportar.Icone = ""; btnImportar.Fonte = 12.5;
            p.Controls.Add(btnImportar); Fixo(btnImportar, 510, 0, 78, 38);
            btnExportar = new Botao(); btnExportar.Rotulo = "Exportar"; btnExportar.Icone = ""; btnExportar.Fonte = 12.5;
            p.Controls.Add(btnExportar); Fixo(btnExportar, 596, 0, 80, 38);
            // a largura dos botoes de arquivo e curta: so o texto
            btnImportar.Icone = ""; btnExportar.Icone = "";

            grafico = new EqGrafico(); p.Controls.Add(grafico); Fixo(grafico, 0, 48, 676, 232);
            lblBanda = NovoRotulo(p, "semi", 13, Tema.Texto, "", true); Fixo(lblBanda, 4, 284, 330, 22);
            lblDica = NovoRotulo(p, "medio", 11.5, Tema.Texto3, "Arraste os pontos. A rodinha muda a largura (pontos 2 a 4).", true);
            lblDica.Alinha = StringAlignment.Far; Fixo(lblDica, 340, 284, 336, 22);

            Cartao cf = NovoCartao(p, "Presets de fábrica", "", 0, 314, 676, 164);
            lblFabrica = NovoRotulo(cf, "medio", 12, Tema.Texto2, "", true); lblFabrica.Alinha = StringAlignment.Far;
            Fixo(lblFabrica, 220, 0, 444, 40); lblFabrica.AlinhaV = StringAlignment.Center;
            for (int i = 0; i < 7; i++)
            {
                int k = i;
                Botao b = new Botao(); b.Rotulo = Fabricas[i].Nome; b.Fonte = 12.5;
                cf.Controls.Add(b); btnsFabrica[i] = b;
                double w = 149, gap = 10;
                int linha = i < 4 ? 0 : 1, col = i < 4 ? i : i - 4;
                Fixo(b, 16 + col * (w + gap), 46 + linha * 44, w, 36);
                b.Click += delegate { AplicarFabrica(Fabricas[k]); };
            }
            Rotulo nota = NovoRotulo(cf, "medio", 11.5, Tema.Texto3, "O preset escolhido substitui o preset selecionado acima. Fica só no fone até você salvar.", true);
            Fixo(nota, 16, 134, 640, 20);

            segPreset.IndiceMudou += delegate { TrocarPreset(); };
            campoNome.Confirmado += delegate { RenomearPreset(); };
            grafico.BandaMudando += delegate (int i) { AtualizarDetalheBanda(); };
            grafico.BandaSelecionada += delegate (int i) { AtualizarDetalheBanda(); };
            grafico.BandaConfirmada += delegate (int i) { ConfirmarBanda(i); };
            btnImportar.Click += delegate { Importar(); };
            btnExportar.Click += delegate { Exportar(); };
        }

        int Slot { get { return segPreset.Indice + 1; } }

        void AtualizarDetalheBanda()
        {
            if (grafico.Bandas.Length == 0) { lblBanda.Conteudo = ""; return; }
            int i = grafico.Selecionada; EqBanda b = grafico.Bandas[i];
            string s = "Banda " + (i + 1) + " (" + NomesBanda[i] + "): " + FmtFreq(b.FreqHz) + ", " + (b.GanhoDb > 0 ? "+" : "") + b.GanhoDb + " dB";
            if (i >= 1 && i <= 3) s += ", largura " + b.Largura.ToString("0.0", new CultureInfo("pt-BR"));
            lblBanda.Conteudo = s;
        }

        void MostrarPresetNaTela()
        {
            if (est == null || est.Presets == null) return;
            int idx = Math.Max(0, Math.Min(2, segPreset.Indice));
            EqPreset p = est.Presets[idx];
            grafico.DefinirBandas(p.Bandas);
            campoNome.Conteudo = p.Nome ?? "";
            lblFabrica.Conteudo = "Vai para o Preset " + (idx + 1);
            AtualizarDetalheBanda();
        }

        void TrocarPreset()
        {
            if (est == null) return;
            int novo = segPreset.Indice, antigo = segPreset.IndiceBase;
            segPreset.IndiceBase = novo;
            MostrarPresetNaTela();
            Escrever(delegate { return dono.DefinirPresetAtivo(novo + 1); },
                delegate { segPreset.DefinirSemEvento(antigo); MostrarPresetNaTela(); });
        }

        void RenomearPreset()
        {
            if (est == null) return;
            string nome = (campoNome.Conteudo ?? "").Trim();
            int slot = Slot; EqPreset p = est.Presets[slot - 1];
            if (nome.Length == 0) { campoNome.Conteudo = p.Nome ?? ""; return; }
            string antigo = p.Nome; p.Nome = nome;
            Escrever(delegate { return dono.DefinirNomePreset(slot, nome); },
                delegate { p.Nome = antigo; if (Slot == slot) campoNome.Conteudo = antigo ?? ""; });
        }

        void ConfirmarBanda(int i)
        {
            if (est == null) return;
            int slot = Slot;
            EqBanda[] copia = EqGrafico.Copiar(grafico.Bandas);
            est.Presets[slot - 1].Bandas = EqGrafico.Copiar(copia);
            int[] ganhos = new int[copia.Length];
            for (int k = 0; k < copia.Length; k++) ganhos[k] = copia[k].GanhoDb;
            EqBanda b = copia[i];
            Escrever(delegate
            {
                bool ok = dono.DefinirEqGanhos(slot, ganhos);
                if (ok) ok = dono.DefinirEqBanda(slot, i, b.FreqHz, (i >= 1 && i <= 3) ? b.Largura : 0.0);
                return ok;
            }, delegate { Recarregar(); });
        }

        void AplicarEqCompleto(string nome, int[] ganhos, int[] freqs, double[] larg3)
        {
            if (est == null) return;
            int slot = Slot;
            EqBanda[] bs = new EqBanda[5];
            for (int i = 0; i < 5; i++)
            {
                bs[i] = new EqBanda(); bs[i].GanhoDb = ganhos[i]; bs[i].FreqHz = freqs[i];
                bs[i].Largura = (i >= 1 && i <= 3) ? larg3[i - 1] : 0.0;
            }
            EqPreset p = est.Presets[slot - 1];
            p.Bandas = bs; p.Nome = nome;
            MostrarPresetNaTela();
            EqBanda[] copia = EqGrafico.Copiar(bs);
            Escrever(delegate
            {
                bool ok = dono.DefinirEqGanhos(slot, ganhos);
                for (int i = 0; i < 5 && ok; i++) ok = dono.DefinirEqBanda(slot, i, copia[i].FreqHz, copia[i].Largura);
                if (ok) ok = dono.DefinirNomePreset(slot, nome);
                return ok;
            }, delegate { Recarregar(); });
        }

        void AplicarFabrica(Fabrica f) { AplicarEqCompleto(f.Nome, f.Ganhos, f.Freqs, f.Larg); MostrarAviso("Preset " + f.Nome + " aplicado no Preset " + Slot + ".", false); }

        // ---- importar / exportar .ini (formato do ASTRO Command Center) ----
        static string LimitarNome(string n)
        {
            n = (n ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            while (Encoding.UTF8.GetByteCount(n) > 49 && n.Length > 0) n = n.Substring(0, n.Length - 1);
            return n;
        }

        void Importar()
        {
            if (est == null) return;
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "Importar preset de equalizador"; d.Filter = "Preset (*.ini)|*.ini|Todos os arquivos|*.*";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    string texto = File.ReadAllText(d.FileName, Encoding.UTF8);
                    Dictionary<string, Dictionary<string, string>> secoes = new Dictionary<string, Dictionary<string, string>>();
                    Dictionary<string, string> atual = null;
                    foreach (string bruto in texto.Replace("﻿", "").Split('\n'))
                    {
                        string linha = bruto.Trim();
                        if (linha.Length == 0 || linha[0] == ';' || linha[0] == '#') continue;
                        if (linha[0] == '[' && linha[linha.Length - 1] == ']')
                        {
                            string nomeSecao = linha.Substring(1, linha.Length - 2);
                            if (!secoes.ContainsKey(nomeSecao)) secoes[nomeSecao] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            atual = secoes[nomeSecao];
                        }
                        else if (atual != null && linha.IndexOf('=') > 0)
                        {
                            int at = linha.IndexOf('=');
                            atual[linha.Substring(0, at).Trim()] = linha.Substring(at + 1).Trim();
                        }
                    }
                    if (!secoes.ContainsKey("Eq_Bands")) { MostrarAviso("Esse arquivo não parece um preset do ASTRO Command Center.", true); return; }
                    Dictionary<string, string> eq = secoes["Eq_Bands"];
                    int[] g = new int[5], f = new int[5]; double[] w = new double[3];
                    for (int i = 1; i <= 5; i++)
                    {
                        g[i - 1] = Math.Max(-12, Math.Min(12, (int)Math.Round(Num(eq, "Eq_Band_" + i, 0))));
                        f[i - 1] = Math.Max(80, Math.Min(15000, (int)Math.Round(Num(eq, "Eq_Freq_Band_" + i, 1000))));
                        if (i >= 2 && i <= 4)
                        {
                            double lw = Num(eq, "Eq_Bandwidth_" + i, 0); if (lw == 0) lw = 1;
                            w[i - 2] = Math.Round(Math.Max(0.1, Math.Min(3.0, lw)) * 10) / 10.0;
                        }
                    }
                    string nome = LimitarNome(secoes.ContainsKey("General") && secoes["General"].ContainsKey("Name") ? secoes["General"]["Name"] : "");
                    if (nome.Length == 0) nome = LimitarNome(Path.GetFileNameWithoutExtension(d.FileName));
                    if (nome.Length == 0) nome = "Importado";
                    AplicarEqCompleto(nome, g, f, w);
                    MostrarAviso("Preset importado para o Preset " + Slot + ".", false);
                }
                catch (FormatException) { MostrarAviso("O arquivo tem um número em formato inválido.", true); }
                catch (Exception ex) { MostrarAviso("Não consegui ler o arquivo: " + ex.Message, true); }
            }
        }

        static double Num(Dictionary<string, string> d, string chave, double padrao)
        {
            string s;
            if (!d.TryGetValue(chave, out s) || s.Length == 0) return padrao;
            double v;
            if (!double.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) throw new FormatException(chave);
            return v;
        }

        void Exportar()
        {
            if (est == null || grafico.Bandas.Length < 5) return;
            using (SaveFileDialog d = new SaveFileDialog())
            {
                string nome = LimitarNome(campoNome.Conteudo);
                if (nome.Length == 0) nome = "preset";
                d.Title = "Exportar preset de equalizador"; d.Filter = "Preset (*.ini)|*.ini"; d.DefaultExt = "ini";
                string seguro = nome; foreach (char c in Path.GetInvalidFileNameChars()) seguro = seguro.Replace(c.ToString(), "_");
                d.FileName = seguro + ".ini";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    StringBuilder sb = new StringBuilder();
                    sb.Append("[General]\nName=").Append(nome).Append("\n\n[Eq_Bands]\n");
                    for (int i = 0; i < 5; i++)
                    {
                        EqBanda b = grafico.Bandas[i];
                        sb.Append("Eq_Band_").Append(i + 1).Append('=').Append(b.GanhoDb).Append('\n');
                        sb.Append("Eq_Freq_Band_").Append(i + 1).Append('=').Append(b.FreqHz).Append('\n');
                        if (i >= 1 && i <= 3) sb.Append("Eq_Bandwidth_").Append(i + 1).Append('=').Append(b.Largura.ToString("0.0#", CultureInfo.InvariantCulture)).Append('\n');
                    }
                    File.WriteAllText(d.FileName, sb.ToString(), new UTF8Encoding(false));
                    MostrarAviso("Preset exportado.", false);
                }
                catch (Exception ex) { MostrarAviso("Não consegui gravar o arquivo: " + ex.Message, true); }
            }
        }

        // ============ Microfone ============
        void ConstruirMicrofone(Pagina p)
        {
            Cartao c1 = NovoCartao(p, "Volumes", "", 0, 0, 676, 160);
            slMic = NovoSlider(0, 100, Pct); slSide = NovoSlider(0, 100, Pct);
            Linha(c1, 46, 676, "Volume do microfone", "Quão alto sua voz sai para os outros.", slMic);
            Linha(c1, 102, 676, "Retorno da sua voz", "Você se ouve no fone enquanto fala. 0% desliga.", slSide);
            LigarSlider(slMic, delegate (int v) { return dono.DefinirMicVolume(v); });
            LigarSlider(slSide, delegate (int v) { return dono.DefinirSidetone(v); });

            Cartao c2 = NovoCartao(p, "Filtro de ruído", "", 0, 170, 676, 140);
            segRuido = new Seletor(); segRuido.Definir(NomesFiltro);
            c2.Controls.Add(segRuido); Fixo(segRuido, 16, 46, 644, 38);
            lblRuido = NovoRotulo(c2, "medio", 12.5, Tema.Texto2, "", false); Fixo(lblRuido, 18, 94, 640, 40);
            segRuido.IndiceMudou += delegate { lblRuido.Conteudo = DescFiltro[segRuido.Indice]; };
            LigarSeletor(segRuido, delegate (int i) { return dono.DefinirFiltroRuido(i); }, delegate { lblRuido.Conteudo = DescFiltro[segRuido.Indice]; });

            Cartao c3 = NovoCartao(p, "Som do microfone", "", 0, 320, 676, 124);
            segEqMic = new Seletor(); segEqMic.Definir(NomesEqMic);
            c3.Controls.Add(segEqMic); Fixo(segEqMic, 16, 46, 644, 38);
            lblEqMic = NovoRotulo(c3, "medio", 12.5, Tema.Texto2, "", true); Fixo(lblEqMic, 18, 94, 640, 22);
            segEqMic.IndiceMudou += delegate { lblEqMic.Conteudo = DescEqMic[segEqMic.Indice]; };
            LigarSeletor(segEqMic, delegate (int i) { return dono.DefinirEqMic(i); }, delegate { lblEqMic.Conteudo = DescEqMic[segEqMic.Indice]; });
        }

        // ============ Mix ============
        void ConstruirMix(Pagina p)
        {
            Cartao c1 = NovoCartao(p, "Equilíbrio ao ligar o fone", "", 0, 0, 676, 106);
            Rotulo d1 = NovoRotulo(c1, "medio", 12, Tema.Texto2, "Como o som começa entre a voz dos amigos e o jogo quando você liga o fone.", true); Fixo(d1, 18, 38, 640, 20);
            slBalanco = new Deslizador(); slBalanco.Minimo = 0; slBalanco.Maximo = 255; slBalanco.Formato = TextoBalanco; slBalanco.LarguraValor = 96;
            slBalanco.Centro = true; slBalanco.RotuloEsq = "Voz"; slBalanco.RotuloDir = "Jogo"; slBalanco.CorEsq = Tema.Voz; slBalanco.CorDir = Tema.Jogo;
            c1.Controls.Add(slBalanco); Fixo(slBalanco, 12, 62, 652, 34);
            LigarSlider(slBalanco, delegate (int v) { return dono.DefinirBalancePadrao(v); });

            Cartao c2 = NovoCartao(p, "Mix agora (ao vivo)", "", 0, 114, 676, 106);
            Rotulo d2 = NovoRotulo(c2, "medio", 12, Tema.Texto2, "Só leitura. Para mudar, use os botões do fone.", true); Fixo(d2, 18, 38, 640, 20);
            slAoVivo = new Deslizador(); slAoVivo.Minimo = 0; slAoVivo.Maximo = 255; slAoVivo.Formato = TextoBalanco; slAoVivo.LarguraValor = 96;
            slAoVivo.Centro = true; slAoVivo.RotuloEsq = "Voz"; slAoVivo.RotuloDir = "Jogo"; slAoVivo.CorEsq = Tema.Voz; slAoVivo.CorDir = Tema.Jogo;
            slAoVivo.Leitura(true); c2.Controls.Add(slAoVivo); Fixo(slAoVivo, 12, 62, 652, 34);

            Cartao c3 = NovoCartao(p, "Volumes da saída para transmissão", "", 0, 228, 676, 250);
            Rotulo d3 = NovoRotulo(c3, "medio", 12, Tema.Texto2, "Mistura enviada para o programa de transmissão (porta de stream). Não muda o que você ouve.", true); Fixo(d3, 18, 38, 640, 20);
            string[] nomes = { "Jogo", "Voz (chat)", "Microfone", "Entrada auxiliar" };
            string[] descs = { "Som do jogo que sai na transmissão.", "Voz dos amigos que sai na transmissão.", "Sua voz na transmissão.", "Aparelho ligado na entrada AUX." };
            for (int i = 0; i < 4; i++)
            {
                int canal = i;
                slStream[i] = NovoSlider(0, 100, Pct);
                double y = 64 + i * 44;
                Rotulo n = NovoRotulo(c3, "semi", 13, Tema.Texto, nomes[i], true); Fixo(n, 16, y, 150, 20);
                Rotulo t = NovoRotulo(c3, "medio", 11.5, Tema.Texto3, descs[i], true); Fixo(t, 16, y + 19, 250, 18);
                c3.Controls.Add(slStream[i]); Fixo(slStream[i], 276, y + 1, 676 - 276 - 12, 34);
                LigarSlider(slStream[i], delegate (int v) { return dono.DefinirStreamVolume(canal, v); });
            }
        }

        // ============ Base ============
        void ConstruirBase(Pagina p)
        {
            Cartao c1 = NovoCartao(p, "Luz da base", "", 0, 0, 676, 106);
            slBrilho = NovoSlider(20, 70, delegate (int v) { return ((v - 20) * 100 / 50) + "%"; });
            Linha(c1, 46, 676, "Brilho da luz", "Quanto a base ilumina. Mínimo e máximo ficam nas pontas.", slBrilho);
            LigarSlider(slBrilho, delegate (int v) { return dono.DefinirBrilho(v); });

            Cartao c2 = NovoCartao(p, "Desligamento automático", "", 0, 114, 676, 118);
            Rotulo d2 = NovoRotulo(c2, "medio", 12, Tema.Texto2, "O fone desliga sozinho depois desse tempo parado, para poupar bateria.", true); Fixo(d2, 18, 40, 640, 20);
            segAuto = new Seletor(); segAuto.Definir("10 min", "15 min", "20 min", "25 min", "30 min");
            c2.Controls.Add(segAuto); Fixo(segAuto, 16, 68, 644, 38);
            LigarSeletor(segAuto, delegate (int i) { return dono.DefinirAutoOff(MinutosAuto[i]); }, null);

            Cartao c3 = NovoCartao(p, "Avisos sonoros", "", 0, 240, 676, 106);
            slAlerta = NovoSlider(0, 100, Pct);
            Linha(c3, 46, 676, "Volume dos avisos", "Bipes e vozes do fone (bateria, ligar, desligar).", slAlerta);
            LigarSlider(slAlerta, delegate (int v) { return dono.DefinirVolumeAlertas(v); });
        }

        // ============ Sobre ============
        Rotulo LinhaInfo(Cartao c, double y, string nome)
        {
            Rotulo n = NovoRotulo(c, "medio", 13, Tema.Texto2, nome, true); Fixo(n, 16, y, 200, 28); n.AlinhaV = StringAlignment.Center;
            Rotulo v = NovoRotulo(c, "semi", 13, Tema.Texto, "—", true); Fixo(v, 220, y, 436, 28); v.AlinhaV = StringAlignment.Center;
            return v;
        }
        void ConstruirSobre(Pagina p)
        {
            Cartao c1 = NovoCartao(p, "Seu fone", "", 0, 0, 676, 282);
            Rotulo n = NovoRotulo(c1, "medio", 13, Tema.Texto2, "Bateria", true); Fixo(n, 16, 46, 200, 28); n.AlinhaV = StringAlignment.Center;
            barBateria = new Deslizador(); barBateria.Minimo = 0; barBateria.Maximo = 100; barBateria.SemBola = true; barBateria.LarguraValor = 0;
            barBateria.Leitura(true); c1.Controls.Add(barBateria); Fixo(barBateria, 216, 46, 250, 28);
            vBatTxt = NovoRotulo(c1, "semi", 13, Tema.Texto, "—", true); Fixo(vBatTxt, 476, 46, 190, 28); vBatTxt.AlinhaV = StringAlignment.Center;
            vNaBase = LinhaInfo(c1, 80, "Fone na base");
            vLigado = LinhaInfo(c1, 112, "Fone ligado");
            vFwBase = LinhaInfo(c1, 144, "Versão da base");
            vFwFone = LinhaInfo(c1, 176, "Versão do fone");
            vInfo = LinhaInfo(c1, 208, "Detalhes da base");

            Cartao c2 = NovoCartao(p, "Sobre este painel", "", 0, 292, 676, 128);
            Rotulo t = NovoRotulo(c2, "medio", 12.5, Tema.Texto2,
                "Painel feito para o Astro A50 Gen 4, sem precisar do navegador. As funções e o jeito de falar com a base vêm do projeto A50 Control (de demoriaan, licença MIT): github.com/demoriaan/astro-a50-control. Não é um programa oficial da ASTRO/Logitech.", false);
            Fixo(t, 18, 46, 640, 74);
        }

        // ---------- abas ----------
        void MostrarAba(int i)
        {
            for (int k = 0; k < paginas.Length; k++) paginas[k].Visible = (k == i) && !semBase;
            telaSemBase.Visible = semBase;
            if (abas.Indice != i) abas.Indice = i;
        }
        public void IrParaAba(int i) { abas.Indice = i; MostrarAba(i); Pulso(null, null); }
        public int TotalAbas { get { return paginas.Length; } }

        // ---------- organizacao ----------
        protected override void Organizar()
        {
            base.Organizar();
            foreach (Action a in layouts) a();
            if (campoNome != null) campoNome.Ajustar();
        }

        protected override void DialogoAberto(bool aberto)
        {
            abas.Enabled = !aberto; btnSalvar.Enabled = !aberto && dono.Conectado && !semBase; btnDesfazer.Enabled = !aberto && dono.Conectado && !semBase && sujo;
            foreach (Pagina p in paginas) p.Enabled = !aberto;
            if (!aberto) { AtualizarSujo(); btnSalvar.Focus(); }
        }

        // ---------- ligacao com o fone ----------
        void NaTela(Action a)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(a); } catch { }
        }

        // escreve no fone fora da thread da tela; se nao confirmar, desfaz o controle e avisa
        void Escrever(Func<bool> escrita, Action desfazer)
        {
            fila.Enfileirar(delegate
            {
                bool ok = false;
                try { ok = escrita(); } catch { ok = false; }
                NaTela(delegate
                {
                    if (ok) { sujo = true; AtualizarSujo(); }
                    else
                    {
                        if (desfazer != null) desfazer();
                        MostrarAviso("O fone não confirmou. Confira se ele está ligado e tente de novo.", true);
                    }
                });
            });
        }

        void LigarSlider(Deslizador d, Func<int, bool> escrita)
        {
            d.ValorConfirmado += delegate
            {
                int novo = d.Valor, antigo = d.ValorBase;
                if (novo == antigo) return;
                d.ValorBase = novo;
                Escrever(delegate { return escrita(novo); }, delegate { d.DefinirSemEvento(antigo); });
            };
        }
        void LigarSeletor(Seletor s, Func<int, bool> escrita, Action aposDesfazer)
        {
            s.IndiceMudou += delegate
            {
                int novo = s.Indice, antigo = s.IndiceBase;
                if (novo == antigo) return;
                s.IndiceBase = novo;
                Escrever(delegate { return escrita(novo); }, delegate { s.DefinirSemEvento(antigo); if (aposDesfazer != null) aposDesfazer(); });
            };
        }

        // ---------- carga inicial e leitura ----------
        void Iniciar()
        {
            lblConexao.Estilo("medio", 12.5, Tema.Texto2); lblConexao.Conteudo = "Procurando a base...";
            fila.Enfileirar(delegate
            {
                bool ok = dono.Conectado;
                if (!ok) { try { ok = dono.Conectar(); } catch { ok = false; } }
                EstadoA50 e = null;
                if (ok) { try { e = dono.LerTudo(false); } catch { e = null; } }
                NaTela(delegate
                {
                    if (!ok) { MostrarSemBase("Confira se a base está ligada no USB do computador e se o ASTRO Command Center (programa original) está fechado. Depois clique em “Tentar de novo”."); return; }
                    if (e == null) { MostrarSemBase("A base respondeu, mas não consegui ler os ajustes. Feche outros programas que usem o fone e tente de novo."); return; }
                    Preencher(e);
                });
            });
        }

        void Recarregar()
        {
            fila.Enfileirar(delegate
            {
                EstadoA50 e = null;
                try { e = dono.LerTudo(false); } catch { e = null; }
                if (e != null) NaTela(delegate { Preencher(e); });
            });
        }

        void MostrarSemBase(string texto)
        {
            semBase = true; lblSemBaseTexto.Conteudo = texto;
            MostrarAba(abas.Indice);
            AtualizarConexao(); AtualizarSujo();
        }

        void Preencher(EstadoA50 e)
        {
            est = e; semBase = false; sujo = false;
            int preset = Math.Max(1, Math.Min(3, e.PresetAtivo));
            segPreset.DefinirSemEvento(preset - 1);
            MostrarPresetNaTela();
            slMic.DefinirSemEvento(e.MicVolume); slSide.DefinirSemEvento(e.Sidetone);
            segRuido.DefinirSemEvento(Math.Max(0, Math.Min(3, e.FiltroRuido))); lblRuido.Conteudo = DescFiltro[segRuido.Indice];
            segEqMic.DefinirSemEvento(Math.Max(0, Math.Min(2, e.EqMic))); lblEqMic.Conteudo = DescEqMic[segEqMic.Indice];
            slBalanco.DefinirSemEvento(Math.Max(0, e.BalancePadrao));
            slAoVivo.DefinirSemEvento(e.Mix >= 0 ? e.Mix : 128);
            for (int i = 0; i < 4; i++) slStream[i].DefinirSemEvento(e.StreamVolumes != null && e.StreamVolumes.Length > i ? e.StreamVolumes[i] : 0);
            slBrilho.DefinirSemEvento(e.Brilho); slAlerta.DefinirSemEvento(e.VolumeAlertas);
            int melhor = 0, dist = 1000;
            for (int i = 0; i < MinutosAuto.Length; i++) { int d = Math.Abs(MinutosAuto[i] - e.AutoOffMin); if (d < dist) { dist = d; melhor = i; } }
            segAuto.DefinirSemEvento(melhor);
            AtualizarSobre(e.Bateria, e.Carregando, e.NaBase, e.FoneLigado);
            vFwBase.Conteudo = string.IsNullOrEmpty(e.FirmwareBase) ? "—" : e.FirmwareBase;
            vFwFone.Conteudo = string.IsNullOrEmpty(e.FirmwareFone) ? (e.FoneLigado ? "—" : "Ligue o fone para ler") : e.FirmwareFone;
            vInfo.Conteudo = string.IsNullOrEmpty(e.InfoBase) ? "—" : e.InfoBase;
            MostrarAba(abas.Indice);
            AtualizarConexao(); AtualizarSujo();
        }

        void AtualizarSobre(int bat, bool carregando, bool naBase, bool ligado)
        {
            barBateria.DefinirSemEvento(Math.Max(0, bat));
            barBateria.CorEsq = bat < 0 ? Tema.Texto3 : (bat > 50 ? Tema.Ok : (bat > 20 ? Tema.Atencao : Tema.Erro));
            barBateria.CorDir = barBateria.CorEsq;
            vBatTxt.Conteudo = bat < 0 ? "Desconhecida (fone desligado?)" : (bat + "%" + (carregando ? "  carregando" : ""));
            vNaBase.Conteudo = naBase ? "Sim, na base" : "Não, fora da base";
            vLigado.Conteudo = ligado ? "Sim" : "Não";
        }

        // leituras leves a cada 1 s (so da aba que esta aberta)
        void Pulso(object s, EventArgs e)
        {
            if (est == null || semBase || lendoPoll || salvando || DialogoVisivel || !Visible || WindowState == FormWindowState.Minimized) return;
            int aba = abas.Indice;
            if (aba != 2 && aba != 4) return;
            lendoPoll = true;
            fila.Enfileirar(delegate
            {
                int mix = -1, bat = -1; bool carr = false, naBase = false, lig = false, st = false;
                try
                {
                    if (aba == 2) mix = dono.LerMix();
                    else { bat = dono.LerBateria(out carr); st = dono.LerStatus(out naBase, out lig); }
                }
                catch { }
                NaTela(delegate
                {
                    lendoPoll = false;
                    if (aba == 2 && mix >= 0) slAoVivo.DefinirSemEvento(mix);
                    else if (aba == 4 && st) AtualizarSobre(bat, carr, naBase, lig);
                });
            });
        }

        // ---------- salvar / desfazer ----------
        void PedirSalvar()
        {
            if (est == null || salvando) return;
            Confirmar("Salvar no fone?",
                "Isso grava os ajustes na memória da base, de forma permanente: eles continuam valendo mesmo depois de desligar tudo. Quer gravar agora?",
                "Sim, gravar", "Cancelar",
                delegate (bool ok)
                {
                    if (!ok) return;
                    salvando = true; AtualizarSujo();
                    fila.Enfileirar(delegate
                    {
                        bool r = false;
                        try { r = dono.SalvarNaBase(); } catch { r = false; }
                        NaTela(delegate
                        {
                            salvando = false;
                            if (r) { sujo = false; MostrarAviso("Ajustes gravados no fone.", false); }
                            else MostrarAviso("Não consegui gravar. A base pode estar ocupada; tente de novo.", true);
                            AtualizarSujo();
                        });
                    });
                });
        }

        void Desfazer()
        {
            if (est == null || salvando) return;
            salvando = true; AtualizarSujo();
            fila.Enfileirar(delegate
            {
                bool r = false; EstadoA50 e = null;
                try { r = dono.Reverter(); if (r) e = dono.LerTudo(false); } catch { r = false; }
                NaTela(delegate
                {
                    salvando = false;
                    if (r && e != null) { Preencher(e); MostrarAviso("Mudanças desfeitas.", false); }
                    else { MostrarAviso("Não consegui desfazer as mudanças.", true); AtualizarSujo(); }
                });
            });
        }

        // ---------- indicadores ----------
        void AtualizarSujo()
        {
            bool pode = dono.Conectado && !semBase && est != null && !salvando && !DialogoVisivel;
            btnSalvar.Enabled = pode;
            btnDesfazer.Enabled = pode && sujo;
            lblSujo.Conteudo = salvando ? "Aguarde..." : (sujo && !semBase ? "Mudanças ainda não gravadas" : "");
            btnSalvar.Invalidate(); btnDesfazer.Invalidate();
        }

        void AtualizarConexao()
        {
            if (semBase || !dono.Conectado)
            {
                lblConexao.Estilo("semi", 12.5, Tema.Erro); lblConexao.Conteudo = "●  Base não encontrada";
            }
            else if (dono.ModoDemo)
            {
                lblConexao.Estilo("semi", 12.5, Tema.Atencao); lblConexao.Conteudo = "●  Modo demonstração";
            }
            else
            {
                lblConexao.Estilo("semi", 12.5, Tema.Ok); lblConexao.Conteudo = "●  Conectado à base";
            }
            AtualizarSujo();
        }
    }
}
