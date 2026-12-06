// Modelo Astro A50 Gen 4 (9886:002C): adapta o DonoA50 (driver) para a interface IFone do aplicativo.
using System;

namespace HeadsetRoom.Modelos.A50Gen4
{
    public sealed class ModeloA50Gen4 : IModeloFone
    {
        public string Nome { get { return "Astro A50 Gen 4"; } }
        public ushort Vid { get { return 0x9886; } }
        public ushort Pid { get { return 0x002C; } }
        public IFone Criar(ContextoApp ctx) { return new FoneA50Gen4(ctx); }
    }

    public sealed class FoneA50Gen4 : IFone
    {
        readonly ContextoApp ctx;
        readonly DonoA50 dono;

        public FoneA50Gen4(ContextoApp ctx)
        {
            this.ctx = ctx;
            dono = DonoA50.Instancia;
            if (ctx.ModoDemo) dono.ModoDemo = true;       // --demo: simulador, nao abre o USB
            dono.Log += delegate (string s) { ctx.Log(s); };
            dono.ConexaoMudou += delegate (object o, EventArgs e) { EventHandler h = ConexaoMudou; if (h != null) h(this, e); };
        }

        public string Modelo { get { return "Astro A50 Gen 4"; } }
        public bool Conectado { get { return dono.Conectado; } }
        public bool Conectar() { return dono.Conectar(); }
        public int LerBateria(out bool carregando) { return dono.LerBateria(out carregando); }
        public int LerMix() { return dono.LerMix(); }
        public bool LerStatus(out bool naBase, out bool ligado) { return dono.LerStatus(out naBase, out ligado); }
        public event EventHandler ConexaoMudou;
        public bool TemPainel { get { return true; } }
        public void Liberar() { dono.Desconectar(); }

        // ajustes.json (escala 0-100%) -> driver. O driver ja trabalha em 0-100, entao nao ha conversao de escala.
        //   sidetone / microfone : 0-100 direto (valores fora da faixa sao recusados, nao cortados)
        //   filtro_ruido         : 0 Streaming, 1 Noturno, 2 Casa, 3 Torneio (modos do driver)
        //   eq_preset            : 1..3 (slot do equalizador)
        // Historico: a versao antiga (HeadsetControl) usava 0-128, filtro 0..2 e preset 0..2; o ajustes.json novo NAO e compativel.
        public bool AplicarAjuste(string chave, int valor)
        {
            if (chave == null) return false;
            switch (chave)
            {
                case "sidetone":
                    if (valor < 0 || valor > 100) return false;
                    return dono.DefinirSidetone(valor);
                case "microfone":
                    if (valor < 0 || valor > 100) return false;
                    return dono.DefinirMicVolume(valor);
                case "filtro_ruido":
                    if (valor < 0 || valor > 3) return false;
                    return dono.DefinirFiltroRuido(valor);
                case "eq_preset":
                    if (valor < 1 || valor > 3) return false;
                    return dono.DefinirPresetAtivo(valor);
            }
            return false;
        }

        public void AbrirPainel()
        {
            PainelA50Gen4.Abrir(dono);
            ctx.Log("painel aberto");
        }
    }
}
