using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SerpyraPC
{
    public partial class Principal
    {
        static readonly (string nome, string host)[] bibRegioes =
        {
            ("Brasil (São Paulo)", "ec2.sa-east-1.amazonaws.com"),
            ("EUA Leste (Virgínia)", "ec2.us-east-1.amazonaws.com"),
            ("EUA Oeste (Califórnia)", "ec2.us-west-1.amazonaws.com"),
            ("Europa (Irlanda)", "ec2.eu-west-1.amazonaws.com"),
            ("Ásia (Tóquio)", "ec2.ap-northeast-1.amazonaws.com"),
        };

        void TelaPingServidores()
        {
            var col = Pagina("Ping por servidor de jogo", "Latência até datacenters de cada região — uma prévia do ping que você teria nos servidores de lá.", "ping-servidores");

            if (!Licenca.Ativo)
            {
                var cx = new StackPanel();
                cx.Children.Add(T.Txt("Esta função é do SerpyraToolkit Pro", 16, T.Texto, FontWeights.Bold));
                var bb = T.Botao("Ver o Pro", "Lima", () => Abrir(TelaPro)); bb.Margin = new Thickness(0, 12, 0, 0); bb.HorizontalAlignment = HorizontalAlignment.Left;
                cx.Children.Add(bb); col.Children.Add(T.Cartao(cx)); return;
            }

            var box = new StackPanel();
            col.Children.Add(box);
            box.Children.Add(Carregando("Medindo as regiões…"));
            if (modoFotos) return;

            Dispatcher.InvokeAsync(async () =>
            {
                var res = new List<(string nome, double media, double jitter, int perda)>();
                foreach (var r in bibRegioes)
                {
                    var m = await Task.Run(() => MedirTcp(r.host, 8));
                    res.Add((r.nome, m.media, m.jitter, m.perda));
                }
                if (pilha.Count == 0 || pilha[pilha.Count - 1] != (Action)TelaPingServidores) return;
                box.Children.Clear();
                foreach (var r in res)
                {
                    var cor = double.IsNaN(r.media) ? T.Vermelho : r.media <= 60 ? T.Verde : r.media <= 120 ? T.Amarelo : T.Vermelho;
                    var texto = double.IsNaN(r.media)
                        ? r.nome + ": sem resposta"
                        : r.nome + ": " + (int)r.media + " ms · oscilação " + (int)r.jitter + " ms · perda " + r.perda + "%";
                    var t = T.Txt(texto, 15, cor); t.Margin = new Thickness(0, 0, 0, 8); box.Children.Add(t);
                }
                var bons = res.Where(r => !double.IsNaN(r.media)).OrderBy(r => r.media).ToList();
                if (bons.Count == 0) { box.Children.Add(T.Txt("Não consegui medir agora. Confira a internet e tente de novo.", 14, T.Amarelo)); return; }
                box.Children.Add(T.Secao("Sua melhor região"));
                box.Children.Add(T.Txt(bons[0].nome + " — " + (int)bons[0].media + " ms", 16, T.Verde, FontWeights.Bold));
                var dica = T.Txt("Nos jogos, escolha os servidores dessa região para o menor atraso." + (bons.Count > 1 ? " A mais distante foi " + bons.Last().nome + " (" + (int)bons.Last().media + " ms)." : ""), 13.5, T.Texto2);
                dica.TextWrapping = TextWrapping.Wrap; dica.Margin = new Thickness(0, 6, 0, 0); box.Children.Add(dica);
                var rb = T.Botao("Medir de novo", "Linha", () => Abrir(TelaPingServidores)); rb.Margin = new Thickness(0, 14, 0, 0); rb.HorizontalAlignment = HorizontalAlignment.Left;
                box.Children.Add(rb);
            });
        }

        static (double media, double jitter, int perda) MedirTcp(string host, int n)
        {
            var t = new List<double>();
            for (int i = 0; i <= n; i++) // i=0 e descartado (aquece DNS)
            {
                try
                {
                    using (var c = new TcpClient())
                    {
                        var sw = Stopwatch.StartNew();
                        if (c.ConnectAsync(host, 443).Wait(2000) && c.Connected)
                        {
                            var ms = sw.Elapsed.TotalMilliseconds;
                            if (i > 0) t.Add(ms);
                        }
                    }
                }
                catch { }
            }
            if (t.Count == 0) return (double.NaN, 0, 100);
            double j = 0; for (int i = 1; i < t.Count; i++) j += Math.Abs(t[i] - t[i - 1]); if (t.Count > 1) j /= (t.Count - 1);
            return (t.Average(), j, (n - t.Count) * 100 / n);
        }
    }
}
