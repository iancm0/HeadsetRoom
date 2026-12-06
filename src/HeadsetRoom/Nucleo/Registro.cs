// REGISTRO: o unico lugar para plugar fones novos e modulos novos.
using System;
using System.Collections.Generic;
using HeadsetRoom.Modelos.A50Gen4;
using HeadsetRoom.Modulos;

namespace HeadsetRoom
{
    public static class Registro
    {
        // MODELOS DE FONE. Um fone novo = driver novo + tela nova + uma linha aqui (ver docs\ARQUITETURA.md).
        // O aplicativo percorre a lista na ordem e fica com o primeiro que conectar.
        public static List<IModeloFone> Modelos()
        {
            List<IModeloFone> l = new List<IModeloFone>();
            l.Add(new ModeloA50Gen4());                 // Astro A50 Gen 4 (9886:002C)
            // l.Add(new ModeloOutroFone());             // <- FONE FUTURO entra aqui
            return l;
        }

        // MODULOS (frentes). Cada um recebe o ContextoApp e usa ctx.Fone. Ordem = ordem no menu.
        public static List<IModulo> Modulos(string[] args)
        {
            List<IModulo> l = new List<IModulo>();
            l.Add(new ModuloBateria());                 // icone de bateria + reaplicar ajustes ao (re)conectar
            l.Add(new ModuloPopups());                  // popups de vidro do mix Voz/Jogo
            l.Add(new ModuloVolume());                  // volume unico (Game/Voice) + teclas + popup de volume
            if (Array.IndexOf(args, "--teste-icone") >= 0) l.Add(new ModuloTesteIcone());   // so para teste
            return l;
        }
    }
}
