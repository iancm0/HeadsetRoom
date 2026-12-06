// Aplicativo: icone na bandeja + menu + deteccao do fone + ciclo de vida dos modulos.
// Um processo so. Nenhuma frente abre a base USB: todas passam por ctx.Fone.
//
// Opcoes de linha de comando:
//   --demo              o driver simula o fone (NAO abre o USB)
//   --abrir-painel      abre o painel assim que o fone for achado
//   --sair-em N         fecha sozinho depois de N segundos (teste)
//   --config caminho    outro ajustes.json
//   --log caminho       outro arquivo de log
//   --teste-icone       liga o modulo de teste de leituras
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using HeadsetRoom.Interface;

namespace HeadsetRoom
{
    public static class Aplicativo
    {
        public const string Nome = "HeadsetRoom";

        static ContextoApp ctx;
        static List<IModulo> modulos = new List<IModulo>();
        static List<IModeloFone> modelos;
        static readonly Dictionary<string, IFone> fonesCriados = new Dictionary<string, IFone>();
        static Thread vigia; static readonly ManualResetEvent paraVigia = new ManualResetEvent(false);
        static bool abrirPainelPendente; static bool modulosIniciados;
        static NotifyIcon bandeja; static ContextMenuStrip menu;
        static System.Windows.Forms.Timer relogioSair;

        static string Arg(string[] a, string nome)
        {
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == nome) return a[i + 1];
            return null;
        }

        public static string Versao()
        {
            try
            {
                object[] attrs = typeof(Aplicativo).Assembly.GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false);
                if (attrs.Length > 0)
                {
                    string v = ((AssemblyInformationalVersionAttribute)attrs[0]).InformationalVersion;
                    int mais = v.IndexOf('+');
                    return mais >= 0 ? v.Substring(0, mais) : v;
                }
            }
            catch (Exception) { }
            return "0.1.1";
        }

        public static int Executar(string[] args)
        {
            ApplicationConfigurationInicial();

            string cfg = Arg(args, "--config");
            string caminhoAjustes = string.IsNullOrEmpty(cfg) ? Ajustes.CaminhoPadrao() : cfg;
            string logArg = Arg(args, "--log");
            LogApp log = new LogApp(string.IsNullOrEmpty(logArg) ? LogApp.CaminhoPadrao() : logArg);

            ctx = new ContextoApp(log);
            ctx.ModoDemo = Array.IndexOf(args, "--demo") >= 0;
            ctx.CaminhoAjustes = caminhoAjustes;
            ctx.Log("=== HeadsetRoom " + Versao() + " iniciado" + (ctx.ModoDemo ? " (DEMO)" : "") + " args: " + string.Join(" ", args));
            Ajustes.Garantir(caminhoAjustes, ctx.Log);

            Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e) { ctx.Log("erro na interface: " + e.Exception); };
            AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e) { ctx.Log("erro nao tratado: " + e.ExceptionObject); ctx.LogInterno.Descarregar(); };

            // controle invisivel: da a thread da interface para NaTela
            Control marionete = new Control();
            IntPtr hm = marionete.Handle;
            ctx.Marionete = marionete;

            // bandeja
            menu = new ContextMenuStrip();
            menu.Opening += delegate (object s, System.ComponentModel.CancelEventArgs e) { MontarMenu(); };
            bandeja = new NotifyIcon();
            Icon icone = IconeApp.Carregar();
            bandeja.Icon = icone != null ? icone : SystemIcons.Application;       // generico ate o modulo de bateria definir o dele
            bandeja.Text = Nome;
            bandeja.ContextMenuStrip = menu;
            bandeja.Visible = true;
            bandeja.MouseDoubleClick += delegate (object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) AbrirPainel(); };
            ctx.Bandeja = bandeja;

            // modelos e modulos
            modelos = Registro.Modelos();
            modulos = Registro.Modulos(args);
            ctx.FoneMudou += FoneMudou;
            // --aceitar-teclas-injetadas: so para teste (SendInput/keybd_event); no uso normal o gancho ignora teclas injetadas por software
            if (Array.IndexOf(args, "--aceitar-teclas-injetadas") >= 0) { HeadsetRoom.Audio.TeclasVolume.AceitarInjetadas = true; ctx.Log("TESTE: --aceitar-teclas-injetadas ligado"); }
            abrirPainelPendente = Array.IndexOf(args, "--abrir-painel") >= 0;

            // primeira deteccao antes de iniciar os modulos (assim ja encontram ctx.Fone pronto, se houver)
            Detectar();
            IniciarModulos();

            vigia = new Thread(VigiarFone);
            vigia.IsBackground = true; vigia.Name = "vigia-fone";
            vigia.Start();

            string sair = Arg(args, "--sair-em");
            int segs;
            if (sair != null && int.TryParse(sair, out segs) && segs > 0)
            {
                relogioSair = new System.Windows.Forms.Timer();
                relogioSair.Interval = segs * 1000;
                relogioSair.Tick += delegate { relogioSair.Stop(); ctx.Log("--sair-em: tempo acabou, encerrando"); Application.ExitThread(); };
                relogioSair.Start();
            }

            // --simular-aviso-bateria N: mostra o popup de bateria com N% depois de 3 s (so para teste; nao le nem grava nada no fone)
            string simular = Arg(args, "--simular-aviso-bateria");
            int pctSim;
            if (simular != null && int.TryParse(simular, out pctSim) && pctSim >= 0 && pctSim <= 100)
            {
                System.Windows.Forms.Timer relogioSim = new System.Windows.Forms.Timer();
                relogioSim.Interval = 3000;
                relogioSim.Tick += delegate { relogioSim.Stop(); relogioSim.Dispose(); ctx.Log("--simular-aviso-bateria: " + pctSim + "%"); VidroOsd.MostrarBateria(pctSim, 4000); };
                relogioSim.Start();
            }

            if (abrirPainelPendente && ctx.Fone != null) { abrirPainelPendente = false; AbrirPainel(); }

            Application.Run(new ApplicationContext());

            // encerramento: modulos (volume, teclas...), depois solta o fone
            ctx.Log("encerrando...");
            paraVigia.Set();
            foreach (IModulo m in modulos) { try { m.Parar(); } catch (Exception ex) { ctx.Log("erro ao parar " + m.Nome + ": " + ex.Message); } }
            bandeja.Visible = false; bandeja.Dispose(); menu.Dispose(); marionete.Dispose();
            foreach (IFone f in fonesCriados.Values) { try { f.Liberar(); } catch (Exception) { } }
            ctx.Log("=== HeadsetRoom encerrado");
            ctx.LogInterno.Descarregar();
            return 0;
        }

        static void ApplicationConfigurationInicial()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
        }

        // ------------------------------------------------------------ deteccao
        static void Detectar()
        {
            try
            {
                IFone atual = ctx.Fone;
                if (atual != null)
                {
                    if (atual.Conectado) return;
                    ctx.Log("fone " + atual.Modelo + " desconectou");
                    ctx.DefinirFone(null);
                }
                foreach (IModeloFone m in modelos)
                {
                    IFone f;
                    if (!fonesCriados.TryGetValue(m.Nome, out f)) { f = m.Criar(ctx); fonesCriados[m.Nome] = f; }
                    bool ok = false;
                    try { ok = f.Conectado || f.Conectar(); } catch (Exception ex) { ctx.Log("erro ao conectar " + m.Nome + ": " + ex.Message); }
                    if (ok) { ctx.Log("fone detectado: " + f.Modelo); ctx.DefinirFone(f); return; }
                }
            }
            catch (Exception ex) { ctx.Log("erro na deteccao: " + ex.Message); }
        }

        static void VigiarFone()
        {
            // a cada 5 s: se caiu ou ainda nao achou, tenta de novo (fora da thread da interface)
            while (!paraVigia.WaitOne(5000)) Detectar();
        }

        static void FoneMudou(object s, EventArgs e)
        {
            // pode vir da thread da vigia: leva para a interface
            ctx.NaTela(delegate
            {
                if (ctx.Fone != null && abrirPainelPendente) { abrirPainelPendente = false; AbrirPainel(); }
                if (ctx.Fone != null) IniciarModulos();
            });
        }

        static void IniciarModulos()
        {
            if (modulosIniciados) return;
            modulosIniciados = true;
            foreach (IModulo m in modulos)
            {
                try { m.Iniciar(ctx); ctx.Log("modulo iniciado: " + m.Nome); }
                catch (Exception ex) { ctx.Log("erro ao iniciar modulo " + m.Nome + ": " + ex); }
            }
        }

        // ------------------------------------------------------------ interface
        static void AbrirPainel()
        {
            IFone f = ctx.Fone;
            if (f == null || !f.Conectado)
            {
                ctx.Log("abrir painel: nenhum fone conectado");
                MessageBox.Show("Não encontrei o fone. Confira se a base está ligada no USB; o HeadsetRoom tenta de novo sozinho a cada 5 segundos.",
                    Nome, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!f.TemPainel) { MessageBox.Show("Este modelo ainda não tem painel.", Nome, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            try { f.AbrirPainel(); }
            catch (Exception ex) { ctx.Log("erro ao abrir painel: " + ex); }
        }

        static void MontarMenu()
        {
            menu.Items.Clear();

            ToolStripMenuItem estado = new ToolStripMenuItem(ctx.TextoEstado);
            estado.Enabled = false;
            menu.Items.Add(estado);

            ToolStripMenuItem abrir = new ToolStripMenuItem("Abrir painel");
            abrir.Click += delegate { AbrirPainel(); };
            menu.Items.Add(abrir);
            menu.Items.Add(new ToolStripSeparator());

            // itens dos modulos (Atualizar bateria, Reaplicar ajustes...)
            foreach (ContextoApp.ItemMenu it in ctx.ItensMenu())
            {
                if (it.Separador) { menu.Items.Add(new ToolStripSeparator()); continue; }
                ToolStripMenuItem novo = new ToolStripMenuItem(it.Texto);
                Action acao = it.Acao;
                novo.Click += delegate { try { if (acao != null) acao(); } catch (Exception ex) { ctx.Log("erro no menu: " + ex.Message); } };
                menu.Items.Add(novo);
            }

            ToolStripMenuItem inicio = new ToolStripMenuItem("Iniciar com o Windows");
            inicio.Checked = InicioComWindows.Ativo();
            inicio.Click += delegate { AlternarInicio(); };
            menu.Items.Add(inicio);

            ToolStripMenuItem pasta = new ToolStripMenuItem("Abrir pasta de ajustes");
            pasta.Click += delegate
            {
                try
                {
                    string dir = Path.GetDirectoryName(Path.GetFullPath(ctx.CaminhoAjustes));
                    Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = false });
                }
                catch (Exception ex) { ctx.Log("abrir pasta: " + ex.Message); }
            };
            menu.Items.Add(pasta);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem sobre = new ToolStripMenuItem("Sobre o HeadsetRoom");
            sobre.Click += delegate { MostrarSobre(); };
            menu.Items.Add(sobre);

            ToolStripMenuItem sair = new ToolStripMenuItem("Sair");
            sair.Click += delegate { Application.ExitThread(); };
            menu.Items.Add(sair);
        }

        static void AlternarInicio()
        {
            try
            {
                if (InicioComWindows.Ativo()) { InicioComWindows.Desativar(); ctx.Log("iniciar com o Windows: desligado"); }
                else { InicioComWindows.Ativar(); ctx.Log("iniciar com o Windows: ligado (" + InicioComWindows.CaminhoAtalho() + ")"); }
            }
            catch (Exception ex)
            {
                ctx.Log("iniciar com o Windows: erro " + ex.Message);
                MessageBox.Show("Não consegui mudar essa opção: " + ex.Message, Nome, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        static void MostrarSobre()
        {
            string texto = Nome + " " + Versao() + "\r\n\r\n" +
                "Controle não oficial para fones na bandeja do Windows (compatível com Astro A50 Gen 4).\r\n" +
                "Projeto não oficial, sem vínculo com Logitech/ASTRO.\r\n\r\n" +
                "Protocolo do A50 Gen 4 baseado no A50 Control (demoriaan, licença MIT).\r\n" +
                "Efeito de vidro inspirado na biblioteca backdrop (Kyant0).\r\n" +
                "Licença MIT. © 2026 HeadsetRoom contributors.\r\n\r\n" +
                "Ajustes: " + ctx.CaminhoAjustes + "\r\nLog: " + ctx.CaminhoLog;
            MessageBox.Show(texto, "Sobre o " + Nome, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
