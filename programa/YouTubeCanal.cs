// (1.1.0) 🛠 Manutenção do canal do YouTube: sobre o canal (descrição, palavras-chave, país, idioma, trailer),
// playlists (criar, editar, apagar, tirar/pôr vídeos), seções da página do canal e edição de vídeos (um a um ou em lote).
// Regra do YouTube: videos.update / channels.update / playlists.update APAGAM o que não for mandado na parte (snippet,
// status, brandingSettings). Por isso sempre relemos o objeto atual, mexemos só no que mudou e mandamos tudo de volta.
// Cota (por dia, 10.000): ler = 1 por página de 50; editar vídeo/playlist/canal = 50; criar playlist/seção = 50.
// Na cópia de teste (MIDIAS_PUBLICAR_SIMULAR=1) nada é gravado no YouTube: só o registro diz o que seria feito.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace ClaraMidias
{
    static partial class YouTube
    {
        public sealed class CanalInfo
        {
            public string Id { get; set; } = ""; public string Titulo { get; set; } = ""; public string Endereco { get; set; } = "";
            public string Descricao { get; set; } = ""; public string PalavrasChave { get; set; } = ""; public string Pais { get; set; } = "";
            public string Idioma { get; set; } = ""; public string Trailer { get; set; } = ""; public string Foto { get; set; } = "";
            public long Inscritos { get; set; } public long Videos { get; set; } public long Views { get; set; }
            public bool TemBanner { get; set; }
        }
        public sealed class VideoCanal
        {
            public string Id { get; set; } = ""; public string Titulo { get; set; } = ""; public string Descricao { get; set; } = "";
            public List<string> Tags { get; set; } = new(); public string Categoria { get; set; } = ""; public string Idioma { get; set; } = "";
            public string Privacidade { get; set; } = ""; public DateTime Publicado { get; set; } public DateTime? Agendado { get; set; }
            public int DuracaoS { get; set; } public long Views { get; set; } public string Miniatura { get; set; } = "";
            public string Tipo { get; set; } = "video"; public bool ParaCriancas { get; set; } public bool TemLegenda { get; set; }
            public List<string> Playlists { get; set; } = new();   // ids das playlists em que está
        }
        public sealed class PlaylistCanal
        {
            public string Id { get; set; } = ""; public string Titulo { get; set; } = ""; public string Descricao { get; set; } = "";
            public string Privacidade { get; set; } = ""; public long Videos { get; set; }
            public List<(string item, string video)> Itens { get; set; } = new();
            public List<object> ItensJs => Itens.Select(x => (object)new { item = x.item, video = x.video }).ToList();
        }
        public sealed class SecaoCanal { public string Id { get; set; } = ""; public string Tipo { get; set; } = ""; public string Titulo { get; set; } = ""; public int Posicao { get; set; } public List<string> Playlists { get; set; } = new(); }

        static string S(JsonNode n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : n?.ToString() ?? "";
        static bool Sim => Publicador.Simular;

        // ---------------------------------------------------------------- ler tudo
        public static async Task<object> LerCanal(Action<string> andamento = null)
        {
            if (Program.Demo) return CanalDemo();
            andamento?.Invoke("Lendo o canal…");
            var ch = (await Chamar(Api + "channels?part=snippet,brandingSettings,statistics,contentDetails,status&mine=true"))?["items"]?[0]
                     ?? throw new ErroUsuario("a conta conectada não tem canal no YouTube");
            var b = ch["brandingSettings"]?["channel"];
            var canal = new CanalInfo
            {
                Id = S(ch["id"]), Titulo = S(ch["snippet"]?["title"]), Endereco = S(ch["snippet"]?["customUrl"]),
                Descricao = S(b?["description"]), PalavrasChave = S(b?["keywords"]), Pais = S(b?["country"]), Idioma = S(b?["defaultLanguage"]),
                Trailer = S(b?["unsubscribedTrailer"]), Foto = S(ch["snippet"]?["thumbnails"]?["default"]?["url"]),
                Inscritos = L(ch["statistics"]?["subscriberCount"]), Videos = L(ch["statistics"]?["videoCount"]), Views = L(ch["statistics"]?["viewCount"]),
                TemBanner = !string.IsNullOrEmpty(S(ch["brandingSettings"]?["image"]?["bannerExternalUrl"])),
            };
            var uploads = S(ch["contentDetails"]?["relatedPlaylists"]?["uploads"]);

            // vídeos (até 1.000): ids pela playlist de envios, detalhes de 50 em 50
            var ids = new List<string>(); string pg = null;
            do
            {
                andamento?.Invoke($"Lendo os vídeos… {ids.Count}");
                var d = await Chamar(Api + $"playlistItems?part=contentDetails&maxResults=50&playlistId={uploads}" + (pg == null ? "" : "&pageToken=" + pg));
                foreach (var it in d?["items"]?.AsArray() ?? new JsonArray()) ids.Add(S(it["contentDetails"]?["videoId"]));
                pg = S(d?["nextPageToken"]); if (pg == "") pg = null;
            } while (pg != null && ids.Count < 1000);
            var tipos = Dados.Yt?.Videos?.ToDictionary(v => v.Id, v => v.Tipo) ?? new Dictionary<string, string>();
            var videos = new List<VideoCanal>();
            foreach (var lote in ids.Chunk(50))
            {
                var d = await Chamar(Api + "videos?part=snippet,status,contentDetails,statistics,fileDetails&id=" + string.Join(",", lote));
                foreach (var v in d?["items"]?.AsArray() ?? new JsonArray())
                {
                    var sn = v["snippet"]; var st = v["status"];
                    var vc = new VideoCanal
                    {
                        Id = S(v["id"]), Titulo = S(sn?["title"]), Descricao = S(sn?["description"]),
                        Tags = (sn?["tags"]?.AsArray() ?? new JsonArray()).Select(S).ToList(), Categoria = S(sn?["categoryId"]),
                        Idioma = S(sn?["defaultLanguage"]), Privacidade = S(st?["privacyStatus"]), Publicado = Hora(S(sn?["publishedAt"])),
                        DuracaoS = Segundos(S(v["contentDetails"]?["duration"])), Views = L(v["statistics"]?["viewCount"]),
                        Miniatura = S(sn?["thumbnails"]?["medium"]?["url"]), ParaCriancas = st?["madeForKids"]?.GetValue<bool>() == true,
                        TemLegenda = S(v["contentDetails"]?["caption"]) == "true",
                    };
                    var pa = S(st?["publishAt"]); if (pa != "") vc.Agendado = Hora(pa);
                    vc.Tipo = tipos.TryGetValue(vc.Id, out var tp) ? tp : S(sn?["liveBroadcastContent"]) != "none" || v["liveStreamingDetails"] != null ? "live" : vc.DuracaoS <= 180 ? "short" : "video";
                    // (1.1.1) vídeo deitado nunca é Short, mesmo curto (o formato vem do arquivo enviado)
                    if (vc.Tipo == "short" && YouTube.FormatoDoArquivo(v) == "deitado") vc.Tipo = "video";
                    videos.Add(vc);
                }
            }
            // playlists e o que tem em cada uma
            var pls = new List<PlaylistCanal>(); pg = null;
            do
            {
                var d = await Chamar(Api + "playlists?part=snippet,status,contentDetails&mine=true&maxResults=50" + (pg == null ? "" : "&pageToken=" + pg));
                foreach (var p in d?["items"]?.AsArray() ?? new JsonArray())
                    pls.Add(new PlaylistCanal { Id = S(p["id"]), Titulo = S(p["snippet"]?["title"]), Descricao = S(p["snippet"]?["description"]), Privacidade = S(p["status"]?["privacyStatus"]), Videos = L(p["contentDetails"]?["itemCount"]) });
                pg = S(d?["nextPageToken"]); if (pg == "") pg = null;
            } while (pg != null && pls.Count < 200);
            var porVideo = videos.ToDictionary(v => v.Id);
            foreach (var p in pls)
            {
                andamento?.Invoke("Lendo as playlists… " + p.Titulo);
                pg = null;
                do
                {
                    var d = await Chamar(Api + $"playlistItems?part=contentDetails&maxResults=50&playlistId={p.Id}" + (pg == null ? "" : "&pageToken=" + pg));
                    foreach (var it in d?["items"]?.AsArray() ?? new JsonArray())
                    {
                        var vid = S(it["contentDetails"]?["videoId"]); p.Itens.Add((S(it["id"]), vid));
                        if (porVideo.TryGetValue(vid, out var vc)) vc.Playlists.Add(p.Id);
                    }
                    pg = S(d?["nextPageToken"]); if (pg == "") pg = null;
                } while (pg != null && p.Itens.Count < 500);
            }
            playlists = pls.Select(p => new Playlist { Id = p.Id, Titulo = p.Titulo, Videos = p.Videos, Privacidade = p.Privacidade }).ToList(); playlistsLidas = DateTime.Now;
            // seções da página do canal
            var secoes = new List<SecaoCanal>();
            try
            {
                var d = await Chamar(Api + "channelSections?part=snippet,contentDetails&mine=true");
                foreach (var s in d?["items"]?.AsArray() ?? new JsonArray())
                    secoes.Add(new SecaoCanal { Id = S(s["id"]), Tipo = S(s["snippet"]?["type"]), Titulo = S(s["snippet"]?["title"]), Posicao = (int)L(s["snippet"]?["position"]),
                        Playlists = (s["contentDetails"]?["playlists"]?.AsArray() ?? new JsonArray()).Select(S).ToList() });
            }
            catch (ErroUsuario e) { Registro.Info("seções do canal: " + e.Message); }
            Registro.Info($"🛠 canal lido: {videos.Count} vídeos, {pls.Count} playlists, {secoes.Count} seções");
            return new { canal, videos = videos.OrderByDescending(v => v.Publicado).ToList(), playlists = pls.Select(p => new { p.Id, p.Titulo, p.Descricao, p.Privacidade, p.Videos, itens = p.ItensJs }).ToList(), secoes = secoes.OrderBy(s => s.Posicao).ToList(), simular = Sim };
        }

        // ---------------------------------------------------------------- sobre o canal
        public static async Task SalvarCanal(string descricao, string palavras, string pais, string idioma, string trailer)
        {
            if (Program.Demo || Sim) { Registro.Info("🛠 (simulado) salvar o \"sobre\" do canal"); return; }
            var ch = (await Chamar(Api + "channels?part=brandingSettings&mine=true"))?["items"]?[0] ?? throw new ErroUsuario("canal não encontrado");
            var bs = ch["brandingSettings"]?.DeepClone()?.AsObject() ?? new JsonObject();
            var c = bs["channel"] as JsonObject ?? new JsonObject(); bs["channel"] = c;
            c["description"] = Limpar(descricao, 1000);
            c["keywords"] = (palavras ?? "").Trim().Length > 500 ? palavras.Trim()[..500] : (palavras ?? "").Trim();
            if (!string.IsNullOrWhiteSpace(pais)) c["country"] = pais.Trim().ToUpperInvariant(); else c.Remove("country");
            if (!string.IsNullOrWhiteSpace(idioma)) c["defaultLanguage"] = idioma.Trim(); else c.Remove("defaultLanguage");
            if (!string.IsNullOrWhiteSpace(trailer)) c["unsubscribedTrailer"] = trailer.Trim(); else c.Remove("unsubscribedTrailer");
            await Mandar(HttpMethod.Put, Api + "channels?part=brandingSettings", new JsonObject { ["id"] = S(ch["id"]), ["brandingSettings"] = bs }, "channels.update");
            Registro.Info("🛠 canal: \"sobre\" atualizado");
        }

        // ---------------------------------------------------------------- vídeos
        // mudança pedida num vídeo (null = não mexe)
        public sealed class MudancaVideo
        {
            public string Titulo, Descricao, Categoria, Idioma, Privacidade;
            public List<string> Tags;                 // troca a lista inteira
            public List<string> TagsPor, TagsTirar;   // lote: acrescenta / tira
            public string TrocarDe, TrocarPor;        // lote: troca um trecho da descrição
            public string Rodape;                     // lote: acrescenta ao fim da descrição (se ainda não tiver)
            public string Playlist;                   // lote: põe na playlist (id ou nome; cria se não existir)
        }

        public static async Task<List<object>> EditarVideos(List<string> ids, MudancaVideo m, Action<string> andamento = null)
        {
            var res = new List<object>(); int feitos = 0;
            foreach (var lote in ids.Distinct().Chunk(50))
            {
                JsonArray itens;
                if (Program.Demo) itens = new JsonArray(lote.Select(id => (JsonNode)new JsonObject { ["id"] = id, ["snippet"] = new JsonObject { ["title"] = "x", ["categoryId"] = "22" }, ["status"] = new JsonObject { ["privacyStatus"] = "public" } }).ToArray());
                else itens = (await Chamar(Api + "videos?part=snippet,status&id=" + string.Join(",", lote)))?["items"]?.AsArray() ?? new JsonArray();
                foreach (var v in itens)
                {
                    var id = S(v["id"]);
                    andamento?.Invoke($"Atualizando os vídeos… {++feitos}/{ids.Count}");
                    try
                    {
                        var sn = v["snippet"]; var st = v["status"];
                        var titulo = S(sn?["title"]); var desc = S(sn?["description"]);
                        var tags = (sn?["tags"]?.AsArray() ?? new JsonArray()).Select(S).ToList();
                        var cat = S(sn?["categoryId"]); var idi = S(sn?["defaultLanguage"]); var priv = S(st?["privacyStatus"]);
                        var (t0, d0, tg0, c0, i0, p0) = (titulo, desc, string.Join("|", tags), cat, idi, priv);
                        if (m.Titulo != null) titulo = Limpar(m.Titulo, 100);
                        if (m.Descricao != null) desc = Limpar(m.Descricao, 4900);
                        if (!string.IsNullOrEmpty(m.TrocarDe)) desc = desc.Replace(m.TrocarDe, m.TrocarPor ?? "");
                        if (!string.IsNullOrWhiteSpace(m.Rodape) && !desc.Contains(m.Rodape.Trim())) desc = Limpar(desc.TrimEnd() + "\n\n" + m.Rodape.Trim(), 4900);
                        if (m.Tags != null) tags = m.Tags.Select(x => x.Trim()).Where(x => x != "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                        if (m.TagsPor != null) foreach (var x in m.TagsPor.Select(x => x.Trim()).Where(x => x != "")) if (!tags.Contains(x, StringComparer.OrdinalIgnoreCase)) tags.Add(x);
                        if (m.TagsTirar != null) tags = tags.Where(x => !m.TagsTirar.Contains(x.Trim(), StringComparer.OrdinalIgnoreCase)).ToList();
                        int tot = 0; tags = tags.TakeWhile(x => (tot += x.Length + 2) <= 480).ToList();
                        if (!string.IsNullOrEmpty(m.Categoria)) cat = m.Categoria;
                        if (m.Idioma != null) idi = m.Idioma;
                        var agendado = S(st?["publishAt"]) != "";
                        if (!string.IsNullOrEmpty(m.Privacidade) && !agendado) priv = m.Privacidade;
                        var mudou = (titulo, desc, string.Join("|", tags), cat, idi, priv) != (t0, d0, tg0, c0, i0, p0);
                        if (mudou)
                        {
                            if (Program.Demo || Sim) Registro.Info($"🛠 (simulado) editar o vídeo {id}");
                            else
                            {
                                var nsn = new JsonObject { ["title"] = titulo, ["description"] = desc, ["tags"] = new JsonArray(tags.Select(x => (JsonNode)x).ToArray()), ["categoryId"] = cat };
                                if (idi != "") nsn["defaultLanguage"] = idi;
                                if (S(sn?["defaultAudioLanguage"]) != "") nsn["defaultAudioLanguage"] = S(sn?["defaultAudioLanguage"]);
                                var nst = new JsonObject { ["privacyStatus"] = priv };
                                foreach (var k in new[] { "embeddable", "license", "publicStatsViewable", "selfDeclaredMadeForKids", "containsSyntheticMedia" })
                                    if (st?[k] != null) nst[k] = st[k].DeepClone();
                                if (agendado && priv == "private") nst["publishAt"] = S(st["publishAt"]);
                                await Mandar(HttpMethod.Put, Api + "videos?part=snippet,status", new JsonObject { ["id"] = id, ["snippet"] = nsn, ["status"] = nst }, "videos.update");
                            }
                        }
                        string pl = null;
                        if (!string.IsNullOrWhiteSpace(m.Playlist))
                        {
                            if (Program.Demo || Sim) pl = m.Playlist;
                            else
                            {
                                var lpl = await Playlists();
                                var alvo = lpl.FirstOrDefault(x => x.Id == m.Playlist) ?? lpl.FirstOrDefault(x => string.Equals(x.Titulo.Trim(), m.Playlist.Trim(), StringComparison.CurrentCultureIgnoreCase));
                                var ja = alvo != null && (await Chamar(Api + $"playlistItems?part=id&maxResults=1&playlistId={alvo.Id}&videoId={id}"))?["items"]?.AsArray().Count > 0;
                                if (!ja) pl = await AdicionarNaPlaylist(id, m.Playlist);
                            }
                        }
                        res.Add(new { id, ok = true, mudou, playlist = pl, aviso = agendado && !string.IsNullOrEmpty(m.Privacidade) ? "agendado: quem pode ver não muda" : null });
                    }
                    catch (ErroCota e) { res.Add(new { id, ok = false, erro = e.Message }); return Fim(res, ids.Count); }
                    catch (ErroUsuario e) { res.Add(new { id, ok = false, erro = e.Message }); }
                }
            }
            return Fim(res, ids.Count);
            static List<object> Fim(List<object> r, int n) { Registro.Info($"🛠 edição de vídeos: {r.Count}/{n} tratados"); return r; }
        }

        // ---------------------------------------------------------------- playlists
        public static async Task<string> CriarPlaylist(string titulo, string descricao, string priv)
        {
            titulo = Limpar(titulo, 150); if (titulo == "") throw new ErroUsuario("escreva o nome da playlist");
            if (Program.Demo || Sim) { Registro.Info("🛠 (simulado) criar a playlist " + titulo); return "PLsimulada" + Guid.NewGuid().ToString("N")[..6]; }
            var r = await Mandar(HttpMethod.Post, Api + "playlists?part=snippet,status", new JsonObject
            {
                ["snippet"] = new JsonObject { ["title"] = titulo, ["description"] = Limpar(descricao, 4900) },
                ["status"] = new JsonObject { ["privacyStatus"] = priv is "unlisted" or "private" ? priv : "public" },
            }, "playlists.insert");
            playlists = null;
            Registro.Info("🛠 playlist nova: " + titulo);
            return S(r?["id"]);
        }
        public static async Task EditarPlaylist(string id, string titulo, string descricao, string priv)
        {
            titulo = Limpar(titulo, 150); if (titulo == "") throw new ErroUsuario("a playlist precisa de nome");
            if (Program.Demo || Sim) { Registro.Info("🛠 (simulado) editar a playlist " + titulo); return; }
            await Mandar(HttpMethod.Put, Api + "playlists?part=snippet,status", new JsonObject
            {
                ["id"] = id,
                ["snippet"] = new JsonObject { ["title"] = titulo, ["description"] = Limpar(descricao, 4900) },
                ["status"] = new JsonObject { ["privacyStatus"] = priv is "unlisted" or "private" ? priv : "public" },
            }, "playlists.update");
            playlists = null;
            Registro.Info("🛠 playlist editada: " + titulo);
        }
        static async Task Apagar(string recurso, string id)
        {
            var req = new HttpRequestMessage(HttpMethod.Delete, Api + recurso + "?id=" + Uri.EscapeDataString(id));
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", await Acesso());
            var r = await http.SendAsync(req);
            if (!r.IsSuccessStatusCode) throw new ErroUsuario(Explicar(await r.Content.ReadAsStringAsync(), (int)r.StatusCode, false, recurso + ".delete"));
        }
        // apaga só a playlist (os vídeos continuam no canal)
        public static async Task ApagarPlaylist(string id)
        {
            if (Program.Demo || Sim) { Registro.Info("🛠 (simulado) apagar a playlist " + id); return; }
            await Apagar("playlists", id); playlists = null; Registro.Info("🛠 playlist apagada: " + id);
        }
        public static async Task TirarDaPlaylist(string itemId)
        {
            if (Program.Demo || Sim) { Registro.Info("🛠 (simulado) tirar da playlist " + itemId); return; }
            await Apagar("playlistItems", itemId); Registro.Info("🛠 vídeo tirado de uma playlist");
        }

        // ---------------------------------------------------------------- seções da página do canal
        public static async Task CriarSecao(string playlistId)
        {
            if (Program.Demo || Sim) { Registro.Info("🛠 (simulado) seção nova com a playlist " + playlistId); return; }
            await Mandar(HttpMethod.Post, Api + "channelSections?part=snippet,contentDetails", new JsonObject
            {
                ["snippet"] = new JsonObject { ["type"] = "singlePlaylist" },
                ["contentDetails"] = new JsonObject { ["playlists"] = new JsonArray(playlistId) },
            }, "channelSections.insert");
            Registro.Info("🛠 seção nova na página do canal");
        }
        public static async Task ApagarSecao(string id)
        {
            if (Program.Demo || Sim) { Registro.Info("🛠 (simulado) tirar a seção " + id); return; }
            await Apagar("channelSections", id); Registro.Info("🛠 seção tirada da página do canal");
        }

        // ---------------------------------------------------------------- demonstração (prints e testes sem canal)
        static object CanalDemo()
        {
            var r = new Random(7);
            var vs = (Dados.Yt?.Videos ?? new List<VideoYt>()).Take(40).Select((v, i) => new VideoCanal
            {
                Id = v.Id, Titulo = v.Titulo, Tipo = v.Tipo, Publicado = v.Publicado, DuracaoS = v.DuracaoS, Views = v.Views, Miniatura = v.Miniatura,
                Privacidade = i == 5 ? "unlisted" : "public", Categoria = i % 4 == 0 ? "22" : "29", Idioma = i % 3 == 0 ? "" : "pt-BR",
                Descricao = i % 5 == 1 ? "" : "Missa da Paróquia São José Operário. Inscreva-se no canal.",
                Tags = i % 6 == 2 ? new List<string>() : new List<string> { "missa", "paróquia", "igreja católica" },
                TemLegenda = i % 2 == 0, Playlists = i % 3 == 0 ? new List<string> { "PLdemo1" } : new List<string>(),
            }).ToList();
            return new
            {
                canal = new CanalInfo { Id = "UCdemo", Titulo = Dados.Yt?.Canal?.Titulo ?? "Canal da paróquia", Endereco = "@paroquia", Descricao = "Canal da paróquia: Missas, homilias e avisos.", PalavrasChave = "missa paróquia \"igreja católica\"", Pais = "BR", Idioma = "pt-BR", Inscritos = 4250, Videos = vs.Count, Views = 812000, TemBanner = true },
                videos = vs,
                playlists = new[] { new { Id = "PLdemo1", Titulo = "Missas", Descricao = "", Privacidade = "public", Videos = (long)vs.Count(v => v.Playlists.Count > 0), itens = new List<object>() },
                                    new { Id = "PLdemo2", Titulo = "Homilias", Descricao = "Cortes das homilias", Privacidade = "public", Videos = 0L, itens = new List<object>() } },
                secoes = new List<SecaoCanal> { new SecaoCanal { Id = "S1", Tipo = "recentUploads", Posicao = 0 }, new SecaoCanal { Id = "S2", Tipo = "singlePlaylist", Posicao = 1, Playlists = new List<string> { "PLdemo1" } } },
                simular = true,
            };
        }
    }
}
