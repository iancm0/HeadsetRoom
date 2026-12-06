// Ajustes do usuario: %APPDATA%\HeadsetRoom\ajustes.json (ou o caminho de --config).
// Escala SEMPRE em 0-100% (ajustes antigos na escala 0-128 nao sao compativeis). null = "nao mexer".
// Criado com padroes neutros na primeira execucao. Se o arquivo estiver ilegivel, o programa usa os padroes
// (e NAO sobrescreve o arquivo, para o usuario poder corrigir).
using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HeadsetRoom
{
    public sealed class AjustesFone
    {
        [JsonPropertyName("sidetone")] public int? Sidetone { get; set; }            // 0-100
        [JsonPropertyName("microfone")] public int? Microfone { get; set; }          // 0-100
        [JsonPropertyName("filtro_ruido")] public int? FiltroRuido { get; set; }     // 0..3
        [JsonPropertyName("eq_preset")] public int? EqPreset { get; set; }           // 1..3
    }

    public sealed class AjustesBateria
    {
        [JsonPropertyName("avisos")] public int[] Avisos { get; set; } = new int[] { 50, 20, 10 };
    }

    public sealed class AjustesPopups
    {
        [JsonPropertyName("mix")] public bool Mix { get; set; } = true;
        [JsonPropertyName("volume")] public bool Volume { get; set; } = true;
        [JsonPropertyName("bateria")] public bool Bateria { get; set; } = true;
        // true = inverte o lado Voz/Jogo do popup do mix (caso o sentido lido do fone real venha trocado)
        [JsonPropertyName("mix_invertido")] public bool MixInvertido { get; set; } = false;
    }

    public sealed class AjustesVolume
    {
        [JsonPropertyName("sincronizar_game_voice")] public bool SincronizarGameVoice { get; set; } = true;
        [JsonPropertyName("sincronizar_mudo")] public bool SincronizarMudo { get; set; } = true;
        [JsonPropertyName("tomar_teclas")] public bool TomarTeclas { get; set; } = true;
        // Teclas de volume "injetadas" por software tambem sao tomadas (padrao). Muitos teclados mandam as teclas de midia
        // pelo app do fabricante (ex.: G HUB), e elas chegam como injetadas. Desligue so se algum programa seu precisar
        // que as teclas injetadas passem direto para o Windows.
        [JsonPropertyName("aceitar_teclas_injetadas")] public bool AceitarTeclasInjetadas { get; set; } = true;
    }

    public sealed class Ajustes
    {
        [JsonPropertyName("fone")] public AjustesFone Fone { get; set; } = new AjustesFone();
        [JsonPropertyName("bateria")] public AjustesBateria Bateria { get; set; } = new AjustesBateria();
        [JsonPropertyName("popups")] public AjustesPopups Popups { get; set; } = new AjustesPopups();
        [JsonPropertyName("volume")] public AjustesVolume Volume { get; set; } = new AjustesVolume();

        static readonly JsonSerializerOptions Opcoes = new JsonSerializerOptions
        {
            WriteIndented = true,
            AllowTrailingCommas = true,
            ReadCommentHandling = JsonCommentHandling.Skip
        };

        public static string CaminhoPadrao()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HeadsetRoom", "ajustes.json");
        }

        // Garante que o arquivo existe (cria com os padroes se faltar). Nao mexe num arquivo existente.
        public static void Garantir(string caminho, Action<string> log)
        {
            try
            {
                if (File.Exists(caminho)) return;
                string dir = Path.GetDirectoryName(caminho);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(caminho, JsonSerializer.Serialize(new Ajustes(), Opcoes), new UTF8Encoding(false));
                if (log != null) log("ajustes.json criado com os padroes: " + caminho);
            }
            catch (Exception ex) { if (log != null) log("nao consegui criar o ajustes.json: " + ex.Message); }
        }

        // Le o arquivo. Nunca devolve null: se falhar, devolve os padroes (e registra no log).
        public static Ajustes Carregar(string caminho, Action<string> log)
        {
            try
            {
                if (!File.Exists(caminho)) return new Ajustes();
                Ajustes a = JsonSerializer.Deserialize<Ajustes>(File.ReadAllText(caminho, Encoding.UTF8), Opcoes);
                if (a == null) return new Ajustes();
                if (a.Fone == null) a.Fone = new AjustesFone();
                if (a.Bateria == null) a.Bateria = new AjustesBateria();
                if (a.Bateria.Avisos == null) a.Bateria.Avisos = new int[] { 50, 20, 10 };
                if (a.Popups == null) a.Popups = new AjustesPopups();
                if (a.Volume == null) a.Volume = new AjustesVolume();
                return a;
            }
            catch (Exception ex)
            {
                if (log != null) log("ajustes.json ilegivel (" + ex.Message + "); usando os padroes");
                return new Ajustes();
            }
        }
    }
}
