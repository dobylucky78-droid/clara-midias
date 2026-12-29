// (1.1.0) 🎬 Vídeos longos do YouTube (tutoriais, Missas editadas, vídeos da Pascom): título, descrição, tags, playlist,
// capa, legendas, quem pode ver e a data. Vão para a mesma fila de publicação dos cortes (aba 📤 Publicações).
// Um "lote" é um arquivo .json preparado antes (por exemplo, junto com os vídeos), assim:
//   { "playlist": "Clara Mídias", "categoria": "27", "idioma": "pt-BR", "privacidade": "public", "sintetico": true,
//     "videos": [ { "arquivo": "Mídias 01.mp4", "titulo": "…", "descricao": "…", "tags": "a, b", "quando": "2027-01-02T10:00",
//                   "capa": "…jpg", "legendas": "…srt", "playlist": "…" } ] }
// O que não vier em cada vídeo vale o do lote. Caminhos sem pasta são procurados na pasta do próprio .json.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace ClaraMidias
{
    static class Videos
    {
        static string Irmao(string video, params string[] ext)
        {
            var b = Path.Combine(Path.GetDirectoryName(video) ?? "", Path.GetFileNameWithoutExtension(video));
            foreach (var e in ext) { var f = b + e; if (File.Exists(f)) return f; }
            return null;
        }
        static JsonObject Item(string arq)
        {
            var nome = Path.GetFileNameWithoutExtension(arq);
            return new JsonObject
            {
                ["arquivo"] = arq, ["nome"] = nome, ["titulo"] = nome, ["descricao"] = "", ["tags"] = "", ["playlist"] = "",
                ["capa"] = Irmao(arq, ".jpg", ".jpeg", ".png"), ["legendas"] = Irmao(arq, ".srt", ".vtt"),
                ["mb"] = Math.Round(new FileInfo(arq).Length / 1048576.0, 1), ["existe"] = true,
            };
        }

        public static List<JsonObject> Descrever(IEnumerable<string> arquivos) => arquivos.Where(File.Exists).Select(Item).ToList();

        public static object LerLote(string arquivoJson)
        {
            JsonNode raiz;
            try { raiz = JsonNode.Parse(File.ReadAllText(arquivoJson)); } catch (Exception e) { throw new ErroUsuario("este arquivo não é um lote de vídeos (.json): " + e.Message); }
            var pasta = Path.GetDirectoryName(arquivoJson) ?? "";
            string Caminho(string c) => string.IsNullOrWhiteSpace(c) ? null : Path.IsPathRooted(c) ? c : Path.Combine(pasta, c);
            string Txt(JsonNode n, string k, string padrao = "") => n?[k] is JsonValue v && v.TryGetValue<string>(out var s) ? s : padrao;
            string Tags(JsonNode n) => n?["tags"] is JsonArray a ? string.Join(", ", a.Select(x => (string)x)) : Txt(n, "tags");
            var l = new List<JsonObject>();
            foreach (var v in raiz?["videos"]?.AsArray() ?? throw new ErroUsuario("o lote não tem a lista \"videos\""))
            {
                var arq = Caminho(Txt(v, "arquivo"));
                if (arq == null) continue;
                var existe = File.Exists(arq);
                var it = existe ? Item(arq) : new JsonObject { ["arquivo"] = arq, ["nome"] = Path.GetFileNameWithoutExtension(arq), ["mb"] = 0, ["existe"] = false };
                it["titulo"] = Txt(v, "titulo", (string)it["nome"]);
                it["descricao"] = Txt(v, "descricao");
                it["tags"] = v?["tags"] != null ? Tags(v) : Tags(raiz);
                it["playlist"] = Txt(v, "playlist", Txt(raiz, "playlist"));
                it["privacidade"] = Txt(v, "privacidade", Txt(raiz, "privacidade", "public"));
                it["categoria"] = Txt(v, "categoria", Txt(raiz, "categoria", "27"));
                it["idioma"] = Txt(v, "idioma", Txt(raiz, "idioma", "pt-BR"));
                it["sintetico"] = (v?["sintetico"] ?? raiz?["sintetico"]) is JsonValue sv && sv.TryGetValue<bool>(out var b) && b;
                if (Txt(v, "quando") != "") it["quando"] = Txt(v, "quando");
                if (Txt(v, "capa") != "") it["capa"] = Caminho(Txt(v, "capa"));
                if (Txt(v, "legendas") != "") it["legendas"] = Caminho(Txt(v, "legendas"));
                l.Add(it);
            }
            if (l.Count == 0) throw new ErroUsuario("o lote não tem nenhum vídeo");
            Registro.Info($"🎬 lote de vídeos lido: {Path.GetFileName(arquivoJson)} ({l.Count} vídeos)");
            return new { nome = Path.GetFileNameWithoutExtension(arquivoJson), itens = l };
        }

        // miniatura da capa para a tela (JPEG pequeno em data:)
        public static string Miniatura(string arquivo)
        {
            if (string.IsNullOrEmpty(arquivo) || !File.Exists(arquivo)) return null;
            try
            {
                using var img = System.Drawing.Image.FromFile(arquivo);
                var w = 320; var h = Math.Max(1, img.Height * w / Math.Max(1, img.Width));
                using var bmp = new System.Drawing.Bitmap(img, w, h);
                using var ms = new MemoryStream(); bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Jpeg);
                return "data:image/jpeg;base64," + Convert.ToBase64String(ms.ToArray());
            }
            catch { return null; }
        }

        public static object Agendar(JsonArray itens)
        {
            if (!Publicador.Simular && !YouTube.Conectado) throw new ErroUsuario("conecte o YouTube desta conta na aba Conexões");
            if (itens.Count == 0) throw new ErroUsuario("nenhum vídeo para mandar");
            string T(JsonNode n, string k) => n?[k] is JsonValue v && v.TryGetValue<string>(out var s) ? s.Trim() : "";
            // confere tudo antes de pôr qualquer um na fila
            var lista = new List<Publicacao>();
            foreach (var n in itens)
            {
                var arq = T(n, "arquivo");
                if (!File.Exists(arq)) throw new ErroUsuario("o vídeo não está mais na pasta: " + Path.GetFileName(arq));
                var titulo = T(n, "titulo");
                if (titulo == "") throw new ErroUsuario("falta o título de " + Path.GetFileName(arq));
                if (titulo.Length > 100) throw new ErroUsuario("o título passa de 100 letras: " + titulo);
                var desc = T(n, "descricao");
                if (desc.Length > 4900) throw new ErroUsuario("a descrição passa de 4.900 letras: " + titulo);
                if (!DateTime.TryParse(T(n, "quando"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var q)) q = DateTime.Now;
                if (q.Kind == DateTimeKind.Utc) q = q.ToLocalTime();
                var capa = T(n, "capa"); if (capa != "" && !File.Exists(capa)) throw new ErroUsuario("a capa não está mais na pasta: " + Path.GetFileName(capa));
                if (capa != "" && new FileInfo(capa).Length > 2 * 1048576) throw new ErroUsuario("a capa passa de 2 MB (o YouTube não aceita): " + Path.GetFileName(capa));
                var leg = T(n, "legendas"); if (leg != "" && !File.Exists(leg)) throw new ErroUsuario("as legendas não estão mais na pasta: " + Path.GetFileName(leg));
                var priv = T(n, "privacidade"); if (priv is not ("public" or "unlisted" or "private")) priv = "public";
                lista.Add(new Publicacao
                {
                    Tipo = "video", Corte = arq, Nome = Path.GetFileNameWithoutExtension(arq), Titulo = titulo, DescYt = desc, Tags = T(n, "tags"),
                    Playlist = T(n, "playlist"), Privacidade = priv, Quando = q < DateTime.Now ? DateTime.Now : q,
                    Capa = capa == "" ? null : capa, Legendas = leg == "" ? null : leg,
                    Idioma = T(n, "idioma") is var i && i != "" ? i : "pt-BR", Categoria = T(n, "categoria") is var c && c != "" ? c : "27",
                    Sintetico = n?["sintetico"] is JsonValue sv && sv.TryGetValue<bool>(out var b) && b,
                    Lote = T(n, "lote"),
                });
            }
            foreach (var p in lista) Publicador.Adicionar(p, new[] { "youtube" });
            Registro.Info($"🎬 {lista.Count} vídeo(s) na fila do YouTube");
            return Publicador.Lista();
        }
    }
}
