// Relatório: a tela monta o HTML (auto-contido); aqui baixamos as miniaturas (viram data: URI, pequenas),
// salvamos o .html e, para PDF, imprimimos esse mesmo HTML numa janela WebView2 escondida (PrintToPdf).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ClaraMidias
{
    static class Relatorio
    {
        static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };

        // url → "data:image/jpeg;base64,..." (reduzida para no máximo `lado` px); as que falharem ficam de fora
        public static async Task<Dictionary<string, string>> Imagens(IEnumerable<string> urls, int lado)
        {
            var saida = new Dictionary<string, string>();
            var trava = new SemaphoreSlim(6);
            var tarefas = urls.Where(u => !string.IsNullOrEmpty(u) && u.StartsWith("https://")).Distinct().Take(300).Select(async u =>
            {
                await trava.WaitAsync();
                try
                {
                    var bytes = await http.GetByteArrayAsync(u);
                    using var ms = new MemoryStream(bytes);
                    using var img = Image.FromStream(ms);
                    var f = Math.Min(1.0, (double)lado / Math.Max(img.Width, img.Height));
                    int w = Math.Max(1, (int)(img.Width * f)), h = Math.Max(1, (int)(img.Height * f));
                    using var bmp = new Bitmap(w, h);
                    using (var g = Graphics.FromImage(bmp)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.Clear(Color.White); g.DrawImage(img, 0, 0, w, h); }
                    using var outMs = new MemoryStream();
                    var enc = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
                    var p = new EncoderParameters(1); p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 78L);
                    bmp.Save(outMs, enc, p);
                    lock (saida) saida[u] = "data:image/jpeg;base64," + Convert.ToBase64String(outMs.ToArray());
                }
                catch { }
                finally { trava.Release(); }
            });
            await Task.WhenAll(tarefas);
            return saida;
        }

        public static async Task<string> Salvar(Form dono, CoreWebView2Environment ambiente, string html, bool pdf, string nome)
        {
            using var dlg = new SaveFileDialog
            {
                Title = pdf ? "Salvar o relatório em PDF" : "Salvar o relatório (página HTML)",
                Filter = pdf ? "PDF (*.pdf)|*.pdf" : "Página HTML (*.html)|*.html",
                FileName = nome + (pdf ? ".pdf" : ".html"),
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            };
            var teste = Environment.GetEnvironmentVariable("MIDIAS_RELATORIO_DIR");   // testes: salva direto, sem perguntar
            string destino;
            if (!string.IsNullOrEmpty(teste)) destino = Path.Combine(teste, dlg.FileName);
            else { if (dlg.ShowDialog(dono) != DialogResult.OK) return null; destino = dlg.FileName; }
            if (!pdf) { File.WriteAllText(destino, html, new UTF8Encoding(false)); return destino; }

            var tmp = Path.Combine(Program.PastaDados, "relatorio-temp.html");
            File.WriteAllText(tmp, html, new UTF8Encoding(false));
            var f = new Form { ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), Size = new Size(1000, 1400), Opacity = 0 };
            var wv = new WebView2 { Dock = DockStyle.Fill };
            f.Controls.Add(wv);
            try
            {
                f.Show(dono);
                await wv.EnsureCoreWebView2Async(ambiente);
                var pronto = new TaskCompletionSource<bool>();
                wv.CoreWebView2.NavigationCompleted += (s, e) => pronto.TrySetResult(e.IsSuccess);
                wv.CoreWebView2.Navigate(new Uri(tmp).AbsoluteUri);
                if (!await pronto.Task) throw new ErroUsuario("não deu para preparar o PDF");
                await Task.Delay(400);   // imagens embutidas e fontes
                var cfg = ambiente.CreatePrintSettings();
                cfg.ShouldPrintBackgrounds = true;
                cfg.ShouldPrintHeaderAndFooter = false;
                cfg.MarginTop = cfg.MarginBottom = 0.45; cfg.MarginLeft = cfg.MarginRight = 0.4;
                cfg.PageWidth = 8.27; cfg.PageHeight = 11.69;   // A4
                cfg.Orientation = CoreWebView2PrintOrientation.Portrait;
                if (!await wv.CoreWebView2.PrintToPdfAsync(destino, cfg)) throw new ErroUsuario("o PDF não foi gerado (o arquivo está aberto em outro programa?)");
                return destino;
            }
            finally
            {
                f.Close(); f.Dispose();
                try { File.Delete(tmp); } catch { }
            }
        }
    }
}
