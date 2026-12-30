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

        public static async Task Atualizar(bool forcar = false)
        {
            try
            {
                if (Modo.Cliente) return;
                var l = Montar(); Total = l.Count;
                // a capa da Meta muda de endereço a cada leitura (assinatura nova): não conta como mudança
                var chave = JsonSerializer.Serialize(l.Select(p => new { p.Rede, p.Id, p.Data, p.Titulo, p.Link, p.Destaque, capa = p.Rede == "youtube" ? p.Capa : "" }), js);
                if (!forcar && chave == conteudo && EnviadoNuvem != null && ErroNuvem == "") return;   // com erro, tenta de novo na próxima vez
                conteudo = chave;
                var json = JsonSerializer.Serialize(new { gerado = DateTime.Now, lista = l }, js);
                File.WriteAllText(Arquivo + ".novo", json); File.Move(Arquivo + ".novo", Arquivo, true);
                // teste: MIDIAS_VITRINE_CONTA=1 numa cópia com MIDIAS_SEM_NUVEM=1 deixa passar SÓ a vitrine de uma conta que não é a
                // principal (para o Drive dela); tudo o que é da paróquia continua bloqueado
                var soContaTeste = !Program.ContaPrincipal && !Program.Demo && Environment.GetEnvironmentVariable("MIDIAS_VITRINE_CONTA") == "1";
                if ((Program.Demo || Environment.GetEnvironmentVariable("MIDIAS_SEM_NUVEM") == "1") && !soContaTeste) { ErroNuvem = "cópia de teste: não grava na nuvem"; return; }
                if (!Program.ContaPrincipal)
                {
                    // (30/12/2026) 📱 cada conta grava no Google Drive DELA (nunca na nuvem da paróquia)
                    if (!NuvemPropria.Conectado) { ErroNuvem = "ligue o Google Drive desta conta para o site ler as redes (a lista fica só neste computador)"; return; }
                    await GravarNoDriveDaConta(json);
                    EnviadoNuvem = DateTime.Now; ErroNuvem = "";
                    Registro.Info($"🌐 vitrine do site: {l.Count} postagens públicas no Drive desta conta");
                    return;
                }
                await Agenda.GravarNaNuvem("Midias", "redes-publicas.json", json);
                EnviadoNuvem = DateTime.Now; ErroNuvem = "";
                Registro.Info($"🌐 vitrine do site: {l.Count} postagens públicas na nuvem");
            }
            catch (Exception e) { ErroNuvem = e.Message; Registro.Info("🌐 vitrine do site: não deu para gravar na nuvem: " + e.Message); }
        }

        // ---------------------------------------------------------------- (30/12/2026) 📱 vitrine das contas que não são a principal
        // O arquivo fica no Drive da conta Google ligada a ESTA conta do Clara Mídias, na pasta "Clara Mídias", aberto para leitura
        // a quem tiver o link (é só o que qualquer pessoa já vê nas redes: nenhum número, comentário ou nome de quem comentou).
        // O "código da vitrine" é o ID do arquivo: a pessoa cola no Clara Press (⚙ Dados do site) e o site lê de qualquer computador.
        static string ArqCodigo => Path.Combine(Program.PastaDados, "vitrine-drive.json");
        public static string Codigo
        {
            get
            {
                try { return File.Exists(ArqCodigo) ? (string)System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(ArqCodigo))?["id"] ?? "" : ""; }
                catch { return ""; }
            }
        }
        const string ApiDrive = "https://www.googleapis.com/drive/v3/";
        static readonly System.Threading.SemaphoreSlim travaDrive = new System.Threading.SemaphoreSlim(1, 1);   // duas gravações juntas criariam dois arquivos
        static async Task GravarNoDriveDaConta(string json)
        {
            await travaDrive.WaitAsync();
            try { await GravarNoDriveDaContaJa(json); } finally { travaDrive.Release(); }
        }
        static async Task GravarNoDriveDaContaJa(string json)
        {
            var tok = await NuvemPropria.Token();
            System.Net.Http.HttpContent Corpo() { var c = new System.Net.Http.ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(json)); c.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json"); return c; }
            var id = Codigo;
            if (id != "")
                try { await Agenda.PedirDrive(tok, System.Net.Http.HttpMethod.Patch, "https://www.googleapis.com/upload/drive/v3/files/" + id + "?uploadType=media", Corpo()); return; }
                catch (ErroUsuario e) when (e.Message.Contains("(404)") || e.Message.Contains("(403)")) { id = ""; }   // apagado, ou o Drive ligado agora é de outra conta Google
            const string tipoPasta = "application/vnd.google-apps.folder";
            var pasta = (string)(await Agenda.AcharDrive(tok, $"name='Clara Mídias' and mimeType='{tipoPasta}' and trashed=false and 'root' in parents"))?["id"]
                ?? (string)(await Agenda.PedirDrive(tok, System.Net.Http.HttpMethod.Post, ApiDrive + "files?fields=id", new System.Net.Http.StringContent(
                    JsonSerializer.Serialize(new { name = "Clara Mídias", mimeType = tipoPasta }), System.Text.Encoding.UTF8, "application/json")))["id"];
            var nome = "redes-publicas (" + Regex.Replace(Contas.NomeDe(Program.ContaId), @"[\\/:*?""<>|']", "") + ").json";
            var multi = new System.Net.Http.MultipartContent("related")
            {
                new System.Net.Http.StringContent(JsonSerializer.Serialize(new { name = nome, parents = new[] { pasta }, mimeType = "application/json" }), System.Text.Encoding.UTF8, "application/json"),
                Corpo(),
            };
            id = (string)(await Agenda.PedirDrive(tok, System.Net.Http.HttpMethod.Post, "https://www.googleapis.com/upload/drive/v3/files?uploadType=multipart&fields=id", multi))["id"];
            // aberto para leitura com o link (o site lê sem entrar com conta Google)
            await Agenda.PedirDrive(tok, System.Net.Http.HttpMethod.Post, ApiDrive + "files/" + id + "/permissions", new System.Net.Http.StringContent(
                JsonSerializer.Serialize(new { role = "reader", type = "anyone" }), System.Text.Encoding.UTF8, "application/json"));
            File.WriteAllText(ArqCodigo, JsonSerializer.Serialize(new { id, conta = NuvemPropria.Conta, criado = DateTime.Now }));
            Registro.Info("📱 vitrine do site: arquivo novo no Drive desta conta (código da vitrine criado)");
        }

        public static object Info() => new { enviado = EnviadoNuvem, erro = ErroNuvem, total = Total, codigo = Program.ContaPrincipal ? "" : Codigo, drive = !Program.ContaPrincipal && NuvemPropria.Conectado, contaDrive = Program.ContaPrincipal ? "" : NuvemPropria.Conta };
    }
}
