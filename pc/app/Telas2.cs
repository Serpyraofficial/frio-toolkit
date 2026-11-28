using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace SerpyraPC
{
    public partial class Principal
    {
        static Dictionary<string, object> limpezaCache, scanCache;

        static string Tam(double b) => b >= 1073741824 ? (b / 1073741824).ToString("0.0") + " GB" : b >= 1048576 ? Math.Round(b / 1048576) + " MB" : Math.Max(0, Math.Round(b / 1024)) + " KB";

        /// <summary>Chave liga/desliga (uma caixinha com outro visual, funciona no teclado).</summary>
        static CheckBox Chave(bool ligado, Action<bool> mudou)
        {
            var trilho = new FrameworkElementFactory(typeof(Border), "trilho");
            trilho.SetValue(Border.WidthProperty, 54.0); trilho.SetValue(Border.HeightProperty, 30.0);
            trilho.SetValue(Border.CornerRadiusProperty, new CornerRadius(15));
            trilho.SetValue(Border.BackgroundProperty, T.B("#26245A"));
            trilho.SetValue(Border.BorderBrushProperty, T.B(T.Outline)); trilho.SetValue(Border.BorderThicknessProperty, new Thickness(1.5));
            var bola = new FrameworkElementFactory(typeof(Ellipse), "bola");
            bola.SetValue(Ellipse.WidthProperty, 20.0); bola.SetValue(Ellipse.HeightProperty, 20.0);
            bola.SetValue(Ellipse.FillProperty, T.B(T.Texto3));
            bola.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            bola.SetValue(FrameworkElement.MarginProperty, new Thickness(4, 0, 4, 0));
            trilho.AppendChild(bola);
            var tpl = new ControlTemplate(typeof(CheckBox)) { VisualTree = trilho };
            var on = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            on.Setters.Add(new Setter(Border.BackgroundProperty, T.B(T.Verde), "trilho"));
            on.Setters.Add(new Setter(Border.BorderBrushProperty, T.B(T.Verde), "trilho"));
            on.Setters.Add(new Setter(Ellipse.FillProperty, T.B(T.Bg), "bola"));
            on.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right, "bola"));
            tpl.Triggers.Add(on);
            var foco = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            foco.Setters.Add(new Setter(Border.BorderBrushProperty, T.B(T.Texto), "trilho"));
            tpl.Triggers.Add(foco);
            var cb = new CheckBox { Template = tpl, IsChecked = ligado, Cursor = System.Windows.Input.Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, Focusable = true };
            cb.Click += (s, e) => mudou(cb.IsChecked == true);
            return cb;
        }

        Border LinhaChave(string titulo, string sub, bool ligado, Action<bool> mudou, bool pro = false, UIElement extra = null)
        {
            var dp = new DockPanel();
            var ch = Chave(ligado, mudou); ch.Margin = new Thickness(16, 0, 0, 0);
            T.AutomationProperties(ch, titulo);
            DockPanel.SetDock(ch, Dock.Right); dp.Children.Add(ch);
            if (pro && !Licenca.Ativo) { var c = T.Chip("PRO", T.Verde, T.Bg); c.Margin = new Thickness(12, 0, 0, 0); DockPanel.SetDock(c, Dock.Right); dp.Children.Add(c); }
            var col = new StackPanel();
            col.Children.Add(T.Txt(titulo, 16, T.Texto, FontWeights.Bold));
            if (!string.IsNullOrEmpty(sub)) { var s = T.Txt(sub, 13.5, T.Texto2); s.Margin = new Thickness(0, 2, 0, 0); col.Children.Add(s); }
            if (extra != null) col.Children.Add(extra);
            dp.Children.Add(col);
            var cc = T.Cartao(dp); cc.Padding = new Thickness(18, 14, 18, 14); cc.Margin = new Thickness(0, 0, 0, 10);
            return cc;
        }

        public void IrParaPro(string aviso) { avisoPro = aviso; if (rodando == null || !rodando.Rodando) IrAba("pro"); }
        public void AtualizarSeAuto() { if (abaAtual == "auto" && pilha.Count == 1 && (rodando == null || !rodando.Rodando)) RedesenharAtual(); }

        // ======================= LIMPEZA =======================
        void TelaLimpeza()
        {
            var col = Pagina("Limpeza do PC", "Veja quanto cada coisa ocupa e marque o que limpar. Senhas, histórico, saves de jogos, documentos e Downloads nunca são tocados.");
            var area = new StackPanel(); col.Children.Add(area);
            if (limpezaCache != null) DesenharLimpeza(area, limpezaCache);
            else
            {
                area.Children.Add(Carregando("Medindo o que dá para limpar… uns 30 segundos"));
                if (!modoFotos) _ = Carregar("limpeza-json", d =>
                {
                    if (d == null) { area.Children.Clear(); area.Children.Add(T.Cartao(T.Txt("Não consegui medir agora. Tente de novo.", 15, T.Vermelho))); return; }
                    limpezaCache = d; if (Atual(TelaLimpeza)) { area.Children.Clear(); DesenharLimpeza(area, d); }
                }, null, 300);
            }
        }

        bool Atual(Action tela) => pilha.Count > 0 && pilha[pilha.Count - 1] == tela;

        void DesenharLimpeza(StackPanel area, Dictionary<string, object> d)
        {
            var livre = Ponte.N(d, "livre", 0); var total = Ponte.N(d, "total", 1);
            var itens = Ponte.L(d, "itens").Where(x => Ponte.N(x, "Bytes", 0) > 0).OrderByDescending(x => Ponte.N(x, "Bytes", 0)).ToList();
            var marcados = new HashSet<string>(itens.Where(x => Ponte.S(x, "Profundo") != "True" && Ponte.S(x, "Aberto") != "True").Select(x => Ponte.S(x, "Nome")));
            var somaTxt = new TextBlock { FontFamily = T.Display, FontSize = 30, Foreground = T.B(T.Verde) };
            void soma() => somaTxt.Text = Tam(itens.Where(x => marcados.Contains(Ponte.S(x, "Nome"))).Sum(x => Ponte.N(x, "Bytes", 0)));
            soma();

            // disco
            var topo = new StackPanel();
            var dp = new DockPanel();
            var dir = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right }; DockPanel.SetDock(dir, Dock.Right);
            dir.Children.Add(new TextBlock { Text = "MARCADO PARA LIMPAR", FontFamily = T.Pixel, FontSize = 18, Foreground = T.B(T.Lilas), HorizontalAlignment = HorizontalAlignment.Right });
            somaTxt.HorizontalAlignment = HorizontalAlignment.Right; dir.Children.Add(somaTxt);
            dp.Children.Add(dir);
            var esq = new StackPanel();
            esq.Children.Add(new TextBlock { Text = "DISCO C:", FontFamily = T.Pixel, FontSize = 18, Foreground = T.B(T.Lilas) });
            esq.Children.Add(new TextBlock { Text = Tam(livre) + " livres de " + Tam(total), FontFamily = T.Display, FontSize = 22, Foreground = T.B(T.Texto), Margin = new Thickness(0, 2, 0, 0) });
            dp.Children.Add(esq);
            topo.Children.Add(dp);
            var usado = Math.Max(0, Math.Min(1, 1 - livre / total));
            var barra = new Grid { Height = 14, Margin = new Thickness(0, 14, 0, 0) };
            barra.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(usado, GridUnitType.Star) });
            barra.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - usado, GridUnitType.Star) });
            barra.Children.Add(new Border { Background = T.B("#26245A"), CornerRadius = new CornerRadius(7) });
            Grid.SetColumnSpan(barra.Children[0], 2);
            var bu = new Border { Background = T.B(usado > 0.9 ? T.Vermelho : usado > 0.75 ? T.Amarelo : T.Azul), CornerRadius = new CornerRadius(7) }; barra.Children.Add(bu);
            topo.Children.Add(barra);
            area.Children.Add(T.Cartao(topo));

            if (itens.Count == 0) { area.Children.Add(T.Cartao(T.Txt("Está tudo limpo por aqui. ✓", 16, T.Verde, FontWeights.Bold))); return; }
            var maior = itens.Max(x => Ponte.N(x, "Bytes", 0));
            void grupo(string titulo, IEnumerable<Dictionary<string, object>> l)
            {
                var lista = l.ToList(); if (lista.Count == 0) return;
                area.Children.Add(T.Secao(titulo));
                foreach (var it in lista)
                {
                    var nome = Ponte.S(it, "Nome"); var b = Ponte.N(it, "Bytes", 0); var aberto = Ponte.S(it, "Aberto") == "True";
                    var linha = new DockPanel();
                    var cb = new CheckBox { IsChecked = marcados.Contains(nome), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
                    T.AutomationProperties(cb, "Limpar " + nome);
                    cb.Checked += (s, e) => { marcados.Add(nome); soma(); }; cb.Unchecked += (s, e) => { marcados.Remove(nome); soma(); };
                    DockPanel.SetDock(cb, Dock.Left); linha.Children.Add(cb);
                    var tam = new TextBlock { Text = Tam(b), FontSize = 15, FontWeight = FontWeights.Bold, Foreground = T.B(T.Texto), Width = 84, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                    DockPanel.SetDock(tam, Dock.Right); linha.Children.Add(tam);
                    var meio = new StackPanel();
                    var nm = new StackPanel { Orientation = Orientation.Horizontal };
                    nm.Children.Add(T.Txt(Bonito(nome), 15, T.Texto, FontWeights.SemiBold));
                    if (aberto) { var c = T.Chip("aberto", T.Cor("#3A2A1A"), T.Amarelo); c.Margin = new Thickness(10, 0, 0, 0); ((TextBlock)c.Child).FontSize = 15; nm.Children.Add(c); }
                    meio.Children.Add(nm);
                    var bg = new Grid { Height = 6, Margin = new Thickness(0, 6, 16, 0) };
                    bg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.01, b / maior), GridUnitType.Star) });
                    bg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.0, 1 - b / maior), GridUnitType.Star) });
                    bg.Children.Add(new Border { Background = T.B(T.Lilas), CornerRadius = new CornerRadius(3) });
                    meio.Children.Add(bg);
                    linha.Children.Add(meio);
                    var cc = T.Cartao(linha); cc.Padding = new Thickness(16, 11, 18, 11); cc.Margin = new Thickness(0, 0, 0, 6);
                    cc.Cursor = System.Windows.Input.Cursors.Hand;
                    cc.MouseLeftButtonUp += (s, e) => { if (!(e.OriginalSource is CheckBox)) cb.IsChecked = !(cb.IsChecked == true); };
                    area.Children.Add(cc);
                }
            }
            grupo("Seguro para limpar", itens.Where(x => Ponte.S(x, "Profundo") != "True"));
            grupo("Limpeza profunda (caches de jogos e apps: eles recriam sozinhos)", itens.Where(x => Ponte.S(x, "Profundo") == "True"));

            var fechar = new CheckBox { Margin = new Thickness(2, 12, 0, 10), Content = new TextBlock { Text = "Fechar os programas abertos que estiverem marcados (salve o que estiver fazendo antes)", Foreground = T.B(T.Texto2) } };
            if (itens.Any(x => Ponte.S(x, "Aberto") == "True")) area.Children.Add(fechar);
            var bts = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            var bl = T.Botao("Limpar o que está marcado", "Lima", () =>
            {
                if (marcados.Count == 0) { MessageBox.Show(this, "Marque pelo menos um item.", "Limpeza"); return; }
                limpezaCache = null;
                Rodar("limpeza-fazer", "Limpando", false, string.Join("|", marcados), fechar.IsChecked == true ? "fechar" : "");
            }); bl.Margin = new Thickness(0, 0, 8, 8); bts.Children.Add(bl);
            var bm = T.Botao("Medir de novo", "Linha", () => { limpezaCache = null; TelaLimpeza(); }); bm.Margin = new Thickness(0, 0, 8, 8); bts.Children.Add(bm);
            var bx = T.Botao("Mais opções: arquivos grandes, Downloads, Windows.old", "Linha", () => Rodar("limpeza", "Limpeza do PC", false)); bx.Margin = new Thickness(0, 0, 8, 8); bts.Children.Add(bx);
            area.Children.Add(bts);
        }

        static string Bonito(string s) => s.Replace("Temp do usuario", "Temporários do usuário").Replace("Temp do Windows", "Temporários do Windows").Replace("Dumps e relatorios de erro", "Relatórios de erro")
            .Replace("Miniaturas", "Miniaturas de fotos").Replace("Temporarios de apps da Loja", "Temporários de apps da Loja").Replace("(so logs)", "(só registros)").Replace("(logs)", "(registros)")
            .Replace("Caches de desenvolvimento", "Caches de programação").Replace("Teams (classico)", "Teams (clássico)");

        // ======================= INICIALIZACAO =======================
        void TelaInicializacao()
        {
            var col = Pagina("Abrem com o Windows", "Desligue o que você não precisa logo ao ligar: o PC liga mais rápido e sobra memória para os jogos. Dá para religar quando quiser.");
            var area = new StackPanel(); col.Children.Add(area);
            area.Children.Add(Carregando("Lendo os programas…"));
            void desenhar(Dictionary<string, object> d)
            {
                area.Children.Clear();
                var itens = Ponte.L(d, "itens");
                if (d == null || itens.Count == 0) { area.Children.Add(T.Cartao(T.Txt(d == null ? "Não consegui ler agora. Tente de novo." : "Nenhum programa abre junto com o Windows.", 15, d == null ? T.Vermelho : T.Texto2))); return; }
                var ligados = itens.Count(x => Ponte.S(x, "Ativo") == "True");
                var cont = T.Txt(ligados + " de " + itens.Count + " ligados", 14.5, T.Texto2); cont.Margin = new Thickness(0, 0, 0, 10);
                area.Children.Add(cont);
                foreach (var it in itens.OrderByDescending(x => Ponte.S(x, "Ativo")).ThenBy(x => Ponte.S(x, "Nome")))
                {
                    var nome = Ponte.S(it, "Nome"); var apr = Ponte.S(it, "Apr");
                    var editor = Ponte.S(it, "Editor");
                    var sub = (editor.Length > 0 ? editor : "Sem assinatura digital") + " · " + Ponte.S(it, "Origem").Replace("Usuario", "Só você").Replace("Sistema", "Todos os usuários").Replace("usuario", "você");
                    Border linha = null;
                    linha = LinhaChave(Path.GetFileNameWithoutExtension(nome).Length > 0 ? Path.GetFileNameWithoutExtension(nome) : nome, sub, Ponte.S(it, "Ativo") == "True", async on =>
                    {
                        linha.IsEnabled = false;
                        var r = await Ponte.Dados("inicio-set", (on ? "1|" : "0|") + apr, 60, nome);
                        linha.IsEnabled = true;
                        if (r == null || Ponte.S(r, "ok") != "True") MessageBox.Show(this, "Não consegui mudar agora.", "Abrem com o Windows");
                    });
                    linha.ToolTip = Ponte.S(it, "Comando");
                    area.Children.Add(linha);
                }
                var d2 = T.Txt("Dica: deixe ligados antivírus, drivers de som, de vídeo e do touchpad. Não sabe o que é? Deixe ligado.", 13.5, T.Texto3); d2.Margin = new Thickness(0, 8, 0, 0);
                area.Children.Add(d2);
            }
            if (modoFotos) { desenhar(Servidor.Ler("{\"itens\":[{\"Nome\":\"Discord\",\"Origem\":\"Usuario\",\"Ativo\":true,\"Editor\":\"Discord Inc.\"},{\"Nome\":\"Steam\",\"Origem\":\"Usuario\",\"Ativo\":true,\"Editor\":\"Valve Corp.\"},{\"Nome\":\"OneDrive\",\"Origem\":\"Usuario\",\"Ativo\":false,\"Editor\":\"Microsoft Corporation\"},{\"Nome\":\"RtkAudUService\",\"Origem\":\"Sistema\",\"Ativo\":true,\"Editor\":\"Realtek Semiconductor Corp.\"}]}")); return; }
            _ = Carregar("inicio-json", d => { if (Atual(TelaInicializacao)) desenhar(d); }, null, 120);
        }

        // ======================= SEGURANCA: VARREDURA =======================
        string modoScan = "Rapida";
        void TelaVarreduraRapida() { modoScan = "Rapida"; TelaVarredura(); }
        void TelaVarreduraCompleta() { modoScan = "Completa"; TelaVarredura(); }

        void TelaVarredura()
        {
            var completa = modoScan == "Completa";
            var col = Pagina(completa ? "Varredura completa" : "Varredura rápida", "Procura minerador de criptomoeda, vírus, acesso remoto escondido e configurações de segurança mexidas. Nada é apagado sem você mandar.");
            var area = new StackPanel(); col.Children.Add(area);
            if (scanCache != null && Ponte.S(scanCache, "modo") == modoScan) { DesenharScan(area, scanCache); return; }
            area.Children.Add(Carregando(completa ? "Varrendo o PC inteiro… pode levar de 5 a 15 minutos" : "Varrendo processos, rede e o que abre com o Windows… uns 2 minutos"));
            if (!modoFotos) _ = Carregar("scan-json", d =>
            {
                if (d == null) { area.Children.Clear(); area.Children.Add(T.Cartao(T.Txt("A varredura não terminou. Tente de novo.", 15, T.Vermelho))); return; }
                scanCache = d; if (Atual(TelaVarreduraRapida) || Atual(TelaVarreduraCompleta)) { area.Children.Clear(); DesenharScan(area, d); }
            }, modoScan, completa ? 1800 : 600);
        }

        void DesenharScan(StackPanel area, Dictionary<string, object> d)
        {
            var ach = Ponte.L(d, "achados");
            int altos = ach.Count(x => Ponte.N(x, "Sev", 0) >= 3), medios = ach.Count(x => Ponte.N(x, "Sev", 0) == 2), baixos = ach.Count(x => Ponte.N(x, "Sev", 0) == 1);
            var topo = new DockPanel();
            var cor = altos > 0 ? T.Vermelho : medios > 0 ? T.Amarelo : T.Verde;
            var esc = T.IconeQuadrado("escudo", cor, 64); esc.Margin = new Thickness(0, 0, 20, 0); DockPanel.SetDock(esc, Dock.Left); topo.Children.Add(esc);
            var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            tx.Children.Add(new TextBlock { Text = altos > 0 ? "Achei coisa séria" : medios > 0 ? "Alguns pontos para olhar" : "Nenhuma ameaça encontrada", FontFamily = T.Display, FontSize = 22, Foreground = T.B(T.Texto) });
            tx.Children.Add(T.Txt(altos + " alto · " + medios + " médio · " + baixos + " baixo · varredura de " + Ponte.S(d, "data"), 14, T.Texto2));
            topo.Children.Add(tx);
            area.Children.Add(T.Cartao(topo, cor));
            var marcados = new List<string>();
            foreach (var a in ach)
            {
                var sev = (int)Ponte.N(a, "Sev", 0);
                var c = sev >= 3 ? T.Vermelho : sev == 2 ? T.Amarelo : sev == 1 ? T.Azul : T.Texto3;
                var dp = new DockPanel();
                if (Ponte.S(a, "TemAcao") == "True" && sev >= 1)
                {
                    var i = Ponte.S(a, "I");
                    var cb = new CheckBox { IsChecked = sev >= 2, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), Content = new TextBlock { Text = "Resolver", Foreground = T.B(T.Texto), FontWeight = FontWeights.SemiBold } };
                    if (cb.IsChecked == true) marcados.Add(i);
                    cb.Checked += (s, e) => marcados.Add(i); cb.Unchecked += (s, e) => marcados.Remove(i);
                    DockPanel.SetDock(cb, Dock.Right); dp.Children.Add(cb);
                }
                var q = new Border { Width = 10, CornerRadius = new CornerRadius(5), Background = T.B(c), Margin = new Thickness(0, 2, 14, 2) }; DockPanel.SetDock(q, Dock.Left); dp.Children.Add(q);
                var c2 = new StackPanel();
                c2.Children.Add(new TextBlock { Text = (sev >= 3 ? "ALTO" : sev == 2 ? "MÉDIO" : sev == 1 ? "BAIXO" : "INFO") + " · " + Ponte.S(a, "Cat").ToUpperInvariant(), FontFamily = T.Pixel, FontSize = 16, Foreground = T.B(c) });
                c2.Children.Add(T.Txt(Ponte.S(a, "Titulo"), 15, T.Texto, FontWeights.Bold));
                var det = Ponte.S(a, "Detalhe"); if (det.Length > 0) { var dt = T.Txt(det.Length > 400 ? det.Substring(0, 400) + "…" : det, 13, T.Texto2); dt.Margin = new Thickness(0, 2, 0, 0); c2.Children.Add(dt); }
                dp.Children.Add(c2);
                var cc = T.Cartao(dp); cc.Padding = new Thickness(14, 12, 16, 12); cc.Margin = new Thickness(0, 0, 0, 8);
                area.Children.Add(cc);
            }
            if (ach.Any(x => Ponte.S(x, "TemAcao") == "True" && Ponte.N(x, "Sev", 0) >= 1))
            {
                var ponto = new CheckBox { IsChecked = true, Margin = new Thickness(2, 6, 0, 10), Content = new TextBlock { Text = "Criar um ponto de restauração do Windows antes (recomendado)", Foreground = T.B(T.Texto2) } };
                area.Children.Add(ponto);
                var b = T.Botao("Resolver o que está marcado", "Lima", () =>
                {
                    if (marcados.Count == 0) { MessageBox.Show(this, "Marque pelo menos um item.", "Segurança"); return; }
                    scanCache = null;
                    Rodar("scan-tratar", "Resolvendo", false, string.Join("|", marcados), ponto.IsChecked == true ? "ponto" : "");
                });
                b.HorizontalAlignment = HorizontalAlignment.Left; area.Children.Add(b);
                var obs = T.Txt("Para cada item eu pergunto antes de mexer. O que sair vai para a quarentena e dá para devolver.", 13.5, T.Texto3); obs.Margin = new Thickness(0, 8, 0, 0); area.Children.Add(obs);
            }
            if (altos > 0)
            {
                var alerta = new StackPanel();
                alerta.Children.Add(T.Txt("Se houve achado ALTO, principalmente acesso remoto:", 15, T.Vermelho, FontWeights.Bold));
                alerta.Children.Add(T.Txt("1. Troque as senhas (e-mail, banco, Steam, Discord) usando OUTRO aparelho e ligue a verificação em duas etapas.\n2. Rode a verificação offline do Defender (Segurança > Blindagem).\n3. Se voltar, faça backup e reinstale o Windows (Ferramentas > Backup e reset).", 14, T.Texto2));
                var ca = T.Cartao(alerta, T.Vermelho); ca.Margin = new Thickness(0, 14, 0, 0); area.Children.Add(ca);
            }
            var bn = T.Botao("Varrer de novo", "Linha", () => { scanCache = null; TelaVarredura(); }); bn.HorizontalAlignment = HorizontalAlignment.Left; bn.Margin = new Thickness(0, 12, 0, 0);
            area.Children.Add(bn);
        }

        // ======================= QUARENTENA =======================
        void TelaQuarentena()
        {
            var col = Pagina("Quarentena", "O que as varreduras tiraram do lugar. Fica guardado aqui, sem rodar, até você devolver ou apagar.");
            var area = new StackPanel(); col.Children.Add(area);
            area.Children.Add(Carregando("Abrindo a quarentena…"));
            void desenhar(Dictionary<string, object> d)
            {
                area.Children.Clear();
                var itens = Ponte.L(d, "itens");
                if (itens.Count == 0) { area.Children.Add(T.Cartao(T.Txt(d == null ? "Não consegui abrir agora." : "A quarentena está vazia. ✓", 16, d == null ? T.Vermelho : T.Verde, FontWeights.Bold))); return; }
                var sel = new List<string>();
                foreach (var it in itens)
                {
                    var id = Ponte.S(it, "Id");
                    var dp = new DockPanel();
                    var cb = new CheckBox { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
                    cb.Checked += (s, e) => sel.Add(id); cb.Unchecked += (s, e) => sel.Remove(id);
                    DockPanel.SetDock(cb, Dock.Left); dp.Children.Add(cb);
                    var c2 = new StackPanel();
                    c2.Children.Add(T.Txt(Path.GetFileName(Ponte.S(it, "Original")).Length > 0 ? Path.GetFileName(Ponte.S(it, "Original")) : Ponte.S(it, "Original"), 15, T.Texto, FontWeights.Bold));
                    c2.Children.Add(T.Txt(Ponte.S(it, "Original"), 12.5, T.Texto3));
                    var m = Ponte.S(it, "Motivo"); if (m.Length > 0) c2.Children.Add(T.Txt("Motivo: " + m, 13, T.Texto2));
                    dp.Children.Add(c2);
                    var cc = T.Cartao(dp); cc.Padding = new Thickness(14, 12, 16, 12); cc.Margin = new Thickness(0, 0, 0, 8);
                    area.Children.Add(cc);
                }
                var bts = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                var br = T.Botao("Devolver os marcados", "Lima", async () =>
                {
                    if (sel.Count == 0) { MessageBox.Show(this, "Marque o que quer devolver.", "Quarentena"); return; }
                    if (MessageBox.Show(this, "Devolver " + sel.Count + " item(ns) para o lugar original? Só faça isso se tiver certeza de que é um programa seu e confiável.", "Quarentena", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                    area.Children.Clear(); area.Children.Add(Carregando("Devolvendo…"));
                    desenhar(await Ponte.Dados("quar-restaurar", string.Join("|", sel), 120));
                }); br.Margin = new Thickness(0, 0, 8, 8); bts.Children.Add(br);
                var be = T.Botao("Apagar tudo de vez", "Linha", async () =>
                {
                    if (MessageBox.Show(this, "Apagar DEFINITIVAMENTE os " + itens.Count + " itens da quarentena? Isso não dá para desfazer.", "Quarentena", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                    area.Children.Clear(); area.Children.Add(Carregando("Apagando…"));
                    desenhar(await Ponte.Dados("quar-esvaziar", null, 120));
                }); be.Margin = new Thickness(0, 0, 8, 8); bts.Children.Add(be);
                area.Children.Add(bts);
            }
            if (modoFotos) { desenhar(Servidor.Ler("{\"itens\":[]}")); return; }
            _ = Carregar("quar-json", d => { if (Atual(TelaQuarentena)) desenhar(d); }, null, 60);
        }

        // ======================= HISTORICO =======================
        void TelaHistorico()
        {
            var col = Pagina("Histórico de FPS", "Suas medições e as sessões do Modo Jogo. Compare o antes e o depois de cada ajuste.");
            var area = new StackPanel(); col.Children.Add(area);
            Dictionary<string, object> d = null;
            try
            {
                var perfil = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string ler(string n) { var a = Path.Combine(perfil, n); return File.Exists(a) ? File.ReadAllText(a) : "[]"; }
                d = Servidor.Ler("{\"bench\":" + Lista(ler("PC-Toolkit-benchmarks.json")) + ",\"sessoes\":" + Lista(ler("PC-Toolkit-sessoes.json")) + "}");
            }
            catch { }
            if (modoFotos) d = Servidor.Ler("{\"bench\":[{\"Data\":\"2026-11-20 20:10\",\"App\":\"cs2\",\"Rotulo\":\"antes\",\"Fps\":142,\"Low1\":88,\"Engasgos\":6},{\"Data\":\"2026-11-20 20:40\",\"App\":\"cs2\",\"Rotulo\":\"depois\",\"Fps\":171,\"Low1\":119,\"Engasgos\":1},{\"Data\":\"2026-11-21 19:02\",\"App\":\"FortniteClient-Win64-Shipping\",\"Rotulo\":\"antes\",\"Fps\":96,\"Low1\":61,\"Engasgos\":9},{\"Data\":\"2026-11-21 19:30\",\"App\":\"FortniteClient-Win64-Shipping\",\"Rotulo\":\"depois\",\"Fps\":118,\"Low1\":80,\"Engasgos\":3}],\"sessoes\":[{\"Data\":\"2026-11-27 21:15\",\"Jogo\":\"Counter-Strike 2\",\"Min\":74,\"Perfil\":\"Maximo\",\"PicoCpu\":78,\"Fps\":168,\"Low1\":117,\"Auto\":true},{\"Data\":\"2026-11-26 20:01\",\"Jogo\":\"Fortnite\",\"Min\":52,\"Perfil\":\"Frio\",\"PicoCpu\":71,\"Fps\":112,\"Low1\":77}]}");
            var bench = Ponte.L(d, "bench"); var sess = Ponte.L(d, "sessoes");
            if (bench.Count == 0 && sess.Count == 0)
            {
                var v = new StackPanel();
                v.Children.Add(T.Txt("Ainda não tem nada aqui.", 17, T.Texto, FontWeights.Bold));
                v.Children.Add(T.Txt("Meça o FPS de um jogo, faça os ajustes e meça de novo: o antes e o depois aparecem aqui em gráfico.", 14, T.Texto2));
                var b = T.Botao("Medir FPS" + (Licenca.Ativo ? "" : "  · PRO"), "Lima", () => Rodar("bench", "Medir FPS", true)); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 12, 0, 0);
                v.Children.Add(b);
                area.Children.Add(T.Cartao(v)); return;
            }
            if (bench.Count > 0)
            {
                area.Children.Add(T.Secao("Antes x depois"));
                foreach (var g in bench.GroupBy(x => Ponte.S(x, "App")).Reverse().Take(6))
                {
                    var l = g.ToList();
                    var primeiro = l.First(); var ultimo = l.Last();
                    var mx = l.Max(x => Ponte.N(x, "Fps", 0)) * 1.1 + 1;
                    var sp = new StackPanel();
                    var cab = new DockPanel();
                    if (l.Count > 1)
                    {
                        var f0 = Ponte.N(primeiro, "Fps", 0); var f1 = Ponte.N(ultimo, "Fps", 0);
                        if (f0 > 0) { var pct = Math.Round((f1 - f0) / f0 * 100); var ch = T.Chip((pct >= 0 ? "+" : "") + pct + "% FPS", pct >= 0 ? T.Verde : T.Vermelho, T.Bg); DockPanel.SetDock(ch, Dock.Right); cab.Children.Add(ch); }
                    }
                    cab.Children.Add(T.Txt(NomeApp(g.Key), 16.5, T.Texto, FontWeights.Bold));
                    sp.Children.Add(cab);
                    foreach (var x in l.Skip(Math.Max(0, l.Count - 6)))
                    {
                        var fps = Ponte.N(x, "Fps", 0); var low = Ponte.N(x, "Low1", 0);
                        var linha = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
                        var rot = new TextBlock { Text = (Ponte.S(x, "Rotulo").Length > 0 ? Ponte.S(x, "Rotulo") : "medição") + "\n" + Ponte.S(x, "Data"), FontSize = 12, Foreground = T.B(T.Texto3), Width = 120 };
                        DockPanel.SetDock(rot, Dock.Left); linha.Children.Add(rot);
                        var val = new TextBlock { Text = fps + " FPS · 1% " + low, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = T.B(T.Texto), Width = 140, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                        DockPanel.SetDock(val, Dock.Right); linha.Children.Add(val);
                        var barras = new Grid { VerticalAlignment = VerticalAlignment.Center };
                        barras.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.01, fps / mx), GridUnitType.Star) });
                        barras.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.0, 1 - fps / mx), GridUnitType.Star) });
                        var bf = new Border { Height = 14, CornerRadius = new CornerRadius(7), Background = T.B(x == ultimo && l.Count > 1 ? T.Verde : T.Azul) };
                        barras.Children.Add(bf);
                        linha.Children.Add(barras);
                        sp.Children.Add(linha);
                    }
                    var cc = T.Cartao(sp); cc.Margin = new Thickness(0, 0, 0, 10); area.Children.Add(cc);
                }
            }
            if (sess.Count > 0)
            {
                area.Children.Add(T.Secao("Sessões do Modo Jogo"));
                foreach (var s in sess.AsEnumerable().Reverse().Take(15))
                {
                    var dp = new DockPanel();
                    var fps = Ponte.S(s, "Fps");
                    var dir = new TextBlock { Text = fps.Length > 0 ? fps + " FPS" : "", FontFamily = T.Display, FontSize = 18, Foreground = T.B(T.Verde), VerticalAlignment = VerticalAlignment.Center };
                    DockPanel.SetDock(dir, Dock.Right); dp.Children.Add(dir);
                    var c2 = new StackPanel();
                    c2.Children.Add(T.Txt(Ponte.S(s, "Jogo") + (Ponte.S(s, "Auto") == "True" ? "  ·  automático" : ""), 15, T.Texto, FontWeights.Bold));
                    var pico = Ponte.S(s, "PicoCpu");
                    c2.Children.Add(T.Txt(Ponte.S(s, "Data") + " · " + Ponte.S(s, "Min") + " min · perfil " + Ponte.S(s, "Perfil").Replace("Maximo", "máximo FPS").Replace("Frio", "frio").Replace("Silencioso", "silencioso") + (pico.Length > 0 && pico != "0" ? " · CPU até " + pico + " °C" : ""), 13, T.Texto2));
                    dp.Children.Add(c2);
                    var cc = T.Cartao(dp); cc.Padding = new Thickness(16, 11, 18, 11); cc.Margin = new Thickness(0, 0, 0, 6); area.Children.Add(cc);
                }
            }
        }

        static string Lista(string json) { var t = (json ?? "").Trim(); return t.StartsWith("[") ? t : t.StartsWith("{") ? "[" + t + "]" : "[]"; }
        static string NomeApp(string a)
        {
            var m = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["cs2"] = "Counter-Strike 2", ["FortniteClient-Win64-Shipping"] = "Fortnite", ["VALORANT-Win64-Shipping"] = "VALORANT", ["r5apex"] = "Apex Legends", ["League of Legends"] = "League of Legends", ["RobloxPlayerBeta"] = "Roblox", ["javaw"] = "Minecraft", ["GTA5"] = "GTA V", ["FiveM_GTAProcess"] = "FiveM" };
            return m.TryGetValue(a ?? "", out var n) ? n : a;
        }

        // ======================= AUTOMATICO =======================
        void TelaAuto()
        {
            var col = Pagina("Automático", "Deixe o SerpyraToolkit cuidar do PC sozinho, sem você abrir nada.");
            col.Children.Add(T.Secao("Na hora de jogar"));
            var perfis = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            var atual = Config.Txt("perfil_jogo", "Maximo");
            foreach (var (id, rot) in new[] { ("Maximo", "Máximo FPS"), ("Frio", "Equilibrado frio"), ("Silencioso", "Silencioso") })
            {
                var on = id == atual; var pid = id;
                var b = T.Botao(rot, on ? "Lima" : "Linha", null); b.Padding = new Thickness(14, 6, 14, 6); b.Margin = new Thickness(0, 0, 8, 0);
                b.Click += async (s, e) => { Config.Set("perfil_jogo", pid); TelaAuto(); await Ponte.Dados("perfil-set", pid, 30); };
                perfis.Children.Add(b);
            }
            var estado = Vigia.JogoAtual.Length > 0 ? T.Txt("● Ligado agora em " + Vigia.JogoAtual, 14, T.Verde, FontWeights.SemiBold) : null;
            var extra = new StackPanel(); extra.Children.Add(perfis); if (estado != null) { estado.Margin = new Thickness(0, 10, 0, 0); extra.Children.Add(estado); }
            col.Children.Add(LinhaChave("Modo Jogo automático", "Quando um dos seus jogos abrir, eu ligo o Modo Jogo sozinho e desfaço tudo quando você fechar. Fico perto do relógio esperando.", Vigia.Ligado, on =>
            {
                if (on && !Licenca.Ativo) { IrParaPro("O Modo Jogo automático é do Pro."); return; }
                Config.Set("auto_jogo", on);
                if (on) { Bandeja.Iniciar(this); GarantirJogos(); }
                TelaAuto();
            }, true, extra));

            var cantos = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            var canto = Config.Txt("painel_canto", "se");
            foreach (var (id, rot) in new[] { ("se", "↖ Em cima, esquerda"), ("sd", "↗ Em cima, direita"), ("ie", "↙ Embaixo, esquerda"), ("id", "↘ Embaixo, direita") })
            {
                var cid = id;
                var b = T.Botao(rot, cid == canto ? "Lima" : "Linha", () => { Config.Set("painel_canto", cid); Painel.Reposicionar(); TelaAuto(); }); b.Padding = new Thickness(12, 6, 12, 6); b.Margin = new Thickness(0, 0, 8, 8);
                cantos.Children.Add(b);
            }
            var ext2 = new StackPanel(); ext2.Children.Add(cantos);
            var bv = T.Botao(Painel.Aberto ? "Esconder o painel agora" : "Ver o painel agora", "Linha", () => { Painel.Alternar(); TelaAuto(); }); bv.HorizontalAlignment = HorizontalAlignment.Left; bv.Padding = new Thickness(12, 6, 12, 6);
            ext2.Children.Add(bv);
            col.Children.Add(LinhaChave("Painel por cima do jogo", "Temperatura e uso da CPU, da placa de vídeo e da memória no canto da tela. Aparece sozinho quando um jogo abre. Atalho: Ctrl + Shift + F10. Funciona com o jogo em tela cheia sem bordas (janela).", Config.Bool("painel_auto"), on =>
            {
                Config.Set("painel_auto", on);
                if (on) { Bandeja.Iniciar(this); GarantirJogos(); }
            }, false, ext2));

            col.Children.Add(T.Secao("Rotina"));
            var ult = Config.Txt("limpeza_ultima");
            col.Children.Add(LinhaChave("Limpeza automática toda semana", "Domingo ao meio-dia (ou quando ligar o PC depois), limpo os temporários e caches seguros sem fechar nada." + (ult.Length > 0 ? "\nÚltima: " + ult : ""), Config.Bool("limpeza_semanal"), on =>
            {
                if (on && !Licenca.Ativo) { IrParaPro("A limpeza automática é do Pro."); return; }
                var ok = Agenda.LimpezaSemanal(on);
                if (!ok) { MessageBox.Show(this, "O Windows não deixou criar a tarefa agora. Tente de novo.", "Limpeza automática"); TelaAuto(); return; }
                Config.Set("limpeza_semanal", on); Config.Set("tarefa_exe", Config.Exe);
            }, true));
            col.Children.Add(LinhaChave("Abrir junto com o Windows", "Começo escondido perto do relógio, pronto para o Modo Jogo automático e o painel. Não pede permissão a cada vez.", Config.Bool("bandeja_windows"), on =>
            {
                var ok = Agenda.AbrirComWindows(on);
                if (!ok) { MessageBox.Show(this, "O Windows não deixou criar a tarefa agora. Tente de novo.", "Abrir com o Windows"); TelaAuto(); return; }
                Config.Set("bandeja_windows", on); Config.Set("tarefa_exe", Config.Exe);
                if (on) Bandeja.Iniciar(this);
            }));
            var ob = T.Txt("Fechou a janela? Se alguma opção acima estiver ligada, eu continuo perto do relógio. Para sair de vez: clique com o botão direito no ícone e em Sair.", 13.5, T.Texto3); ob.Margin = new Thickness(2, 6, 0, 0);
            col.Children.Add(ob);
        }

        /// <summary>O Modo Jogo automatico precisa saber onde estao os jogos: procura uma vez e guarda.</summary>
        void GarantirJogos()
        {
            if (modoFotos) return;
            if (Vigia.Jogos().Count > 0) return;
            _ = Carregar("jogos-json", d => { if (d != null) { Vigia.GuardarJogos(d); jogosCache = Ponte.L(d, "jogos"); } });
        }

        // ======================= NOVIDADES =======================
        public static readonly (string versao, string[] itens)[] Novidades =
        {
            ("2.3", new[]
            {
                "Correção do botão de encerrar no Falar com o suporte",
            }),
            ("2.2", new[]
            {
                "Falar com o suporte: peça ajuda e, com a sua permissão, a gente resolve com você, rodando as correções aqui no seu PC enquanto você acompanha",
            }),
            ("2.1", new[]
            {
                "Modo Jogo automático: liga sozinho quando um jogo abre e desfaz quando fecha (Pro)",
                "Painel por cima do jogo com temperatura e uso da CPU, da placa de vídeo e da memória (Ctrl + Shift + F10)",
                "Limpeza nova: veja quanto cada coisa ocupa e marque o que limpar",
                "Programas que abrem com o Windows: liga e desliga num clique",
                "Varredura de segurança e quarentena em tela própria",
                "Histórico de FPS com gráfico de antes e depois",
                "Limpeza automática toda semana (Pro) e opção de abrir junto com o Windows",
            }),
            ("2.0", new[]
            {
                "Visual novo, igual ao do celular",
                "Raio-X de FPS com correção por item, Meus jogos, Temperatura ao vivo e Internet",
                "Avisos, promoções e atualização com um clique",
            }),
        };

        void TelaNovidades()
        {
            var col = Pagina("Novidades", "O que mudou em cada versão do SerpyraToolkit para PC.");
            foreach (var (v, itens) in Novidades)
            {
                var sp = new StackPanel();
                sp.Children.Add(new TextBlock { Text = "VERSÃO " + v, FontFamily = T.Pixel, FontSize = 20, Foreground = T.B(v == Programa.Versao ? T.Verde : T.Lilas), Margin = new Thickness(0, 0, 0, 6) });
                foreach (var i in itens) { var t = T.Txt("★  " + i, 15, T.Texto); t.Margin = new Thickness(0, 3, 0, 3); sp.Children.Add(t); }
                var c = T.Cartao(sp, v == Programa.Versao ? T.Verde : (Color?)null); c.Margin = new Thickness(0, 0, 0, 12);
                col.Children.Add(c);
            }
        }
    }
}
