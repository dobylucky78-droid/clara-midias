// (25/12/2026) TikTok da paróquia, só leitura — app próprio no TikTok for Developers (Login Kit para computador + Display API).
//  - A pessoa cria o app no developers.tiktok.com e cola aqui a "Client key" e a "Client secret" (cifradas em tiktok.dat, DPAPI;
//    nunca vão para o código, o registro ou a tela). Senha da conta do TikTok NUNCA passa pelo programa: o login é na página
//    do próprio TikTok, numa janelinha (WebView2), e o programa recebe só uma autorização de leitura.
//  - Retorno: http://localhost:3455/callback/ (cadastrar igual no Login Kit). A janela intercepta o endereço sem abrir nada.
//  - PKCE do TikTok para computador: code_challenge = SHA-256 do code_verifier em HEXADECIMAL (não base64url).
//  - Acesso de 2 h, renovado sozinho; a renovação vale 180 dias e troca a cada uso (o TikTok devolve uma nova).
//  - O que se lê: perfil (nome, @, foto, seguidores, curtidas, nº de vídeos) e os vídeos públicos (capa, título, link, data,
//    visualizações, curtidas, comentários, compartilhamentos). Vai no mesmo formato do Facebook/Instagram (DadosMeta, rede "tiktok").
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace ClaraMidias
{
    static class TikTok
    {
        public const string Retorno = "http://localhost:3455/callback/";
        const string Escopos = "user.info.basic,user.info.profile,user.info.stats,video.list";
        const string Api = "https://open.tiktokapis.com/v2/";
        const int MaxVideos = 300;               // os mais novos (a lista vem do mais novo para o mais antigo)
        static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        static readonly byte[] Entropia = Encoding.UTF8.GetBytes("ClaraMidias-TikTok");
        static string Arquivo => Path.Combine(Program.PastaDados, "tiktok.dat");
        static readonly object trava = new object();

        static Dictionary<string, string> cfg;
        static Dictionary<string, string> C
        {
            get
            {
                lock (trava)
                {
                    if (cfg != null) return cfg;
                    cfg = new Dictionary<string, string>();
                    try { if (File.Exists(Arquivo)) cfg = JsonSerializer.Deserialize<Dictionary<string, string>>(ProtectedData.Unprotect(File.ReadAllBytes(Arquivo), Entropia, DataProtectionScope.CurrentUser)); }
                    catch (Exception e) { Registro.Info("tiktok.dat ilegível (outro computador ou outra conta do Windows?): " + e.Message); }
                    return cfg;
                }
            }
        }
        static string G(string k) => C.TryGetValue(k, out var v) ? v ?? "" : "";
        static void Guardar()
        {
            lock (trava) File.WriteAllBytes(Arquivo, ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(C), Entropia, DataProtectionScope.CurrentUser));
        }

        public static bool TemApp => G("chave") != "" && G("segredo") != "";
        public static bool Conectado => G("renovar") != "";
        public static string Conta => G("usuario") != "" ? "@" + G("usuario") : G("nome");
        public static string Escopo => G("escopos");
        public static DateTime? VenceRenovacao => DateTime.TryParse(G("renovar_vence"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : (DateTime?)null;

        public static void DefinirApp(string chave, string segredo)
        {
            chave = (chave ?? "").Trim(); segredo = (segredo ?? "").Trim();
            if (!Regex.IsMatch(chave, "^[A-Za-z0-9]{8,64}$")) throw new ErroUsuario("a Client key do TikTok tem só letras e números — copie do app no developers.tiktok.com (App details › Credentials)");
            if (!Regex.IsMatch(segredo, "^[A-Za-z0-9]{16,128}$")) throw new ErroUsuario("a Client secret do TikTok tem só letras e números — copie do mesmo lugar (botão de mostrar)");
            if (G("chave") != chave) { C.Remove("renovar"); C.Remove("acesso"); }   // outro app: o acesso antigo não vale
            C["chave"] = chave; C["segredo"] = segredo; Guardar();
        }

        // ------------------------------------------------------------------ chamadas
        sealed class ErroTikTok : ErroUsuario { public ErroTikTok(string m) : base(m) { } }

        static string Explicar(string codigo, string msg)
        {
            if (codigo is "access_token_invalid" or "invalid_grant" or "token_expired") return "o acesso ao TikTok venceu ou foi retirado — conecte de novo (aba Conexões)";
            if (codigo is "scope_not_authorized" or "scope_permission_missed") return "faltou permissão no TikTok: conecte de novo e aceite tudo (" + msg + ")";
            if (codigo is "rate_limit_exceeded") return "o TikTok pediu uma pausa (limite de chamadas) — tente de novo daqui a uns minutos";
            if (codigo is "invalid_client" or "invalid_client_key") return "a Client key ou a Client secret não conferem com o app do TikTok — cole de novo (aba Conexões)";
            return "TikTok (" + codigo + "): " + msg;
        }

        // /v2/oauth/token/ (formulário): devolve o JSON ou lança com a explicação
        static async Task<JsonNode> Token(Dictionary<string, string> campos)
        {
            var r = await http.PostAsync(Api + "oauth/token/", new FormUrlEncodedContent(campos));
            var texto = await r.Content.ReadAsStringAsync();
            JsonNode j = null; try { j = JsonNode.Parse(texto); } catch { }
            var erro = (string)j?["error"];
            if (!r.IsSuccessStatusCode || (erro != null && erro != "" && erro != "ok") || (string)j?["access_token"] == null)
                throw new ErroTikTok(Explicar(erro ?? ((int)r.StatusCode).ToString(), (string)j?["error_description"] ?? texto));
            return j;
        }

        static void GuardarTokens(JsonNode j)
        {
            var agora = DateTime.UtcNow;
            C["acesso"] = (string)j["access_token"];
            C["acesso_vence"] = agora.AddSeconds(((long?)j["expires_in"] ?? 7200) - 120).ToString("o");
            if ((string)j["refresh_token"] is string rt && rt != "") C["renovar"] = rt;
            C["renovar_vence"] = agora.AddSeconds((long?)j["refresh_expires_in"] ?? 180L * 86400).ToString("o");
            if ((string)j["open_id"] is string oid && oid != "") C["open_id"] = oid;
            if ((string)j["scope"] is string sc && sc != "") C["escopos"] = sc;
            Guardar();
        }

        // acesso válido (renova quando falta pouco)
        static async Task<string> Acesso()
        {
            if (!Conectado) throw new ErroTikTok("o TikTok não está conectado (aba Conexões)");
            if (DateTime.TryParse(G("acesso_vence"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var v) && v > DateTime.UtcNow && G("acesso") != "") return G("acesso");
            var j = await Token(new Dictionary<string, string> { ["client_key"] = G("chave"), ["client_secret"] = G("segredo"), ["grant_type"] = "refresh_token", ["refresh_token"] = G("renovar") });
            GuardarTokens(j);
            return G("acesso");
        }

        static async Task<JsonNode> Chamar(HttpMethod metodo, string caminho, JsonObject corpo = null)
        {
            var token = await Acesso();
            for (int t = 0; ; t++)
            {
                using var req = new HttpRequestMessage(metodo, Api + caminho);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                if (corpo != null) req.Content = new StringContent(corpo.ToJsonString(), Encoding.UTF8, "application/json");
                var r = await http.SendAsync(req);
                var texto = await r.Content.ReadAsStringAsync();
                JsonNode j = null; try { j = JsonNode.Parse(texto); } catch { }
                var codigo = (string)j?["error"]?["code"] ?? "";
                if (r.IsSuccessStatusCode && (codigo == "" || codigo == "ok")) return j;
                if (t < 2 && ((int)r.StatusCode >= 500 || codigo == "rate_limit_exceeded")) { await Task.Delay(2000 * (t + 1)); continue; }
                throw new ErroTikTok(Explicar(codigo != "" ? codigo : ((int)r.StatusCode).ToString(), (string)j?["error"]?["message"] ?? texto));
            }
        }

        // ------------------------------------------------------------------ login
        static string Verificador()
        {
            const string letras = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~";
            var b = RandomNumberGenerator.GetBytes(64);
            return new string(b.Select(x => letras[x % letras.Length]).ToArray());
        }
        internal static string Desafio(string verificador) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(verificador))).ToLowerInvariant();

        public static async Task Conectar(Form dono, CoreWebView2Environment ambiente)
        {
            if (!TemApp) throw new ErroUsuario("cole primeiro a Client key e a Client secret do app do TikTok (passo 1)");
            var estado = Guid.NewGuid().ToString("N"); var verif = Verificador();
            var url = "https://www.tiktok.com/v2/auth/authorize/?client_key=" + Uri.EscapeDataString(G("chave")) + "&scope=" + Uri.EscapeDataString(Escopos)
                    + "&response_type=code&redirect_uri=" + Uri.EscapeDataString(Retorno) + "&state=" + estado
                    + "&code_challenge=" + Desafio(verif) + "&code_challenge_method=S256";
            var volta = await JanelaLogin.Abrir(dono, ambiente, url, Retorno);
            if (volta == null) throw new ErroUsuario("login cancelado");
            var q = new Uri(volta).Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Split('=', 2)).ToDictionary(x => Uri.UnescapeDataString(x[0]), x => x.Length > 1 ? Uri.UnescapeDataString(x[1].Replace('+', ' ')) : "");
            if (q.TryGetValue("error", out var erro) && erro != "") throw new ErroUsuario("o TikTok recusou: " + (q.GetValueOrDefault("error_description") ?? erro));
            if (q.GetValueOrDefault("state") != estado || !q.TryGetValue("code", out var code) || code == "") throw new ErroUsuario("resposta do TikTok inesperada (tente de novo)");
            var j = await Token(new Dictionary<string, string>
            {
                ["client_key"] = G("chave"), ["client_secret"] = G("segredo"), ["code"] = code,
                ["grant_type"] = "authorization_code", ["redirect_uri"] = Retorno, ["code_verifier"] = verif,
            });
            GuardarTokens(j);
            try { var c = await LerConta(); C["usuario"] = c.Usuario; C["nome"] = c.Nome; Guardar(); } catch (Exception e) { Registro.Info("TikTok: conectado, mas não deu para ler o perfil: " + e.Message); }
            Registro.Info("🎵 TikTok conectado: " + Conta + " (permissões: " + Escopo + ")");
        }

        public static async Task Desconectar()
        {
            try
            {
                if (G("acesso") != "")
                    await http.PostAsync(Api + "oauth/revoke/", new FormUrlEncodedContent(new Dictionary<string, string> { ["client_key"] = G("chave"), ["client_secret"] = G("segredo"), ["token"] = G("acesso") }));
            }
            catch (Exception e) { Registro.Info("TikTok: não deu para avisar o TikTok da desconexão: " + e.Message); }
            foreach (var k in new[] { "acesso", "acesso_vence", "renovar", "renovar_vence", "open_id", "usuario", "nome", "escopos" }) C.Remove(k);
            Guardar();
            Dados.ApagarTikTok();
        }

        // ------------------------------------------------------------------ leitura
        static async Task<ContaMeta> LerConta()
        {
            var tem = (Escopo == "" ? Escopos : Escopo).Split(',');
            var campos = new List<string> { "open_id", "avatar_url", "display_name" };
            if (tem.Contains("user.info.profile")) campos.AddRange(new[] { "username", "profile_deep_link" });
            if (tem.Contains("user.info.stats")) campos.AddRange(new[] { "follower_count", "likes_count", "video_count" });
            var j = await Chamar(HttpMethod.Get, "user/info/?fields=" + string.Join(",", campos));
            var u = j?["data"]?["user"];
            var usuario = (string)u?["username"] ?? "";
            return new ContaMeta
            {
                Id = (string)u?["open_id"] ?? G("open_id"), Nome = (string)u?["display_name"] ?? "", Usuario = usuario, Foto = (string)u?["avatar_url"] ?? "",
                Link = (string)u?["profile_deep_link"] ?? (usuario != "" ? "https://www.tiktok.com/@" + usuario : ""),
                Seguidores = (long?)u?["follower_count"] ?? 0, Curtidas = (long?)u?["likes_count"] ?? 0, Posts = (long?)u?["video_count"] ?? 0,
            };
        }

        const string CamposVideo = "id,create_time,cover_image_url,share_url,video_description,duration,title,like_count,comment_count,share_count,view_count";

        internal static PostMeta Post(JsonNode v)
        {
            var titulo = ((string)v?["title"] ?? "").Trim(); var desc = ((string)v?["video_description"] ?? "").Trim();
            var texto = desc.Length > titulo.Length ? desc : titulo;
            return new PostMeta
            {
                Id = (string)v?["id"] ?? "", Texto = texto, Tipo = "video",
                Publicado = DateTimeOffset.FromUnixTimeSeconds((long?)v?["create_time"] ?? 0).LocalDateTime,
                Link = (string)v?["share_url"] ?? "", Miniatura = (string)v?["cover_image_url"] ?? "",
                Hashtags = Regex.Matches(texto, @"#\w+").Count, TamTexto = texto.Length,
                Views = (long?)v?["view_count"], Curtidas = (long?)v?["like_count"], Comentarios = (long?)v?["comment_count"], Compart = (long?)v?["share_count"],
            };
        }

        static async Task<List<PostMeta>> LerVideos(int max)
        {
            var l = new List<PostMeta>(); long? cursor = null;
            while (l.Count < max)
            {
                var corpo = new JsonObject { ["max_count"] = 20 }; if (cursor != null) corpo["cursor"] = cursor;
                var j = await Chamar(HttpMethod.Post, "video/list/?fields=" + CamposVideo, corpo);
                var d = j?["data"];
                foreach (var v in d?["videos"]?.AsArray() ?? new JsonArray()) { var p = Post(v); if (p.Id != "") l.Add(p); }
                if ((bool?)d?["has_more"] != true || d?["cursor"] == null) break;
                cursor = (long?)d["cursor"];
            }
            return l;
        }

        public static async Task Coletar(Action<string> andamento)
        {
            andamento?.Invoke("TikTok: lendo o perfil…");
            var conta = await LerConta();
            C["usuario"] = conta.Usuario; C["nome"] = conta.Nome; Guardar();
            andamento?.Invoke("TikTok: lendo os vídeos…");
            var posts = await LerVideos(MaxVideos);
            var d = new DadosMeta
            {
                Rede = "tiktok", Coletado = DateTime.Now, Conta = conta, Posts = posts,
                Metricas = new List<string> { "view_count", "like_count", "comment_count", "share_count" },
            };
            if (!Escopo.Contains("user.info.stats")) d.Avisos.Add("sem permissão de números do perfil (seguidores): conecte de novo e aceite tudo");
            // seguidores dia a dia: o TikTok não dá; a diferença entre uma coleta e a anterior entra no dia de hoje (ganho do dia)
            var antes = Dados.Tt; var hoje = DateTime.Today.ToString("yyyy-MM-dd");
            var dias = antes?.Dias?.ToList() ?? new List<DiaMeta>();
            if (antes?.Conta != null && antes.Conta.Seguidores > 0 && conta.Seguidores > 0)
            {
                var dia = dias.FirstOrDefault(x => x.Dia == hoje);
                if (dia == null) dias.Add(dia = new DiaMeta { Dia = hoje, Seguidores = 0 });
                dia.Seguidores = (dia.Seguidores ?? 0) + (conta.Seguidores - antes.Conta.Seguidores);
            }
            d.Dias = dias.OrderBy(x => x.Dia).TakeLast(400).ToList();
            Dados.SalvarMeta(d);
            Registro.Info($"🎵 TikTok: {posts.Count} vídeos lidos ({Conta})");
        }

        // de hora em hora: relê a primeira página (os 20 mais novos) e atualiza os números dos das últimas 72 h
        public static async Task<(int relidos, bool novo)> AtualizarRecentes()
        {
            var d = Dados.Tt; if (d == null || !Conectado) return (0, false);
            var j = await Chamar(HttpMethod.Post, "video/list/?fields=" + CamposVideo, new JsonObject { ["max_count"] = 20 });
            var lidos = (j?["data"]?["videos"]?.AsArray() ?? new JsonArray()).Select(Post).Where(p => p.Id != "").ToList();
            var porId = d.Posts.ToDictionary(p => p.Id);
            var relidos = new List<PostMeta>(); bool novo = false;
            foreach (var p in lidos)
            {
                if (!porId.ContainsKey(p.Id)) { d.Posts.Insert(0, p); novo = true; relidos.Add(p); continue; }
                if (DateTime.Now - p.Publicado > TimeSpan.FromHours(72)) continue;
                var i = d.Posts.FindIndex(x => x.Id == p.Id); d.Posts[i] = p; relidos.Add(p);
            }
            if (relidos.Count > 0) { d.Posts = d.Posts.OrderByDescending(p => p.Publicado).ToList(); Dados.AtualizarMeta(d, relidos); }
            return (relidos.Count, novo);
        }
    }
}
