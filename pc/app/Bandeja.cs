using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace SerpyraPC
{
    /// <summary>Preferencias do programa (guardadas no estado.json).</summary>
    public static class Config
    {
        public static bool Bool(string k, bool padrao = false)
        {
            var e = Licenca.LerEstado();
            return e.TryGetValue(k, out var v) && v != null ? Convert.ToString(v) == "True" || Convert.ToString(v) == "1" : padrao;
        }
        public static string Txt(string k, string padrao = "")
        {
            var e = Licenca.LerEstado();
            return e.TryGetValue(k, out var v) && v != null ? Convert.ToString(v) : padrao;
        }
        public static void Set(string k, object v) { var e = Licenca.LerEstado(); e[k] = v; Licenca.GravarEstado(e); }
        public static string Exe => Process.GetCurrentProcess().MainModule.FileName;
    }

    /// <summary>Tarefas do Agendador do Windows: abrir com o Windows e limpeza semanal (como administrador, sem pedir).</summary>
    public static class Agenda
    {
        public const string TarefaBandeja = "SerpyraToolkit";
        public const string TarefaLimpeza = "SerpyraToolkit Limpeza";

        static string Esc(string s) => System.Security.SecurityElement.Escape(s);

        static bool Criar(string nome, string gatilho, string argumentos)
        {
            var xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">" +
                "<RegistrationInfo><Description>SerpyraToolkit para PC</Description></RegistrationInfo>" +
                "<Triggers>" + gatilho + "</Triggers>" +
                "<Principals><Principal id=\"Author\"><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>" +
                "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>" +
                "<StartWhenAvailable>true</StartWhenAvailable><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>7</Priority></Settings>" +
                "<Actions Context=\"Author\"><Exec><Command>" + Esc(Config.Exe) + "</Command><Arguments>" + Esc(argumentos) + "</Arguments></Exec></Actions></Task>";
            var arq = Path.Combine(Path.GetTempPath(), "serpyra-tarefa.xml");
            try
            {
                File.WriteAllText(arq, xml, Encoding.Unicode);
                return Schtasks("/Create /TN \"" + nome + "\" /XML \"" + arq + "\" /F") == 0;
            }
            catch { return false; }
            finally { try { File.Delete(arq); } catch { } }
        }

        static int Schtasks(string args)
        {
            try
            {
                var p = Process.Start(new ProcessStartInfo("schtasks.exe", args) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true });
                p.WaitForExit(15000);
                return p.ExitCode;
            }
            catch { return -1; }
        }

        public static bool Existe(string nome) => Schtasks("/Query /TN \"" + nome + "\"") == 0;
        public static void Apagar(string nome) => Schtasks("/Delete /TN \"" + nome + "\" /F");

        public static bool AbrirComWindows(bool ligar)
        {
            if (!ligar) { Apagar(TarefaBandeja); return true; }
            return Criar(TarefaBandeja, "<LogonTrigger><Enabled>true</Enabled><Delay>PT20S</Delay></LogonTrigger>", "--bandeja");
        }

        public static bool LimpezaSemanal(bool ligar)
        {
            if (!ligar) { Apagar(TarefaLimpeza); return true; }
            var inicio = DateTime.Today.AddDays(((int)DayOfWeek.Sunday - (int)DateTime.Today.DayOfWeek + 7) % 7).AddHours(12).ToString("yyyy-MM-ddTHH:mm:ss");
            return Criar(TarefaLimpeza, "<CalendarTrigger><StartBoundary>" + inicio + "</StartBoundary><Enabled>true</Enabled><ScheduleByWeek><DaysOfWeek><Sunday /></DaysOfWeek><WeeksInterval>1</WeeksInterval></ScheduleByWeek></CalendarTrigger>", "--limpeza-auto");
        }

        /// <summary>Se o programa mudou de lugar, refaz as tarefas apontando para o lugar novo.</summary>
        public static void Conferir()
        {
            try
            {
                if (Config.Bool("bandeja_windows") && Config.Txt("tarefa_exe") != Config.Exe) AbrirComWindows(true);
                if (Config.Bool("limpeza_semanal") && Config.Txt("tarefa_exe") != Config.Exe) LimpezaSemanal(true);
                Config.Set("tarefa_exe", Config.Exe);
            }
            catch { }
        }
    }

    /// <summary>Vigia os programas que abrem: quando um jogo da lista abre, liga o Modo Jogo sozinho.</summary>
    public static class Vigia
    {
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint acesso, bool herdar, int pid);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder nome, ref int tam);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        static readonly HashSet<int> vistos = new HashSet<int>();
        static DispatcherTimer timer;
        static Process sessao;
        public static string JogoAtual = "";
        public static bool Manual;
        static int pidPainel;
        public static event Action Mudou;

        static string Caminho(int pid)
        {
            var h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return null;
            try { var sb = new StringBuilder(1024); int n = sb.Capacity; return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString(0, n) : null; }
            finally { CloseHandle(h); }
        }

        /// <summary>Jogos conhecidos (nome e pasta), guardados para nao precisar procurar toda vez.</summary>
        public static List<(string nome, string pasta)> Jogos()
        {
            var l = new List<(string, string)>();
            var sys = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            try
            {
                var arq = Path.Combine(Path.GetDirectoryName(Licenca.ArqEstadoPublico), "jogos.json");
                if (!File.Exists(arq)) return l;
                foreach (var j in Ponte.L(Servidor.Ler(File.ReadAllText(arq)), "jogos"))
                {
                    var pasta = Ponte.S(j, "Pasta").TrimEnd('\\');
                    if (pasta.Length < 6 || pasta.StartsWith(sys, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(pasta)) continue;
                    l.Add((Ponte.S(j, "Nome"), pasta + "\\"));
                }
            }
            catch { }
            return l;
        }

        public static void GuardarJogos(Dictionary<string, object> d)
        {
            try { var arq = Path.Combine(Path.GetDirectoryName(Licenca.ArqEstadoPublico), "jogos.json"); File.WriteAllText(arq, Servidor.Serializar(d)); } catch { }
        }

        public static bool Ligado => Config.Bool("auto_jogo") && Licenca.Ativo;

        public static void Iniciar()
        {
            if (timer != null) return;
            foreach (var p in Process.GetProcesses()) { vistos.Add(p.Id); p.Dispose(); }
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            timer.Tick += (s, e) => Olhar();
            timer.Start();
        }

        static readonly System.Text.RegularExpressions.Regex ignorar = new System.Text.RegularExpressions.Regex("crash|helper|launcher|updater|setup|install|unins|report|cef|easyanticheat|battleye|vc_redist|dxsetup", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        static void Olhar()
        {
            Process[] ps;
            try { ps = Process.GetProcesses(); } catch { return; }
            var vivos = new HashSet<int>();
            var novos = new List<int>();
            foreach (var p in ps) { vivos.Add(p.Id); if (!vistos.Contains(p.Id)) novos.Add(p.Id); p.Dispose(); }
            vistos.IntersectWith(vivos);
            if (Painel.AbertoPeloJogo && pidPainel > 0 && !vivos.Contains(pidPainel) && sessao == null) { Painel.Esconder(); pidPainel = 0; }
            foreach (var n in novos) vistos.Add(n);
            bool querJogo = Ligado && sessao == null && !Manual;
            bool querPainel = Config.Bool("painel_auto") && !Painel.Aberto;
            if (novos.Count == 0 || (!querJogo && !querPainel)) return;
            var jogos = Jogos();
            if (jogos.Count == 0) return;
            foreach (var pid in novos)
            {
                var c = Caminho(pid);
                if (c == null || ignorar.IsMatch(Path.GetFileNameWithoutExtension(c))) continue;
                var j = jogos.FirstOrDefault(x => c.StartsWith(x.pasta, StringComparison.OrdinalIgnoreCase));
                if (j.nome == null) continue;
                if (querPainel) { Painel.Mostrar(true); pidPainel = pid; }
                if (querJogo) Ligar(j.nome, j.pasta.TrimEnd('\\'));
                return;
            }
        }

        static void Ligar(string nome, string pasta)
        {
            JogoAtual = nome;
            Bandeja.Balao("Modo Jogo automático", "Detectei " + nome + ". Deixei o PC no modo jogo e volto tudo ao normal quando você fechar.");
            Relatorio.Passo("auto: " + nome);
            sessao = Ponte.Fluxo("turbo-auto", d =>
            {
                if (Ponte.S(d, "evento") == "fim")
                {
                    var fps = Ponte.S(d, "fps");
                    Bandeja.Balao("Modo Jogo desligado", Ponte.S(d, "jogo") + ": " + Ponte.S(d, "min") + " min" + (fps.Length > 0 ? " · FPS médio " + fps : "") + (Ponte.S(d, "pico") != "0" ? " · CPU chegou a " + Ponte.S(d, "pico") + " °C" : "") + ". Tudo voltou ao normal.");
                }
            }, pasta, nome);
            if (sessao == null) { JogoAtual = ""; return; }
            sessao.EnableRaisingEvents = true;
            sessao.Exited += (s, e) => Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                sessao = null; JogoAtual = "";
                if (Painel.AbertoPeloJogo) Painel.Esconder();
                Mudou?.Invoke();
            }));
            Mudou?.Invoke();
        }
    }

    /// <summary>Icone perto do relogio, com menu.</summary>
    public static class Bandeja
    {
        static System.Windows.Forms.NotifyIcon icone;
        static Principal janela;
        public static bool Saindo;
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        static HwndSource oculto;

        public static void Registrar(Principal w) => janela = w;

        public static void Iniciar(Principal w)
        {
            janela = w;
            if (icone != null) return;
            icone = new System.Windows.Forms.NotifyIcon { Text = "SerpyraToolkit", Visible = true };
            try { icone.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Config.Exe); } catch { icone.Icon = System.Drawing.SystemIcons.Application; }
            var menu = new System.Windows.Forms.ContextMenuStrip();
            var abrir = new System.Windows.Forms.ToolStripMenuItem("Abrir o SerpyraToolkit"); abrir.Font = new System.Drawing.Font(abrir.Font, System.Drawing.FontStyle.Bold);
            abrir.Click += (s, e) => Mostrar();
            var auto = new System.Windows.Forms.ToolStripMenuItem("Modo Jogo automático") { CheckOnClick = true };
            auto.Click += (s, e) => { if (auto.Checked && !Licenca.Ativo) { auto.Checked = false; Mostrar(); janela.IrParaPro("O Modo Jogo automático é do Pro."); return; } Config.Set("auto_jogo", auto.Checked); janela.AtualizarSeAuto(); };
            var painel = new System.Windows.Forms.ToolStripMenuItem("Painel por cima do jogo (Ctrl+Shift+F10)");
            painel.Click += (s, e) => Painel.Alternar();
            var sair = new System.Windows.Forms.ToolStripMenuItem("Sair");
            sair.Click += (s, e) => Sair();
            menu.Items.Add(abrir); menu.Items.Add(new System.Windows.Forms.ToolStripSeparator()); menu.Items.Add(auto); menu.Items.Add(painel); menu.Items.Add(new System.Windows.Forms.ToolStripSeparator()); menu.Items.Add(sair);
            menu.Opening += (s, e) => { auto.Checked = Vigia.Ligado; painel.Checked = Painel.Aberto; };
            icone.ContextMenuStrip = menu;
            icone.DoubleClick += (s, e) => Mostrar();
            icone.BalloonTipClicked += (s, e) => Mostrar();
            Application.Current.Exit += (s, e) => { try { icone.Visible = false; icone.Dispose(); } catch { } };

            // atalho global para o painel no jogo: Ctrl + Shift + F10
            try
            {
                oculto = new HwndSource(new HwndSourceParameters("serpyra-atalho") { Width = 0, Height = 0, WindowStyle = 0 });
                oculto.AddHook((IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool tratado) => { if (msg == 0x0312 && wp.ToInt32() == 7) { Painel.Alternar(); tratado = true; } return IntPtr.Zero; });
                RegisterHotKey(oculto.Handle, 7, 0x0002 | 0x0004 | 0x4000, 0x79);
            }
            catch { }
            Vigia.Iniciar();
        }

        public static void Mostrar()
        {
            if (janela == null) return;
            if (!janela.IsVisible) janela.Show();
            if (janela.WindowState == WindowState.Minimized) janela.WindowState = WindowState.Normal;
            janela.Activate();
        }

        public static void Balao(string titulo, string texto)
        {
            try { icone?.ShowBalloonTip(6000, titulo, texto, System.Windows.Forms.ToolTipIcon.Info); } catch { }
        }

        public static void Sair() { Saindo = true; Application.Current.Shutdown(); }

        /// <summary>Fica perto do relogio quando a janela fecha?</summary>
        public static bool FicaNaBandeja => Config.Bool("auto_jogo") || Config.Bool("painel_auto") || Config.Bool("bandeja_windows");
    }

    /// <summary>Painel transparente por cima do jogo: temperatura e uso da CPU, placa de video e memoria.</summary>
    public class Painel : Window
    {
        static Painel atual;
        static System.Diagnostics.Process fluxo;
        public static bool Aberto => atual != null && atual.IsVisible;
        public static bool AbertoPeloJogo;
        readonly TextBlock cpu = Linha(), gpu = Linha(), mem = Linha(), hora = Linha();
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);

        static TextBlock Linha() => new TextBlock { FontFamily = T.Pixel, FontSize = 19, Foreground = T.B(T.Texto), Margin = new Thickness(0, 1, 0, 1) };

        Painel()
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false;
            ShowActivated = false; SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize; Focusable = false;
            var sp = new StackPanel();
            var tit = new TextBlock { Text = "★ SERPYRA", FontFamily = T.Pixel, FontSize = 16, Foreground = T.B(T.Verde), Margin = new Thickness(0, 0, 0, 2) };
            sp.Children.Add(tit); sp.Children.Add(cpu); sp.Children.Add(gpu); sp.Children.Add(mem); sp.Children.Add(hora);
            hora.Foreground = T.B(T.Texto3); hora.FontSize = 16;
            cpu.Text = "CPU  lendo…";
            Content = new Border { Background = new SolidColorBrush(Color.FromArgb(170, 7, 8, 26)), BorderBrush = new SolidColorBrush(Color.FromArgb(160, 169, 156, 255)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8, 14, 8), Child = sp };
            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x20 | 0x80000 | 0x80 | 0x08000000);
            };
            Loaded += (s, e) => Posicionar();
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            t.Tick += (s, e) => { if (IsVisible) { Topmost = false; Topmost = true; hora.Text = DateTime.Now.ToString("HH:mm") + (Vigia.JogoAtual.Length > 0 ? "  · modo jogo" : ""); } };
            t.Start();
        }

        void Posicionar()
        {
            UpdateLayout();
            var canto = Config.Txt("painel_canto", "se");
            double m = 14, w = SystemParameters.PrimaryScreenWidth, h = SystemParameters.PrimaryScreenHeight;
            Left = canto.EndsWith("e") ? m : w - ActualWidth - m;
            Top = canto.StartsWith("s") ? m : h - ActualHeight - m;
        }

        void Dado(Dictionary<string, object> d)
        {
            var c = Ponte.O(d, "cpu"); var g = Ponte.O(d, "gpu"); var me = Ponte.O(d, "mem");
            var t = Ponte.N(c, "TempC");
            cpu.Text = "CPU  " + (double.IsNaN(t) ? "--" : Math.Round(t) + "°C") + "  " + (Ponte.S(c, "UsoCpu").Length > 0 ? Ponte.S(c, "UsoCpu") + "%" : "");
            cpu.Foreground = T.B(!double.IsNaN(t) && t >= 90 ? T.Vermelho : !double.IsNaN(t) && t >= 80 ? T.Amarelo : T.Texto);
            gpu.Text = g != null ? "GPU  " + Ponte.S(g, "Temp") + "°C  " + Ponte.S(g, "Uso") + "%" : "GPU  --";
            gpu.Visibility = g != null ? Visibility.Visible : Visibility.Collapsed;
            mem.Text = me != null ? "RAM  " + Ponte.S(me, "Livre") + " GB livres" : "";
            Posicionar();
        }

        public static void Mostrar(bool peloJogo = false)
        {
            if (Aberto) return;
            AbertoPeloJogo = peloJogo;
            if (atual == null) atual = new Painel();
            atual.Show();
            Ponte.Parar(fluxo);
            fluxo = Ponte.Fluxo("temp-fluxo", d => atual?.Dado(d));
        }

        public static void Esconder()
        {
            Ponte.Parar(fluxo); fluxo = null;
            atual?.Hide();
            AbertoPeloJogo = false;
        }

        public static void Alternar() { if (Aberto) Esconder(); else Mostrar(); }
        public static void Reposicionar() { if (Aberto) atual.Posicionar(); }
    }
}
