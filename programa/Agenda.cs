// Eventos da agenda da paróquia, lidos da nuvem da Secretaria MiguelAngelus (Google Drive, pasta "MiguelAngelus/eventos").
// - Só leitura. Usa o acesso ao Drive que a Secretaria (ou o MiguelAngelus) já tem neste computador: o google.dat dela,
//   cifrado para o mesmo usuário do Windows. O escopo é drive.file, então só se enxerga a pasta que esses programas criaram.
// - Do evento guardamos só título, datas e local; marcações, intenções e pessoas nunca são lidas (ficam em outras pastas).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace ClaraMidias
{
    sealed class EventoParoquia
    {
        public string Id { get; set; } = "";
        public string Titulo { get; set; } = "";
        public string Data { get; set; } = "";       // aaaa-mm-dd
        public string DataFim { get; set; } = "";
        public string Hora { get; set; } = "";
        public bool Diario { get; set; }
    }

    sealed class AgendaParoquia
    {
        public DateTime Lida { get; set; }
        public string Fonte { get; set; } = "";      // "Secretaria" ou "MiguelAngelus"
        public List<EventoParoquia> Eventos { get; set; } = new List<EventoParoquia>();
    }

    static class Agenda
    {
        const string Api = "https://www.googleapis.com/drive/v3/";
        static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        static readonly JsonSerializerOptions js = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        static string Arquivo => Path.Combine(Program.PastaDados, "agenda.json");

        public static AgendaParoquia Atual { get; private set; }

        public static void Carregar()
        {
            try { if (File.Exists(Arquivo)) Atual = JsonSerializer.Deserialize<AgendaParoquia>(File.ReadAllText(Arquivo), js); }
            catch (Exception e) { Registro.Erro("ler agenda.json", e); }
        }

        // de onde vem o acesso: primeiro a Secretaria, depois o MiguelAngelus
        static (string fonte, string cliente, string segredo, string refresh)? Credencial()
        {
            // (1.1.0) só a conta principal (a da paróquia) usa a nuvem da paróquia; as outras contas não leem nem gravam nada lá
            if (!Program.ContaPrincipal) return null;
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            foreach (var (pasta, nome) in new[] { ("SecretariaMiguelAngelus", "Secretaria"), ("MiguelAngelus", "MiguelAngelus") })
            {
                var arq = Path.Combine(local, pasta, "google.dat");
                if (!File.Exists(arq)) continue;
                try
                {
                    var txt = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(arq), null, DataProtectionScope.CurrentUser));
                    var d = JsonSerializer.Deserialize<Dictionary<string, string>>(txt);
                    if (d != null && d.TryGetValue("refresh", out var r) && !string.IsNullOrEmpty(r) && d.TryGetValue("cliente", out var c) && !string.IsNullOrEmpty(c))
                        return (nome, c, d.GetValueOrDefault("segredo") ?? "", r);
                }
                catch (Exception e) { Registro.Info($"google.dat da {nome} não pôde ser lido: {e.Message}"); }
            }
            // (1.0.0) a do próprio Clara Mídias (computadores da Pascom sem a Secretaria nem o MiguelAngelus)
            var meu = NuvemPropria.Credencial();
            if (meu != null) return ("Clara Mídias", meu.Value.cliente, meu.Value.segredo, meu.Value.refresh);
            return null;
        }

        public static string FonteDisponivel => Credencial()?.fonte;

        static async Task<JsonNode> Get(string url, string tok)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tok);
            var r = await http.SendAsync(req);
            var txt = await r.Content.ReadAsStringAsync();
            if (!r.IsSuccessStatusCode) throw new ErroUsuario($"Google Drive ({(int)r.StatusCode}): " + (txt.Length > 200 ? txt[..200] : txt));
            return JsonNode.Parse(txt);
        }
        static string Q(string s) => Uri.EscapeDataString(s);

        public static async Task<AgendaParoquia> Ler(Action<string> andamento = null)
        {
            var cr = Credencial() ?? throw new ErroUsuario("a Secretaria (ou o MiguelAngelus) deste computador não está conectada ao Google Drive");
            andamento?.Invoke("lendo a agenda da Secretaria…");
            var tr = await http.PostAsync("https://oauth2.googleapis.com/token", new FormUrlEncodedContent(new Dictionary<string, string>
            { ["client_id"] = cr.cliente, ["client_secret"] = cr.segredo, ["refresh_token"] = cr.refresh, ["grant_type"] = "refresh_token" }));
            var tt = await tr.Content.ReadAsStringAsync();
            if (!tr.IsSuccessStatusCode)
                throw new ErroUsuario(tt.Contains("invalid_grant") ? $"o acesso da {cr.fonte} ao Google Drive expirou: conecte de novo na {cr.fonte} (Ajustes → Sincronização)" : "Google: " + tt);
            var tok = (string)JsonNode.Parse(tt)["access_token"];

            async Task<string> Pasta(string nome, string pai)
            {
                var d = await Get(Api + "files?fields=files(id)&q=" + Q($"name='{nome}' and mimeType='application/vnd.google-apps.folder' and trashed=false and '{pai}' in parents"), tok);
                var l = d["files"]?.AsArray();
                return l != null && l.Count > 0 ? (string)l[0]["id"] : null;
            }
            var raiz = await Pasta("MiguelAngelus", "root") ?? throw new ErroUsuario("não achei a pasta \"MiguelAngelus\" no Google Drive da Secretaria");
            var pev = await Pasta("eventos", raiz);
            var ag = new AgendaParoquia { Lida = DateTime.Now, Fonte = cr.fonte };
            if (pev != null)
            {
                var ids = new List<string>(); string pagina = null;
                do
                {
                    var d = await Get(Api + "files?pageSize=1000&fields=nextPageToken,files(id,name)&q=" + Q($"'{pev}' in parents and trashed=false") + (pagina != null ? "&pageToken=" + pagina : ""), tok);
                    foreach (var f in d["files"]?.AsArray() ?? new JsonArray()) if (((string)f["name"] ?? "").EndsWith(".json")) ids.Add((string)f["id"]);
                    pagina = (string)d["nextPageToken"];
                } while (pagina != null);

                var trava = new System.Threading.SemaphoreSlim(6);
                var lidos = await Task.WhenAll(ids.Select(async id =>
                {
                    await trava.WaitAsync();
                    try { return await Get(Api + "files/" + id + "?alt=media", tok); }
                    catch (Exception e) { Registro.Info("evento não lido: " + e.Message); return null; }
                    finally { trava.Release(); }
                }));
                foreach (var o in lidos.Where(x => x != null))
                {
                    var it = o["item"] ?? o["valor"]?["item"] ?? o;
                    var ev = new EventoParoquia
                    {
                        Id = (string)o["id"] ?? (string)it["id"] ?? "",
                        Titulo = ((string)it["titulo"] ?? "").Trim(),
                        Data = (string)it["data"] ?? "", DataFim = (string)it["dataFim"] ?? "", Hora = (string)it["hora"] ?? "",
                        Diario = it["diario"]?.GetValueKind() == JsonValueKind.True,
                    };
                    if (ev.Titulo != "" && ev.Data.Length == 10) ag.Eventos.Add(ev);
                }
            }
            ag.Eventos = ag.Eventos.OrderBy(e => e.Data).ToList();
            Atual = ag;
            File.WriteAllText(Arquivo, JsonSerializer.Serialize(ag, js));
            Registro.Info($"agenda da {cr.fonte}: {ag.Eventos.Count} eventos");
            return ag;
        }

        public static void Apagar() { Atual = null; try { File.Delete(Arquivo); } catch { } }

        // (0.1.10) grava um arquivo nosso numa subpasta de "MiguelAngelus" na nuvem (cria a subpasta e o arquivo na
        // primeira vez; depois só troca o conteúdo). Usado pelos textos prontos das 📺 Lives, que o Cast lê.
        public static Task GravarNaNuvem(string sub, string nome, string texto) =>
            GravarNaNuvem(sub, nome, Encoding.UTF8.GetBytes(texto), "application/json");

        // (1.0.0) token do Drive com a credencial deste computador (Secretaria, MiguelAngelus ou a do próprio Clara Mídias)
        public static async Task<string> TokenDrive()
        {
            var cr = Credencial() ?? throw new ErroUsuario("este computador ainda não está ligado à nuvem da paróquia (conta Google da paróquia)");
            var tr = await http.PostAsync("https://oauth2.googleapis.com/token", new FormUrlEncodedContent(new Dictionary<string, string>
            { ["client_id"] = cr.cliente, ["client_secret"] = cr.segredo, ["refresh_token"] = cr.refresh, ["grant_type"] = "refresh_token" }));
            var tt = await tr.Content.ReadAsStringAsync();
            if (!tr.IsSuccessStatusCode) throw new ErroUsuario(tt.Contains("invalid_grant") ? $"o acesso da {cr.fonte} ao Google Drive expirou: conecte de novo" : "Google: o acesso da " + cr.fonte + " ao Drive não foi renovado");
            return (string)JsonNode.Parse(tt)["access_token"];
        }
        internal static async Task<JsonNode> PedirDrive(string tok, HttpMethod m, string url, HttpContent c = null)
        {
            using var req = new HttpRequestMessage(m, url) { Content = c };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tok);
            var r = await http.SendAsync(req); var t = await r.Content.ReadAsStringAsync();
            // (30/12/2026) API desligada no projeto do Google Cloud: diz o que fazer, com o número do projeto
            if ((int)r.StatusCode == 403 && (t.Contains("SERVICE_DISABLED") || t.Contains("accessNotConfigured") || t.Contains("has not been used")))
            {
                var proj = System.Text.RegularExpressions.Regex.Match(t, @"project (\d+)").Groups[1].Value;
                throw new ErroUsuario("a Google Drive API não está ativada no projeto do Google Cloud" + (proj != "" ? " " + proj : "") + ": no console do Google Cloud, APIs e serviços › Biblioteca › Google Drive API › Ativar; espere 2 minutos e tente de novo");
            }
            if (!r.IsSuccessStatusCode) throw new ErroUsuario($"Google Drive ({(int)r.StatusCode}): " + (t.Length > 200 ? t[..200] : t));
            return JsonNode.Parse(t);
        }
        internal static async Task<JsonNode> AcharDrive(string tok, string q, string campos = "id")
        {
            var d = await PedirDrive(tok, HttpMethod.Get, Api + "files?fields=files(" + campos + ")&q=" + Q(q));
            var l = d["files"]?.AsArray(); return l != null && l.Count > 0 ? l[0] : null;
        }
        const string TipoPasta = "application/vnd.google-apps.folder";

        public static async Task GravarNaNuvem(string sub, string nome, byte[] conteudo, string mime)
        {
            var tok = await TokenDrive();
            var raiz = (string)(await AcharDrive(tok, $"name='MiguelAngelus' and mimeType='{TipoPasta}' and trashed=false and 'root' in parents"))?["id"]
                ?? throw new ErroUsuario("não achei a pasta \"MiguelAngelus\" no Google Drive");
            var pasta = (string)(await AcharDrive(tok, $"name='{sub}' and mimeType='{TipoPasta}' and trashed=false and '{raiz}' in parents"))?["id"];
            if (pasta == null)
                pasta = (string)(await PedirDrive(tok, HttpMethod.Post, Api + "files?fields=id", new StringContent(
                    JsonSerializer.Serialize(new { name = sub, mimeType = TipoPasta, parents = new[] { raiz } }), Encoding.UTF8, "application/json")))["id"];
            var id = (string)(await AcharDrive(tok, $"name='{nome}' and trashed=false and '{pasta}' in parents"))?["id"];
            var corpo = new ByteArrayContent(conteudo); corpo.Headers.ContentType = new MediaTypeHeaderValue(mime);
            if (id != null) { await PedirDrive(tok, HttpMethod.Patch, "https://www.googleapis.com/upload/drive/v3/files/" + id + "?uploadType=media", corpo); return; }
            var multi = new MultipartContent("related")
            {
                new StringContent(JsonSerializer.Serialize(new { name = nome, parents = new[] { pasta }, mimeType = mime }), Encoding.UTF8, "application/json"),
                corpo,
            };
            await PedirDrive(tok, HttpMethod.Post, "https://www.googleapis.com/upload/drive/v3/files?uploadType=multipart&fields=id", multi);
        }

        // (1.0.0) lê um arquivo de "MiguelAngelus/<sub>" da nuvem; null = não existe. Se a data de modificação for igual à
        // "jaTenho", não baixa (devolve conteudo null e a mesma data).
        public static async Task<(byte[] conteudo, string mod)?> LerDaNuvem(string sub, string nome, string jaTenho)
        {
            var tok = await TokenDrive();
            var raiz = (string)(await AcharDrive(tok, $"name='MiguelAngelus' and mimeType='{TipoPasta}' and trashed=false and 'root' in parents"))?["id"];
            if (raiz == null) return null;
            var pasta = (string)(await AcharDrive(tok, $"name='{sub}' and mimeType='{TipoPasta}' and trashed=false and '{raiz}' in parents"))?["id"];
            if (pasta == null) return null;
            var arq = await AcharDrive(tok, $"name='{nome}' and trashed=false and '{pasta}' in parents", "id,modifiedTime");
            if (arq == null) return null;
            var mod = (string)arq["modifiedTime"] ?? "";
            if (mod != "" && mod == jaTenho) return (null, mod);
            using var req = new HttpRequestMessage(HttpMethod.Get, Api + "files/" + (string)arq["id"] + "?alt=media");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tok);
            using var r = await http.SendAsync(req);
            if (!r.IsSuccessStatusCode) throw new ErroUsuario($"Google Drive ({(int)r.StatusCode}) ao baixar {nome}");
            return (await r.Content.ReadAsByteArrayAsync(), mod);
        }
        // ================================================================ (0.1.10) roteiros do MiguelAngelus → 📺 Lives
        // Da pasta "MiguelAngelus/roteiros" da nuvem, só os roteiros de hoje em diante, e deles só o que vai na descrição
        // de uma live: nome, data, hora, capela, nome litúrgico e as REFERÊNCIAS das leituras (nunca os textos, cantos ou
        // nomes de pessoas). Guardados em roteiros-lives.json; da nuvem só baixa o que mudou (pela data de modificação).
        public sealed class LeituraRef { public string Nome { get; set; } = ""; public string Ref { get; set; } = ""; }
        public sealed class RoteiroLive
        {
            public string Id { get; set; } = "";
            public string Nome { get; set; } = "";
            public string Data { get; set; } = "";
            public string Hora { get; set; } = "";
            public string Local { get; set; } = "";
            public string Liturgia { get; set; } = "";
            public string Cor { get; set; } = "";
            public List<LeituraRef> Leituras { get; set; } = new List<LeituraRef>();
            public string Mod { get; set; } = "";        // modifiedTime do arquivo na nuvem
        }
        public sealed class RoteirosLives
        {
            public DateTime Lida { get; set; }
            public string Paroquia { get; set; } = "";
            public List<RoteiroLive> Lista { get; set; } = new List<RoteiroLive>();
        }
        static string ArquivoRot => Path.Combine(Program.PastaDados, "roteiros-lives.json");
        public static RoteirosLives Roteiros { get; private set; }
        public static void CarregarRoteiros()
        {
            try { if (File.Exists(ArquivoRot)) Roteiros = JsonSerializer.Deserialize<RoteirosLives>(File.ReadAllText(ArquivoRot), js); }
            catch (Exception e) { Registro.Erro("ler roteiros-lives.json", e); }
        }

        static readonly System.Text.RegularExpressions.Regex reLeitura = new System.Text.RegularExpressions.Regex(
            @"^\s*(?:\d+\.\s*)?(Primeira Leitura|1ª Leitura|Segunda Leitura|2ª Leitura|Salmo(?: Responsorial)?|Evangelho)\b[^(]*\(([^)]{2,60})\)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        static string NomeLeitura(string n)
        {
            var s = n.ToLowerInvariant();
            return s.StartsWith("primeira") || s.StartsWith("1ª") ? "1ª Leitura" : s.StartsWith("segunda") || s.StartsWith("2ª") ? "2ª Leitura"
                : s.StartsWith("salmo") ? "Salmo" : "Evangelho";
        }
        static string RefSalmo(string r) { r = (r ?? "").Trim(); return r == "" ? "" : System.Text.RegularExpressions.Regex.IsMatch(r, @"^\d") ? "Sl " + r : r; }

        public static async Task<RoteirosLives> LerRoteiros()
        {
            var cr = Credencial() ?? throw new ErroUsuario("a Secretaria (ou o MiguelAngelus) deste computador não está conectada ao Google Drive");
            var tr = await http.PostAsync("https://oauth2.googleapis.com/token", new FormUrlEncodedContent(new Dictionary<string, string>
            { ["client_id"] = cr.cliente, ["client_secret"] = cr.segredo, ["refresh_token"] = cr.refresh, ["grant_type"] = "refresh_token" }));
            var tt = await tr.Content.ReadAsStringAsync();
            if (!tr.IsSuccessStatusCode)
                throw new ErroUsuario(tt.Contains("invalid_grant") ? $"o acesso da {cr.fonte} ao Google Drive expirou: conecte de novo na {cr.fonte} (Ajustes → Sincronização)" : "Google: " + tt);
            var tok = (string)JsonNode.Parse(tt)["access_token"];
            async Task<string> Pasta(string nome, string pai)
            {
                var d = await Get(Api + "files?fields=files(id)&q=" + Q($"name='{nome}' and mimeType='application/vnd.google-apps.folder' and trashed=false and '{pai}' in parents"), tok);
                var l = d["files"]?.AsArray();
                return l != null && l.Count > 0 ? (string)l[0]["id"] : null;
            }
            var raiz = await Pasta("MiguelAngelus", "root") ?? throw new ErroUsuario("não achei a pasta \"MiguelAngelus\" no Google Drive");
            var prot = await Pasta("roteiros", raiz) ?? throw new ErroUsuario($"a {cr.fonte} deste computador não enxerga os roteiros do MiguelAngelus na nuvem");

            // nome da paróquia e das capelas (config/agenda.json do MiguelAngelus)
            var locais = new Dictionary<string, string>(); string paroquia = Roteiros?.Paroquia ?? "";
            try
            {
                var pcfg = await Pasta("config", raiz);
                if (pcfg != null)
                {
                    var d = await Get(Api + "files?fields=files(id)&q=" + Q($"name='agenda.json' and '{pcfg}' in parents and trashed=false"), tok);
                    var l = d["files"]?.AsArray();
                    if (l != null && l.Count > 0)
                    {
                        var o = await Get(Api + "files/" + (string)l[0]["id"] + "?alt=media", tok);
                        var a = o["valor"] ?? o["item"] ?? o;
                        a = a["dados"] ?? a;
                        foreach (var x in a["locais"]?.AsArray() ?? new JsonArray())
                            if ((string)x?["id"] is string id) locais[id] = ((string)x["nome"] ?? "").Trim();
                        var pn = ((string)a["paroquia"]?["nome"] ?? "").Trim(); if (pn != "") paroquia = pn;
                    }
                }
            }
            catch (Exception e) { Registro.Info("agenda do MiguelAngelus (capelas) não lida: " + e.Message); }

            var antes = (Roteiros?.Lista ?? new List<RoteiroLive>()).ToDictionary(r => r.Id);
            var hoje = DateTime.Today.ToString("yyyy-MM-dd");
            // roteiros futuros são montados ou mexidos nas últimas semanas: não precisa olhar os antigos
            var desde = DateTime.UtcNow.AddDays(-60).ToString("yyyy-MM-ddTHH:mm:ss");
            var arquivos = new List<(string id, string mod)>(); string pagina = null;
            do
            {
                var d = await Get(Api + "files?pageSize=1000&fields=nextPageToken,files(id,name,modifiedTime)&q=" + Q($"'{prot}' in parents and trashed=false and modifiedTime > '{desde}'") + (pagina != null ? "&pageToken=" + pagina : ""), tok);
                foreach (var f in d["files"]?.AsArray() ?? new JsonArray()) if (((string)f["name"] ?? "").EndsWith(".json")) arquivos.Add(((string)f["id"], (string)f["modifiedTime"] ?? ""));
                pagina = (string)d["nextPageToken"];
            } while (pagina != null);

            var trava = new System.Threading.SemaphoreSlim(6);
            var lidos = await Task.WhenAll(arquivos.Select(async a =>
            {
                if (antes.TryGetValue(a.id, out var velho) && velho.Mod == a.mod) return velho;   // não mudou
                await trava.WaitAsync();
                try
                {
                    var o = await Get(Api + "files/" + a.id + "?alt=media", tok);
                    var r = o["item"] ?? o["valor"]?["item"] ?? o;
                    var rl = new RoteiroLive
                    {
                        Id = a.id, Mod = a.mod, Nome = ((string)r["nome"] ?? "").Trim(), Data = (string)r["data"] ?? "", Hora = (string)r["hora"] ?? "",
                        Local = locais.TryGetValue((string)r["localId"] ?? "", out var ln) ? ln : "",
                        Liturgia = ((string)r["tituloLiturgico"] ?? "").Trim(), Cor = (string)r["cor"] ?? "",
                    };
                    foreach (var it in r["itens"]?.AsArray() ?? new JsonArray())
                    {
                        if (it == null) continue;
                        string tipo = (string)it["tipo"] ?? "", tit = (string)it["titulo"] ?? "", rf = ((string)it["ref"] ?? "").Trim();
                        LeituraRef lr = null;
                        if (tipo == "salmo" && rf != "") lr = new LeituraRef { Nome = "Salmo", Ref = RefSalmo(rf) };
                        else if (tipo == "leitura" && rf != "") lr = new LeituraRef { Nome = it["evangelho"]?.GetValueKind() == JsonValueKind.True ? "Evangelho" : NomeLeitura(tit), Ref = rf };
                        else { var m = reLeitura.Match(tit); if (m.Success) lr = new LeituraRef { Nome = NomeLeitura(m.Groups[1].Value), Ref = m.Groups[2].Value.Trim() }; }
                        if (lr != null && !rl.Leituras.Any(x => x.Nome == lr.Nome)) rl.Leituras.Add(lr);
                    }
                    return rl;
                }
                catch (Exception e) { Registro.Info("roteiro não lido: " + e.Message); return antes.TryGetValue(a.id, out var v) ? v : null; }
                finally { trava.Release(); }
            }));
            // guarda todos os lidos (também os que já passaram: assim não são baixados de novo); a tela mostra de hoje em diante
            var res = new RoteirosLives { Lida = DateTime.Now, Paroquia = paroquia };
            res.Lista = lidos.Where(x => x != null && x.Data.Length == 10).OrderBy(x => x.Data).ThenBy(x => x.Hora).ToList();
            Roteiros = res;
            File.WriteAllText(ArquivoRot, JsonSerializer.Serialize(res, js));
            Registro.Info($"roteiros do MiguelAngelus para as lives: {res.Lista.Count(x => string.CompareOrdinal(x.Data, hoje) >= 0)} de hoje em diante ({arquivos.Count} mexidos em 60 dias)");
            return res;
        }
    }
}
