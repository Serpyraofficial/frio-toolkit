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
        readonly Dictionary<string, BitmapImage> bibCapas = new Dictionary<string, BitmapImage>();

        void TelaBiblioteca()
        {
            var col = Pagina("Biblioteca", "Jogos e arquivos para baixar", "biblioteca");

            if (!Licenca.Ativo)
            {
                var cx = new StackPanel();
                cx.Children.Add(T.Txt("A Biblioteca é do SerpyraToolkit Pro", 17, T.Texto, FontWeights.Bold));
                var sub = T.Txt("Assine o Pro para baixar os jogos e arquivos da biblioteca.", 13.5, T.Texto2);
                sub.Margin = new Thickness(0, 8, 0, 0); sub.TextWrapping = TextWrapping.Wrap; cx.Children.Add(sub);
                var bb = T.Botao("Ver o Pro", "Lima", () => Abrir(TelaPro));
                bb.Margin = new Thickness(0, 14, 0, 0); bb.HorizontalAlignment = HorizontalAlignment.Left;
                cx.Children.Add(bb);
                col.Children.Add(T.Cartao(cx));
                return;
            }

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

            var busca = new TextBox { Margin = new Thickness(0, 0, 0, 12) };
            T.AutomationProperties(busca, "Buscar jogo");
            col.Children.Add(busca);

            var comItens = cats.Where(c => itens.Any(it => LerCats(it).Contains(c))).ToList();
            var temOutros = itens.Any(it => { var cs = LerCats(it); return cs.Count == 0 || !cs.Any(c => cats.Contains(c)); });
            var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
            col.Children.Add(chips);

            var grade = new StackPanel();
            col.Children.Add(grade);

            Border chip(string texto, string valor)
            {
                var b = ChipFiltro(texto, valor);
                b.MouseLeftButtonUp += (s, e) => { bibFiltro = valor; pintarChips(); desenhar(); };
                return b;
            }
            void pintarChips()
            {
                chips.Children.Clear();
                if (comItens.Count == 0) return;
                chips.Children.Add(chip("Tudo", ""));
                foreach (var c in comItens) chips.Children.Add(chip(c, c));
                if (temOutros) chips.Children.Add(chip("Outros", "__outros__"));
            }

            void desenhar()
            {
                grade.Children.Clear();
                var q = busca.Text.Trim().ToLowerInvariant();
                IEnumerable<Dictionary<string, object>> porCat =
                    bibFiltro.Length == 0 ? itens :
                    bibFiltro == "__outros__" ? itens.Where(it => { var cs = LerCats(it); return cs.Count == 0 || !cs.Any(c => cats.Contains(c)); }) :
                    itens.Where(it => LerCats(it).Contains(bibFiltro));
                var lista = (q.Length == 0 ? porCat : porCat.Where(it =>
                    Ponte.S(it, "titulo").ToLowerInvariant().Contains(q) ||
                    Ponte.S(it, "descricao").ToLowerInvariant().Contains(q) ||
                    LerCats(it).Any(c => c.ToLowerInvariant().Contains(q)))).ToList();
                if (lista.Count == 0) grade.Children.Add(T.Txt(q.Length == 0 ? "Nada nesta categoria ainda." : "Nenhum jogo com esse nome.", 14, T.Texto3));
                foreach (var it in lista) grade.Children.Add(CartaoBiblioteca(it));
            }

            busca.TextChanged += (s, e) => desenhar();
            pintarChips();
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
            return b;
        }

        // Cartao resumido: capa + titulo + info curta. Clicar abre o detalhe.
        Border CartaoBiblioteca(Dictionary<string, object> it)
        {
            var row = new DockPanel { LastChildFill = true };

            var capa = Ponte.S(it, "capa");
            if (capa.Length == 0)
            {
                var ph = new Border { Width = 82, Height = 110, CornerRadius = new CornerRadius(12), Background = T.B(T.Surface2), Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Top };
                DockPanel.SetDock(ph, Dock.Left); row.Children.Add(ph);
            }
            else
            {
                var img = new Image { Width = 82, Height = 110, Stretch = Stretch.UniformToFill, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Top };
                img.Clip = new RectangleGeometry(new Rect(0, 0, 82, 110), 12, 12);
                CarregarCapa(img, capa);
                DockPanel.SetDock(img, Dock.Left); row.Children.Add(img);
            }

            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(T.Txt(Ponte.S(it, "titulo"), 17, T.Texto, FontWeights.Bold));
            var meta = string.Join("   ·   ", new[] { string.Join(", ", LerCats(it)), Ponte.S(it, "tamanho"), Ponte.S(it, "versao").Length > 0 ? "v" + Ponte.S(it, "versao") : "" }.Where(x => x.Length > 0));
            if (meta.Length > 0) { var m = T.Txt(meta, 12.5, T.Texto3); m.Margin = new Thickness(0, 4, 0, 0); t.Children.Add(m); }
            var partes = LerPartes(it);
            var qtd = partes.Count > 1 ? partes.Count + " partes para baixar" : "Toque para ver e baixar";
            var abrir = T.Txt(qtd, 12.5, T.Verde); abrir.Margin = new Thickness(0, 6, 0, 0); t.Children.Add(abrir);
            row.Children.Add(t);

            var card = T.Cartao(row);
            card.Cursor = Cursors.Hand;
            card.MouseLeftButtonUp += (s, e) => Abrir(() => TelaBibliotecaDetalhe(it));
            return card;
        }

        void TelaBibliotecaDetalhe(Dictionary<string, object> it)
        {
            var meta = string.Join("   ·   ", new[] { string.Join(", ", LerCats(it)), Ponte.S(it, "tamanho"), Ponte.S(it, "versao").Length > 0 ? "v" + Ponte.S(it, "versao") : "" }.Where(x => x.Length > 0));
            var col = Pagina(Ponte.S(it, "titulo"), meta, "biblioteca-item");

            var capa = Ponte.S(it, "capa");
            if (capa.Length > 0)
            {
                var img = new Image { MaxWidth = 300, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 16) };
                CarregarCapa(img, capa);
                var moldura = new Border { CornerRadius = new CornerRadius(16), ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Left, Background = T.B(T.Surface2), Child = img, Margin = new Thickness(0, 0, 0, 16) };
                col.Children.Add(moldura);
            }

            var desc = Ponte.S(it, "descricao");
            if (desc.Length > 0)
            {
                var d = T.Txt(desc, 14.5, T.Texto2); d.TextWrapping = TextWrapping.Wrap; d.Margin = new Thickness(0, 0, 0, 16);
                col.Children.Add(d);
            }

            var partes = LerPartes(it);
            if (partes.Count == 0) { col.Children.Add(T.Txt("Este item ainda não tem link de download.", 14, T.Texto3)); return; }
            if (partes.Count > 1)
            {
                var aviso = T.Txt("Este jogo vem em " + partes.Count + " partes. Baixe todas e junte conforme a descrição.", 13, T.Texto3);
                aviso.Margin = new Thickness(0, 0, 0, 10); col.Children.Add(aviso);
            }
            for (int i = 0; i < partes.Count; i++)
            {
                var url = Ponte.S(partes[i], "url"); var nome = Ponte.S(partes[i], "nome");
                var rot = nome.Length > 0 ? "Baixar · " + nome : (partes.Count > 1 ? "Baixar parte " + (i + 1) : "Baixar");
                var bb = T.Botao(rot, i == 0 ? "Lima" : "Linha", () => AbrirUrl(url));
                bb.Margin = new Thickness(0, 0, 0, 10); bb.HorizontalAlignment = HorizontalAlignment.Stretch;
                col.Children.Add(bb);
            }
        }

        List<string> LerCats(Dictionary<string, object> it)
        {
            var l = new List<string>();
            if (it.TryGetValue("cats", out var cv) && cv is System.Collections.IEnumerable en)
                foreach (var x in en) { var s = Convert.ToString(x); if (!string.IsNullOrEmpty(s)) l.Add(s); }
            if (l.Count == 0) { var c = Ponte.S(it, "categoria"); if (c.Length > 0) l.Add(c); }
            return l;
        }

        List<Dictionary<string, object>> LerPartes(Dictionary<string, object> it)
        {
            var partes = Ponte.L(it, "partes") ?? new List<Dictionary<string, object>>();
            if (partes.Count == 0) { var u = Ponte.S(it, "link"); if (u.Length > 0) partes.Add(new Dictionary<string, object> { ["nome"] = "", ["url"] = u }); }
            return partes;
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
