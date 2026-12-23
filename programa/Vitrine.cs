// (23/12/2026) Vitrine para o site da paróquia: a lista PÚBLICA das postagens (YouTube, Facebook e Instagram), que o
// Clara Press lê para montar a área "Nas redes" do site.
//  - redes-publicas.json, aqui e na nuvem da paróquia (Google Drive, "MiguelAngelus/Midias/redes-publicas.json").
//  - Só o que qualquer pessoa já vê na rede: rede, tipo, data, título/legenda curta, link e capa. Nenhum número
//    (alcance, curtidas…), nenhum comentário, nenhuma marcação, nenhum Story (somem em 24 h).
//  - Atualiza sozinha depois de cada coleta e da releitura de hora em hora; só manda para a nuvem se mudou.
//  - Só o computador Master manda (o Cliente não coleta). Cópia de teste (demo ou MIDIAS_SEM_NUVEM=1) grava só aqui.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ClaraMidias
{
    sealed class PostPublico
    {
        public string Rede { get; set; } = "";      // youtube | facebook | instagram
        public string Id { get; set; } = "";
        public string Tipo { get; set; } = "";      // video | short | live | foto | reel | carrossel | texto | link | evento
        public string Data { get; set; } = "";      // aaaa-mm-ddTHH:mm (hora local)
        public string Titulo { get; set; } = "";    // título (YouTube) ou começo da legenda (Meta)
        public string Link { get; set; } = "";
        public string Capa { get; set; } = "";      // endereço da imagem (a da Meta expira em poucos dias: o Press guarda uma cópia)
    }

    static class Vitrine
    {
        public const int PorRede = 40;
        static readonly JsonSerializerOptions js = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        static string Arquivo => Path.Combine(Program.PastaDados, "redes-publicas.json");
        static string conteudo = "";
        static bool agendada;
        public static DateTime? EnviadoNuvem { get; private set; }
        public static string ErroNuvem { get; private set; } = "";
        public static int Total { get; private set; }

        static string Curto(string t, int max)
        {
            t = Regex.Replace(t ?? "", @"\s+", " ").Trim();
            if (t.Length <= max) return t;
            var c = t.LastIndexOf(' ', max); return t.Substring(0, c > max / 2 ? c : max).TrimEnd(',', '.', ';', ':') + "…";
        }

        public static List<PostPublico> Montar()
        {
            var agora = DateTime.Now; var l = new List<PostPublico>();
            if (Dados.Yt?.Videos != null)
                l.AddRange(Dados.Yt.Videos
                    .Where(v => v.Privacidade == "public" && v.Publicado <= agora && v.Id != "")
                    .OrderByDescending(v => v.Publicado).Take(PorRede)
                    .Select(v => new PostPublico
                    {
                        Rede = "youtube", Id = v.Id, Tipo = v.Tipo, Data = v.Publicado.ToString("yyyy-MM-ddTHH:mm"), Titulo = Curto(v.Titulo, 140),
                        Link = v.Tipo == "short" ? "https://www.youtube.com/shorts/" + v.Id : "https://www.youtube.com/watch?v=" + v.Id,
                        Capa = "https://i.ytimg.com/vi/" + v.Id + "/hqdefault.jpg",
                    }));
            foreach (var d in new[] { Dados.Fb, Dados.Ig })
                if (d?.Posts != null)
                    l.AddRange(d.Posts
                        .Where(p => p.Link != "" && p.Publicado <= agora)
                        .OrderByDescending(p => p.Publicado).Take(PorRede)
                        .Select(p => new PostPublico
                        {
                            Rede = d.Rede, Id = p.Id, Tipo = p.Tipo, Data = p.Publicado.ToString("yyyy-MM-ddTHH:mm"),
                            Titulo = Curto(p.Texto, 140), Link = p.Link, Capa = p.Miniatura ?? "",
                        }));
            return l.OrderByDescending(p => p.Data).ToList();
        }

        // chamada depois de cada gravação dos dados; espera um pouco para juntar Facebook + Instagram da mesma coleta
        public static void Agendar()
        {
            if (agendada) return; agendada = true;
            _ = Task.Run(async () => { await Task.Delay(5000); agendada = false; await Atualizar(); });
        }

        public static async Task Atualizar()
        {
            try
            {
                if (Modo.Cliente) return;
                var l = Montar(); Total = l.Count;
                // a capa da Meta muda de endereço a cada leitura (assinatura nova): não conta como mudança
                var chave = JsonSerializer.Serialize(l.Select(p => new { p.Rede, p.Id, p.Data, p.Titulo, p.Link, capa = p.Rede == "youtube" ? p.Capa : "" }), js);
                if (chave == conteudo && EnviadoNuvem != null && ErroNuvem == "") return;   // com erro, tenta de novo na próxima vez
                conteudo = chave;
                var json = JsonSerializer.Serialize(new { gerado = DateTime.Now, lista = l }, js);
                File.WriteAllText(Arquivo + ".novo", json); File.Move(Arquivo + ".novo", Arquivo, true);
                if (Program.Demo || Environment.GetEnvironmentVariable("MIDIAS_SEM_NUVEM") == "1") { ErroNuvem = "cópia de teste: não grava na nuvem"; return; }
                await Agenda.GravarNaNuvem("Midias", "redes-publicas.json", json);
                EnviadoNuvem = DateTime.Now; ErroNuvem = "";
                Registro.Info($"🌐 vitrine do site: {l.Count} postagens públicas na nuvem");
            }
            catch (Exception e) { ErroNuvem = e.Message; Registro.Info("🌐 vitrine do site: não deu para gravar na nuvem: " + e.Message); }
        }

        public static object Info() => new { enviado = EnviadoNuvem, erro = ErroNuvem, total = Total };
    }
}
