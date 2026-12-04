// Telas: limpeza, tweaks, listas do Modo Jogo, DNS, inicializacao, disco, saude dos discos e apps do Windows.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

static partial class App
{
    // ═════════ LIMPEZA ═════════
    static List<Row> CleanRows = new List<Row>();
    static List<int> CheckedGroups() { return Enumerable.Range(0, CleanRows.Count).Where(i => CleanRows[i].Check.IsChecked == true).ToList(); }
    static void ShowCleanResult(CleanStats t, bool dry)
    {
        CountUp(CleanBig, t.Bytes);
        CleanSub.Text = dry ? Doka.F("para liberar em {0:N0} arquivos de cache, log e temporários.", t.Files)
                            : Doka.F("liberados agora, {0:N0} arquivos apagados", t.Files) + (t.Skipped > 0 ? " " + Doka.F("({0:N0} em uso, pulados)", t.Skipped) : "") + ".";
        CleanTotal.Text = (dry ? Doka.T("Dá para liberar") : Doka.T("Liberado:")) + " " + Doka.Size(t.Bytes);
    }
    // O numero sobe ate o valor em 600 ms, desacelerando no fim. Sem animacoes do Windows, aparece direto.
    static System.Windows.Threading.DispatcherTimer countTimer;
    static void CountUp(TextBlock tb, long bytes)
    {
        if (countTimer != null) countTimer.Stop();
        if (!Ui.Motion || bytes <= 0) { tb.Text = Doka.Size(bytes); return; }
        var start = DateTime.Now;
        countTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        countTimer.Tick += (s, e) =>
        {
            double f = Math.Min(1, (DateTime.Now - start).TotalMilliseconds / 600.0);
            double ease = 1 - Math.Pow(1 - f, 3);
            tb.Text = Doka.Size((long)(bytes * ease));
            if (f >= 1) ((System.Windows.Threading.DispatcherTimer)s).Stop();
        };
        countTimer.Start();
    }
    static CleanStats RunClean(bool dry, List<int> idx)
    {
        CleanStats t = null;
        Doka.Work(() => t = Clean.Run(dry, idx, (i, txt) => CleanRows[i].Value.Text = txt));
        return t;
    }
    static void StartScan() { var t = RunClean(true, CheckedGroups()); if (t != null) ShowCleanResult(t, true); }
    static void StartClean()
    {
        var idx = CheckedGroups();
        if (idx.Count == 0) return;
        string msg = Doka.T("Os caches, logs e temporários ligados serão apagados de vez. Saves, configurações e jogos instalados não são tocados.");
        string[] apps = { "steam", "EpicGamesLauncher", "RiotClientServices", "Battle.net", "EADesktop", "upc", "GalaxyClient", "FiveM", "RobloxPlayerBeta", "chrome", "msedge", "brave", "firefox", "Discord" };
        var running = apps.Where(a => Process.GetProcessesByName(a).Length > 0).ToList();
        if (running.Count > 0) msg += "\n\n" + Doka.F("Abertos agora: {0}. O que estiver em uso é pulado; feche-os para limpar tudo.", string.Join(", ", running));
        if (!Ui.Ask("Limpar agora?", msg, "Limpar")) return;
        var t = RunClean(false, idx);
        if (t == null) return;
        ShowCleanResult(t, false); AddCleanHistory(t); UpdateDisk();
    }
    // Sem perguntar nada, so com os grupos padrao (limpeza semanal automatica).
    static void QuietClean()
    {
        var t = RunClean(false, Enumerable.Range(0, Clean.Groups.Count).Where(i => Clean.Groups[i].Default).ToList());
        if (t == null) return;
        ShowCleanResult(t, false); AddCleanHistory(t); UpdateDisk();
        ShowTip(Doka.F("Limpeza automática: {0} liberados.", Doka.Size(t.Bytes)));
    }
    static void UpdateCleanHist()
    {
        DateTime last;
        if (!DateTime.TryParse(Doka.S.LastClean, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out last)) { CleanHist.Text = Doka.T("Nenhuma limpeza feita ainda."); return; }
        int days = (int)(DateTime.Now.Date - last.ToLocalTime().Date).TotalDays;
        string when = days <= 0 ? Doka.T("hoje") : days == 1 ? Doka.T("ontem") : Doka.F("há {0} dias", days);
        CleanHist.Text = Doka.F("Última limpeza {0} · {1} liberados em {2} {3}", when, Doka.Size(Doka.S.Freed), Doka.S.Cleans, Doka.Plural(Doka.S.Cleans, "limpeza", "limpezas"));
    }
    static void AddCleanHistory(CleanStats t)
    {
        Doka.S.Freed += t.Bytes; Doka.S.Cleans++;
        Doka.S.LastClean = DateTime.Now.ToString("o", CultureInfo.InvariantCulture);
        Doka.SaveSettings(); UpdateCleanHist();
    }

    // ═════════ TWEAKS ═════════
    static List<CheckBox> TweakSwitches = new List<CheckBox>();
    static bool restoreDone;
    // false = o ponto nao foi criado e a pessoa preferiu nao mudar nada sem ele.
    static bool ConfirmRestorePoint()
    {
        if (Doka.S.Restore == "ask")
        {
            bool yes = Ui.Ask("Criar um ponto de restauração antes?", "É uma cópia de segurança do Windows para voltar atrás se algo der errado.\n\nSua resposta fica salva e eu não pergunto de novo. Para mudar depois, use a primeira opção da tela Tweaks.", "Sim, criar", "Não, obrigado");
            Doka.S.Restore = yes ? "yes" : "no"; Doka.SaveSettings();
            RestoreSwitch.IsChecked = yes;
        }
        if (Doka.S.Restore == "yes" && !restoreDone)      // um por vez que o app abre
        {
            bool ok = false;
            Doka.Work(() => ok = Tweaks.NewRestorePoint());
            if (!ok && !Ui.Ask("Continuar sem ponto de restauração?", "Não foi possível criar o ponto de restauração (o motivo está na atividade). Se continuar, as mudanças são feitas sem essa cópia de segurança.", "Continuar", "Cancelar"))
                return false;
            restoreDone = true;
        }
        return true;
    }
    static void UpdateTweakCount() { HomeTweakRow.Value.Text = Doka.F("{0} de {1} ligados", TweakSwitches.Count(s => s.IsChecked == true), TweakSwitches.Count); }
    static void SwitchTweak(CheckBox sw)
    {
        var t = (Tweak)sw.Tag; bool want = sw.IsChecked == true;
        if (want && !ConfirmRestorePoint()) { sw.IsChecked = Tweaks.Test(t); return; }
        Doka.Work(() =>
        {
            try
            {
                if (want) Tweaks.Enable(t); else Tweaks.Disable(t);
                Doka.Log((want ? Doka.T("Ligado") : Doka.T("Desligado")) + ": " + Doka.T(t.Name) + (t.Reboot ? " " + Doka.T("(vale depois de reiniciar)") : ""));
            }
            catch (Exception e) { Doka.Log(Doka.T("Falhou") + ": " + Doka.T(t.Name) + " (" + e.Message + ")"); }
        });
        sw.IsChecked = Tweaks.Test(t);      // mostra o estado real, mesmo se algo falhou
        UpdateTweakCount();
    }
    // Leva varios tweaks ao estado pedido (nome -> ligado?), com uma unica confirmacao.
    static void SetTweakStates(Dictionary<string, bool> desired, string what)
    {
        var changes = TweakSwitches.Where(s => desired.ContainsKey(((Tweak)s.Tag).Name) && desired[((Tweak)s.Tag).Name] != Tweaks.Test((Tweak)s.Tag)).ToList();
        if (changes.Count == 0) { Doka.Log(Doka.T(what) + ": " + Doka.T("nada a mudar, os tweaks já estão assim.")); return; }
        int on = changes.Count(s => desired[((Tweak)s.Tag).Name]);
        var lines = changes.Take(10).Select(s => (desired[((Tweak)s.Tag).Name] ? Doka.T("Liga") : Doka.T("Desliga")) + ":  " + Doka.T(((Tweak)s.Tag).Name)).ToList();
        if (changes.Count > 10) lines.Add(Doka.F("e mais {0}.", changes.Count - 10));
        string msg = Doka.F("{0} tweaks vão mudar ({1} ligam, {2} desligam). Depois você ainda pode mudar cada um na lista.", changes.Count, on, changes.Count - on) + "\n\n" + string.Join("\n", lines);
        if (!Ui.Ask(Doka.T(what) + "?", msg, "Aplicar")) return;
        if (on > 0 && !ConfirmRestorePoint()) return;
        int fail = 0;
        var items = changes.Select(s => (Tweak)s.Tag).ToList();
        Doka.Work(() =>
        {
            foreach (var t in items)
            {
                Doka.Status(Doka.T("Aplicando:") + " " + Doka.T(t.Name));
                try { if (desired[t.Name]) Tweaks.Enable(t); else Tweaks.Disable(t); }
                catch (Exception e) { fail++; Doka.Log(Doka.T("Falhou") + ": " + Doka.T(t.Name) + " (" + e.Message + ")"); }
            }
        });
        foreach (var s in changes) s.IsChecked = Tweaks.Test((Tweak)s.Tag);
        Doka.Log(Doka.T(what) + ": " + Doka.F("{0} tweaks alterados", changes.Count - fail) + (fail > 0 ? ", " + Doka.F("{0} falharam", fail) : "") + ". " + Doka.T("Reinicie o PC para tudo valer."));
        UpdateTweakCount();
    }
    // level: 0 = padrao do Windows (tudo desligado), 1 = Equilibrado, 2 = Competitivo
    static void SetProfile(int level, string label)
    {
        var desired = new Dictionary<string, bool>();
        foreach (var sw in TweakSwitches)
        {
            string n = ((Tweak)sw.Tag).Name; int lv;
            if (level == 0) desired[n] = false;
            else if (Tweaks.ProfileLevel.TryGetValue(n, out lv)) desired[n] = lv <= level;
        }
        SetTweakStates(desired, Doka.T("Aplicar o perfil") + " " + Doka.T(label));
    }
    const string ConfigFilter = "Doka (*.doka.json)|*.doka.json";
    static void ExportConfig()
    {
        var dlg = new SaveFileDialog { Filter = ConfigFilter, FileName = "meu-setup.doka.json" };
        if (dlg.ShowDialog(W) != true) return;
        var tw = new Dictionary<string, object>();
        foreach (var sw in TweakSwitches) tw[((Tweak)sw.Tag).Name] = Tweaks.Test((Tweak)sw.Tag);      // nomes sempre em portugues: o arquivo vale nos dois idiomas
        try { Doka.WriteJson(dlg.FileName, new Dictionary<string, object> { { "app", "Doka" }, { "version", 1 }, { "tweaks", tw } }); Doka.Log(Doka.T("Configuração exportada:") + " " + dlg.FileName); }
        catch (Exception e) { Doka.Log(Doka.T("Não deu para salvar a configuração:") + " " + e.Message); }
    }
    // O arquivo importado e so "nome do tweak: ligado/desligado"; nomes desconhecidos e valores estranhos sao ignorados.
    static void ImportConfig()
    {
        var dlg = new OpenFileDialog { Filter = ConfigFilter };
        if (dlg.ShowDialog(W) != true) return;
        var j = new FileInfo(dlg.FileName).Length < 1 << 20 ? Doka.ReadJson(dlg.FileName) : null;
        var tw = j != null && Doka.Str(j.ContainsKey("app") ? j["app"] : null) == "Doka" && j.ContainsKey("tweaks") ? j["tweaks"] as Dictionary<string, object> : null;
        if (tw == null) { Doka.Log(Doka.T("Esse arquivo não é uma configuração do Doka.")); return; }
        var known = TweakSwitches.Select(s => ((Tweak)s.Tag).Name).ToList();
        var desired = new Dictionary<string, bool>();
        foreach (var kv in tw) if (known.Contains(kv.Key) && kv.Value is bool) desired[kv.Key] = (bool)kv.Value;
        SetTweakStates(desired, "Importar a configuração");
    }

    // ═════════ LISTAS DO MODO JOGO ═════════
    // Games = ligam o modo sozinhos; Kill = o modo fecha ao ligar.
    class NameList { public string Key, Empty, More, Hint, Added, Pick; public StackPanel Panel; public List<string> Items { get { return Key == "Games" ? Doka.S.Games : Doka.S.Kill; } } }
    static readonly NameList GameList = new NameList { Key = "Games", Empty = "Nenhum jogo na lista ainda", More = "Adicionar outro jogo", Hint = "Escolha o .exe do jogo ou um que esteja aberto agora.", Added = "Modo Jogo automático", Pick = "Escolha o .exe do jogo" };
    static readonly NameList KillList = new NameList { Key = "Kill", Empty = "Nenhum programa na lista ainda", More = "Adicionar outro programa",
        Hint = "Libera memória e processador para o jogo: navegador, OneDrive, apps de RGB... Não reabrem ao desligar. Não ponha o launcher do seu jogo (Steam, Epic, Riot): o jogo fecharia junto.",
        Added = "Fechar no Modo Jogo", Pick = "Escolha o .exe do programa" };
    static void UpdateNameList(NameList L)
    {
        L.Panel.Children.Clear();
        foreach (string name in L.Items.ToList())
        {
            string n = name;
            Ui.ButtonRow(L.Panel, n + ".exe", "", "Tirar", b => { L.Items.Remove(n); Doka.SaveSettings(); UpdateNameList(L); });
        }
        var r = Ui.AddRow(L.Panel, L.Items.Count > 0 ? L.More : L.Empty, L.Hint);
        Button b1 = Ui.Btn("Dos abertos"); b1.Click += (s, e) => AddNameFromRunning(L, b1);
        r.Slot.Content = Ui.Buttons(b1, Ui.Btn("Procurar .exe", () => AddNameFromFile(L)));
        UpdateGameCard();
    }
    static void AddName(NameList L, string name)
    {
        if (!Doka.ValidName(name)) return;
        if (L.Key == "Kill" && Doka.IsProtected(name)) { Doka.Log(Doka.F("{0}.exe é do Windows e não pode ser fechado.", name)); return; }
        if (L.Items.Contains(name, StringComparer.OrdinalIgnoreCase)) { Doka.Log(Doka.F("{0}.exe já está na lista.", name)); return; }
        if (L.Items.Count >= 30) return;
        L.Items.Add(name); Doka.SaveSettings(); UpdateNameList(L);
        Doka.Log(Doka.T(L.Added) + ": " + Doka.F("{0}.exe adicionado.", name));
    }
    static void AddNameFromFile(NameList L)
    {
        var dlg = new OpenFileDialog { Filter = Doka.T("Programas") + " (*.exe)|*.exe", Title = Doka.T(L.Pick) };
        if (dlg.ShowDialog(W) == true) AddName(L, Path.GetFileNameWithoutExtension(dlg.FileName));
    }
    // Menu com os programas abertos agora. Para a lista de fechar entram tambem os que ficam so perto do relogio.
    static void AddNameFromRunning(NameList L, Button anchor)
    {
        var menu = new ContextMenu { MaxHeight = 420, PlacementTarget = anchor };
        int me = Process.GetCurrentProcess().Id, session = Process.GetCurrentProcess().SessionId;
        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses().OrderBy(p => p.ProcessName))
        {
            try
            {
                if (p.Id == me || p.SessionId != session || Doka.IsProtected(p.ProcessName) || seen.Contains(p.ProcessName)) continue;
                string title = p.MainWindowTitle;
                bool ok = title != "";
                if (!ok && L.Key == "Kill") { string path = p.MainModule.FileName; ok = !path.StartsWith(win, StringComparison.OrdinalIgnoreCase); }
                if (!ok) continue;
                seen.Add(p.ProcessName);
                string n = p.ProcessName;
                var mi = new MenuItem { Header = n + ".exe" + (title != "" ? "  ·  " + title : "") };
                mi.Click += (s, e) => AddName(L, n);
                menu.Items.Add(mi);
            }
            catch { }
        }
        if (menu.Items.Count == 0) { Doka.Log(Doka.T("Nenhum programa aberto para escolher agora.")); return; }
        menu.IsOpen = true;
    }

    // ═════════ DNS ═════════
    static StackPanel DnsPanel;
    static void ShowDnsResults()
    {
        List<DnsProvider> res = null;
        Doka.Work(() => res = Tweaks.TestDns());
        if (res == null) return;
        DnsPanel.Children.Clear(); ((FrameworkElement)DnsPanel.Parent).Visibility = Visibility.Visible;
        foreach (var p in res)
        {
            string desc = string.Join(" · ", p.Servers) + (p.Active ? "  ·  " + Doka.T("em uso agora") : "");
            var pp = p;
            var r = p.Current || p.Active ? Ui.AddRow(DnsPanel, p.Name, desc) : Ui.ButtonRow(DnsPanel, p.Name, desc, "Usar este", b => UseDns(pp));
            r.Title.Text = p.Name; r.Desc.Text = desc;
            r.Value.Text = p.Ms < 0 ? Doka.T("sem resposta") : string.Format(Doka.Culture, "{0:N0} ms", p.Ms);
        }
        Ui.ButtonRow(DnsPanel, "Voltar ao DNS original", "Desfaz a troca e devolve o DNS que a conexão tinha antes do Doka.", "Voltar", b => UseDns(null));
        var best = res.FirstOrDefault(p => p.Ms >= 0);
        if (best != null) Doka.Log(Doka.F("DNS mais rápido aqui: {0} ({1:N0} ms).", best.Name, best.Ms));
    }
    static void UseDns(DnsProvider p)
    {
        Doka.Work(() =>
        {
            try
            {
                if (p != null) { Tweaks.UseDns(p.Servers); Doka.Log(Doka.F("DNS trocado para {0} ({1}).", p.Name, string.Join(", ", p.Servers))); }
                else { Tweaks.RestoreDns(); Doka.Log(Doka.T("DNS de volta ao original da conexão.")); }
            }
            catch (Exception e) { Doka.Log("DNS: " + Doka.T("falhou") + " (" + e.Message + ")"); }
        });
        foreach (var sw in TweakSwitches) if (((Tweak)sw.Tag).Name.StartsWith("DNS da Cloudflare")) sw.IsChecked = Tweaks.Test((Tweak)sw.Tag);
        ShowDnsResults();
    }

    // ═════════ INICIALIZAÇÃO ═════════
    // Liga/desliga igual ao Gerenciador de Tarefas: um byte em Explorer\StartupApproved (par = ligado, impar = desligado).
    class StartupItem { public string Name, Command, Appr, Key; }
    static List<StartupItem> GetStartupItems()
    {
        const string cv = @"Software\Microsoft\Windows\CurrentVersion";
        var items = new List<StartupItem>();
        var sources = new[] {
            new { Hive = Registry.CurrentUser, Run = cv + @"\Run", Appr = @"HKCU:\" + cv + @"\Explorer\StartupApproved\Run" },
            new { Hive = Registry.LocalMachine, Run = cv + @"\Run", Appr = @"HKLM:\" + cv + @"\Explorer\StartupApproved\Run" },
            new { Hive = Registry.LocalMachine, Run = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", Appr = @"HKLM:\" + cv + @"\Explorer\StartupApproved\Run32" } };
        foreach (var src in sources)
            using (var k = src.Hive.OpenSubKey(src.Run))
                if (k != null) foreach (string n in k.GetValueNames()) if (n != "") items.Add(new StartupItem { Name = n, Command = Doka.Str(k.GetValue(n)), Appr = src.Appr, Key = n });
        foreach (var src in new[] {
            new { Dir = Environment.GetFolderPath(Environment.SpecialFolder.Startup), Appr = @"HKCU:\" + cv + @"\Explorer\StartupApproved\StartupFolder" },
            new { Dir = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), Appr = @"HKLM:\" + cv + @"\Explorer\StartupApproved\StartupFolder" } })
            try { foreach (var f in new DirectoryInfo(src.Dir).GetFiles()) if (f.Name != "desktop.ini") items.Add(new StartupItem { Name = Path.GetFileNameWithoutExtension(f.Name), Command = f.FullName, Appr = src.Appr, Key = f.Name }); }
            catch { }
        return items.OrderBy(i => i.Name).ToList();
    }
    static bool StartupEnabled(StartupItem it)
    {
        var hive = it.Appr.StartsWith("HKLM") ? Registry.LocalMachine : Registry.CurrentUser;
        using (var k = hive.OpenSubKey(it.Appr.Substring(6)))
        {
            var v = k == null ? null : k.GetValue(it.Key) as byte[];
            return !(v != null && v.Length > 0 && (v[0] & 1) == 1);
        }
    }
    static void SetStartup(StartupItem it, bool on)
    {
        byte[] bytes = on ? new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 } : new byte[] { 3, 0, 0, 0 }.Concat(BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc())).ToArray();
        Tweaks.WriteReg(it.Appr, it.Key, bytes, "Binary");
    }
    static void UpdateStartupList()
    {
        StartupHost.Children.Clear();
        var items = GetStartupItems();
        var p = Ui.Section(StartupHost, Doka.T("Abrem com o Windows") + " (" + items.Count + ")");
        foreach (var it in items)
        {
            var item = it;
            var r = Ui.AddRow(p, it.Name, it.Command.Length > 110 ? it.Command.Substring(0, 107) + "..." : it.Command);
            r.Title.Text = it.Name;
            var sw = Ui.Switch(StartupEnabled(it));
            sw.Click += (s, e) =>
            {
                try { SetStartup(item, sw.IsChecked == true); Doka.Log(Doka.T("Inicialização:") + " " + item.Name + " " + Doka.T(sw.IsChecked == true ? "ligado" : "desligado")); }
                catch (Exception ex) { sw.IsChecked = !(sw.IsChecked == true); Doka.Log(Doka.F("Inicialização: não deu para mudar {0} ({1})", item.Name, ex.Message)); }
            };
            r.Slot.Content = sw;
        }
        if (items.Count == 0) Ui.AddRow(p, "Nenhum programa configurado para abrir com o Windows", "");
    }

    // ═════════ DISCO ═════════
    static void StartDiskScan(string root)
    {
        DokaNative.DiskScan scan = null;
        Doka.Work(() =>
        {
            scan = DokaNative.StartDiskScan(root);
            while (!scan.Done) { Doka.Status(Doka.T("Analisando") + " " + root + scan.Current + "..."); System.Threading.Thread.Sleep(80); }
        });
        if (scan == null) return;
        try
        {
            DiskResults.Children.Clear();
            long total = Math.Max(1L, scan.Total);
            var p = Ui.Section(DiskResults, Doka.T("Maiores pastas em") + " " + root);
            foreach (var f in scan.Folders.Take(12))
            {
                string path = f.Key;
                var r = Ui.ButtonRow(p, Path.GetFileName(path.TrimEnd('\\')), Doka.F("{0:N0}% do que foi lido", 100.0 * f.Value / total), "Abrir", b => Process.Start("explorer.exe", "\"" + path + "\""));
                r.Title.Text = Path.GetFileName(path.TrimEnd('\\'));
                r.Value.Text = Doka.Size(f.Value);
            }
            p = Ui.Section(DiskResults, "Maiores arquivos");
            foreach (var f in scan.Files.Take(20))
            {
                string path = f.Key;
                var r = Ui.ButtonRow(p, Path.GetFileName(path), Path.GetDirectoryName(path), "Mostrar", b => Process.Start("explorer.exe", "/select,\"" + path + "\""));
                r.Title.Text = Path.GetFileName(path); r.Desc.Text = Path.GetDirectoryName(path);
                r.Value.Text = Doka.Size(f.Value);
            }
            Doka.Log(Doka.F("Disco {0}: {1} lidos em {2} pastas.", root, Doka.Size(scan.Total), scan.Folders.Count));
        }
        catch (Exception e) { Doka.Log(Doka.T("Disco: a análise falhou") + " (" + e.Message + ")"); }
    }

    // O que o proprio disco informa (SMART) pelo Windows: estado, temperatura, desgaste e horas ligado.
    static StackPanel DiskHealthPanel;
    class DiskInfo { public string Name, Kind, Health, Extra; public bool Healthy; public double Gb; }
    static void UpdateDiskHealth()
    {
        var disks = new List<DiskInfo>(); string err = null;
        Doka.Work(() =>
        {
            try
            {
                var scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
                using (var s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT * FROM MSFT_PhysicalDisk")))
                    foreach (ManagementObject d in s.Get())
                    {
                        int media = Convert.ToInt32(d["MediaType"] ?? 0), bus = Convert.ToInt32(d["BusType"] ?? 0), health = Convert.ToInt32(d["HealthStatus"] ?? 99);
                        var info = new DiskInfo { Name = Doka.Str(d["FriendlyName"]), Gb = Convert.ToDouble(d["Size"] ?? 0) / 1073741824.0, Healthy = health == 0 };
                        info.Kind = media == 4 ? (bus == 17 ? "SSD NVMe" : "SSD") : media == 3 ? "HD" : Doka.T("Disco");
                        info.Health = Doka.T(health == 0 ? "Saudável" : health == 1 ? "Atenção: faça backup" : health == 2 ? "Com defeito: faça backup já" : "Estado desconhecido");
                        var bits = new List<string>();
                        try
                        {
                            foreach (ManagementObject c in d.GetRelated("MSFT_StorageReliabilityCounter"))
                            {
                                int temp = Convert.ToInt32(c["Temperature"] ?? 0), wear = c["Wear"] == null ? -1 : Convert.ToInt32(c["Wear"]);
                                long hours = Convert.ToInt64(c["PowerOnHours"] ?? 0), errs = Convert.ToInt64(c["ReadErrorsUncorrected"] ?? 0);
                                if (temp > 0) bits.Add(temp + " °C");
                                if (wear >= 0 && media == 4) bits.Add(Doka.F("{0}% de desgaste", wear));
                                if (hours > 0) bits.Add(Doka.F("{0:N0} h ligado", hours));
                                if (errs > 0) bits.Add(Doka.F("{0} erros de leitura", errs));
                            }
                        }
                        catch { }
                        info.Extra = string.Join(" · ", bits);
                        disks.Add(info);
                    }
            }
            catch (Exception e) { err = e.Message; }
        });
        DiskHealthPanel.Children.Clear();
        if (err != null) { Ui.AddRow(DiskHealthPanel, "Não deu para ler a saúde dos discos", err); return; }
        foreach (var d in disks)
        {
            var r = Ui.AddRow(DiskHealthPanel, d.Name, "");
            r.Title.Text = d.Name; r.Desc.Visibility = Visibility.Visible;
            r.Desc.Text = string.Format(Doka.Culture, "{0} · {1:N0} GB", d.Kind, d.Gb) + (d.Extra != "" ? " · " + d.Extra : "");
            r.Value.Text = d.Health;
            if (!d.Healthy) { r.Value.Foreground = (System.Windows.Media.Brush)W.FindResource("Warn"); r.Value.FontWeight = FontWeights.SemiBold; }
        }
        if (disks.Count == 0) Ui.AddRow(DiskHealthPanel, "Nenhum disco encontrado", "");
    }

    // ═════════ APPS QUE VÊM COM O WINDOWS ═════════
    // So apps da Microsoft que nao fazem falta ao Windows nem aos jogos e que voltam pela Microsoft Store.
    // Xbox, Game Bar, Store, Fotos, Calculadora e o player de musica ficam de fora de proposito.
    static readonly Dictionary<string, string> BloatApps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
        { "Microsoft.BingNews", "Notícias" }, { "Microsoft.BingWeather", "Clima" }, { "Microsoft.GetHelp", "Obter Ajuda" }, { "Microsoft.Getstarted", "Dicas" },
        { "Microsoft.MicrosoftSolitaireCollection", "Paciência (Solitaire)" }, { "Microsoft.People", "Pessoas" }, { "Microsoft.WindowsFeedbackHub", "Hub de Comentários" },
        { "Microsoft.ZuneVideo", "Filmes e TV" }, { "Microsoft.MicrosoftOfficeHub", "Office (convite para assinar)" }, { "Microsoft.SkypeApp", "Skype" },
        { "Microsoft.WindowsMaps", "Mapas" }, { "Microsoft.549981C3F5F10", "Cortana" }, { "Clipchamp.Clipchamp", "Clipchamp" }, { "MicrosoftTeams", "Teams (pessoal)" },
        { "MSTeams", "Teams (pessoal)" }, { "Microsoft.Todos", "To Do" }, { "Microsoft.PowerAutomateDesktop", "Power Automate" }, { "Microsoft.YourPhone", "Vincular ao Celular" },
        { "Microsoft.MixedReality.Portal", "Portal de Realidade Misturada" }, { "Microsoft.Microsoft3DViewer", "Visualizador 3D" }, { "microsoft.windowscommunicationsapps", "Email e Calendário" },
    };
    static StackPanel BloatPanel;
    class Appx { public string Name, Full; }
    // A lista e a remocao usam o PowerShell do Windows, so quando pedido (o Doka em si nao carrega o PowerShell).
    static string PowerShell(string script)
    {
        // O comando vai em texto puro (nada de base64 nem de pular a politica de execucao: antivirus tratam isso
        // como sinal de virus, e aqui so rodam cmdlets do proprio Windows). Os scripts usam so aspas simples.
        if (script.Contains("\"")) throw new ArgumentException("script com aspas duplas");
        var psi = new ProcessStartInfo(Path.Combine(Doka.Sys32, @"WindowsPowerShell\v1.0\powershell.exe"), "-NoProfile -NonInteractive -Command \"" + script + "\"")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
        using (var p = Process.Start(psi))
        {
            var err = p.StandardError.ReadToEndAsync();
            string o = p.StandardOutput.ReadToEnd(); p.WaitForExit();
            if (p.ExitCode != 0 && err.Result.Trim() != "") throw new Exception(err.Result.Trim().Split('\n')[0]);
            return o;
        }
    }
    static List<Appx> bloat = new List<Appx>();
    static void UpdateBloatList()
    {
        List<Appx> found = null; string err = null;
        Doka.Work(() =>
        {
            Doka.Status(Doka.T("Lendo os apps instalados..."));
            try
            {
                string o = PowerShell("[Console]::OutputEncoding=[Text.Encoding]::UTF8; Get-AppxPackage | Where-Object { -not $_.IsFramework } | ForEach-Object { $_.Name + '|' + $_.PackageFullName }");
                found = o.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split('|')).Where(a => a.Length == 2 && BloatApps.ContainsKey(a[0]))
                    .Select(a => new Appx { Name = a[0], Full = a[1] }).OrderBy(a => Doka.T(BloatApps[a.Name])).ToList();
            }
            catch (Exception e) { err = e.Message; }
        });
        BloatPanel.Children.Clear();
        if (found == null) { Ui.AddRow(BloatPanel, "Não deu para ler os apps instalados", err ?? ""); return; }
        bloat = found;
        if (found.Count == 0) { Ui.AddRow(BloatPanel, "Nenhum app desnecessário instalado", "Este Windows já está limpo."); return; }
        var all = Ui.ButtonRow(BloatPanel, "", "Remove só para a sua conta. Qualquer um volta pela Microsoft Store.", "Remover todos", b => RemoveBloat(bloat));
        all.Title.Text = Doka.F("Remover os {0} de uma vez", found.Count);
        foreach (var a in found)
        {
            var app = a;
            var r = Ui.ButtonRow(BloatPanel, BloatApps[a.Name], a.Name, "Remover", b => RemoveBloat(new List<Appx> { app }));
            r.Desc.Text = a.Name;
        }
    }
    static void RemoveBloat(List<Appx> apps)
    {
        var names = apps.Select(a => Doka.T(BloatApps[a.Name])).Distinct().ToList();
        if (!Ui.Ask(names.Count == 1 ? Doka.F("Remover {0}?", names[0]) : Doka.F("Remover {0} apps?", names.Count),
                    string.Join(", ", names) + ".\n\n" + Doka.T("Sai só da sua conta e pode ser instalado de novo pela Microsoft Store."), "Remover")) return;
        Doka.Work(() =>
        {
            foreach (var a in apps)
            {
                string label = Doka.T(BloatApps[a.Name]);
                Doka.Status(Doka.F("Removendo {0}...", label));
                try { PowerShell("Remove-AppxPackage -Package '" + a.Full.Replace("'", "''") + "' -ErrorAction Stop"); Doka.Log(Doka.T("Removido:") + " " + label); }
                catch (Exception e) { Doka.Log(Doka.F("Não deu para remover {0}: {1}", label, e.Message)); }
            }
        });
        UpdateBloatList();
    }
}
