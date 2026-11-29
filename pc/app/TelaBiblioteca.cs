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
    // abre o link no navegador. Conteudo e de responsabilidade do dono. Exige Pro.
    public partial class Principal
    {
        Dictionary<string, object> bibCache;
        string bibErro = "";
        string bibFiltro = "";
        readonly Dictionary<string, BitmapImage> bibCapas = new Dictionary<string, BitmapImage>();
        static readonly Color[] bibPaleta = { Color.FromRgb(0x2A, 0x4A, 0x7A), Color.FromRgb(0x4A, 0x2A, 0x66), Color.FromRgb(0x1C, 0x5A, 0x42), Color.FromRgb(0x6A, 0x3A, 0x1A), Color.FromRgb(0x3A, 0x2A, 0x6A), Color.FromRgb(0x1A, 0x4A, 0x5A) };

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

            var recado = Ponte.S(bibCache, "recado");
            if (recado.Length > 0)
            {
                var rc = new Border { Background = T.B(Color.FromRgb(0x14, 0x24, 0x0E)), BorderBrush = T.B(T.Verde), BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 0, 0, 14) };
                rc.Child = T.Txt("📢  " + recado, 13.5, T.Texto); ((TextBlock)rc.Child).TextWrapping = TextWrapping.Wrap;
                col.Children.Add(rc);
            }

            var busca = new TextBox { Margin = new Thickness(0, 0, 0, 12) };
            T.AutomationProperties(busca, "Buscar jogo");
            col.Children.Add(busca);

            // adicionados recentemente
            var recentes = itens.OrderByDescending(x => Ponte.S(x, "atualizadoEm")).Take(10).ToList();
            if (recentes.Count >= 3)
            {
                col.Children.Add(T.Secao("Adicionados recentemente"));
                var faixa = new StackPanel { Orientation = Orientation.Horizontal };
                foreach (var it in recentes)
                {
                    var cell = new StackPanel { Width = 120, Margin = new Thickness(0, 0, 12, 0), Cursor = Cursors.Hand };
                    cell.Children.Add(CapaBox(it, 120, 160));
                    var nm = T.Txt(Ponte.S(it, "titulo"), 12.5, T.Texto2); nm.Margin = new Thickness(0, 6, 0, 0); nm.TextTrimming = TextTrimming.CharacterEllipsis; nm.MaxHeight = 20;
                    cell.Children.Add(nm);
                    var alvo = it; cell.MouseLeftButtonUp += (s, e) => Abrir(() => TelaBibliotecaDetalhe(alvo));
                    faixa.Children.Add(cell);
                }
                col.Children.Add(new ScrollViewer { Content = faixa, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(0, 0, 0, 14) });
            }

            var comItens = cats.Where(c => itens.Any(it => LerCats(it).Contains(c))).ToList();
            var temOutros = itens.Any(it => { var cs = LerCats(it); return cs.Count == 0 || !cs.Any(c => cats.Contains(c)); });
            var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            col.Children.Add(chips);

            var ordemLinha = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
            col.Children.Add(ordemLinha);

            var grade = new StackPanel();
            col.Children.Add(grade);

            string ordem = Config.Txt("bib_ordem", "recentes");

            Border chip(string texto, string valor)
            {
                var b = ChipFiltro(texto, bibFiltro == valor);
                b.MouseLeftButtonUp += (s, e) => { bibFiltro = valor; pintarChips(); desenhar(); };
                return b;
            }
            void pintarChips()
            {
                chips.Children.Clear();
                chips.Children.Add(chip("Tudo", ""));
                if (BibMeus().Count > 0) chips.Children.Add(chip("Meus downloads", "__meus__"));
                foreach (var c in comItens) chips.Children.Add(chip(c, c));
                if (temOutros) chips.Children.Add(chip("Outros", "__outros__"));
            }
            void pintarOrdem()
            {
                ordemLinha.Children.Clear();
                foreach (var o in new[] { ("recentes", "Recentes"), ("baixados", "Mais baixados"), ("az", "A–Z") })
                {
                    var b = ChipFiltro(o.Item2, ordem == o.Item1);
                    var val = o.Item1;
                    b.MouseLeftButtonUp += (s, e) => { ordem = val; Config.Set("bib_ordem", val); pintarOrdem(); desenhar(); };
                    ordemLinha.Children.Add(b);
                }
            }
            void desenhar()
            {
                grade.Children.Clear();
                var q = busca.Text.Trim().ToLowerInvariant();
                IEnumerable<Dictionary<string, object>> porCat;
                if (bibFiltro == "__meus__") { var m = BibMeus(); porCat = m.Select(id => itens.FirstOrDefault(it => Ponte.S(it, "id") == id)).Where(x => x != null); }
                else if (bibFiltro.Length == 0) porCat = itens;
                else if (bibFiltro == "__outros__") porCat = itens.Where(it => { var cs = LerCats(it); return cs.Count == 0 || !cs.Any(c => cats.Contains(c)); });
                else porCat = itens.Where(it => LerCats(it).Contains(bibFiltro));
                var lista = (q.Length == 0 ? porCat : porCat.Where(it =>
                    Ponte.S(it, "titulo").ToLowerInvariant().Contains(q) ||
                    Ponte.S(it, "descricao").ToLowerInvariant().Contains(q) ||
                    LerCats(it).Any(c => c.ToLowerInvariant().Contains(q)))).ToList();
                if (bibFiltro != "__meus__")
                {
                    if (ordem == "baixados") lista = lista.OrderByDescending(it => Ponte.N(it, "downloads", 0)).ToList();
                    else if (ordem == "az") lista = lista.OrderBy(it => Ponte.S(it, "titulo").ToLowerInvariant()).ToList();
                }
                if (lista.Count == 0) grade.Children.Add(T.Txt(q.Length == 0 ? "Nada aqui ainda." : "Nenhum jogo com esse nome.", 14, T.Texto3));
                foreach (var it in lista) grade.Children.Add(CartaoBiblioteca(it));
            }

            busca.TextChanged += (s, e) => desenhar();
            pintarChips();
            pintarOrdem();
            desenhar();
        }

        Border ChipFiltro(string texto, bool sel)
        {
            return new Border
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
        }

        Border CartaoBiblioteca(Dictionary<string, object> it)
        {
            var row = new DockPanel { LastChildFill = true };
            var cv = CapaBox(it, 82, 110); if (cv is FrameworkElement fe) fe.Margin = new Thickness(0, 0, 14, 0);
            DockPanel.SetDock(cv, Dock.Left); row.Children.Add(cv);

            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(T.Txt((BibBool(it, "destaque") ? "★ " : "") + Ponte.S(it, "titulo"), 17, T.Texto, FontWeights.Bold));
            var meta = string.Join("   ·   ", new[] { string.Join(", ", LerCats(it)), Ponte.S(it, "tamanho"), Ponte.S(it, "versao").Length > 0 ? "v" + Ponte.S(it, "versao") : "" }.Where(x => x.Length > 0));
            if (meta.Length > 0) { var m = T.Txt(meta, 12.5, T.Texto3); m.Margin = new Thickness(0, 4, 0, 0); t.Children.Add(m); }
            var d = (int)Ponte.N(it, "downloads", 0); var cu = (int)Ponte.N(it, "curtidas", 0);
            var nums = string.Join("   ·   ", new[] { d > 0 ? FmtMil(d) + " downloads" : "", cu > 0 ? cu + " ♥" : "" }.Where(x => x.Length > 0));
            if (nums.Length > 0) { var n = T.Txt(nums, 12, T.Texto3); n.Margin = new Thickness(0, 3, 0, 0); t.Children.Add(n); }
            var dica = T.Txt("Clique para ver e baixar", 12.5, T.Verde); dica.Margin = new Thickness(0, 6, 0, 0); t.Children.Add(dica);
            row.Children.Add(t);

            var card = T.Cartao(row);
            card.Cursor = Cursors.Hand;
            var alvo = it;
            card.MouseLeftButtonUp += (s, e) => Abrir(() => TelaBibliotecaDetalhe(alvo));
            return card;
        }

        void TelaBibliotecaDetalhe(Dictionary<string, object> it)
        {
            var meta = string.Join("   ·   ", new[] { string.Join(", ", LerCats(it)), Ponte.S(it, "tamanho"), Ponte.S(it, "versao").Length > 0 ? "v" + Ponte.S(it, "versao") : "" }.Where(x => x.Length > 0));
            var col = Pagina(Ponte.S(it, "titulo"), meta, "biblioteca-item");

            col.Children.Add(CapaBox(it, 300, 0));

            // curtir + compartilhar
            var id = Ponte.S(it, "id");
            var acoes = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 14) };
            var curtido = BibCurtiu(id);
            var cu = (int)Ponte.N(it, "curtidas", 0);
            var bc = T.Botao((curtido ? "♥ Curtido" : "♡ Curtir") + (cu > 0 ? " (" + cu + ")" : ""), curtido ? "Lima" : "Linha", () =>
            {
                var novo = !BibCurtiu(id);
                BibMarcarCurtiu(id, novo);
                it["curtidas"] = Math.Max(0, cu + (novo ? 1 : -1));
                BibPost(novo ? "/biblioteca/curtir" : "/biblioteca/descurtir", new Dictionary<string, object> { ["id"] = id });
                RedesenharAtual();
            });
            bc.Margin = new Thickness(0, 0, 10, 0);
            acoes.Children.Add(bc);
            var primeiro = LerPartes(it).FirstOrDefault();
            acoes.Children.Add(T.Botao("Copiar link", "Linha", () => { try { if (primeiro != null) Clipboard.SetText(Ponte.S(primeiro, "url")); } catch { } }));
            col.Children.Add(acoes);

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
                var bb = T.Botao(rot, i == 0 ? "Lima" : "Linha", () => { BibMarcarBaixou(id); BibPost("/biblioteca/baixou", new Dictionary<string, object> { ["id"] = id }); AbrirUrl(url); });
                bb.Margin = new Thickness(0, 0, 0, 10); bb.HorizontalAlignment = HorizontalAlignment.Stretch;
                col.Children.Add(bb);
            }
            var rep = T.Txt("Link não funciona? Avise a gente", 12.5, T.Texto3);
            rep.Cursor = Cursors.Hand; rep.Margin = new Thickness(0, 4, 0, 0);
            rep.MouseLeftButtonUp += (s, e) => { BibPost("/biblioteca/reportar", new Dictionary<string, object> { ["id"] = id }); rep.Text = "Obrigado! Avisamos o dono."; rep.Foreground = T.B(T.Verde); };
            col.Children.Add(rep);
        }

        // ---------- helpers ----------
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

        static bool BibBool(Dictionary<string, object> it, string k)
        {
            if (!it.TryGetValue(k, out var v) || v == null) return false;
            if (v is bool b) return b;
            return Convert.ToString(v).ToLowerInvariant() == "true";
        }

        static string FmtMil(int n) => n >= 1000 ? (n / 1000.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " mil" : n.ToString();

        static Color CorDoTitulo(string t) { int h = 0; foreach (var ch in t) h = h * 31 + ch; return bibPaleta[((h % bibPaleta.Length) + bibPaleta.Length) % bibPaleta.Length]; }
        static Color Escurecer(Color c) => Color.FromRgb((byte)(c.R * 6 / 10), (byte)(c.G * 6 / 10), (byte)(c.B * 6 / 10));

        // Capa: imagem quando tem; senao placeholder com a inicial. h=0 => altura automatica (detalhe).
        FrameworkElement CapaBox(Dictionary<string, object> it, double w, double h)
        {
            var capa = Ponte.S(it, "capa");
            if (capa.Length > 0)
            {
                var img = new Image { Stretch = h > 0 ? Stretch.UniformToFill : Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left };
                if (h > 0) { img.Width = w; img.Height = h; img.Clip = new RectangleGeometry(new Rect(0, 0, w, h), 12, 12); }
                else { img.MaxWidth = w; }
                CarregarCapa(img, capa);
                if (h <= 0) return new Border { CornerRadius = new CornerRadius(16), ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Left, Background = T.B(T.Surface2), Child = img, Margin = new Thickness(0, 0, 0, 2) };
                return img;
            }
            var cor = CorDoTitulo(Ponte.S(it, "titulo"));
            var hh = h > 0 ? h : 300; var ww = h > 0 ? w : 220;
            var br = new Border { Width = ww, Height = hh, CornerRadius = new CornerRadius(h > 0 ? 12 : 16), HorizontalAlignment = HorizontalAlignment.Left, Background = new LinearGradientBrush(cor, Escurecer(cor), 90) };
            var ini = Ponte.S(it, "titulo").Trim();
            br.Child = new TextBlock { Text = ini.Length > 0 ? ini.Substring(0, 1).ToUpperInvariant() : "?", FontFamily = T.Display, FontSize = hh * 0.42, Foreground = T.B(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            return br;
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

        // estado local (curtidas, meus downloads)
        static List<string> BibLista(string k) => Config.Txt(k).Split(',').Where(s => s.Length > 0).ToList();
        static void BibSalvarLista(string k, List<string> l) => Config.Set(k, string.Join(",", l));
        static bool BibCurtiu(string id) => BibLista("bib_curtidos").Contains(id);
        static void BibMarcarCurtiu(string id, bool sim) { var l = BibLista("bib_curtidos").Where(x => x != id).ToList(); if (sim) l.Add(id); BibSalvarLista("bib_curtidos", l); }
        static List<string> BibMeus() => BibLista("bib_meus");
        static void BibMarcarBaixou(string id) { var l = BibMeus().Where(x => x != id).ToList(); l.Insert(0, id); BibSalvarLista("bib_meus", l.Take(200).ToList()); }
        static void BibPost(string rota, object corpo) { _ = Servidor.Chamar("POST", rota, corpo); }
    }
}
