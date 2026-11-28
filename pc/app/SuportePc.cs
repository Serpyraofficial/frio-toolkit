using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SerpyraPC
{
    public partial class Principal
    {
        DispatcherTimer supTimer;
        int supChatVistos;
        bool supPediu, supPiloto;
        string supMostrando; // id da acao/"perm" que esta esperando o cliente responder
        readonly HashSet<string> supFeitas = new HashSet<string>();

        const string SUP_PERMISSAO = "O canal de suporte atendeu ao seu pedido e está solicitando permissão para acessar o seu dispositivo para resolver o problema. Você permite a entrada?";
        static readonly Dictionary<string, string> SUP_NOMES = new Dictionary<string, string>
        { ["diagnostico"] = "Diagnóstico do PC", ["limpeza"] = "Limpeza do PC", ["otimizar"] = "Otimizar para jogos", ["rede"] = "Testar a conexão" };

        void SupPararTimer() { try { supTimer?.Stop(); } catch { } supTimer = null; }

        void TelaSuporte()
        {
            var col = Pagina("Falar com o suporte", "Peça ajuda e, com a sua permissão, o suporte resolve com você — rodando as ferramentas do app aqui no seu PC, enquanto você acompanha e confirma cada passo. Ninguém controla a sua tela.");
            var area = new StackPanel(); col.Children.Add(area);
            supChatVistos = 0; supPediu = false; supPiloto = false; supMostrando = null; supFeitas.Clear();
            if (modoFotos) { SupFormulario(area); return; }
            area.Children.Add(Carregando("Verificando…"));
            _ = SupInicio(area);
        }

        async Task SupInicio(StackPanel area)
        {
            var r = await Servidor.Chamar("GET", "/suporte/estado?codigo=" + Licenca.Codigo);
            var st = r.Str("status");
            if (!Atual(TelaSuporte)) return;
            area.Children.Clear();
            if (st == "aberto" || st == "chamando" || st == "ativo") { SupSessao(area); return; }
            SupFormulario(area);
        }

        void SupFormulario(StackPanel area)
        {
            var sp = new StackPanel();
            sp.Children.Add(T.Txt("Conte o que está acontecendo. O seu pedido chega direto para a gente.", 14.5, T.Texto2));
            var txt = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 120, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 12, 0, 0) };
            T.AutomationProperties(txt, "O que está acontecendo");
            var m = T.Txt("", 14, T.Texto2); m.Margin = new Thickness(0, 8, 0, 0);
            var b = T.Botao("Pedir ajuda", "Lima", null); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 12, 0, 0);
            b.Click += async (s, e) =>
            {
                if (txt.Text.Trim().Length < 3) { m.Text = "Escreva o que está acontecendo."; m.Foreground = T.B(T.Vermelho); return; }
                b.IsEnabled = false; m.Text = "Enviando…"; m.Foreground = T.B(T.Texto2);
                var corpo = new Dictionary<string, object> { ["codigo"] = Licenca.Codigo, ["plataforma"] = "pc", ["modelo"] = Environment.MachineName, ["versao"] = Programa.Versao, ["mensagem"] = txt.Text.Trim(), ["pro"] = Licenca.Ativo };
                var rr = await Servidor.Chamar("POST", "/suporte/pedir", corpo);
                if (!rr.Ok) { m.Text = "Não consegui enviar agora. Confira a internet e tente de novo."; m.Foreground = T.B(T.Vermelho); b.IsEnabled = true; return; }
                if (!Atual(TelaSuporte)) return;
                supChatVistos = 0; supPediu = false; supPiloto = false; supMostrando = null; supFeitas.Clear();
                area.Children.Clear(); SupSessao(area);
            };
            sp.Children.Add(txt); sp.Children.Add(b); sp.Children.Add(m);
            area.Children.Add(T.Janela("suporte.exe", sp));
        }

        StackPanel supChat, supPend; TextBlock supStatus;

        void SupSessao(StackPanel area)
        {
            supStatus = new TextBlock { FontFamily = T.Pixel, FontSize = 19, Foreground = T.B(T.Lilas), Margin = new Thickness(0, 0, 0, 6) };
            area.Children.Add(supStatus);
            supPend = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            area.Children.Add(supPend);
            supChat = new StackPanel();
            var sv = new ScrollViewer { Content = supChat, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 320, Margin = new Thickness(0, 0, 0, 8) };
            supChat.SizeChanged += (s, e) => sv.ScrollToEnd();
            area.Children.Add(T.Cartao(sv));

            var linha = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            var enviar = T.Botao("Enviar", "Linha", null); enviar.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(enviar, Dock.Right); linha.Children.Add(enviar);
            var msg = new TextBox(); T.AutomationProperties(msg, "Escrever para o suporte"); linha.Children.Add(msg);
            area.Children.Add(linha);
            Action mandar = async () => { var t = msg.Text.Trim(); if (t.Length == 0) return; msg.Text = ""; SupBolha("Você", t, true); await SupResponder("chat", new Dictionary<string, object> { ["texto"] = t }); };
            enviar.Click += (s, e) => mandar();
            msg.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) mandar(); };

            var enc = T.Botao("Encerrar o atendimento", "Linha", async () =>
            {
                if (MessageBox.Show(this, "Encerrar o atendimento com o suporte?", "Suporte", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                await SupResponder("encerrar"); SupPararTimer(); supStatus.Text = "Atendimento encerrado."; supPend.Children.Clear();
            });
            enc.HorizontalAlignment = HorizontalAlignment.Left; enc.Margin = new Thickness(0, 8, 0, 0);
            ((TextBlock)((Border)enc.Content).Child).Foreground = T.B(T.Vermelho);
            area.Children.Add(enc);

            SupPararTimer();
            supTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            supTimer.Tick += async (s, e) => { if (Atual(TelaSuporte)) await SupPoll(); else SupPararTimer(); };
            supTimer.Start();
            _ = SupPoll();
        }

        async Task SupPoll()
        {
            var r = await Servidor.Chamar("GET", "/suporte/estado?codigo=" + Licenca.Codigo);
            if (!Atual(TelaSuporte) || supStatus == null) return;
            var st = r.Str("status");
            supPiloto = r.Str("piloto") == "True" || supPiloto;
            if (st == "nenhum" || st == "encerrado") { supStatus.Text = "Atendimento encerrado. Obrigado!"; supPend.Children.Clear(); SupPararTimer(); return; }
            supStatus.Text = st == "aberto" ? "● Pedido enviado — esperando o suporte atender…"
                : st == "chamando" ? "● O suporte quer entrar — confira abaixo"
                : st == "ativo" ? "● Suporte conectado" + (supPiloto ? " · você liberou resolver sem confirmar" : "")
                : st == "negado" ? "Você não permitiu a entrada." : st;

            var chat = Ponte.L(r.Dados, "chat");
            while (supChatVistos < chat.Count)
            {
                var c = chat[supChatVistos]; supChatVistos++;
                if (Ponte.S(c, "de") == "dono") SupBolha("Suporte", Ponte.S(c, "texto"), false);
            }

            if (supMostrando != null) return; // ja tem um pedido esperando a sua resposta

            if (st == "chamando" && !supPediu) { supPediu = true; supMostrando = "perm"; SupCartaoPermissao(); return; }
            if (st == "negado") { SupPararTimer(); return; }

            var pend = Ponte.O(r.Dados, "pendente");
            if (st == "ativo" && pend != null)
            {
                var id = Ponte.S(pend, "id");
                if (id.Length > 0 && !supFeitas.Contains(id))
                {
                    var acao = Ponte.S(pend, "acao"); var rotulo = Ponte.S(pend, "rotulo");
                    if (supPiloto) { supFeitas.Add(id); _ = SupRodar(id, acao, rotulo); }
                    else { supMostrando = id; SupCartaoAcao(id, acao, rotulo); }
                }
            }
        }

        void SupCartaoPermissao()
        {
            supPend.Children.Clear();
            var sp = new StackPanel();
            sp.Children.Add(T.Txt(SUP_PERMISSAO, 15.5, T.Texto, FontWeights.SemiBold));
            var pil = new CheckBox { Margin = new Thickness(0, 10, 0, 0), Content = new TextBlock { Text = "Deixar o suporte resolver sem eu confirmar cada passo (posso encerrar quando quiser)", Foreground = T.B(T.Texto2) } };
            sp.Children.Add(pil);
            var wp = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            var sim = T.Botao("Sim, permito que o suporte me ajude", "Lima", async () =>
            {
                supPiloto = pil.IsChecked == true;
                await SupResponder("permitir", new Dictionary<string, object> { ["piloto"] = supPiloto });
                supPend.Children.Clear(); supMostrando = null;
                SupBolha("", "Você permitiu a entrada do suporte.", false, true);
            });
            sim.Margin = new Thickness(0, 0, 8, 8); wp.Children.Add(sim);
            var nao = T.Botao("Não, não permito", "Linha", async () =>
            {
                await SupResponder("negar"); supPend.Children.Clear(); supMostrando = null; SupPararTimer();
                supStatus.Text = "Você não permitiu. O suporte não vai acessar o seu PC.";
            });
            nao.Margin = new Thickness(0, 0, 8, 8); wp.Children.Add(nao);
            sp.Children.Add(wp);
            supPend.Children.Add(T.Cartao(sp, T.Amarelo, T.Surface2));
        }

        void SupCartaoAcao(string id, string acao, string rotulo)
        {
            supPend.Children.Clear();
            var sp = new StackPanel();
            sp.Children.Add(T.Txt("O suporte quer executar:", 14, T.Texto2));
            sp.Children.Add(T.Txt(rotulo, 17, T.Texto, FontWeights.Bold));
            var wp = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            var ok = T.Botao("Permitir", "Lima", () => { supFeitas.Add(id); _ = SupRodar(id, acao, rotulo); });
            ok.Margin = new Thickness(0, 0, 8, 0); wp.Children.Add(ok);
            var no = T.Botao("Agora não", "Linha", async () => { supFeitas.Add(id); supPend.Children.Clear(); supMostrando = null; await SupResponder("resultado", new Dictionary<string, object> { ["id"] = id, ["negado"] = true, ["resultado"] = "o cliente não permitiu" }); SupBolha("", "Você não permitiu: " + rotulo, false, true); });
            wp.Children.Add(no);
            sp.Children.Add(wp);
            supPend.Children.Add(T.Cartao(sp, T.Verde, T.Surface2));
        }

        async Task SupRodar(string id, string acao, string rotulo)
        {
            supPend.Children.Clear(); supMostrando = null;
            SupBolha("", "▶ Rodando: " + rotulo + "…", false, true);
            string res;
            try { res = await SupExecutar(acao); }
            catch (Exception e) { res = "deu erro: " + e.Message; }
            if (!Atual(TelaSuporte)) { await SupResponder("resultado", new Dictionary<string, object> { ["id"] = id, ["resultado"] = res }); return; }
            SupBolha("", "✓ " + rotulo + " — feito. O suporte foi avisado.", false, true);
            await SupResponder("resultado", new Dictionary<string, object> { ["id"] = id, ["resultado"] = res });
        }

        async Task<string> SupExecutar(string acao)
        {
            switch (acao)
            {
                case "diagnostico":
                    { var d = await Ponte.Dados("resumo-json"); return d == null ? "não consegui ler o PC" : "CPU: " + Ponte.S(d, "cpu") + "\nVídeo: " + Ponte.S(d, "gpu") + "\nMemória: " + Ponte.S(d, "memLivre") + " de " + Ponte.S(d, "memTotal") + " GB livres\nDisco C: " + Ponte.S(d, "discoLivre") + " de " + Ponte.S(d, "discoTotal") + " GB livres\nWindows: " + Ponte.S(d, "windows") + "\nNota de FPS: " + Ponte.S(d, "nota"); }
                case "limpeza":
                    { var d = await Ponte.Dados("limpeza-auto", null, 1800); return d == null ? "a limpeza não terminou" : "Limpeza concluída. Liberado: " + Ponte.S(d, "texto"); }
                case "otimizar":
                    { var d = await Ponte.Dados("otimizar-auto", null, 900); return d == null ? "a otimização não terminou" : "Otimização aplicada em " + Ponte.S(d, "corrigidos") + " item(ns). Nota de FPS: " + Ponte.S(d, "antes") + " → " + Ponte.S(d, "nota"); }
                case "rede":
                    { var d = await Ponte.Dados("rede-json"); if (d == null) return "o teste não terminou"; var l = Ponte.L(d, "alvos"); return "Conexão:\n" + string.Join("\n", l.Select(a => Ponte.S(a, "Nome") + ": " + (Ponte.N(a, "Media", -1) < 0 ? "sem resposta" : Ponte.N(a, "Media") + " ms") + " · perda " + Ponte.S(a, "Perda") + "%")); }
                default: return "esta ação não existe no PC";
            }
        }

        async Task SupResponder(string op, Dictionary<string, object> extra = null)
        {
            var c = extra ?? new Dictionary<string, object>();
            c["op"] = op; c["codigo"] = Licenca.Codigo;
            await Servidor.Chamar("POST", "/suporte/responder", c);
        }

        void SupBolha(string quem, string texto, bool meu, bool sistema = false)
        {
            if (supChat == null) return;
            if (sistema)
            {
                var t = T.Txt(texto, 13.5, T.Texto3); t.Margin = new Thickness(0, 4, 0, 4); t.TextWrapping = TextWrapping.Wrap; t.HorizontalAlignment = HorizontalAlignment.Center;
                supChat.Children.Add(t);
                return;
            }
            var sp = new StackPanel { Margin = new Thickness(meu ? 60 : 0, 4, meu ? 0 : 60, 4), HorizontalAlignment = meu ? HorizontalAlignment.Right : HorizontalAlignment.Left };
            if (quem.Length > 0) sp.Children.Add(new TextBlock { Text = quem, FontFamily = T.Pixel, FontSize = 16, Foreground = T.B(meu ? T.Verde : T.Lilas) });
            sp.Children.Add(new TextBlock { Text = texto, FontSize = 14.5, Foreground = T.B(T.Texto), TextWrapping = TextWrapping.Wrap });
            supChat.Children.Add(new Border { Background = T.B(meu ? T.Cor("#1C2A12") : T.Surface2), BorderBrush = T.B(T.Outline), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(meu ? 60 : 0, 3, meu ? 0 : 60, 3), HorizontalAlignment = meu ? HorizontalAlignment.Right : HorizontalAlignment.Left, Child = sp });
        }
    }
}
