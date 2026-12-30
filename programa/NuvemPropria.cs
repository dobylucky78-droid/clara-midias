// (1.0.0) Acesso próprio do Clara Mídias à nuvem da paróquia (Google Drive, escopo drive.file), para os computadores da
// Pascom (modo Cliente) que não têm a Secretaria nem o MiguelAngelus ligados. É a MESMA conta Google da paróquia e o MESMO
// ID do cliente do Google dos outros programas da série (por isso enxerga a pasta "MiguelAngelus" que eles criaram).
// O ID do cliente vem do Cast deste computador, do YouTube do próprio Clara Mídias ou do arquivo JSON do Google Cloud.
// Guardado em drive.dat, cifrado para o usuário do Windows (nunca vai para a nuvem, o backup ou o repositório).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace ClaraMidias
{
    static class NuvemPropria
    {
        const string Escopo = "https://www.googleapis.com/auth/drive.file";
        static string Arquivo => Path.Combine(Program.PastaDados, "drive.dat");
        static readonly byte[] Entropia = Encoding.UTF8.GetBytes("ClaraMidias-Drive");
        static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };

        static Dictionary<string, string> Ler()
        {
            try
            {
                if (!File.Exists(Arquivo)) return null;
                return JsonSerializer.Deserialize<Dictionary<string, string>>(ProtectedData.Unprotect(File.ReadAllBytes(Arquivo), Entropia, DataProtectionScope.CurrentUser));
            }
            catch (Exception e) { Registro.Info("drive.dat ilegível (outro computador ou outra conta do Windows?): " + e.Message); return null; }
        }
        static void Gravar(Dictionary<string, string> d) =>
            File.WriteAllBytes(Arquivo, ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(d), Entropia, DataProtectionScope.CurrentUser));

        public static (string cliente, string segredo, string refresh)? Credencial()
        {
            var d = Ler();
            if (d == null || string.IsNullOrEmpty(d.GetValueOrDefault("refresh")) || string.IsNullOrEmpty(d.GetValueOrDefault("cliente"))) return null;
            return (d["cliente"], d.GetValueOrDefault("segredo") ?? "", d["refresh"]);
        }
        public static bool Conectado => Credencial() != null;
        public static string Conta => Ler()?.GetValueOrDefault("conta") ?? "";

        // de onde vem o ID do cliente: o que a pessoa escolheu (arquivo JSON), senão o do Cast, senão o do YouTube do Clara Mídias
        static (string id, string seg)? cliente;
        public static void DefinirCliente(string textoJson)
        {
            JsonNode raiz; try { raiz = JsonNode.Parse(textoJson); } catch { throw new ErroUsuario("este arquivo não é um JSON do Google Cloud"); }
            var inst = raiz?["installed"] ?? raiz?["web"] ?? raiz;
            var id = (string)inst?["client_id"] ?? "";
            if (!id.EndsWith(".apps.googleusercontent.com")) throw new ErroUsuario("este arquivo não é um ID do cliente OAuth do Google (\"App para computador\")");
            cliente = (id, (string)inst?["client_secret"] ?? "");
        }
        static (string id, string seg)? ClienteDisponivel()
        {
            if (cliente != null) return cliente;
            // (30/12/2026) conta que não é a principal: o projeto do Google Cloud DELA (o do YouTube desta conta), nunca o do Cast
            // (que é o da paróquia)
            if (!Program.ContaPrincipal)
            {
                var ytc = YouTube.ClienteAtual;
                return ytc.id != null && ytc.id.EndsWith(".apps.googleusercontent.com") ? ytc : null;
            }
            try
            {
                var arq = Path.Combine(YouTube.PastaCast, "youtube.dat");
                if (File.Exists(arq))
                {
                    var d = JsonSerializer.Deserialize<Dictionary<string, string>>(ProtectedData.Unprotect(File.ReadAllBytes(arq), null, DataProtectionScope.CurrentUser));
                    var id = d.GetValueOrDefault("cliente", "");
                    if (id.EndsWith(".apps.googleusercontent.com")) return (id, d.GetValueOrDefault("segredo", ""));
                }
            }
            catch { }
            var yt = YouTube.ClienteAtual;
            if (yt.id != null && yt.id.EndsWith(".apps.googleusercontent.com")) return yt;
            return null;
        }
        public static bool TemCliente => ClienteDisponivel() != null;

        static CancellationTokenSource pendente;
        static string B64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        public static async Task Conectar()
        {
            var cl = ClienteDisponivel() ?? throw new ErroUsuario("escolha primeiro o arquivo JSON do Google Cloud (o mesmo ID do cliente do MiguelAngelus)");
            var cancelar = new CancellationTokenSource();
            Interlocked.Exchange(ref pendente, cancelar)?.Cancel();
            var ouvinte = new TcpListener(IPAddress.Loopback, 0); ouvinte.Start();
            try
            {
                var retorno = $"http://127.0.0.1:{((IPEndPoint)ouvinte.LocalEndpoint).Port}/";
                var verificador = B64Url(RandomNumberGenerator.GetBytes(32));
                var desafio = B64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verificador)));
                var estado = Guid.NewGuid().ToString("N");
                var url = "https://accounts.google.com/o/oauth2/v2/auth?response_type=code&access_type=offline&prompt=consent%20select_account" +
                          "&client_id=" + Uri.EscapeDataString(cl.id) + "&redirect_uri=" + Uri.EscapeDataString(retorno) +
                          "&scope=" + Uri.EscapeDataString(Escopo + " email") + "&code_challenge=" + desafio + "&code_challenge_method=S256&state=" + estado;
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                var volta = await RetornoGoogle.Esperar(ouvinte, estado, RetornoGoogle.Pagina(Program.ContaPrincipal ? "&#10004; Clara M&iacute;dias ligado &agrave; nuvem da par&oacute;quia." : "&#10004; Clara M&iacute;dias ligado ao Google Drive desta conta.", "Pode fechar esta aba e voltar ao programa."), cancelar.Token);
                if (volta == null) throw new ErroUsuario(RetornoGoogle.AvisoTempo);
                if (volta.Codigo == null) throw new ErroUsuario("o Google recusou: " + volta.Erro);
                var r = await http.PostAsync("https://oauth2.googleapis.com/token", new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["code"] = volta.Codigo, ["client_id"] = cl.id, ["client_secret"] = cl.seg ?? "",
                    ["redirect_uri"] = retorno, ["grant_type"] = "authorization_code", ["code_verifier"] = verificador,
                }));
                var txt = await r.Content.ReadAsStringAsync();
                if (!r.IsSuccessStatusCode) throw new ErroUsuario("Google: " + txt);
                var tok = JsonNode.Parse(txt);
                var refresh = (string)tok["refresh_token"] ?? "";
                if (refresh == "") throw new ErroUsuario("o Google não devolveu o acesso permanente (tente de novo)");
                if (!((string)tok["scope"] ?? "").Contains("drive.file")) throw new ErroUsuario("na tela do Google, deixe marcada a permissão do Google Drive e conecte de novo");
                // o e-mail da conta, só para mostrar qual conta está ligada
                var conta = "";
                try
                {
                    using var req = new HttpRequestMessage(HttpMethod.Get, "https://www.googleapis.com/oauth2/v3/userinfo");
                    req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", (string)tok["access_token"]);
                    var u = JsonNode.Parse(await (await http.SendAsync(req)).Content.ReadAsStringAsync());
                    conta = (string)u?["email"] ?? "";
                }
                catch { }
                Gravar(new Dictionary<string, string> { ["cliente"] = cl.id, ["segredo"] = cl.seg ?? "", ["refresh"] = refresh, ["conta"] = conta });
                Registro.Info("nuvem da paróquia ligada" + (conta != "" ? " (" + conta + ")" : ""));
            }
            finally { ouvinte.Stop(); Interlocked.CompareExchange(ref pendente, null, cancelar); }
        }

        // (30/12/2026) token do Drive SÓ com o acesso desta conta (drive.dat da pasta dela) — nunca o da Secretaria/MiguelAngelus.
        // Usado pela vitrine das contas que não são a principal.
        public static async Task<string> Token()
        {
            var cr = Credencial() ?? throw new ErroUsuario("esta conta ainda não está ligada a um Google Drive (🔌 Conexões › 📱 Nas redes do site)");
            var r = await http.PostAsync("https://oauth2.googleapis.com/token", new FormUrlEncodedContent(new Dictionary<string, string>
            { ["client_id"] = cr.cliente, ["client_secret"] = cr.segredo, ["refresh_token"] = cr.refresh, ["grant_type"] = "refresh_token" }));
            var t = await r.Content.ReadAsStringAsync();
            if (!r.IsSuccessStatusCode) throw new ErroUsuario(t.Contains("invalid_grant") ? "o acesso desta conta ao Google Drive venceu: ligue de novo (🔌 Conexões › 📱 Nas redes do site)" : "Google: o acesso ao Drive não foi renovado");
            return (string)JsonNode.Parse(t)["access_token"];
        }

        public static void Desconectar()
        {
            try { File.Delete(Arquivo); } catch { }
            Registro.Info("nuvem da paróquia desligada");
        }
    }
}
