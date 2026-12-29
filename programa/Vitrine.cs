// (23/12/2026) Vitrine para o site da paróquia: a lista PÚBLICA das postagens (YouTube, Facebook e Instagram), que o
// Clara Press lê para montar a área "Nas redes" do site.
//  - redes-publicas.json, aqui e na nuvem da paróquia (Google Drive, "MiguelAngelus/Midias/redes-publicas.json").
//  - Só o que qualquer pessoa já vê na rede: rede, tipo, data, título/legenda curta, link e capa. Nenhum número
//    (alcance, curtidas…), nenhum comentário, nenhuma marcação, nenhum Story (somem em 24 h).
//  - (24/12) do Facebook vão 20 (o Press tira as que também estão no Instagram/YouTube e fica com 10).
//  - (23/12, noite) 10 por rede: até 5 de mais engajamento (dos últimos 180 dias) marcadas com "destaque", e o resto com
//    as mais novas. Vai só a marca "destaque" (sim/não) — os números continuam só aqui.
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
        public string Rede { get; set; } = "";      // youtube | facebook | instagram | tiktok
        public string Id { get; set; } = "";
        public string Tipo { get; set; } = "";      // video | short | live | foto | reel | carrossel | texto | link | evento
        public string Data { get; set; } = "";      // aaaa-mm-ddTHH:mm (hora local)
        public string Titulo { get; set; } = "";    // título (YouTube) ou começo da legenda (Meta)
        public string Link { get; set; } = "";
        public string Capa { get; set; } = "";      // endereço da imagem (a da Meta expira em poucos dias: o Press guarda uma cópia)
        public bool Destaque { get; set; }          // entre as de mais engajamento da rede (sem o número)
    }

    static class Vitrine
    {
        public const int PorRede = 10;      // postagens por rede no site
        public const int PorRedeFacebook = 20;  // (24/12) do Facebook vão mais: o Press tira as repetidas do Instagram/YouTube e fica com 10 exclusivas
        public const int Destaques = 5;     // quantas delas são as de mais engajamento
        const int JanelaDestaqueDias = 180; // engajamento só conta para postagens recentes (uma antiga famosa não fica para sempre)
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

        // as de mais engajamento (dentro da janela) + as mais novas, sem repetir; devolve (item, destaque)
        internal static List<(T item, bool destaque)> Escolher<T>(IEnumerable<T> todos, Func<T, DateTime> data, Func<T, long> engaj, DateTime agora, int quantos = PorRede)
        {
            var l = todos.ToList();
            var top = l.Where(x => data(x) >= agora.AddDays(-JanelaDestaqueDias) && engaj(x) > 0)
                       .OrderByDescending(engaj).ThenByDescending(data).Take(Destaques).ToList();
            var resto = l.Except(top).OrderByDescending(data).Take(quantos - top.Count);
            return top.Select(x => (x, true)).Concat(resto.Select(x => (x, false))).ToList();
        }

        public static List<PostPublico> Montar()
        {
            var agora = DateTime.Now; var l = new List<PostPublico>();
            if (Dados.Yt?.Videos != null)
                foreach (var (v, dest) in Escolher(Dados.Yt.Videos.Where(v => v.Privacidade == "public" && v.Publicado <= agora && v.Id != ""),
                             v => v.Publicado, v => v.Curtidas + v.Comentarios * 2 + v.ACompartilhamentos * 3, agora))
                    l.Add(new PostPublico
                    {
                        Rede = "youtube", Id = v.Id, Tipo = v.Tipo, Data = v.Publicado.ToString("yyyy-MM-ddTHH:mm"), Titulo = Curto(v.Titulo, 140),
                        Link = v.Tipo == "short" ? "https://www.youtube.com/shorts/" + v.Id : "https://www.youtube.com/watch?v=" + v.Id,
                        Capa = "https://i.ytimg.com/vi/" + v.Id + "/hqdefault.jpg", Destaque = dest,
                    });
            foreach (var d in new[] { Dados.Fb, Dados.Ig, Dados.Tt })   // (25/12/2026) + TikTok
                if (d?.Posts != null)
                    foreach (var (p, dest) in Escolher(d.Posts.Where(p => p.Link != "" && p.Publicado <= agora), p => p.Publicado,
                                 p => p.Interacoes ?? ((p.Curtidas ?? 0) + (p.Comentarios ?? 0) * 2 + (p.Compart ?? 0) * 3 + (p.Salvos ?? 0) * 2), agora,
                                 d.Rede == "facebook" ? PorRedeFacebook : PorRede))
                        l.Add(new PostPublico
                        {
                            Rede = d.Rede, Id = p.Id, Tipo = p.Tipo, Data = p.Publicado.ToString("yyyy-MM-ddTHH:mm"),
                            Titulo = Curto(p.Texto, 140), Link = p.Link, Capa = p.Miniatura ?? "", Destaque = dest,
                        });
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
                var chave = JsonSerializer.Serialize(l.Select(p => new { p.Rede, p.Id, p.Data, p.Titulo, p.Link, p.Destaque, capa = p.Rede == "youtube" ? p.Capa : "" }), js);
                if (chave == conteudo && EnviadoNuvem != null && ErroNuvem == "") return;   // com erro, tenta de novo na próxima vez
                conteudo = chave;
                var json = JsonSerializer.Serialize(new { gerado = DateTime.Now, lista = l }, js);
                File.WriteAllText(Arquivo + ".novo", json); File.Move(Arquivo + ".novo", Arquivo, true);
                if (Program.Demo || Environment.GetEnvironmentVariable("MIDIAS_SEM_NUVEM") == "1") { ErroNuvem = "cópia de teste: não grava na nuvem"; return; }
                if (!Program.ContaPrincipal) { ErroNuvem = "esta conta não usa a nuvem da paróquia (a lista fica só neste computador)"; return; }   // (1.1.0)
                await Agenda.GravarNaNuvem("Midias", "redes-publicas.json", json);
                EnviadoNuvem = DateTime.Now; ErroNuvem = "";
                Registro.Info($"🌐 vitrine do site: {l.Count} postagens públicas na nuvem");
            }
            catch (Exception e) { ErroNuvem = e.Message; Registro.Info("🌐 vitrine do site: não deu para gravar na nuvem: " + e.Message); }
        }

        public static object Info() => new { enviado = EnviadoNuvem, erro = ErroNuvem, total = Total };
    }
}
