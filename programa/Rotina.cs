// (1.1.0) O trabalho de cada conta: coleta das redes, acompanhamento dos posts recentes e a fila de publicação.
// A conta que está na tela faz isso pela própria tela (como sempre); as outras contas rodam aqui, "no fundo", num
// processo sem janela (ClaraMidias.exe --conta <id> --fundo). O processo do fundo:
//  - espera a tela da própria conta fechar (troca de conta) e sai se ela continuar aberta;
//  - para quando alguma tela abre esta conta (sinal "parar") ou quando não há mais nenhuma tela do Clara Mídias aberta
//    (fechar o programa continua parando tudo, como antes da 1.1.0).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ClaraMidias
{
    static class Rotina
    {
        // ---------------------------------------------------------------- tarefas comuns (tela e fundo)
        public static async Task<(int relidos, List<string> novos)> Acompanhar()
        {
            var novos = new List<string>(); int relidos = 0;
            if (Program.Demo) return (0, novos);
            if (YouTube.Conectado)
                try { var (n, novo) = await YouTube.AtualizarRecentes(); relidos += n; if (novo) novos.Add("youtube"); } catch (ErroUsuario e) { Registro.Info("acompanhar YouTube: " + e.Message); }
            if (Meta.Conectado)
                foreach (var rede in new[] { "facebook", "instagram" })
                {
                    if (rede == "instagram" && !Meta.TemInstagram) continue;
                    try { var (n, novo) = await Meta.AtualizarRecentes(rede); relidos += n; if (novo) novos.Add(rede); } catch (ErroUsuario e) { Registro.Info("acompanhar " + rede + ": " + e.Message); }
                }
            if (TikTok.Conectado) try { var (n, novo) = await TikTok.AtualizarRecentes(); relidos += n; if (novo) novos.Add("tiktok"); } catch (ErroUsuario e) { Registro.Info("acompanhar tiktok: " + e.Message); }
            Registro.Info($"acompanhamento: {relidos} publicações recentes relidas" + (novos.Count > 0 ? "; novas em " + string.Join(", ", novos) : ""));
            return (relidos, novos);
        }

        // a coleta completa (a mesma do botão ⟳ Coletar agora da tela)
        public static async Task ColetarTudo()
        {
            if (Program.Demo) return;
            async Task Tentar(string nome, Func<Task> f)
            {
                try { await f(); }
                catch (ErroUsuario e) { Registro.Info("coleta no fundo — " + nome + ": " + e.Message); }
                catch (Exception e) { Registro.Erro("coleta no fundo — " + nome, e); }
            }
            if (YouTube.Conectado) await Tentar("YouTube", () => YouTube.Coletar(null));
            if (Meta.Conectado)
            {
                await Tentar("Facebook", () => Meta.ColetarFacebook(null));
                if (Meta.TemInstagram) await Tentar("Instagram", () => Meta.ColetarInstagram(null));
            }
            if (TikTok.Conectado) await Tentar("TikTok", () => TikTok.Coletar(null));
            if (Program.ContaPrincipal && Agenda.FonteDisponivel != null) await Tentar("Agenda", () => Agenda.Ler());
            if (YouTube.Conectado || Meta.Conectado) await Tentar("Comentários", () => Comentarios.Ler(null));
            if (Program.ContaPrincipal) await Tentar("pacote", () => Pacote.Enviar());
            Registro.Info("coleta no fundo feita");
        }

        // ---------------------------------------------------------------- abrir e parar os processos do fundo
        static string Exe => Environment.ProcessPath ?? System.Windows.Forms.Application.ExecutablePath;

        public static void AbrirFundo(string conta)
        {
            if (Program.Demo || conta == Program.ContaId) return;
            if (Travas.Existe(Travas.Fundo(conta))) return;
            try { Process.Start(new ProcessStartInfo(Exe) { Arguments = "--conta " + conta + " --fundo", UseShellExecute = false }); }
            catch (Exception e) { Registro.Erro("abrir a conta " + conta + " no fundo", e); }
        }
        // ao abrir a tela: todas as outras contas passam a trabalhar no fundo (a que acabou de sair da tela também:
        // o processo novo espera a janela dela fechar)
        public static void AbrirFundoDasOutras()
        {
            foreach (var c in Contas.Lista()) AbrirFundo(c.Id);
        }
        // de tempos em tempos, a tela confere se alguma conta ficou sem ninguém (ex.: o fundo caiu)
        public static void ConferirFundos()
        {
            foreach (var c in Contas.Lista())
                if (c.Id != Program.ContaId && !Travas.Existe(Travas.Tela(c.Id))) AbrirFundo(c.Id);
        }

        public static void PararFundo(string conta)
        {
            if (!Travas.Existe(Travas.Fundo(conta))) return;
            try { using var ev = new EventWaitHandle(false, EventResetMode.ManualReset, Travas.Parar(conta)); ev.Set(); } catch { }
            // espera o processo do fundo largar a conta (no máximo 25 s; um envio pela metade recomeça depois)
            for (int i = 0; i < 50 && Travas.Existe(Travas.Fundo(conta)); i++) Thread.Sleep(500);
        }
        public static void PararFundoDesta() => PararFundo(Program.ContaId);

        static bool AlgumaTelaAberta() => Contas.Lista().Any(c => Travas.Existe(Travas.Tela(c.Id)));

        // ---------------------------------------------------------------- o processo do fundo
        public static void RodarNoFundo()
        {
            if (Program.Demo) return;
            var id = Program.ContaId;
            using var minha = new Mutex(true, Travas.Fundo(id), out var primeira);
            if (!primeira) return;   // esta conta já tem quem trabalhe no fundo
            // troca de conta: a janela desta conta ainda está fechando
            for (int i = 0; i < 60 && Travas.Existe(Travas.Tela(id)); i++) Thread.Sleep(500);
            if (Travas.Existe(Travas.Tela(id))) return;
            using var parar = new EventWaitHandle(false, EventResetMode.ManualReset, Travas.Parar(id));
            parar.Reset();

            Modo.Carregar();
            if (Modo.Cliente) return;   // Cliente não fala com as redes
            Dados.Carregar();
            Publicador.Notificar = (t, x) => Registro.Info("aviso: " + t + " — " + x);
            Registro.Info("conta " + Contas.NomeDe(id) + " trabalhando no fundo (coleta e fila de publicação)");

            Task publicando = Task.CompletedTask, coletando = Task.CompletedTask, acompanhando = Task.CompletedTask, infantil = Task.CompletedTask;
            DateTime Velha(DateTime? d) => d ?? DateTime.MinValue;
            var ultima = new[] { Velha(Dados.Yt?.Coletado), Velha(Dados.Fb?.Coletado), Velha(Dados.Tt?.Coletado) }.Max();
            var proxColeta = DateTime.Now - ultima > TimeSpan.FromHours(6) ? DateTime.Now.AddMinutes(2) : ultima.AddHours(6);
            var proxAcomp = DateTime.Now.AddMinutes(5);
            int voltas = 0;
            while (true)
            {
                if (!AlgumaTelaAberta()) { Registro.Info("nenhuma tela do Clara Mídias aberta: o fundo para"); break; }
                Publicador.ManterAcordado();
                if (publicando.IsCompleted) publicando = Task.Run(Publicador.Processar);
                if (Program.ContaPrincipal && voltas % 10 == 0 && infantil.IsCompleted) infantil = Task.Run(Infantil.Varrer);
                if (DateTime.Now >= proxColeta && coletando.IsCompleted && acompanhando.IsCompleted)
                { coletando = Task.Run(ColetarTudo); proxColeta = DateTime.Now.AddHours(6); proxAcomp = DateTime.Now.AddHours(1); }
                else if (DateTime.Now >= proxAcomp && coletando.IsCompleted && acompanhando.IsCompleted)
                { acompanhando = Task.Run(async () => { await Acompanhar(); }); proxAcomp = DateTime.Now.AddHours(1); }
                voltas++;
                if (parar.WaitOne(30_000)) { Registro.Info("a tela abriu esta conta: o fundo para"); break; }
            }
            // dá um tempo para o que está no meio terminar de gravar (um envio grande recomeça quando a tela abrir)
            try { Task.WaitAll(new[] { publicando, coletando, acompanhando, infantil }, TimeSpan.FromSeconds(15)); } catch { }
        }
    }
}
