// (23/12/2026) 🧸 Área Infantil do site: os vídeos 2-D/3-D dos personagens que o Clara Studio manda com "Publicar no site"
// (pasta "MiguelAngelus/Studio/Infantil" da nuvem: <id>.mp4 + <id>.json com título, descrição e estado).
// Só o Master: a cada 5 minutos procura pedidos novos, baixa o vídeo e põe na 📤 fila de publicação SÓ para o YouTube,
// público e marcado como "feito para crianças" (o YouTube desliga comentários e anúncios personalizados). Quando sai,
// marca o pedido como publicado, manda o .mp4 da nuvem para a lixeira do Drive e grava a lista pública
// "MiguelAngelus/Midias/infantil.json" (id do YouTube, título, descrição curta, data), que o Clara Press lê.
// Teste: MIDIAS_INFANTIL_TESTE = uma pasta local no lugar de Studio/Infantil (junto com MIDIAS_PUBLICAR_SIMULAR=1).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ClaraMidias
{
    static class Infantil
    {
        sealed class Publicado { public string Id { get; set; } = ""; public string Titulo { get; set; } = ""; public string Descricao { get; set; } = ""; public string Data { get; set; } = ""; public string Pedido { get; set; } = ""; }
        static readonly JsonSerializerOptions js = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
        static string Teste => Environment.GetEnvironmentVariable("MIDIAS_INFANTIL_TESTE");
        static bool SemNuvem => Program.Demo || Environment.GetEnvironmentVariable("MIDIAS_SEM_NUVEM") == "1";
        static string PastaVideos => Path.Combine(Program.PastaDados, "infantil");
        static string ArqPublicados => Path.Combine(Program.PastaDados, "infantil-publicados.json");
        static string ArqPublico => Path.Combine(Program.PastaDados, "infantil.json");   // a cópia local do que vai para a nuvem
        static readonly Regex IdOk = new Regex(@"^[A-Za-z0-9_-]{4,80}$");
        static bool rodando;
        public static string UltimoErro { get; private set; } = "";
        public static DateTime? Lida { get; private set; }

        static List<Publicado> LerPublicados()
        {
            try { return File.Exists(ArqPublicados) ? JsonSerializer.Deserialize<List<Publicado>>(File.ReadAllText(ArqPublicados), js) ?? new() : new(); } catch { return new(); }
        }

        // ---------------------------------------------------------------- a pasta Studio/Infantil (nuvem ou teste)
        sealed class Pasta
        {
            public Func<Task<List<(string nome, string id)>>> Listar;
            public Func<string, Task<byte[]>> Ler;            // id do arquivo → conteúdo
            public Func<string, string, Task> BaixarPara;     // id do arquivo, caminho local
            public Func<string, byte[], Task> Trocar;         // id do arquivo, novo conteúdo
            public Func<string, Task> Lixeira;                // id do arquivo
        }
        static async Task<Pasta> Abrir()
        {
            if (Teste != null)
            {
                if (!Directory.Exists(Teste)) return null;
                return new Pasta
                {
                    Listar = () => Task.FromResult(Directory.GetFiles(Teste).Select(f => (Path.GetFileName(f), f)).ToList()),
                    Ler = id => Task.FromResult(File.ReadAllBytes(id)),
                    BaixarPara = (id, dest) => { File.Copy(id, dest, true); return Task.CompletedTask; },
                    Trocar = (id, b) => { File.WriteAllBytes(id, b); return Task.CompletedTask; },
                    Lixeira = id => { File.Delete(id); return Task.CompletedTask; },
                };
            }
            var tok = await Agenda.TokenDrive();
            const string TipoPasta = "application/vnd.google-apps.folder";
            async Task<string> Achar(string nome, string pai) => (string)(await Agenda.AcharDrive(tok, $"name='{nome}' and mimeType='{TipoPasta}' and trashed=false and '{pai}' in parents"))?["id"];
            var raiz = await Achar("MiguelAngelus", "root"); if (raiz == null) return null;
            var studio = await Achar("Studio", raiz); if (studio == null) return null;
            var pasta = await Achar("Infantil", studio); if (pasta == null) return null;
            const string Api = "https://www.googleapis.com/drive/v3/";
            return new Pasta
            {
                Listar = async () =>
                {
                    var d = await Agenda.PedirDrive(tok, HttpMethod.Get, Api + "files?pageSize=1000&fields=files(id,name)&q=" + Uri.EscapeDataString($"'{pasta}' in parents and trashed=false"));
                    return (d["files"]?.AsArray() ?? new JsonArray()).Select(f => ((string)f["name"] ?? "", (string)f["id"] ?? "")).ToList();
                },
                Ler = async id =>
                {
                    using var req = new HttpRequestMessage(HttpMethod.Get, Api + "files/" + id + "?alt=media"); req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tok);
                    using var r = await baixa.SendAsync(req); if (!r.IsSuccessStatusCode) throw new ErroUsuario($"Google Drive ({(int)r.StatusCode}) ao ler um pedido do Studio");
                    return await r.Content.ReadAsByteArrayAsync();
                },
                BaixarPara = async (id, dest) =>
                {
                    using var req = new HttpRequestMessage(HttpMethod.Get, Api + "files/" + id + "?alt=media"); req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tok);
                    using var r = await baixa.SendAsync(req, HttpCompletionOption.ResponseHeadersRead); if (!r.IsSuccessStatusCode) throw new ErroUsuario($"Google Drive ({(int)r.StatusCode}) ao baixar o vídeo do Studio");
                    var tmp = dest + ".parcial";
                    using (var fs = File.Create(tmp)) await r.Content.CopyToAsync(fs);
                    File.Move(tmp, dest, true);
                },
                Trocar = async (id, b) => { var c = new ByteArrayContent(b); c.Headers.ContentType = new MediaTypeHeaderValue("application/json"); await Agenda.PedirDrive(tok, HttpMethod.Patch, "https://www.googleapis.com/upload/drive/v3/files/" + id + "?uploadType=media", c); },
                Lixeira = async id => await Agenda.PedirDrive(tok, HttpMethod.Patch, Api + "files/" + id, new StringContent("{\"trashed\":true}", Encoding.UTF8, "application/json")),
            };
        }
        static readonly HttpClient baixa = new HttpClient { Timeout = TimeSpan.FromHours(2) };

        static byte[] ComEstado(JsonNode o, string estado, Action<JsonObject> mais = null)
        {
            var j = o.AsObject(); j["estado"] = estado; j["visto"] = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"); mais?.Invoke(j);
            return Encoding.UTF8.GetBytes(j.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }

        // ---------------------------------------------------------------- a cada 5 minutos (Master)
        public static async Task Varrer()
        {
            if (Modo.Cliente || rodando) return;
            if (SemNuvem && Teste == null) return;
            if (!YouTube.Conectado && !Publicador.Simular) return;
            rodando = true;
            try
            {
                var p = await Abrir();
                Lida = DateTime.Now; UltimoErro = "";
                if (p == null) return;
                var arqs = await p.Listar();
                var fila = Publicador.Lista();
                var publicados = LerPublicados(); var mudouLista = false;
                foreach (var (nome, fid) in arqs.Where(a => a.nome.EndsWith(".json")))
                {
                    var pid = Path.GetFileNameWithoutExtension(nome);
                    if (!IdOk.IsMatch(pid)) continue;
                    JsonNode o; try { o = JsonNode.Parse(await p.Ler(fid)); } catch { continue; }
                    var estado = (string)o?["estado"] ?? "";
                    var naFila = fila.FirstOrDefault(x => x.Infantil == pid);
                    if (estado == "pedido" && naFila == null)
                    {
                        var video = arqs.FirstOrDefault(a => a.nome == pid + ".mp4");
                        if (video.id == null) continue;   // o vídeo ainda está subindo
                        Directory.CreateDirectory(PastaVideos);
                        var local = Path.Combine(PastaVideos, pid + ".mp4");
                        await p.BaixarPara(video.id, local);
                        var titulo = ((string)o["titulo"] ?? "").Trim(); if (titulo == "") titulo = "Vídeo dos personagens";
                        var desc = ((string)o["descricao"] ?? "").Trim();
                        Publicador.Adicionar(new Publicacao
                        {
                            Corte = local, Nome = "🧸 " + titulo, Titulo = titulo, Quando = DateTime.Now, ParaCriancas = true, Infantil = pid,
                            DescYt = (desc != "" ? desc + "\n\n" : "") + "Vídeo dos personagens da Pascom, para as crianças.",
                        }, new[] { "youtube" });
                        await p.Trocar(fid, ComEstado(o, "na fila"));
                        Registro.Info("infantil: pedido do Studio na fila do YouTube: " + titulo);
                        continue;
                    }
                    if (naFila == null || !naFila.Redes.TryGetValue("youtube", out var r)) continue;
                    if (r.Estado == "publicado" && estado != "publicado" && !string.IsNullOrEmpty(r.Id))
                    {
                        await p.Trocar(fid, ComEstado(o, "publicado", j => { j["youtube"] = r.Id; j["link"] = "https://www.youtube.com/watch?v=" + r.Id; j["erro"] = null; }));
                        var video = arqs.FirstOrDefault(a => a.nome == pid + ".mp4");
                        if (video.id != null) try { await p.Lixeira(video.id); } catch (Exception e) { Registro.Info("infantil: o vídeo não foi para a lixeira do Drive: " + e.Message); }
                        try { File.Delete(naFila.Corte); } catch { }
                        if (!publicados.Any(x => x.Id == r.Id))
                        {
                            var d = ((string)o["descricao"] ?? "").Trim();
                            publicados.Add(new Publicado { Id = r.Id, Pedido = pid, Titulo = naFila.Titulo ?? "", Descricao = d.Length > 300 ? d[..300] : d, Data = DateTime.Now.ToString("yyyy-MM-ddTHH:mm") });
                            mudouLista = true;
                        }
                        Registro.Info("infantil: publicado no YouTube (feito para crianças): " + naFila.Titulo);
                    }
                    else if (r.Estado == "erro" && estado != "erro")
                        await p.Trocar(fid, ComEstado(o, "erro", j => j["erro"] = r.Erro ?? "erro"));
                    else if (r.Estado == "cancelado" && estado != "cancelado")
                        await p.Trocar(fid, ComEstado(o, "cancelado"));
                }
                if (mudouLista || !File.Exists(ArqPublico))
                {
                    File.WriteAllText(ArqPublicados, JsonSerializer.Serialize(publicados, js));
                    var lista = publicados.OrderByDescending(x => x.Data).Take(60).Select(x => new { id = x.Id, titulo = x.Titulo, descricao = x.Descricao, data = x.Data });
                    var json = JsonSerializer.Serialize(new { gerado = DateTime.Now, lista });
                    File.WriteAllText(ArqPublico, json);
                    if (!SemNuvem) await Agenda.GravarNaNuvem("Midias", "infantil.json", json);
                }
            }
            catch (Exception e) { UltimoErro = e.Message; Registro.Info("infantil: " + e.Message); }
            finally { rodando = false; }
        }
    }
}
