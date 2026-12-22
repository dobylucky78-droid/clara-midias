// (0.1.7) Assistente de post: lê os cortes do Cast (ou do Studio) e a transcrição da homilia (.cortes.json do Cast)
// para a tela sugerir título, texto, hashtags, tags e horário. Só lê arquivos deste computador; nada sai daqui.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ClaraMidias
{
    static class Assistente
    {
        static string ArqPasta => Path.Combine(Program.PastaDados, "assistente-pasta.txt");

        // pasta inicial: a última usada; senão a dos cortes do Cast; senão Vídeos
        static string PastaInicial()
        {
            try { var p = File.ReadAllText(ArqPasta).Trim(); if (Directory.Exists(p)) return p; } catch { }
            try
            {
                var saida = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiguelAngelusCast", "saida.json");
                var g = JsonNode.Parse(File.ReadAllText(saida))?["PastaGravacao"]?.GetValue<string>();
                if (!string.IsNullOrEmpty(g))
                {
                    var c = Path.Combine(g, "Momentos", "Cortes"); if (Directory.Exists(c)) return c;
                    c = Path.Combine(g, "Momentos"); if (Directory.Exists(c)) return c;
                }
            }
            catch { }
            return Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        }

        public static List<object> Abrir(IWin32Window dono)
        {
            // só para testes: os arquivos vêm da variável (separados por |), sem a janela de escolha
            if (Environment.GetEnvironmentVariable("MIDIAS_ASSISTENTE_ARQS") is string teste && teste != "")
                return teste.Split('|', StringSplitOptions.RemoveEmptyEntries).Select(Ler).ToList();
            using var dlg = new OpenFileDialog
            {
                Title = "Escolha os cortes (pode marcar vários)",
                Filter = "Cortes e transcrições (*.mp4;*.cortes.json)|*.mp4;*.cortes.json|Todos os arquivos (*.*)|*.*",
                Multiselect = true,
                InitialDirectory = PastaInicial(),
            };
            if (dlg.ShowDialog(dono) != DialogResult.OK) return null;
            try { File.WriteAllText(ArqPasta, Path.GetDirectoryName(dlg.FileNames[0])); } catch { }
            var r = new List<object>();
            foreach (var f in dlg.FileNames) r.Add(Ler(f));
            Registro.Info($"assistente de post: {dlg.FileNames.Length} arquivo(s) aberto(s)");
            return r;
        }

        // (0.1.8) capas: a tela lê o vídeo do corte por https://cortes.midias/<n>/<nome> (só os cortes abertos no
        // assistente; servido daqui, com pedaços "Range" para poder pular no vídeo) e devolve a capa pronta em JPG,
        // que é gravada ao lado do corte (na mesma pasta do Cast).
        public const string HostCortes = "https://cortes.midias/";
        static readonly List<string> Lista = new();
        static readonly HashSet<string> Abertos = new(StringComparer.OrdinalIgnoreCase);

        static string Url(string arq)
        {
            var n = Lista.FindIndex(x => string.Equals(x, arq, StringComparison.OrdinalIgnoreCase));
            if (n < 0) { Lista.Add(arq); n = Lista.Count - 1; }
            return $"{HostCortes}{n}/{Uri.EscapeDataString(Path.GetFileName(arq))}";
        }

        public static Microsoft.Web.WebView2.Core.CoreWebView2WebResourceResponse Servir(
            Microsoft.Web.WebView2.Core.CoreWebView2WebResourceRequest req, Microsoft.Web.WebView2.Core.CoreWebView2Environment amb)
        {
            try
            {
                var partes = new Uri(req.Uri).AbsolutePath.Trim('/').Split('/');
                if (partes.Length < 1 || !int.TryParse(partes[0], out var n) || n < 0 || n >= Lista.Count || !File.Exists(Lista[n]))
                    return amb.CreateWebResourceResponse(null, 404, "Not Found", "Access-Control-Allow-Origin: *");
                var arq = Lista[n]; var total = new FileInfo(arq).Length;
                var tipo = arq.EndsWith(".mov", StringComparison.OrdinalIgnoreCase) ? "video/quicktime" : "video/mp4";
                long a = 0, b = total - 1; var parcial = false;
                var range = req.Headers.Contains("Range") ? req.Headers.GetHeader("Range") : null;
                var m = range == null ? null : Regex.Match(range, @"bytes=(\d*)-(\d*)");
                if (m != null && m.Success)
                {
                    parcial = true;
                    if (m.Groups[1].Value != "") { a = long.Parse(m.Groups[1].Value); if (m.Groups[2].Value != "") b = Math.Min(total - 1, long.Parse(m.Groups[2].Value)); }
                    else if (m.Groups[2].Value != "") a = Math.Max(0, total - long.Parse(m.Groups[2].Value));
                    b = Math.Min(b, a + 8 * 1024 * 1024 - 1);   // no máximo 8 MB por pedido
                }
                var buf = new byte[b - a + 1];
                using (var fs = new FileStream(arq, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    fs.Seek(a, SeekOrigin.Begin); int lido = 0;
                    while (lido < buf.Length) { var r = fs.Read(buf, lido, buf.Length - lido); if (r <= 0) break; lido += r; }
                }
                var cab = $"Content-Type: {tipo}\nAccept-Ranges: bytes\nContent-Length: {buf.Length}\nAccess-Control-Allow-Origin: *"
                        + (parcial ? $"\nContent-Range: bytes {a}-{b}/{total}" : "");
                return amb.CreateWebResourceResponse(new MemoryStream(buf), parcial ? 206 : 200, parcial ? "Partial Content" : "OK", cab);
            }
            catch (Exception e) { Registro.Erro("assistente: servir o vídeo do corte", e); return null; }
        }

        public static bool EstaAberto(string corte) => !string.IsNullOrEmpty(corte) && Abertos.Contains(corte);
        public static string CapaDe(string corte) { var c = ArqCapa(corte); return File.Exists(c) ? c : null; }

        static string ArqCapa(string corte) => Path.Combine(Path.GetDirectoryName(corte), Path.GetFileNameWithoutExtension(corte) + " - capa.jpg");

        public static object SalvarCapa(string corte, string jpgBase64)
        {
            if (!Abertos.Contains(corte)) throw new ErroUsuario("abra o corte de novo no assistente");
            var b64 = jpgBase64.Contains(',') ? jpgBase64[(jpgBase64.IndexOf(',') + 1)..] : jpgBase64;
            var bytes = Convert.FromBase64String(b64);
            if (bytes.Length < 4 || bytes[0] != 0xFF || bytes[1] != 0xD8) throw new ErroUsuario("a capa não veio em JPG");
            var destino = ArqCapa(corte);
            File.WriteAllBytes(destino, bytes);
            Registro.Info("assistente de post: capa gravada " + destino);
            return new { arquivo = destino, nome = Path.GetFileName(destino) };
        }

        // (0.1.8) sugestões do lote: .txt para ler/copiar e .json com o que foi editado, na pasta dos cortes
        static string ArqLote(string corte, string nome)
        {
            if (!Abertos.Contains(corte)) throw new ErroUsuario("abra os cortes de novo no assistente");
            nome = string.Concat((nome ?? "").Where(ch => !Path.GetInvalidFileNameChars().Contains(ch))).Trim();
            if (nome == "") nome = "Sugestões de posts";
            return Path.Combine(Path.GetDirectoryName(corte), nome);
        }

        public static object SalvarLote(string corte, string nome, string texto, string json)
        {
            var b = ArqLote(corte, nome);
            File.WriteAllText(b + ".txt", texto ?? "", new System.Text.UTF8Encoding(true));   // com BOM: o Bloco de Notas abre certo
            File.WriteAllText(b + ".json", json ?? "{}", new System.Text.UTF8Encoding(false));
            Registrar(b + ".json");
            Registro.Info("assistente de post: sugestões gravadas " + b + ".txt");
            return new { arquivo = b + ".txt", nome = Path.GetFileName(b + ".txt") };
        }

        public static string LerLote(string corte, string nome)
        {
            var j = ArqLote(corte, nome) + ".json";
            if (!File.Exists(j)) return null;
            Registrar(j);   // lotes salvos antes da lista (0.1.8) entram nela quando os cortes são abertos
            return File.ReadAllText(j);
        }

        // ---------------------------------------------------------------- (0.1.9) lista dos lotes salvos
        // Fica nos dados do programa: só o caminho de cada .json e um resumo (os arquivos continuam na pasta dos cortes).
        static string ArqLista => Path.Combine(Program.PastaDados, "assistente-lotes.json");

        static List<string> Lotes()
        {
            try { return JsonNode.Parse(File.ReadAllText(ArqLista))?.AsArray().Select(x => x?.GetValue<string>()).Where(x => !string.IsNullOrEmpty(x)).ToList() ?? new(); }
            catch { return new(); }
        }
        static void GuardarLista(List<string> l)
        {
            var a = new JsonArray(); foreach (var x in l) a.Add(x);
            File.WriteAllText(ArqLista, a.ToJsonString());
        }
        static void Registrar(string json)
        {
            try { var l = Lotes(); if (!l.Contains(json, StringComparer.OrdinalIgnoreCase)) { l.Add(json); GuardarLista(l); } }
            catch (Exception e) { Registro.Erro("assistente: registrar lote", e); }
        }
        static void ConferirNaLista(string json)
        {
            if (!Lotes().Contains(json ?? "", StringComparer.OrdinalIgnoreCase)) throw new ErroUsuario("este lote não está na lista");
        }

        public static List<object> ListaLotes()
        {
            var r = new List<object>();
            foreach (var j in Lotes())
            {
                string celebracao = null, nomeCel = null, pregador = null, salvo = null; var titulos = new List<string>(); int n = 0; bool existe = File.Exists(j);
                if (existe)
                    try
                    {
                        var d = JsonNode.Parse(File.ReadAllText(j));
                        celebracao = d?["celebracao"]?.GetValue<string>(); nomeCel = d?["celebracaoNome"]?.GetValue<string>();
                        pregador = d?["pregador"]?.GetValue<string>(); salvo = d?["salvo"]?.GetValue<string>();
                        foreach (var c in d?["cortes"]?.AsArray() ?? new JsonArray())
                        {
                            n++;
                            var t = c?["final"]?["tit"]?.GetValue<string>() ?? c?["ed"]?["tit"]?.GetValue<string>();
                            if (!string.IsNullOrEmpty(t)) titulos.Add(t);
                        }
                    }
                    catch { }
                if (celebracao == null) { var md = ReData.Match(Path.GetFileName(j)); if (md.Success) celebracao = md.Value + "T12:00:00"; }
                r.Add(new { json = j, nome = Path.GetFileNameWithoutExtension(j), pasta = Path.GetDirectoryName(j), existe, celebracao, nomeCel, pregador, salvo, cortes = n, titulos });
            }
            return r;
        }

        public static object AbrirLote(string json)
        {
            ConferirNaLista(json);
            if (!File.Exists(json)) throw new ErroUsuario("o arquivo do lote não está mais na pasta (foi movido ou apagado)");
            var texto = File.ReadAllText(json);
            var cortes = new List<object>();
            foreach (var c in JsonNode.Parse(texto)?["cortes"]?.AsArray() ?? new JsonArray())
            {
                var arq = c?["arquivo"]?.GetValue<string>();
                if (string.IsNullOrEmpty(arq))   // lotes da 0.1.8: o vídeo tem o nome do corte, na mesma pasta do lote
                {
                    var nome = c?["nome"]?.GetValue<string>();
                    if (!string.IsNullOrEmpty(nome)) arq = Path.Combine(Path.GetDirectoryName(json), nome + ".mp4");
                }
                cortes.Add(!string.IsNullOrEmpty(arq) && File.Exists(arq) ? Ler(arq) : null);
            }
            return new { json = texto, cortes };
        }

        public static void MostrarLote(string json)
        {
            ConferirNaLista(json);
            var txt = Path.ChangeExtension(json, ".txt"); var alvo = File.Exists(txt) ? txt : json;
            if (File.Exists(alvo)) try { System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{alvo}\""); } catch { }
        }

        public static void EsquecerLote(string json)
        {
            var l = Lotes(); l.RemoveAll(x => string.Equals(x, json, StringComparison.OrdinalIgnoreCase)); GuardarLista(l);
        }

        public static void Mostrar(string corte, string nomeAlvo = null)
        {
            if (!Abertos.Contains(corte)) return;
            var capa = ArqCapa(corte); var alvo = File.Exists(capa) ? capa : corte;
            if (!string.IsNullOrEmpty(nomeAlvo) && nomeAlvo.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
            { var x = Path.Combine(Path.GetDirectoryName(corte), nomeAlvo); if (File.Exists(x)) alvo = x; }
            try { System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{alvo}\""); } catch { }
        }

        static readonly Regex ReCorte = new Regex(@"^(?<base>.+?) - corte (?<i>(?:\d+h)?\d+m\d+)-(?<f>(?:\d+h)?\d+m\d+)", RegexOptions.IgnoreCase);
        static readonly Regex ReTempo = new Regex(@"^(?:(?<h>\d+)h)?(?<m>\d+)m(?<s>\d+)$");
        static readonly Regex ReData = new Regex(@"(?<a>20\d\d)-(?<m>\d\d)-(?<d>\d\d)");

        static double Seg(string t)
        {
            var m = ReTempo.Match(t); if (!m.Success) return 0;
            return (m.Groups["h"].Success ? int.Parse(m.Groups["h"].Value) * 3600 : 0) + int.Parse(m.Groups["m"].Value) * 60 + int.Parse(m.Groups["s"].Value);
        }

        static object Ler(string arq)
        {
            var nome = Path.GetFileNameWithoutExtension(arq);
            string base_ = nome; double? ini = null, fim = null; string transcricao = null;
            if (arq.EndsWith(".cortes.json", StringComparison.OrdinalIgnoreCase)) { transcricao = arq; base_ = Path.GetFileName(arq)[..^".cortes.json".Length]; }
            else
            {
                var m = ReCorte.Match(nome);
                if (m.Success) { base_ = m.Groups["base"].Value.Trim(); ini = Seg(m.Groups["i"].Value); fim = Seg(m.Groups["f"].Value); }
                transcricao = AcharTranscricao(Path.GetDirectoryName(arq), base_);
            }
            var falas = new List<object>();
            if (transcricao != null)
            {
                try
                {
                    var j = JsonNode.Parse(File.ReadAllText(transcricao));
                    foreach (var x in j?["Falas"]?.AsArray() ?? new JsonArray())
                    {
                        double i = x?["I"]?.GetValue<double>() ?? 0, f = x?["F"]?.GetValue<double>() ?? 0;
                        var t = x?["T"]?.GetValue<string>() ?? "";
                        if (ini != null && (f <= ini.Value + 0.5 || i >= fim.Value - 0.5)) continue;
                        falas.Add(new { i, f, t });
                    }
                }
                catch (Exception e) { Registro.Erro("assistente: ler a transcrição " + transcricao, e); transcricao = null; }
            }
            // a data da celebração: a do nome (Cast 2026-12-20 07-20-07) ou a do arquivo
            DateTime quando;
            var md = ReData.Match(base_);
            if (md.Success) quando = new DateTime(int.Parse(md.Groups["a"].Value), int.Parse(md.Groups["m"].Value), int.Parse(md.Groups["d"].Value), 12, 0, 0);
            else { var t = File.GetLastWriteTime(transcricao ?? arq); quando = t.Date.AddHours(12); }
            var video = arq.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase) || arq.EndsWith(".mov", StringComparison.OrdinalIgnoreCase);
            if (video) Abertos.Add(arq);
            return new
            {
                arquivo = arq,
                url = video ? Url(arq) : null,
                capa = video && File.Exists(ArqCapa(arq)) ? Path.GetFileName(ArqCapa(arq)) : null,
                nome,
                origem = base_,
                ini, fim,
                transcricao = transcricao != null ? Path.GetFileName(transcricao) : null,
                falas,
                celebracao = quando.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture),
            };
        }

        // a transcrição fica em Momentos; os cortes em Momentos\Cortes ou Momentos\Cortes\<data>
        static string AcharTranscricao(string pasta, string base_)
        {
            var dir = pasta;
            for (int n = 0; n < 3 && dir != null; n++, dir = Path.GetDirectoryName(dir))
            {
                foreach (var cand in new[] { base_ + " (em pé).cortes.json", base_ + ".cortes.json" })
                {
                    var c = Path.Combine(dir, cand); if (File.Exists(c)) return c;
                }
                try
                {
                    var c = Directory.GetFiles(dir, "*.cortes.json").Where(f => Path.GetFileName(f).StartsWith(base_, StringComparison.OrdinalIgnoreCase))
                                     .OrderByDescending(File.GetLastWriteTime).FirstOrDefault();
                    if (c != null) return c;
                }
                catch { }
            }
            return null;
        }
    }
}
