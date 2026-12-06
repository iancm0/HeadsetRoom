// Modulo de teste: imita o que o icone de bateria e os popups vao fazer (LerMix a cada 0,5 s, LerBateria a cada 5 s),
// para provar que ficam convivendo com o painel no mesmo dono do fone sem "ocupado". So liga com --teste-icone.
using System;
using System.Threading;

namespace HeadsetRoom.Modulos
{
    public sealed class ModuloTesteIcone : IModulo
    {
        ContextoApp ctx; Thread fio; ManualResetEvent parar = new ManualResetEvent(false);
        int mixOk, mixFalha, batOk, batFalha;

        public string Nome { get { return "teste-icone"; } }

        public void Iniciar(ContextoApp c)
        {
            ctx = c;
            fio = new Thread(Laco);
            fio.IsBackground = true; fio.Name = "teste-icone";
            fio.Start();
        }

        public void Parar()
        {
            parar.Set();
            if (fio != null) fio.Join(3000);
            Resumo("resumo final");
        }

        void Resumo(string titulo)
        {
            ctx.Log("teste-icone " + titulo + ": mix ok=" + mixOk + " falhas=" + mixFalha + " | bateria ok=" + batOk + " falhas=" + batFalha);
        }

        void Laco()
        {
            int ticks = 0;
            DateTime proxResumo = DateTime.Now.AddSeconds(30);
            while (!parar.WaitOne(500))
            {
                IFone f = ctx.Fone;
                if (f == null) continue;
                try
                {
                    if (f.LerMix() >= 0) mixOk++; else mixFalha++;
                    if (ticks % 10 == 0)
                    {
                        bool carregando;
                        if (f.LerBateria(out carregando) >= 0) batOk++; else batFalha++;
                    }
                }
                catch (Exception ex) { mixFalha++; ctx.Log("teste-icone: excecao " + ex.Message); }
                ticks++;
                if (DateTime.Now >= proxResumo) { Resumo("parcial"); proxResumo = DateTime.Now.AddSeconds(30); }
            }
        }
    }
}
