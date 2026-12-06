// Contratos do HeadsetRoom: o que um fone, um modelo de fone e um modulo precisam ter.
// Regra de ouro: NENHUMA parte do programa abre a base USB do fone por conta propria.
// Tudo passa por ctx.Fone (IFone), que serializa os pedidos (um por vez) para as leituras nao se corromperem.
using System;

namespace HeadsetRoom
{
    // Qualquer modelo de fone (A50 Gen 4, outro no futuro) implementa isto.
    public interface IFone
    {
        string Modelo { get; }
        bool Conectado { get; }
        bool Conectar();
        int LerBateria(out bool carregando);      // 0..100, -1 se falhar
        int LerMix();                             // 0..255 (0 = voz, 255 = jogo), -1 se falhar OU se o modelo nao tiver
        bool LerStatus(out bool naBase, out bool ligado);
        event EventHandler ConexaoMudou;
        bool TemPainel { get; }
        void AbrirPainel();                       // chamar na thread da interface (ctx.NaTela)
        void Liberar();                           // ao sair: solta a base USB

        // Aplica UM ajuste no fone. Chaves e escalas sao as do ajustes.json (secao "fone"), SEMPRE em 0-100%:
        //   "sidetone"     0-100
        //   "microfone"    0-100
        //   "filtro_ruido" 0..3 (0 Streaming, 1 Noturno, 2 Casa, 3 Torneio) - modos do driver
        //   "eq_preset"    1..3 (slot do equalizador)
        // Retorna false se a chave nao existir no modelo, o valor for invalido ou o fone nao confirmar.
        // (valor null no ajustes.json = "nao mexer": quem chama simplesmente nao chama.)
        bool AplicarAjuste(string chave, int valor);
    }

    // Um modelo "sabe" qual USB procurar e como criar o IFone dele.
    public interface IModeloFone
    {
        string Nome { get; }
        ushort Vid { get; }                       // informativo
        ushort Pid { get; }                       // informativo
        IFone Criar(ContextoApp ctx);
    }

    // Uma frente (bateria, popups, volume...) vira um modulo.
    public interface IModulo
    {
        string Nome { get; }
        void Iniciar(ContextoApp ctx);   // chamado na thread da interface, depois da primeira deteccao do fone
        void Parar();                    // chamado ao sair
    }
}
