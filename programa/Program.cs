// Clara Mídias — início, pastas e registro de erros.
using System;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ClaraMidias
{
    class ErroUsuario : Exception { public ErroUsuario(string m) : base(m) { } }

    static class Program
    {
        public static readonly string Pasta = AppDomain.CurrentDomain.BaseDirectory;
        public static readonly string PastaDados = Environment.GetEnvironmentVariable("MIDIAS_DADOS") is string d && d != "" ? d   // só para testes
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClaraMidias");
        public static readonly string Versao = typeof(Program).Assembly.GetName().Version.ToString(3);
        public static readonly bool Demo = Environment.GetEnvironmentVariable("MIDIAS_DEMO") == "1";

        [STAThread]
        static void Main()
        {
            Directory.CreateDirectory(PastaDados);
            Registro.Info("Clara Mídias " + Versao + " abriu" + (Demo ? " (demonstração)" : ""));
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Registro.Erro("não tratado", e.ExceptionObject as Exception);
            Application.ThreadException += (s, e) => Registro.Erro("tela", e.Exception);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Principal());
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
                    File.AppendAllText(Arquivo, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + s + Environment.NewLine, Encoding.UTF8);
                }
                catch { }
            }
        }
        public static void Info(string s) => Escrever(s);
        public static void Erro(string onde, Exception e) => Escrever("ERRO " + onde + ": " + e);
    }
}
