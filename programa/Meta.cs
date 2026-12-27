// Facebook (Página) e Instagram (conta profissional ligada à Página), só leitura — app "Clara Mídias" da Meta.
//  - Login: Login do Facebook para Empresas numa janelinha do próprio programa (WebView2), com a configuração
//    "Clara Midias - leitura" (config_id). O retorno é o https://www.facebook.com/connect/login_success.html, que a janela
//    intercepta sem abrir. Só pessoas com função no app (desenvolvimento) conseguem entrar — é o caso do uso interno.
//  - A chave secreta do app é digitada pela pessoa na aba Conexões (nunca vai para o código, registro ou tela) e serve para
//    trocar o acesso curto (1–2 h) por um longo (60 dias); com ele, o acesso da Página não vence. Tudo cifrado em meta.dat (DPAPI).
//  - Métricas: a Meta muda nomes e aposenta métricas com frequência; por isso o programa "sonda" quais métricas a conta aceita
//    (uma publicação de amostra) e só pede essas. O que não existir fica em branco, sem travar a coleta.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ClaraMidias
{
    // ------------------------------------------------------------------ o que se guarda
    sealed class ContaMeta
    {
        public string Id { get; set; } = "";
        public string Nome { get; set; } = "";
        public string Usuario { get; set; } = "";
        public string Foto { get; set; } = "";
        public string Link { get; set; } = "";
        public long Seguidores { get; set; }
        public long Curtidas { get; set; }      // Facebook: curtidas da Página (fan_count)
        public long Posts { get; set; }
    }

    sealed class PostMeta
    {
        public string Id { get; set; } = "";
        public string Texto { get; set; } = "";
        public DateTime Publicado { get; set; }
        public string Tipo { get; set; } = "";       // foto | video | reel | carrossel | texto | link | live | evento
        public string Link { get; set; } = "";
        public string Miniatura { get; set; } = "";
        public int Hashtags { get; set; }
        public int TamTexto { get; set; }
        // números (null = a Meta não informou)
        public long? Alcance { get; set; }
        public long? Views { get; set; }
        public long? Curtidas { get; set; }          // reações (FB) / curtidas (IG)
        public long? Comentarios { get; set; }
        public long? Compart { get; set; }
        public long? Salvos { get; set; }
        public long? Interacoes { get; set; }
        public long? Cliques { get; set; }
        public long? Seguiram { get; set; }
        public long? VisitasPerfil { get; set; }
        public double? TempoMedioS { get; set; }      // reels: tempo médio assistido (segundos)
    }

    sealed class DiaMeta { public string Dia { get; set; } = ""; public long? Alcance { get; set; } public long? Views { get; set; } public long? Engaj { get; set; } public long? Seguidores { get; set; } }

    sealed class MarcacaoMeta
    {
        public string Id { get; set; } = "";
        public string Quem { get; set; } = "";
        public string Texto { get; set; } = "";
        public DateTime Data { get; set; }
        public string Link { get; set; } = "";
        public long? Curtidas { get; set; }
        public long? Comentarios { get; set; }
    }

    sealed class DadosMeta
    {
        public string Rede { get; set; } = "";          // facebook | instagram
        public DateTime Coletado { get; set; }
        public ContaMeta Conta { get; set; } = new ContaMeta();
        public List<PostMeta> Posts { get; set; } = new List<PostMeta>();
        public List<DiaMeta> Dias { get; set; } = new List<DiaMeta>();
        public List<MarcacaoMeta> Marcacoes { get; set; } = new List<MarcacaoMeta>();
        public List<string> Metricas { get; set; } = new List<string>();   // as que a Meta aceitou nesta coleta
        public List<string> Avisos { get; set; } = new List<string>();
        public PublicoInfo Publico { get; set; }
    }

    sealed class StoryMeta
    {
        public string Id { get; set; } = "";
        public DateTime Publicado { get; set; }
        public DateTime Lido { get; set; }              // última vez que os números foram lidos
        public string Tipo { get; set; } = "";          // foto | video
        public string Link { get; set; } = "";
        public string Miniatura { get; set; } = "";
        public long? Alcance { get; set; }
        public long? Views { get; set; }
        public long? Respostas { get; set; }
        public long? Compart { get; set; }
        public long? Interacoes { get; set; }
        public long? Seguiram { get; set; }
        public long? VisitasPerfil { get; set; }
        public long? Avancos { get; set; }              // toques para o próximo story
        public long? Voltas { get; set; }               // toques para voltar
        public long? Saidas { get; set; }               // saíram dos stories
        public long? Pulos { get; set; }                // deslizaram para a próxima conta
    }

    static class Meta
    {
        public const string AppId = "1808156350298519";
        const string ConfigId = "2060177414654512";                // "Clara Midias - leitura" (Login do Facebook para Empresas)
        const string Versao = "v24.0";
        const string Graph = "https://graph.facebook.com/" + Versao + "/";
        const string Retorno = "https://www.facebook.com/connect/login_success.html";
        static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(90) };
        static readonly byte[] Entropia = Encoding.UTF8.GetBytes("ClaraMidias-Meta");
        static string Arquivo => Path.Combine(Program.PastaDados, "meta.dat");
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
                    catch (Exception e) { Registro.Info("meta.dat ilegível (outro computador ou outra conta do Windows?): " + e.Message); }
                    return cfg;
                }
            }
        }
        static string G(string k) => C.TryGetValue(k, out var v) ? v ?? "" : "";
        static void Guardar()
        {
            lock (trava) File.WriteAllBytes(Arquivo, ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(C), Entropia, DataProtectionScope.CurrentUser));
        }

        public static bool TemSegredo => G("segredo") != "";
        public static bool Conectado => G("pagina_token") != "";
        public static string Pagina => G("pagina_nome");
        public static string Instagram => G("ig_usuario");
        public static bool TemInstagram => G("ig_id") != "";
        public static DateTime? VenceUsuario => DateTime.TryParse(G("usuario_vence"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : (DateTime?)null;
        public static List<(string id, string nome)> PaginasDisponiveis()
        {
            try { return JsonSerializer.Deserialize<List<string[]>>(G("paginas") == "" ? "[]" : G("paginas")).Select(a => (a[0], a[1])).ToList(); } catch { return new List<(string, string)>(); }
        }

        public static void DefinirSegredo(string s)
        {
            s = (s ?? "").Trim();
            if (!Regex.IsMatch(s, "^[0-9a-f]{32}$")) throw new ErroUsuario("a chave secreta do app tem 32 letras e números (0–9 e a–f) — copie de Configurações do app › Básico › Chave secreta do app");
            C["segredo"] = s; Guardar();
        }

        // ------------------------------------------------------------------ chamadas
        static string Prova(string token)
        {
            using var h = new HMACSHA256(Encoding.UTF8.GetBytes(G("segredo")));
            return Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
        }

        static async Task<JsonNode> Get(string caminho, string token, bool completo = false)
        {
            var url = completo ? caminho : Graph + caminho;
            if (!url.Contains("access_token=")) url += (url.Contains('?') ? "&" : "?") + "access_token=" + Uri.EscapeDataString(token);
            if (!url.Contains("appsecret_proof=") && TemSegredo) url += "&appsecret_proof=" + Prova(token);
            for (int t = 0; ; t++)
            {
                var r = await http.GetAsync(url);
                var texto = await r.Content.ReadAsStringAsync();
                if (r.IsSuccessStatusCode) return JsonNode.Parse(texto);
                var erro = LerErro(texto);
                if (t < 2 && ((int)r.StatusCode >= 500 || erro.codigo is 1 or 2 or 4 or 17 or 32 or 613)) { await Task.Delay(1500 * (t + 1)); continue; }
                throw new ErroMeta(erro.codigo, erro.msg);
            }
        }

        sealed class ErroMeta : ErroUsuario
        {
            public int Codigo;
            public ErroMeta(int codigo, string msg) : base(Explicar(codigo, msg)) { Codigo = codigo; }
        }
        static (int codigo, string msg) LerErro(string texto)
        {
            try { var e = JsonNode.Parse(texto)?["error"]; return ((int?)e?["code"] ?? 0, (string)e?["error_user_msg"] ?? (string)e?["message"] ?? texto); }
            catch { return (0, texto); }
        }
        static string Explicar(int codigo, string msg)
        {
            if (codigo == 190) return "o acesso ao Facebook venceu ou foi retirado — conecte de novo (aba Conexões)";
            if (codigo is 10 or 200 or 3 || msg.Contains("permission", StringComparison.OrdinalIgnoreCase)) return "faltou permissão no Facebook: conecte de novo e deixe todas as opções marcadas (" + msg + ")";
            if (codigo is 4 or 17 or 32 or 613) return "a Meta pediu uma pausa (limite de chamadas) — tente de novo daqui a uns minutos";
            return "Meta (" + codigo + "): " + msg;
        }

        // várias chamadas de uma vez (até 50): devolve o corpo de cada uma, ou null se aquela deu erro
        static async Task<List<JsonNode>> Lote(List<string> caminhos, string token)
        {
            var saida = new List<JsonNode>();
            foreach (var parte in caminhos.Chunk(50))
            {
                var lote = new JsonArray(parte.Select(c => (JsonNode)new JsonObject { ["method"] = "GET", ["relative_url"] = c }).ToArray());
                var campos = new Dictionary<string, string> { ["access_token"] = token, ["batch"] = lote.ToJsonString(), ["include_headers"] = "false" };
                if (TemSegredo) campos["appsecret_proof"] = Prova(token);
                JsonArray resp = null;
                for (int t = 0; t < 3 && resp == null; t++)
                {
                    var r = await http.PostAsync("https://graph.facebook.com/" + Versao, new FormUrlEncodedContent(campos));
                    var texto = await r.Content.ReadAsStringAsync();
                    if (r.IsSuccessStatusCode) { resp = JsonNode.Parse(texto)?.AsArray(); break; }
                    var erro = LerErro(texto);
                    if (t == 2 || !((int)r.StatusCode >= 500 || erro.codigo is 1 or 2 or 4 or 17 or 32 or 613)) throw new ErroMeta(erro.codigo, erro.msg);
                    await Task.Delay(2000 * (t + 1));
                }
                foreach (var item in resp ?? new JsonArray())
                {
                    JsonNode corpo = null;
                    try { if ((int?)item?["code"] == 200) corpo = JsonNode.Parse((string)item["body"]); } catch { }
                    saida.Add(corpo);
                }
            }
            return saida;
        }

        // todas as páginas de uma lista (segue o "next")
        static async Task<List<JsonNode>> Todas(string caminho, string token, int max, Func<JsonNode, bool> continuar = null)
        {
            var itens = new List<JsonNode>();
            var j = await Get(caminho, token);
            while (j != null)
            {
                foreach (var i in j["data"]?.AsArray() ?? new JsonArray()) { if (continuar != null && !continuar(i)) return itens; itens.Add(i); if (itens.Count >= max) return itens; }
                var prox = (string)j["paging"]?["next"];
                if (prox == null) break;
                j = await Get(prox, token, completo: true);
            }
            return itens;
        }

        // ------------------------------------------------------------------ login
        public static async Task Conectar(Form dono, CoreWebView2Environment ambiente)
        {
            if (!TemSegredo) throw new ErroUsuario("cole primeiro a chave secreta do app (passo 1)");
            var estado = Guid.NewGuid().ToString("N");
            var config = ConfigPublicar != "" ? ConfigPublicar : ConfigId;   // (0.1.9) com publicação, se configurada
            var url = $"https://www.facebook.com/{Versao}/dialog/oauth?client_id={AppId}&config_id={config}&response_type=token" +
                      $"&redirect_uri={Uri.EscapeDataString(Retorno)}&state={estado}&display=popup&auth_type=rerequest";
            var volta = await JanelaLogin.Abrir(dono, ambiente, url, Retorno);
            if (volta == null) throw new ErroUsuario("login cancelado");
            var p = Parametros(volta);
            if (p.TryGetValue("error", out var erro)) throw new ErroUsuario("o Facebook recusou: " + (p.GetValueOrDefault("error_description") ?? erro));
            if (p.GetValueOrDefault("state") != estado) throw new ErroUsuario("resposta do Facebook inesperada (tente de novo)");
            var curto = p.GetValueOrDefault("access_token") ?? throw new ErroUsuario("o Facebook não devolveu o acesso");

            // troca pelo acesso longo (60 dias) — precisa da chave secreta
            var r = await http.GetAsync(Graph + "oauth/access_token?grant_type=fb_exchange_token&client_id=" + AppId +
                                        "&client_secret=" + Uri.EscapeDataString(G("segredo")) + "&fb_exchange_token=" + Uri.EscapeDataString(curto));
            var texto = await r.Content.ReadAsStringAsync();
            if (!r.IsSuccessStatusCode) { var e = LerErro(texto); throw new ErroUsuario(e.msg.Contains("secret", StringComparison.OrdinalIgnoreCase) ? "a chave secreta do app não confere — copie de novo em Configurações do app › Básico" : Explicar(e.codigo, e.msg)); }
            var longo = JsonNode.Parse(texto);
            C["usuario_token"] = (string)longo["access_token"];
            var exp = (long?)longo["expires_in"] ?? 60L * 86400;
            C["usuario_vence"] = DateTime.UtcNow.AddSeconds(exp).ToString("o");

            // páginas que a pessoa administra (o acesso de Página tirado de um acesso longo não vence)
            var pags = await Todas("me/accounts?fields=id,name,access_token,instagram_business_account{id,username}&limit=100", C["usuario_token"], 200);
            if (pags.Count == 0) { Guardar(); throw new ErroUsuario("o Facebook não mostrou nenhuma Página — no login, marque a Página da paróquia e a conta do Instagram"); }
            C["paginas_tokens"] = JsonSerializer.Serialize(pags.Select(x => new[] { (string)x["id"], (string)x["name"], (string)x["access_token"], (string)x["instagram_business_account"]?["id"] ?? "", (string)x["instagram_business_account"]?["username"] ?? "" }).ToList());
            C["paginas"] = JsonSerializer.Serialize(pags.Select(x => new[] { (string)x["id"], (string)x["name"] }).ToList());
            var atual = G("pagina_id");
            var escolhida = pags.FirstOrDefault(x => (string)x["id"] == atual) ?? (pags.Count == 1 ? pags[0] : pags.FirstOrDefault(x => ((string)x["name"] ?? "").Contains("Operário", StringComparison.OrdinalIgnoreCase)) ?? pags[0]);
            Escolher((string)escolhida["id"]);
            Registro.Info($"Meta conectado: Página {Pagina}" + (TemInstagram ? $", Instagram @{Instagram}" : " (sem Instagram ligado)"));
        }

        public static void Escolher(string paginaId)
        {
            List<string[]> lista;
            try { lista = JsonSerializer.Deserialize<List<string[]>>(G("paginas_tokens")); } catch { throw new ErroUsuario("conecte de novo"); }
            var p = lista.FirstOrDefault(x => x[0] == paginaId) ?? throw new ErroUsuario("Página não encontrada");
            if (G("pagina_id") != "" && G("pagina_id") != paginaId) Dados.ApagarMeta();
            C["pagina_id"] = p[0]; C["pagina_nome"] = p[1]; C["pagina_token"] = p[2]; C["ig_id"] = p[3]; C["ig_usuario"] = p[4];
            Guardar();
        }

        public static async Task Desconectar()
        {
            var tok = G("usuario_token");
            if (tok != "") try { await http.SendAsync(new HttpRequestMessage(HttpMethod.Delete, Graph + "me/permissions?access_token=" + Uri.EscapeDataString(tok))); } catch { }
            foreach (var k in new[] { "usuario_token", "usuario_vence", "paginas", "paginas_tokens", "pagina_id", "pagina_nome", "pagina_token", "ig_id", "ig_usuario" }) C.Remove(k);
            Guardar();
            Dados.ApagarMeta();
            Registro.Info("Facebook/Instagram desconectados (dados apagados)");
        }

        // ------------------------------------------------------------------ (0.1.9) publicar (fila de publicação)
        // Para publicar, o login precisa de uma "configuração" do Login do Facebook para Empresas com as permissões
        // pages_manage_posts e instagram_content_publish (criada no painel do app). O ID dela é colado em Conexões.
        public static string ConfigPublicar => G("config_publicar");
        public static void DefinirConfigPublicar(string id)
        {
            id = (id ?? "").Trim();
            if (id != "" && !Regex.IsMatch(id, "^[0-9]{6,25}$")) throw new ErroUsuario("o ID da configuração tem só números (copie em Login do Facebook para Empresas › Configurações)");
            if (id == "") C.Remove("config_publicar"); else C["config_publicar"] = id;
            Guardar();
        }

        static readonly HttpClient httpEnvio = new HttpClient { Timeout = TimeSpan.FromMinutes(40) };

        static async Task<JsonNode> Post(string caminho, Dictionary<string, string> campos, string token)
        {
            campos["access_token"] = token;
            if (TemSegredo) campos["appsecret_proof"] = Prova(token);
            for (int t = 0; ; t++)
            {
                var r = await http.PostAsync(Graph + caminho, new FormUrlEncodedContent(campos));
                var texto = await r.Content.ReadAsStringAsync();
                if (r.IsSuccessStatusCode) return JsonNode.Parse(texto);
                var erro = LerErro(texto);
                if (t < 2 && ((int)r.StatusCode >= 500 || erro.codigo is 1 or 2)) { await Task.Delay(2000 * (t + 1)); continue; }
                throw new ErroMeta(erro.codigo, erro.msg);
            }
        }

        // envio do arquivo inteiro para o rupload (Reels do Facebook e do Instagram)
        static async Task Rupload(string url, string arquivo, string token)
        {
            var tam = new FileInfo(arquivo).Length;
            using var fs = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.Read);
            var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StreamContent(fs) };
            req.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
            req.Content.Headers.ContentLength = tam;
            req.Headers.TryAddWithoutValidation("Authorization", "OAuth " + token);
            req.Headers.TryAddWithoutValidation("offset", "0");
            req.Headers.TryAddWithoutValidation("file_size", tam.ToString(CultureInfo.InvariantCulture));
            var r = await httpEnvio.SendAsync(req);
            var texto = await r.Content.ReadAsStringAsync();
            if (!r.IsSuccessStatusCode) { var e = LerErro(texto); throw new ErroMeta(e.codigo, "envio do vídeo: " + e.msg); }
        }

        static string Token => G("pagina_token") is var t && t != "" ? t : throw new ErroUsuario("conecte o Facebook na aba Conexões");

        public static async Task<(string id, string link, string aviso)> PublicarReelFacebook(Publicacao p, DateTime? agendar)
        {
            var tok = Token; var pag = G("pagina_id");
            var ini = await Post(pag + "/video_reels", new() { ["upload_phase"] = "start" }, tok);
            var vid = (string)ini?["video_id"] ?? throw new ErroUsuario("o Facebook não abriu o envio do Reel");
            await Rupload($"https://rupload.facebook.com/video-upload/{Versao}/{vid}", p.Corte, tok);
            var fim = new Dictionary<string, string>
            {
                ["video_id"] = vid, ["upload_phase"] = "finish", ["video_state"] = agendar != null ? "SCHEDULED" : "PUBLISHED",
                ["description"] = p.Legenda ?? "",
            };
            if (!string.IsNullOrWhiteSpace(p.Titulo)) fim["title"] = p.Titulo.Length > 255 ? p.Titulo[..255] : p.Titulo;
            if (agendar != null) fim["scheduled_publish_time"] = new DateTimeOffset(agendar.Value).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
            await Post(pag + "/video_reels", fim, tok);
            Registro.Info($"Facebook: Reel {vid} " + (agendar != null ? "agendado para " + agendar.Value.ToString("dd/MM HH:mm") : "publicado"));
            string aviso = null;
            if (p.Capa != null)
                try
                {
                    // a capa entra pelo vídeo (a Meta não documenta isso para Reels: se recusar, fica o quadro do vídeo)
                    using var form = new MultipartFormDataContent();
                    var img = new ByteArrayContent(await File.ReadAllBytesAsync(p.Capa)); img.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
                    form.Add(img, "source", "capa.jpg");
                    form.Add(new StringContent("true"), "is_preferred");
                    form.Add(new StringContent(tok), "access_token");
                    if (TemSegredo) form.Add(new StringContent(Prova(tok)), "appsecret_proof");
                    var r = await http.PostAsync(Graph + vid + "/thumbnails", form);
                    if (!r.IsSuccessStatusCode) { var e = LerErro(await r.Content.ReadAsStringAsync()); aviso = "a capa não entrou (" + e.msg + ") — ficou um quadro do vídeo"; Registro.Info("Facebook: capa recusada: " + e.msg); }
                }
                catch (Exception e) { aviso = "a capa não entrou — ficou um quadro do vídeo"; Registro.Erro("Facebook: capa", e); }
            return (vid, "https://www.facebook.com/reel/" + vid, aviso);
        }

        // (1.0.6) muda a hora de um Reel agendado (o vídeo já está no Facebook, esperando)
        public static async Task MudarHora(string id, DateTime nova)
        {
            await Post(Uri.EscapeDataString(id), new() { ["scheduled_publish_time"] = new DateTimeOffset(nova).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture) }, Token);
            Registro.Info($"Facebook: Reel {id} reagendado para {nova:dd/MM HH:mm}");
        }

        public static async Task ApagarVideo(string id)
        {
            var tok = Token;
            var url = Graph + Uri.EscapeDataString(id) + "?access_token=" + Uri.EscapeDataString(tok) + (TemSegredo ? "&appsecret_proof=" + Prova(tok) : "");
            var r = await http.SendAsync(new HttpRequestMessage(HttpMethod.Delete, url));
            if (!r.IsSuccessStatusCode) { var e = LerErro(await r.Content.ReadAsStringAsync()); if (e.codigo != 100) throw new ErroMeta(e.codigo, e.msg); }
            Registro.Info("Facebook: agendamento cancelado, vídeo " + id + " apagado");
        }

        // Instagram: cria o contêiner, envia o vídeo, espera o Instagram processar e publica. O id do contêiner é
        // guardado (guardar) para continuar de onde parou se o programa fechar no meio (o contêiner vale 24 h).
        // (26/12/2026) 👥 perfis no Instagram: nome de usuário sem o @, minúsculo, só letras/números/ponto/sublinhado
        public static List<string> Usuarios(IEnumerable<string> l) => (l ?? Enumerable.Empty<string>())
            .Select(u => (u ?? "").Trim().TrimStart('@').ToLowerInvariant())
            .Where(u => System.Text.RegularExpressions.Regex.IsMatch(u, @"^[a-z0-9._]{1,30}$")).Distinct().ToList();
        // legenda do Instagram + "@perfil" de quem ainda não aparece no texto (o Instagram aceita até 20 @ por post)
        static string LegendaInstagram(string legenda, IEnumerable<string> mencoes)
        {
            legenda ??= "";
            var ja = System.Text.RegularExpressions.Regex.Matches(legenda, @"@([A-Za-z0-9._]+)").Select(x => x.Groups[1].Value.ToLowerInvariant()).ToList();
            var novos = Usuarios(mencoes).Where(u => !ja.Contains(u)).Take(Math.Max(0, 20 - ja.Count)).ToList();
            return novos.Count == 0 ? legenda : legenda.TrimEnd() + (legenda.Trim() == "" ? "" : "\n\n") + string.Join(" ", novos.Select(u => "@" + u));
        }

        public static async Task<(string id, string link, string aviso)> PublicarReelInstagram(Publicacao p, string conteiner, Action<string> guardar, int? capaMs)
        {
            var tok = Token; var ig = G("ig_id");
            if (ig == "") throw new ErroUsuario("a Página conectada não tem Instagram ligado");
            string st = null, aviso = null;
            // (1.0.6) com o R2 configurado, o Instagram baixa o vídeo de lá (video_url) — o envio direto recusa Reels acima de ~35 s
            var nomeR2 = "ig-" + p.Id + ".mp4";
            // (1.0.7) o contêiner guardado vem como "id|quando foi aberto (UTC)"; sem a hora = feito antes da 1.0.7
            DateTime? aberto = null;
            if (conteiner != null && conteiner.Split('|') is { Length: 2 } partes)
            {
                conteiner = partes[0];
                if (DateTime.TryParse(partes[1], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var q)) aberto = q.ToUniversalTime();
            }
            if (conteiner != null)
                try { st = (string)(await Get(conteiner + "?fields=status_code", tok))?["status_code"]; } catch { st = null; }
            // (1.0.7) envio preso em "processando" há mais de 1 h (ou de antes da 1.0.7) não sai mais: desiste dele e faz um novo
            if (st == "IN_PROGRESS" && (aberto == null || DateTime.UtcNow - aberto.Value > TimeSpan.FromHours(1)))
            {
                Registro.Info("Instagram: envio " + conteiner + " preso em processamento" + (aberto == null ? "" : " desde " + aberto.Value.ToLocalTime().ToString("HH:mm")) + "; abrindo um novo");
                guardar(null); st = null;
            }
            if (st is null or "ERROR" or "EXPIRED")
            {
                var marcar = Usuarios(p.MarcarIg); var colab = Usuarios(p.Colaboradores).Take(3).ToList();
                var campos = new Dictionary<string, string>
                {
                    ["media_type"] = "REELS", ["caption"] = LegendaInstagram(p.Legenda, p.Mencoes), ["share_to_feed"] = "true",
                };
                if (R2.Configurado) campos["video_url"] = await R2.Enviar(p.Corte, nomeR2);
                else campos["upload_type"] = "resumable";
                if (capaMs != null) campos["thumb_offset"] = capaMs.Value.ToString(CultureInfo.InvariantCulture);
                if (marcar.Count > 0) campos["user_tags"] = new JsonArray(marcar.Select(u => (JsonNode)new JsonObject { ["username"] = u }).ToArray()).ToJsonString();
                if (colab.Count > 0) campos["collaborators"] = new JsonArray(colab.Select(u => (JsonNode)JsonValue.Create(u)).ToArray()).ToJsonString();
                JsonNode c;
                try { c = await Post(ig + "/media", campos, tok); }
                catch (ErroMeta e) when (e.Codigo != 190 && (marcar.Count > 0 || colab.Count > 0))
                {
                    // perfil privado, nome errado, marcação em Reel não aceita…: o post sai mesmo assim, com essas pessoas no @ da legenda
                    Registro.Info("Instagram: marcação/colaboradores recusados (" + e.Message + "); vai sem eles");
                    campos.Remove("user_tags"); campos.Remove("collaborators");
                    campos["caption"] = LegendaInstagram(p.Legenda, (p.Mencoes ?? new List<string>()).Concat(marcar).Concat(colab));
                    aviso = "o Instagram não aceitou " + (colab.Count > 0 ? "o convite de colaborador" + (marcar.Count > 0 ? " nem " : "") : "") + (marcar.Count > 0 ? "a marcação no vídeo" : "") +
                        " (" + e.Message + ") — saiu com @" + string.Join(" @", marcar.Concat(colab)) + " na legenda";
                    c = await Post(ig + "/media", campos, tok);
                }
                conteiner = (string)c?["id"] ?? throw new ErroUsuario("o Instagram não abriu o envio do Reel");
                guardar(conteiner + "|" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                if (!campos.ContainsKey("video_url"))
                    try { await Rupload($"https://rupload.facebook.com/ig-api-upload/{Versao}/{conteiner}", p.Corte, tok); }
                    catch (ErroMeta e) when (e.Message.Contains("ProcessingFailed", StringComparison.OrdinalIgnoreCase) || e.Message.Contains("Request processing failed", StringComparison.OrdinalIgnoreCase))
                    {
                        guardar(null);
                        throw new ErroUsuario("o Instagram recusou o envio direto do vídeo (desde nov/2026 ele só aceita assim Reels de até ~35 s) — configure o R2 em Conexões para mandar vídeos longos");
                    }
                st = "IN_PROGRESS";
            }
            // (1.0.6) 26/12/2026: um Reel de 96 MB levou mais de 10 min para processar — espera até ~30 min e, se ainda
            // estiver processando, guarda o contêiner para a próxima tentativa continuar dele (sem mandar o vídeo de novo)
            for (int i = 0; st is "IN_PROGRESS" && i < 120; i++)
            {
                await Task.Delay(15000);
                try { st = (string)(await Get(conteiner + "?fields=status_code,status", tok))?["status_code"]; } catch (HttpRequestException) { }
            }
            // o Instagram já tem o vídeo (ou desistiu dele): o arquivo do R2 não serve mais
            if (st != "IN_PROGRESS" && R2.Configurado) await R2.Apagar(nomeR2);
            if (st == "IN_PROGRESS") throw new ErroUsuario("o Instagram ainda está processando o vídeo — use Tentar de novo daqui a pouco (continua do mesmo envio)");
            if (st == "PUBLISHED") throw new ErroUsuario("este Reel já tinha sido publicado (confira no Instagram)");
            if (st != "FINISHED")
            {
                string det = null; try { det = (string)(await Get(conteiner + "?fields=status", tok))?["status"]; } catch { }
                guardar(null);
                throw new ErroUsuario("o Instagram não aceitou o vídeo (" + (st ?? "?") + (det != null ? ": " + det : "") + ")");
            }
            var pub = await Post(ig + "/media_publish", new() { ["creation_id"] = conteiner }, tok);
            var mid = (string)pub?["id"] ?? throw new ErroUsuario("o Instagram não devolveu o post publicado");
            string link = null; try { link = (string)(await Get(mid + "?fields=permalink", tok))?["permalink"]; } catch { }
            Registro.Info("Instagram: Reel publicado " + mid);
            if (aviso == null && Usuarios(p.Colaboradores).Count > 0) aviso = "convite de colaborador enviado — o post aparece no perfil da pessoa quando ela aceitar no Instagram";
            return (mid, link ?? "https://www.instagram.com/" + G("ig_usuario"), aviso);
        }

        static Dictionary<string, string> Parametros(string url)
        {
            var d = new Dictionary<string, string>();
            var u = new Uri(url);
            foreach (var parte in (u.Query.TrimStart('?') + "&" + u.Fragment.TrimStart('#')).Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var i = parte.IndexOf('='); if (i <= 0) continue;
                d[parte[..i]] = Uri.UnescapeDataString(parte[(i + 1)..].Replace('+', ' '));
            }
            return d;
        }

        // ------------------------------------------------------------------ utilidades da coleta
        static readonly CultureInfo ci = CultureInfo.InvariantCulture;
        static DateTime Hora(string s)
        {
            if (string.IsNullOrEmpty(s)) return DateTime.MinValue;
            s = Regex.Replace(s, @"([+-]\d\d)(\d\d)$", "$1:$2");     // "+0000" → "+00:00"
            return DateTimeOffset.TryParse(s, ci, DateTimeStyles.None, out var d) ? d.LocalDateTime : DateTime.MinValue;
        }
        static long? Num(JsonNode n)
        {
            if (n == null) return null;
            try { if (n is JsonValue v && v.TryGetValue<long>(out var l)) return l; } catch { }
            try { if (n is JsonValue v2 && v2.TryGetValue<double>(out var d)) return (long)Math.Round(d); } catch { }
            if (n is JsonObject o) { long s = 0; foreach (var kv in o) s += Num(kv.Value) ?? 0; return s; }   // ex.: reações por tipo
            return long.TryParse(n.ToString(), out var x) ? x : null;
        }
        static double? Dbl(JsonNode n) { try { return n?.GetValue<double>(); } catch { return double.TryParse(n?.ToString(), NumberStyles.Any, ci, out var d) ? d : null; } }
        // valor de uma métrica de /insights (formato "values" ou "total_value")
        static Dictionary<string, JsonNode> Valores(JsonNode insights)
        {
            var d = new Dictionary<string, JsonNode>();
            foreach (var m in insights?["data"]?.AsArray() ?? new JsonArray())
            {
                var nome = (string)m?["name"]; if (nome == null) continue;
                d[nome] = m["total_value"]?["value"] ?? m["values"]?.AsArray().LastOrDefault()?["value"];
            }
            return d;
        }
        static int Hashtags(string t) => Regex.Matches(t ?? "", @"#\w+").Count;
        static string Resumo(string t) { t = Regex.Replace(t ?? "", @"\s+", " ").Trim(); return t.Length > 140 ? t[..140] + "…" : t; }

        // quais métricas a Meta aceita para este tipo de objeto (testa uma a uma numa amostra)
        static async Task<List<string>> Sondar(string objetoId, IEnumerable<string> candidatas, string token, string extra = "")
        {
            var ok = new List<string>();
            var cands = candidatas.ToList();
            var resp = await Lote(cands.Select(m => objetoId + "/insights?metric=" + m + extra).ToList(), token);
            for (int i = 0; i < cands.Count; i++) if (resp[i]?["data"] != null) ok.Add(cands[i]);
            return ok;
        }

        // ------------------------------------------------------------------ coleta do Facebook
        public static async Task<DadosMeta> ColetarFacebook(Action<string> andamento)
        {
            var tok = G("pagina_token"); var pid = G("pagina_id");
            if (tok == "") throw new ErroUsuario("o Facebook ainda não está conectado (aba Conexões)");
            var d = new DadosMeta { Rede = "facebook", Coletado = DateTime.Now };
            andamento?.Invoke("Facebook: lendo a Página…");
            var p = await Get(pid + "?fields=id,name,username,link,fan_count,followers_count,picture.type(large){url}", tok);
            d.Conta = new ContaMeta { Id = pid, Nome = (string)p["name"] ?? "", Usuario = (string)p["username"] ?? "", Link = (string)p["link"] ?? "",
                Foto = (string)p["picture"]?["data"]?["url"] ?? "", Seguidores = Num(p["followers_count"]) ?? 0, Curtidas = Num(p["fan_count"]) ?? 0 };

            // publicações do último ano (até 600)
            andamento?.Invoke("Facebook: lendo as publicações…");
            var desde = DateTimeOffset.Now.AddDays(-365).ToUnixTimeSeconds();
            var posts = await Todas(pid + "/published_posts?fields=id,message,created_time,permalink_url,full_picture,status_type,attachments{media_type,type},shares," +
                                    "reactions.summary(total_count).limit(0),comments.summary(total_count).limit(0)&since=" + desde + "&limit=100", tok, 600);
            foreach (var x in posts)
            {
                var anexo = x["attachments"]?["data"]?[0];
                var mt = ((string)anexo?["media_type"] ?? "").ToLowerInvariant(); var tp = ((string)anexo?["type"] ?? "").ToLowerInvariant(); var st = ((string)x["status_type"] ?? "").ToLowerInvariant();
                var tipo = tp.Contains("live") || st.Contains("live") ? "live" : tp.Contains("reel") ? "reel" : mt == "video" || tp.Contains("video") ? "video"
                         : tp == "album" || tp.Contains("multi") ? "carrossel" : mt == "photo" || mt == "album" || tp.Contains("photo") ? "foto"
                         : tp == "event" ? "evento" : mt == "link" || tp.Contains("share") ? "link" : "texto";
                var texto = (string)x["message"] ?? "";
                d.Posts.Add(new PostMeta { Id = (string)x["id"], Texto = Resumo(texto), TamTexto = texto.Length, Hashtags = Hashtags(texto), Publicado = Hora((string)x["created_time"]),
                    Tipo = tipo, Link = (string)x["permalink_url"] ?? "", Miniatura = (string)x["full_picture"] ?? "",
                    Curtidas = Num(x["reactions"]?["summary"]?["total_count"]), Comentarios = Num(x["comments"]?["summary"]?["total_count"]), Compart = Num(x["shares"]?["count"]) ?? 0 });
            }

            // métricas por publicação (sonda numa publicação de amostra)
            if (d.Posts.Count > 0)
            {
                andamento?.Invoke("Facebook: vendo quais métricas a Meta oferece…");
                var amostra = d.Posts.OrderByDescending(x => x.Publicado).Skip(Math.Min(2, d.Posts.Count - 1)).First().Id;
                var aceitas = await Sondar(amostra, new[] { "post_total_media_view_unique", "post_media_view", "post_impressions_unique", "post_impressions", "post_clicks", "post_video_views" }, tok);
                d.Metricas.AddRange(aceitas.Select(m => "fb:" + m));
                if (aceitas.Count == 0) d.Avisos.Add("A Meta não liberou métricas de alcance por publicação para esta Página (conferir a permissão read_insights).");
                else
                {
                    var lista = d.Posts.ToList();
                    for (int i = 0; i < lista.Count; i += 50)
                    {
                        andamento?.Invoke($"Facebook: métricas das publicações… {i} de {lista.Count}");
                        var parte = lista.Skip(i).Take(50).ToList();
                        var resp = await Lote(parte.Select(x => x.Id + "/insights?metric=" + string.Join(",", aceitas)).ToList(), tok);
                        for (int k = 0; k < parte.Count; k++) AplicarFb(parte[k], Valores(resp[k]));
                    }
                    // a Meta às vezes aceita a métrica de alcance mas devolve 0 em tudo (métrica esvaziada): melhor "sem dado" que zero
                    if (d.Posts.All(x => (x.Alcance ?? 0) == 0) && d.Posts.Any(x => (x.Views ?? 0) > 0))
                    {
                        foreach (var x in d.Posts) x.Alcance = null;
                        d.Metricas.RemoveAll(m => m is "fb:post_total_media_view_unique" or "fb:post_impressions_unique");
                    }
                }
            }

            // a Página dia a dia (90 dias)
            try
            {
                andamento?.Invoke("Facebook: lendo os últimos 90 dias…");
                var ate = DateTimeOffset.Now.ToUnixTimeSeconds(); var de = DateTimeOffset.Now.AddDays(-90).ToUnixTimeSeconds();
                var cands = new[] { "page_total_media_view_unique", "page_media_view", "page_impressions_unique", "page_post_engagements", "page_daily_follows_unique", "page_follows" };
                var aceitas = await Sondar(pid, cands, tok, "&period=day&since=" + DateTimeOffset.Now.AddDays(-3).ToUnixTimeSeconds() + "&until=" + ate);
                d.Metricas.AddRange(aceitas.Select(m => "fb:" + m));
                if (aceitas.Count > 0)
                {
                    var j = await Get(pid + "/insights?metric=" + string.Join(",", aceitas) + "&period=day&since=" + de + "&until=" + ate, tok);
                    var porDia = new SortedDictionary<string, DiaMeta>();
                    foreach (var m in j["data"]?.AsArray() ?? new JsonArray())
                        foreach (var val in m["values"]?.AsArray() ?? new JsonArray())
                        {
                            var dia = Hora((string)val["end_time"]).AddDays(-1).ToString("yyyy-MM-dd");   // "end_time" é o fim do dia
                            if (!porDia.TryGetValue(dia, out var dm)) porDia[dia] = dm = new DiaMeta { Dia = dia };
                            var n = Num(val["value"]);
                            switch ((string)m["name"])
                            {
                                case "page_total_media_view_unique": dm.Alcance = n; break;
                                case "page_impressions_unique": dm.Alcance ??= n; break;
                                case "page_media_view": dm.Views = n; break;
                                case "page_post_engagements": dm.Engaj = n; break;
                                case "page_daily_follows_unique": dm.Seguidores = n; break;
                                case "page_follows": if (dm.Seguidores == null) dm.Seguidores = null; break;   // total acumulado: não é "ganhos no dia"
                            }
                        }
                    d.Dias = porDia.Values.ToList();
                }
            }
            catch (ErroUsuario e) { d.Avisos.Add("Dia a dia da Página indisponível: " + e.Message); }

            // quem marcou a Página
            try
            {
                andamento?.Invoke("Facebook: marcações…");
                var t = await Todas(pid + "/tagged?fields=id,message,created_time,permalink_url,from{name}&limit=50", tok, 100);
                d.Marcacoes = t.Select(x => new MarcacaoMeta { Id = (string)x["id"], Quem = (string)x["from"]?["name"] ?? "", Texto = Resumo((string)x["message"]), Data = Hora((string)x["created_time"]), Link = (string)x["permalink_url"] ?? "" }).ToList();
            }
            catch (ErroUsuario e) { d.Avisos.Add("Marcações indisponíveis: " + e.Message); }

            Dados.SalvarMeta(d);
            Registro.Info($"coleta do Facebook: {d.Posts.Count} publicações, {d.Dias.Count} dias, métricas: {string.Join(" ", d.Metricas)}");
            return d;
        }

        static void AplicarFb(PostMeta post, Dictionary<string, JsonNode> v)
        {
            post.Alcance = Num(v.GetValueOrDefault("post_total_media_view_unique")) ?? Num(v.GetValueOrDefault("post_impressions_unique"));
            post.Views = Num(v.GetValueOrDefault("post_media_view")) ?? Num(v.GetValueOrDefault("post_impressions"));
            post.Cliques = Num(v.GetValueOrDefault("post_clicks"));
            var vv = Num(v.GetValueOrDefault("post_video_views")); if (post.Tipo is "video" or "reel" or "live" && vv > 0 && vv > (post.Views ?? 0)) post.Views = vv;
        }

        static void AplicarIg(PostMeta post, Dictionary<string, JsonNode> v)
        {
            post.Alcance = Num(v.GetValueOrDefault("reach")); post.Views = Num(v.GetValueOrDefault("views"));
            post.Salvos = Num(v.GetValueOrDefault("saved")); post.Compart = Num(v.GetValueOrDefault("shares"));
            post.Interacoes = Num(v.GetValueOrDefault("total_interactions")); post.Seguiram = Num(v.GetValueOrDefault("follows"));
            post.VisitasPerfil = Num(v.GetValueOrDefault("profile_visits"));
            var tm = Dbl(v.GetValueOrDefault("ig_reels_avg_watch_time")); if (tm != null) post.TempoMedioS = tm / 1000.0;   // vem em milissegundos
            post.Curtidas ??= Num(v.GetValueOrDefault("likes")); post.Comentarios ??= Num(v.GetValueOrDefault("comments"));
        }

        // (0.1.3) Acompanhamento de hora em hora: relê os números das publicações das últimas 72 h (com as métricas que a
        // última coleta completa descobriu) e diz se saiu publicação nova (aí a tela pede uma coleta completa).
        public static async Task<(int relidos, bool novo)> AtualizarRecentes(string rede)
        {
            var d = rede == "facebook" ? Dados.Fb : Dados.Ig;
            var tok = G("pagina_token"); var conta = rede == "facebook" ? G("pagina_id") : G("ig_id");
            if (d == null || !Conectado || tok == "" || conta == "") return (0, false);
            var conhecidos = d.Posts.Select(p => p.Id).ToHashSet();
            var ult = await Get(conta + (rede == "facebook" ? "/published_posts?fields=id&limit=5" : "/media?fields=id&limit=5"), tok);
            var novo = (ult?["data"]?.AsArray() ?? new JsonArray()).Any(x => !conhecidos.Contains((string)x["id"]));
            var recentes = d.Posts.Where(p => DateTime.Now - p.Publicado < TimeSpan.FromHours(72)).ToList();
            if (recentes.Count == 0) return (0, novo);

            List<string> Metr(string prefixo) => d.Metricas.Where(m => m.StartsWith(prefixo)).Select(m => m[prefixo.Length..]).Where(m => !m.StartsWith("page_")).Distinct().ToList();
            var caminhos = new List<(PostMeta post, bool insights, string caminho)>();
            foreach (var p in recentes)
            {
                if (rede == "facebook")
                {
                    var m = Metr("fb:").Where(x => x.StartsWith("post_")).ToList();
                    if (m.Count > 0) caminhos.Add((p, true, p.Id + "/insights?metric=" + string.Join(",", m)));
                    caminhos.Add((p, false, p.Id + "?fields=shares,reactions.summary(total_count).limit(0),comments.summary(total_count).limit(0)"));
                }
                else
                {
                    var m = Metr(p.Tipo == "reel" ? "ig-reel:" : "ig-feed:");
                    if (m.Count > 0) caminhos.Add((p, true, p.Id + "/insights?metric=" + string.Join(",", m)));
                    caminhos.Add((p, false, p.Id + "?fields=like_count,comments_count"));
                }
            }
            for (int i = 0; i < caminhos.Count; i += 50)
            {
                var parte = caminhos.Skip(i).Take(50).ToList();
                var resp = await Lote(parte.Select(c => c.caminho).ToList(), tok);
                for (int k = 0; k < parte.Count; k++)
                {
                    var (post, ins, _) = parte[k]; var j = resp[k]; if (j == null) continue;
                    if (ins) { if (rede == "facebook") AplicarFb(post, Valores(j)); else AplicarIg(post, Valores(j)); }
                    else if (rede == "facebook")
                    {
                        post.Curtidas = Num(j["reactions"]?["summary"]?["total_count"]) ?? post.Curtidas;
                        post.Comentarios = Num(j["comments"]?["summary"]?["total_count"]) ?? post.Comentarios;
                        post.Compart = Num(j["shares"]?["count"]) ?? post.Compart ?? 0;
                    }
                    else
                    {
                        post.Curtidas = Num(j["like_count"]) ?? post.Curtidas;
                        post.Comentarios = Num(j["comments_count"]) ?? post.Comentarios;
                    }
                }
            }
            Dados.AtualizarMeta(d, recentes);
            return (recentes.Count, novo);
        }

        // (0.1.3) Comentários dos posts dos últimos 30 dias (até 40 posts com comentários). "Respondido" = a própria
        // Página/conta respondeu. Precisa de pages_read_user_content (Facebook) e instagram_manage_comments (Instagram).
        public static async Task<List<Comentario>> LerComentarios(string rede)
        {
            var r = new List<Comentario>();
            var d = rede == "facebook" ? Dados.Fb : Dados.Ig;
            var tok = G("pagina_token"); var pid = G("pagina_id"); var eu = G("ig_usuario");
            if (d == null || !Conectado || tok == "") return r;
            if (rede == "instagram" && eu == "") eu = d.Conta.Usuario;
            var posts = d.Posts.Where(p => DateTime.Now - p.Publicado <= TimeSpan.FromDays(30) && (p.Comentarios ?? 1) > 0).OrderByDescending(p => p.Publicado).Take(40).ToList();
            if (posts.Count == 0) return r;
            var caminhos = posts.Select(p => rede == "facebook"
                ? p.Id + "/comments?fields=id,message,created_time,from{id,name},permalink_url,like_count,comment_count,comments.limit(10){from{id}}&filter=toplevel&order=reverse_chronological&limit=50"
                : p.Id + "/comments?fields=id,text,timestamp,username,like_count,replies{username}&limit=50").ToList();
            var resp = await Lote(caminhos, tok);
            var falhas = 0;
            for (int k = 0; k < posts.Count; k++)
            {
                var p = posts[k]; var j = resp.ElementAtOrDefault(k);
                if (j == null) { falhas++; continue; }
                foreach (var c in j["data"]?.AsArray() ?? new JsonArray())
                {
                    if (rede == "facebook")
                    {
                        if ((string)c["from"]?["id"] == pid) continue;   // comentário da própria Página
                        var resp2 = c["comments"]?["data"]?.AsArray() ?? new JsonArray();
                        r.Add(new Comentario
                        {
                            Rede = rede, Id = (string)c["id"] ?? "", PostId = p.Id, PostTitulo = p.Texto, Quem = (string)c["from"]?["name"] ?? "(pessoa do Facebook)",
                            Texto = (string)c["message"] ?? "", Data = Hora((string)c["created_time"]), Link = (string)c["permalink_url"] ?? p.Link,
                            Curtidas = Num(c["like_count"]), Respostas = Num(c["comment_count"]), Respondido = resp2.Any(x => (string)x["from"]?["id"] == pid),
                        });
                    }
                    else
                    {
                        var quem = (string)c["username"] ?? "";
                        if (quem != "" && string.Equals(quem, eu, StringComparison.OrdinalIgnoreCase)) continue;   // da própria conta
                        var resp2 = c["replies"]?["data"]?.AsArray() ?? new JsonArray();
                        r.Add(new Comentario
                        {
                            Rede = rede, Id = (string)c["id"] ?? "", PostId = p.Id, PostTitulo = p.Texto, Quem = quem != "" ? "@" + quem : "(pessoa do Instagram)",
                            Texto = (string)c["text"] ?? "", Data = Hora((string)c["timestamp"]), Link = p.Link, Curtidas = Num(c["like_count"]),
                            Respostas = resp2.Count, Respondido = resp2.Any(x => string.Equals((string)x["username"], eu, StringComparison.OrdinalIgnoreCase)),
                        });
                    }
                }
            }
            if (falhas == posts.Count) throw new ErroUsuario("a Meta não deixou ler os comentários (conferir a permissão " + (rede == "facebook" ? "pages_read_user_content" : "instagram_manage_comments") + ")");
            return r;
        }

        // ------------------------------------------------------------------ coleta do Instagram
        public static async Task<DadosMeta> ColetarInstagram(Action<string> andamento)
        {
            var tok = G("pagina_token"); var ig = G("ig_id");
            if (ig == "") throw new ErroUsuario("a Página conectada não tem conta do Instagram ligada");
            var d = new DadosMeta { Rede = "instagram", Coletado = DateTime.Now };
            andamento?.Invoke("Instagram: lendo a conta…");
            var c = await Get(ig + "?fields=id,username,name,profile_picture_url,followers_count,media_count", tok);
            d.Conta = new ContaMeta { Id = ig, Nome = (string)c["name"] ?? "", Usuario = (string)c["username"] ?? "", Foto = (string)c["profile_picture_url"] ?? "",
                Link = "https://www.instagram.com/" + (string)c["username"] + "/", Seguidores = Num(c["followers_count"]) ?? 0, Posts = Num(c["media_count"]) ?? 0 };

            andamento?.Invoke("Instagram: lendo as publicações…");
            var limite = DateTime.Now.AddDays(-730);
            var midias = await Todas(ig + "/media?fields=id,caption,media_type,media_product_type,timestamp,permalink,thumbnail_url,media_url,like_count,comments_count&limit=100", tok, 800,
                                     x => Hora((string)x["timestamp"]) >= limite);
            foreach (var x in midias)
            {
                var mt = (string)x["media_type"] ?? ""; var pt = (string)x["media_product_type"] ?? "";
                var tipo = pt == "REELS" ? "reel" : mt == "CAROUSEL_ALBUM" ? "carrossel" : mt == "VIDEO" ? "video" : "foto";
                var texto = (string)x["caption"] ?? "";
                d.Posts.Add(new PostMeta { Id = (string)x["id"], Texto = Resumo(texto), TamTexto = texto.Length, Hashtags = Hashtags(texto), Publicado = Hora((string)x["timestamp"]),
                    Tipo = tipo, Link = (string)x["permalink"] ?? "", Miniatura = (string)x["thumbnail_url"] ?? (mt == "VIDEO" ? "" : (string)x["media_url"] ?? ""),
                    Curtidas = Num(x["like_count"]), Comentarios = Num(x["comments_count"]) });
            }

            // métricas por publicação: sonda separada para reels e para o feed
            var feedCands = new[] { "reach", "views", "saved", "shares", "total_interactions", "follows", "profile_visits", "likes", "comments" };
            var reelCands = new[] { "reach", "views", "saved", "shares", "total_interactions", "ig_reels_avg_watch_time", "likes", "comments" };
            foreach (var grupo in d.Posts.GroupBy(x => x.Tipo == "reel"))
            {
                var lista = grupo.ToList();
                var amostra = lista.OrderByDescending(x => x.Publicado).Skip(Math.Min(1, lista.Count - 1)).First().Id;
                andamento?.Invoke("Instagram: vendo quais métricas a Meta oferece…");
                var aceitas = await Sondar(amostra, grupo.Key ? reelCands : feedCands, tok);
                d.Metricas.AddRange(aceitas.Select(m => (grupo.Key ? "ig-reel:" : "ig-feed:") + m));
                if (aceitas.Count == 0) { d.Avisos.Add("A Meta não liberou métricas de " + (grupo.Key ? "reels" : "posts do feed") + " (conferir a permissão instagram_manage_insights)."); continue; }
                for (int i = 0; i < lista.Count; i += 50)
                {
                    andamento?.Invoke($"Instagram: métricas das publicações… {i} de {lista.Count}");
                    var parte = lista.Skip(i).Take(50).ToList();
                    var resp = await Lote(parte.Select(x => x.Id + "/insights?metric=" + string.Join(",", aceitas)).ToList(), tok);
                    for (int k = 0; k < parte.Count; k++) AplicarIg(parte[k], Valores(resp[k]));
                }
            }

            // a conta dia a dia: alcance (90 dias, de 30 em 30) e seguidores ganhos (30 dias)
            try
            {
                andamento?.Invoke("Instagram: lendo os últimos 90 dias…");
                var porDia = new SortedDictionary<string, DiaMeta>();
                for (int bloco = 0; bloco < 3; bloco++)
                {
                    var ate = DateTimeOffset.Now.AddDays(-30 * bloco); var de = ate.AddDays(-29);
                    var j = await Get(ig + "/insights?metric=reach&period=day&since=" + de.ToUnixTimeSeconds() + "&until=" + ate.ToUnixTimeSeconds(), tok);
                    foreach (var val in j["data"]?[0]?["values"]?.AsArray() ?? new JsonArray())
                    {
                        var dia = Hora((string)val["end_time"]).AddDays(-1).ToString("yyyy-MM-dd");
                        if (!porDia.TryGetValue(dia, out var dm)) porDia[dia] = dm = new DiaMeta { Dia = dia };
                        dm.Alcance = Num(val["value"]);
                    }
                }
                try
                {
                    var j = await Get(ig + "/insights?metric=follower_count&period=day&since=" + DateTimeOffset.Now.AddDays(-29).ToUnixTimeSeconds() + "&until=" + DateTimeOffset.Now.ToUnixTimeSeconds(), tok);
                    foreach (var val in j["data"]?[0]?["values"]?.AsArray() ?? new JsonArray())
                    {
                        var dia = Hora((string)val["end_time"]).AddDays(-1).ToString("yyyy-MM-dd");
                        if (!porDia.TryGetValue(dia, out var dm)) porDia[dia] = dm = new DiaMeta { Dia = dia };
                        dm.Seguidores = Num(val["value"]);
                    }
                }
                catch (ErroUsuario e) { Registro.Info("Instagram follower_count: " + e.Message); }
                // (0.1.3) visualizações dia a dia (pedido do Iago, 20/12/2026: o relatório mostrava só o alcance do Instagram, bem
                // menor que as "visualizações" do app). A Meta só dá "views" da conta como total de um intervalo: um pedido por dia, em lote.
                try
                {
                    andamento?.Invoke("Instagram: visualizações dia a dia…");
                    var cam = new List<string>(); var diasV = new List<string>();
                    for (int i = 1; i <= 90; i++)
                    {
                        var d0 = DateTime.Today.AddDays(-i);
                        cam.Add($"{ig}/insights?metric=views&period=day&metric_type=total_value&since={new DateTimeOffset(d0).ToUnixTimeSeconds()}&until={new DateTimeOffset(d0.AddDays(1)).ToUnixTimeSeconds()}");
                        diasV.Add(d0.ToString("yyyy-MM-dd"));
                    }
                    var resp = await Lote(cam, tok); int ok = 0;
                    for (int i = 0; i < resp.Count && i < diasV.Count; i++)
                    {
                        var v = Num(resp[i]?["data"]?[0]?["total_value"]?["value"]); if (v == null) continue;
                        ok++;
                        if (!porDia.TryGetValue(diasV[i], out var dm)) porDia[diasV[i]] = dm = new DiaMeta { Dia = diasV[i] };
                        dm.Views = v;
                    }
                    if (ok == 0) Registro.Info("Instagram: a Meta não devolveu as visualizações por dia");
                    else d.Metricas.Add("ig:views_dia");
                }
                catch (ErroUsuario e) { Registro.Info("Instagram views por dia: " + e.Message); }
                d.Dias = porDia.Values.ToList();
            }
            catch (ErroUsuario e) { d.Avisos.Add("Dia a dia do Instagram indisponível: " + e.Message); }

            // quem marcou a conta em fotos
            try
            {
                andamento?.Invoke("Instagram: marcações…");
                var t = await Todas(ig + "/tags?fields=id,caption,timestamp,permalink,username,like_count,comments_count&limit=50", tok, 100);
                d.Marcacoes = t.Select(x => new MarcacaoMeta { Id = (string)x["id"], Quem = "@" + (string)x["username"], Texto = Resumo((string)x["caption"]), Data = Hora((string)x["timestamp"]),
                    Link = (string)x["permalink"] ?? "", Curtidas = Num(x["like_count"]), Comentarios = Num(x["comments_count"]) }).ToList();
            }
            catch (ErroMeta e) when (e.Codigo is 10 or 200) { Registro.Info("Instagram /tags sem permissão (precisa de instagram_manage_comments)"); }
            catch (ErroUsuario e) { d.Avisos.Add("Marcações indisponíveis: " + e.Message); }

            andamento?.Invoke("Instagram: público e horários…");
            d.Publico = await PublicoInstagram(ig, tok);
            try { await ColetarStories(andamento); } catch (ErroUsuario e) { d.Avisos.Add("Stories: " + e.Message); }

            Dados.SalvarMeta(d);
            Registro.Info($"coleta do Instagram: {d.Posts.Count} publicações, {d.Dias.Count} dias, métricas: {string.Join(" ", d.Metricas)}");
            return d;
        }

        // ------------------------------------------------------------------ Instagram: público e Stories
        // online_followers: a Meta entrega 24 "horas" contadas a partir das 07:00 UTC (meia-noite no horário do Pacífico, verão).
        // Hora h da Meta = h + 7 em UTC = h + 4 em Brasília (UTC−3). Se a Meta mudar isso, o gráfico só desloca de horário.
        const int DeslocBrasilia = 4;

        static async Task<PublicoInfo> PublicoInstagram(string ig, string tok)
        {
            var p = new PublicoInfo { Atualizado = DateTime.Now };
            async Task<List<Fatia>> Quebra(string b)
            {
                var j = await Get(ig + "/insights?metric=follower_demographics&period=lifetime&metric_type=total_value&breakdown=" + b, tok);
                var res = j["data"]?[0]?["total_value"]?["breakdowns"]?[0]?["results"]?.AsArray() ?? new JsonArray();
                return res.Select(r => new Fatia { Nome = (string)r["dimension_values"]?[0] ?? "", Valor = Num(r["value"]) ?? 0 }).OrderByDescending(f => f.Valor).ToList();
            }
            try
            {
                p.Idade = (await Quebra("age")).OrderBy(f => f.Nome).ToList();
                p.Genero = (await Quebra("gender")).Select(f => new Fatia { Nome = f.Nome == "F" ? "Mulheres" : f.Nome == "M" ? "Homens" : "Não informado", Valor = f.Valor }).ToList();
                p.Cidades = (await Quebra("city")).Take(12).ToList();
            }
            catch (ErroUsuario e) { p.Aviso = "Idade, gênero e cidade: " + e.Message; }
            try
            {
                var j = await Get(ig + "/insights?metric=online_followers&period=lifetime&since=" + DateTimeOffset.Now.AddDays(-29).ToUnixTimeSeconds() + "&until=" + DateTimeOffset.Now.ToUnixTimeSeconds(), tok);
                var soma = new double[24]; int dias = 0;
                foreach (var v in j["data"]?[0]?["values"]?.AsArray() ?? new JsonArray())
                {
                    if (v?["value"] is not JsonObject o || o.Count == 0) continue;
                    dias++;
                    foreach (var kv in o) if (int.TryParse(kv.Key, out var h) && h is >= 0 and < 24) soma[(h + DeslocBrasilia) % 24] += Num(kv.Value) ?? 0;
                }
                if (dias > 0) p.OnlinePorHora = soma.Select(x => Math.Round(x / dias)).ToArray();
            }
            catch (ErroUsuario e) { p.Aviso += (p.Aviso == "" ? "" : " · ") + "Horários online: " + e.Message; }
            return p;
        }

        public static async Task<int> ColetarStories(Action<string> andamento = null)
        {
            var tok = G("pagina_token"); var ig = G("ig_id");
            if (tok == "" || ig == "") return 0;
            andamento?.Invoke("Instagram: Stories das últimas 24 h…");
            var lista = await Todas(ig + "/stories?fields=id,media_type,timestamp,permalink,thumbnail_url,media_url&limit=100", tok, 100);
            if (lista.Count == 0) return 0;
            var stories = lista.Select(x => new StoryMeta { Id = (string)x["id"], Publicado = Hora((string)x["timestamp"]), Lido = DateTime.Now,
                Tipo = (string)x["media_type"] == "VIDEO" ? "video" : "foto", Link = (string)x["permalink"] ?? "",
                Miniatura = (string)x["thumbnail_url"] ?? (string)x["media_url"] ?? "" }).ToList();
            // (0.1.3) um Story que acabou de sair ainda não tem números: sonda nos outros até algum responder
            var aceitas = new List<string>();
            foreach (var s0 in stories.OrderBy(s => s.Publicado))
            {
                aceitas = await Sondar(s0.Id, new[] { "reach", "views", "replies", "shares", "total_interactions", "follows", "profile_visits" }, tok);
                if (aceitas.Count > 0) break;
            }
            var resp = aceitas.Count > 0 ? await Lote(stories.Select(s => s.Id + "/insights?metric=" + string.Join(",", aceitas)).ToList(), tok) : new List<JsonNode>();
            var nav = await Lote(stories.Select(s => s.Id + "/insights?metric=navigation&breakdown=story_navigation_action_type&metric_type=total_value").ToList(), tok);
            for (int i = 0; i < stories.Count; i++)
            {
                var s = stories[i];
                if (i < resp.Count)
                {
                    var v = Valores(resp[i]);
                    s.Alcance = Num(v.GetValueOrDefault("reach")); s.Views = Num(v.GetValueOrDefault("views")); s.Respostas = Num(v.GetValueOrDefault("replies"));
                    s.Compart = Num(v.GetValueOrDefault("shares")); s.Interacoes = Num(v.GetValueOrDefault("total_interactions"));
                    s.Seguiram = Num(v.GetValueOrDefault("follows")); s.VisitasPerfil = Num(v.GetValueOrDefault("profile_visits"));
                }
                foreach (var r in nav.ElementAtOrDefault(i)?["data"]?[0]?["total_value"]?["breakdowns"]?[0]?["results"]?.AsArray() ?? new JsonArray())
                {
                    var n = Num(r["value"]);
                    switch ((string)r["dimension_values"]?[0])
                    {
                        case "TAP_FORWARD": s.Avancos = n; break;
                        case "TAP_BACK": s.Voltas = n; break;
                        case "TAP_EXIT": s.Saidas = n; break;
                        case "SWIPE_FORWARD": s.Pulos = n; break;
                    }
                }
            }
            Dados.JuntarStories(stories);
            Registro.Info($"Stories do Instagram: {stories.Count} lidos (métricas: {string.Join(" ", aceitas)})");
            return stories.Count;
        }
    }

    // janelinha de login do Facebook (WebView2 dentro do programa): devolve o endereço de retorno com o acesso
    static class JanelaLogin
    {
        public static Task<string> Abrir(Form dono, CoreWebView2Environment ambiente, string url, string retorno)
        {
            var tcs = new TaskCompletionSource<string>();
            var f = new Form { Text = (url.Contains("tiktok.com") ? "Entrar no TikTok" : "Entrar no Facebook") + " — Clara Mídias", StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(620, 760), MinimizeBox = false, ShowInTaskbar = false, Icon = dono.Icon };
            var wv = new WebView2 { Dock = DockStyle.Fill };
            f.Controls.Add(wv);
            void Ver(string u)
            {
                if (u != null && u.StartsWith(retorno, StringComparison.OrdinalIgnoreCase) && tcs.TrySetResult(u)) f.BeginInvoke(new Action(f.Close));
            }
            f.Load += async (s, e) =>
            {
                try
                {
                    await wv.EnsureCoreWebView2Async(ambiente);
                    wv.CoreWebView2.NavigationStarting += (s2, e2) => { if (e2.Uri.StartsWith(retorno, StringComparison.OrdinalIgnoreCase)) { e2.Cancel = true; Ver(e2.Uri); } };
                    wv.CoreWebView2.SourceChanged += (s2, e2) => Ver(wv.Source?.ToString());
                    wv.CoreWebView2.NewWindowRequested += (s2, e2) => { e2.Handled = true; wv.CoreWebView2.Navigate(e2.Uri); };
                    wv.CoreWebView2.Navigate(url);
                }
                catch (Exception ex) { Registro.Erro("janela de login", ex); tcs.TrySetException(new ErroUsuario("não deu para abrir a janela de login: " + ex.Message)); f.Close(); }
            };
            f.FormClosed += (s, e) => { tcs.TrySetResult(null); wv.Dispose(); };
            f.Show(dono);
            return tcs.Task;
        }
    }
}
