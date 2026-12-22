// (0.1.10) 📺 Lives: os textos prontos (título, descrição e tags) de cada celebração que vai acontecer, montados na
// tela (lives.js) a partir dos roteiros do MiguelAngelus.
//  - lives-prontas.json, aqui e na nuvem da paróquia (Google Drive, "MiguelAngelus/Midias/lives-prontas.json"):
//    o Cast (qualquer computador conectado à nuvem) lê de lá no botão "📥 Importar do Clara Mídias".
//  - Só o texto público da live: data, hora, capela, título, descrição, tags. Nada pessoal.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace ClaraMidias
{
    sealed class LivePronta
    {
        public string Data { get; set; } = "";      // aaaa-mm-dd
        public string Hora { get; set; } = "";      // HH:mm
        public string Local { get; set; } = "";
        public string Titulo { get; set; } = "";
        public string Descricao { get; set; } = "";
        public string Tags { get; set; } = "";
    }

    static class Lives
    {
        static readonly JsonSerializerOptions js = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        static string ArqProntas => Path.Combine(Program.PastaDados, "lives-prontas.json");
        static string conteudo = "";       // o que foi gravado (sem a hora de geração)
        public static DateTime? EnviadoNuvem { get; private set; }
        public static string ErroNuvem { get; private set; } = "";

        // devolve true se mudou algo (e já mandou para a nuvem)
        public static async Task<object> Salvar(System.Text.Json.Nodes.JsonNode lista)
        {
            var l = (lista == null ? null : JsonSerializer.Deserialize<List<LivePronta>>(lista.ToJsonString(), js)) ?? new List<LivePronta>();
            l = l.Where(x => x.Data.Length == 10 && x.Titulo.Trim() != "").OrderBy(x => x.Data).ThenBy(x => x.Hora).ToList();
            var chave = JsonSerializer.Serialize(l, js);
            if (chave == conteudo && EnviadoNuvem != null) return Info();
            conteudo = chave;
            var json = JsonSerializer.Serialize(new { gerado = DateTime.Now, paroquia = Agenda.Roteiros?.Paroquia ?? "", lista = l }, js);
            try { File.WriteAllText(ArqProntas, json); } catch (Exception e) { Registro.Erro("gravar lives-prontas.json", e); }
            if (Program.Demo || Environment.GetEnvironmentVariable("MIDIAS_SEM_NUVEM") == "1") { ErroNuvem = "cópia de teste: não grava na nuvem"; return Info(); }
            try { await Agenda.GravarNaNuvem("Midias", "lives-prontas.json", json); EnviadoNuvem = DateTime.Now; ErroNuvem = ""; Registro.Info($"📺 Lives: {l.Count} textos prontos na nuvem"); }
            catch (Exception e) { ErroNuvem = e.Message; Registro.Info("📺 Lives: não deu para gravar na nuvem: " + e.Message); }
            return Info();
        }
        public static object Info() => new { enviado = EnviadoNuvem, erro = ErroNuvem };
    }
}
