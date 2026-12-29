// (0.1.9) Fila de publicação: os posts preparados no Assistente vão para as redes.
// Facebook e YouTube: o Clara Mídias envia o vídeo na hora de agendar e a própria rede publica na data marcada
// (pode desligar o computador). Instagram: a rede não aceita agendamento por programa, então o vídeo fica
// "aguardando" e o Clara Mídias publica na hora marcada — o computador precisa estar ligado e o programa aberto
// (pode ficar minimizado na bandeja). A fila fica em publicacoes.json, nos dados do programa.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ClaraMidias
{
    sealed class EstadoRede
    {
        public string Estado { get; set; } = "na fila";   // na fila · enviando · agendado · aguardando · publicando · publicado · atrasado · erro · cancelado
        public string Id { get; set; }                     // id do post/vídeo na rede
        public string Link { get; set; }
        public string Erro { get; set; }
        public DateTime? Em { get; set; }                  // quando mudou de estado
        public int Tentativas { get; set; }
        public string Extra { get; set; }                  // ex.: id do contêiner do Instagram; "capa" = falta pôr a capa no YouTube
        public string Aviso { get; set; }                  // algo que não impediu a publicação (ex.: a capa não entrou)
        public DateTime? Depois { get; set; }              // (1.1.0) não tentar antes disso (cota do YouTube acabou: tenta no dia seguinte)
    }

    sealed class Publicacao
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
        public DateTime Criado { get; set; } = DateTime.Now;
        public string Corte { get; set; }                  // caminho do vídeo
        public string Capa { get; set; }                   // caminho da capa (jpg), se houver
        public int? CapaMs { get; set; }                   // quadro do vídeo usado na capa (o Instagram só aceita escolher um quadro)
        public string Nome { get; set; }
        public string Titulo { get; set; }                 // título do YouTube (e do Reel do Facebook)
        public string DescYt { get; set; }
        public string Legenda { get; set; }                // Instagram e Facebook
        public string Tags { get; set; }                   // YouTube, separadas por vírgula
        public DateTime Quando { get; set; }               // hora marcada (local)
        public string Lote { get; set; }
        public bool ParaCriancas { get; set; }             // (23/12/2026) 🧸 vídeo da área Infantil: YouTube "feito para crianças"
        public string Infantil { get; set; }               // id do pedido do Clara Studio (Studio/Infantil na nuvem)
        public Dictionary<string, EstadoRede> Redes { get; set; } = new();
        // (26/12/2026) 👥 perfis no Instagram (sem o @): na legenda, marcados no vídeo (só perfil público) e colaboradores (até 3, a pessoa aceita o convite)
        public List<string> Mencoes { get; set; }
        public List<string> MarcarIg { get; set; }
        public List<string> Colaboradores { get; set; }
        // (1.1.0) vídeo longo do YouTube (aba 🎬 Vídeos): Tipo = "video"; para os cortes fica vazio
        public string Tipo { get; set; }
        public string Privacidade { get; set; }            // public · unlisted · private (public com data futura = agendado)
        public string Playlist { get; set; }               // nome ou id; se o nome não existir no canal, a playlist é criada
        public string Legendas { get; set; }               // arquivo .srt/.vtt (opcional)
        public string Idioma { get; set; }                 // ex.: pt-BR
        public string Categoria { get; set; }              // id da categoria do YouTube (27 = Educação; 22 = Pessoas e blogs)
        public bool Sintetico { get; set; }                // voz ou imagem feita por IA (aviso "conteúdo alterado ou sintético" do YouTube)
    }

    static class Publicador
    {
        static readonly JsonSerializerOptions js = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
        static string Arquivo => Path.Combine(Program.PastaDados, "publicacoes.json");
        static readonly object trava = new object();
        static readonly SemaphoreSlim rodando = new SemaphoreSlim(1, 1);
        static List<Publicacao> fila;
        public static Action<string, string> Notificar;    // (título, texto) — balão do Windows
        public static Action Mudou;                        // a tela redesenha a fila
        public static bool Simular => Environment.GetEnvironmentVariable("MIDIAS_PUBLICAR_SIMULAR") == "1";

        // margens: o Facebook e o YouTube só aceitam agendar com alguma antecedência; perto disso, publica na hora
        static readonly TimeSpan MinAgendarFb = TimeSpan.FromMinutes(15), MinAgendarYt = TimeSpan.FromMinutes(15);
        static readonly TimeSpan AtrasoMaximoIg = TimeSpan.FromHours(3);   // passou disso (computador desligado), pergunta antes

        static List<Publicacao> F
        {
            get
            {
                lock (trava)
                {
                    if (fila != null) return fila;
                    try { fila = File.Exists(Arquivo) ? JsonSerializer.Deserialize<List<Publicacao>>(File.ReadAllText(Arquivo), js) ?? new() : new(); }
                    catch (Exception e) { Registro.Erro("ler a fila de publicação", e); fila = new(); }
                    // o que ficou "enviando"/"publicando" quando o programa fechou volta para tentar de novo
                    foreach (var p in fila) foreach (var r in p.Redes.Values)
                        if (r.Estado is "enviando") r.Estado = "na fila";
                        else if (r.Estado is "publicando") r.Estado = "aguardando";
                    return fila;
                }
            }
        }
        static void Guardar()
        {
            lock (trava)
            {
                var tmp = Arquivo + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(F, js));
                File.Move(tmp, Arquivo, true);
            }
            try { Mudou?.Invoke(); } catch { }
        }
        static void Marcar(Publicacao p, string rede, string estado, string erro = null)
        {
            var r = p.Redes[rede]; r.Estado = estado; r.Erro = erro; r.Em = DateTime.Now; Guardar();
        }

        public static List<Publicacao> Lista() { lock (trava) return F.OrderBy(p => p.Quando).ToList(); }

        // algum post do Instagram depende deste computador ligado (e do programa aberto)
        public static bool TemAguardando => Lista().Any(p => p.Redes.TryGetValue("instagram", out var r) && r.Estado is "na fila" or "aguardando" or "publicando");
        public static DateTime? ProximoAguardando => Lista().Where(p => p.Redes.TryGetValue("instagram", out var r) && r.Estado is "na fila" or "aguardando").Select(p => (DateTime?)p.Quando).Min();

        public static Publicacao Adicionar(Publicacao p, IEnumerable<string> redes)
        {
            if (string.IsNullOrEmpty(p.Corte) || !File.Exists(p.Corte)) throw new ErroUsuario(p.Tipo == "video" ? "o vídeo não está mais na pasta: " + Path.GetFileName(p.Corte) : "o vídeo do corte não está mais na pasta");
            if (p.Tipo == "video" && redes.Any(r => r != "youtube")) throw new ErroUsuario("vídeo longo vai só para o YouTube");
            if (p.Legendas != null && !File.Exists(p.Legendas)) p.Legendas = null;
            var lista = redes.Where(r => r is "facebook" or "instagram" or "youtube").Distinct().ToList();
            if (lista.Count == 0) throw new ErroUsuario("escolha pelo menos uma rede");
            if (!Simular)
            {
                if ((lista.Contains("facebook") || lista.Contains("instagram")) && !Meta.Conectado) throw new ErroUsuario("conecte o Facebook/Instagram na aba Conexões");
                if (lista.Contains("instagram") && !Meta.TemInstagram) throw new ErroUsuario("a Página conectada não tem Instagram ligado");
                if (lista.Contains("youtube") && !YouTube.Conectado) throw new ErroUsuario("conecte o YouTube na aba Conexões");
            }
            if (p.Capa != null && !File.Exists(p.Capa)) p.Capa = null;
            foreach (var r in lista) p.Redes[r] = new EstadoRede { Em = DateTime.Now };
            lock (trava) F.Add(p);
            Guardar();
            Registro.Info($"publicação na fila: {p.Nome} para {string.Join(", ", lista)} em {p.Quando:dd/MM HH:mm}");
            _ = Processar();
            return p;
        }

        public static async Task Cancelar(string id, string rede)
        {
            var p = Lista().FirstOrDefault(x => x.Id == id) ?? throw new ErroUsuario("publicação não encontrada");
            if (!p.Redes.TryGetValue(rede, out var r)) return;
            if (r.Estado is "publicado") throw new ErroUsuario("já foi publicado — para tirar do ar, apague pela própria rede");
            if (r.Estado is "enviando" or "publicando") throw new ErroUsuario("está sendo enviado agora — espere terminar");
            if (r.Estado == "agendado" && r.Id != null && !Simular)
            {
                // tira o agendamento da rede (o vídeo ainda não saiu)
                if (rede == "facebook") await Meta.ApagarVideo(r.Id);
                else if (rede == "youtube") await YouTube.ApagarVideo(r.Id);
            }
            Marcar(p, rede, "cancelado");
            Registro.Info($"publicação cancelada: {p.Nome} ({rede})");
        }

        // (1.0.6) pedido de 26/12/2026: mudar a hora de um post que ainda não saiu. YouTube e Facebook mudam na própria
        // rede (o vídeo já está lá esperando); o Instagram sai daqui, então basta a hora nova. Devolve os avisos (rede que não aceitou).
        public static async Task<string> MudarHora(string id, DateTime nova)
        {
            var p = Lista().FirstOrDefault(x => x.Id == id) ?? throw new ErroUsuario("publicação não encontrada");
            if (nova - DateTime.Now < TimeSpan.FromMinutes(20)) throw new ErroUsuario("escolha uma hora pelo menos 20 minutos à frente (o YouTube e o Facebook pedem antecedência)");
            if (p.Redes.Values.Any(r => r.Estado is "enviando" or "publicando")) throw new ErroUsuario("está sendo enviado agora — espere terminar");
            if (!p.Redes.Values.Any(r => r.Estado is "na fila" or "agendado" or "aguardando" or "atrasado")) throw new ErroUsuario("este post já saiu (ou foi cancelado) em todas as redes");
            var avisos = new List<string>();
            foreach (var (rede, r) in p.Redes)
            {
                if (r.Estado != "agendado" || r.Id == null || Simular) continue;
                try
                {
                    if (rede == "youtube") await YouTube.MudarHora(r.Id, nova);
                    else if (rede == "facebook") await Meta.MudarHora(r.Id, nova);
                }
                catch (Exception e)
                {
                    if (e is not ErroUsuario) Registro.Erro($"mudar a hora {p.Nome} ({rede})", e);
                    avisos.Add($"{NomeRede(rede)}: não aceitou a hora nova ({e.Message}) — continua para {p.Quando:dd/MM HH:mm}");
                }
            }
            if (avisos.Count == p.Redes.Values.Count(r => r.Estado == "agendado") && avisos.Count > 0 && !p.Redes.Values.Any(r => r.Estado is "na fila" or "aguardando" or "atrasado"))
                throw new ErroUsuario(string.Join(" · ", avisos));
            var antes = p.Quando;
            lock (trava) { p.Quando = nova; foreach (var r in p.Redes.Values) if (r.Estado == "atrasado") { r.Estado = "aguardando"; r.Erro = null; } }
            Guardar();
            Registro.Info($"publicação {p.Nome}: hora mudada de {antes:dd/MM HH:mm} para {nova:dd/MM HH:mm}" + (avisos.Count > 0 ? " — " + string.Join(" · ", avisos) : ""));
            return avisos.Count > 0 ? string.Join("\n", avisos) : null;
        }

        public static void Remover(string id)
        {
            lock (trava)
            {
                var p = F.FirstOrDefault(x => x.Id == id); if (p == null) return;
                if (p.Redes.Values.Any(r => r.Estado is "agendado" or "aguardando" or "na fila" or "enviando" or "publicando"))
                    throw new ErroUsuario("cancele antes os envios que ainda vão sair");
                F.Remove(p);
            }
            Guardar();
        }

        // tentar de novo (erro) ou publicar agora (Instagram atrasado/aguardando)
        // (1.1.1) 🖼 Reenviar a capa no YouTube (ex.: depois de verificar o canal por telefone)
        public static async Task ReenviarCapa(string id)
        {
            var p = Lista().FirstOrDefault(x => x.Id == id) ?? throw new ErroUsuario("publicação não encontrada");
            if (!p.Redes.TryGetValue("youtube", out var r) || r.Id == null || r.Estado is not ("agendado" or "publicado")) throw new ErroUsuario("este vídeo ainda não está no YouTube");
            if (string.IsNullOrEmpty(p.Capa) || !File.Exists(p.Capa)) throw new ErroUsuario("a imagem da capa não foi encontrada no computador");
            if (!Simular && !await YouTube.DefinirCapa(r.Id, p.Capa)) throw new ErroUsuario("o YouTube ainda está processando o vídeo — tente de novo daqui a pouco");
            r.Aviso = null; r.Extra = null;
            Guardar();
            Registro.Info($"capa reenviada: {p.Nome}");
        }

        public static void Agora(string id, string rede)
        {
            var p = Lista().FirstOrDefault(x => x.Id == id) ?? throw new ErroUsuario("publicação não encontrada");
            if (!p.Redes.TryGetValue(rede, out var r)) return;
            if (r.Estado is "publicado" or "cancelado" or "enviando" or "publicando" or "agendado") return;
            if (rede == "instagram") { r.Estado = "aguardando"; forcar.Add(p.Id); }   // publica já, mesmo antes da hora ou atrasado
            else if (r.Estado == "erro") r.Estado = "na fila";
            r.Erro = null;
            Guardar();
            _ = Processar();
        }
        static readonly HashSet<string> forcar = new();

        // chamado pelo relógio (a cada 30 s) e depois de mudanças
        public static async Task Processar()
        {
            if (!await rodando.WaitAsync(0)) return;
            try
            {
                foreach (var p in Lista())
                    foreach (var (rede, r) in p.Redes.ToList())
                    {
                        try { await Passo(p, rede, r); }
                        catch (ErroCota e)
                        {
                            // (1.1.0) a cota do dia acabou: volta para a fila e tenta amanhã cedo (a cota do YouTube vira à meia-noite do Pacífico)
                            var amanha = DateTime.Today.AddDays(DateTime.Now.Hour < 5 ? 0 : 1).AddHours(5).AddMinutes(15);
                            r.Estado = "na fila"; r.Erro = e.Message; r.Depois = amanha; r.Em = DateTime.Now; Guardar();
                            Registro.Info($"publicar {p.Nome} ({rede}): {e.Message} — tenta de novo em {amanha:dd/MM HH:mm}");
                            if (!cotaAvisada) { cotaAvisada = true; Notificar?.Invoke("Clara Mídias — YouTube", e.Message); }
                        }
                        catch (Exception e)
                        {
                            r.Tentativas++;
                            var msg = e is ErroUsuario ? e.Message : "algo deu errado: " + e.Message;
                            if (e is not ErroUsuario) Registro.Erro($"publicar {p.Nome} ({rede})", e);
                            else Registro.Info($"publicar {p.Nome} ({rede}): {msg}");
                            Marcar(p, rede, "erro", msg);
                            Notificar?.Invoke("Clara Mídias — não deu para publicar", $"{NomeRede(rede)}: {p.Titulo ?? p.Nome} — {msg}");
                        }
                    }
            }
            finally { rodando.Release(); }
        }

        static bool cotaAvisada;
        static string NomeRede(string r) => r switch { "facebook" => "Facebook", "instagram" => "Instagram", "youtube" => "YouTube", _ => r };

        static async Task Passo(Publicacao p, string rede, EstadoRede r)
        {
            var agora = DateTime.Now;
            switch (rede, r.Estado)
            {
                case ("facebook", "na fila"):
                    {
                        Marcar(p, rede, "enviando");
                        var agendar = p.Quando - agora >= MinAgendarFb;
                        var (id, link, aviso) = Simular ? Com(await Fingir("fb")) : await Meta.PublicarReelFacebook(p, agendar ? p.Quando : null);
                        r.Id = id; r.Link = link; r.Aviso = aviso;
                        Marcar(p, rede, agendar ? "agendado" : "publicado");
                        if (!agendar) Notificar?.Invoke("Clara Mídias — publicado", "Facebook: " + (p.Titulo ?? p.Nome));
                        break;
                    }
                case ("youtube", "na fila"):
                    {
                        if (r.Depois != null && agora < r.Depois) break;   // (1.1.0) esperando a cota do dia seguinte
                        // (1.1.0) vídeo longo: público sobe até 20 h antes (o YouTube publica na hora); não listado/privado sobe na hora marcada.
                        // Assim os envios se espalham pelos dias e respeitam o limite diário do canal.
                        var video = p.Tipo == "video";
                        var publico = !video || p.Privacidade is not ("unlisted" or "private");
                        if (video && agora < (publico ? p.Quando.AddHours(-20) : p.Quando)) break;
                        Marcar(p, rede, "enviando");
                        var agendar = publico && p.Quando - agora >= MinAgendarYt;
                        var (id, link) = Simular ? await Fingir("yt") : await YouTube.EnviarVideo(p, agendar ? p.Quando : null);
                        r.Id = id; r.Link = link; r.Depois = null; r.Erro = null; if (p.Capa != null) r.Extra = "capa";
                        cotaAvisada = false;
                        if (video)
                        {
                            var avisos = new List<string>();
                            if (!string.IsNullOrWhiteSpace(p.Playlist))
                                try { if (!Simular) await YouTube.AdicionarNaPlaylist(id, p.Playlist); }
                                catch (Exception e) { avisos.Add("a playlist não entrou: " + e.Message); Registro.Info($"playlist {p.Nome}: {e.Message}"); }
                            if (p.Legendas != null)
                                try { if (!Simular) await YouTube.EnviarLegendas(id, p.Legendas, p.Idioma); }
                                catch (Exception e) { avisos.Add("as legendas não entraram: " + e.Message); Registro.Info($"legendas {p.Nome}: {e.Message}"); }
                            if (avisos.Count > 0) r.Aviso = string.Join(" · ", avisos);
                        }
                        Marcar(p, rede, agendar ? "agendado" : "publicado");
                        if (!agendar) Notificar?.Invoke("Clara Mídias — publicado", "YouTube: " + (p.Titulo ?? p.Nome));
                        break;
                    }
                case ("instagram", "na fila"):
                    Marcar(p, rede, "aguardando");
                    break;
                case ("instagram", "aguardando"):
                    {
                        var forcado = forcar.Remove(p.Id);
                        if (agora < p.Quando && !forcado) break;
                        if (agora - p.Quando > AtrasoMaximoIg && !forcado)
                        {
                            Marcar(p, rede, "atrasado", $"o computador estava desligado (ou o programa fechado) na hora marcada, {p.Quando:dd/MM HH:mm}");
                            Notificar?.Invoke("Clara Mídias — post atrasado", $"Instagram: {p.Titulo ?? p.Nome} não saiu na hora marcada. Abra a fila para publicar agora ou cancelar.");
                            break;
                        }
                        Marcar(p, rede, "publicando");
                        var (id, link, aviso) = Simular ? Com(await Fingir("ig")) : await Meta.PublicarReelInstagram(p, r.Extra, extra => { r.Extra = extra; Guardar(); }, p.CapaMs);
                        r.Extra = null;
                        r.Id = id; r.Link = link; r.Aviso = aviso;
                        Marcar(p, rede, "publicado");
                        Notificar?.Invoke("Clara Mídias — publicado", "Instagram: " + (p.Titulo ?? p.Nome));
                        break;
                    }
                case ("youtube", "agendado" or "publicado") when r.Extra == "capa":
                    // a capa do YouTube só entra depois que o vídeo termina de ser processado
                    try
                    {
                        if (Simular || p.Capa == null || await YouTube.DefinirCapa(r.Id, p.Capa)) { r.Extra = null; Guardar(); }
                        else if (r.Em != null && agora - r.Em.Value > TimeSpan.FromHours(6)) { r.Extra = null; r.Aviso = "a capa não entrou (o YouTube demorou para processar)"; Guardar(); }
                    }
                    catch (ErroUsuario e) { r.Extra = null; r.Aviso = "a capa não entrou: " + e.Message; Guardar(); }
                    if (r.Estado == "agendado" && agora > p.Quando.AddMinutes(5)) Marcar(p, rede, "publicado");
                    break;
                case (_, "agendado"):
                    // a rede publica sozinha; depois da hora, passa a "publicado"
                    if (agora > p.Quando.AddMinutes(5)) Marcar(p, rede, "publicado");
                    break;
            }
        }

        static (string, string, string) Com((string a, string b) x) => (x.a, x.b, null);
        static async Task<(string, string)> Fingir(string rede)
        {
            await Task.Delay(1500);
            if (Environment.GetEnvironmentVariable("MIDIAS_PUBLICAR_SIMULAR_ERRO") == rede) throw new ErroUsuario("erro simulado");
            var id = rede + "-" + Guid.NewGuid().ToString("N")[..8];
            return (id, "https://example.invalid/" + id);
        }

        // enquanto houver post do Instagram para as próximas 2 horas, pede ao Windows para não suspender
        // (chamar sempre da linha da janela: o pedido vale para a linha que o fez)
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint esFlags);
        const uint ES_CONTINUOUS = 0x80000000, ES_SYSTEM_REQUIRED = 0x00000001;
        static bool acordado;
        public static void ManterAcordado()
        {
            var prox = ProximoAguardando;
            var precisa = prox != null && prox.Value - DateTime.Now < TimeSpan.FromHours(2);
            if (precisa == acordado) return;
            acordado = precisa;
            try { SetThreadExecutionState(precisa ? ES_CONTINUOUS | ES_SYSTEM_REQUIRED : ES_CONTINUOUS); } catch { }
        }
    }
}
