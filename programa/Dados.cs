// O que o Clara Mídias guarda do YouTube (só do canal da própria paróquia).
//  - youtube.json: o retrato da última coleta (canal, vídeos com estatísticas e Analytics, dias recentes).
//  - historico-youtube.jsonl: uma linha por vídeo a cada coleta (views/curtidas/comentários), para ver a curva de cada post.
// Políticas do YouTube (III.E.4): estatísticas e Analytics do próprio canal podem ficar guardadas enquanto o acesso
// for reconfirmado a cada 30 dias (cada coleta reconfirma); se o acesso for retirado, os dados são apagados (Apagar()).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace ClaraMidias
{
    sealed class CanalYt
    {
        public string Id { get; set; } = "";
        public string Titulo { get; set; } = "";
        public string Foto { get; set; } = "";
        public DateTime Criado { get; set; }
        public long Inscritos { get; set; }
        public long Visualizacoes { get; set; }
        public long Videos { get; set; }
        public bool InscritosOcultos { get; set; }
    }

    sealed class VideoYt
    {
        public string Id { get; set; } = "";
        public string Titulo { get; set; } = "";
        public DateTime Publicado { get; set; }          // hora local
        public int DuracaoS { get; set; }
        public string Tipo { get; set; } = "video";      // video | short | live
        public bool TipoEstimado { get; set; }           // true quando o tipo foi deduzido pela duração (sem confirmação do Analytics)
        public string Privacidade { get; set; } = "";
        public int Tags { get; set; }
        public int TamDescricao { get; set; }
        public string Miniatura { get; set; } = "";
        // estatísticas públicas (Data API)
        public long Views { get; set; }
        public long Curtidas { get; set; }
        public long Comentarios { get; set; }
        // Analytics (desde a publicação; chega com 1–2 dias de atraso)
        public bool TemAnalytics { get; set; }
        public long AViews { get; set; }
        public double AMinutos { get; set; }
        public double ADuracaoMedia { get; set; }      // segundos
        public double APctMedio { get; set; }          // % do vídeo assistido, em média
        public long ACompartilhamentos { get; set; }
        public long AInscritos { get; set; }
        public long? ViewsPico { get; set; }           // lives: pico de espectadores simultâneos (quando houver)
    }

    sealed class DiaYt { public string Dia { get; set; } = ""; public long Views { get; set; } public double Minutos { get; set; } public long Ganhos { get; set; } public long Perdidos { get; set; } }
    sealed class TipoYt { public string Tipo { get; set; } = ""; public long Views { get; set; } public double Minutos { get; set; } }

    // público e origem (fatias com nome e valor: % ou contagem, conforme a métrica)
    sealed class Fatia { public string Nome { get; set; } = ""; public double Valor { get; set; } }
    sealed class PublicoInfo
    {
        public DateTime Atualizado { get; set; }
        public List<Fatia> Idade { get; set; } = new List<Fatia>();
        public List<Fatia> Genero { get; set; } = new List<Fatia>();
        public List<Fatia> Cidades { get; set; } = new List<Fatia>();
        public List<Fatia> Origem { get; set; } = new List<Fatia>();      // YouTube: de onde vieram as visualizações (28 dias)
        public List<Fatia> Aparelhos { get; set; } = new List<Fatia>();   // YouTube: celular, TV, computador… (28 dias)
        public double[] OnlinePorHora { get; set; }                        // Instagram: seguidores online por hora (horário de Brasília), média
        public string Aviso { get; set; } = "";
    }

    sealed class DadosYt
    {
        public DateTime Coletado { get; set; }
        public CanalYt Canal { get; set; } = new CanalYt();
        public List<VideoYt> Videos { get; set; } = new List<VideoYt>();
        public List<DiaYt> Dias { get; set; } = new List<DiaYt>();          // últimos 90 dias
        public List<TipoYt> PorTipo28 { get; set; } = new List<TipoYt>();   // últimos 28 dias, por tipo de conteúdo
        public string AvisoAnalytics { get; set; } = "";                    // quando o Analytics não respondeu
        public PublicoInfo Publico { get; set; }
    }

    static class Dados
    {
        static string Arquivo => Path.Combine(Program.PastaDados, "youtube.json");
        static string Historico => Path.Combine(Program.PastaDados, "historico-youtube.jsonl");
        static readonly JsonSerializerOptions js = new JsonSerializerOptions { WriteIndented = false };
        public static DadosYt Yt { get; private set; }

        public static void Carregar()
        {
            if (Program.Demo) { Yt = Demonstracao.Gerar(); Vitrine.Agendar(); return; }
            CarregarMeta(); CarregarStories(); Vitrine.Agendar(); Agenda.Carregar(); Agenda.CarregarRoteiros(); Comentarios.Carregar();
            try { if (File.Exists(Arquivo)) Yt = JsonSerializer.Deserialize<DadosYt>(File.ReadAllText(Arquivo)); }
            catch (Exception e) { Registro.Erro("ler youtube.json", e); }
        }

        public static void Salvar(DadosYt d)
        {
            Yt = d; Vitrine.Agendar();   // (23/12/2026) lista pública para o site (Clara Press)
            if (Program.Demo) return;
            var tmp = Arquivo + ".novo";
            File.WriteAllText(tmp, JsonSerializer.Serialize(d, js));
            File.Move(tmp, Arquivo, true);
            // uma linha por vídeo: a curva de cada post ao longo do tempo
            var sb = new StringBuilder();
            var t = d.Coletado.ToString("yyyy-MM-ddTHH:mm");
            foreach (var v in d.Videos)
                sb.Append(JsonSerializer.Serialize(new { t, id = v.Id, v = v.Views, c = v.Curtidas, m = v.Comentarios })).Append('\n');
            File.AppendAllText(Historico, sb.ToString(), Encoding.UTF8);
        }

        // curva de um vídeo: (quando, views) de cada coleta
        public static List<(DateTime t, long views)> Curva(string id)
        {
            var r = new List<(DateTime, long)>();
            if (Program.Demo) return Demonstracao.Curva(id);
            try
            {
                if (!File.Exists(Historico)) return r;
                var marca = "\"id\":\"" + id + "\"";
                foreach (var l in File.ReadLines(Historico))
                {
                    if (!l.Contains(marca)) continue;
                    using var j = JsonDocument.Parse(l);
                    if (DateTime.TryParse(j.RootElement.GetProperty("t").GetString(), out var q)) r.Add((q, j.RootElement.GetProperty("v").GetInt64()));
                }
            }
            catch (Exception e) { Registro.Erro("ler histórico", e); }
            return r.OrderBy(x => x.Item1).ToList();
        }

        // acesso retirado: apaga tudo o que veio do YouTube (políticas do YouTube)
        public static void Apagar()
        {
            Yt = null;
            foreach (var a in new[] { Arquivo, Historico }) try { File.Delete(a); } catch { }
            Comentarios.Apagar("youtube");
        }

        // ------------------------------------------------------------------ Facebook e Instagram
        public static DadosMeta Fb { get; private set; }
        public static DadosMeta Ig { get; private set; }
        public static DadosMeta Tt { get; private set; }   // (25/12/2026) TikTok, no mesmo formato
        public static DadosMeta DaRede(string rede) => rede == "facebook" ? Fb : rede == "instagram" ? Ig : rede == "tiktok" ? Tt : null;
        static string ArqMeta(string rede) => Path.Combine(Program.PastaDados, rede + ".json");
        static string HistMeta(string rede) => Path.Combine(Program.PastaDados, "historico-" + rede + ".jsonl");

        public static void CarregarMeta()
        {
            foreach (var rede in new[] { "facebook", "instagram", "tiktok" })
                try { if (File.Exists(ArqMeta(rede))) { var d = JsonSerializer.Deserialize<DadosMeta>(File.ReadAllText(ArqMeta(rede))); if (rede == "facebook") Fb = d; else if (rede == "tiktok") Tt = d; else Ig = d; } }
                catch (Exception e) { Registro.Erro("ler " + rede + ".json", e); }
        }

        public static void SalvarMeta(DadosMeta d)
        {
            if (d.Rede == "facebook") Fb = d; else if (d.Rede == "tiktok") Tt = d; else Ig = d;
            Vitrine.Agendar();
            var arq = ArqMeta(d.Rede);
            File.WriteAllText(arq + ".novo", JsonSerializer.Serialize(d, js));
            File.Move(arq + ".novo", arq, true);
            var sb = new StringBuilder(); var t = d.Coletado.ToString("yyyy-MM-ddTHH:mm");
            foreach (var p in d.Posts)
                sb.Append(JsonSerializer.Serialize(new { t, id = p.Id, v = p.Alcance ?? p.Views ?? 0, c = p.Curtidas, m = p.Comentarios })).Append('\n');
            File.AppendAllText(HistMeta(d.Rede), sb.ToString(), Encoding.UTF8);
        }

        public static List<(DateTime t, long views)> CurvaMeta(string rede, string id)
        {
            var r = new List<(DateTime, long)>();
            try
            {
                var h = HistMeta(rede); if (!File.Exists(h)) return r;
                var marca = "\"id\":\"" + id + "\"";
                foreach (var l in File.ReadLines(h))
                {
                    if (!l.Contains(marca)) continue;
                    using var j = JsonDocument.Parse(l);
                    if (DateTime.TryParse(j.RootElement.GetProperty("t").GetString(), out var q)) r.Add((q, j.RootElement.GetProperty("v").GetInt64()));
                }
            }
            catch (Exception e) { Registro.Erro("ler histórico " + rede, e); }
            return r.OrderBy(x => x.Item1).ToList();
        }

        // Stories do Instagram: a Meta só mostra os números por 24 h, então guardamos tudo o que já foi lido
        public static List<StoryMeta> Stories { get; private set; } = new List<StoryMeta>();
        static string ArqStories => Path.Combine(Program.PastaDados, "stories.json");
        public static void CarregarStories()
        {
            try { if (File.Exists(ArqStories)) Stories = JsonSerializer.Deserialize<List<StoryMeta>>(File.ReadAllText(ArqStories)) ?? new List<StoryMeta>(); }
            catch (Exception e) { Registro.Erro("ler stories.json", e); }
        }
        public static void JuntarStories(IEnumerable<StoryMeta> novos)
        {
            var porId = Stories.ToDictionary(s => s.Id);
            // a leitura mais recente vale (números só crescem nas 24 h), mas um número que não veio agora não apaga o guardado
            foreach (var s in novos)
            {
                if (porId.TryGetValue(s.Id, out var a))
                {
                    s.Alcance ??= a.Alcance; s.Views ??= a.Views; s.Respostas ??= a.Respostas; s.Compart ??= a.Compart; s.Interacoes ??= a.Interacoes;
                    s.Seguiram ??= a.Seguiram; s.VisitasPerfil ??= a.VisitasPerfil; s.Avancos ??= a.Avancos; s.Voltas ??= a.Voltas; s.Saidas ??= a.Saidas; s.Pulos ??= a.Pulos;
                }
                porId[s.Id] = s;
            }
            Stories = porId.Values.OrderByDescending(s => s.Publicado).ToList();
            File.WriteAllText(ArqStories + ".novo", JsonSerializer.Serialize(Stories, js));
            File.Move(ArqStories + ".novo", ArqStories, true);
        }

        // ------------------------------------------------------------------ acompanhamento de hora em hora (0.1.3)
        // Os posts das últimas 72 h são relidos a cada hora com o programa aberto: reescreve o retrato e acrescenta ao
        // histórico só as linhas deles (o histórico é o que dá os "marcos" de 1 h, 6 h, 24 h, 7 e 30 dias).
        public static void AtualizarYt(IEnumerable<VideoYt> relidos)
        {
            if (Yt == null) return;
            Vitrine.Agendar();
            if (Program.Demo) return;
            File.WriteAllText(Arquivo + ".novo", JsonSerializer.Serialize(Yt, js));
            File.Move(Arquivo + ".novo", Arquivo, true);
            var sb = new StringBuilder(); var t = DateTime.Now.ToString("yyyy-MM-ddTHH:mm");
            foreach (var v in relidos) sb.Append(JsonSerializer.Serialize(new { t, id = v.Id, v = v.Views, c = v.Curtidas, m = v.Comentarios })).Append('\n');
            File.AppendAllText(Historico, sb.ToString(), Encoding.UTF8);
        }

        public static void AtualizarMeta(DadosMeta d, IEnumerable<PostMeta> relidos)
        {
            Vitrine.Agendar();
            var arq = ArqMeta(d.Rede);
            File.WriteAllText(arq + ".novo", JsonSerializer.Serialize(d, js));
            File.Move(arq + ".novo", arq, true);
            var sb = new StringBuilder(); var t = DateTime.Now.ToString("yyyy-MM-ddTHH:mm");
            foreach (var p in relidos) sb.Append(JsonSerializer.Serialize(new { t, id = p.Id, v = p.Alcance ?? p.Views ?? 0, c = p.Curtidas, m = p.Comentarios })).Append('\n');
            File.AppendAllText(HistMeta(d.Rede), sb.ToString(), Encoding.UTF8);
        }

        // Marcos de cada post: o número (views no YouTube; alcance, ou visualizações, na Meta) com 1 h, 6 h, 24 h, 7 e 30 dias.
        // Interpola entre duas leituras do histórico (e "zero na hora da publicação"), mas só se elas estiverem perto o
        // bastante do marco — senão o marco fica vazio (melhor sem dado do que um número inventado).
        public static readonly int[] HorasMarcos = { 1, 6, 24, 168, 720 };
        static readonly Dictionary<string, (long tam, DateTime mod, Dictionary<string, List<(DateTime t, long v)>> h)> cacheHist = new();

        static Dictionary<string, List<(DateTime t, long v)>> LerHistorico(string arq)
        {
            var r = new Dictionary<string, List<(DateTime, long)>>();
            if (!File.Exists(arq)) return r;
            var fi = new FileInfo(arq);
            lock (cacheHist)
                if (cacheHist.TryGetValue(arq, out var c) && c.tam == fi.Length && c.mod == fi.LastWriteTimeUtc) return c.h;
            foreach (var l in File.ReadLines(arq))
            {
                try
                {
                    using var j = JsonDocument.Parse(l);
                    var e = j.RootElement;
                    if (!DateTime.TryParse(e.GetProperty("t").GetString(), out var t)) continue;
                    var id = e.GetProperty("id").GetString(); if (id == null) continue;
                    if (!r.TryGetValue(id, out var lista)) r[id] = lista = new List<(DateTime, long)>();
                    lista.Add((t, e.GetProperty("v").GetInt64()));
                }
                catch { }
            }
            lock (cacheHist) cacheHist[arq] = (fi.Length, fi.LastWriteTimeUtc, r);
            return r;
        }

        public static Dictionary<string, long?[]> Marcos(string rede)
        {
            var r = new Dictionary<string, long?[]>();
            try
            {
                IEnumerable<(string id, DateTime pub)> posts = rede == "youtube" ? (Yt?.Videos.Select(v => (v.Id, v.Publicado)) ?? Enumerable.Empty<(string, DateTime)>())
                    : (DaRede(rede)?.Posts.Select(p => (p.Id, p.Publicado)) ?? Enumerable.Empty<(string, DateTime)>());
                var hist = LerHistorico(rede == "youtube" ? Historico : HistMeta(rede));
                foreach (var (id, pub) in posts)
                {
                    if (!hist.TryGetValue(id, out var leituras)) continue;
                    var pts = new List<(DateTime t, long v)> { (pub, 0) };
                    pts.AddRange(leituras.Where(x => x.t > pub).OrderBy(x => x.t));
                    if (pts.Count < 2) continue;
                    var m = new long?[HorasMarcos.Length]; var algum = false;
                    for (int k = 0; k < HorasMarcos.Length; k++)
                    {
                        var h = HorasMarcos[k]; var alvo = pub.AddHours(h);
                        var tol = TimeSpan.FromHours(Math.Max(2.5, h * 0.5));
                        for (int i = 1; i < pts.Count; i++)
                        {
                            if (pts[i].t < alvo) continue;
                            var a = pts[i - 1]; var b = pts[i];
                            if (b.t - a.t <= tol)
                            {
                                var f = (b.t - a.t).TotalSeconds <= 0 ? 1 : (alvo - a.t).TotalSeconds / (b.t - a.t).TotalSeconds;
                                m[k] = (long)Math.Round(a.v + (b.v - a.v) * Math.Clamp(f, 0, 1)); algum = true;
                            }
                            break;
                        }
                    }
                    if (algum) r[id] = m;
                }
            }
            catch (Exception e) { Registro.Erro("marcos " + rede, e); }
            return r;
        }

        // (25/12/2026) TikTok desconectado: apaga o que veio dele
        public static void ApagarTikTok()
        {
            Tt = null; Vitrine.Agendar();
            foreach (var a in new[] { ArqMeta("tiktok"), HistMeta("tiktok") }) try { File.Delete(a); } catch { }
        }

        public static void ApagarMeta()
        {
            Fb = Ig = null; Stories = new List<StoryMeta>();
            Comentarios.Apagar("meta");
            try { File.Delete(ArqStories); } catch { }
            foreach (var rede in new[] { "facebook", "instagram" })
                foreach (var a in new[] { ArqMeta(rede), HistMeta(rede) }) try { File.Delete(a); } catch { }
        }
    }

    // dados inventados, para ver a tela sem internet (MIDIAS_DEMO=1)
    static class Demonstracao
    {
        public static DadosYt Gerar()
        {
            var rnd = new Random(7);
            var d = new DadosYt
            {
                Coletado = DateTime.Now.AddMinutes(-12),
                Canal = new CanalYt { Id = "UCdemo", Titulo = "Canal de demonstração", Criado = new DateTime(2016, 3, 1), Inscritos = 4250, Visualizacoes = 612_340, Videos = 160 },
            };
            string[] temas = { "Santa Missa", "Homilia", "Terço", "Adoração", "Novena de Natal", "Catequese", "Festa do padroeiro", "Mensagem do pároco", "Batizados", "Encontro de jovens" };
            var hoje = DateTime.Today;
            for (int i = 0; i < 160; i++)
            {
                var tipo = i % 5 == 0 ? "short" : i % 3 == 0 ? "live" : "video";
                var dia = hoje.AddDays(-i * 2 - rnd.Next(2));
                var hora = tipo == "live" ? (dia.DayOfWeek == DayOfWeek.Sunday ? 9 : 19) : new[] { 8, 12, 18, 19, 20, 21 }[rnd.Next(6)];
                var dur = tipo == "short" ? rnd.Next(15, 60) : tipo == "live" ? rnd.Next(3000, 5400) : rnd.Next(120, 900);
                long views = (long)((tipo == "live" ? 900 : tipo == "short" ? 1600 : 350) * (0.4 + rnd.NextDouble() * 1.6) * (hora >= 18 ? 1.4 : 0.9));
                var pct = tipo == "short" ? 60 + rnd.NextDouble() * 35 : tipo == "live" ? 8 + rnd.NextDouble() * 15 : 25 + rnd.NextDouble() * 35 - dur / 60.0;
                d.Videos.Add(new VideoYt
                {
                    Id = "demo" + i, Titulo = temas[i % temas.Length] + (tipo == "short" ? " #shorts" : "") + " — " + dia.ToString("dd/MM"),
                    Publicado = dia.AddHours(hora), DuracaoS = dur, Tipo = tipo, Privacidade = "public", Tags = rnd.Next(0, 15), TamDescricao = rnd.Next(0, 1200),
                    Views = views, Curtidas = views / (12 + rnd.Next(20)), Comentarios = views / (60 + rnd.Next(100)),
                    TemAnalytics = true, AViews = views, AMinutos = views * dur * pct / 100 / 60, ADuracaoMedia = dur * pct / 100, APctMedio = Math.Max(3, pct),
                    ACompartilhamentos = views / (40 + rnd.Next(80)), AInscritos = rnd.Next(0, 9),
                });
            }
            for (int i = 89; i >= 0; i--)
            {
                var dia = hoje.AddDays(-i - 1);
                long v = (long)(300 + rnd.Next(250) + (dia.DayOfWeek == DayOfWeek.Sunday ? 700 : 0));
                d.Dias.Add(new DiaYt { Dia = dia.ToString("yyyy-MM-dd"), Views = v, Minutos = v * 4.2, Ganhos = rnd.Next(0, 8), Perdidos = rnd.Next(0, 3) });
            }
            d.PorTipo28 = new List<TipoYt> { new TipoYt { Tipo = "live", Views = 9800, Minutos = 61000 }, new TipoYt { Tipo = "video", Views = 4100, Minutos = 12000 }, new TipoYt { Tipo = "short", Views = 7300, Minutos = 3100 } };
            return d;
        }
        public static List<(DateTime, long)> Curva(string id)
        {
            var v = Dados.Yt?.Videos.FirstOrDefault(x => x.Id == id); var r = new List<(DateTime, long)>(); if (v == null) return r;
            foreach (var h in new[] { 1, 24, 72, 168, 720 }) { var t = v.Publicado.AddHours(h); if (t > DateTime.Now) break; r.Add((t, (long)(v.Views * (1 - Math.Exp(-h / 60.0))))); }
            return r;
        }
    }
}
