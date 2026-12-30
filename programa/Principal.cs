// Janela principal: a tela é HTML (pasta web\) num WebView2, como nos outros programas da série.
// A tela pede {tipo, pid, ...}; o programa responde {tipo:"resp", pid, ok, dados, erro}. Andamento: {tipo:"andamento", texto}.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ClaraMidias
{
    sealed class Principal : Form
    {
        static readonly Color Fundo = Color.FromArgb(17, 20, 31);
        readonly WebView2 web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Fundo };
        static readonly JsonSerializerOptions js = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        bool coletando;
        CoreWebView2Environment ambiente;

        public Principal()
        {
            Text = "Clara Mídias " + Program.Versao + (Program.ContaPrincipal && Contas.Lista().Count == 1 ? "" : " — " + Contas.NomeDe(Program.ContaId)) + (Program.Demo ? " — demonstração" : "");
            BackColor = Fundo;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            ClientSize = new Size(1360, 880); MinimumSize = new Size(1000, 680);
            WindowState = FormWindowState.Maximized;
            Controls.Add(web);
            Modo.Carregar();   // (1.0.0) Master ou Cliente
            Dados.Carregar();
            Load += async (s, e) => await Iniciar();

            // (0.1.9) fila de publicação: relógio de 30 s; avisos; fechar com post do Instagram esperando → bandeja
            Publicador.Notificar = (t, x) => { if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(() => Notificar(t, x))); };
            Publicador.Mudou = () => { if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(() => Enviar(new { tipo = "fila" }))); };
            relogio.Tick += (s, e) =>
            {
                if (++ticks % 4 == 0) Rotina.ConferirFundos();   // (1.1.0) as outras contas continuam trabalhando no fundo
                if (Modo.Cliente) return;
                Publicador.ManterAcordado(); _ = Publicador.Processar();
                if (Program.ContaPrincipal && ticks % 10 == 1) _ = Infantil.Varrer();   // (23/12/2026) 🧸 pedidos do Studio a cada 5 min
            };
            relogio.Start();
            FormClosing += AoFechar;
        }

        readonly System.Windows.Forms.Timer relogio = new System.Windows.Forms.Timer { Interval = 30000 };
        int ticks;
        bool sairDeVez;

        void AoFechar(object s, FormClosingEventArgs e)
        {
            if (sairDeVez || e.CloseReason != CloseReason.UserClosing || Program.Demo || !Publicador.TemAguardando) return;
            var prox = Publicador.ProximoAguardando;
            var r = MessageBox.Show(this,
                "Há post do Instagram esperando a hora marcada" + (prox != null ? $" (o próximo: {prox:dd/MM 'às' HH:mm})" : "") + ".\n\n" +
                "O Instagram não aceita agendamento por programa: quem publica é o Clara Mídias, na hora.\n\n" +
                "Sim — continuar aberto, minimizado perto do relógio do Windows, e publicar na hora.\n" +
                "Não — fechar mesmo (o post fica atrasado até você abrir o programa de novo).",
                "Clara Mídias", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.No) return;
            e.Cancel = true;
            if (r == DialogResult.Yes) { CriarIcone(); Hide(); icone.ShowBalloonTip(6000, "Clara Mídias", "Continua aqui, perto do relógio, para publicar no Instagram na hora marcada.", ToolTipIcon.Info); }
        }

        void Mostrar() { Show(); if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Maximized; Activate(); }

        async Task Iniciar()
        {
            try
            {
                var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Program.PastaDados, "WebView2"),
                    new CoreWebView2EnvironmentOptions(Environment.GetEnvironmentVariable("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS")));
                ambiente = env;
                await web.EnsureCoreWebView2Async(env);
                var cw = web.CoreWebView2;
                cw.Settings.AreDefaultContextMenusEnabled = true;
                cw.Settings.IsZoomControlEnabled = true;
                cw.Settings.AreDevToolsEnabled = Environment.GetEnvironmentVariable("MIDIAS_DEVTOOLS") == "1";
                cw.SetVirtualHostNameToFolderMapping("midias.local", Path.Combine(Program.Pasta, "web"), CoreWebView2HostResourceAccessKind.Allow);
                // (0.1.8) vídeos dos cortes abertos no assistente de post (para montar a capa)
                cw.AddWebResourceRequestedFilter(Assistente.HostCortes + "*", CoreWebView2WebResourceContext.All);
                cw.WebResourceRequested += (s, e) => { var r = Assistente.Servir(e.Request, env); if (r != null) e.Response = r; };
                cw.NewWindowRequested += (s, e) => { e.Handled = true; Abrir(e.Uri); };
                cw.WebMessageReceived += async (s, e) => await Mensagem(e.WebMessageAsJson);
                cw.Navigate("https://midias.local/index.html");
            }
            catch (Exception e)
            {
                Registro.Erro("iniciar a tela", e);
                MessageBox.Show(this, "Não foi possível abrir a tela do Clara Mídias.\n\nVerifique se o \"Microsoft Edge WebView2\" está instalado.\n\n" + e.Message, "Clara Mídias", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        static void Abrir(string url)
        {
            if (url != null && (url.StartsWith("https://") || url.StartsWith("http://") || url.StartsWith("mailto:"))) try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }
        // aviso do Windows (balão na área de notificação); clicar nele traz o Clara Mídias para a frente
        NotifyIcon icone;
        void CriarIcone()
        {
            if (icone != null) return;
            icone = new NotifyIcon { Icon = Icon, Text = "Clara Mídias", Visible = true };
            icone.BalloonTipClicked += (s, e) => Mostrar();
            icone.DoubleClick += (s, e) => Mostrar();
            var menu = new ContextMenuStrip();
            menu.Items.Add("Abrir o Clara Mídias", null, (s, e) => Mostrar());
            menu.Items.Add("Sair", null, (s, e) => { Mostrar(); Close(); });
            icone.ContextMenuStrip = menu;
            FormClosed += (s, e) => { icone.Visible = false; icone.Dispose(); };
        }
        void Notificar(string titulo, string texto)
        {
            if (Program.Demo || string.IsNullOrWhiteSpace(texto)) return;
            CriarIcone();
            icone.ShowBalloonTip(8000, string.IsNullOrWhiteSpace(titulo) ? "Clara Mídias" : titulo, texto.Length > 240 ? texto[..240] + "…" : texto, ToolTipIcon.Info);
        }

        void Enviar(object o) { if (web.CoreWebView2 != null && !IsDisposed) web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(o, js)); }
        void Andamento(string t) { if (InvokeRequired) BeginInvoke(new Action(() => Enviar(new { tipo = "andamento", texto = t }))); else Enviar(new { tipo = "andamento", texto = t }); }

        async Task Mensagem(string json)
        {
            JsonNode m; try { m = JsonNode.Parse(json); } catch { return; }
            int pid = 0; try { pid = m["pid"]?.GetValue<int>() ?? 0; } catch { }
            var tipo = m["tipo"]?.GetValue<string>() ?? "";
            try { Enviar(new { tipo = "resp", pid, ok = true, dados = await Tratar(tipo, m) }); }
            catch (Exception e)
            {
                var msg = e is ErroUsuario ? e.Message
                        : e is System.Net.Http.HttpRequestException || e is TaskCanceledException ? "sem conexão com a internet (ou o serviço está fora do ar) — tente de novo"
                        : e is OperationCanceledException ? "o login anterior foi trocado por um novo"
                        : "algo deu errado: " + e.Message;
                if (!(e is ErroUsuario)) Registro.Erro(tipo, e);
                Enviar(new { tipo = "resp", pid, ok = false, erro = msg });
            }
        }

        static string S(JsonNode m, string k) => m[k]?.GetValue<string>() ?? "";

        object Estado() => new
        {
            versao = Program.Versao,
            demo = Program.Demo,
            // (1.1.0) contas separadas
            conta = new { id = Program.ContaId, nome = Contas.NomeDe(Program.ContaId), principal = Program.ContaPrincipal },
            contas = Contas.Lista().Select(c => new { id = c.Id, nome = c.Nome, principal = c.Id == Program.IdPrincipal, atual = c.Id == Program.ContaId,
                fundo = c.Id != Program.ContaId && Travas.Existe(Travas.Fundo(c.Id)), outraJanela = c.Id != Program.ContaId && Travas.Existe(Travas.Tela(c.Id)) }).ToList(),
            modo = Modo.Atual,   // (1.0.0) master | cliente | "" (ainda não escolhido)
            nuvem = new { fonte = Program.Demo ? null : Agenda.FonteDisponivel, propria = NuvemPropria.Conectado, conta = NuvemPropria.Conta, temCliente = NuvemPropria.TemCliente },
            pacote = Pacote.Estado(),
            vitrine = Vitrine.Info(),   // (30/12/2026) 📱 a lista das redes para o site (Clara Press)
            simular = Publicador.Simular,
            coletando,
            yt = new
            {
                temCliente = Program.Demo || YouTube.TemCliente,
                conectado = Program.Demo || YouTube.Conectado,
                conta = Program.Demo ? "Canal de demonstração" : YouTube.Conta,
                entrando = YouTube.Entrando,
                castDisponivel = YouTube.CastDisponivel,
                coletado = Dados.Yt?.Coletado,
            },
            meta = new
            {
                temSegredo = Meta.TemSegredo,
                conectado = Meta.Conectado,
                pagina = Meta.Pagina,
                instagram = Meta.Instagram,
                temInstagram = Meta.TemInstagram,
                configPublicar = Meta.ConfigPublicar != "",
                vence = Meta.VenceUsuario,
                paginas = Meta.PaginasDisponiveis().Select(p => new { id = p.id, nome = p.nome }).ToList(),
                fbColetado = Dados.Fb?.Coletado,
                igColetado = Dados.Ig?.Coletado,
            },
            tt = new   // (25/12/2026) TikTok
            {
                temApp = TikTok.TemApp,
                conectado = TikTok.Conectado,
                conta = TikTok.Conta,
                vence = TikTok.VenceRenovacao,
                retorno = TikTok.Retorno,
                coletado = Dados.Tt?.Coletado,
            },
            r2 = new { configurado = R2.Configurado, bucket = R2.Bucket, publico = R2.Publico },   // (1.0.6) vídeos longos do Instagram
            agenda = new
            {
                fonte = Program.Demo ? null : Agenda.FonteDisponivel,
                lida = Agenda.Atual?.Lida,
                eventos = Agenda.Atual?.Eventos.Count ?? 0,
            },
        };

        // (1.0.0) no modo Cliente nada fala com as redes: coleta, publicação, comentários e conexões ficam só no Master
        static readonly string[] SoMaster = { "metaSegredo", "metaConectar", "metaConfigPublicar", "metaEscolher", "metaColetar", "acompanhar", "comentariosLer",
            "publicarAgendar", "publicarCancelar", "publicarAgora", "publicarMudarHora", "publicarCapa", "storiesColetar", "ytUsarCast", "ytArquivoCliente", "ytConectar", "ytColetar", "retencao", "ttApp", "ttConectar", "ttColetar", "r2Definir", "r2Tirar",
            "videosAgendar", "ytPlaylists", "canalLer", "canalSalvar", "canalVideos", "canalPlCriar", "canalPlEditar", "canalPlApagar", "canalPlTirar", "canalSecaoCriar", "canalSecaoApagar" };

        async Task<object> Tratar(string tipo, JsonNode m)
        {
            if (Modo.Cliente && SoMaster.Contains(tipo)) throw new ErroUsuario("no modo Cliente isto fica com o computador Master (o que está ligado às redes)");
            switch (tipo)
            {
                // ---------------------------------------------------------------- (1.0.0) Master e Cliente
                case "modo": Modo.Definir(S(m, "modo")); return Estado();
                case "pacoteEnviar": await Pacote.Enviar(true); return Estado();
                case "pacoteReceber": { var mudou = await Pacote.Receber(); return new { mudou, estado = Estado() }; }
                case "nuvemArquivoCliente":
                    {
                        using var dlg = new OpenFileDialog { Title = "Arquivo do ID do cliente (JSON baixado do Google Cloud)", Filter = "JSON do Google Cloud (*.json)|*.json" };
                        if (dlg.ShowDialog(this) != DialogResult.OK) return Estado();
                        NuvemPropria.DefinirCliente(File.ReadAllText(dlg.FileName));
                        await NuvemPropria.Conectar(); Activate(); return Estado();
                    }
                case "nuvemConectar": await NuvemPropria.Conectar(); Activate(); return Estado();
                case "nuvemDesconectar": NuvemPropria.Desconectar(); return Estado();
                // (30/12/2026) 📱 manda a lista das redes para o Drive desta conta agora (o código da vitrine aparece na primeira vez)
                case "vitrineMandar": await Vitrine.Atualizar(true); return Estado();
                case "estado": return Estado();
                case "dados": return Dados.Yt;
                case "dadosMeta": return new { fb = Dados.Fb, ig = Dados.Ig, tt = Dados.Tt };
                case "curvaMeta": return Dados.CurvaMeta(S(m, "rede"), S(m, "id")).Select(p => new { t = p.t, v = p.views }).ToList();
                case "metaSegredo": Meta.DefinirSegredo(S(m, "segredo")); return Estado();
                case "metaConectar": await Meta.Conectar(this, ambiente); Activate(); return Estado();
                case "metaConfigPublicar": Meta.DefinirConfigPublicar(S(m, "id")); return Estado();
                case "metaEscolher": Meta.Escolher(S(m, "id")); return Estado();
                case "metaDesconectar": await Meta.Desconectar(); return Estado();
                case "r2Definir": await R2.Definir(S(m, "chave"), S(m, "segredo"), S(m, "conta"), S(m, "bucket"), S(m, "publico")); return Estado();
                case "r2Tirar": R2.Tirar(); return Estado();
                case "metaColetar":
                    {
                        if (coletando) throw new ErroUsuario("já está coletando — espere terminar");
                        coletando = true;
                        var avisos = new System.Collections.Generic.List<string>();
                        try
                        {
                            try { await Meta.ColetarFacebook(Andamento); } catch (ErroUsuario e) { avisos.Add("Facebook: " + e.Message); }
                            if (Meta.TemInstagram) try { await Meta.ColetarInstagram(Andamento); } catch (ErroUsuario e) { avisos.Add("Instagram: " + e.Message); }
                        }
                        finally { coletando = false; }
                        return new { fb = Dados.Fb, ig = Dados.Ig, avisos };
                    }
                case "ttApp": TikTok.DefinirApp(S(m, "chave"), S(m, "segredo")); return Estado();
                case "ttConectar": await TikTok.Conectar(this, ambiente); Activate(); return Estado();
                case "ttDesconectar": await TikTok.Desconectar(); return Estado();
                case "ttColetar":
                    {
                        if (coletando) throw new ErroUsuario("já está coletando — espere terminar");
                        coletando = true;
                        try { await TikTok.Coletar(Andamento); }
                        finally { coletando = false; }
                        return new { fb = Dados.Fb, ig = Dados.Ig, tt = Dados.Tt };
                    }
                case "curva": return Dados.Curva(S(m, "id")).Select(p => new { t = p.t, v = p.views }).ToList();
                case "abrir": Abrir(S(m, "url")); return null;
                case "retencao": return await YouTube.Retencao(S(m, "id"));
                case "stories": return Dados.Stories;
                case "marcos": return new { horas = Dados.HorasMarcos, youtube = Dados.Marcos("youtube"), facebook = Dados.Marcos("facebook"), instagram = Dados.Marcos("instagram"), tiktok = Dados.Marcos("tiktok") };
                case "acompanhar":
                    {
                        // de hora em hora: relê os posts das últimas 72 h e diz em que redes saiu publicação nova
                        if (coletando || Program.Demo) return new { relidos = 0, novos = new string[0] };
                        coletando = true;
                        try { var (relidos, novos) = await Rotina.Acompanhar(); return new { relidos, novos }; }
                        finally { coletando = false; }
                    }
                // metas do mês, alertas já vistos e avisos já mandados (preferencias.json, só neste computador)
                case "prefs":
                    {
                        var arq = Path.Combine(Program.PastaDados, "preferencias.json");
                        try { return File.Exists(arq) ? JsonNode.Parse(File.ReadAllText(arq)) : new JsonObject(); } catch { return new JsonObject(); }
                    }
                case "prefsSalvar":
                    {
                        var arq = Path.Combine(Program.PastaDados, "preferencias.json");
                        var p = m["prefs"]?.DeepClone() ?? new JsonObject();
                        File.WriteAllText(arq + ".novo", p.ToJsonString()); File.Move(arq + ".novo", arq, true);
                        return true;
                    }
                case "comentarios": return Comentarios.Atual;
                case "comentariosLer":
                    {
                        if (coletando) return Comentarios.Atual;
                        coletando = true;
                        try { return await Comentarios.Ler(Andamento); } finally { coletando = false; }
                    }
                case "assistenteAbrir":   // (0.1.7) cortes + transcrição para o assistente de post
                    return Assistente.Abrir(this);
                case "assistenteSalvarCapa": return Assistente.SalvarCapa(S(m, "arquivo"), S(m, "jpg"));
                case "assistenteMostrar": Assistente.Mostrar(S(m, "arquivo"), S(m, "alvo")); return true;
                case "assistenteSalvarLote": return Assistente.SalvarLote(S(m, "arquivo"), S(m, "nome"), S(m, "texto"), S(m, "json"));
                case "assistenteLerLote": return Assistente.LerLote(S(m, "arquivo"), S(m, "nome"));
                // ---------------------------------------------------------------- (0.1.9) fila de publicação
                case "publicacoes": return Publicador.Lista();
                case "publicarAgendar":
                    {
                        var corte = S(m, "corte");
                        if (!Assistente.EstaAberto(corte)) throw new ErroUsuario("abra o corte de novo no assistente");
                        if (!DateTime.TryParse(S(m, "quando"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var quando))
                            throw new ErroUsuario("data e hora inválidas");
                        var p = new Publicacao
                        {
                            Corte = corte, Capa = Assistente.CapaDe(corte), Nome = Path.GetFileNameWithoutExtension(corte),
                            Titulo = S(m, "titulo"), DescYt = S(m, "descYt"), Legenda = S(m, "legenda"), Tags = S(m, "tags"),
                            Quando = quando.Kind == DateTimeKind.Utc ? quando.ToLocalTime() : quando, Lote = S(m, "lote"),
                            CapaMs = m["capaMs"] is JsonNode cm ? (int?)cm.GetValue<double>() : null,
                        };
                        // (26/12/2026) 👥 perfis no Instagram
                        System.Collections.Generic.List<string> Us(string k) => Meta.Usuarios((m[k] as JsonArray ?? new JsonArray()).Select(x => (string)x));
                        p.Mencoes = Us("mencoes"); p.MarcarIg = Us("marcarIg"); p.Colaboradores = Us("colaboradores");
                        if (p.Colaboradores.Count > 3) throw new ErroUsuario("o Instagram aceita até 3 colaboradores por post");
                        var redes = (m["redes"]?.AsArray() ?? new JsonArray()).Select(x => (string)x).ToList();
                        return Publicador.Adicionar(p, redes);
                    }
                case "publicarCancelar": await Publicador.Cancelar(S(m, "id"), S(m, "rede")); return Publicador.Lista();
                case "publicarAgora": Publicador.Agora(S(m, "id"), S(m, "rede")); return Publicador.Lista();
                case "publicarRemover": Publicador.Remover(S(m, "id")); return Publicador.Lista();
                case "publicarCapa": await Publicador.ReenviarCapa(S(m, "id")); return Publicador.Lista();   // (1.1.1)
                case "publicarMudarHora":   // (1.0.6)
                    {
                        if (!DateTime.TryParse(S(m, "quando"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var q))
                            throw new ErroUsuario("data e hora inválidas");
                        var aviso = await Publicador.MudarHora(S(m, "id"), q.Kind == DateTimeKind.Utc ? q.ToLocalTime() : q);
                        return new { fila = Publicador.Lista(), aviso };
                    }

                case "assistenteLotes": return Assistente.ListaLotes();   // (0.1.9) lotes salvos, para consultar depois
                case "assistenteAbrirLote": return Assistente.AbrirLote(S(m, "json"));
                case "assistenteMostrarLote": Assistente.MostrarLote(S(m, "json")); return true;
                case "assistenteEsquecerLote": Assistente.EsquecerLote(S(m, "json")); return Assistente.ListaLotes();
                case "notificar": Notificar(S(m, "titulo"), S(m, "texto")); return true;
                case "agenda": return Agenda.Atual;
                case "agendaLer": return await Agenda.Ler();
                case "roteiros": return Agenda.Roteiros;                       // (0.1.10) 📺 Lives
                case "roteirosLer": return await Agenda.LerRoteiros();
                case "livesProntas": if (Modo.Cliente) return null; return await Lives.Salvar(m["lista"]);   // só o Master manda   // vai para a nuvem: o Cast importa
                case "storiesColetar":
                    {
                        if (coletando) return Dados.Stories;   // a coleta completa já lê os Stories
                        coletando = true;
                        try { await Meta.ColetarStories(); } finally { coletando = false; }
                        return Dados.Stories;
                    }
                case "imagens":
                    {
                        var urls = (m["urls"]?.AsArray() ?? new JsonArray()).Select(x => (string)x).ToList();
                        return await Relatorio.Imagens(urls, m["lado"]?.GetValue<int>() ?? 200);
                    }
                case "relatorioSalvar":
                    {
                        var caminho = await Relatorio.Salvar(this, ambiente, S(m, "html"), m["pdf"]?.GetValue<bool>() == true, S(m, "nome"));
                        if (caminho != null) { Registro.Info("relatório salvo: " + caminho); if (Environment.GetEnvironmentVariable("MIDIAS_RELATORIO_DIR") == null) try { Process.Start(new ProcessStartInfo(caminho) { UseShellExecute = true }); } catch { } }
                        return caminho;
                    }

                // ---------------------------------------------------------------- (1.1.0) contas separadas
                case "contaCriar": { var c = Contas.Criar(S(m, "nome")); Rotina.AbrirFundo(c.Id); return Estado(); }
                case "contaRenomear": Contas.Renomear(S(m, "id"), S(m, "nome")); Text = "Clara Mídias " + Program.Versao + " — " + Contas.NomeDe(Program.ContaId); return Estado();
                case "contaTirar": Contas.Tirar(S(m, "id")); return Estado();
                case "contaTrocar":
                    {
                        var id = S(m, "id");
                        if (id == Program.ContaId) return Estado();
                        if (Contas.Lista().All(c => c.Id != id)) throw new ErroUsuario("conta não encontrada");
                        if (Travas.Existe(Travas.Tela(id))) throw new ErroUsuario("esta conta já está aberta em outra janela do Clara Mídias");
                        // abre a outra conta numa janela nova e fecha esta; esta conta passa a trabalhar no fundo (a janela nova cuida disso)
                        Process.Start(new ProcessStartInfo(Environment.ProcessPath ?? Application.ExecutablePath) { Arguments = "--conta " + id, UseShellExecute = false });
                        Registro.Info("trocando para a conta " + Contas.NomeDe(id));
                        sairDeVez = true; BeginInvoke(new Action(Close));
                        return true;
                    }

                // ---------------------------------------------------------------- (1.1.0) 🎬 vídeos longos do YouTube
                case "ytPlaylists": return Program.Demo || YouTube.Conectado ? await YouTube.Playlists(m["reler"]?.GetValue<bool>() == true) : new System.Collections.Generic.List<YouTube.Playlist>();
                case "videosAbrir":
                    {
                        using var dlg = new OpenFileDialog { Title = "Vídeos para o YouTube", Filter = "Vídeos (*.mp4;*.mov;*.mkv;*.webm)|*.mp4;*.mov;*.mkv;*.webm", Multiselect = true };
                        if (dlg.ShowDialog(this) != DialogResult.OK) return new string[0];
                        return Videos.Descrever(dlg.FileNames);
                    }
                case "videosArquivo":
                    {
                        var leg = S(m, "tipo") == "legendas";
                        using var dlg = new OpenFileDialog { Title = leg ? "Legendas (.srt ou .vtt)" : "Capa (imagem JPG ou PNG, até 2 MB)", Filter = leg ? "Legendas (*.srt;*.vtt)|*.srt;*.vtt" : "Imagens (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png" };
                        return dlg.ShowDialog(this) == DialogResult.OK ? dlg.FileName : null;
                    }
                case "videosLote":
                    {
                        using var dlg = new OpenFileDialog { Title = "Lote de vídeos (arquivo .json preparado)", Filter = "Lote de vídeos (*.json)|*.json" };
                        if (dlg.ShowDialog(this) != DialogResult.OK) return null;
                        return Videos.LerLote(dlg.FileName);
                    }
                case "videosAgendar": return Videos.Agendar(m["itens"] as JsonArray ?? new JsonArray());
                case "videosCapa": return Videos.Miniatura(S(m, "arquivo"));

                // ---------------------------------------------------------------- (1.1.0) 🛠 manutenção do canal do YouTube
                case "canalLer": return await YouTube.LerCanal(Andamento);
                case "canalSalvar": await YouTube.SalvarCanal(S(m, "descricao"), S(m, "palavras"), S(m, "pais"), S(m, "idioma"), S(m, "trailer")); return true;
                case "canalVideos":
                    {
                        System.Collections.Generic.List<string> Lista(string k) => m[k] is JsonArray a ? a.Select(x => (string)x).ToList() : null;
                        string T(string k) => m[k] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
                        var mud = new YouTube.MudancaVideo
                        {
                            Titulo = T("titulo"), Descricao = T("descricao"), Categoria = T("categoria"), Idioma = T("idioma"), Privacidade = T("privacidade"),
                            Tags = Lista("tags"), TagsPor = Lista("tagsPor"), TagsTirar = Lista("tagsTirar"), TrocarDe = T("trocarDe"), TrocarPor = T("trocarPor"),
                            Rodape = T("rodape"), Playlist = T("playlist"),
                        };
                        return await YouTube.EditarVideos(Lista("ids") ?? new System.Collections.Generic.List<string>(), mud, Andamento);
                    }
                case "canalPlCriar": return await YouTube.CriarPlaylist(S(m, "titulo"), S(m, "descricao"), S(m, "privacidade"));
                case "canalPlEditar": await YouTube.EditarPlaylist(S(m, "id"), S(m, "titulo"), S(m, "descricao"), S(m, "privacidade")); return true;
                case "canalPlApagar": await YouTube.ApagarPlaylist(S(m, "id")); return true;
                case "canalPlTirar": await YouTube.TirarDaPlaylist(S(m, "item")); return true;
                case "canalSecaoCriar": await YouTube.CriarSecao(S(m, "playlist")); return true;
                case "canalSecaoApagar": await YouTube.ApagarSecao(S(m, "id")); return true;

                case "ytUsarCast": YouTube.UsarClienteDoCast(); return Estado();
                case "ytArquivoCliente":
                    {
                        using var dlg = new OpenFileDialog { Title = "Arquivo do ID do cliente (JSON baixado do Google Cloud)", Filter = "JSON do Google Cloud (*.json)|*.json" };
                        if (dlg.ShowDialog(this) != DialogResult.OK) return Estado();
                        YouTube.DefinirCliente(File.ReadAllText(dlg.FileName));
                        return Estado();
                    }
                case "ytConectar": await YouTube.Conectar(); Activate(); return Estado();
                case "ytDesconectar": await YouTube.Desconectar(); return Estado();
                case "ytColetar":
                    {
                        if (coletando) throw new ErroUsuario("já está coletando — espere terminar");
                        coletando = true;
                        try { await YouTube.Coletar(Andamento); }
                        finally { coletando = false; }
                        return Dados.Yt;
                    }

                // ---------------------------------------------------------------- atualização (versões novas no GitHub)
                case "atualizacao": return await Atualizacao.Verificar();
                case "atualizar":
                    {
                        if (coletando) throw new ErroUsuario("espere a coleta terminar para atualizar");
                        var url = S(m, "url");
                        var arq = await Atualizacao.BaixarEConferir(url, (feito, total) => { if (total > 0) Andamento($"baixando a versão nova… {feito * 100 / total}%"); });
                        Registro.Info("atualização: instalando " + Path.GetFileName(url));
                        Atualizacao.Instalar(arq);
                        if (!Atualizacao.Teste) { sairDeVez = true; BeginInvoke(new Action(Close)); }
                        return true;
                    }
            }
            throw new ErroUsuario("pedido desconhecido: " + tipo);
        }
    }
}
