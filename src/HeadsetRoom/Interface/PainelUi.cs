// Casca reaproveitavel do painel: janela de vidro e controles desenhados a mao (GDI+).
// Nao conhece o fone. Namespace HeadsetRoom.Interface (herdado do projeto original AstroA50; codigo em estilo C# 5).
// Design: mesmo do aviso de vidro (osd-vidro.cs): fonte Inter, icones Segoe Fluent Icons,
// Voz #7DB9FF (azul-ceu), Jogo #A58BFF (violeta suave), texto branco translucido sobre vidro escuro.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HeadsetRoom.Interface
{
    // ===================================================================
    // Tema: paleta, fontes e escala por DPI (tudo centralizado aqui)
    // ===================================================================
    public static class Tema
    {
        public static double Esc = 1.0;   // escala (DPI / 96)
        public static int Px(double v) { return (int)Math.Round(v * Esc); }
        public static float Pxf(double v) { return (float)(v * Esc); }

        public static readonly Color FundoSolido = Color.FromArgb(27, 29, 36);
        public static readonly Color Voz = Color.FromArgb(125, 185, 255);
        public static readonly Color Jogo = Color.FromArgb(165, 139, 255);
        public static readonly Color Texto = Color.FromArgb(236, 255, 255, 255);
        public static readonly Color Texto2 = Color.FromArgb(170, 255, 255, 255);
        public static readonly Color Texto3 = Color.FromArgb(112, 255, 255, 255);
        public static readonly Color Ok = Color.FromArgb(110, 231, 168);
        public static readonly Color Atencao = Color.FromArgb(255, 209, 102);
        public static readonly Color Erro = Color.FromArgb(255, 107, 107);
        public static readonly Color VidroCartao = Color.FromArgb(17, 255, 255, 255);
        public static readonly Color CartaoSolido = Color.FromArgb(255, 42, 45, 55);
        public static readonly Color BordaCartao = Color.FromArgb(32, 255, 255, 255);
        public static readonly Color Trilho = Color.FromArgb(46, 255, 255, 255);
        public static readonly Color CampoFundo = Color.FromArgb(44, 48, 60);
        public static readonly Color DialogoFundo = Color.FromArgb(38, 42, 54);
        public static readonly Color TextoSobreAcento = Color.FromArgb(14, 18, 32);

        // glifos do Segoe Fluent Icons usados no painel
        public const string IcMinimizar = "";
        public const string IcFechar = "";
        public const string IcFone = "";
        public const string IcOk = "";
        public const string IcAviso = "";
        public const string IcErro = "";

        static Dictionary<string, Font> cache = new Dictionary<string, Font>();
        static List<string> instaladas;

        static bool Tem(string familia)
        {
            if (instaladas == null)
            {
                instaladas = new List<string>();
                try
                {
                    using (InstalledFontCollection c = new InstalledFontCollection())
                        foreach (FontFamily f in c.Families) instaladas.Add(f.Name);
                }
                catch { }
            }
            return instaladas.Contains(familia);
        }

        // tipo: "semi" (numeros/titulos), "medio" (rotulos), "icone"
        public static Font Fonte(string tipo, double px)
        {
            string chave = tipo + "|" + px.ToString("0.##", CultureInfo.InvariantCulture) + "|" + Esc.ToString("0.###", CultureInfo.InvariantCulture);
            Font f;
            if (cache.TryGetValue(chave, out f)) return f;
            string[] fam;
            if (tipo == "semi") fam = new string[] { "Inter SemiBold", "Segoe UI Variable Text Semibold", "Segoe UI Semibold" };
            else if (tipo == "icone") fam = new string[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" };
            else fam = new string[] { "Inter Medium", "Segoe UI Variable Text", "Segoe UI" };
            string escolhida = "Segoe UI";
            foreach (string n in fam) { if (Tem(n)) { escolhida = n; break; } }
            f = new Font(escolhida, (float)(px * Esc), FontStyle.Regular, GraphicsUnit.Pixel);
            cache[chave] = f;
            return f;
        }

        public static void LimparFontes()
        {
            foreach (KeyValuePair<string, Font> kv in cache) { try { kv.Value.Dispose(); } catch { } }
            cache.Clear();
        }

        public static void Qualidade(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
        }

        public static GraphicsPath Retangulo(RectangleF r, float raio)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(raio * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static StringFormat Formato(StringAlignment h, StringAlignment v, bool umaLinha)
        {
            StringFormat sf = new StringFormat(StringFormat.GenericTypographic);
            sf.Alignment = h; sf.LineAlignment = v;
            sf.Trimming = StringTrimming.EllipsisCharacter;
            if (umaLinha) sf.FormatFlags |= StringFormatFlags.NoWrap;
            return sf;
        }

        public static void Escrever(Graphics g, string t, Font f, Color c, RectangleF r, StringAlignment h, StringAlignment v, bool umaLinha)
        {
            if (string.IsNullOrEmpty(t)) return;
            using (StringFormat sf = Formato(h, v, umaLinha))
            using (SolidBrush b = new SolidBrush(c)) g.DrawString(t, f, b, r, sf);
        }

        public static SizeF Medir(Graphics g, string t, Font f, float largura)
        {
            using (StringFormat sf = Formato(StringAlignment.Near, StringAlignment.Near, largura <= 0))
                return largura > 0 ? g.MeasureString(t, f, (int)Math.Ceiling(largura), sf) : g.MeasureString(t, f, 5000, sf);
        }
    }

    // ===================================================================
    // Base de todos os controles desenhados
    // ===================================================================
    public class ControleBase : Control
    {
        protected bool hover, pressionado, focoTeclado;

        public ControleBase()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
            BackColor = Color.Transparent;
            ForeColor = Tema.Texto;
            TabStop = true;
        }

        // chamado pela janela quando a rodinha gira com o mouse em cima do controle
        public virtual void RodaDoMouse(int delta) { }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e)
        {
            focoTeclado = false;   // o anel de foco so aparece depois de uma tecla
            Invalidate(); base.OnGotFocus(e);
        }
        protected override void OnLostFocus(EventArgs e) { focoTeclado = false; Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyUp(KeyEventArgs e) { if (!focoTeclado) { focoTeclado = true; Invalidate(); } base.OnKeyUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected void AnelFoco(Graphics g, RectangleF r, float raio)
        {
            if (!Focused || !focoTeclado) return;
            RectangleF q = RectangleF.Inflate(r, Tema.Pxf(2), Tema.Pxf(2));
            using (GraphicsPath p = Tema.Retangulo(q, raio + Tema.Pxf(2)))
            using (Pen pen = new Pen(Color.FromArgb(210, Tema.Voz), Tema.Pxf(1.5))) g.DrawPath(pen, p);
        }
    }

    // pagina de uma aba: so agrupa controles
    public class Pagina : Control
    {
        public Pagina()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            TabStop = false;
        }
    }

    // ===================================================================
    // Rotulo (texto simples)
    // ===================================================================
    public class Rotulo : ControleBase
    {
        public string Tipo = "medio";
        public double Tam = 13;
        public Color Cor = Tema.Texto;
        public bool UmaLinha = false;
        public StringAlignment Alinha = StringAlignment.Near;
        public StringAlignment AlinhaV = StringAlignment.Near;
        string texto = "";
        public Rotulo() { TabStop = false; SetStyle(ControlStyles.Selectable, false); }
        public string Conteudo { get { return texto; } set { if (texto != value) { texto = value; Invalidate(); } } }
        public void Estilo(string tipo, double tam, Color cor) { Tipo = tipo; Tam = tam; Cor = cor; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Tema.Qualidade(e.Graphics);
            Tema.Escrever(e.Graphics, texto, Tema.Fonte(Tipo, Tam), Cor, new RectangleF(0, 0, Width, Height), Alinha, AlinhaV, UmaLinha);
        }
        // altura necessaria para a largura atual (em pixels reais)
        public int AlturaNecessaria()
        {
            using (Graphics g = CreateGraphics())
                return (int)Math.Ceiling(Tema.Medir(g, texto, Tema.Fonte(Tipo, Tam), Width).Height) + 2;
        }
    }

    // ===================================================================
    // Cartao: agrupador com titulo e icone
    // ===================================================================
    public class Cartao : Control
    {
        public string Titulo = "";
        public string Icone = "";
        public const double Cabecalho = 40;
        public Cartao()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; TabStop = false;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; Tema.Qualidade(g);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath p = Tema.Retangulo(r, Tema.Pxf(14)))
            {
                using (SolidBrush b = new SolidBrush(Tema.CartaoSolido)) g.FillPath(b, p);
                using (Pen pen = new Pen(Tema.BordaCartao, 1f)) g.DrawPath(pen, p);
            }
            float x = Tema.Pxf(16);
            if (!string.IsNullOrEmpty(Icone))
            {
                Tema.Escrever(g, Icone, Tema.Fonte("icone", 16), Tema.Voz, new RectangleF(x, 0, Tema.Pxf(22), Tema.Pxf(Cabecalho)), StringAlignment.Near, StringAlignment.Center, true);
                x += Tema.Pxf(28);
            }
            Tema.Escrever(g, Titulo, Tema.Fonte("semi", 14), Tema.Texto, new RectangleF(x, 0, Width - x - Tema.Pxf(12), Tema.Pxf(Cabecalho)), StringAlignment.Near, StringAlignment.Center, true);
        }
    }

    // ===================================================================
    // Deslizador (trilho fino, bolinha, valor ao lado)
    // ValorMudando: a cada passo (so para a tela se redesenhar).
    // ValorConfirmado: so ao soltar o mouse ou 300 ms depois do ultimo toque de teclado/roda.
    // ===================================================================
    public class Deslizador : ControleBase
    {
        public int Minimo = 0, Maximo = 100, Passo = 1;
        public int ValorBase;                    // ultimo valor aceito pelo fone (para desfazer)
        public Func<int, string> Formato;        // texto do valor
        public double LarguraValor = 64;         // em px de projeto; 0 = sem texto
        public string RotuloEsq, RotuloDir;      // palavras nas pontas (ex.: Voz / Jogo)
        public double LarguraRotEsq = 34, LarguraRotDir = 40;
        public Color CorEsq = Tema.Voz, CorDir = Tema.Voz;   // cor do preenchimento
        public bool Centro;                      // preenche a partir do meio (equilibrio Voz/Jogo)
        public bool SomenteLeitura;
        public bool SemBola;
        public event EventHandler ValorMudando;
        public event EventHandler ValorConfirmado;

        int valor;
        bool arrastando, pendente;
        Timer espera;

        public Deslizador()
        {
            espera = new Timer(); espera.Interval = 300; espera.Tick += delegate { espera.Stop(); Confirmar(); };
        }

        public int Valor
        {
            get { return valor; }
            set { int v = Limitar(value); if (v != valor) { valor = v; Invalidate(); } }
        }
        // para preencher a tela sem disparar eventos
        public void DefinirSemEvento(int v) { arrastando = false; pendente = false; espera.Stop(); valor = Limitar(v); ValorBase = valor; Invalidate(); }

        public void Leitura(bool so) { SomenteLeitura = so; TabStop = !so; SetStyle(ControlStyles.Selectable, !so); }

        int Limitar(int v) { return v < Minimo ? Minimo : (v > Maximo ? Maximo : v); }

        float Raio() { return Tema.Pxf(SomenteLeitura ? 6 : 9); }

        RectangleF AreaTrilho()
        {
            float esq = Tema.Pxf(8), dir = Width - Tema.Pxf(8);
            if (!string.IsNullOrEmpty(RotuloEsq)) esq += Tema.Pxf(LarguraRotEsq);
            if (!string.IsNullOrEmpty(RotuloDir)) dir -= Tema.Pxf(LarguraRotDir);
            if (LarguraValor > 0) dir -= Tema.Pxf(LarguraValor + 6);
            return new RectangleF(esq, 0, Math.Max(10, dir - esq), Height);
        }

        float XDoValor(RectangleF t, int v)
        {
            float r = SemBola ? 0 : Raio();
            double f = Maximo > Minimo ? (v - Minimo) / (double)(Maximo - Minimo) : 0;
            return t.X + r + (float)(f * (t.Width - 2 * r));
        }

        void DoMouse(int x)
        {
            RectangleF t = AreaTrilho();
            float r = Raio();
            double f = (x - t.X - r) / Math.Max(1.0, t.Width - 2 * r);
            if (f < 0) f = 0; if (f > 1) f = 1;
            int v = Minimo + (int)Math.Round(f * (Maximo - Minimo) / (double)Passo) * Passo;
            Mudar(v, false);
        }

        void Mudar(int novo, bool comEspera)
        {
            novo = Limitar(novo);
            if (novo == valor) return;
            valor = novo; pendente = true; Invalidate();
            if (ValorMudando != null) ValorMudando(this, EventArgs.Empty);
            if (comEspera) { espera.Stop(); espera.Start(); }
        }

        void Confirmar()
        {
            if (!pendente) return;
            pendente = false;
            if (ValorConfirmado != null) ValorConfirmado(this, EventArgs.Empty);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (SomenteLeitura || e.Button != MouseButtons.Left) return;
            Focus(); arrastando = true; Capture = true; DoMouse(e.X);
        }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (arrastando) DoMouse(e.X); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!arrastando) return;
            arrastando = false; Capture = false; espera.Stop(); Confirmar();
        }
        protected override bool IsInputKey(Keys k)
        {
            if (k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || k == Keys.Home || k == Keys.End || k == Keys.PageUp || k == Keys.PageDown) return true;
            return base.IsInputKey(k);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (SomenteLeitura) return;
            int grande = Math.Max(Passo, (Maximo - Minimo) / 10);
            switch (e.KeyCode)
            {
                case Keys.Left: case Keys.Down: Mudar(valor - Passo, true); e.Handled = true; break;
                case Keys.Right: case Keys.Up: Mudar(valor + Passo, true); e.Handled = true; break;
                case Keys.PageDown: Mudar(valor - grande, true); e.Handled = true; break;
                case Keys.PageUp: Mudar(valor + grande, true); e.Handled = true; break;
                case Keys.Home: Mudar(Minimo, true); e.Handled = true; break;
                case Keys.End: Mudar(Maximo, true); e.Handled = true; break;
            }
        }
        public override void RodaDoMouse(int delta)
        {
            if (SomenteLeitura || !Enabled) return;
            int passos = delta / 120; if (passos == 0) passos = delta > 0 ? 1 : -1;
            int unidade = Math.Max(Passo, (Maximo - Minimo) / 50);
            Mudar(valor + passos * unidade, true);
        }
        protected override void Dispose(bool d) { if (d && espera != null) espera.Dispose(); base.Dispose(d); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; Tema.Qualidade(g);
            float cy = Height / 2f;
            RectangleF t = AreaTrilho();
            float th = Tema.Pxf(4.5);
            Font fr = Tema.Fonte("medio", 12);
            if (!string.IsNullOrEmpty(RotuloEsq))
                Tema.Escrever(g, RotuloEsq, fr, Tema.Texto2, new RectangleF(0, 0, t.X - Tema.Pxf(6), Height), StringAlignment.Far, StringAlignment.Center, true);
            if (!string.IsNullOrEmpty(RotuloDir))
                Tema.Escrever(g, RotuloDir, fr, Tema.Texto2, new RectangleF(t.Right + Tema.Pxf(6), 0, Tema.Pxf(LarguraRotDir), Height), StringAlignment.Near, StringAlignment.Center, true);
            if (LarguraValor > 0 && Formato != null)
                Tema.Escrever(g, Formato(valor), Tema.Fonte("semi", 13), Enabled ? Tema.Texto : Tema.Texto3,
                    new RectangleF(Width - Tema.Pxf(LarguraValor + 4), 0, Tema.Pxf(LarguraValor + 4), Height), StringAlignment.Far, StringAlignment.Center, true);

            // trilho
            using (GraphicsPath tp = Tema.Retangulo(new RectangleF(t.X, cy - th / 2, t.Width, th), th / 2))
            using (SolidBrush tb = new SolidBrush(Tema.Trilho)) g.FillPath(tb, tp);

            float kx = XDoValor(t, valor);
            float ini, fim; Color cor;
            if (Centro)
            {
                float meio = t.X + t.Width / 2f;
                ini = Math.Min(kx, meio); fim = Math.Max(kx, meio);
                cor = kx < meio ? CorEsq : CorDir;
                if (fim - ini > 1.5f)
                {
                    using (GraphicsPath fp = Tema.Retangulo(new RectangleF(ini, cy - th / 2, fim - ini, th), th / 2))
                    using (LinearGradientBrush lb = new LinearGradientBrush(new PointF(meio, 0), new PointF(kx < meio ? meio - Math.Max(1f, meio - kx) : meio + Math.Max(1f, kx - meio), 0),
                        Color.FromArgb(150, 255, 255, 255), cor))
                        g.FillPath(lb, fp);
                }
                using (SolidBrush mb = new SolidBrush(Color.FromArgb(110, 255, 255, 255)))
                    g.FillRectangle(mb, meio - Tema.Pxf(0.75), cy - Tema.Pxf(6), Tema.Pxf(1.5), Tema.Pxf(12));
            }
            else
            {
                ini = t.X; fim = kx; cor = CorEsq;
                if (fim - ini > 1.5f)
                {
                    using (GraphicsPath fp = Tema.Retangulo(new RectangleF(ini, cy - th / 2, fim - ini, th), th / 2))
                    using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(ini, 0, Math.Max(2f, fim - ini), 1f), Color.FromArgb(190, cor), CorDir == CorEsq ? cor : CorDir, LinearGradientMode.Horizontal))
                        g.FillPath(lb, fp);
                }
            }
            if (SemBola) return;

            // bolinha
            float rk = Raio();
            for (int i = 3; i >= 1; i--)
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(15, 0, 0, 0)))
                    g.FillEllipse(sb, kx - rk - i * Tema.Pxf(1), cy - rk + Tema.Pxf(2) - i * Tema.Pxf(1), 2 * rk + 2 * i * Tema.Pxf(1), 2 * rk + 2 * i * Tema.Pxf(1));
            RectangleF el = new RectangleF(kx - rk, cy - rk, 2 * rk, 2 * rk);
            using (LinearGradientBrush bb = new LinearGradientBrush(el, Color.FromArgb(255, 255, 255, 255), Color.FromArgb(255, 205, 216, 240), LinearGradientMode.Vertical))
                g.FillEllipse(bb, el);
            if (hover || arrastando)
                using (Pen ph = new Pen(Color.FromArgb(120, cor), Tema.Pxf(2))) g.DrawEllipse(ph, RectangleF.Inflate(el, Tema.Pxf(2.5), Tema.Pxf(2.5)));
            using (Pen aro = new Pen(Color.FromArgb(120, 255, 255, 255), 1f)) g.DrawEllipse(aro, el);
            if (Focused && focoTeclado)
                using (Pen pf = new Pen(Color.FromArgb(210, Tema.Voz), Tema.Pxf(1.5))) g.DrawEllipse(pf, RectangleF.Inflate(el, Tema.Pxf(4), Tema.Pxf(4)));
        }
    }

    // ===================================================================
    // Seletor (segmentos tipo pilula)
    // ===================================================================
    public class Seletor : ControleBase
    {
        public List<string> Itens = new List<string>();
        public int IndiceBase;
        public event EventHandler IndiceMudou;
        int indice, hoverIdx = -1;
        public int Indice { get { return indice; } set { if (value != indice) { indice = value; Invalidate(); } } }
        public void DefinirSemEvento(int i) { indice = i; IndiceBase = i; Invalidate(); }
        public void Definir(params string[] itens) { Itens = new List<string>(itens); Invalidate(); }

        RectangleF Segmento(int i)
        {
            float pad = Tema.Pxf(3);
            float w = (Width - 2 * pad) / Math.Max(1, Itens.Count);
            return new RectangleF(pad + i * w, pad, w, Height - 2 * pad);
        }
        int Achar(int x)
        {
            for (int i = 0; i < Itens.Count; i++) { RectangleF r = Segmento(i); if (x >= r.X && x < r.Right) return i; }
            return -1;
        }
        void Escolher(int i)
        {
            if (i < 0 || i >= Itens.Count || i == indice) return;
            indice = i; Invalidate();
            if (IndiceMudou != null) IndiceMudou(this, EventArgs.Empty);
        }
        protected override void OnMouseMove(MouseEventArgs e) { int h = Achar(e.X); if (h != hoverIdx) { hoverIdx = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hoverIdx = -1; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); if (e.Button == MouseButtons.Left) Escolher(Achar(e.X)); }
        protected override bool IsInputKey(Keys k) { if (k == Keys.Left || k == Keys.Right) return true; return base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Left) { Escolher(indice - 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Right) { Escolher(indice + 1); e.Handled = true; }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; Tema.Qualidade(g);
            RectangleF tudo = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float raio = tudo.Height / 2f;
            using (GraphicsPath p = Tema.Retangulo(tudo, raio))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(22, 255, 255, 255))) g.FillPath(b, p);
                using (Pen pen = new Pen(Tema.BordaCartao, 1f)) g.DrawPath(pen, p);
            }
            Font f = Tema.Fonte("medio", 13), fs = Tema.Fonte("semi", 13);
            for (int i = 0; i < Itens.Count; i++)
            {
                RectangleF r = Segmento(i);
                bool sel = i == indice;
                if (sel)
                {
                    using (GraphicsPath p = Tema.Retangulo(r, r.Height / 2f))
                    {
                        using (LinearGradientBrush lb = new LinearGradientBrush(r, Color.FromArgb(120, Tema.Voz), Color.FromArgb(100, Tema.Jogo), LinearGradientMode.Horizontal)) g.FillPath(lb, p);
                        using (Pen pen = new Pen(Color.FromArgb(150, 255, 255, 255), 1f)) g.DrawPath(pen, p);
                    }
                }
                else if (i == hoverIdx)
                    using (GraphicsPath p = Tema.Retangulo(r, r.Height / 2f))
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(18, 255, 255, 255))) g.FillPath(b, p);
                Tema.Escrever(g, Itens[i], sel ? fs : f, sel ? Color.White : Tema.Texto2, r, StringAlignment.Center, StringAlignment.Center, true);
            }
            AnelFoco(g, tudo, raio);
        }
    }

    // ===================================================================
    // Botao (primario / secundario)
    // ===================================================================
    public class Botao : ControleBase
    {
        public string Rotulo = "";
        public string Icone = "";
        public bool Primario;
        public double Fonte = 13;
        public Botao() { }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { pressionado = true; Focus(); Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            bool era = pressionado; pressionado = false; Invalidate();
            if (era && Enabled && e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location)) OnClick(EventArgs.Empty);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { e.Handled = true; if (Enabled) OnClick(EventArgs.Empty); }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; Tema.Qualidade(g);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float raio = Tema.Pxf(10);
            int a = Enabled ? 255 : 90;
            using (GraphicsPath p = Tema.Retangulo(r, raio))
            {
                if (Primario)
                {
                    Color c1 = Color.FromArgb(a, Tema.Voz), c2 = Color.FromArgb(a, Tema.Jogo);
                    if (hover && Enabled) { c1 = Color.FromArgb(a, 160, 205, 255); c2 = Color.FromArgb(a, 185, 165, 255); }
                    if (pressionado) { c1 = Color.FromArgb(a, 100, 160, 235); c2 = Color.FromArgb(a, 140, 115, 235); }
                    using (LinearGradientBrush lb = new LinearGradientBrush(r, c1, c2, LinearGradientMode.Horizontal)) g.FillPath(lb, p);
                }
                else
                {
                    int al = pressionado ? 44 : (hover && Enabled ? 34 : 22);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(Enabled ? al : 12, 255, 255, 255))) g.FillPath(b, p);
                    using (Pen pen = new Pen(Color.FromArgb(Enabled ? 60 : 24, 255, 255, 255), 1f)) g.DrawPath(pen, p);
                }
            }
            Color tc = Primario ? Color.FromArgb(a, Tema.TextoSobreAcento) : (Enabled ? Tema.Texto : Tema.Texto3);
            Font f = Tema.Fonte("semi", Fonte), fi = Tema.Fonte("icone", Fonte + 2);
            float wi = 0, wt;
            wt = Tema.Medir(g, Rotulo, f, 0).Width;
            if (!string.IsNullOrEmpty(Icone)) wi = Tema.Pxf(Fonte + 8);
            float x0 = (Width - (wi + wt)) / 2f;
            if (wi > 0) Tema.Escrever(g, Icone, fi, tc, new RectangleF(x0, 0, wi, Height), StringAlignment.Near, StringAlignment.Center, true);
            Tema.Escrever(g, Rotulo, f, tc, new RectangleF(x0 + wi, 0, wt + 4, Height), StringAlignment.Near, StringAlignment.Center, true);
            AnelFoco(g, r, raio);
        }
    }

    // ===================================================================
    // Abas (barra lateral com icone + texto)
    // ===================================================================
    public class Abas : ControleBase
    {
        public List<string> Icones = new List<string>();
        public List<string> Textos = new List<string>();
        public double AlturaItem = 44;
        public event EventHandler IndiceMudou;
        int indice, hoverIdx = -1;
        public int Indice { get { return indice; } set { if (value != indice) { indice = value; Invalidate(); } } }
        public void Adicionar(string icone, string texto) { Icones.Add(icone); Textos.Add(texto); Invalidate(); }
        RectangleF Item(int i) { return new RectangleF(0, i * (Tema.Pxf(AlturaItem) + Tema.Pxf(4)), Width, Tema.Pxf(AlturaItem)); }
        int Achar(int y) { for (int i = 0; i < Textos.Count; i++) { RectangleF r = Item(i); if (y >= r.Y && y < r.Bottom) return i; } return -1; }
        void Escolher(int i)
        {
            if (i < 0 || i >= Textos.Count || i == indice) return;
            indice = i; Invalidate();
            if (IndiceMudou != null) IndiceMudou(this, EventArgs.Empty);
        }
        protected override void OnMouseMove(MouseEventArgs e) { int h = Achar(e.Y); if (h != hoverIdx) { hoverIdx = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hoverIdx = -1; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); if (e.Button == MouseButtons.Left) Escolher(Achar(e.Y)); }
        protected override bool IsInputKey(Keys k) { if (k == Keys.Up || k == Keys.Down) return true; return base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Up) { Escolher(indice - 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Down) { Escolher(indice + 1); e.Handled = true; }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; Tema.Qualidade(g);
            Font fi = Tema.Fonte("icone", 17), f = Tema.Fonte("medio", 14), fs = Tema.Fonte("semi", 14);
            for (int i = 0; i < Textos.Count; i++)
            {
                RectangleF r = Item(i);
                RectangleF q = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1.5f, r.Height - 1.5f);
                bool sel = i == indice;
                using (GraphicsPath p = Tema.Retangulo(q, Tema.Pxf(11)))
                {
                    if (sel)
                    {
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(36, Tema.Voz))) g.FillPath(b, p);
                        using (Pen pen = new Pen(Color.FromArgb(70, Tema.Voz), 1f)) g.DrawPath(pen, p);
                    }
                    else if (i == hoverIdx)
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(16, 255, 255, 255))) g.FillPath(b, p);
                }
                if (sel)
                    using (GraphicsPath bar = Tema.Retangulo(new RectangleF(q.X + Tema.Pxf(5), q.Y + q.Height / 2 - Tema.Pxf(9), Tema.Pxf(3), Tema.Pxf(18)), Tema.Pxf(1.5)))
                    using (SolidBrush b = new SolidBrush(Tema.Voz)) g.FillPath(b, bar);
                Tema.Escrever(g, Icones[i], fi, sel ? Tema.Voz : Tema.Texto2, new RectangleF(q.X + Tema.Pxf(16), q.Y, Tema.Pxf(26), q.Height), StringAlignment.Center, StringAlignment.Center, true);
                Tema.Escrever(g, Textos[i], sel ? fs : f, sel ? Tema.Texto : Tema.Texto2, new RectangleF(q.X + Tema.Pxf(50), q.Y, q.Width - Tema.Pxf(54), q.Height), StringAlignment.Near, StringAlignment.Center, true);
                if (sel) AnelFoco(g, q, Tema.Pxf(11));
            }
        }
    }

    // ===================================================================
    // Campo de texto simples (caixa de texto nativa com visual escuro)
    // ===================================================================
    public class CampoTexto : Control
    {
        public TextBox Caixa;
        public event EventHandler Confirmado;   // Enter ou sair do campo, se o texto mudou
        string ultimo = "";
        public CampoTexto()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Caixa = new TextBox();
            Caixa.BorderStyle = BorderStyle.None; Caixa.BackColor = Tema.CampoFundo; Caixa.ForeColor = Tema.Texto;
            Caixa.KeyDown += delegate (object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Disparar(); } };
            Caixa.Leave += delegate { Disparar(); };
            Caixa.GotFocus += delegate { Invalidate(); };
            Caixa.LostFocus += delegate { Invalidate(); };
            Controls.Add(Caixa);
            TabStop = false;
        }
        public string Conteudo { get { return Caixa.Text; } set { Caixa.Text = value; ultimo = value; } }
        void Disparar()
        {
            if (Caixa.Text == ultimo) return;
            ultimo = Caixa.Text;
            if (Confirmado != null) Confirmado(this, EventArgs.Empty);
        }
        public void Ajustar()
        {
            Caixa.Font = Tema.Fonte("medio", 13);
            int h = Caixa.PreferredHeight;
            Caixa.SetBounds(Tema.Px(12), (Height - h) / 2, Math.Max(10, Width - Tema.Px(24)), h);
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (Caixa != null) Ajustar(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; Tema.Qualidade(g);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath p = Tema.Retangulo(r, Tema.Pxf(10)))
            {
                using (SolidBrush b = new SolidBrush(Tema.CampoFundo)) g.FillPath(b, p);
                bool foco = Caixa.Focused;
                using (Pen pen = new Pen(foco ? Color.FromArgb(200, Tema.Voz) : Color.FromArgb(60, 255, 255, 255), foco ? 1.5f : 1f)) g.DrawPath(pen, p);
            }
        }
    }

    // ===================================================================
    // Aviso discreto (toast): some sozinho
    // ===================================================================
    public class AvisoDiscreto : Control
    {
        string texto = ""; bool erro;
        System.Windows.Forms.Timer relogio;
        public Rectangle Ancora;   // area (em px reais, coordenadas do pai) onde o aviso aparece, centrado na base dela
        public AvisoDiscreto()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false; Visible = false;
            relogio = new System.Windows.Forms.Timer();
            relogio.Tick += delegate { relogio.Stop(); Visible = false; };
        }
        public void Mostrar(string t, bool comoErro, int ms)
        {
            texto = t; erro = comoErro;
            float tw;
            using (Graphics g = CreateGraphics()) tw = Math.Min(Ancora.Width - Tema.Pxf(80), Tema.Medir(g, texto, Tema.Fonte("medio", 13), 0).Width + 4);
            int w = (int)(tw + Tema.Pxf(54)), h = Tema.Px(38);
            SetBounds(Ancora.X + (Ancora.Width - w) / 2, Ancora.Bottom - h - Tema.Px(6), w, h);
            Region = new Region(Tema.Retangulo(new RectangleF(0, 0, w, h), h / 2f));
            Visible = true; BringToFront(); Invalidate();
            relogio.Stop(); relogio.Interval = ms; relogio.Start();
        }
        public void Esconder() { relogio.Stop(); Visible = false; }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (string.IsNullOrEmpty(texto)) return;
            Graphics g = e.Graphics; Tema.Qualidade(g);
            Color cor = erro ? Tema.Erro : Tema.Ok;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath p = Tema.Retangulo(r, r.Height / 2f))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 46, 50, 64))) g.FillPath(b, p);
                using (Pen pen = new Pen(Color.FromArgb(150, cor), 1.2f)) g.DrawPath(pen, p);
            }
            Tema.Escrever(g, erro ? Tema.IcAviso : Tema.IcOk, Tema.Fonte("icone", 15), cor, new RectangleF(Tema.Pxf(14), 0, Tema.Pxf(20), Height), StringAlignment.Center, StringAlignment.Center, true);
            Tema.Escrever(g, texto, Tema.Fonte("medio", 13), Color.White, new RectangleF(Tema.Pxf(40), 0, Width - Tema.Pxf(46), Height), StringAlignment.Near, StringAlignment.Center, true);
        }
        protected override void Dispose(bool d) { if (d && relogio != null) relogio.Dispose(); base.Dispose(d); }
    }


    // ===================================================================
    // Caixa de confirmacao dentro da janela
    // ===================================================================
    public class Dialogo : Control
    {
        public string Titulo, Texto;
        public Botao Sim, Nao;
        public event Action<bool> Resposta;
        bool respondido;
        public Dialogo(string titulo, string texto, string sim, string nao)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Titulo = titulo; Texto = texto; TabStop = false;
            Sim = new Botao(); Sim.Rotulo = sim; Sim.Primario = true;
            Nao = new Botao(); Nao.Rotulo = nao;
            Sim.Click += delegate { Responder(true); };
            Nao.Click += delegate { Responder(false); };
            Controls.Add(Sim); Controls.Add(Nao);
        }
        public void Responder(bool ok)
        {
            if (respondido) return;
            respondido = true;
            if (Resposta != null) Resposta(ok);
        }
        public void Organizar()
        {
            int w = Tema.Px(470), h = Tema.Px(210);
            SetBounds(Left, Top, w, h);
            int bh = Tema.Px(38), bw = Tema.Px(150), m = Tema.Px(22);
            Sim.SetBounds(w - m - bw, h - m - bh, bw, bh);
            Nao.SetBounds(w - m - bw - Tema.Px(10) - Tema.Px(110), h - m - bh, Tema.Px(110), bh);
            Region = new Region(Tema.Retangulo(new RectangleF(0, 0, w, h), Tema.Pxf(16)));
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; Tema.Qualidade(g);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath p = Tema.Retangulo(r, Tema.Pxf(16)))
            {
                using (SolidBrush b = new SolidBrush(Tema.DialogoFundo)) g.FillPath(b, p);
                using (Pen pen = new Pen(Color.FromArgb(70, 255, 255, 255), 1f)) g.DrawPath(pen, p);
            }
            float m = Tema.Pxf(24);
            Tema.Escrever(g, Titulo, Tema.Fonte("semi", 17), Tema.Texto, new RectangleF(m, Tema.Pxf(20), Width - 2 * m, Tema.Pxf(28)), StringAlignment.Near, StringAlignment.Center, true);
            Tema.Escrever(g, Texto, Tema.Fonte("medio", 13.5), Tema.Texto2, new RectangleF(m, Tema.Pxf(58), Width - 2 * m, Height - Tema.Pxf(58 + 80)), StringAlignment.Near, StringAlignment.Near, false);
        }
    }

    // ===================================================================
    // Janela: sem borda, cantos arredondados, fundo acrilico (Windows 11)
    // ===================================================================
    public class PainelJanela : Form, IMessageFilter
    {
        [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int l, r, t, b; }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int l, t, r, b; }
        [StructLayout(LayoutKind.Sequential)] struct PONTO { public int x, y; }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetDpiForSystem();
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(PONTO p);

        public static bool ForcarSolido;   // true = nunca usar acrilico
        public static bool ModoFoto;       // true = fundo solido (para DrawToBitmap)
        static IntPtr ctxAnterior = IntPtr.Zero; static bool ctxMudado;

        public double LarguraBase = 880, AlturaBase = 600, AlturaTitulo = 44;
        public string TituloJanela = "Painel";
        public AvisoDiscreto Toast;
        public bool Acrilico { get; private set; }
        Rectangle rcMin, rcFechar; int btnHover;
        Dialogo dlg;
        int dpiAtual = 96;

        // chamar ANTES de criar a janela: deixa a thread ciente de DPI por monitor
        public static void IniciarCienteDeDpi()
        {
            if (ctxMudado) return;
            try { ctxAnterior = SetThreadDpiAwarenessContext(new IntPtr(-4)); ctxMudado = ctxAnterior != IntPtr.Zero; } catch { }
        }
        static void RestaurarDpi()
        {
            if (!ctxMudado) return;
            try { SetThreadDpiAwarenessContext(ctxAnterior); } catch { }
            ctxMudado = false;
        }

        public PainelJanela()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true; MaximizeBox = false; KeyPreview = true; DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Tema.FundoSolido; ForeColor = Tema.Texto; Text = "Painel";
            Icon = IconeApp.Carregar();   // icone do HeadsetRoom (null se nao foi embutido)
            try { dpiAtual = (int)GetDpiForSystem(); } catch { dpiAtual = 96; }
            Tema.Esc = dpiAtual / 96.0;
            ClientSize = new Size(Tema.Px(LarguraBase), Tema.Px(AlturaBase));
            Toast = new AvisoDiscreto();
            Controls.Add(Toast);
        }

        protected override CreateParams CreateParams
        {
            get { CreateParams p = base.CreateParams; p.Style |= 0x20000 | 0x80000; p.ClassStyle |= 0x20000; return p; }
        }

        // a classe derivada sobrescreve para posicionar seus controles (chamar base.Organizar() primeiro)
        protected virtual void Organizar()
        {
            int bw = Tema.Px(46), bh = Tema.Px(AlturaTitulo);
            rcFechar = new Rectangle(ClientSize.Width - bw, 0, bw, bh);
            rcMin = new Rectangle(ClientSize.Width - 2 * bw, 0, bw, bh);
            if (dlg != null) PosicionarDialogo();
            Invalidate();
        }

        protected virtual void DialogoAberto(bool aberto) { }

        void AplicarEscala(int dpi)
        {
            dpiAtual = dpi;
            Tema.Esc = dpi / 96.0;
            Tema.LimparFontes();
            Organizar();
            Invalidate(true);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int um = 1; DwmSetWindowAttribute(Handle, 20, ref um, 4);      // modo escuro
                int canto = 2; DwmSetWindowAttribute(Handle, 33, ref canto, 4); // cantos arredondados
                if (!ForcarSolido)
                {
                    int tipo = 3;                                               // acrilico
                    int hr = DwmSetWindowAttribute(Handle, 38, ref tipo, 4);
                    if (hr == 0)
                    {
                        MARGINS m = new MARGINS(); m.l = -1; m.r = -1; m.t = -1; m.b = -1;
                        Acrilico = DwmExtendFrameIntoClientArea(Handle, ref m) == 0;
                    }
                }
            }
            catch { Acrilico = false; }
            try
            {
                uint d = GetDpiForWindow(Handle);
                if (d != 0 && (int)d != dpiAtual)
                {
                    double antes = Tema.Esc;
                    ClientSize = new Size((int)Math.Round(ClientSize.Width * (d / 96.0) / antes), (int)Math.Round(ClientSize.Height * (d / 96.0) / antes));
                    AplicarEscala((int)d);
                }
            }
            catch { }
            Application.AddMessageFilter(this);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            Application.RemoveMessageFilter(this);
            base.OnHandleDestroyed(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            RestaurarDpi();
        }

        // ---------- rodinha do mouse: vale para o controle sob o cursor, mesmo sem foco ----------
        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x020A || !IsHandleCreated || !Visible) return false;
            long lp = m.LParam.ToInt64();
            PONTO p = new PONTO(); p.x = (short)(lp & 0xFFFF); p.y = (short)((lp >> 16) & 0xFFFF);
            IntPtr h = WindowFromPoint(p);
            Control c = h == IntPtr.Zero ? null : Control.FromHandle(h);
            if (c == null || c.FindForm() != this) return false;
            ControleBase cb = c as ControleBase;
            if (cb == null) return false;
            int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
            cb.RodaDoMouse(delta);
            return true;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84)   // WM_NCHITTEST: barra de titulo arrasta a janela
            {
                long lp = m.LParam.ToInt64();
                Point p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                if (p.Y >= 0 && p.Y < Tema.Px(AlturaTitulo) && p.X >= 0 && p.X < ClientSize.Width && !rcMin.Contains(p) && !rcFechar.Contains(p))
                { m.Result = (IntPtr)2; return; }
            }
            else if (m.Msg == 0x02E0)   // WM_DPICHANGED
            {
                int dpi = (int)(m.WParam.ToInt64() & 0xFFFF);
                try
                {
                    RECT r = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                    SetBounds(r.l, r.t, r.r - r.l, r.b - r.t);
                }
                catch { }
                AplicarEscala(dpi);
                m.Result = IntPtr.Zero; return;
            }
            base.WndProc(ref m);
        }

        // ---------- fundo e barra de titulo ----------
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (Acrilico && !ModoFoto)
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                using (SolidBrush b = new SolidBrush(Color.FromArgb(205, 27, 29, 36))) g.FillRectangle(b, ClientRectangle);
                g.CompositingMode = CompositingMode.SourceOver;
            }
            else
                using (SolidBrush b = new SolidBrush(Tema.FundoSolido)) g.FillRectangle(b, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics; Tema.Qualidade(g);
            float th = Tema.Pxf(AlturaTitulo);
            Tema.Escrever(g, Tema.IcFone, Tema.Fonte("icone", 17), Tema.Voz, new RectangleF(Tema.Pxf(20), 0, Tema.Pxf(24), th), StringAlignment.Center, StringAlignment.Center, true);
            Tema.Escrever(g, TituloJanela, Tema.Fonte("semi", 14), Tema.Texto, new RectangleF(Tema.Pxf(52), 0, ClientSize.Width * 0.6f, th), StringAlignment.Near, StringAlignment.Center, true);
            if (btnHover == 1) using (SolidBrush b = new SolidBrush(Color.FromArgb(28, 255, 255, 255))) g.FillRectangle(b, rcMin);
            if (btnHover == 2) using (SolidBrush b = new SolidBrush(Color.FromArgb(220, 196, 43, 28))) g.FillRectangle(b, rcFechar);
            Font fi = Tema.Fonte("icone", 11);
            Tema.Escrever(g, Tema.IcMinimizar, fi, Tema.Texto, rcMin, StringAlignment.Center, StringAlignment.Center, true);
            Tema.Escrever(g, Tema.IcFechar, fi, Tema.Texto, rcFechar, StringAlignment.Center, StringAlignment.Center, true);
            using (Pen pen = new Pen(Color.FromArgb(34, 255, 255, 255), 1f)) g.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }

        void Hover(int b) { if (b != btnHover) { btnHover = b; Invalidate(new Rectangle(rcMin.X, 0, rcFechar.Right - rcMin.X, rcFechar.Height)); } }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); Hover(rcFechar.Contains(e.Location) ? 2 : (rcMin.Contains(e.Location) ? 1 : 0)); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hover(0); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (rcFechar.Contains(e.Location)) Close();
            else if (rcMin.Contains(e.Location)) WindowState = FormWindowState.Minimized;
        }

        // ---------- avisos e confirmacao ----------
        public void MostrarAviso(string texto, bool erro) { Toast.Mostrar(texto, erro, erro ? 4500 : 2600); }

        void PosicionarDialogo()
        {
            dlg.Organizar();
            dlg.Location = new Point((ClientSize.Width - dlg.Width) / 2, (ClientSize.Height - dlg.Height) / 2);
        }

        public bool DialogoVisivel { get { return dlg != null; } }

        public void Confirmar(string titulo, string texto, string sim, string nao, Action<bool> resposta)
        {
            if (dlg != null) return;
            dlg = new Dialogo(titulo, texto, sim, nao);
            dlg.Resposta += delegate (bool ok)
            {
                Dialogo d = dlg; dlg = null;
                Controls.Remove(d); d.Dispose();
                DialogoAberto(false);
                if (resposta != null) resposta(ok);
            };
            Controls.Add(dlg);
            PosicionarDialogo();
            dlg.BringToFront();
            DialogoAberto(true);
            dlg.Nao.Focus();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (dlg != null && e.KeyCode == Keys.Escape) { e.Handled = true; dlg.Responder(false); return; }
            base.OnKeyDown(e);
        }

        // imagem da janela inteira (para conferencia visual)
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
        public Bitmap Fotografar()
        {
            Bitmap bmp = new Bitmap(Width, Height);
            bool ok = false;
            try
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    IntPtr dc = g.GetHdc();
                    try { ok = PrintWindow(Handle, dc, 2); } finally { g.ReleaseHdc(dc); }
                }
            }
            catch { ok = false; }
            if (!ok) DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
            return bmp;
        }
    }
}
