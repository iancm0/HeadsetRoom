// Desenho do icone da bandeja: bateria em pe que esvazia conforme a carga (porte do New-Icone do bandeja-a50.ps1).
// nivel -1 = fone desligado (bateria vazia com um X cinza). Desenho em 32x32 sem suavizacao (pixels nitidos);
// o Windows reduz para o tamanho da bandeja.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace HeadsetRoom.Interface
{
    // Icone criado a partir de um HICON: Liberar() destroi o HICON (o Icon.FromHandle nao faz isso sozinho).
    public sealed class IconeNativo
    {
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        public readonly Icon Icone;
        readonly IntPtr handle;
        bool liberado;

        internal IconeNativo(Icon icone, IntPtr handle) { Icone = icone; this.handle = handle; }

        public void Liberar()
        {
            if (liberado) return;
            liberado = true;
            try { Icone.Dispose(); } catch (Exception) { }
            try { DestroyIcon(handle); } catch (Exception) { }
        }
    }

    public static class IconeBateria
    {
        // cores (as do icone original)
        public static readonly Color Verde = Color.FromArgb(46, 125, 50);
        public static readonly Color Laranja = Color.FromArgb(230, 150, 0);
        public static readonly Color Vermelho = Color.FromArgb(198, 40, 40);
        public static readonly Color Azul = Color.FromArgb(33, 118, 210);
        public static readonly Color Cinza = Color.Gray;

        // Faixas de cor: <= 20 vermelho, <= 50 laranja, acima verde; carregando = azul.
        public const int LimiteVermelho = 20;
        public const int LimiteLaranja = 50;

        public static Color CorPara(int nivel, bool carregando)
        {
            if (carregando) return Azul;
            if (nivel <= LimiteVermelho) return Vermelho;
            if (nivel <= LimiteLaranja) return Laranja;
            return Verde;
        }

        public static IconeNativo Criar(int nivel, Color cor)
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.None;
                g.Clear(Color.Transparent);
                using (SolidBrush contorno = new SolidBrush(Color.FromArgb(235, 235, 235)))
                using (SolidBrush fundo = new SolidBrush(Color.FromArgb(45, 45, 45)))
                {
                    // corpo: x 6..25, y 4..31; polo no topo
                    g.FillRectangle(contorno, 12, 1, 8, 4);
                    g.FillRectangle(contorno, 6, 4, 20, 28);
                    g.FillRectangle(fundo, 8, 6, 16, 24);
                }
                if (nivel >= 0)
                {
                    int alt = (int)Math.Round(22.0 * Math.Min(100, nivel) / 100.0);
                    if (nivel > 0 && alt < 2) alt = 2;
                    if (alt > 0) using (SolidBrush b = new SolidBrush(cor)) g.FillRectangle(b, 9, 29 - alt, 14, alt);
                }
                else
                {
                    using (Pen caneta = new Pen(Color.FromArgb(170, 170, 170), 2))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.DrawLine(caneta, 11, 12, 21, 24);
                        g.DrawLine(caneta, 21, 12, 11, 24);
                    }
                }
                IntPtr h = bmp.GetHicon();
                return new IconeNativo(Icon.FromHandle(h), h);
            }
        }
    }
}
