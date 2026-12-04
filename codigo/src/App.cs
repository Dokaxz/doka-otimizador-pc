// Doka: limpeza, tweaks, desempenho e ferramentas para Windows. Ponto de entrada e montagem da janela.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

[assembly: AssemblyTitle("Doka")]
[assembly: AssemblyDescription("Limpeza e desempenho para Windows")]
[assembly: AssemblyProduct("Doka")]
[assembly: AssemblyCompany("Doka")]
[assembly: AssemblyCopyright("Copyright © 2026 Doka")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]

static partial class App
{
    static Window W;
    static Application Wpf;
    static Border Root, SideBar, GameCard;
    static Grid Pages; static RowDefinition RowPages, RowLog; static GridSplitter Splitter; static DockPanel LogPanel; static TextBox LogBox;
    static Button BtnLogMax, BtnLogClear, BtnActivity, BtnMin, BtnMax, BtnClose, BtnScan, BtnClean, BtnProcRefresh, BtnHomeClean, BtnHomeDetails;
    static Ellipse StatusDot; static TextBlock StatusText, AdminText, GameBig, GameSub, CleanBig, CleanSub, CleanHist, CleanTotal, PlanText, MemUsedText, MemCacheText, MemFreeText;
    static StackPanel HomeHost, CleanHost, TweakHost, ToolHost, StartupHost, DiskHost, DiskResults, SettingsHost, GameHost, MemRows, ProcList;
    static UniformGrid StatGrid; static ContentControl GameSlot; static ColumnDefinition MemColUsed, MemColCache, MemColFree;
    static Row HomeMemRow, HomePlanRow, HomeTweakRow, HomePcRow;
    static CheckBox GameSwitch, RestoreSwitch, HotkeySwitch;
    static Dictionary<string, FrameworkElement> PageMap = new Dictionary<string, FrameworkElement>();
    static DispatcherTimer Timer; static int tick;
    static Mutex single; static EventWaitHandle showEvent;
    static bool scanned, bloatRead, healthRead;

    [STAThread]
    static int Main(string[] args)
    {
        bool test = Environment.GetEnvironmentVariable("GT_NOGUI") != null || Environment.GetEnvironmentVariable("DOKA_SHOTS") != null;
        if (!test)
        {
            // Uma copia so: se o Doka ja esta aberto (talvez escondido), ele aparece e esta termina.
            bool created;
            single = new Mutex(true, @"Local\Doka.App", out created);
            showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Doka.Show");
            if (!created && !(args.Contains("--restart") && single.WaitOne(8000))) { showEvent.Set(); return 0; }
        }
        try
        {
            // Desenha a janela pelo processador: a interface e simples e assim o Doka nao carrega o driver da placa de video
            // (uns 60 MB a menos) nem disputa a GPU com o jogo.
            RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            Wpf = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Doka.D = Dispatcher.CurrentDispatcher;
            Doka.LoadSettings();
            Tweaks.LoadBackup();
            Build();
            if (Tweaks.BackupNote != null) Doka.Log(Tweaks.BackupNote);
            string st = Environment.GetEnvironmentVariable("DOKA_SELFTEST");
            if (st != null) File.WriteAllText(st, "native=exe csharp");
            string check = Environment.GetEnvironmentVariable("DOKA_LANGCHECK");      // teste: lista textos da janela que ficaram em portugues
            if (check != null)
            {
                var found = new SortedSet<string>();
                Action<DependencyObject> walk = null;
                walk = d =>
                {
                    var tb = d as TextBlock; var cc = d as ContentControl;
                    string s = tb != null ? tb.Text : cc != null ? cc.Content as string : null;
                    if (s != null && System.Text.RegularExpressions.Regex.IsMatch(s, @"[ãõçáéíóúâêô]|\b(de|do|da|em|para|não|com|os|as|um|uma)\b")) found.Add(s);
                    foreach (object c in LogicalTreeHelper.GetChildren(d)) if (c is DependencyObject) walk((DependencyObject)c);
                };
                walk(W);
                File.WriteAllLines(check, found, new System.Text.UTF8Encoding(false));
                return 0;
            }
            string shots = Environment.GetEnvironmentVariable("DOKA_SHOTS");
            if (shots != null) { Shots(shots); return 0; }
            if (test) return 0;
            StartBackground();
            if (!args.Contains("--tray")) W.Show();
            Wpf.Run();
            return 0;
        }
        catch (Exception e)
        {
            if (!test) System.Windows.MessageBox.Show(e.ToString(), "Doka", MessageBoxButton.OK, MessageBoxImage.Error);
            else Console.Error.WriteLine(e);
            return 1;
        }
        finally { if (single != null) try { single.ReleaseMutex(); } catch { } }
    }

    static T F<T>(string name) where T : class { return W.FindName(name) as T; }

    static void Build()
    {
        W = (Window)Ui.Parse("Main.xaml"); Ui.W = W;
        Ui.Translate(W);
        Root = F<Border>("Root"); SideBar = F<Border>("SideBar"); Pages = F<Grid>("Pages"); RowPages = F<RowDefinition>("RowPages"); RowLog = F<RowDefinition>("RowLog");
        Splitter = F<GridSplitter>("Splitter"); LogPanel = F<DockPanel>("LogPanel"); LogBox = F<TextBox>("LogBox");
        BtnLogMax = F<Button>("BtnLogMax"); BtnLogClear = F<Button>("BtnLogClear"); BtnActivity = F<Button>("BtnActivity");
        BtnMin = F<Button>("BtnMin"); BtnMax = F<Button>("BtnMax"); BtnClose = F<Button>("BtnClose"); BtnScan = F<Button>("BtnScan"); BtnClean = F<Button>("BtnClean");
        BtnProcRefresh = F<Button>("BtnProcRefresh"); BtnHomeClean = F<Button>("BtnHomeClean"); BtnHomeDetails = F<Button>("BtnHomeDetails");
        StatusDot = F<Ellipse>("StatusDot"); StatusText = F<TextBlock>("StatusText"); AdminText = F<TextBlock>("AdminText");
        GameCard = F<Border>("GameCard"); GameSlot = F<ContentControl>("GameSlot"); GameBig = F<TextBlock>("GameBig"); GameSub = F<TextBlock>("GameSub");
        CleanBig = F<TextBlock>("CleanBig"); CleanSub = F<TextBlock>("CleanSub"); CleanHist = F<TextBlock>("CleanHist"); CleanTotal = F<TextBlock>("CleanTotal");
        PlanText = F<TextBlock>("PlanText"); MemUsedText = F<TextBlock>("MemUsedText"); MemCacheText = F<TextBlock>("MemCacheText"); MemFreeText = F<TextBlock>("MemFreeText");
        HomeHost = F<StackPanel>("HomeHost"); CleanHost = F<StackPanel>("CleanHost"); TweakHost = F<StackPanel>("TweakHost"); ToolHost = F<StackPanel>("ToolHost");
        StartupHost = F<StackPanel>("StartupHost"); DiskHost = F<StackPanel>("DiskHost"); DiskResults = F<StackPanel>("DiskResults"); SettingsHost = F<StackPanel>("SettingsHost");
        GameHost = F<StackPanel>("GameHost"); MemRows = F<StackPanel>("MemRows"); ProcList = F<StackPanel>("ProcList"); StatGrid = F<UniformGrid>("StatGrid");
        MemColUsed = F<ColumnDefinition>("MemColUsed"); MemColCache = F<ColumnDefinition>("MemColCache"); MemColFree = F<ColumnDefinition>("MemColFree");

        // atividade, status e tarefas em segundo plano
        Doka.LogSink = AppendLog;
        Doka.StatusSink = s => StatusText.Text = s;
        var pulse = new DoubleAnimation(1, 0.25, TimeSpan.FromMilliseconds(700)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() };
        Doka.BusySink = busy =>
        {
            Pages.IsEnabled = !busy; SideBar.IsEnabled = !busy;
            Pages.Opacity = busy ? 0.55 : 1;
            StatusDot.Fill = busy ? (Brush)W.FindResource("Accent") : new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3A));
            StatusDot.BeginAnimation(UIElement.OpacityProperty, busy ? pulse : null);
            if (!busy) StatusText.Text = lastLine;
        };

        Clean.Groups = Clean.Build();

        // ── Início ──
        StCpu = AddStat("Processador", "em uso"); StGpu = AddStat("Placa de vídeo", "em uso"); StRam = AddStat("Memória", "");
        StPing = AddStat("Internet", "medindo..."); StDisk = AddStat("Disco " + Doka.SysDrive, "", true); StProc = AddStat("Processos", "rodando");
        StDisk.Cap.Text = Doka.T("Disco") + " " + Doka.SysDrive;
        GameSwitch = Ui.Switch(false); GameSwitch.Click += (s, e) => SetGameMode(GameSwitch.IsChecked == true); GameSlot.Content = GameSwitch;
        BtnHomeClean.Click += (s, e) => StartClean();
        BtnHomeDetails.Click += (s, e) => F<RadioButton>("NavClean").IsChecked = true;
        var p = Ui.Section(HomeHost, "Atalhos");
        HomeMemRow = Ui.ButtonRow(p, "Cache da memória", "Esvazia o que o Windows guarda na memória de arquivos já usados.", "Limpar cache", b => CacheClean());
        HomePlanRow = Ui.ButtonRow(p, "Plano de energia", "", "Mudar plano", b => F<RadioButton>("NavPerf").IsChecked = true);
        HomeTweakRow = Ui.ButtonRow(p, "Tweaks", "", "Ver tweaks", b => F<RadioButton>("NavTweaks").IsChecked = true);
        p = Ui.Section(HomeHost, "Este PC");
        HomePcRow = Ui.AddRow(p, "...", " ");

        // ── Limpeza ──
        p = Ui.Section(CleanHost, "O que limpar");
        foreach (var g in Clean.Groups) { var r = Ui.AddRow(p, g.Name, g.Desc); r.Check = Ui.Switch(g.Default); r.Slot.Content = r.Check; CleanRows.Add(r); }
        BtnScan.Click += (s, e) => StartScan(); BtnClean.Click += (s, e) => StartClean();

        // ── Tweaks ──
        p = Ui.Section(TweakHost, "Segurança");
        var rr = Ui.AddRow(p, "Ponto de restauração antes de mudar", "Cria um ponto de restauração do Windows na primeira mudança de cada vez que você abre o app.");
        RestoreSwitch = Ui.Switch(Doka.S.Restore == "yes");
        RestoreSwitch.Click += (s, e) => { Doka.S.Restore = RestoreSwitch.IsChecked == true ? "yes" : "no"; Doka.SaveSettings(); };
        rr.Slot.Content = RestoreSwitch;
        p = Ui.Section(TweakHost, "Perfis");
        rr = Ui.AddRow(p, "Perfil pronto", "Equilibrado liga só o que não tem contra. Competitivo liga também o que muda a sensação do PC. Padrão desliga tudo.");
        rr.Slot.Content = Ui.Buttons(Ui.Btn("Padrão do Windows", () => SetProfile(0, "Padrão do Windows")), Ui.Btn("Equilibrado", () => SetProfile(1, "Equilibrado")), Ui.Btn("Competitivo", () => SetProfile(2, "Competitivo")));
        rr = Ui.AddRow(p, "Levar para outro PC", "Exportar salva num arquivo quais tweaks estão ligados; importar aplica um arquivo desses.");
        rr.Slot.Content = Ui.Buttons(Ui.Btn("Importar", ImportConfig), Ui.Btn("Exportar", ExportConfig));
        foreach (var sec in Tweaks.Build())
        {
            var items = sec.Items.Where(t => !t.SkipMissingKey || Tweaks.Entries(t).Count > 0).ToList();      // esconde o que nao existe neste Windows
            if (items.Count == 0) continue;
            p = Ui.Section(TweakHost, sec.Title);
            foreach (var t in items)
            {
                var r = Ui.AddRow(p, t.Name, t.Desc);
                if (t.Reboot) r.Value.Text = Doka.T("reinício");
                var sw = Ui.Switch(Tweaks.Test(t)); sw.Tag = t;
                sw.Click += (s, e) => SwitchTweak((CheckBox)s);
                r.Slot.Content = sw; TweakSwitches.Add(sw);
            }
        }
        UpdateTweakCount();

        // ── Desempenho ──
        foreach (var pl in Plans) { string k = pl.Key; F<RadioButton>(k).Click += (s, e) => SetPlan(k); }
        Ui.ButtonRow(MemRows, "Limpar cache da memória", "Esvazia a parte \"Em cache\". Bom antes de abrir um jogo pesado; o Windows volta a encher com o uso.", "Limpar cache", b => CacheClean(), "Primary");
        Ui.ButtonRow(MemRows, "Enxugar programas abertos", "Tira da parte \"Em uso\" o que os programas não estão usando. Eles podem ficar um instante mais lentos ao voltar.", "Enxugar", b => Trim());
        rr = Ui.AddRow(MemRows, "Limpar o cache sozinho", "Com o Doka aberto (pode ficar minimizado), esvazia o cache quando a memória livre cai abaixo de 1,5 GB.");
        var autoMem = Ui.Switch(Doka.S.AutoMem); autoMem.Click += (s, e) => { Doka.S.AutoMem = autoMem.IsChecked == true; Doka.SaveSettings(); }; rr.Slot.Content = autoMem;
        BtnProcRefresh.Click += (s, e) => UpdateProcList();
        p = Ui.Section(GameHost, "Modo Jogo automático");
        rr = Ui.AddRow(p, "Ligar sozinho com estes jogos", "Com o Doka aberto (pode ficar na bandeja), o Modo Jogo liga quando um jogo da lista abre e desliga quando ele fecha.");
        var autoGame = Ui.Switch(Doka.S.AutoGame); autoGame.Click += (s, e) => { Doka.S.AutoGame = autoGame.IsChecked == true; Doka.SaveSettings(); UpdateGameCard(); }; rr.Slot.Content = autoGame;
        GameList.Panel = Ui.SubGroup(GameHost); UpdateNameList(GameList);
        p = Ui.Section(GameHost, "Ao ligar o Modo Jogo");
        rr = Ui.AddRow(p, "Relógio do Windows em 0,5 ms", "O Windows passa a contar o tempo de 15,6 ms para 0,5 ms. Em vários jogos deixa os frames mais estáveis e o mouse mais imediato. Volta ao normal ao desligar.");
        var timerSw = Ui.Switch(Doka.S.Timer);
        timerSw.Click += (s, e) => { Doka.S.Timer = timerSw.IsChecked == true; Doka.SaveSettings(); if (game != null) DokaNative.SetTimerResolution(Doka.S.Timer); };
        rr.Slot.Content = timerSw;
        KillList.Panel = Ui.Section(GameHost, "Fechar ao ligar o Modo Jogo"); UpdateNameList(KillList);

        // ── Ferramentas ──
        BuildTools();

        // ── Disco ──
        DiskHealthPanel = Ui.Section(DiskHost, "Saúde dos discos");
        Ui.AddRow(DiskHealthPanel, "Lendo os discos...", "");
        p = Ui.Section(DiskHost, "Analisar");
        foreach (var d in DriveInfo.GetDrives().Where(x => x.DriveType == DriveType.Fixed && x.IsReady))
        {
            string root = d.Name;
            var r = Ui.ButtonRow(p, "", Doka.F("{0:N0} GB livres de {1:N0} GB. A análise leva de alguns segundos a alguns minutos.", d.AvailableFreeSpace / 1073741824.0, d.TotalSize / 1073741824.0), "Analisar", b => StartDiskScan(root));
            r.Title.Text = Doka.T("Unidade") + " " + root.TrimEnd('\\');
        }

        // ── Ajustes ──
        BuildSettings();

        // ── janela ──
        AppIcon = System.Drawing.Icon.ExtractAssociatedIcon(Doka.ExePath);
        W.Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(AppIcon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        foreach (string n in new[] { "Home", "Clean", "Tweaks", "Perf", "Startup", "Disk", "Tools", "Settings" })
        {
            string nav = "Nav" + n; PageMap[nav] = F<FrameworkElement>("Page" + n);
            F<RadioButton>(nav).Checked += (s, e) => OnNav(nav);
        }
        BtnMin.Click += (s, e) => W.WindowState = WindowState.Minimized;
        BtnMax.Click += (s, e) => W.WindowState = W.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        BtnClose.Click += (s, e) => W.Close();
        W.StateChanged += (s, e) =>
        {
            bool max = W.WindowState == WindowState.Maximized;
            Root.Margin = new Thickness(max ? 7 : 0);      // maximizada, a janela passa 7px da borda da tela
            BtnMax.Content = ((char)(max ? 0xE923 : 0xE922)).ToString();
            if (W.WindowState == WindowState.Minimized && Tray != null)      // minimizar esconde; o icone perto do relogio abre de novo
            {
                W.Hide();
                if (!trayTipShown) { trayTipShown = true; Tray.ShowBalloonTip(3000, "Doka", Doka.T("Continuo aqui, perto do relógio. Dois cliques para abrir."), System.Windows.Forms.ToolTipIcon.None); }
            }
        };
        BtnActivity.Click += (s, e) => ShowLog(LogPanel.Visibility != Visibility.Visible);
        BtnLogMax.Click += (s, e) => SetLogMax(!logMax);
        BtnLogClear.Click += (s, e) => { LogBox.Clear(); logLen = 0; };
        AdminText.Text = Doka.T(new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator)
            ? "Administrador" : "Sem administrador: parte das funções vai falhar");

        UpdateLive(); UpdateDisk(); UpdatePlanUi(); UpdateCleanHist(); UpdateGameCard();

        Timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        Timer.Tick += (s, e) => OnTick();
        // Primeira vez que a janela aparece: analisa a limpeza (aberto escondido no boot, so quando a pessoa abrir).
        W.ContentRendered += (s, e) =>
        {
            if (scanned) return; scanned = true; UpdateSysInfo(); UpdateDisk(); StartScan();
            Compact();
        };
        // Com uma tarefa em andamento a janela nao fecha: o comando ficaria rodando escondido.
        W.Closing += (s, e) =>
        {
            if (Doka.Busy) { e.Cancel = true; StatusText.Text = Doka.T("Espere a tarefa terminar para fechar."); return; }
            if (game != null) SetGameMode(false);      // fechar devolve plano, relogio e prioridades
        };
        W.Closed += (s, e) =>
        {
            Timer.Stop(); DokaNative.StopHotkey();
            if (Tray != null) { Tray.Visible = false; Tray.Dispose(); Tray = null; }
            Wpf.Shutdown();
        };
    }
    static bool trayTipShown;
    // Devolve ao Windows a memoria que sobrou da montagem e da analise (o .NET guarda para reusar; aqui nao vai precisar).
    static void Compact()
    {
        System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
    }

    static void OnNav(string nav)
    {
        foreach (var kv in PageMap) kv.Value.Visibility = kv.Key == nav ? Visibility.Visible : Visibility.Collapsed;
        Ui.FadeIn(PageMap[nav]);
        if (nav == "NavPerf") { UpdatePlanUi(); UpdateProcList(); }
        if (nav == "NavStartup") UpdateStartupList();
        if (nav == "NavTools" && !bloatRead) { bloatRead = true; UpdateBloatList(); }
        if (nav == "NavDisk" && !healthRead) { healthRead = true; UpdateDiskHealth(); }
    }

    // Leituras leves a cada 1,5 s. Escondido perto do relogio, so o que precisa rodar em segundo plano.
    static void OnTick()
    {
        tick++;
        if (showEvent != null && showEvent.WaitOne(0)) ShowMain();      // alguem abriu o Doka de novo
        UpdateHotkey();
        bool visible = W.IsVisible && W.WindowState != WindowState.Minimized;
        if (Doka.Busy) return;
        if ((game != null || Doka.S.AutoGame) && tick % 2 == 0) UpdateGameMode();
        if (tick >= 40 && tick % 200 == 0 && WeeklyDue()) QuietClean();
        if (UpdateRepo != "" && tick % 2400 == 20 && game == null)      // 30 s depois de abrir e depois a cada hora: no maximo uma procura por dia
        {
            DateTime last;
            if (!DateTime.TryParse(Doka.S.LastUpdate, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out last) || (DateTime.Now - last).TotalHours >= 24) CheckUpdate(true);
        }
        if (!visible && !Doka.S.AutoMem) return;      // escondido: nao gasta nada
        UpdateLive();
        if (visible)
        {
            UpdateGpu();
            if (tick % 2 == 0) UpdatePing();
            if (tick % 10 == 0) UpdateDisk();
        }
    }

    static void StartBackground()
    {
        InitTray(); Timer.Start(); RepairAutoStart();
        if (Doka.S.Hotkey && !SetHotkey(true)) { HotkeySwitch.IsChecked = false; Doka.Log(Doka.T("Atalho Ctrl+Alt+M: outro programa já usa essa combinação.")); }
    }

    // ── atividade (painel recolhivel) ──
    static string lastLine = ""; static int logLen; static bool logMax; static double logHeight = 220;
    static void AppendLog(string s)
    {
        if (logLen > 200000) { LogBox.Text = LogBox.Text.Substring(LogBox.Text.Length - 100000); logLen = 100000; }      // nao cresce sem limite
        LogBox.AppendText(s + "\r\n"); LogBox.ScrollToEnd();
        logLen += s.Length + 2;
        if (s.Trim() != "") { lastLine = s.Trim(); if (!Doka.Busy) StatusText.Text = lastLine; }
    }
    static void SaveLogHeight() { if (RowLog.Height.IsAbsolute && RowLog.Height.Value >= 90) logHeight = RowLog.Height.Value; }
    static void ShowLog(bool open)
    {
        if (open == (LogPanel.Visibility == Visibility.Visible)) return;      // ja esta como pedido: nao mexe no tamanho ajustado
        if (logMax) SetLogMax(false);
        if (!open) SaveLogHeight();
        var vis = open ? Visibility.Visible : Visibility.Collapsed;
        LogPanel.Visibility = vis; Splitter.Visibility = vis;
        RowLog.MinHeight = open ? 90 : 0;
        RowLog.Height = new GridLength(open ? logHeight : 0);
        RowPages.Height = new GridLength(1, GridUnitType.Star);
        BtnActivity.Content = Doka.T(open ? "Fechar atividade" : "Atividade");
    }
    static void SetLogMax(bool max)
    {
        if (max) SaveLogHeight();
        Pages.Visibility = max ? Visibility.Collapsed : Visibility.Visible;
        RowPages.Height = max ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        RowLog.Height = max ? new GridLength(1, GridUnitType.Star) : new GridLength(logHeight);
        logMax = max;
        BtnLogMax.Content = ((char)(max ? 0xE73F : 0xE740)).ToString();
        BtnLogMax.ToolTip = Doka.T(max ? "Recolher" : "Expandir");
    }

    // ── Ferramentas ──
    class Tool { public string Name, Btn, Desc, Confirm; public bool Quiet; public Action Run; }
    static void BuildTools()
    {
        var unicode = System.Text.Encoding.Unicode;
        var sections = new[] {
            new { Title = "Verificar e consertar", Items = new[] {
                new Tool { Name = "Arquivos do sistema", Btn = "Verificar", Desc = "Confere e conserta arquivos do Windows corrompidos (sfc /scannow). Leva de 5 a 15 minutos.", Run = () => Doka.RunCmd("sfc.exe", "/scannow", unicode) },
                new Tool { Name = "Imagem do Windows", Btn = "Reparar", Desc = "Baixa da Microsoft o que estiver danificado (DISM RestoreHealth). Precisa de internet.", Run = () => Doka.RunCmd("Dism.exe", "/Online /Cleanup-Image /RestoreHealth") },
                new Tool { Name = "Disco", Btn = "Verificar", Desc = "Procura erros no sistema de arquivos sem reiniciar (chkdsk /scan). Só verifica, não altera nada.", Run = () => Doka.RunCmd("chkdsk.exe", Doka.SysDrive + " /scan") } } },
            new { Title = "Manutenção", Items = new[] {
                new Tool { Name = "Componentes antigos do Windows", Btn = "Limpar", Desc = "Remove versões de atualizações já substituídas. Pode liberar alguns GB.", Run = () => Doka.RunCmd("Dism.exe", "/Online /Cleanup-Image /StartComponentCleanup") },
                new Tool { Name = "Unidade do sistema", Btn = "Otimizar", Desc = "Faz TRIM se for SSD ou desfragmenta se for HD. O Windows escolhe o método certo.", Run = () => Doka.RunCmd("defrag.exe", Doka.SysDrive + " /O") },
                new Tool { Name = "Cache de DNS", Btn = "Limpar", Desc = "Resolve sites e jogos que não conectam por causa de endereço antigo guardado.", Run = () => Doka.RunCmd("ipconfig.exe", "/flushdns") } } },
            new { Title = "Rede", Items = new[] {
                new Tool { Name = "DNS mais rápido", Btn = "Medir", Quiet = true, Desc = "Compara Cloudflare, Google, Quad9, OpenDNS e o DNS atual da sua conexão. Você escolhe qual usar; dá para voltar ao original.", Run = ShowDnsResults },
                new Tool { Name = "Teste de ping", Btn = "Testar", Desc = "Mede dez vezes o tempo de resposta até a Cloudflare (1.1.1.1) e mostra a média e as perdas.", Run = () => Doka.RunCmd("PING.EXE", "1.1.1.1 -n 10", null, false) },
                new Tool { Name = "Redefinir a rede do Windows", Btn = "Redefinir", Desc = "Para quando a internet quebra de vez: volta Winsock e TCP/IP ao padrão. Exige reiniciar.",
                    Confirm = "As configurações de rede do Windows voltam ao padrão. Isso conserta conexão quebrada, mas apaga IP fixo e pode exigir reconfigurar VPN. Depois é preciso reiniciar o PC.",
                    Run = () => { Doka.RunCmd("netsh.exe", "winsock reset"); Doka.RunCmd("netsh.exe", "int ip reset"); Doka.RunCmd("ipconfig.exe", "/flushdns"); } } } },
            new { Title = "Sistema", Items = new[] {
                new Tool { Name = "Ponto de restauração", Btn = "Criar agora", Desc = "Guarda o estado atual do Windows para poder voltar atrás depois.", Run = () => Tweaks.NewRestorePoint() },
                new Tool { Name = "Programas que abrem com o Windows", Btn = "Abrir", Quiet = true, Desc = "Vai para a tela Inicialização, onde dá para desligar o que você não usa.", Run = () => F<RadioButton>("NavStartup").IsChecked = true } } },
        };
        foreach (var sec in sections)
        {
            var p = Ui.Section(ToolHost, sec.Title);
            foreach (var tool in sec.Items)
            {
                var t = tool;
                var r = Ui.AddRow(p, t.Name, t.Desc);
                var b = Ui.Btn(t.Btn); b.MinWidth = 96;
                b.Click += (s, e) =>
                {
                    if (t.Quiet) { t.Run(); return; }
                    if (t.Confirm != null && !Ui.Ask(Doka.T(t.Name) + "?", t.Confirm, t.Btn)) return;
                    ShowLog(true);
                    Doka.Log(""); Doka.Log(Doka.T(t.Name)); StatusText.Text = Doka.T(t.Name) + "...";
                    Doka.Work(() => { Doka.CmdErrors = 0; t.Run(); Doka.Log(Doka.T(t.Name) + ": " + Doka.T(Doka.CmdErrors == 0 ? "concluído." : "terminou com erro (veja acima).")); });
                };
                r.Slot.Content = b;
            }
            if (sec.Title == "Rede") { DnsPanel = Ui.SubGroup(ToolHost); ((FrameworkElement)DnsPanel.Parent).Visibility = Visibility.Collapsed; }      // resultado do teste de DNS
        }
        BloatPanel = Ui.Section(ToolHost, "Apps que vêm com o Windows");
        Ui.AddRow(BloatPanel, "Lendo os apps instalados...", "");
    }

    // ── Ajustes ──
    static void BuildSettings()
    {
        var p = Ui.Section(SettingsHost, "Segundo plano");
        var r = Ui.AddRow(p, "Abrir com o Windows", "Abre escondido perto do relógio quando você entra no Windows, para o Modo Jogo automático, o atalho e a limpeza semanal funcionarem sem lembrar de abrir.");
        var auto = Ui.Switch(false);
        auto.Click += (s, e) =>
        {
            bool want = auto.IsChecked == true;
            Doka.Work(() =>
            {
                try { SetAutoStart(want); Doka.Log(Doka.T("Abrir com o Windows:") + " " + Doka.T(want ? "ligado" : "desligado")); }
                catch (Exception ex) { Doka.Log(Doka.T("Abrir com o Windows:") + " " + Doka.T("falhou") + " (" + ex.Message + ")"); }
            });
            auto.IsChecked = AutoStartTarget() != null;
        };
        r.Slot.Content = auto;
        W.ContentRendered += (s, e) => auto.IsChecked = AutoStartTarget() != null;
        auto.IsChecked = AutoStartTarget() != null;
        r = Ui.AddRow(p, "Atalho Ctrl+Alt+M", "Limpa o cache da memória de qualquer lugar, até no meio do jogo em tela cheia. Um bipe confirma.");
        HotkeySwitch = Ui.Switch(Doka.S.Hotkey);
        HotkeySwitch.Click += (s, e) =>
        {
            bool on = HotkeySwitch.IsChecked == true;
            if (on && !SetHotkey(true)) { on = false; HotkeySwitch.IsChecked = false; Doka.Log(Doka.T("Atalho Ctrl+Alt+M: outro programa já usa essa combinação.")); }
            else if (!on) SetHotkey(false);
            else Doka.Log(Doka.T("Atalho Ctrl+Alt+M ligado."));
            Doka.S.Hotkey = on; Doka.SaveSettings();
        };
        r.Slot.Content = HotkeySwitch;
        r = Ui.AddRow(p, "Limpar sozinho toda semana", "Roda a limpeza padrão quando a última tem 7 dias ou mais, em silêncio, e avisa quanto liberou.");
        var weekly = Ui.Switch(Doka.S.AutoClean); weekly.Click += (s, e) => { Doka.S.AutoClean = weekly.IsChecked == true; Doka.SaveSettings(); }; r.Slot.Content = weekly;

        // Idioma: troca e reabre o Doka.
        p = Ui.Section(SettingsHost, "Idioma");
        r = Ui.AddRow(p, "Idioma do Doka", "Ao trocar, o Doka fecha e abre de novo no idioma escolhido.");
        Func<string, string, Button> langBtn = (code, label) =>
        {
            var b = Ui.Btn(label, (Doka.En ? "en" : "pt") == code ? "Primary" : "Ghost");
            b.Click += (s, e) => { if ((Doka.En ? "en" : "pt") != code) SwitchLanguage(code); };
            return b;
        };
        r.Slot.Content = Ui.Buttons(langBtn("pt", "Português"), langBtn("en", "English"));

        p = Ui.Section(SettingsHost, "Sobre");
        r = Ui.ButtonRow(p, "", "Backup dos tweaks e preferências ficam na pasta do Doka. Desligar um tweak volta o valor guardado lá.", "Abrir pasta",
            b => { Directory.CreateDirectory(Doka.DataDir); Process.Start("explorer.exe", "\"" + Doka.DataDir + "\""); });
        r.Title.Text = "Doka " + AppVersion().ToString(3);
        if (UpdateRepo != "")
            UpdateRow = Ui.ButtonRow(p, "Versão nova", "O Doka procura sozinho uma vez por dia e avisa perto do relógio.", "Procurar",
                b => { if (b.Tag is string) Process.Start((string)b.Tag); else CheckUpdate(false); });
    }
    static void SwitchLanguage(string code)
    {
        if (Doka.Busy) return;
        Doka.S.Lang = code; Doka.SaveSettings();
        if (game != null) SetGameMode(false);
        if (single != null) { single.ReleaseMutex(); single.Dispose(); single = null; }
        Process.Start(Doka.ExePath, "--restart" + (W.IsVisible ? "" : " --tray"));
        W.Close();
    }

    // ── teste: salva um PNG de cada tela (DOKA_SHOTS=pasta) ──
    static void Shots(string dir)
    {
        W.WindowStartupLocation = WindowStartupLocation.Manual; W.Left = -4000; W.Top = 0; W.Width = 1080; W.Height = 1000;
        W.ShowActivated = false; W.ShowInTaskbar = false;
        Root.Background = Brushes.Black;
        W.Show();
        Doka.Wait(() => scanned); for (int i = 0; i < 16; i++) { tick = i * 6; UpdateLive(); UpdateGpu(); UpdatePing(); Doka.Pump(); Thread.Sleep(300); Doka.Pump(); }
        UpdateDisk();
        foreach (string n in (Environment.GetEnvironmentVariable("DOKA_PAGES") ?? "Home,Clean,Tweaks,Perf,Startup,Disk,Tools,Settings").Split(','))
        {
            F<RadioButton>("Nav" + n).IsChecked = true;
            for (int i = 0; i < 8; i++) { Thread.Sleep(60); Doka.Pump(); }
            var rtb = new RenderTargetBitmap((int)Root.ActualWidth, (int)Root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(Root);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = File.Create(System.IO.Path.Combine(dir, "Nav" + n + ".png"))) enc.Save(fs);
        }
        W.Close();
    }
}
