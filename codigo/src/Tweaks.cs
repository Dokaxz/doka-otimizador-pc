// Tweaks liga/desliga: cada um e uma lista de valores de registro. Ligado = todos no alvo.
// Ao ligar, o valor original de cada um vai para o backup.json; ao desligar, ele volta.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.ServiceProcess;
using Microsoft.Win32;

public class RegEntry { public string Path, Name, Kind; public object On, Off; }
public class Tweak
{
    public string Name, Desc; public bool Reboot, SkipMissingKey;
    public List<RegEntry> Reg = new List<RegEntry>(); public string[] Services;
    public Func<bool> Test; public Action On, Off;
}
public class DnsProvider { public string Name; public string[] Servers; public double Ms; public bool Current, Active; }

public static class Tweaks
{
    // ── backup ──
    public static List<Dictionary<string, object>> BackupReg = new List<Dictionary<string, object>>();
    public static Dictionary<string, string> BackupDns = new Dictionary<string, string>();
    public static string BackupNote;      // aviso para a atividade quando o backup.json estava ilegivel
    public static void LoadBackup()
    {
        var j = Doka.ReadJson(Doka.BackupFile);
        if (j == null)
        {
            // Existe mas nao deu para ler: guarda uma copia antes que o proximo tweak grave por cima e os originais se percam.
            if (File.Exists(Doka.BackupFile))
                try
                {
                    string copy = Doka.BackupFile + ".ilegivel-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                    File.Copy(Doka.BackupFile, copy);
                    BackupNote = Doka.F("O backup dos tweaks (backup.json) não pôde ser lido. Uma cópia foi guardada em {0}.", copy);
                }
                catch { }
            return;
        }
        var reg = j.ContainsKey("Reg") ? j["Reg"] as ArrayList : null;
        if (reg != null) foreach (object o in reg) { var e = o as Dictionary<string, object>; if (e != null) BackupReg.Add(e); }
        var dns = j.ContainsKey("Dns") ? j["Dns"] as Dictionary<string, object> : null;
        if (dns != null) foreach (var kv in dns) BackupDns[kv.Key] = Doka.Str(kv.Value);
    }
    public static void SaveBackup()
    {
        Doka.WriteJson(Doka.BackupFile, new Dictionary<string, object> { { "Reg", BackupReg }, { "Dns", BackupDns } });
    }
    static Dictionary<string, object> BackupEntry(string path, string name)
    {
        return BackupReg.FirstOrDefault(e => Doka.Str(e["Path"]) == path && Doka.Str(e["Name"]) == name);
    }

    // ── registro ──
    static RegistryKey Hive(string path, out string sub)
    {
        sub = path.Substring(6);      // "HKCU:\" ou "HKLM:\"
        return path.StartsWith("HKLM:", StringComparison.OrdinalIgnoreCase) ? Registry.LocalMachine : Registry.CurrentUser;
    }
    static object ToRegValue(object v, string kind)
    {
        switch (kind)
        {
            case "DWord": return unchecked((int)Convert.ToInt64(v, CultureInfo.InvariantCulture));
            case "QWord": return Convert.ToInt64(v, CultureInfo.InvariantCulture);
            case "Binary": return v is byte[] ? v : ((IEnumerable)v).Cast<object>().Select(x => Convert.ToByte(x)).ToArray();
            case "MultiString": return v is string[] ? v : ((IEnumerable)v).Cast<object>().Select(x => Doka.Str(x)).ToArray();
            default: return Doka.Str(v);
        }
    }
    public static void WriteReg(string path, string name, object value, string kind)
    {
        string sub; var hive = Hive(path, out sub);
        using (var k = hive.CreateSubKey(sub)) k.SetValue(name, ToRegValue(value, kind), (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), kind));
    }
    static bool ReadReg(string path, string name, out object value, out string kind)
    {
        value = null; kind = null;
        string sub; var hive = Hive(path, out sub);
        using (var k = hive.OpenSubKey(sub))
        {
            if (k == null || !k.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase)) return false;
            value = k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            kind = k.GetValueKind(name).ToString();
            return true;
        }
    }
    public static bool KeyExists(string path) { string sub; using (var k = Hive(path, out sub).OpenSubKey(sub)) return k != null; }
    static void DeleteReg(string path, string name) { string sub; using (var k = Hive(path, out sub).OpenSubKey(sub, true)) if (k != null) k.DeleteValue(name, false); }

    static string Flat(object v)
    {
        if (v is string) return (string)v;
        var en = v as IEnumerable;
        if (en != null) return string.Join(",", en.Cast<object>().Select(x => Convert.ToInt64(x).ToString(CultureInfo.InvariantCulture)));
        if (v is int || v is long || v is uint) return Convert.ToInt64(v).ToString(CultureInfo.InvariantCulture);
        return Doka.Str(v);
    }
    static bool Same(object a, object b, string kind)
    {
        if (kind == "DWord" && a != null && b != null && !(a is string) && !(b is string))
            return unchecked((int)Convert.ToInt64(a)) == unchecked((int)Convert.ToInt64(b));
        return Flat(a) == Flat(b);
    }

    // Grava guardando antes o original (so na primeira vez; so entra no backup se a gravacao deu certo).
    static void SetReg(RegEntry e)
    {
        Dictionary<string, object> orig = null;
        if (BackupEntry(e.Path, e.Name) == null)
        {
            object old; string oldKind;
            bool exists = ReadReg(e.Path, e.Name, out old, out oldKind);
            if (old is byte[]) old = ((byte[])old).Select(x => (int)x).ToArray();
            orig = new Dictionary<string, object> { { "Path", e.Path }, { "Name", e.Name }, { "Exists", exists }, { "Value", old }, { "Kind", exists ? oldKind : e.Kind } };
        }
        WriteReg(e.Path, e.Name, e.On, e.Kind);
        if (orig != null) BackupReg.Add(orig);
    }
    static bool TestEntry(RegEntry e) { object v; string k; return ReadReg(e.Path, e.Name, out v, out k) && Same(v, e.On, e.Kind); }
    // Devolve um valor ao que era: o original, se diferente do alvo; senao o padrao do Windows (ou apaga).
    static void UndoEntry(RegEntry e)
    {
        var b = BackupEntry(e.Path, e.Name);
        bool bExists = b != null && b["Exists"] is bool && (bool)b["Exists"];
        bool useBackup = b != null && !(bExists && Same(b["Value"], e.On, e.Kind));
        if (useBackup && bExists) WriteReg(e.Path, e.Name, b["Value"], Doka.Str(b["Kind"]));
        else if (useBackup || e.Off == null) DeleteReg(e.Path, e.Name);
        else WriteReg(e.Path, e.Name, e.Off, e.Kind);
        if (b != null) BackupReg.Remove(b);
    }
    public static List<RegEntry> Entries(Tweak t) { return t.Reg.Where(e => !t.SkipMissingKey || KeyExists(e.Path)).ToList(); }
    public static bool Test(Tweak t)
    {
        try
        {
            if (t.Test != null) return t.Test();
            var es = Entries(t);
            return es.Count > 0 && es.All(TestEntry);
        }
        catch { return false; }      // teste que falha conta como desligado, sem derrubar o app
    }
    public static void Enable(Tweak t)
    {
        var done = new List<RegEntry>();
        try
        {
            foreach (var e in Entries(t)) { SetReg(e); done.Add(e); }
            if (t.Services != null) foreach (string s in t.Services) try { new ServiceController(s).Stop(); } catch { }
            if (t.On != null) t.On();
        }
        catch
        {
            foreach (var e in done) try { UndoEntry(e); } catch { }      // falhou no meio: desfaz o que chegou a ser gravado
            throw;
        }
        finally { SaveBackup(); }
    }
    public static void Disable(Tweak t)
    {
        try
        {
            foreach (var e in Entries(t)) UndoEntry(e);
            if (t.Off != null) t.Off();
        }
        finally { SaveBackup(); }
    }

    static void Powercfg(string args)      // erro vira excecao: o tweak mostra "Falhou" em vez de "Ligado"
    {
        int code = Doka.RunCmd("powercfg.exe", args);
        if (code != 0) throw new Exception(Doka.F("powercfg terminou com código {0}", code));
    }
    static RegEntry R(string path, string name, object on, string kind = "DWord", object off = null) { return new RegEntry { Path = path, Name = name, On = on, Kind = kind, Off = off }; }
    // Servico desativado (4) quando ligado; def = inicio padrao do Windows (2 automatico, 3 manual)
    static RegEntry Svc(string name, int def) { return R(@"HKLM:\SYSTEM\CurrentControlSet\Services\" + name, "Start", 4, "DWord", def); }

    // ── DNS ──
    public static readonly DnsProvider[] Providers = {
        new DnsProvider { Name = "Cloudflare", Servers = new[] { "1.1.1.1", "1.0.0.1" } },
        new DnsProvider { Name = "Google", Servers = new[] { "8.8.8.8", "8.8.4.4" } },
        new DnsProvider { Name = "Quad9", Servers = new[] { "9.9.9.9", "149.112.112.112" } },
        new DnsProvider { Name = "OpenDNS", Servers = new[] { "208.67.222.222", "208.67.220.220" } },
    };
    static readonly string[] KnownDns = Providers.SelectMany(p => p.Servers).ToArray();
    // Conexoes em uso (com gateway).
    public static List<ManagementObject> NetConfigs()
    {
        var list = new List<ManagementObject>();
        using (var s = new ManagementObjectSearcher("SELECT * FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled = TRUE"))
            foreach (ManagementObject mo in s.Get()) if (mo["DefaultIPGateway"] != null) list.Add(mo);
        return list;
    }
    public static string[] DnsOf(ManagementObject mo) { return mo["DNSServerSearchOrder"] as string[] ?? new string[0]; }
    static void SetDns(ManagementObject mo, string[] servers)      // null = automatico (DHCP)
    {
        var inp = mo.GetMethodParameters("SetDNSServerSearchOrder");
        inp["DNSServerSearchOrder"] = servers;
        var r = mo.InvokeMethod("SetDNSServerSearchOrder", inp, null);
        uint code = Convert.ToUInt32(r["ReturnValue"]);
        if (code != 0 && code != 1) throw new Exception(Doka.F("o Windows recusou a troca de DNS (código {0})", code));
    }
    public static void UseDns(string[] servers)
    {
        var cfgs = NetConfigs();
        if (cfgs.Count == 0) throw new Exception(Doka.T("nenhuma conexão de rede ativa encontrada"));
        try
        {
            foreach (var c in cfgs)
            {
                string id = Doka.Str(c["SettingID"]);
                if (!BackupDns.ContainsKey(id))
                    using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\" + id))
                        BackupDns[id] = k == null ? "" : Doka.Str(k.GetValue("NameServer"));
                SetDns(c, servers);
            }
        }
        finally { SaveBackup(); }      // mesmo se uma conexao recusar, o original das que ja mudaram fica salvo
        Doka.RunCmd("ipconfig.exe", "/flushdns");
    }
    // Devolve o DNS fixo que a conexao tinha; se era automatico (ou o backup so tem DNS do proprio Doka), volta para automatico.
    public static void RestoreDns()
    {
        foreach (var c in NetConfigs())
        {
            string id = Doka.Str(c["SettingID"]);
            string saved;
            // Conexao sem backup: o Doka nunca mexeu nela. So volta ao automatico se estiver com um DNS da lista do Doka;
            // um DNS fixo que a pessoa configurou fica como esta.
            if (!BackupDns.TryGetValue(id, out saved) && !DnsOf(c).All(x => KnownDns.Contains(x))) continue;
            var orig = (saved ?? "").Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            bool mine = orig.All(x => KnownDns.Contains(x));
            SetDns(c, orig.Length > 0 && !mine ? orig : null);
            BackupDns.Remove(id);
        }
        SaveBackup();
        Doka.RunCmd("ipconfig.exe", "/flushdns");
    }
    // 5 perguntas a cada DNS (a primeira so aquece), fica a mediana. O DNS atual da conexao entra na comparacao.
    public static List<DnsProvider> TestDns()
    {
        var cfg = NetConfigs().FirstOrDefault();
        var current = cfg == null ? new string[0] : DnsOf(cfg).Where(x => System.Text.RegularExpressions.Regex.IsMatch(x, @"^\d+\.\d+\.\d+\.\d+$")).ToArray();
        var list = Providers.Select(p => new DnsProvider { Name = p.Name, Servers = p.Servers }).ToList();
        if (current.Length > 0 && !KnownDns.Contains(current[0])) list.Insert(0, new DnsProvider { Name = Doka.T("Atual da conexão"), Servers = current, Current = true });
        string[] hosts = { "google.com", "cloudflare.com", "microsoft.com", "steampowered.com", "riotgames.com" };
        foreach (var p in list)
        {
            Doka.Status(Doka.F("Medindo o DNS {0}...", p.Name));
            var ok = hosts.Select(h => DokaNative.DnsQueryMs(p.Servers[0], h, 1500)).Skip(1).Where(x => x >= 0).OrderBy(x => x).ToList();
            p.Ms = ok.Count > 0 ? ok[ok.Count / 2] : -1;
            p.Active = current.Length > 0 && p.Servers.Contains(current[0]);
        }
        return list.OrderBy(p => p.Ms < 0 ? 99999 : p.Ms).ToList();
    }

    // ── ponto de restauracao ──
    public static bool NewRestorePoint()
    {
        Doka.Log(Doka.T("Ponto de restauração"));
        Doka.Status(Doka.T("Criando ponto de restauração (pode levar um minuto)..."));
        try
        {
            var scope = new ManagementScope(@"\\.\root\default");
            using (var sr = new ManagementClass(scope, new ManagementPath("SystemRestore"), null))
            {
                sr.InvokeMethod("Enable", new object[] { Doka.SysDrive + "\\" });
                Func<int> count = () => { using (var s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT * FROM SystemRestore"))) return s.Get().Count; };
                int before = count();
                var r = sr.InvokeMethod("CreateRestorePoint", new object[] { "Doka " + DateTime.Now.ToString("dd/MM HH:mm"), 12, 100 });
                if (Convert.ToUInt32(r) != 0) throw new Exception(Doka.F("código {0}", r));
                if (count() > before) Doka.Log("  " + Doka.T("Ponto de restauração criado."));
                else Doka.Log("  " + Doka.T("O Windows já tem um ponto das últimas 24 horas e não deixa criar outro. Esse ponto recente serve."));
            }
            return true;
        }
        catch (Exception e) { Doka.Log("  " + Doka.T("Não foi possível criar") + ": " + e.Message); return false; }
    }

    // ── lista ──
    public class Section { public string Title; public List<Tweak> Items; }
    public static List<Section> Build()
    {
        long ramKb = Math.Min(int.MaxValue, (long)(DokaNative.Memory()[0] / 1024));
        string cdm = @"HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
        string adv = @"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        string mm = @"HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
        var nagle = new List<RegEntry> { R(mm, "NetworkThrottlingIndex", -1, "DWord", 10) };
        try
        {
            using (var ifs = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces"))
                foreach (string id in ifs.GetSubKeyNames())
                    using (var k = ifs.OpenSubKey(id))
                    {
                        var names = k.GetValueNames();
                        if (names.Contains("DhcpIPAddress") || names.Contains("IPAddress"))
                        {
                            string p = @"HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\" + id;
                            nagle.Add(R(p, "TcpAckFrequency", 1)); nagle.Add(R(p, "TCPNoDelay", 1));
                        }
                    }
        }
        catch { }
        string gc = @"HKCU:\System\GameConfigStore", gb = @"HKCU:\Software\Microsoft\GameBar";

        return new List<Section> {
            new Section { Title = "Jogos", Items = new List<Tweak> {
                new Tweak { Name = "Modo de Jogo", Desc = "Dá prioridade ao jogo e segura atualizações e notificações enquanto você joga.",
                    Reg = { R(gb, "AutoGameModeEnabled", 1, "DWord", 0), R(gb, "AllowAutoGameMode", 1, "DWord", 0) } },
                new Tweak { Name = "Desligar Game DVR e Xbox Game Bar", Desc = "Tira a gravação em segundo plano, que rouba FPS. Você perde o atalho Win+G.",
                    Reg = { R(gc, "GameDVR_Enabled", 0, "DWord", 1), R(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0, "DWord", 1),
                            R(gb, "UseNexusForGameBarEnabled", 0, "DWord", 1), R(gb, "ShowStartupPanel", 0, "DWord", 1) } },
                new Tweak { Name = "Prioridade de CPU e GPU para jogos", Desc = "Ajusta o agendador multimídia do Windows para favorecer jogos.",
                    Reg = { R(mm, "SystemResponsiveness", 10, "DWord", 20), R(mm + @"\Tasks\Games", "GPU Priority", 8, "DWord", 8), R(mm + @"\Tasks\Games", "Priority", 6, "DWord", 2),
                            R(mm + @"\Tasks\Games", "Scheduling Category", "High", "String", "Medium"), R(mm + @"\Tasks\Games", "SFIO Priority", "High", "String", "Normal") } },
                new Tweak { Name = "Mais CPU para o programa em primeiro plano", Reboot = true, Desc = "O Windows passa a dar fatias de tempo mais curtas e favorece a janela em que você está.",
                    Reg = { R(@"HKLM:\SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 38, "DWord", 2) } },
                new Tweak { Name = "Tela cheia exclusiva", Desc = "Desliga as \"otimizações de tela cheia\" do Windows. Em alguns jogos reduz o atraso; em outros não muda nada.",
                    Reg = { R(gc, "GameDVR_FSEBehaviorMode", 2, "DWord", 0), R(gc, "GameDVR_HonorUserFSEBehaviorMode", 1, "DWord", 0), R(gc, "GameDVR_FSEBehavior", 2, "DWord", 0), R(gc, "GameDVR_DXGIHonorFSEWindowsCompatible", 1, "DWord", 0) } },
                new Tweak { Name = "Agendamento de GPU por hardware", Reboot = true, Desc = "Pode reduzir a latência em placas GTX 1000 / RX 5000 ou mais novas. Se piorar, desligue.",
                    Reg = { R(@"HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2, "DWord", 1) } },
            } },
            new Section { Title = "Sistema", Items = new List<Tweak> {
                new Tweak { Name = "Sem limitação de energia nos programas", Reboot = true, Desc = "Desliga o Power Throttling, que deixa programas em segundo plano mais lentos.",
                    Reg = { R(@"HKLM:\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 1) } },
                new Tweak { Name = "Efeitos visuais no mínimo", Reboot = true, Desc = "Tira animações, transparência e sombras do Windows. As fontes continuam suavizadas.",
                    Reg = { R(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", "VisualFXSetting", 3, "DWord", 0),
                            R(@"HKCU:\Control Panel\Desktop", "UserPreferencesMask", new byte[] { 0x90, 0x12, 0x03, 0x80, 0x10, 0, 0, 0 }, "Binary", new byte[] { 0x9E, 0x3E, 0x07, 0x80, 0x12, 0, 0, 0 }),
                            R(@"HKCU:\Control Panel\Desktop\WindowMetrics", "MinAnimate", "0", "String", "1"),
                            R(adv, "TaskbarAnimations", 0, "DWord", 1), R(adv, "ListviewAlphaSelect", 0, "DWord", 1), R(adv, "ListviewShadow", 0, "DWord", 1),
                            R(@"HKCU:\Software\Microsoft\Windows\DWM", "EnableAeroPeek", 0, "DWord", 1),
                            R(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0, "DWord", 1) } },
                new Tweak { Name = "Sem apps em segundo plano", Desc = "Apps da Microsoft Store deixam de rodar sem você abrir.",
                    Reg = { R(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1, "DWord", 0),
                            R(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Search", "BackgroundAppGlobalToggle", 0, "DWord", 1) } },
                new Tweak { Name = "Sem sugestões nem apps instalados sozinhos", Desc = "Tira dicas, anúncios do menu Iniciar e a instalação automática de apps sugeridos.",
                    Reg = new[] { "SilentInstalledAppsEnabled", "SystemPaneSuggestionsEnabled", "SoftLandingEnabled", "SubscribedContent-338388Enabled", "SubscribedContent-338389Enabled", "SubscribedContent-310093Enabled" }
                          .Select(n => R(cdm, n, 0, "DWord", 1)).ToList() },
                new Tweak { Name = "Abrir programas mais rápido ao ligar", Desc = "Remove a espera antes dos programas de inicialização e deixa os menus mais ágeis.",
                    Reg = { R(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize", "StartupDelayInMSec", 0), R(@"HKCU:\Control Panel\Desktop", "MenuShowDelay", "100", "String", "400") } },
                new Tweak { Name = "Sem atalho das Teclas de Aderência", Desc = "Acaba com o aviso que tira você do jogo ao apertar Shift cinco vezes.",
                    Reg = { R(@"HKCU:\Control Panel\Accessibility\StickyKeys", "Flags", "506", "String", "510"), R(@"HKCU:\Control Panel\Accessibility\Keyboard Response", "Flags", "122", "String", "126"),
                            R(@"HKCU:\Control Panel\Accessibility\ToggleKeys", "Flags", "58", "String", "62") } },
                new Tweak { Name = "Telemetria no mínimo", Desc = "Reduz o envio de dados de diagnóstico ao nível mais baixo que a sua edição do Windows permite.",
                    Reg = { R(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 0) } },
                new Tweak { Name = "Sem hibernação", Desc = "Libera vários GB do disco. Você perde Hibernar e a Inicialização Rápida. Evite em notebook.",
                    Test = () => { object v; string k; return ReadReg(@"HKLM:\SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", out v, out k) && Convert.ToInt64(v) == 0; },
                    On = () => Powercfg("/hibernate off"), Off = () => Powercfg("/hibernate on") },
            } },
            new Section { Title = "Teclado e mouse", Items = new List<Tweak> {
                new Tweak { Name = "Repetição de teclas mais rápida", Reboot = true, Desc = "Ao segurar uma tecla, ela começa a repetir mais cedo e na velocidade máxima.",
                    Reg = { R(@"HKCU:\Control Panel\Keyboard", "KeyboardDelay", "0", "String", "1"), R(@"HKCU:\Control Panel\Keyboard", "KeyboardSpeed", "31", "String", "31") } },
                new Tweak { Name = "Sem aceleração do mouse", Reboot = true, Desc = "Mira 1:1 em jogos de tiro. Muda a sensação do mouse no Windows inteiro.",
                    Reg = { R(@"HKCU:\Control Panel\Mouse", "MouseSpeed", "0", "String", "1"), R(@"HKCU:\Control Panel\Mouse", "MouseThreshold1", "0", "String", "6"), R(@"HKCU:\Control Panel\Mouse", "MouseThreshold2", "0", "String", "10") } },
            } },
            new Section { Title = "Internet", Items = new List<Tweak> {
                new Tweak { Name = "Rede de baixa latência", Reboot = true, Desc = "Desliga o algoritmo de Nagle e o limite de rede multimídia. Ajuda o ping em alguns jogos.", Reg = nagle },
                new Tweak { Name = "Sem envio de atualizações para outros PCs", Desc = "O Windows para de usar a sua internet para mandar atualizações a outros computadores.",
                    Reg = { R(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0) } },
                new Tweak { Name = "DNS da Cloudflare (1.1.1.1)", Desc = "Troca o DNS da sua conexão por um rápido e estável. Ao desligar, volta para o DNS que estava antes.",
                    Test = () => { var a = NetConfigs(); return a.Count > 0 && a.All(c => DnsOf(c).Contains("1.1.1.1")); },
                    On = () => UseDns(Providers[0].Servers), Off = RestoreDns },
            } },
            new Section { Title = "Processos em segundo plano", Items = new List<Tweak> {
                new Tweak { Name = "Agrupar os serviços do Windows", Reboot = true, Desc = "O Windows abre um processo para cada serviço. Agrupar derruba dezenas de uma vez.",
                    Reg = { R(@"HKLM:\SYSTEM\CurrentControlSet\Control", "SvcHostSplitThresholdInKB", ramKb, "DWord", 3670016) },
                    Test = () => { object v; string k; return ReadReg(@"HKLM:\SYSTEM\CurrentControlSet\Control", "SvcHostSplitThresholdInKB", out v, out k) && (uint)unchecked((int)Convert.ToInt64(v)) >= 0.9 * ramKb; } },
                new Tweak { Name = "Sem serviços de telemetria", Reboot = true, SkipMissingKey = true, Desc = "Desliga os serviços que coletam e enviam dados de uso para a Microsoft.",
                    Services = new[] { "DiagTrack", "dmwappushservice", "diagnosticshub.standardcollector.service" },
                    Reg = { Svc("DiagTrack", 2), Svc("dmwappushservice", 3), Svc("diagnosticshub.standardcollector.service", 3) } },
                new Tweak { Name = "Sem mapas, localização e modo demonstração", Reboot = true, SkipMissingKey = true, Desc = "Apps que pedem a sua localização deixam de recebê-la.",
                    Services = new[] { "MapsBroker", "lfsvc", "RetailDemo" }, Reg = { Svc("MapsBroker", 2), Svc("lfsvc", 3), Svc("RetailDemo", 3) } },
                new Tweak { Name = "Sem serviços raramente usados", Reboot = true, SkipMissingKey = true, Desc = "Fax, compartilhamento do Media Player, telefone, carteira e Windows Insider.",
                    Services = new[] { "Fax", "WMPNetworkSvc", "PhoneSvc", "WalletService", "wisvc" },
                    Reg = { Svc("Fax", 3), Svc("WMPNetworkSvc", 3), Svc("PhoneSvc", 3), Svc("WalletService", 3), Svc("wisvc", 3) } },
                new Tweak { Name = "Sem impressão", Reboot = true, SkipMissingKey = true, Desc = "Só ligue se você não usa impressora nem \"Imprimir em PDF\".",
                    Services = new[] { "Spooler" }, Reg = { Svc("Spooler", 2) } },
                new Tweak { Name = "Sem Bluetooth", Reboot = true, SkipMissingKey = true, Desc = "Só ligue se você não usa fone, controle ou mouse Bluetooth.",
                    Services = new[] { "bthserv", "BTAGService", "BthAvctpSvc" }, Reg = { Svc("bthserv", 3), Svc("BTAGService", 3), Svc("BthAvctpSvc", 3) } },
                new Tweak { Name = "Sem indexação de pesquisa", Reboot = true, SkipMissingKey = true, Desc = "Para de indexar arquivos em segundo plano. A busca do Windows fica mais lenta.",
                    Services = new[] { "WSearch" }, Reg = { Svc("WSearch", 2) } },
                new Tweak { Name = "Sem pré-carregamento de programas", Reboot = true, SkipMissingKey = true, Desc = "Desliga o SysMain. Em SSD muda pouco; em HD os programas podem abrir mais devagar.",
                    Services = new[] { "SysMain" }, Reg = { Svc("SysMain", 2) } },
            } },
        };
    }

    // Nivel de cada tweak nos perfis: 1 = Equilibrado e Competitivo; 2 = so Competitivo. O resto e escolha pessoal e os perfis nao mexem.
    public static readonly Dictionary<string, int> ProfileLevel = new Dictionary<string, int> {
        { "Modo de Jogo", 1 }, { "Desligar Game DVR e Xbox Game Bar", 1 }, { "Prioridade de CPU e GPU para jogos", 1 },
        { "Mais CPU para o programa em primeiro plano", 2 }, { "Tela cheia exclusiva", 2 }, { "Sem limitação de energia nos programas", 2 }, { "Efeitos visuais no mínimo", 2 },
        { "Sem apps em segundo plano", 1 }, { "Sem sugestões nem apps instalados sozinhos", 1 }, { "Abrir programas mais rápido ao ligar", 1 },
        { "Sem atalho das Teclas de Aderência", 1 }, { "Telemetria no mínimo", 1 }, { "Repetição de teclas mais rápida", 2 }, { "Sem aceleração do mouse", 2 },
        { "Rede de baixa latência", 2 }, { "Sem envio de atualizações para outros PCs", 1 }, { "Agrupar os serviços do Windows", 2 }, { "Sem serviços de telemetria", 1 },
        { "Sem mapas, localização e modo demonstração", 1 }, { "Sem serviços raramente usados", 1 },
    };
}
