// Contexto entregue aos modulos: fone, log, ajustes, menu, icone da bandeja, acesso a thread da interface.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace HeadsetRoom
{
    public sealed class ContextoApp
    {
        public class ItemMenu { public string Texto; public Action Acao; public bool Separador; }

        readonly object travaMenu = new object();
        readonly object travaAjustes = new object();
        readonly List<ItemMenu> itens = new List<ItemMenu>();
        LogApp log;
        Ajustes ajustes;

        public string CaminhoAjustes;      // %APPDATA%\HeadsetRoom\ajustes.json (ou --config)
        public bool ModoDemo;              // --demo: o driver simula o fone, nao abre o USB

        IFone fone;
        public IFone Fone { get { return fone; } }              // null quando nao ha fone/base conectada
        public event EventHandler FoneMudou;

        // O modulo de bateria diz se o fone esta ligado (true ate se saber). Quem le o fone com frequencia
        // (popups do mix) pode pular as leituras enquanto estiver desligado.
        public volatile bool FoneLigado = true;

        // usados pelo nucleo (Aplicativo); modulos nao precisam mexer
        internal Control Marionete;                       // controle invisivel que da acesso a thread da interface
        internal NotifyIcon Bandeja;
        internal string TextoEstado = "HeadsetRoom";      // linha de estado do menu

        internal ContextoApp(LogApp log) { this.log = log; }

        public string CaminhoLog { get { return log.Caminho; } }
        internal LogApp LogInterno { get { return log; } }

        internal void DefinirFone(IFone f)
        {
            if (object.ReferenceEquals(fone, f)) return;
            fone = f;
            EventHandler h = FoneMudou;
            if (h != null) { try { h(this, EventArgs.Empty); } catch (Exception ex) { Log("erro em FoneMudou: " + ex.Message); } }
        }

        // Escreve no log com data/hora (linhas repetidas sao agrupadas).
        public void Log(string texto) { log.Escrever(texto); }

        // ---- ajustes (cache; RecarregarAjustes le o arquivo de novo)
        public Ajustes Ajustes
        {
            get
            {
                lock (travaAjustes)
                {
                    if (ajustes == null) ajustes = Ajustes_Carregar();
                    return ajustes;
                }
            }
        }
        public Ajustes RecarregarAjustes()
        {
            lock (travaAjustes) { ajustes = Ajustes_Carregar(); return ajustes; }
        }
        Ajustes Ajustes_Carregar() { return HeadsetRoom.Ajustes.Carregar(CaminhoAjustes, Log); }

        // ---- menu da bandeja: itens de modulo ficam entre "Abrir painel" e os itens fixos do aplicativo
        public void AdicionarMenu(string texto, Action acao)
        {
            ItemMenu m = new ItemMenu(); m.Texto = texto; m.Acao = acao;
            lock (travaMenu) { itens.Add(m); }
        }
        public void AdicionarSeparador()
        {
            ItemMenu m = new ItemMenu(); m.Separador = true;
            lock (travaMenu) { itens.Add(m); }
        }
        internal ItemMenu[] ItensMenu() { lock (travaMenu) { return itens.ToArray(); } }

        // Texto da primeira linha do menu (ex.: "Bateria 93% · carregando"). Seguro de qualquer thread.
        public void DefinirEstado(string texto) { if (texto != null) TextoEstado = texto; }

        // Troca o icone/dica da bandeja (icone null = so a dica). Quem passa o icone e dono dele e o libera.
        public void DefinirIconeBandeja(Icon icone, string dica)
        {
            NaTela(delegate
            {
                if (Bandeja == null) return;
                if (icone != null) Bandeja.Icon = icone;
                if (dica != null) Bandeja.Text = dica.Length > 63 ? dica.Substring(0, 63) : dica;   // limite do Windows
            });
        }

        // Balao curto da bandeja (so para confirmacoes; avisos de bateria usam o popup de vidro).
        public void Aviso(string titulo, string texto)
        {
            NaTela(delegate { if (Bandeja != null) Bandeja.ShowBalloonTip(3000, titulo, texto, ToolTipIcon.Info); });
        }

        // Executa na thread da interface (segura de qualquer thread).
        public void NaTela(Action a)
        {
            Control c = Marionete;
            if (c == null || c.IsDisposed || !c.IsHandleCreated) return;
            try
            {
                if (c.InvokeRequired) c.BeginInvoke(a); else a();
            }
            catch (Exception ex) { Log("NaTela falhou: " + ex.Message); }
        }
    }
}
