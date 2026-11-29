using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SerpyraPC
{
    // Biblioteca: catalogo que o dono publica pelo painel (capa + link). O PC so lista e
    // abre o link no navegador. Conteudo e de responsabilidade do dono.
    public partial class Principal
    {
        Dictionary<string, object> bibCache;
        string bibErro = "";
        string bibFiltro = "";
        string bibBusca = "";
        readonly Dictionary<string, BitmapImage> bibCapas = new Dictionary<string, BitmapImage>();

        void TelaBiblioteca()
        {
            var col = Pagina("Biblioteca", "Jogos e arquivos para baixar", "biblioteca");

            if (bibCache == null)
            {
                col.Children.Add(Carregando("Carregando a biblioteca…"));
                if (!modoFotos) Dispatcher.InvokeAsync(async () =>
                {
                    var r = await Servidor.Chamar("GET", "/biblioteca");
                    if (r.Ok) { bibCache = r.Dados; bibErro = ""; }
                    else { bibCache = new Dictionary<string, object>(); bibErro = r.Erro; }
                    if (pilha.Count > 0 && pilha[pilha.Count - 1] == (Action)TelaBiblioteca) TelaBiblioteca();
                });
                return;
            }

            var itens = Ponte.L(bibCache, "itens") ?? new List<Dictionary<string, object>>();
            if (itens.Count == 0)
            {
                var cx = new StackPanel();
                cx.Children.Add(T.Txt(bibErro.Length > 0 ? bibErro : "Ainda não tem nada aqui. Volte mais tarde.", 15, T.Texto2));
                var at = T.Botao("Atualizar", "Linha", () => { bibCache = null; TelaBiblioteca(); });
                at.Margin = new Thickness(0, 12, 0, 0); at.HorizontalAlignment = HorizontalAlignment.Left;
                cx.Children.Add(at);
                col.Children.Add(T.Cartao(cx));
                return;
            }

            var cats = new List<string>();
            if (bibCache.TryGetValue("categorias", out var cv) && cv is System.Collections.IEnumerable en)
                foreach (var x in en) { var s = Convert.ToString(x); if (!string.IsNullOrEmpty(s)) cats.Add(s); }

            var busca = new TextBox { Margin = new Thickness(0, 0, 0, 12), Text = bibBusca };
            T.AutomationProperties(busca, "Buscar jogo");
            col.Children.Add(busca);

            var comItens = cats.Where(c => itens.Any(it => Ponte.S(it, "categoria") == c)).ToList();
            var temOutros = itens.Any(it => { var c = Ponte.S(it, "categoria"); return c.Length == 0 || !cats.Contains(c); });
            if (comItens.Count > 0)
            {
                var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
                chips.Children.Add(ChipFiltro("Tudo", ""));
                foreach (var c in comItens) chips.Children.Add(ChipFiltro(c, c));
                if (temOutros) chips.Children.Add(ChipFiltro("Outros", "__outros__"));
                col.Children.Add(chips);
            }

            var grade = new StackPanel();
            col.Children.Add(grade);
            void desenhar()
            {
                grade.Children.Clear();
                var q = bibBusca.Trim().ToLowerInvariant();
                IEnumerable<Dictionary<string, object>> porCat =
                    bibFiltro.Length == 0 ? itens :
                    bibFiltro == "__outros__" ? itens.Where(it => { var c = Ponte.S(it, "categoria"); return c.Length == 0 || !cats.Contains(c); }) :
                    itens.Where(it => Ponte.S(it, "categoria") == bibFiltro);
                var lista = (q.Length == 0 ? porCat : porCat.Where(it =>
                    Ponte.S(it, "titulo").ToLowerInvariant().Contains(q) ||
                    Ponte.S(it, "descricao").ToLowerInvariant().Contains(q) ||
                    Ponte.S(it, "categoria").ToLowerInvariant().Contains(q))).ToList();
                if (lista.Count == 0) grade.Children.Add(T.Txt(q.Length == 0 ? "Nada nesta categoria ainda." : "Nenhum jogo com esse nome.", 14, T.Texto3));
                foreach (var it in lista) grade.Children.Add(CartaoBiblioteca(it));
            }
            busca.TextChanged += (s, e) => { bibBusca = busca.Text; desenhar(); };
            desenhar();
        }

        Border ChipFiltro(string texto, string valor)
        {
            var sel = bibFiltro == valor;
            var b = new Border
            {
                Background = T.B(sel ? T.Verde : T.Surface),
                BorderBrush = T.B(sel ? T.Verde : T.Outline),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(50),
                Padding = new Thickness(16, 8, 16, 8),
                Margin = new Thickness(0, 0, 8, 8),
                Cursor = Cursors.Hand,
                Child = T.Txt(texto, 13.5, sel ? T.Bg : T.Texto2, sel ? FontWeights.Bold : FontWeights.SemiBold)
            };
            b.MouseLeftButtonUp += (s, e) => { bibFiltro = valor; TelaBiblioteca(); };
            return b;
        }

        Border CartaoBiblioteca(Dictionary<string, object> it)
        {
            var card = new StackPanel();
            var row = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 0) };

            var capa = Ponte.S(it, "capa");
            if (capa.Length == 0)
            {
                var ph = new Border { Width = 92, Height = 122, CornerRadius = new CornerRadius(12), Background = T.B(T.Surface2), Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Top };
                DockPanel.SetDock(ph, Dock.Left); row.Children.Add(ph);
            }
            else
            {
                var img = new Image { Width = 92, Height = 122, Stretch = Stretch.UniformToFill, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Top };
                img.Clip = new RectangleGeometry(new Rect(0, 0, 92, 122), 12, 12);
                CarregarCapa(img, capa);
                DockPanel.SetDock(img, Dock.Left); row.Children.Add(img);
            }

            var t = new StackPanel();
            t.Children.Add(T.Txt(Ponte.S(it, "titulo"), 17, T.Texto, FontWeights.Bold));
            var meta = string.Join("   ·   ", new[] { Ponte.S(it, "categoria"), Ponte.S(it, "tamanho"), Ponte.S(it, "versao").Length > 0 ? "v" + Ponte.S(it, "versao") : "" }.Where(x => x.Length > 0));
            if (meta.Length > 0) { var m = T.Txt(meta, 12.5, T.Texto3); m.Margin = new Thickness(0, 4, 0, 0); t.Children.Add(m); }
            var desc = Ponte.S(it, "descricao");
            if (desc.Length > 0) { var d = T.Txt(desc, 13.5, T.Texto2); d.Margin = new Thickness(0, 7, 0, 0); d.TextWrapping = TextWrapping.Wrap; t.Children.Add(d); }
            row.Children.Add(t);
            card.Children.Add(row);

            var partes = Ponte.L(it, "partes") ?? new List<Dictionary<string, object>>();
            if (partes.Count == 0) { var u = Ponte.S(it, "link"); if (u.Length > 0) partes.Add(new Dictionary<string, object> { ["nome"] = "", ["url"] = u }); }
            if (partes.Count <= 1)
            {
                var url = partes.Count > 0 ? Ponte.S(partes[0], "url") : "";
                var bb = T.Botao("Baixar", "Lima", () => AbrirUrl(url));
                bb.Margin = new Thickness(0, 12, 0, 0); bb.HorizontalAlignment = HorizontalAlignment.Stretch;
                card.Children.Add(bb);
            }
            else
            {
                for (int i = 0; i < partes.Count; i++)
                {
                    var url = Ponte.S(partes[i], "url"); var nome = Ponte.S(partes[i], "nome");
                    var rot = nome.Length > 0 ? "Baixar · " + nome : "Baixar parte " + (i + 1);
                    var bb = T.Botao(rot, i == 0 ? "Lima" : "Linha", () => AbrirUrl(url));
                    bb.Margin = new Thickness(0, i == 0 ? 12 : 8, 0, 0); bb.HorizontalAlignment = HorizontalAlignment.Stretch;
                    card.Children.Add(bb);
                }
            }
            return T.Cartao(card);
        }

        void CarregarCapa(Image img, string url)
        {
            if (bibCapas.TryGetValue(url, out var cached)) { img.Source = cached; return; }
            var full = url.StartsWith("/") ? Servidor.URL + url : url;
            Task.Run(async () =>
            {
                try
                {
                    byte[] bytes;
                    using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) }) bytes = await http.GetByteArrayAsync(full);
                    Dispatcher.Invoke(() =>
                    {
                        try
                        {
                            var bmp = new BitmapImage();
                            bmp.BeginInit(); bmp.StreamSource = new MemoryStream(bytes); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.EndInit(); bmp.Freeze();
                            bibCapas[url] = bmp; img.Source = bmp;
                        }
                        catch { }
                    });
                }
                catch { }
            });
        }

        void AbrirUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }
    }
}
