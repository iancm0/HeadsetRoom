// Modulo de volume: o Windows manda no volume e a roda do fone fica no maximo (decisao de 06/12/2026).
//  - VolumeUnico: sincroniza as saidas "Astro A50 Game" e "Astro A50 Voice" do Windows (nivel e mudo, nos dois sentidos).
//  - TeclasVolume: "toma" as teclas de volume quando a saida padrao e um Astro A50 (so entao), para o aviso nativo
//    do Windows nao aparecer; o popup de vidro aparece no lugar.
// Nenhuma das duas pecas usa HID nem fala com o fone (so Core Audio do Windows).
using System;
using HeadsetRoom.Audio;
using HeadsetRoom.Interface;

namespace HeadsetRoom.Modulos
{
    public sealed class ModuloVolume : IModulo
    {
        ContextoApp ctx;
        bool volumeLigado, teclasLigadas;
        Action<int, bool> aoMudarVolume;
        Action<int, bool> aoUsarTecla;

        public string Nome { get { return "volume"; } }

        // Os ajustes de volume sao lidos so ao iniciar (mudou o arquivo? reinicie o HeadsetRoom).
        public void Iniciar(ContextoApp c)
        {
            ctx = c;
            Ajustes a = c.Ajustes;
            VidroOsd.Log = ctx.Log;                      // popup: exibido / falhas, com pilha completa
            TeclasVolume.Log = ctx.Log;                  // gancho: instalado/falhou, saida padrao, filtro, teclas
            VidroOsd.Iniciar();

            // MostrarVolume ja repassa para a thread da interface por dentro, entao pode ser chamado de qualquer thread
            aoMudarVolume = delegate (int pct, bool mudo) { if (ctx.Ajustes.Popups.Volume) VidroOsd.MostrarVolume(pct / 100.0, mudo, 1800); };

            if (a.Volume.SincronizarGameVoice)
            {
                VolumeUnico.SaidaLog = ctx.Log;          // as linhas dele vao para o log unico
                VolumeUnico.VolumeMudou += aoMudarVolume;
                VolumeUnico.Iniciar("sincronizar", 1.0, true, true, a.Volume.SincronizarMudo, null);
                volumeLigado = true;
            }

            if (a.Volume.TomarTeclas)
            {
                if (a.Volume.AceitarTeclasInjetadas) TeclasVolume.AceitarInjetadas = true;
                aoUsarTecla = aoMudarVolume;             // chamada dupla na mesma tecla e inofensiva (so atualiza o alvo)
                TeclasVolume.TeclaUsada += aoUsarTecla;
                teclasLigadas = TeclasVolume.Ligar();    // na thread da interface (precisa do laco de mensagens)
                if (!teclasLigadas) { TeclasVolume.TeclaUsada -= aoUsarTecla; ctx.Log("volume: nao consegui tomar as teclas de volume"); }
            }
            ctx.Log("volume: sincronizar=" + volumeLigado + " teclas=" + teclasLigadas);
        }

        public void Parar()
        {
            try { if (teclasLigadas) { TeclasVolume.TeclaUsada -= aoUsarTecla; TeclasVolume.Desligar(); teclasLigadas = false; } }
            catch (Exception ex) { if (ctx != null) ctx.Log("volume: erro ao desligar teclas: " + ex.Message); }
            try { if (volumeLigado) { VolumeUnico.VolumeMudou -= aoMudarVolume; VolumeUnico.Parar(); volumeLigado = false; } }
            catch (Exception ex) { if (ctx != null) ctx.Log("volume: erro ao parar: " + ex.Message); }
        }
    }
}
