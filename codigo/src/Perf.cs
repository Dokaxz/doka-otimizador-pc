// Desempenho: numeros ao vivo, ping, plano de energia, memoria, prioridade, placa de video e Modo Jogo.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

public class Stat
{
    public TextBlock Cap, Big, Sub; public Canvas Canvas; public System.Windows.Shapes.Polyline Line; public System.Windows.Shapes.Polygon Area;
    public System.Windows.Shapes.Ellipse Dot; public Border Track, Fill;
    public List<double> Hist = new List<double>();
    public bool Warned;
}

static partial class App
{
    // ── cartoes ao vivo da tela Inicio ──
    static Stat StCpu, StGpu, StRam, StPing, StDisk, StProc;
    const int StatPoints = 40;
    static Stat AddStat(string caption, string sub, bool bar = false)
    {
        var card = (Border)Ui.Parse("Stat.xaml");
        var st = new Stat { Cap = (TextBlock)card.FindName("c"), Big = (TextBlock)card.FindName("n"), Sub = (TextBlock)card.FindName("s"),
            Canvas = (Canvas)card.FindName("g"), Line = (System.Windows.Shapes.Polyline)card.FindName("l"), Area = (System.Windows.Shapes.Polygon)card.FindName("a"),
            Dot = (System.Windows.Shapes.Ellipse)card.FindName("dot"), Track = (Border)card.FindName("bt"), Fill = (Border)card.FindName("bf") };
        st.Cap.Text = Doka.T(caption); st.Sub.Text = Doka.T(sub);
        if (bar) { st.Canvas.Visibility = Visibility.Collapsed; st.Track.Visibility = Visibility.Visible; }
        int i = StatGrid.Children.Count;      // linhas finas entre as celulas: direita nas duas primeiras colunas, embaixo na primeira linha
        card.BorderThickness = new Thickness(0, 0, i % 3 < 2 ? 1 : 0, i < 3 ? 1 : 0);
        StatGrid.Children.Add(card);
        return st;
    }
    // Acrescenta um ponto ao grafico. max = topo da escala; 0 = escala pelo que ja apareceu.
    static void Push(Stat st, double v, double max = 100)
    {
        var h = st.Hist;
        h.Add(v); if (h.Count > StatPoints) h.RemoveAt(0);
        double w = st.Canvas.ActualWidth, ht = st.Canvas.ActualHeight;
        if (w <= 0 || h.Count < 2) return;
        double min = 0;
        if (max <= 0)
        {
            min = h.Min(); max = h.Max();
            double pad = Math.Max((max - min) * 0.15, 1); min -= pad; max += pad;
        }
        double step = w / (StatPoints - 1), x0 = w - (h.Count - 1) * step, range = max - min;
        var pts = new PointCollection(h.Count);
        for (int i = 0; i < h.Count; i++)
        {
            double f = Math.Min(Math.Max((h[i] - min) / range, 0), 1);
            pts.Add(new Point(x0 + i * step, ht - 1 - f * (ht - 2)));
        }
        st.Line.Points = pts;
        // area embaixo da linha e um ponto no valor mais recente
        var area = new PointCollection(pts) { new Point(pts[pts.Count - 1].X, ht), new Point(pts[0].X, ht) };
        st.Area.Points = area;
        var last = pts[pts.Count - 1];
        Canvas.SetLeft(st.Dot, last.X - 2.5); Canvas.SetTop(st.Dot, last.Y - 2.5); st.Dot.Visibility = Visibility.Visible;
    }
    // Numero em alerta (laranja) quando passa do limite; volta ao branco quando normaliza.
    static readonly Brush WarnBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0x5C));
    static void Warn(Stat st, bool on)
    {
        if (st.Warned == on) return;
        st.Warned = on;
        st.Big.Foreground = on ? WarnBrush : Brushes.White;
        var stroke = on ? WarnBrush : new SolidColorBrush(Color.FromRgb(0xC8, 0xFF, 0x3D));
        st.Line.Stroke = stroke; st.Dot.Fill = stroke; st.Fill.Background = stroke;
        var c = ((SolidColorBrush)stroke).Color;
        st.Area.Fill = new LinearGradientBrush(Color.FromArgb(0x40, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B), 90);
    }

    static DateTime lastAutoMem = DateTime.MinValue;
    static void UpdateLive()
    {
        var m = DokaNative.Memory(); var cp = DokaNative.CacheAndProcesses();
        double tot = m[0] / 1073741824.0, avail = m[1] / 1073741824.0, used = tot - avail;
        double cache = Math.Min(cp[0] / 1073741824.0, avail), free = avail - cache;
        double cpu = DokaNative.Cpu();
        StCpu.Big.Text = string.Format(Doka.Culture, "{0:N0}%", cpu); Push(StCpu, cpu); Warn(StCpu, cpu >= 90);
        Warn(StRam, used / tot >= 0.9);
        StRam.Big.Text = string.Format(Doka.Culture, "{0:N1} GB", used);
        StRam.Sub.Text = Doka.F("em uso de {0:N0} GB", tot);
        Push(StRam, 100 * used / tot);
        StProc.Big.Text = cp[1].ToString(Doka.Culture); Push(StProc, cp[1], 0);
        MemColUsed.Width = new GridLength(used, GridUnitType.Star);
        MemColCache.Width = new GridLength(cache, GridUnitType.Star);
        MemColFree.Width = new GridLength(Math.Max(free, 0.01), GridUnitType.Star);
        MemUsedText.Text = Doka.F("Em uso  {0:N1} GB", used);
        MemCacheText.Text = Doka.F("Em cache  {0:N1} GB", cache);
        MemFreeText.Text = Doka.F("Livre  {0:N1} GB", free);
        HomeMemRow.Value.Text = Doka.F("{0:N1} GB em cache", cache);
        // limpeza automatica do cache: no maximo uma vez por minuto
        if (Doka.S.AutoMem && !Doka.Busy && free < 1.5 && cache > 1 && (DateTime.Now - lastAutoMem).TotalSeconds > 60)
        {
            lastAutoMem = DateTime.Now;
            if (DokaNative.PurgeCache()) Doka.Log(Doka.F("Cache da memória limpo sozinho ({0:N1} GB).", cache));
        }
    }
    static void UpdateDisk()
    {
        try
        {
            var d = new DriveInfo(Doka.SysDrive);
            StDisk.Big.Text = string.Format(Doka.Culture, "{0:N0} GB", d.AvailableFreeSpace / 1073741824.0);
            StDisk.Sub.Text = Doka.F("livres de {0:N0} GB", d.TotalSize / 1073741824.0);
            StDisk.Fill.Width = Math.Max(0, StDisk.Track.ActualWidth * (1 - (double)d.AvailableFreeSpace / d.TotalSize));
            Warn(StDisk, (double)d.AvailableFreeSpace / d.TotalSize < 0.1);
        }
        catch { }
    }
    // Latencia: um ping por vez para 1.1.1.1, disparado numa volta do relogio e lido na seguinte.
    static readonly Ping pinger = new Ping();
    static Task<PingReply> pingTask;
    static void UpdatePing()
    {
        if (pingTask != null)
        {
            if (!pingTask.IsCompleted) return;
            if (pingTask.Status == TaskStatus.RanToCompletion && pingTask.Result.Status == IPStatus.Success)
            {
                long ms = Math.Max(1, pingTask.Result.RoundtripTime);
                StPing.Big.Text = ms + " ms"; StPing.Sub.Text = Doka.T("ping até 1.1.1.1"); Push(StPing, ms, 0); Warn(StPing, ms >= 150);
            }
            else { StPing.Big.Text = "--"; StPing.Sub.Text = Doka.T("sem resposta"); Warn(StPing, true); }
            pingTask = null;
        }
        try { pingTask = pinger.SendPingAsync("1.1.1.1", 1000); } catch { }
    }
    static void UpdateSysInfo()
    {
        Doka.Work(() =>
        {
            string cpu = "", gpu = "", os = "";
            try
            {
                using (var s = new System.Management.ManagementObjectSearcher("SELECT Name FROM Win32_Processor"))
                    foreach (var o in s.Get()) { cpu = Regex.Replace(Doka.Str(o["Name"]), @"\s+", " ").Trim(); break; }
                using (var s = new System.Management.ManagementObjectSearcher("SELECT Name FROM Win32_VideoController"))
                    foreach (var o in s.Get()) { string n = Doka.Str(o["Name"]); if (!Regex.IsMatch(n, "Basic|Remote|Virtual|Mirror")) { gpu = n; break; } }
                using (var s = new System.Management.ManagementObjectSearcher("SELECT Caption, BuildNumber FROM Win32_OperatingSystem"))
                    foreach (var o in s.Get()) { os = Regex.Replace(Doka.Str(o["Caption"]), "^Microsoft ", "") + " · build " + Doka.Str(o["BuildNumber"]); break; }
            }
            catch { }
            Doka.UI(() => { HomePcRow.Title.Text = cpu + "  ·  " + gpu; HomePcRow.Desc.Text = os; });
        });
    }

    // ── memoria ──
    static void MemTask(string status, Func<double> measure, Func<object> act, Func<object, double, double, string> report)
    {
        Doka.Work(() =>
        {
            Doka.Status(Doka.T(status));
            double before = measure();
            object result = act();
            System.Threading.Thread.Sleep(400);
            Doka.Log(report(result, before / 1073741824.0, measure() / 1073741824.0));
        });
        UpdateLive();
    }
    static void CacheClean()
    {
        MemTask("Limpando o cache da memória...", () => DokaNative.CacheAndProcesses()[0], () => DokaNative.PurgeCache(),
            (ok, b, a) => (bool)ok ? Doka.F("Cache da memória limpo: {0:N1} GB antes, {1:N1} GB agora.", b, a) : Doka.T("Não foi possível limpar o cache da memória (precisa de administrador)."));
    }
    static void Trim()
    {
        MemTask("Enxugando os programas abertos...", () => DokaNative.Memory()[1], () => DokaNative.TrimWorkingSets(),
            (n, b, a) => Doka.F("Programas enxugados ({0}): memória disponível foi de {1:N1} GB para {2:N1} GB.", n, b, a));
    }

    // ── plano de energia ──
    // Guid = plano padrao do Windows; Alt = copia criada pelo Doka quando o padrao nao existe no PC.
    class Plan { public string Key, Label, Guid, Alt; }
    static readonly Plan[] Plans = {
        new Plan { Key = "PlanSaver", Label = "Economia", Guid = "a1841308-3541-4fab-bc81-f71556f20b4a", Alt = "d0ca0125-0000-4000-8000-000000000001" },
        new Plan { Key = "PlanBalanced", Label = "Equilibrado", Guid = "381b4222-f694-41f0-9685-ff5bb260df2e", Alt = "d0ca0125-0000-4000-8000-000000000002" },
        new Plan { Key = "PlanHigh", Label = "Alto desempenho", Guid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", Alt = "d0ca0125-0000-4000-8000-000000000003" },
        new Plan { Key = "PlanUltra", Label = "Desempenho máximo", Guid = "e9a42b02-d5df-448d-aa00-03f14749eb61", Alt = "d0ca0125-0000-4000-8000-000000000004" },
    };
    static readonly Regex GuidRx = new Regex(@"[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}");
    static string Powercfg(string args)
    {
        var psi = new ProcessStartInfo(Path.Combine(Doka.Sys32, "powercfg.exe"), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        using (var p = Process.Start(psi)) { string o = p.StandardOutput.ReadToEnd(); p.WaitForExit(); lastExit = p.ExitCode; return o; }
    }
    static int lastExit;
    static string ActivePlan() { return GuidRx.Match(Powercfg("/getactivescheme")).Value.ToLowerInvariant(); }
    static void UpdatePlanUi()
    {
        string o = Powercfg("/getactivescheme");
        string guid = GuidRx.Match(o).Value.ToLowerInvariant(), label = null;
        foreach (var p in Plans)
        {
            bool on = guid == p.Guid || guid == p.Alt;
            Ui.Find<RadioButton>(p.Key).IsChecked = on;
            if (on) label = Doka.T(p.Label);
        }
        if (label == null) label = Regex.Match(o, @"\((.+)\)").Groups[1].Value + " " + Doka.T("(personalizado)");
        PlanText.Text = Doka.T("Ativo agora:") + " " + label;
        HomePlanRow.Value.Text = label;
    }
    static void SetPlan(string key)
    {
        var p = Plans.First(x => x.Key == key);
        try
        {
            string list = Powercfg("/list").ToLowerInvariant();
            string target = list.Contains(p.Guid) ? p.Guid : list.Contains(p.Alt) ? p.Alt : null;
            if (target == null) { Powercfg("-duplicatescheme " + p.Guid + " " + p.Alt); target = p.Alt; }
            Powercfg("/setactive " + target);
            if (lastExit != 0) throw new Exception(Doka.T("o Windows recusou esse plano neste PC"));
            Doka.Log(Doka.T("Plano de energia:") + " " + Doka.T(p.Label));
        }
        catch (Exception e) { Doka.Log(Doka.T("Plano de energia:") + " " + Doka.T("falhou") + " (" + e.Message + ")"); }
        UpdatePlanUi();
    }

    // ── prioridade ──
    static readonly Dictionary<int, ProcessPriorityClass> prio = new Dictionary<int, ProcessPriorityClass>();      // id -> prioridade antes de ir para Alta
    static void UpdateProcList()
    {
        ProcList.Children.Clear();
        string[] skip = { "explorer", "TextInputHost", "ApplicationFrameHost", "SystemSettings", "Taskmgr", "ShellExperienceHost", "SearchUI", "SearchApp" };
        int me = Process.GetCurrentProcess().Id;
        var procs = Process.GetProcesses().Where(p => { try { return p.Id != me && p.MainWindowTitle != "" && !skip.Contains(p.ProcessName); } catch { return false; } })
            .OrderByDescending(p => p.WorkingSet64).Take(12).ToList();
        foreach (var p in procs)
        {
            bool high = false;
            try { high = p.PriorityClass == ProcessPriorityClass.High; } catch { }
            var r = Ui.AddRow(ProcList, p.MainWindowTitle, string.Format(Doka.Culture, "{0}.exe · {1:N0} MB", p.ProcessName, p.WorkingSet64 / 1048576.0));
            r.Title.Text = p.MainWindowTitle;
            var sw = Ui.Switch(high); int id = p.Id;
            sw.Click += (s, e) =>
            {
                try
                {
                    var q = Process.GetProcessById(id);
                    if (sw.IsChecked == true) { prio[id] = q.PriorityClass; q.PriorityClass = ProcessPriorityClass.High; }
                    else
                    {
                        ProcessPriorityClass orig;
                        q.PriorityClass = prio.TryGetValue(id, out orig) && orig != ProcessPriorityClass.High ? orig : ProcessPriorityClass.Normal;
                        prio.Remove(id);
                    }
                    Doka.Log(Doka.F("Prioridade de {0}.exe: {1}", q.ProcessName, Doka.T(sw.IsChecked == true ? "alta" : "normal")));
                }
                catch { sw.IsChecked = !(sw.IsChecked == true); Doka.Log(Doka.T("Não deu para mudar a prioridade: o programa é protegido ou tem anti-cheat.")); }
            };
            r.Slot.Content = sw;
        }
        if (procs.Count == 0) Ui.AddRow(ProcList, "Nenhum programa com janela aberto agora", "");
    }

    // ── placa de video ──
    static readonly string NvSmi = File.Exists(Path.Combine(Doka.Sys32, "nvidia-smi.exe")) ? Path.Combine(Doka.Sys32, "nvidia-smi.exe") : null;
    static Process smi; static int gpuTemp; static bool smiBroken;
    static void UpdateGpu()
    {
        double g = DokaNative.Gpu();
        if (g < 0) { StGpu.Big.Text = "--"; StGpu.Sub.Text = Doka.T("indisponível"); return; }
        StGpu.Big.Text = string.Format(Doka.Culture, "{0:N0}%", g); Push(StGpu, g);
        // Temperatura: so em placas NVIDIA, pelo nvidia-smi do driver; roda em paralelo e e lido na volta seguinte.
        if (NvSmi != null && !smiBroken)
        {
            if (smi != null && smi.HasExited)
            {
                var m = Regex.Match(smi.StandardOutput.ReadToEnd(), @"\d+");
                if (m.Success) gpuTemp = int.Parse(m.Value);
                smi.Dispose(); smi = null;
            }
            if (smi == null && tick % 6 == 0)
                try
                {
                    smi = Process.Start(new ProcessStartInfo(NvSmi, "--query-gpu=temperature.gpu --format=csv,noheader,nounits") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });
                }
                catch { smiBroken = true; }
        }
        StGpu.Sub.Text = gpuTemp > 0 ? Doka.T("em uso") + " · " + gpuTemp + " °C" : Doka.T("em uso");
        Warn(StGpu, gpuTemp >= 85);
    }

    // ── Modo Jogo ──
    // Ligado: plano Desempenho maximo, relogio em 0,5 ms, programas da lista fechados, cache limpo e prioridade alta para o jogo.
    // Desligado (ou ao fechar o app): plano, relogio e prioridades voltam ao que eram.
    class GameState { public string Plan, Auto; public Dictionary<int, ProcessPriorityClass> Boosted = new Dictionary<int, ProcessPriorityClass>(); public HashSet<int> Tried = new HashSet<int>(); }
    static GameState game; static bool gameSnooze;
    static void UpdateGameCard()
    {
        GameSwitch.IsChecked = game != null;
        // ligado: borda e titulo no destaque e um brilho suave por baixo do cartao
        var accent = Color.FromRgb(0xC8, 0xFF, 0x3D);
        GameCard.BorderBrush = game != null ? new SolidColorBrush(accent) : new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x1E));
        GameCard.Effect = game != null ? new System.Windows.Media.Effects.DropShadowEffect { Color = accent, BlurRadius = 28, ShadowDepth = 4, Direction = 270, Opacity = 0.22 } : null;
        GameBig.Foreground = game != null ? new SolidColorBrush(accent) : Brushes.White;
        GameBig.Text = game == null ? Doka.T("Desligado") : game.Auto != null ? Doka.T("Ligado") + " · " + game.Auto : Doka.T("Ligado");
        string idle = Doka.T("Limpa o cache da memória, usa o plano Desempenho máximo e dá prioridade alta ao jogo. Ao desligar, volta tudo.");
        GameSub.Text = game == null
            ? (Doka.S.AutoGame && Doka.S.Games.Count > 0 ? idle + " " + Doka.F("Liga sozinho com {0} {1} da sua lista.", Doka.S.Games.Count, Doka.Plural(Doka.S.Games.Count, "jogo", "jogos")) : idle)
            : game.Auto != null ? Doka.T("Ligou sozinho quando o jogo abriu e desliga quando ele fechar.")
            : Doka.T("Plano Desempenho máximo, cache da memória limpo e prioridade alta para o jogo em tela cheia.");
    }
    static void SetGameMode(bool on, string auto = null)
    {
        if (on == (game != null)) return;
        if (on)
        {
            game = new GameState { Plan = ActivePlan(), Auto = auto };
            if (Doka.S.Timer) Doka.Log(Doka.F("Modo Jogo: relógio do Windows em {0:N1} ms.", DokaNative.SetTimerResolution(true)));
            CloseKillList();
            SetPlan("PlanUltra");
            string now = ActivePlan();
            if (now != Plans[3].Guid && now != Plans[3].Alt) SetPlan("PlanHigh");
            DokaNative.PurgeCache();
            Doka.Log(auto != null ? Doka.F("Modo Jogo ligado sozinho: {0} abriu.", auto) : Doka.T("Modo Jogo ligado: cache da memória limpo; o jogo em tela cheia vai ganhar prioridade alta."));
            if (auto != null) ShowTip(Doka.F("Modo Jogo ligado para {0}.", auto));
        }
        else
        {
            var g = game; game = null;
            gameSnooze = true;      // desligado com o jogo aberto: nao religa sozinho ate esse jogo fechar
            if (!string.IsNullOrEmpty(g.Plan)) Powercfg("/setactive " + g.Plan);
            DokaNative.SetTimerResolution(false);
            foreach (var kv in g.Boosted) try { Process.GetProcessById(kv.Key).PriorityClass = kv.Value; } catch { }
            UpdatePlanUi();
            Doka.Log(Doka.T("Modo Jogo desligado: plano de energia e prioridades de volta ao que eram."));
        }
        UpdateGameCard();
        UpdateLive();
    }
    // Fecha os programas da lista: pede para a janela fechar (o programa salva o que precisa); o que nao tem janela e encerrado.
    static void CloseKillList()
    {
        if (Doka.S.Kill.Count == 0) return;
        var closed = new List<string>();
        int me = Process.GetCurrentProcess().Id;
        foreach (string n in Doka.S.Kill)
            foreach (var p in Process.GetProcessesByName(n))
            {
                if (Doka.IsProtected(p.ProcessName) || Doka.S.Games.Contains(p.ProcessName, StringComparer.OrdinalIgnoreCase) || p.Id == me) continue;
                try
                {
                    if (!(p.MainWindowHandle != IntPtr.Zero && p.CloseMainWindow() && p.WaitForExit(2500))) p.Kill();
                    if (!closed.Contains(p.ProcessName)) closed.Add(p.ProcessName);
                }
                catch { }
            }
        if (closed.Count > 0) Doka.Log(Doka.T("Modo Jogo: fechou") + " " + string.Join(", ", closed) + ".");
    }
    // Prioridade alta, uma tentativa por processo (jogos com anti-cheat recusam e nao adianta insistir).
    static void Boost(Process p)
    {
        if (game == null || p.Id == Process.GetCurrentProcess().Id || !game.Tried.Add(p.Id)) return;
        try
        {
            var orig = p.PriorityClass;
            if (orig != ProcessPriorityClass.High && orig != ProcessPriorityClass.RealTime)
            {
                p.PriorityClass = ProcessPriorityClass.High;
                game.Boosted[p.Id] = orig;
                Doka.Log(Doka.F("Modo Jogo: prioridade alta para {0}.exe", p.ProcessName));
            }
        }
        catch { }
    }
    // Chamado a cada 3 s: liga/desliga sozinho pela lista e da prioridade ao jogo.
    static void UpdateGameMode()
    {
        var running = new List<Process>();
        if (Doka.S.AutoGame && Doka.S.Games.Count > 0)
        {
            foreach (string n in Doka.S.Games) running.AddRange(Process.GetProcessesByName(n));
            if (running.Count == 0) gameSnooze = false;
            if (running.Count > 0 && game == null && !gameSnooze) SetGameMode(true, running[0].ProcessName);
            else if (running.Count == 0 && game != null && game.Auto != null) { SetGameMode(false); return; }
        }
        if (game == null) return;
        foreach (var p in running) Boost(p);
        int id = DokaNative.ForegroundFullscreenPid();
        if (id > 0) try { Boost(Process.GetProcessById(id)); } catch { }
    }
}
