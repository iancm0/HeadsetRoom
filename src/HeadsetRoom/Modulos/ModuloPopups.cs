// Modulo de popups: aviso de vidro do mix Voz/Jogo (rodinha do fone).
// Le ctx.Fone.LerMix ~2 vezes por segundo (NAO aumentar), numa thread de fundo; quando o valor muda, mostra o popup.
// Os popups de volume e de bateria sao disparados pelos modulos de volume e de bateria (todos usam o VidroOsd).
using System;
using System.Threading;
using HeadsetRoom.Interface;

namespace HeadsetRoom.Modulos
{
    public sealed class ModuloPopups : IModulo
    {
        ContextoApp ctx; Thread fio;
        readonly ManualResetEvent parar = new ManualResetEvent(false);

        public string Nome { get { return "popups"; } }

        public void Iniciar(ContextoApp c)
        {
            ctx = c;
            VidroOsd.Log = ctx.Log;
            VidroOsd.Iniciar();     // obrigatorio antes de qualquer Mostrar*, na thread da interface
            fio = new Thread(Laco);
            fio.IsBackground = true; fio.Name = "popups-mix";
            fio.Start();
        }

        public void Parar()
        {
            parar.Set();
            if (fio != null) fio.Join(3000);
        }

        void Laco()
        {
            int ultimo = -1;
            IFone foneAnterior = null;
            DateTime proximaSondagem = DateTime.MinValue;
            while (!parar.WaitOne(500))
            {
                try
                {
                    IFone f = ctx.Fone;
                    if (f == null || !f.Conectado) { ultimo = -1; foneAnterior = null; continue; }
                    if (!object.ReferenceEquals(f, foneAnterior)) { foneAnterior = f; ultimo = -1; }

                    // fone desligado: so sonda a cada 5 s (nao martela o USB); a primeira leitura valida vira o ponto de partida, sem popup
                    if (!ctx.FoneLigado)
                    {
                        if (DateTime.Now < proximaSondagem) continue;
                        proximaSondagem = DateTime.Now.AddSeconds(5);
                        ultimo = -1;
                    }

                    int v = f.LerMix();     // 0 (voz) .. 255 (jogo); bloqueia ate ~1 s: por isso esta thread
                    if (v < 0) continue;
                    if (ultimo >= 0 && v != ultimo && ctx.Ajustes.Popups.Mix) MostrarMix(v);
                    ultimo = v;
                }
                catch (Exception ex) { ctx.Log("popups: erro: " + ex.Message); }
            }
        }

        // ESCALA DO MIX (conferir no fone real):
        //  - driver (LerMix): 0 = tudo Voz ... 255 = tudo Jogo.
        //  - VidroOsd.Mostrar(pos): pos 0 = tudo Jogo, 1 = tudo Voz.
        //  Por isso pos = 1 - mix/255. (O LEIAME-app.md antigo dizia mix/255, o que INVERTERIA o lado.)
        //  Se no fone real o lado vier trocado, ligue "popups.mix_invertido" no ajustes.json.
        void MostrarMix(int mix)
        {
            double pos = 1.0 - mix / 255.0;
            if (ctx.Ajustes.Popups.MixInvertido) pos = 1.0 - pos;
            VidroOsd.Mostrar(pos, 1800);
        }
    }
}
