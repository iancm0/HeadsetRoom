// Log do aplicativo: %LOCALAPPDATA%\HeadsetRoom\headsetroom.log (ou o caminho de --log).
// Linha igual repetida em menos de 5 s vira "(linha anterior repetida N vezes)". Maximo ~1 MB; passou disso,
// o arquivo vira headsetroom.log.antigo (so um antigo e mantido) e recomeca.
using System;
using System.IO;
using System.Text;

namespace HeadsetRoom
{
    public sealed class LogApp
    {
        const long TamanhoMaximo = 1024 * 1024;
        readonly object trava = new object();
        readonly string caminho;
        string ultimaLinha = ""; int repetidas; DateTime ultimaHora = DateTime.MinValue;

        public LogApp(string caminho) { this.caminho = caminho; }

        public string Caminho { get { return caminho; } }

        public static string CaminhoPadrao()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HeadsetRoom", "headsetroom.log");
        }

        public void Escrever(string texto)
        {
            if (texto == null) return;
            try
            {
                lock (trava)
                {
                    DateTime agora = DateTime.Now;
                    if (texto == ultimaLinha && (agora - ultimaHora).TotalSeconds < 5) { repetidas++; return; }
                    StringBuilder sb = new StringBuilder();
                    if (repetidas > 0) sb.AppendLine(Carimbo(agora) + "  (linha anterior repetida " + repetidas + " vezes)");
                    sb.AppendLine(Carimbo(agora) + "  " + texto);
                    repetidas = 0; ultimaLinha = texto; ultimaHora = agora;
                    Gravar(sb.ToString());
                }
            }
            catch (Exception) { }
        }

        // Escreve a contagem pendente de repeticoes (chamar ao sair).
        public void Descarregar()
        {
            try
            {
                lock (trava)
                {
                    if (repetidas > 0)
                    {
                        Gravar(Carimbo(DateTime.Now) + "  (linha anterior repetida " + repetidas + " vezes)" + Environment.NewLine);
                        repetidas = 0;
                    }
                }
            }
            catch (Exception) { }
        }

        static string Carimbo(DateTime d) { return d.ToString("yyyy-MM-dd HH:mm:ss"); }

        void Gravar(string texto)
        {
            string dir = Path.GetDirectoryName(caminho);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            FileInfo fi = new FileInfo(caminho);
            if (fi.Exists && fi.Length > TamanhoMaximo)
            {
                try { File.Copy(caminho, caminho + ".antigo", true); File.Delete(caminho); } catch (Exception) { }
            }
            File.AppendAllText(caminho, texto, new UTF8Encoding(false));
        }
    }
}
