// Modulo de bateria: icone na bandeja (bateria em pe que esvazia), dica com o %, aviso de bateria baixa (popup de vidro)
// e reaplicacao dos ajustes ao iniciar e sempre que o fone reconecta. Porte do bandeja-a50.ps1.
//
// CORRECAO DO BUG DA BATERIA FALSA (medida em 06/12/2026): leitura corrompida (ex.: nivel 2%) vinha quando dois
// programas falavam com a base ao mesmo tempo. Aqui:
//  1. Dono unico do fone: tudo passa por ctx.Fone, que faz UM pedido por vez (fila do driver).
//  2. So confia em leitura completa: se o status ou a bateria falhar, a leitura e "ruim" e o ultimo valor e mantido.
//  3. Estas leituras precisam ser CONFIRMADAS por uma segunda leitura 5 s depois antes de mudar o icone ou avisar:
//     leitura ruim/falha; "desligado" quando estava conectado; queda de mais de 15 pontos; nivel que dispararia
//     um aviso de bateria. Se a segunda nao confirmar, a primeira e descartada.
//  4. Apos 3 leituras ruins seguidas, a dica mostra "(leitura instavel)".
//  5. Tudo que for anormal (anomalia, confirmacao, descarte, aviso exibido) vai para o log.
// So leituras CONFIRMADAS alimentam o AvisoBateria.Checar.
//
// Cadencia: uma leitura a cada 60 s (nao aumentar: cada leitura usa o USB do fone).
using System;
using System.Drawing;
using System.Threading;
using HeadsetRoom.Interface;

namespace HeadsetRoom.Modulos
{
    public sealed class ModuloBateria : IModulo
    {
        enum Estado { Boa, Ruim, Desligado, SemBase }

        sealed class Leitura
        {
            public Estado Estado;
            public int Nivel = -1;
            public bool Carregando;
            public string Bruto = "";
            public bool Ok { get { return Estado == Estado.Boa; } }
        }

        // internal static (e nao const) so para o teste do filtro poder encurtar os tempos; em producao: 60 s e 5 s
        internal static int IntervaloMs = 60000;      // leitura normal
        internal static int ConferenciaMs = 5000;     // segunda leitura de uma suspeita
        const int QuedaSuspeita = 15;       // pontos

        ContextoApp ctx;
        Thread fio;
        readonly ManualResetEvent parar = new ManualResetEvent(false);
        readonly AutoResetEvent atualizar = new AutoResetEvent(false);
        readonly object travaAjustes = new object();
        IconeNativo iconeAtual;

        // estado do filtro (so a thread do fio mexe)
        bool conectadoAntes;
        int ultimoNivel = -1;
        string ultimoTxt = "";            // dica da ultima leitura aceita
        string ultimoMenu = "";           // linha do menu da ultima leitura aceita
        bool conferindo; string suspTipo = ""; int suspNivel;
        int ruinsSeguidas; bool instavel;
        int[] avisosConfigurados;

        public string Nome { get { return "bateria"; } }

        public void Iniciar(ContextoApp c)
        {
            ctx = c;
            VidroOsd.Iniciar();                                  // popup de vidro (idempotente; thread da interface)
            ConfigurarAvisos(c.Ajustes.Bateria.Avisos);
            ultimoTxt = Aplicativo.Nome + ": verificando...";
            ultimoMenu = "Verificando...";
            AplicarIcone(-1, IconeBateria.Cinza, ultimoTxt, ultimoMenu);

            c.AdicionarMenu("Atualizar bateria", delegate { atualizar.Set(); });
            c.AdicionarMenu("Reaplicar ajustes", delegate
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    bool ok = ReaplicarAjustes();
                    ctx.Aviso(Aplicativo.Nome, ok ? "Ajustes reaplicados." : "Nenhum ajuste para aplicar (ou o fone não confirmou). Veja o log.");
                });
            });
            c.FoneMudou += delegate { atualizar.Set(); };

            fio = new Thread(Laco);
            fio.IsBackground = true; fio.Name = "bateria";
            fio.Start();
        }

        public void Parar()
        {
            parar.Set();
            if (fio != null) fio.Join(3000);
            IconeNativo velho = iconeAtual; iconeAtual = null;
            if (velho != null) velho.Liberar();
        }

        // ------------------------------------------------------------ laco
        void Laco()
        {
            DateTime proxima = DateTime.Now;     // primeira leitura ja
            WaitHandle[] esperas = new WaitHandle[] { parar, atualizar };
            while (true)
            {
                int ms = (int)Math.Max(0, (proxima - DateTime.Now).TotalMilliseconds);
                int quem = WaitHandle.WaitAny(esperas, ms);
                if (quem == 0) break;
                if (quem == 1)
                {
                    if (conferindo) continue;                // ja ha uma conferencia marcada; deixa seguir
                    proxima = DateTime.Now;                  // atualizar agora
                }
                try { Ciclo(); }
                catch (Exception ex) { ctx.Log("bateria: erro no ciclo: " + ex); }
                proxima = DateTime.Now.AddMilliseconds(conferindo ? ConferenciaMs : IntervaloMs);
            }
        }

        // ------------------------------------------------------------ leitura
        Leitura Ler()
        {
            Leitura r = new Leitura();
            IFone f = ctx.Fone;
            if (f == null || !f.Conectado) { r.Estado = Estado.SemBase; r.Bruto = "sem base/fone conectado"; return r; }
            bool naBase, ligado;
            if (!f.LerStatus(out naBase, out ligado)) { r.Estado = Estado.Ruim; r.Bruto = "LerStatus falhou"; return r; }
            r.Bruto = "naBase=" + naBase + " ligado=" + ligado;
            if (!naBase && !ligado) { r.Estado = Estado.Desligado; return r; }
            bool carregando;
            int n = f.LerBateria(out carregando);
            if (n < 0 || n > 100) { r.Estado = Estado.Ruim; r.Bruto += " bateria=" + n; return r; }
            r.Estado = Estado.Boa; r.Nivel = n; r.Carregando = carregando;
            r.Bruto += " nivel=" + n + (carregando ? " carregando" : "");
            return r;
        }

        // tipo da suspeita ("RUIM", "DESLIGADO", "NIVEL") ou "" se a leitura e normal
        string Suspeita(Leitura r)
        {
            if (r.Estado == Estado.Ruim) return "RUIM";
            if (!r.Ok) return conectadoAntes ? "DESLIGADO" : "";
            if (!r.Carregando)
            {
                if (ultimoNivel >= 0 && (ultimoNivel - r.Nivel) > QuedaSuspeita) return "NIVEL";
                if (AvisoBateria.Pendente(r.Nivel, false) > 0) return "NIVEL";
            }
            return "";
        }

        static string Descr(Leitura r)
        {
            return r.Ok ? r.Nivel + "%" : r.Estado.ToString();
        }

        void Ciclo()
        {
            Leitura st = Ler();

            if (st.Estado == Estado.Ruim) ruinsSeguidas++;
            else
            {
                ruinsSeguidas = 0;
                if (instavel) { instavel = false; ctx.DefinirIconeBandeja(null, ultimoTxt); ctx.DefinirEstado(ultimoMenu); }
            }

            string susp = Suspeita(st);
            bool aplicar = true;
            if (conferindo)
            {
                // esta leitura e a conferencia da suspeita anterior
                conferindo = false;
                string antTipo = suspTipo; int antNivel = suspNivel;
                suspTipo = "";
                if (susp == "")
                {
                    ctx.Log("bateria: leitura descartada (a seguinte foi " + Descr(st) + ")");
                }
                else if (susp == "RUIM")
                {
                    ctx.Log("bateria: leitura ruim de novo, mantendo o ultimo valor | " + st.Bruto);
                    aplicar = false;
                }
                else if (susp == antTipo && (susp != "NIVEL" || Math.Abs(st.Nivel - antNivel) <= 5))
                {
                    ctx.Log("bateria: confirmado: " + Descr(st) + " | " + st.Bruto);
                }
                else
                {
                    // suspeita de outro tipo (ou valor muito diferente): nao da para confirmar; mantem o valor
                    ctx.Log("bateria: conferencia sem confirmacao (" + Descr(st) + "), mantendo o ultimo valor | " + st.Bruto);
                    aplicar = false;
                }
            }
            else if (susp != "")
            {
                // primeira leitura suspeita: nao muda nada, confere em 5 s
                ctx.Log("bateria: leitura fora do normal: " + Descr(st) + " (antes " + (ultimoNivel >= 0 ? ultimoNivel + "%" : "sem leitura valida") + ") | " + st.Bruto + " -> conferindo em 5 s");
                conferindo = true; suspTipo = susp; suspNivel = st.Nivel;
                aplicar = false;
            }

            if (st.Estado == Estado.Ruim && ruinsSeguidas >= 3)
            {
                if (!instavel)
                {
                    instavel = true;
                    ctx.Log("bateria: leitura instavel: " + ruinsSeguidas + " leituras ruins seguidas");
                }
                ctx.DefinirIconeBandeja(null, ultimoTxt + " (leitura instável)");
                ctx.DefinirEstado(ultimoMenu + " (leitura instável)");
            }

            if (!aplicar) return;
            Aplicar(st);
        }

        void Aplicar(Leitura st)
        {
            IFone f = ctx.Fone;
            string modelo = f != null ? f.Modelo : Aplicativo.Nome;
            if (st.Ok)
            {
                int n = st.Nivel;
                string dica = st.Carregando ? modelo + ": " + n + "% (carregando)" : modelo + ": " + n + "%";
                string menu = st.Carregando ? "Bateria " + n + "% · carregando" : "Bateria " + n + "%";
                AplicarIcone(n, IconeBateria.CorPara(n, st.Carregando), dica, menu);
                ultimoTxt = dica; ultimoMenu = menu; ultimoNivel = n;
                ctx.FoneLigado = true;
                if (!conectadoAntes)
                {
                    ctx.Log("bateria: fone conectado (" + n + "%)");
                    conectadoAntes = true;
                    ReaplicarAjustes();
                }
                conectadoAntes = true;

                // so leituras confirmadas chegam aqui
                int aviso = AvisoBateria.Checar(n, st.Carregando);
                if (aviso > 0)
                {
                    bool mostrar = ctx.Ajustes.Popups.Bateria;
                    ctx.Log("bateria: aviso " + (mostrar ? "exibido" : "(popup desligado)") + ": nivel " + aviso + "%, restam " + n + "%");
                    if (mostrar) { VidroOsd.MostrarBateria(n, 4000); }
                }
            }
            else
            {
                string txt = st.Estado == Estado.SemBase ? "Base não encontrada" : "Fone desligado";
                string dica = (f != null ? f.Modelo : Aplicativo.Nome) + ": " + txt.ToLowerInvariant();
                AplicarIcone(-1, IconeBateria.Cinza, dica, txt);
                ultimoTxt = dica; ultimoMenu = txt; ultimoNivel = -1;
                ctx.FoneLigado = st.Estado == Estado.SemBase ? true : false;
                if (conectadoAntes) ctx.Log("bateria: " + txt);
                conectadoAntes = false;
            }
        }

        // ------------------------------------------------------------ icone
        void AplicarIcone(int nivel, Color cor, string dica, string textoMenu)
        {
            IconeNativo novo = IconeBateria.Criar(nivel, cor);
            ctx.DefinirEstado(textoMenu);
            ctx.NaTela(delegate
            {
                ctx.DefinirIconeBandeja(novo.Icone, dica);      // ja estamos na thread da interface: aplica direto
                IconeNativo velho = iconeAtual; iconeAtual = novo;
                if (velho != null) velho.Liberar();
            });
        }

        void ConfigurarAvisos(int[] avisos)
        {
            if (avisos == null) return;
            if (avisosConfigurados != null && System.Linq.Enumerable.SequenceEqual(avisosConfigurados, avisos)) return;
            avisosConfigurados = (int[])avisos.Clone();
            AvisoBateria.Configurar(avisos);
        }

        // ------------------------------------------------------------ ajustes do fone
        // Le o ajustes.json de novo e aplica as chaves nao nulas. Devolve true se algo foi aplicado e confirmado.
        bool ReaplicarAjustes()
        {
            lock (travaAjustes)
            {
                IFone f = ctx.Fone;
                if (f == null) { ctx.Log("ajustes: sem fone para aplicar"); return false; }
                Ajustes a = ctx.RecarregarAjustes();
                string[] chaves = { "sidetone", "microfone", "filtro_ruido", "eq_preset" };
                int?[] valores = { a.Fone.Sidetone, a.Fone.Microfone, a.Fone.FiltroRuido, a.Fone.EqPreset };
                int tentados = 0, feitos = 0;
                for (int i = 0; i < chaves.Length; i++)
                {
                    if (!valores[i].HasValue) continue;
                    tentados++;
                    bool ok = false;
                    try { ok = f.AplicarAjuste(chaves[i], valores[i].Value); }
                    catch (Exception ex) { ctx.Log("ajustes: erro em " + chaves[i] + ": " + ex.Message); }
                    ctx.Log("ajuste " + chaves[i] + "=" + valores[i].Value + (ok ? ": aplicado" : ": NAO confirmado"));
                    if (ok) feitos++;
                }
                if (tentados == 0) ctx.Log("ajustes: nada a aplicar (todas as chaves estao null)");
                else ctx.Log("ajustes: " + feitos + " de " + tentados + " aplicados");
                ConfigurarAvisos(a.Bateria.Avisos);   // acompanha o arquivo (so se mudou: reconfigurar rearma os avisos)
                return tentados > 0 && feitos > 0;
            }
        }
    }
}
