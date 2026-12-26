// (1.0.0) Master e Cliente.
//  - Master (o computador ligado às redes): coleta, publica e, depois de cada coleta, manda um PACOTE com os números para a
//    nuvem da paróquia ("MiguelAngelus/Midias/pacote-pascom.zip").
//  - Cliente (os computadores da Pascom): não se liga a nenhuma rede; lê o pacote mais novo da nuvem (ao abrir e de meia em
//    meia hora) e mostra Painel, Inteligência e Relatórios com os números do Master. Assistente de post e Lives continuam.
// O pacote leva SÓ números das publicações (retratos e históricos). Nunca vão: comentários e marcações (nomes de pessoas,
// LGPD), acessos (*.dat), preferências, fila de publicação e registro.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace ClaraMidias
{
    static class Modo
    {
        static string Arq => Path.Combine(Program.PastaDados, "modo.txt");
        public static string Atual { get; private set; } = "";   // "master", "cliente" ou "" (ainda não escolhido)
        public static bool Cliente => Atual == "cliente";

        public static void Carregar()
        {
            try { if (File.Exists(Arq)) Atual = File.ReadAllText(Arq).Trim().ToLowerInvariant(); } catch { }
            if (Atual != "master" && Atual != "cliente") Atual = "";
            // quem já usava o Clara Mídias antes da 1.0.0 (já ligado às redes) é o Master
            if (Atual == "" && new[] { "youtube.dat", "meta.dat", "youtube.json", "facebook.json" }.Any(a => File.Exists(Path.Combine(Program.PastaDados, a))))
                Definir("master");
        }
        public static void Definir(string m)
        {
            m = (m ?? "").Trim().ToLowerInvariant();
            if (m != "master" && m != "cliente") throw new ErroUsuario("modo inválido");
            Directory.CreateDirectory(Program.PastaDados);
            File.WriteAllText(Arq, m); Atual = m;
            Registro.Info("modo: " + m);
        }
    }

    static class Pacote
    {
        public const string Nome = "pacote-pascom.zip";
        const string Sub = "Midias";
        // só estes arquivos entram (e só estes saem dele, no Cliente)
        static readonly string[] Arquivos = { "youtube.json", "facebook.json", "instagram.json", "stories.json",
            "historico-youtube.jsonl", "historico-facebook.jsonl", "historico-instagram.jsonl", "tiktok.json", "historico-tiktok.jsonl" };
        static string ArqInfo => Path.Combine(Program.PastaDados, "pacote-info.json");
        // só para testes: em vez da nuvem, uma pasta local (a cópia de teste nunca escreve na nuvem da paróquia)
        static string PastaTeste => Environment.GetEnvironmentVariable("MIDIAS_PACOTE_PASTA");

        sealed class Info { public DateTime? Enviado { get; set; } public DateTime? Gerado { get; set; } public string Mod { get; set; } = ""; public DateTime? Recebido { get; set; } }
        static Info info;
        static Info I { get { if (info == null) { try { info = File.Exists(ArqInfo) ? JsonSerializer.Deserialize<Info>(File.ReadAllText(ArqInfo)) : null; } catch { } info ??= new Info(); } return info; } }
        static void GuardarInfo() { try { File.WriteAllText(ArqInfo, JsonSerializer.Serialize(I)); } catch { } }

        public static string Erro { get; private set; } = "";
        public static object Estado() => new { enviado = I.Enviado, gerado = I.Gerado, recebido = I.Recebido, erro = Erro };

        // ---------------- Master: monta e manda (depois de cada coleta; no máximo a cada 10 min, a não ser pedindo)
        static bool enviando;
        public static async Task<object> Enviar(bool agora = false)
        {
            if (Modo.Cliente || Program.Demo || enviando) return Estado();
            if (!agora && I.Enviado is DateTime e && DateTime.Now - e < TimeSpan.FromMinutes(10)) return Estado();
            if (PastaTeste == null && Environment.GetEnvironmentVariable("MIDIAS_SEM_NUVEM") == "1") { Erro = "cópia de teste: não grava na nuvem"; return Estado(); }
            if (PastaTeste == null && Agenda.FonteDisponivel == null) { Erro = "este computador não está ligado à nuvem da paróquia"; return Estado(); }
            enviando = true;
            try
            {
                using var ms = new MemoryStream();
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    var algum = false;
                    foreach (var a in Arquivos)
                    {
                        var f = Path.Combine(Program.PastaDados, a);
                        if (!File.Exists(f)) continue;
                        var ent = zip.CreateEntry(a, CompressionLevel.Optimal);
                        using var de = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        using var para = ent.Open(); await de.CopyToAsync(para); algum = true;
                    }
                    if (!algum) { Erro = "ainda não há números coletados para mandar"; return Estado(); }
                    var inf = zip.CreateEntry("pacote.json");
                    using (var w = new StreamWriter(inf.Open(), new UTF8Encoding(false)))
                        w.Write(JsonSerializer.Serialize(new { gerado = DateTime.Now, versao = Program.Versao }));
                }
                if (PastaTeste != null) { Directory.CreateDirectory(PastaTeste); File.WriteAllBytes(Path.Combine(PastaTeste, Nome), ms.ToArray()); }
                else await Agenda.GravarNaNuvem(Sub, Nome, ms.ToArray(), "application/zip");
                I.Enviado = DateTime.Now; Erro = ""; GuardarInfo();
                Registro.Info($"pacote para a Pascom na nuvem ({ms.Length / 1024} KB)");
            }
            catch (Exception ex) { Erro = ex is ErroUsuario ? ex.Message : "não foi para a nuvem: " + ex.Message; Registro.Info("pacote: " + Erro); }
            finally { enviando = false; }
            return Estado();
        }

        static (byte[] conteudo, string mod)? LerTeste()
        {
            var f = Path.Combine(PastaTeste, Nome); if (!File.Exists(f)) return null;
            var mod = File.GetLastWriteTimeUtc(f).ToString("o");
            return mod == I.Mod ? (null, mod) : (File.ReadAllBytes(f), mod);
        }

        // ---------------- Cliente: baixa se mudou e troca os arquivos de números
        static bool recebendo;
        public static async Task<bool> Receber()
        {
            if (!Modo.Cliente || Program.Demo || recebendo) return false;
            recebendo = true;
            try
            {
                var r = PastaTeste != null ? LerTeste() : await Agenda.LerDaNuvem(Sub, Nome, I.Mod);
                if (r == null) { Erro = "o computador Master ainda não mandou os números para a nuvem"; return false; }
                if (r.Value.conteudo == null) { Erro = ""; return false; }   // igual ao que já está aqui
                using var zip = new ZipArchive(new MemoryStream(r.Value.conteudo), ZipArchiveMode.Read);
                foreach (var ent in zip.Entries)
                {
                    if (!Arquivos.Contains(ent.FullName)) continue;   // nunca grava um nome que não esteja na lista (nem pastas)
                    var f = Path.Combine(Program.PastaDados, ent.FullName);
                    using (var de = ent.Open()) using (var para = File.Create(f + ".novo")) await de.CopyToAsync(para);
                    File.Move(f + ".novo", f, true);
                }
                DateTime? gerado = null;
                var pj = zip.GetEntry("pacote.json");
                if (pj != null) try { using var s = new StreamReader(pj.Open()); using var j = JsonDocument.Parse(s.ReadToEnd()); gerado = j.RootElement.GetProperty("gerado").GetDateTime(); } catch { }
                I.Mod = r.Value.mod; I.Gerado = gerado; I.Recebido = DateTime.Now; Erro = ""; GuardarInfo();
                Dados.Carregar();
                Registro.Info("números do Master recebidos" + (gerado != null ? $" (de {gerado:dd/MM HH:mm})" : ""));
                return true;
            }
            catch (Exception ex) { Erro = ex is ErroUsuario ? ex.Message : "não consegui ler a nuvem: " + ex.Message; Registro.Info("pacote: " + Erro); return false; }
            finally { recebendo = false; }
        }
    }
}
