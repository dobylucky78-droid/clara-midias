// Conta do YouTube (só leitura, Fase 1) e a coleta: canal, vídeos, estatísticas e Analytics.
//  - Login: navegador do sistema + retorno em 127.0.0.1 (OAuth para apps de computador, com PKCE), igual aos outros programas.
//  - O ID do cliente vem do JSON do Google Cloud ("App para computador") ou do próprio Cast deste computador
//    (mesmo projeto "MiguelAngelus Cast"; precisa das APIs "YouTube Data API v3" e "YouTube Analytics API" ativadas).
//  - Cliente, segredo e acesso ficam cifrados pelo Windows (DPAPI) em youtube.dat; nunca vão para registro, tela ou backup.
//  - Permissões pedidas: youtube.readonly + yt-analytics.readonly (ler; nada é publicado ou alterado nesta fase).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace ClaraMidias
{
    static partial class YouTube
    {
        // (0.1.4) youtube.force-ssl: o Google só deixa ler os comentários do canal (commentThreads com
        // allThreadsRelatedToChannelId) com esse escopo; é opcional — sem ele o resto funciona e só os comentários avisam.
        const string Escopos = "https://www.googleapis.com/auth/youtube.readonly https://www.googleapis.com/auth/yt-analytics.readonly https://www.googleapis.com/auth/youtube.force-ssl";
        const string Api = "https://www.googleapis.com/youtube/v3/";
        const string ApiAnalytics = "https://youtubeanalytics.googleapis.com/v2/reports";
        static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        static string Arquivo => Path.Combine(Program.PastaDados, "youtube.dat");
        static readonly byte[] Entropia = Encoding.UTF8.GetBytes("ClaraMidias-YouTube");
        static readonly object trava = new object();

        static string cliente, segredo, refresh, acesso; static DateTime expira;
        public static string Conta { get; private set; } = "";   // nome do canal conectado (só para mostrar)
        static bool carregado;

        static void Carregar()
        {
            lock (trava)
            {
                if (carregado) return; carregado = true;
                try
                {
                    if (!File.Exists(Arquivo)) return;
                    var d = JsonSerializer.Deserialize<Dictionary<string, string>>(ProtectedData.Unprotect(File.ReadAllBytes(Arquivo), Entropia, DataProtectionScope.CurrentUser));
                    cliente = d.GetValueOrDefault("cliente", ""); segredo = d.GetValueOrDefault("segredo", ""); refresh = d.GetValueOrDefault("refresh", ""); Conta = d.GetValueOrDefault("conta", "");
                }
                catch (Exception e) { Registro.Info("youtube.dat ilegível (outro computador ou outra conta do Windows?): " + e.Message); }
            }
        }
        static void Guardar()
        {
            lock (trava)
            {
                var b = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string> { ["cliente"] = cliente ?? "", ["segredo"] = segredo ?? "", ["refresh"] = refresh ?? "", ["conta"] = Conta ?? "" });
                File.WriteAllBytes(Arquivo, ProtectedData.Protect(b, Entropia, DataProtectionScope.CurrentUser));
            }
        }

        public static bool TemCliente { get { Carregar(); return !string.IsNullOrEmpty(cliente); } }
        public static (string id, string seg) ClienteAtual { get { Carregar(); return (cliente, segredo); } }   // (1.0.0) para a nuvem própria
        public static bool Conectado { get { Carregar(); return !string.IsNullOrEmpty(refresh); } }
        public static bool Entrando => loginPendente != null;

        // ---------------------------------------------------------------- de onde vem o ID do cliente
        public static void DefinirCliente(string textoJson)
        {
            Carregar();
            JsonNode raiz; try { raiz = JsonNode.Parse(textoJson); } catch { throw new ErroUsuario("este arquivo não é um JSON do Google Cloud"); }
            var inst = raiz?["installed"] ?? raiz?["web"] ?? raiz;
            var id = (string)inst?["client_id"] ?? "";
            if (!id.EndsWith(".apps.googleusercontent.com")) throw new ErroUsuario("este arquivo não é um ID do cliente OAuth do Google (\"App para computador\")");
            Trocar(id, (string)inst?["client_secret"] ?? "");
        }

        // o Cast deste computador já tem o cliente do projeto "MiguelAngelus Cast" (com a API do YouTube): reaproveita só o cliente
        public static string PastaCast => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiguelAngelusCast");
        public static bool CastDisponivel => File.Exists(Path.Combine(PastaCast, "youtube.dat"));
        public static void UsarClienteDoCast()
        {
            Carregar();
            var arq = Path.Combine(PastaCast, "youtube.dat");
            if (!File.Exists(arq)) throw new ErroUsuario("o MiguelAngelus Cast deste computador ainda não foi ligado ao YouTube");
            Dictionary<string, string> d;
            try { d = JsonSerializer.Deserialize<Dictionary<string, string>>(ProtectedData.Unprotect(File.ReadAllBytes(arq), null, DataProtectionScope.CurrentUser)); }
            catch { throw new ErroUsuario("não deu para ler o acesso do Cast (ele foi ligado em outra conta do Windows?) — use o arquivo JSON do Google Cloud"); }
            var id = d.GetValueOrDefault("cliente", "");
            if (!id.EndsWith(".apps.googleusercontent.com")) throw new ErroUsuario("o Cast deste computador ainda não tem o ID do cliente do Google");
            Trocar(id, d.GetValueOrDefault("segredo", ""));
        }
        static void Trocar(string id, string seg)
        {
            if (id != cliente) { refresh = ""; acesso = null; Conta = ""; }
            cliente = id; segredo = seg; Guardar();
        }

        // ---------------------------------------------------------------- login
        static CancellationTokenSource loginPendente;
        static string B64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        public static async Task Conectar()
        {
            Carregar();
            if (string.IsNullOrEmpty(cliente)) throw new ErroUsuario("escolha primeiro de onde vem o ID do cliente do Google (do Cast ou do arquivo JSON)");
            var cancelar = new CancellationTokenSource();
            Interlocked.Exchange(ref loginPendente, cancelar)?.Cancel();   // um clique novo desiste do login que ficou esperando
            var ouvinte = new TcpListener(IPAddress.Loopback, 0); ouvinte.Start();
            try
            {
                var retorno = $"http://127.0.0.1:{((IPEndPoint)ouvinte.LocalEndpoint).Port}/";
                var verificador = B64Url(RandomNumberGenerator.GetBytes(32));
                var desafio = B64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verificador)));
                var estado = Guid.NewGuid().ToString("N");
                var url = "https://accounts.google.com/o/oauth2/v2/auth?response_type=code&access_type=offline&prompt=consent%20select_account" +
                          "&client_id=" + Uri.EscapeDataString(cliente) + "&redirect_uri=" + Uri.EscapeDataString(retorno) +
                          "&scope=" + Uri.EscapeDataString(Escopos) + "&code_challenge=" + desafio + "&code_challenge_method=S256&state=" + estado;
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

                var volta = await RetornoGoogle.Esperar(ouvinte, estado, RetornoGoogle.Pagina("&#10004; Clara M&iacute;dias conectado ao YouTube.", "Pode fechar esta aba e voltar ao programa."), cancelar.Token);
                if (volta == null) throw new ErroUsuario(RetornoGoogle.AvisoTempo);
                if (volta.Codigo == null) throw new ErroUsuario("o Google recusou: " + volta.Erro);
                var tok = await Token(new Dictionary<string, string>
                {
                    ["code"] = volta.Codigo, ["client_id"] = cliente, ["client_secret"] = segredo ?? "",
                    ["redirect_uri"] = retorno, ["grant_type"] = "authorization_code", ["code_verifier"] = verificador,
                });
                var escopos = (string)tok["scope"] ?? "";
                refresh = (string)tok["refresh_token"] ?? "";
                if (refresh == "") throw new ErroUsuario("o Google não devolveu o acesso permanente (tente de novo)");
                if (!escopos.Contains("yt-analytics.readonly") || !escopos.Contains("youtube.readonly") && !escopos.Contains("youtube.force-ssl"))
                { refresh = ""; Guardar(); throw new ErroUsuario("na tela do Google, deixe marcadas as caixas de permissão (pelo menos ver o YouTube e ver os relatórios do YouTube Analytics) e conecte de novo"); }
                Guardar();
                var c = await Chamar(Api + "channels?part=snippet&mine=true");
                Conta = (string)c?["items"]?[0]?["snippet"]?["title"] ?? "";
                if (Conta == "") { Conta = "(conta sem canal)"; Guardar(); throw new ErroUsuario("a conta Google escolhida não tem canal no YouTube — conecte com a conta do canal da paróquia"); }
                Guardar();
                Registro.Info("YouTube conectado: " + Conta + (escopos.Contains("youtube.force-ssl") ? " (com comentários)" : " (sem a permissão dos comentários)"));
            }
            finally { ouvinte.Stop(); Interlocked.CompareExchange(ref loginPendente, null, cancelar); }
        }

        public static async Task Desconectar()
        {
            Carregar();
            var rt = refresh;
            refresh = ""; acesso = null; Conta = ""; Guardar();
            Dados.Apagar();
            if (!string.IsNullOrEmpty(rt))
                try { await http.PostAsync("https://oauth2.googleapis.com/revoke", new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = rt })); } catch { }
            Registro.Info("YouTube desconectado (dados do YouTube apagados)");
        }

        static async Task<JsonNode> Token(Dictionary<string, string> campos)
        {
            var r = await http.PostAsync("https://oauth2.googleapis.com/token", new FormUrlEncodedContent(campos));
            var texto = await r.Content.ReadAsStringAsync();
            if (!r.IsSuccessStatusCode)
            {
                if (texto.Contains("invalid_grant"))
                {
                    // acesso retirado ou vencido: as políticas do YouTube pedem que os dados guardados saiam junto
                    refresh = ""; Guardar(); Dados.Apagar();
                    throw new ErroUsuario("o acesso ao YouTube foi retirado ou venceu — conecte de novo (Conexões › YouTube)");
                }
                string desc = null; try { desc = (string)JsonNode.Parse(texto)?["error_description"]; } catch { }
                throw new ErroUsuario("Google: " + (desc ?? texto));
            }
            var d = JsonNode.Parse(texto);
            acesso = (string)d["access_token"];
            expira = DateTime.UtcNow.AddSeconds(((double?)d["expires_in"] ?? 3600) - 60);
            return d;
        }

        static async Task<string> Acesso()
        {
            Carregar();
            if (string.IsNullOrEmpty(refresh)) throw new ErroUsuario("o YouTube ainda não está conectado (aba Conexões)");
            if (acesso == null || DateTime.UtcNow >= expira)
                await Token(new Dictionary<string, string> { ["client_id"] = cliente, ["client_secret"] = segredo ?? "", ["refresh_token"] = refresh, ["grant_type"] = "refresh_token" });
            return acesso;
        }

        static async Task<JsonNode> Chamar(string url)
        {
            for (int t = 0; ; t++)
            {
                var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await Acesso());
                var r = await http.SendAsync(req);
                var texto = await r.Content.ReadAsStringAsync();
                if (r.IsSuccessStatusCode) return JsonNode.Parse(texto);
                if (((int)r.StatusCode >= 500 || r.StatusCode == HttpStatusCode.Unauthorized || (int)r.StatusCode == 429) && t < 3)
                {
                    if (r.StatusCode == HttpStatusCode.Unauthorized) acesso = null;
                    await Task.Delay(900 * (t + 1)); continue;
                }
                throw new ErroUsuario(Explicar(texto, (int)r.StatusCode, url.StartsWith(ApiAnalytics), url));
            }
        }

        static string Explicar(string texto, int status, bool analytics, string url)
        {
            string motivo = "", msg = "";
            try { var e = JsonNode.Parse(texto)?["error"]; msg = (string)e?["message"] ?? ""; motivo = (string)e?["errors"]?[0]?["reason"] ?? (string)e?["status"] ?? ""; } catch { }
            if (motivo is "accessNotConfigured" or "SERVICE_DISABLED" || msg.Contains("has not been used in project") || msg.Contains("is disabled"))
                return (analytics ? "a \"YouTube Analytics API\"" : "a \"YouTube Data API v3\"") + " não está ativada no projeto do Google Cloud — no console do Google Cloud: APIs e serviços › Biblioteca › ativar; espere 2 minutos e colete de novo";
            if (motivo is "insufficientPermissions" || status == 403 && msg.Contains("scope", StringComparison.OrdinalIgnoreCase))
                return url.Contains("commentThreads")
                    ? "faltou a permissão dos comentários: em Conexões › YouTube clique em \"Conectar de novo\" e, na tela do Google, deixe marcada também a caixa \"Ver, editar e excluir permanentemente seus vídeos, avaliações, comentários e legendas do YouTube\" (o programa lê os comentários; só envia vídeos quando você usa a fila de publicação)"
                    : "faltou permissão: desconecte e conecte de novo, marcando todas as caixas na tela do Google";
            if (motivo is "quotaExceeded") return "a cota diária da API do YouTube acabou; amanhã volta";
            return $"YouTube{(analytics ? " Analytics" : "")} ({status}){(motivo != "" ? " " + motivo : "")}: {(msg != "" ? msg : texto)}";
        }

        // ---------------------------------------------------------------- (0.1.9) publicar (fila de publicação)
        // Envio "retomável" do Google; agendamento pelo próprio YouTube (privado + publishAt). A permissão
        // youtube.force-ssl (a dos comentários) já cobre o envio de vídeos e capas.
        static readonly HttpClient httpEnvio = new HttpClient { Timeout = TimeSpan.FromMinutes(40) };

        static string Limpar(string s, int max) { s = (s ?? "").Replace("<", "").Replace(">", "").Trim(); return s.Length > max ? s[..max] : s; }

        public static Task<(string id, string link)> EnviarShort(Publicacao p, DateTime? agendar) => EnviarVideo(p, agendar);

        // (1.1.0) vídeo longo também: quem pode ver (público, não listado, privado), categoria, idioma e o aviso de conteúdo sintético
        public static async Task<(string id, string link)> EnviarVideo(Publicacao p, DateTime? agendar)
        {
            var tam = new FileInfo(p.Corte).Length;
            var tags = new JsonArray(); int total = 0;
            foreach (var t in (p.Tags ?? "").Split(',').Select(x => x.Trim()).Where(x => x != ""))
            { if (total + t.Length + 2 > 480) break; tags.Add(t); total += t.Length + 2; }
            var priv = p.Privacidade is "unlisted" or "private" ? p.Privacidade : "public";
            var status = new JsonObject { ["privacyStatus"] = agendar != null ? "private" : priv, ["selfDeclaredMadeForKids"] = p.ParaCriancas };
            if (agendar != null) status["publishAt"] = agendar.Value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", ci);
            if (p.Sintetico) status["containsSyntheticMedia"] = true;
            var snip = new JsonObject { ["title"] = Limpar(p.Titulo ?? p.Nome, 100), ["description"] = Limpar(p.DescYt, 4900), ["tags"] = tags, ["categoryId"] = string.IsNullOrEmpty(p.Categoria) ? "22" : p.Categoria };
            if (!string.IsNullOrEmpty(p.Idioma)) { snip["defaultLanguage"] = p.Idioma; snip["defaultAudioLanguage"] = p.Idioma; }
            var corpo = new JsonObject { ["snippet"] = snip, ["status"] = status };
            // 1) abrir a sessão de envio
            var ini = new HttpRequestMessage(HttpMethod.Post, "https://www.googleapis.com/upload/youtube/v3/videos?uploadType=resumable&part=snippet,status")
            { Content = new StringContent(corpo.ToJsonString(), Encoding.UTF8, "application/json") };
            ini.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await Acesso());
            ini.Headers.TryAddWithoutValidation("X-Upload-Content-Length", tam.ToString(ci));
            ini.Headers.TryAddWithoutValidation("X-Upload-Content-Type", "video/mp4");
            var r0 = await http.SendAsync(ini);
            if (!r0.IsSuccessStatusCode) throw ErroDoEnvio(await r0.Content.ReadAsStringAsync(), (int)r0.StatusCode);
            var sessao = r0.Headers.Location ?? throw new ErroUsuario("o YouTube não abriu o envio (tente de novo)");
            // 2) mandar o arquivo
            using var fs = new FileStream(p.Corte, FileMode.Open, FileAccess.Read, FileShare.Read);
            var put = new HttpRequestMessage(HttpMethod.Put, sessao) { Content = new StreamContent(fs) };
            put.Content.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
            put.Content.Headers.ContentLength = tam;
            put.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await Acesso());
            var r1 = await httpEnvio.SendAsync(put);
            var texto = await r1.Content.ReadAsStringAsync();
            if (!r1.IsSuccessStatusCode) throw ErroDoEnvio(texto, (int)r1.StatusCode);
            var id = (string)JsonNode.Parse(texto)?["id"] ?? throw new ErroUsuario("o YouTube não devolveu o vídeo enviado");
            Registro.Info($"YouTube: enviado {id} ({(agendar != null ? "agendado para " + agendar.Value.ToString("dd/MM HH:mm") : priv)})");
            return (id, p.ParaCriancas || p.Tipo == "video" ? "https://www.youtube.com/watch?v=" + id : "https://www.youtube.com/shorts/" + id);
        }

        // (1.1.0) cota do dia (da API) ou limite de envios do canal: não é erro do vídeo — tenta de novo no dia seguinte
        static Exception ErroDoEnvio(string texto, int status)
        {
            string motivo = ""; try { motivo = (string)JsonNode.Parse(texto)?["error"]?["errors"]?[0]?["reason"] ?? ""; } catch { }
            if (motivo == "quotaExceeded") return new ErroCota("a cota diária da API do YouTube acabou — o Clara Mídias tenta de novo amanhã cedo");
            if (motivo == "uploadLimitExceeded") return new ErroCota("o canal chegou ao limite de envios do dia no YouTube — o Clara Mídias tenta de novo amanhã cedo");
            return new ErroUsuario(Explicar(texto, status, false, "upload"));
        }

        static async Task<JsonNode> Mandar(HttpMethod metodo, string url, JsonNode corpo, string onde)
        {
            var req = new HttpRequestMessage(metodo, url) { Content = new StringContent(corpo.ToJsonString(), Encoding.UTF8, "application/json") };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await Acesso());
            var r = await http.SendAsync(req);
            var texto = await r.Content.ReadAsStringAsync();
            if (!r.IsSuccessStatusCode)
            {
                string motivo = ""; try { motivo = (string)JsonNode.Parse(texto)?["error"]?["errors"]?[0]?["reason"] ?? ""; } catch { }
                if (motivo == "quotaExceeded") throw new ErroCota("a cota diária da API do YouTube acabou");
                throw new ErroUsuario(Explicar(texto, (int)r.StatusCode, false, onde));
            }
            return texto.Length > 0 ? JsonNode.Parse(texto) : null;
        }

        // ---------------------------------------------------------------- (1.1.0) playlists
        public sealed class Playlist { public string Id { get; set; } = ""; public string Titulo { get; set; } = ""; public long Videos { get; set; } public string Privacidade { get; set; } = ""; }
        static List<Playlist> playlists; static DateTime playlistsLidas;

        public static async Task<List<Playlist>> Playlists(bool reler = false)
        {
            if (Program.Demo) return new List<Playlist> { new Playlist { Id = "PLdemo1", Titulo = "Primeiros passos", Videos = 10 }, new Playlist { Id = "PLdemo2", Titulo = "Clara Mídias", Videos = 3 } };
            if (!reler && playlists != null && DateTime.Now - playlistsLidas < TimeSpan.FromMinutes(30)) return playlists;
            var l = new List<Playlist>(); string pagina = null;
            do
            {
                var d = await Chamar(Api + "playlists?part=snippet,contentDetails,status&mine=true&maxResults=50" + (pagina == null ? "" : "&pageToken=" + pagina));
                foreach (var it in d?["items"]?.AsArray() ?? new JsonArray())
                    l.Add(new Playlist { Id = (string)it["id"], Titulo = (string)it["snippet"]?["title"] ?? "", Videos = L(it["contentDetails"]?["itemCount"]), Privacidade = (string)it["status"]?["privacyStatus"] ?? "" });
                pagina = (string)d?["nextPageToken"];
            } while (pagina != null && l.Count < 500);
            playlists = l; playlistsLidas = DateTime.Now;
            return l;
        }

        // acha a playlist pelo id ou pelo nome (sem diferença de maiúsculas); se não existir, cria (pública)
        public static async Task<string> AdicionarNaPlaylist(string videoId, string nomeOuId)
        {
            nomeOuId = (nomeOuId ?? "").Trim();
            if (nomeOuId == "") return null;
            var l = await Playlists();
            var pl = l.FirstOrDefault(x => x.Id == nomeOuId) ?? l.FirstOrDefault(x => string.Equals(x.Titulo.Trim(), nomeOuId, StringComparison.CurrentCultureIgnoreCase));
            if (pl == null)
            {
                var nova = await Mandar(HttpMethod.Post, Api + "playlists?part=snippet,status", new JsonObject
                {
                    ["snippet"] = new JsonObject { ["title"] = Limpar(nomeOuId, 150) },
                    ["status"] = new JsonObject { ["privacyStatus"] = "public" },
                }, "playlists.insert");
                pl = new Playlist { Id = (string)nova?["id"] ?? throw new ErroUsuario("o YouTube não criou a playlist"), Titulo = nomeOuId, Privacidade = "public" };
                playlists?.Add(pl);
                Registro.Info("YouTube: playlist nova \"" + nomeOuId + "\"");
            }
            // playlist recém-criada: o YouTube às vezes responde 409 "alreadyExists" no 1º item (29/12/2026,
            // Cast 1 e Studio 1 ficaram fora) — espera e tenta de novo; o item não entra sozinho.
            for (int tentativa = 1; ; tentativa++)
            {
                try
                {
                    await Mandar(HttpMethod.Post, Api + "playlistItems?part=snippet", new JsonObject
                    {
                        ["snippet"] = new JsonObject { ["playlistId"] = pl.Id, ["resourceId"] = new JsonObject { ["kind"] = "youtube#video", ["videoId"] = videoId } },
                    }, "playlistItems.insert");
                    break;
                }
                catch (ErroUsuario e) when (tentativa < 4 && (e.Message.Contains("409") || e.Message.Contains("alreadyExists")))
                {
                    await Task.Delay(TimeSpan.FromSeconds(5 * tentativa));
                }
            }
            pl.Videos++;
            Registro.Info($"YouTube: vídeo {videoId} na playlist \"{pl.Titulo}\"");
            return pl.Titulo;
        }

        // ---------------------------------------------------------------- (1.1.0) legendas (arquivo .srt ou .vtt)
        public static async Task EnviarLegendas(string videoId, string arquivo, string idioma)
        {
            var meta = new JsonObject
            {
                ["snippet"] = new JsonObject { ["videoId"] = videoId, ["language"] = string.IsNullOrEmpty(idioma) ? "pt-BR" : idioma, ["name"] = "Português", ["isDraft"] = false },
            };
            var limite = "clara" + Guid.NewGuid().ToString("N");
            var conteudo = new MultipartContent("related", limite);
            var parte1 = new StringContent(meta.ToJsonString(), Encoding.UTF8, "application/json");
            var parte2 = new ByteArrayContent(await File.ReadAllBytesAsync(arquivo));
            parte2.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            conteudo.Add(parte1); conteudo.Add(parte2);
            var req = new HttpRequestMessage(HttpMethod.Post, "https://www.googleapis.com/upload/youtube/v3/captions?uploadType=multipart&part=snippet") { Content = conteudo };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await Acesso());
            var r = await http.SendAsync(req);
            if (!r.IsSuccessStatusCode)
            {
                var texto = await r.Content.ReadAsStringAsync();
                string motivo = ""; try { motivo = (string)JsonNode.Parse(texto)?["error"]?["errors"]?[0]?["reason"] ?? ""; } catch { }
                if (motivo == "quotaExceeded") throw new ErroCota("a cota diária da API do YouTube acabou");
                throw new ErroUsuario(Explicar(texto, (int)r.StatusCode, false, "captions"));
            }
            Registro.Info("YouTube: legendas em " + videoId);
        }

        // capa: só depois de o YouTube terminar de processar o vídeo. Devolve false se ainda não deu (tentar depois).
        public static async Task<bool> DefinirCapa(string id, string capa)
        {
            var v = await Chamar(Api + "videos?part=processingDetails&id=" + Uri.EscapeDataString(id));
            var st = (string)v?["items"]?[0]?["processingDetails"]?["processingStatus"];
            if (st == "processing" || st == null) return false;
            if (st != "succeeded") throw new ErroUsuario("o YouTube não terminou de processar o vídeo (" + st + ")");
            var req = new HttpRequestMessage(HttpMethod.Post, "https://www.googleapis.com/upload/youtube/v3/thumbnails/set?videoId=" + Uri.EscapeDataString(id))
            { Content = new ByteArrayContent(await File.ReadAllBytesAsync(capa)) };
            req.Content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await Acesso());
            var r = await http.SendAsync(req);
            if (!r.IsSuccessStatusCode)
            {
                var txt = await r.Content.ReadAsStringAsync();
                // (1.1.1) 403 "doesn't have permissions to upload and set custom video thumbnails" = canal sem verificação por telefone
                if ((int)r.StatusCode == 403 && txt.Contains("thumbnails", StringComparison.OrdinalIgnoreCase))
                    throw new ErroUsuario("o canal ainda não está verificado por telefone, e sem isso o YouTube não aceita capa personalizada. Verifique em youtube.com/verify e use \"🖼 Reenviar a capa\" no item da fila");
                throw new ErroUsuario(Explicar(txt, (int)r.StatusCode, false, "thumbnails"));
            }
            Registro.Info("YouTube: capa definida em " + id);
            return true;
        }

        // (1.0.6) muda a hora de um vídeo agendado (privado + publishAt). O "status" vai inteiro de volta, só com a hora
        // nova: o que não for mandado o YouTube volta ao padrão.
        public static async Task MudarHora(string id, DateTime nova)
        {
            var v = await Chamar(Api + "videos?part=status&id=" + Uri.EscapeDataString(id));
            var st = v?["items"]?[0]?["status"]?.AsObject() ?? throw new ErroUsuario("o vídeo não está mais no YouTube");
            if ((string)st["privacyStatus"] != "private" || st["publishAt"] == null) throw new ErroUsuario("o vídeo já saiu no YouTube");
            var novo = new JsonObject
            {
                ["privacyStatus"] = "private",
                ["publishAt"] = nova.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", ci),
            };
            foreach (var k in new[] { "embeddable", "license", "publicStatsViewable", "selfDeclaredMadeForKids", "containsSyntheticMedia" })
                if (st[k] != null) novo[k] = st[k].DeepClone();
            if (novo["selfDeclaredMadeForKids"] == null && st["madeForKids"] != null) novo["selfDeclaredMadeForKids"] = st["madeForKids"].DeepClone();
            var corpo = new JsonObject { ["id"] = id, ["status"] = novo };
            var req = new HttpRequestMessage(HttpMethod.Put, Api + "videos?part=status") { Content = new StringContent(corpo.ToJsonString(), Encoding.UTF8, "application/json") };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await Acesso());
            var r = await http.SendAsync(req);
            if (!r.IsSuccessStatusCode) throw new ErroUsuario(Explicar(await r.Content.ReadAsStringAsync(), (int)r.StatusCode, false, "videos.update"));
            Registro.Info($"YouTube: vídeo {id} reagendado para {nova:dd/MM HH:mm}");
        }

        // tira um vídeo agendado (ainda não publicado) — usado só ao cancelar um agendamento
        public static async Task ApagarVideo(string id)
        {
            var req = new HttpRequestMessage(HttpMethod.Delete, Api + "videos?id=" + Uri.EscapeDataString(id));
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await Acesso());
            var r = await http.SendAsync(req);
            if (!r.IsSuccessStatusCode && r.StatusCode != HttpStatusCode.NotFound)
                throw new ErroUsuario(Explicar(await r.Content.ReadAsStringAsync(), (int)r.StatusCode, false, "delete"));
            Registro.Info("YouTube: agendamento cancelado, vídeo " + id + " apagado");
        }

        // ---------------------------------------------------------------- coleta
        static readonly CultureInfo ci = CultureInfo.InvariantCulture;
        static DateTime Hora(string s) => DateTime.TryParse(s, ci, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t) ? t.ToLocalTime() : DateTime.MinValue;
        // (0.1.5) a Data API manda as estatísticas como texto ("123"), mas os comentários (likeCount, totalReplyCount) como número
        static long L(JsonNode n)
        {
            if (n is JsonValue jv)
            {
                if (jv.TryGetValue<long>(out var x)) return x;
                if (jv.TryGetValue<string>(out var s) && long.TryParse(s, out var v)) return v;
            }
            return 0;
        }
        static int Segundos(string iso) { try { return (int)System.Xml.XmlConvert.ToTimeSpan(iso ?? "PT0S").TotalSeconds; } catch { return 0; } }

        public static async Task<DadosYt> Coletar(Action<string> andamento)
        {
            if (Program.Demo) { await Task.Delay(600); var dd = Demonstracao.Gerar(); dd.Coletado = DateTime.Now; Dados.Salvar(dd); return dd; }
            var d = new DadosYt { Coletado = DateTime.Now };
            andamento?.Invoke("lendo o canal…");
            var ch = (await Chamar(Api + "channels?part=snippet,statistics,contentDetails&mine=true"))?["items"]?[0]
                     ?? throw new ErroUsuario("a conta conectada não tem canal no YouTube");
            d.Canal = new CanalYt
            {
                Id = (string)ch["id"], Titulo = (string)ch["snippet"]?["title"] ?? "", Foto = (string)ch["snippet"]?["thumbnails"]?["default"]?["url"] ?? "",
                Criado = Hora((string)ch["snippet"]?["publishedAt"]),
                Inscritos = L(ch["statistics"]?["subscriberCount"]), Visualizacoes = L(ch["statistics"]?["viewCount"]), Videos = L(ch["statistics"]?["videoCount"]),
                InscritosOcultos = (bool?)ch["statistics"]?["hiddenSubscriberCount"] ?? false,
            };
            if (Conta != d.Canal.Titulo) { Conta = d.Canal.Titulo; Guardar(); }

            // todos os vídeos do canal (a playlist "uploads"), até 2.000
            var uploads = (string)ch["contentDetails"]?["relatedPlaylists"]?["uploads"];
            var ids = new List<string>(); string pagina = null;
            while (uploads != null && ids.Count < 2000)
            {
                andamento?.Invoke($"listando os vídeos… {ids.Count}");
                var p = await Chamar(Api + "playlistItems?part=contentDetails&maxResults=50&playlistId=" + uploads + (pagina == null ? "" : "&pageToken=" + pagina));
                // a playlist de envios às vezes repete um vídeo: entra uma vez só
                foreach (var it in p?["items"]?.AsArray() ?? new JsonArray()) { var v = (string)it["contentDetails"]?["videoId"]; if (v != null && !ids.Contains(v)) ids.Add(v); }
                pagina = (string)p?["nextPageToken"]; if (pagina == null) break;
            }
            foreach (var lote in ids.Chunk(50))
            {
                andamento?.Invoke($"lendo os vídeos… {d.Videos.Count} de {ids.Count}");
                var r = await Chamar(Api + "videos?part=snippet,contentDetails,statistics,status,liveStreamingDetails,fileDetails&id=" + string.Join(",", lote));
                foreach (var it in r?["items"]?.AsArray() ?? new JsonArray())
                {
                    var sn = it["snippet"]; var st = it["statistics"];
                    if ((string)sn?["liveBroadcastContent"] is "upcoming" or "live") continue;   // lives agendadas ou no ar agora ficam para a próxima coleta
                    var dur = Segundos((string)it["contentDetails"]?["duration"]);
                    var live = it["liveStreamingDetails"]?["actualStartTime"] != null;
                    d.Videos.Add(new VideoYt
                    {
                        Id = (string)it["id"], Titulo = (string)sn?["title"] ?? "",
                        Publicado = Hora((string)it["liveStreamingDetails"]?["actualStartTime"] ?? (string)sn?["publishedAt"]),
                        DuracaoS = dur, Tipo = live ? "live" : dur > 0 && dur <= 180 ? "short" : "video", TipoEstimado = !live,
                        Privacidade = (string)it["status"]?["privacyStatus"] ?? "",
                        Tags = sn?["tags"]?.AsArray().Count ?? 0, TamDescricao = ((string)sn?["description"] ?? "").Length,
                        Miniatura = (string)sn?["thumbnails"]?["medium"]?["url"] ?? (string)sn?["thumbnails"]?["default"]?["url"] ?? "",
                        Views = L(st?["viewCount"]), Curtidas = L(st?["likeCount"]), Comentarios = L(st?["commentCount"]),
                    });
                    if (!live && FormatoDoArquivo(it) is string fmt) { d.Videos[^1].Tipo = fmt == "deitado" || dur > 180 ? "video" : "short"; d.Videos[^1].TipoEstimado = false; }
                }
            }

            try { await ColetarAnalytics(d, andamento); }
            catch (ErroUsuario e) { d.AvisoAnalytics = e.Message; Registro.Info("Analytics: " + e.Message); }
            await ConfirmarShorts(d);

            Dados.Salvar(d);
            Registro.Info($"coleta do YouTube: {d.Videos.Count} vídeos, {d.Dias.Count} dias");
            return d;
        }

        // (0.1.3) Acompanhamento de hora em hora: relê só os números dos vídeos das últimas 72 h (poucas unidades da cota)
        // e diz se saiu vídeo novo no canal (aí a tela pede uma coleta completa).
        public static async Task<(int relidos, bool novo)> AtualizarRecentes()
        {
            if (Program.Demo || !Conectado || Dados.Yt == null) return (0, false);
            var conhecidos = Dados.Yt.Videos.Select(v => v.Id).ToHashSet();
            var novo = false;
            var ch = (await Chamar(Api + "channels?part=contentDetails&mine=true"))?["items"]?[0];
            var uploads = (string)ch?["contentDetails"]?["relatedPlaylists"]?["uploads"];
            if (uploads != null)
            {
                var p = await Chamar(Api + "playlistItems?part=contentDetails&maxResults=5&playlistId=" + uploads);
                var ids = (p?["items"]?.AsArray() ?? new JsonArray()).Select(it => (string)it["contentDetails"]?["videoId"]).Where(v => v != null && !conhecidos.Contains(v)).Distinct().ToList();
                if (ids.Count > 0)
                {
                    // lives agendadas ou no ar ainda não contam como "vídeo novo"
                    var r = await Chamar(Api + "videos?part=snippet&id=" + string.Join(",", ids));
                    novo = (r?["items"]?.AsArray() ?? new JsonArray()).Any(it => (string)it["snippet"]?["liveBroadcastContent"] is not ("upcoming" or "live"));
                }
            }
            var recentes = Dados.Yt.Videos.Where(v => DateTime.Now - v.Publicado < TimeSpan.FromHours(72)).ToList();
            if (recentes.Count > 0)
            {
                foreach (var lote in recentes.Chunk(50))
                {
                    var r = await Chamar(Api + "videos?part=statistics&id=" + string.Join(",", lote.Select(v => v.Id)));
                    foreach (var it in r?["items"]?.AsArray() ?? new JsonArray())
                    {
                        var v = lote.FirstOrDefault(x => x.Id == (string)it["id"]); var st = it["statistics"]; if (v == null || st == null) continue;
                        v.Views = L(st["viewCount"]); v.Curtidas = L(st["likeCount"]); v.Comentarios = L(st["commentCount"]);
                    }
                }
                Dados.AtualizarYt(recentes);
            }
            return (recentes.Count, novo);
        }

        // (0.1.3) Comentários dos últimos 60 dias em todos os vídeos do canal (até 300; 1 unidade da cota por página de 100).
        // "Respondido" = alguma resposta foi escrita pelo próprio canal.
        public static async Task<List<Comentario>> LerComentarios()
        {
            var r = new List<Comentario>();
            if (Program.Demo || !Conectado || Dados.Yt == null) return r;
            var canal = Dados.Yt.Canal.Id;
            var titulos = Dados.Yt.Videos.GroupBy(v => v.Id).ToDictionary(g => g.Key, g => g.First().Titulo);
            var limite = DateTime.Now.AddDays(-60); string pagina = null;
            for (int i = 0; i < 3; i++)
            {
                var j = await Chamar(Api + "commentThreads?part=snippet,replies&allThreadsRelatedToChannelId=" + canal + "&maxResults=100&order=time&textFormat=plainText" + (pagina != null ? "&pageToken=" + pagina : ""));
                var antigo = false;
                foreach (var it in j?["items"]?.AsArray() ?? new JsonArray())
                {
                    var top = it["snippet"]?["topLevelComment"]?["snippet"]; if (top == null) continue;
                    var data = Hora((string)top["publishedAt"]); if (data < limite) { antigo = true; break; }
                    if ((string)top["authorChannelId"]?["value"] == canal) continue;   // comentário do próprio canal
                    var vid = (string)it["snippet"]?["videoId"] ?? "";
                    var respondido = (it["replies"]?["comments"]?.AsArray() ?? new JsonArray()).Any(x => (string)x["snippet"]?["authorChannelId"]?["value"] == canal);
                    r.Add(new Comentario
                    {
                        Rede = "youtube", Id = (string)it["id"] ?? "", PostId = vid, PostTitulo = titulos.GetValueOrDefault(vid, ""),
                        Quem = (string)top["authorDisplayName"] ?? "", Texto = (string)top["textDisplay"] ?? "", Data = data,
                        Link = "https://www.youtube.com/watch?v=" + vid + "&lc=" + (string)it["id"], Curtidas = L(top["likeCount"]),
                        Respostas = L(it["snippet"]?["totalReplyCount"]), Respondido = respondido,
                    });
                }
                pagina = (string)j?["nextPageToken"];
                if (antigo || pagina == null) break;
            }
            return r;
        }

        static async Task<(List<string> cols, JsonArray rows)> Relatorio(string consulta)
        {
            var r = await Chamar(ApiAnalytics + "?ids=channel%3D%3DMINE&" + consulta);
            var cols = (r?["columnHeaders"]?.AsArray() ?? new JsonArray()).Select(c => (string)c["name"]).ToList();
            return (cols, r?["rows"]?.AsArray() ?? new JsonArray());
        }
        static double N(JsonNode n) { try { return n == null ? 0 : n.GetValue<double>(); } catch { return double.TryParse(n?.ToString(), NumberStyles.Any, ci, out var v) ? v : 0; } }

        // (0.1.10) "Short?": o Analytics leva 1–2 dias para dizer o tipo. Enquanto isso, o endereço youtube.com/shorts/<id>
        // responde: abre (200) se é Short; redireciona para /watch se é vídeo comum. Só os curtos ainda sem confirmação.
        static readonly HttpClient httpShorts = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(10) };
        // (1.1.1) vídeo privado ou agendado: /shorts/<id> responde 200 seja qual for o formato (29/12/2026: 3 vídeos deitados,
        // 1280×720, viraram "Short" na tela). Só vale para os públicos; os outros ficam com o formato do arquivo.
        static async Task ConfirmarShorts(DadosYt d)
        {
            int n = 0;
            foreach (var v in d.Videos.Where(x => x.TipoEstimado && x.DuracaoS > 0 && x.DuracaoS <= 180 && x.Privacidade == "public").OrderByDescending(x => x.Publicado).Take(30))
            {
                try
                {
                    using var req = new HttpRequestMessage(HttpMethod.Head, "https://www.youtube.com/shorts/" + v.Id);
                    using var r = await httpShorts.SendAsync(req);
                    int c = (int)r.StatusCode;
                    if (c == 200) { v.Tipo = "short"; v.TipoEstimado = false; n++; }
                    else if (c is >= 300 and < 400 && (r.Headers.Location?.ToString() ?? "").Contains("watch")) { v.Tipo = "video"; v.TipoEstimado = false; n++; }
                }
                catch (Exception e) { Registro.Info("conferir Short " + v.Id + ": " + e.Message); break; }
            }
            if (n > 0) Registro.Info($"tipo confirmado pelo endereço /shorts: {n} vídeo(s)");
        }

        // (1.1.1) formato pelo arquivo enviado (fileDetails, só o dono do canal vê; vídeos antigos às vezes vêm sem):
        // "deitado" (mais largo que alto) nunca é Short; "em pé" (ou quadrado) até 3 min é. null = não se sabe.
        internal static string FormatoDoArquivo(JsonNode video)
        {
            var vs = video?["fileDetails"]?["videoStreams"]?[0];
            if (vs == null) return null;
            double w = N(vs["widthPixels"]), h = N(vs["heightPixels"]);
            var rot = (string)vs["rotation"] ?? "";
            if (rot is "clockwise" or "counterClockwise") (w, h) = (h, w);
            if (w <= 0 || h <= 0) return null;
            return w > h ? "deitado" : "em pé";
        }

        // o Analytics escreve "shorts", "liveStream", "videoOnDemand", "story" (às vezes em maiúsculas com _): normaliza
        static string TipoDoAnalytics(string s)
        {
            var t = (s ?? "").Replace("_", "").ToLowerInvariant();
            return t == "shorts" ? "short" : t == "livestream" ? "live" : t == "videoondemand" ? "video" : null;
        }

        static async Task ColetarAnalytics(DadosYt d, Action<string> andamento)
        {
            var hoje = DateTime.Today.ToString("yyyy-MM-dd");
            var inicio = (d.Canal.Criado == DateTime.MinValue ? new DateTime(2006, 1, 1) : d.Canal.Criado).ToString("yyyy-MM-dd");
            var porId = d.Videos.GroupBy(v => v.Id).ToDictionary(g => g.Key, g => g.First());

            // por vídeo, desde a publicação (lotes de 200 ids)
            const string met = "views,estimatedMinutesWatched,averageViewDuration,averageViewPercentage,shares,subscribersGained";
            int feitos = 0;
            foreach (var lote in d.Videos.Select(v => v.Id).Chunk(200))
            {
                andamento?.Invoke($"lendo o YouTube Analytics… {feitos} de {d.Videos.Count}");
                var (cols, rows) = await Relatorio($"startDate={inicio}&endDate={hoje}&metrics={met}&dimensions=video&filters=video%3D%3D{string.Join(",", lote)}&maxResults=200&sort=-views");
                foreach (var row in rows)
                {
                    var a = row.AsArray(); if (!porId.TryGetValue((string)a[cols.IndexOf("video")], out var v)) continue;
                    v.TemAnalytics = true;
                    v.AViews = (long)N(a[cols.IndexOf("views")]); v.AMinutos = N(a[cols.IndexOf("estimatedMinutesWatched")]);
                    v.ADuracaoMedia = N(a[cols.IndexOf("averageViewDuration")]); v.APctMedio = N(a[cols.IndexOf("averageViewPercentage")]);
                    v.ACompartilhamentos = (long)N(a[cols.IndexOf("shares")]); v.AInscritos = (long)N(a[cols.IndexOf("subscribersGained")]);
                }
                feitos += lote.Length;
            }

            // o tipo de cada vídeo pelo próprio YouTube (Short, live, vídeo), quando o Analytics souber dizer
            try
            {
                foreach (var lote in d.Videos.Select(v => v.Id).Chunk(200))
                {
                    var (cols, rows) = await Relatorio($"startDate={inicio}&endDate={hoje}&metrics=views&dimensions=video,creatorContentType&filters=video%3D%3D{string.Join(",", lote)}&maxResults=200&sort=-views");
                    foreach (var row in rows)
                    {
                        var a = row.AsArray(); if (!porId.TryGetValue((string)a[cols.IndexOf("video")], out var v)) continue;
                        var tipo = TipoDoAnalytics((string)a[cols.IndexOf("creatorContentType")]);
                        // live confirmada pela transmissão (Data API) não muda: o Analytics conta a reprise de lives antigas como "vídeo"
                        if (tipo != null && v.TipoEstimado) { v.Tipo = tipo; v.TipoEstimado = false; }
                    }
                }
            }
            catch (ErroUsuario e) { Registro.Info("tipo pelo Analytics indisponível (fica a estimativa pela duração): " + e.Message); }

            // canal, dia a dia (90 dias)
            andamento?.Invoke("lendo os últimos 90 dias…");
            var ini90 = DateTime.Today.AddDays(-90).ToString("yyyy-MM-dd");
            var (c2, r2) = await Relatorio($"startDate={ini90}&endDate={hoje}&metrics=views,estimatedMinutesWatched,subscribersGained,subscribersLost&dimensions=day&sort=day");
            foreach (var row in r2)
            {
                var a = row.AsArray();
                d.Dias.Add(new DiaYt { Dia = (string)a[c2.IndexOf("day")], Views = (long)N(a[c2.IndexOf("views")]), Minutos = N(a[c2.IndexOf("estimatedMinutesWatched")]),
                    Ganhos = (long)N(a[c2.IndexOf("subscribersGained")]), Perdidos = (long)N(a[c2.IndexOf("subscribersLost")]) });
            }

            // últimos 28 dias por tipo de conteúdo
            try
            {
                var ini28 = DateTime.Today.AddDays(-28).ToString("yyyy-MM-dd");
                var (c3, r3) = await Relatorio($"startDate={ini28}&endDate={hoje}&metrics=views,estimatedMinutesWatched&dimensions=creatorContentType");
                foreach (var row in r3)
                {
                    var a = row.AsArray(); var bruto = (string)a[c3.IndexOf("creatorContentType")] ?? "";
                    d.PorTipo28.Add(new TipoYt { Tipo = TipoDoAnalytics(bruto) ?? bruto.ToLowerInvariant(),
                        Views = (long)N(a[c3.IndexOf("views")]), Minutos = N(a[c3.IndexOf("estimatedMinutesWatched")]) });
                }
            }
            catch (ErroUsuario e) { Registro.Info("por tipo (28 dias) indisponível: " + e.Message); }

            andamento?.Invoke("YouTube: público e origem das visualizações…");
            d.Publico = await PublicoYt();
        }

        static readonly Dictionary<string, string> NomesOrigem = new Dictionary<string, string>
        {
            ["YT_SEARCH"] = "Busca do YouTube", ["RELATED_VIDEO"] = "Vídeos sugeridos", ["SUBSCRIBER"] = "Inscritos (feed e sino)", ["BROWSE"] = "Página inicial e feeds",
            ["EXT_URL"] = "Links de fora (WhatsApp, sites…)", ["NO_LINK_OTHER"] = "Direto / sem link", ["NOTIFICATION"] = "Notificações", ["YT_CHANNEL"] = "Página do canal",
            ["PLAYLIST"] = "Playlists", ["YT_PLAYLIST_PAGE"] = "Playlists", ["SHORTS"] = "Feed de Shorts", ["END_SCREEN"] = "Tela final", ["ANNOTATION"] = "Cards e anotações",
            ["HASHTAGS"] = "Hashtags", ["LIVE_REDIRECT"] = "Redirecionamento de live", ["YT_OTHER_PAGE"] = "Outras páginas do YouTube", ["CAMPAIGN_CARD"] = "Cards", ["SOUND_PAGE"] = "Página de som",
            ["VIDEO_REMIXES"] = "Remixes", ["PRODUCT_PAGE"] = "Página de produto", ["IMMERSIVE_LIVE"] = "Live imersiva",
        };
        static readonly Dictionary<string, string> NomesAparelho = new Dictionary<string, string>
        { ["MOBILE"] = "Celular", ["TV"] = "TV", ["DESKTOP"] = "Computador", ["TABLET"] = "Tablet", ["GAME_CONSOLE"] = "Videogame", ["UNKNOWN_PLATFORM"] = "Outros" };

        static async Task<PublicoInfo> PublicoYt()
        {
            var p = new PublicoInfo { Atualizado = DateTime.Now };
            var hoje = DateTime.Today.ToString("yyyy-MM-dd");
            var ini28 = DateTime.Today.AddDays(-28).ToString("yyyy-MM-dd"); var ini90 = DateTime.Today.AddDays(-90).ToString("yyyy-MM-dd");
            try
            {
                var (c, r) = await Relatorio($"startDate={ini90}&endDate={hoje}&metrics=viewerPercentage&dimensions=ageGroup,gender");
                var idade = new Dictionary<string, double>(); var gen = new Dictionary<string, double>();
                foreach (var row in r)
                {
                    var a = row.AsArray(); var v = N(a[c.IndexOf("viewerPercentage")]);
                    var ida = ((string)a[c.IndexOf("ageGroup")] ?? "").Replace("age", "").Replace("-", "–"); if (ida.EndsWith("–")) ida = ida.TrimEnd('–') + "+"; var g = (string)a[c.IndexOf("gender")] ?? "";
                    idade[ida] = idade.GetValueOrDefault(ida) + v;
                    var gn = g == "female" ? "Mulheres" : g == "male" ? "Homens" : "Não informado"; gen[gn] = gen.GetValueOrDefault(gn) + v;
                }
                p.Idade = idade.OrderBy(k => k.Key).Select(k => new Fatia { Nome = k.Key, Valor = Math.Round(k.Value, 1) }).ToList();
                p.Genero = gen.OrderByDescending(k => k.Value).Select(k => new Fatia { Nome = k.Key, Valor = Math.Round(k.Value, 1) }).ToList();
            }
            catch (ErroUsuario e) { p.Aviso = "Idade e gênero: " + e.Message; }
            try
            {
                var (c, r) = await Relatorio($"startDate={ini28}&endDate={hoje}&metrics=views&dimensions=insightTrafficSourceType&sort=-views");
                p.Origem = r.Select(x => x.AsArray()).Select(a => new Fatia { Nome = NomesOrigem.GetValueOrDefault((string)a[0] ?? "", (string)a[0]), Valor = N(a[1]) })
                            .GroupBy(f => f.Nome).Select(g => new Fatia { Nome = g.Key, Valor = g.Sum(x => x.Valor) }).OrderByDescending(f => f.Valor).ToList();
            }
            catch (ErroUsuario e) { p.Aviso += (p.Aviso == "" ? "" : " · ") + "Origem: " + e.Message; }
            try
            {
                var (c, r) = await Relatorio($"startDate={ini28}&endDate={hoje}&metrics=views,estimatedMinutesWatched&dimensions=deviceType&sort=-views");
                p.Aparelhos = r.Select(x => x.AsArray()).Select(a => new Fatia { Nome = NomesAparelho.GetValueOrDefault((string)a[0] ?? "", (string)a[0]), Valor = N(a[2]) / 60 })
                               .OrderByDescending(f => f.Valor).ToList();   // horas assistidas por aparelho
            }
            catch (ErroUsuario e) { p.Aviso += (p.Aviso == "" ? "" : " · ") + "Aparelhos: " + e.Message; }
            try
            {
                var (c, r) = await Relatorio($"startDate={ini90}&endDate={hoje}&metrics=views&dimensions=city&sort=-views&maxResults=12");
                p.Cidades = r.Select(x => x.AsArray()).Select(a => new Fatia { Nome = (string)a[0] ?? "", Valor = N(a[1]) }).ToList();
            }
            catch (ErroUsuario) { }   // cidades nem sempre saem (o YouTube esconde quando o número é pequeno)
            return p;
        }

        // retenção de um vídeo: em cada ponto do vídeo (0–100%), quantos dos espectadores ainda estavam assistindo
        public static async Task<List<double[]>> Retencao(string id)
        {
            var (c, r) = await Relatorio($"startDate=2006-01-01&endDate={DateTime.Today:yyyy-MM-dd}&metrics=audienceWatchRatio,relativeRetentionPerformance&dimensions=elapsedVideoTimeRatio&filters=video%3D%3D{id}");
            return r.Select(x => x.AsArray()).Select(a => new[] { N(a[c.IndexOf("elapsedVideoTimeRatio")]), N(a[c.IndexOf("audienceWatchRatio")]), N(a[c.IndexOf("relativeRetentionPerformance")]) }).ToList();
        }
    }
}
