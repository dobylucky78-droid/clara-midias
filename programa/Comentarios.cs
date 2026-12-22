// (0.1.3) Caixa de comentários: os comentários recentes do YouTube, do Facebook e do Instagram, mais as marcações,
// num lugar só, marcando os que ainda não têm resposta da paróquia. Só leitura: para responder, o programa abre o
// comentário na própria rede.
//  - LGPD: nomes e textos de pessoas ficam SÓ neste computador (comentarios.json); não entram em relatórios.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace ClaraMidias
{
    sealed class Comentario
    {
        public string Rede { get; set; } = "";        // youtube | facebook | instagram
        public string Tipo { get; set; } = "comentario";   // comentario | marcacao
        public string Id { get; set; } = "";
        public string PostId { get; set; } = "";
        public string PostTitulo { get; set; } = "";
        public string Quem { get; set; } = "";
        public string Texto { get; set; } = "";
        public DateTime Data { get; set; }
        public string Link { get; set; } = "";
        public long? Curtidas { get; set; }
        public long? Respostas { get; set; }
        public bool? Respondido { get; set; }          // a paróquia já respondeu? (null = não se aplica, nas marcações)
    }

    sealed class CaixaComentarios
    {
        public DateTime Lida { get; set; }
        public List<Comentario> Itens { get; set; } = new List<Comentario>();
        public List<string> Avisos { get; set; } = new List<string>();
    }

    static class Comentarios
    {
        static string Arquivo => Path.Combine(Program.PastaDados, "comentarios.json");
        static readonly JsonSerializerOptions js = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        public static CaixaComentarios Atual { get; private set; } = new CaixaComentarios();

        public static void Carregar()
        {
            try { if (File.Exists(Arquivo)) Atual = JsonSerializer.Deserialize<CaixaComentarios>(File.ReadAllText(Arquivo), js) ?? new CaixaComentarios(); }
            catch (Exception e) { Registro.Erro("ler comentarios.json", e); }
        }

        public static async Task<CaixaComentarios> Ler(Action<string> andamento)
        {
            var c = new CaixaComentarios { Lida = DateTime.Now };
            if (YouTube.Conectado && Dados.Yt != null)
            {
                andamento?.Invoke("YouTube: lendo os comentários…");
                try { c.Itens.AddRange(await YouTube.LerComentarios()); } catch (ErroUsuario e) { c.Avisos.Add("YouTube: " + e.Message); }
                catch (Exception e) { Registro.Erro("comentários do YouTube", e); c.Avisos.Add("YouTube: erro inesperado ao ler os comentários (detalhes no registro)"); }   // (0.1.5) uma rede com problema não trava as outras
            }
            foreach (var rede in new[] { "facebook", "instagram" })
            {
                if ((rede == "facebook" ? Dados.Fb : Dados.Ig) == null || !Meta.Conectado) continue;
                andamento?.Invoke((rede == "facebook" ? "Facebook" : "Instagram") + ": lendo os comentários…");
                try { c.Itens.AddRange(await Meta.LerComentarios(rede)); } catch (ErroUsuario e) { c.Avisos.Add((rede == "facebook" ? "Facebook" : "Instagram") + ": " + e.Message); }
                catch (Exception e) { Registro.Erro("comentários do " + rede, e); c.Avisos.Add((rede == "facebook" ? "Facebook" : "Instagram") + ": erro inesperado ao ler os comentários (detalhes no registro)"); }
                // marcações (já vêm na coleta da rede)
                var d = rede == "facebook" ? Dados.Fb : Dados.Ig;
                foreach (var m in d?.Marcacoes ?? new List<MarcacaoMeta>())
                    if (DateTime.Now - m.Data <= TimeSpan.FromDays(60))
                        c.Itens.Add(new Comentario { Rede = rede, Tipo = "marcacao", Id = "marc:" + m.Id, Quem = m.Quem, Texto = m.Texto, Data = m.Data, Link = m.Link, Curtidas = m.Curtidas, Respostas = m.Comentarios });
            }
            c.Itens = c.Itens.OrderByDescending(x => x.Data).ToList();
            Atual = c;
            if (!Program.Demo)
            {
                File.WriteAllText(Arquivo + ".novo", JsonSerializer.Serialize(c, js));
                File.Move(Arquivo + ".novo", Arquivo, true);
            }
            Registro.Info($"comentários: {c.Itens.Count(x => x.Tipo == "comentario")} comentários, {c.Itens.Count(x => x.Tipo == "marcacao")} marcações" + (c.Avisos.Count > 0 ? " — " + string.Join(" · ", c.Avisos) : ""));
            return c;
        }

        public static void Apagar(string rede)
        {
            Atual.Itens.RemoveAll(x => rede == null || x.Rede == rede || (rede == "meta" && x.Rede != "youtube"));
            try { if (rede == null) File.Delete(Arquivo); else File.WriteAllText(Arquivo, JsonSerializer.Serialize(Atual, js)); } catch { }
        }
    }
}
