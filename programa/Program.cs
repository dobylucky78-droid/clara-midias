// Clara Mídias — início, pastas, contas e registro de erros.
// (1.1.0) Contas separadas (pedido de 29/12/2026): a conta principal (a da paróquia) continua na pasta de sempre; as outras
// (ex.: o canal da série MiguelAngelus) ficam em contas\<id>\, cada uma com os seus acessos, números, fila e ajustes.
// A tela mostra uma conta de cada vez; as outras continuam trabalhando "no fundo" (coleta e fila de publicação), cada uma
// num processo sem janela (ClaraMidias.exe --conta <id> --fundo), que só vive enquanto alguma tela do Clara Mídias estiver aberta.
// Só a conta principal usa a nuvem da paróquia (agenda da Secretaria, pacote para a Pascom, Lives, Infantil, vitrine do site).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Windows.Forms;

namespace ClaraMidias
{
    class ErroUsuario : Exception { public ErroUsuario(string m) : base(m) { } }
    // (1.1.0) cota do dia da API do YouTube (ou limite de envios do canal): espera o dia seguinte, não é erro do post
    class ErroCota : ErroUsuario { public ErroCota(string m) : base(m) { } }

    sealed class Conta
    {
        public string Id { get; set; } = "";
        public string Nome { get; set; } = "";
        public DateTime Criada { get; set; } = DateTime.Now;
    }

    static class Program
    {
        public static readonly string Pasta = AppDomain.CurrentDomain.BaseDirectory;
        // pasta da conta principal (e onde fica a lista de contas)
        public static readonly string PastaBase = Environment.GetEnvironmentVariable("MIDIAS_DADOS") is string d && d != "" ? d   // só para testes
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClaraMidias");
        public const string IdPrincipal = "principal";
        public static string ContaId { get; private set; } = IdPrincipal;
        public static bool ContaPrincipal => ContaId == IdPrincipal;
        public static string PastaDados { get; private set; } = PastaBase;
        public static bool Fundo { get; private set; }   // processo sem janela, de uma conta que não está na tela
        public static readonly string Versao = typeof(Program).Assembly.GetName().Version.ToString(3);
        public static readonly bool Demo = Environment.GetEnvironmentVariable("MIDIAS_DEMO") == "1";

        public static string PastaDaConta(string id) => id == IdPrincipal ? PastaBase : Path.Combine(PastaBase, "contas", id);

        [STAThread]
        static void Main(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--conta" && i + 1 < args.Length) ContaId = Contas.IdValido(args[++i]) ? args[i] : IdPrincipal;
                else if (args[i] == "--fundo") Fundo = true;
            }
            if (ContaId != IdPrincipal && Contas.Lista().All(c => c.Id != ContaId)) ContaId = IdPrincipal;   // conta que saiu da lista
            PastaDados = PastaDaConta(ContaId);
            Directory.CreateDirectory(PastaDados);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Registro.Erro("não tratado", e.ExceptionObject as Exception);

            if (Fundo) { Rotina.RodarNoFundo(); return; }

            // uma tela por conta; se a desta conta já está aberta, não abre outra
            using var tela = new Mutex(true, Travas.Tela(ContaId), out var primeira);
            if (!primeira)
            {
                MessageBox.Show("O Clara Mídias desta conta (" + Contas.NomeDe(ContaId) + ") já está aberto.\n\nProcure a janela na barra de tarefas ou perto do relógio do Windows.",
                    "Clara Mídias", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            Registro.Info("Clara Mídias " + Versao + " abriu" + (Demo ? " (demonstração)" : "") + (ContaPrincipal ? "" : " — conta " + Contas.NomeDe(ContaId)));
            Rotina.PararFundoDesta();          // esta conta estava trabalhando no fundo: a tela assume
            Rotina.AbrirFundoDasOutras();      // e as outras contas continuam trabalhando sem janela
            Application.ThreadException += (s, e) => Registro.Erro("tela", e.Exception);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Principal());
            GC.KeepAlive(tela);
        }
    }

    // nomes das travas do Windows (iguais em todos os processos do mesmo usuário e da mesma pasta de dados)
    static class Travas
    {
        static readonly string Base = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Program.PastaBase.ToLowerInvariant())))[..12];
        public static string Tela(string conta) => @"Local\ClaraMidias-" + Base + "-tela-" + conta;
        public static string Fundo(string conta) => @"Local\ClaraMidias-" + Base + "-fundo-" + conta;
        public static string Parar(string conta) => @"Local\ClaraMidias-" + Base + "-parar-" + conta;
        public static bool Existe(string nome) { if (Mutex.TryOpenExisting(nome, out var m)) { m.Dispose(); return true; } return false; }
    }

    // a lista de contas fica em contas.json, na pasta da conta principal
    static class Contas
    {
        static string Arq => Path.Combine(Program.PastaBase, "contas.json");
        static readonly JsonSerializerOptions js = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

        public static bool IdValido(string id) => !string.IsNullOrEmpty(id) && id.Length <= 40 && id.All(ch => ch is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');

        // a principal vem sempre primeiro (o nome dela pode ser trocado; o padrão é "Paróquia")
        public static List<Conta> Lista()
        {
            List<Conta> l = null;
            try { if (File.Exists(Arq)) l = JsonSerializer.Deserialize<List<Conta>>(File.ReadAllText(Arq), js); } catch { }
            l ??= new List<Conta>();
            l = l.Where(c => c != null && IdValido(c.Id)).GroupBy(c => c.Id).Select(g => g.First()).ToList();
            var p = l.FirstOrDefault(c => c.Id == Program.IdPrincipal);
            if (p == null) { p = new Conta { Id = Program.IdPrincipal, Nome = "Paróquia" }; l.Insert(0, p); }
            else { l.Remove(p); l.Insert(0, p); }
            if (string.IsNullOrWhiteSpace(p.Nome)) p.Nome = "Paróquia";
            return l;
        }
        static void Guardar(List<Conta> l)
        {
            Directory.CreateDirectory(Program.PastaBase);
            File.WriteAllText(Arq + ".novo", JsonSerializer.Serialize(l, js)); File.Move(Arq + ".novo", Arq, true);
        }
        public static string NomeDe(string id) => Lista().FirstOrDefault(c => c.Id == id)?.Nome ?? id;

        static string Limpo(string nome)
        {
            nome = (nome ?? "").Replace("<", "").Replace(">", "").Trim();
            if (nome.Length == 0) throw new ErroUsuario("escreva o nome da conta");
            if (nome.Length > 40) nome = nome[..40];
            return nome;
        }

        public static Conta Criar(string nome)
        {
            nome = Limpo(nome);
            var l = Lista();
            if (l.Any(c => string.Equals(c.Nome, nome, StringComparison.CurrentCultureIgnoreCase))) throw new ErroUsuario("já existe uma conta com esse nome");
            if (l.Count >= 8) throw new ErroUsuario("o Clara Mídias aceita até 8 contas");
            var semAc = new string(nome.Normalize(NormalizationForm.FormD).Where(ch => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray()).ToLowerInvariant();
            var id = new string(semAc.Select(ch => ch is >= 'a' and <= 'z' or >= '0' and <= '9' ? ch : '-').ToArray()).Trim('-');
            while (id.Contains("--")) id = id.Replace("--", "-");
            if (id.Length > 24) id = id[..24].Trim('-');
            if (id == "" || id == Program.IdPrincipal) id = "conta";
            var b = id; for (int n = 2; l.Any(c => c.Id == id) || Directory.Exists(Program.PastaDaConta(id)); n++) id = b + "-" + n;
            var c = new Conta { Id = id, Nome = nome };
            l.Add(c); Guardar(l);
            Directory.CreateDirectory(Program.PastaDaConta(id));
            // a conta nova não é da paróquia: já começa como Master (é ela que se liga às próprias redes)
            File.WriteAllText(Path.Combine(Program.PastaDaConta(id), "modo.txt"), "master");
            Registro.Info("conta nova: " + nome + " (" + id + ")");
            return c;
        }

        public static void Renomear(string id, string nome)
        {
            nome = Limpo(nome);
            var l = Lista();
            var c = l.FirstOrDefault(x => x.Id == id) ?? throw new ErroUsuario("conta não encontrada");
            if (l.Any(x => x.Id != id && string.Equals(x.Nome, nome, StringComparison.CurrentCultureIgnoreCase))) throw new ErroUsuario("já existe uma conta com esse nome");
            c.Nome = nome; Guardar(l);
        }

        // tira da lista e manda a pasta da conta para a Lixeira do Windows (dá para recuperar de lá)
        public static void Tirar(string id)
        {
            if (id == Program.IdPrincipal) throw new ErroUsuario("a conta principal não pode ser tirada");
            if (id == Program.ContaId) throw new ErroUsuario("troque para outra conta antes de tirar esta");
            var l = Lista();
            var c = l.FirstOrDefault(x => x.Id == id) ?? throw new ErroUsuario("conta não encontrada");
            Rotina.PararFundo(id);
            if (Travas.Existe(Travas.Tela(id))) throw new ErroUsuario("esta conta está aberta em outra janela do Clara Mídias — feche lá primeiro");
            l.Remove(c); Guardar(l);
            var pasta = Program.PastaDaConta(id);
            if (Directory.Exists(pasta))
                try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(pasta, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
                catch (Exception e) { Registro.Erro("mandar a pasta da conta para a Lixeira", e); }
            Registro.Info("conta tirada: " + c.Nome + " (" + id + "; pasta na Lixeira)");
        }
    }

    static class Registro
    {
        static readonly object trava = new object();
        static string Arquivo => Path.Combine(Program.PastaDados, "registro.txt");
        static void Escrever(string s)
        {
            lock (trava)
            {
                try
                {
                    var fi = new FileInfo(Arquivo);
                    if (fi.Exists && fi.Length > 2_000_000) File.Move(Arquivo, Arquivo + ".antigo", true);
                    File.AppendAllText(Arquivo, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + (Program.Fundo ? "[fundo] " : "") + s + Environment.NewLine, Encoding.UTF8);
                }
                catch { }
            }
        }
        public static void Info(string s) => Escrever(s);
        public static void Erro(string onde, Exception e) => Escrever("ERRO " + onde + ": " + e);
    }
}
