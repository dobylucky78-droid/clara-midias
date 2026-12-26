// (1.0.6) 26/12/2026 — endereço público temporário para os Reels do Instagram (Cloudflare R2).
// Desde nov/2026 o envio direto do Instagram (rupload) recusa vídeos acima de ~35–40 s ("ProcessingFailedError").
// Pelo video_url o Instagram baixa o vídeo sozinho e aceita o Reel inteiro (teste 26/12: 92 s / 90 MB → pronto em 48 s).
// O Clara Mídias sobe o corte no bucket, o Instagram baixa, e o arquivo é apagado assim que o Instagram termina.
// Chaves (Access Key ID + Secret) coladas pelo usuário em Conexões, cifradas em r2.dat (DPAPI). Envio pela API S3 do R2,
// assinatura AWS v4 feita aqui mesmo (sem pacote extra).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ClaraMidias
{
    static class R2
    {
        // padrões da paróquia (bucket criado em 26/12/2026); podem ser trocados em Conexões
        const string ContaPadrao = "c3c9cb2896145d0887f9163b23e79390";
        const string BucketPadrao = "clara-midias-temp";
        const string PublicoPadrao = "https://pub-c4a12c2fd0fb4df18dc94c30076e8f46.r2.dev";

        static readonly byte[] Entropia = Encoding.UTF8.GetBytes("ClaraMidias-R2");
        static string Arquivo => Path.Combine(Program.PastaDados, "r2.dat");
        static readonly object trava = new object();
        static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromMinutes(40) };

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
                    catch (Exception e) { Registro.Info("r2.dat ilegível (outro computador ou outra conta do Windows?): " + e.Message); }
                    return cfg;
                }
            }
        }
        static string G(string k) => C.TryGetValue(k, out var v) ? v ?? "" : "";
        static void Guardar()
        {
            lock (trava) File.WriteAllBytes(Arquivo, ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(C), Entropia, DataProtectionScope.CurrentUser));
        }

        public static bool Configurado => G("chave") != "" && G("segredo") != "";
        public static string Conta => G("conta") is var c && c != "" ? c : ContaPadrao;
        public static string Bucket => G("bucket") is var b && b != "" ? b : BucketPadrao;
        public static string Publico => (G("publico") is var p && p != "" ? p : PublicoPadrao).TrimEnd('/');

        // guarda as chaves e confere de verdade: sobe um arquivinho, lê pelo endereço público e apaga
        public static async Task Definir(string chave, string segredo, string conta, string bucket, string publico)
        {
            chave = (chave ?? "").Trim(); segredo = (segredo ?? "").Trim(); conta = (conta ?? "").Trim(); bucket = (bucket ?? "").Trim(); publico = (publico ?? "").Trim().TrimEnd('/');
            // aceita o "endpoint S3" inteiro no lugar da conta (https://<conta>.r2.cloudflarestorage.com)
            var m = Regex.Match(conta, @"([0-9a-f]{32})\.r2\.cloudflarestorage\.com", RegexOptions.IgnoreCase);
            if (m.Success) conta = m.Groups[1].Value;
            if (!Regex.IsMatch(chave, "^[0-9a-f]{32}$")) throw new ErroUsuario("o Access Key ID do R2 tem 32 letras e números (0–9 e a–f)");
            if (!Regex.IsMatch(segredo, "^[0-9a-f]{64}$")) throw new ErroUsuario("o Secret Access Key do R2 tem 64 letras e números (0–9 e a–f)");
            if (conta != "" && !Regex.IsMatch(conta, "^[0-9a-f]{32}$")) throw new ErroUsuario("o ID da conta da Cloudflare tem 32 letras e números (ou cole o endpoint S3 inteiro)");
            if (bucket != "" && !Regex.IsMatch(bucket, "^[a-z0-9][a-z0-9-]{1,61}[a-z0-9]$")) throw new ErroUsuario("nome do bucket inválido (letras minúsculas, números e hífen)");
            if (publico != "" && !Regex.IsMatch(publico, @"^https://[^\s/]+$")) throw new ErroUsuario("o endereço público começa com https:// (ex.: https://pub-….r2.dev)");
            var antes = new Dictionary<string, string>(C);
            C["chave"] = chave; C["segredo"] = segredo; C["conta"] = conta; C["bucket"] = bucket; C["publico"] = publico;
            var nome = "teste-conexao-" + Guid.NewGuid().ToString("N")[..8] + ".txt";
            try
            {
                await Pedir(HttpMethod.Put, nome, new ByteArrayContent(Encoding.UTF8.GetBytes("Clara Mídias — teste de conexão")), "text/plain");
                var r = await http.GetAsync(Publico + "/" + nome);
                if (!r.IsSuccessStatusCode) throw new ErroUsuario("as chaves funcionaram, mas o endereço público não mostrou o arquivo (" + (int)r.StatusCode + ") — confira o acesso público (r2.dev) do bucket");
                await Pedir(HttpMethod.Delete, nome);
            }
            catch
            {
                lock (trava) cfg = antes;
                throw;
            }
            Guardar();
            Registro.Info("R2: chaves guardadas e conferidas (bucket " + Bucket + ")");
        }

        public static void Tirar()
        {
            foreach (var k in new[] { "chave", "segredo" }) C.Remove(k);
            Guardar();
            Registro.Info("R2: chaves retiradas");
        }

        // sobe o vídeo e devolve o endereço público (o nome é fixo por publicação: uma nova tentativa sobrescreve)
        public static async Task<string> Enviar(string arquivo, string nome)
        {
            await LimparVelhos();
            using var fs = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.Read);
            var conteudo = new StreamContent(fs);
            conteudo.Headers.ContentLength = fs.Length;
            await Pedir(HttpMethod.Put, nome, conteudo, "video/mp4");
            Pendente(nome, true);
            Registro.Info($"R2: {nome} enviado ({fs.Length / 1048576.0:0.0} MB)");
            return Publico + "/" + Uri.EscapeDataString(nome);
        }

        public static async Task Apagar(string nome)
        {
            try { await Pedir(HttpMethod.Delete, nome); Pendente(nome, false); Registro.Info("R2: " + nome + " apagado"); }
            catch (Exception e) { Registro.Info("R2: não apagou " + nome + " agora (" + e.Message + "); tenta de novo depois"); }
        }

        // arquivos que ficaram para trás (programa fechou no meio): apaga os com mais de 24 h
        static async Task LimparVelhos()
        {
            foreach (var (n, quando) in Pendentes().Where(x => DateTime.UtcNow - x.quando > TimeSpan.FromHours(24)).ToList())
                await Apagar(n);
        }
        static List<(string nome, DateTime quando)> Pendentes()
        {
            try { return JsonSerializer.Deserialize<Dictionary<string, DateTime>>(G("pendentes") == "" ? "{}" : G("pendentes")).Select(kv => (kv.Key, kv.Value)).ToList(); }
            catch { return new List<(string, DateTime)>(); }
        }
        static void Pendente(string nome, bool tem)
        {
            lock (trava)
            {
                var d = Pendentes().ToDictionary(x => x.nome, x => x.quando);
                if (tem) d[nome] = DateTime.UtcNow; else d.Remove(nome);
                C["pendentes"] = JsonSerializer.Serialize(d);
            }
            Guardar();
        }

        // ------------------------------------------------------------------ S3 (assinatura AWS v4, região "auto")
        static async Task Pedir(HttpMethod metodo, string nome, HttpContent conteudo = null, string tipo = null)
        {
            if (!Configurado) throw new ErroUsuario("o R2 não está configurado (aba Conexões)");
            var host = Conta + ".r2.cloudflarestorage.com";
            var caminho = "/" + Bucket + "/" + string.Join("/", nome.Split('/').Select(Uri.EscapeDataString));
            var agora = DateTime.UtcNow;
            var data = agora.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            var amz = agora.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
            const string carga = "UNSIGNED-PAYLOAD";
            var canonico = $"{metodo.Method}\n{caminho}\n\nhost:{host}\nx-amz-content-sha256:{carga}\nx-amz-date:{amz}\n\nhost;x-amz-content-sha256;x-amz-date\n{carga}";
            var escopo = $"{data}/auto/s3/aws4_request";
            var paraAssinar = $"AWS4-HMAC-SHA256\n{amz}\n{escopo}\n{Hex(SHA256.HashData(Encoding.UTF8.GetBytes(canonico)))}";
            var k = Hmac(Encoding.UTF8.GetBytes("AWS4" + G("segredo")), data);
            k = Hmac(k, "auto"); k = Hmac(k, "s3"); k = Hmac(k, "aws4_request");
            var assinatura = Hex(Hmac(k, paraAssinar));
            var req = new HttpRequestMessage(metodo, "https://" + host + caminho);
            req.Headers.TryAddWithoutValidation("x-amz-content-sha256", carga);
            req.Headers.TryAddWithoutValidation("x-amz-date", amz);
            req.Headers.TryAddWithoutValidation("Authorization", $"AWS4-HMAC-SHA256 Credential={G("chave")}/{escopo}, SignedHeaders=host;x-amz-content-sha256;x-amz-date, Signature={assinatura}");
            if (conteudo != null)
            {
                req.Content = conteudo;
                if (tipo != null) req.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(tipo);
            }
            var r = await http.SendAsync(req);
            if (r.IsSuccessStatusCode || (metodo == HttpMethod.Delete && (int)r.StatusCode == 404)) return;
            var texto = await r.Content.ReadAsStringAsync();
            var codigo = Regex.Match(texto, "<Code>([^<]+)</Code>").Groups[1].Value;
            throw new ErroUsuario((int)r.StatusCode switch
            {
                401 or 403 => "o R2 recusou as chaves (" + (codigo == "" ? (int)r.StatusCode + "" : codigo) + ") — confira o Access Key ID, o Secret e se o token tem Object Read & Write neste bucket",
                404 => "o R2 não achou o bucket " + Bucket + (codigo == "" ? "" : " (" + codigo + ")"),
                _ => "o R2 respondeu " + (int)r.StatusCode + (codigo == "" ? "" : " (" + codigo + ")"),
            });
        }
        static byte[] Hmac(byte[] chave, string texto) { using var h = new HMACSHA256(chave); return h.ComputeHash(Encoding.UTF8.GetBytes(texto)); }
        static string Hex(byte[] b) => Convert.ToHexString(b).ToLowerInvariant();
    }
}
