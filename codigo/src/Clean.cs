// Limpeza de caches, logs e temporarios. Nunca segue atalhos/junctions e pula arquivos em uso.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text.RegularExpressions;
using Microsoft.Win32;

public class CleanGroup
{
    public string Name, Desc; public bool Default; public List<string> Paths = new List<string>();
    public string[] Exclude, Services; public bool RecycleBin;
}
public class CleanStats { public long Bytes; public int Files, Skipped; }

public static class Clean
{
    public static List<CleanGroup> Groups;

    static void RemoveFile(FileInfo fi, bool dry, CleanStats st)
    {
        long len = 0;
        try { len = fi.Length; } catch { }
        if (dry) { st.Bytes += len; st.Files++; return; }
        try
        {
            if ((fi.Attributes & FileAttributes.ReadOnly) != 0) fi.Attributes = FileAttributes.Normal;
            fi.Delete();
            st.Bytes += len; st.Files++;
        }
        catch { st.Skipped++; }      // em uso: fica onde esta
    }
    // Apaga o CONTEUDO de uma pasta.
    static void ClearDir(string path, bool dry, CleanStats st, string[] exclude)
    {
        FileSystemInfo[] entries;
        try { entries = new DirectoryInfo(path).GetFileSystemInfos(); } catch { return; }
        foreach (var e in entries)
        {
            if (exclude != null && exclude.Contains(e.Name, StringComparer.OrdinalIgnoreCase)) continue;
            if ((e.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            if ((e.Attributes & FileAttributes.Directory) != 0)
            {
                ClearDir(e.FullName, dry, st, null);
                if (!dry) try { ((DirectoryInfo)e).Delete(); } catch { }      // so sai se ficou vazia
            }
            else RemoveFile((FileInfo)e, dry, st);
        }
    }

    static IEnumerable<string> Glob(string dir, string pattern)
    {
        try { return Directory.Exists(dir) ? Directory.GetFileSystemEntries(dir, pattern) : new string[0]; } catch { return new string[0]; }
    }
    // Curinga num nivel do meio: <base>\*\<resto>
    static IEnumerable<string> Each(string baseDir, string rest)
    {
        foreach (string d in Glob(baseDir, "*")) yield return Path.Combine(d, rest);
    }
    static string Reg(RegistryKey hive, string key, string name)
    {
        try { using (var k = hive.OpenSubKey(key)) return k == null ? null : k.GetValue(name) as string; } catch { return null; }
    }
    static List<string> Dirs(string path)
    {
        try { return Directory.Exists(path) ? new DirectoryInfo(path).GetDirectories().Where(d => (d.Attributes & FileAttributes.ReparsePoint) == 0).Select(d => d.FullName).ToList() : new List<string>(); }
        catch { return new List<string>(); }
    }

    static bool IsTempDir(string path)
    {
        string n = Path.GetFileName(path) ?? "";
        return n.IndexOf("temp", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("tmp", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public static List<CleanGroup> Build()
    {
        string L = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string R = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string PD = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        string W = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string LL = Path.Combine(Path.GetDirectoryName(L), "LocalLow");
        var drives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.Name).ToList();

        // Steam: pasta principal e bibliotecas
        string steam = Reg(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath") ?? Reg(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");
        var libs = new List<string>();
        if (steam != null) { steam = steam.Replace('/', '\\'); if (!Directory.Exists(steam)) steam = null; }
        if (steam != null)
        {
            libs.Add(steam);
            string vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
            try { foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\"")) libs.Add(m.Groups[1].Value.Replace(@"\\", @"\")); } catch { }
            libs = libs.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        // Jogos Unreal Engine: <Local>\<Jogo>\Saved\{Logs,Crashes,webcache}. Config e SaveGames ficam.
        var ue = new List<string>();
        foreach (string d in Dirs(L))
        {
            string n = Path.GetFileName(d);
            if (n == "Packages" || n == "Microsoft" || n == "Temp") continue;
            foreach (string c in new[] { d }.Concat(Dirs(d)))
            {
                string s = Path.Combine(c, "Saved");
                if (Directory.Exists(Path.Combine(s, "Logs"))) { ue.Add(Path.Combine(s, "Logs")); ue.Add(Path.Combine(s, "Crashes")); ue.AddRange(Glob(s, "webcache*")); }
            }
        }
        // Jogos Unity: <LocalLow>\<Empresa>\<Jogo>\Player.log etc.
        var unity = new List<string>();
        foreach (string co in Dirs(LL)) foreach (string g in Dirs(co))
                foreach (string n in new[] { "Player.log", "Player-prev.log", "output_log.txt", "Crashes" })
                {
                    string p = Path.Combine(g, n);
                    if (File.Exists(p) || Directory.Exists(p)) unity.Add(p);
                }

        var shaders = new List<string> { L + @"\D3DSCache", L + @"\NVIDIA\DXCache", L + @"\NVIDIA\GLCache", LL + @"\NVIDIA\PerDriverVersion\DXCache", PD + @"\NVIDIA Corporation\NV_Cache",
            L + @"\AMD\DxCache", L + @"\AMD\DxcCache", L + @"\AMD\GLCache", L + @"\AMD\VkCache", L + @"\Intel\ShaderCache", LL + @"\Intel\ShaderCache" };
        var steamPaths = new List<string> { L + @"\Steam\htmlcache" };
        if (steam != null)
        {
            steamPaths.AddRange(new[] { steam + @"\logs", steam + @"\dumps", steam + @"\appcache\httpcache" });
            foreach (string lib in libs) { steamPaths.Add(lib + @"\steamapps\temp"); shaders.Add(lib + @"\steamapps\shadercache"); }
        }
        var launchers = new List<string> { L + @"\Battle.net\Cache", L + @"\Battle.net\Logs", L + @"\Blizzard Entertainment\Battle.net\Cache",
            L + @"\Electronic Arts\EA Desktop\Logs", PD + @"\Origin\Logs", L + @"\Origin\Logs", PD + @"\GOG.com\Galaxy\logs", PD + @"\GOG.com\Galaxy\webcache",
            L + @"\Rockstar Games\Launcher\CrashLogs", L + @"\Riot Games\Riot Client\Logs", L + @"\VALORANT\Saved\Logs", L + @"\VALORANT\Saved\Crashes" };
        string ubi = Reg(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Ubisoft\Launcher", "InstallDir");
        if (ubi != null) launchers.Add(Path.Combine(ubi, "logs"));
        foreach (string dr in drives) launchers.Add(dr + @"Riot Games\League of Legends\Logs");

        // Navegadores: so o cache. Historico, senhas, cookies e logins nao sao tocados.
        var browsers = new List<string>();
        foreach (string b in new[] { @"Google\Chrome", @"Microsoft\Edge", @"BraveSoftware\Brave-Browser", "Vivaldi" })
            foreach (string c in new[] { "Cache", "Code Cache", "GPUCache" }) browsers.AddRange(Each(L + "\\" + b + @"\User Data", c).Where(p => Directory.Exists(p)));
        foreach (string o in new[] { "Opera Stable", "Opera GX Stable" })
            foreach (string c in new[] { "Cache", "Code Cache", "GPUCache" }) browsers.Add(L + @"\Opera Software\" + o + "\\" + c);
        browsers.AddRange(Each(L + @"\Mozilla\Firefox\Profiles", "cache2"));

        string fivem = L + @"\FiveM\FiveM.app";
        var epic = new List<string> { L + @"\EpicGamesLauncher\Saved\Logs", L + @"\EpicGamesLauncher\Saved\Crashes" };
        epic.AddRange(Glob(L + @"\EpicGamesLauncher\Saved", "webcache*")); epic.AddRange(ue);
        var thumbs = Glob(L + @"\Microsoft\Windows\Explorer", "thumbcache_*.db").Concat(Glob(L + @"\Microsoft\Windows\Explorer", "iconcache_*.db")).ToList();
        // A pasta TEMP do usuario so entra se for mesmo de temporarios: com TEMP apontada para a raiz de um disco
        // ou para uma pasta comum, limpar apagaria arquivos da pessoa.
        string tmp = Path.GetTempPath().TrimEnd('\\');
        var temps = new List<string> { W + @"\Temp" };
        if (IsTempDir(tmp)) temps.Insert(0, tmp);
        else Doka.Log(Doka.F("A pasta TEMP aponta para {0}, que não parece ser de temporários: ela não será limpa.", tmp));

        return new List<CleanGroup> {
            new CleanGroup { Name = "Temporários do Windows", Default = true, Desc = "Pastas TEMP do usuário e do Windows. Arquivos em uso são pulados.",
                Paths = temps, Exclude = new[] { "claude", "doka-build" } },
            // Desligado por padrao: apagar faz os jogos recompilarem tudo e dar travadas nas primeiras partidas.
            new CleanGroup { Name = "Cache de shaders", Default = false, Desc = "DirectX, NVIDIA, AMD, Intel e Steam. Os jogos recriam sozinhos, mas as primeiras partidas travam enquanto isso. Ligue só se algum jogo estiver com gráfico bugado.", Paths = shaders },
            new CleanGroup { Name = "Steam", Default = true, Desc = "Cache web, logs, dumps e temporários. Não mexe em jogos, saves nem downloads em andamento.", Paths = steamPaths },
            new CleanGroup { Name = "Epic Games e jogos Unreal Engine", Default = true, Desc = "Logs, crashes e webcache de Fortnite, Valorant, Rocket League etc. Configurações e saves ficam.", Paths = epic },
            new CleanGroup { Name = "Jogos Unity", Default = true, Desc = "Player.log, output_log e pastas Crashes. Saves ficam intactos.", Paths = unity },
            new CleanGroup { Name = "Riot, Battle.net, EA, Ubisoft, GOG, Rockstar", Default = true, Desc = "Logs e cache dos launchers. Não desloga nem remove jogos.", Paths = launchers },
            new CleanGroup { Name = "Minecraft, Roblox e FiveM", Default = true, Desc = "Logs e crash-reports do Minecraft, logs do Roblox, cache de servidores do FiveM.",
                Paths = { R + @"\.minecraft\logs", R + @"\.minecraft\crash-reports", L + @"\Roblox\logs", fivem + @"\data\cache", fivem + @"\data\server-cache", fivem + @"\data\server-cache-priv", fivem + @"\logs", fivem + @"\crashes" } },
            new CleanGroup { Name = "Cache dos navegadores", Default = true, Desc = "Chrome, Edge, Brave, Opera, Vivaldi e Firefox. Só o cache: histórico, senhas e logins continuam.", Paths = browsers },
            new CleanGroup { Name = "Cache do Discord", Default = true, Desc = "Imagens e vídeos em cache. Não desloga.", Paths = { R + @"\discord\Cache", R + @"\discord\Code Cache", R + @"\discord\GPUCache" } },
            new CleanGroup { Name = "Logs, dumps e relatórios de erro do Windows", Default = true, Desc = "CrashDumps, Minidump, MEMORY.DMP, relatórios do WER e logs antigos de CBS/DISM.",
                Paths = { L + @"\CrashDumps", W + @"\Minidump", W + @"\MEMORY.DMP", W + @"\Logs\CBS", W + @"\Logs\DISM", PD + @"\Microsoft\Windows\WER\ReportArchive", PD + @"\Microsoft\Windows\WER\ReportQueue",
                          L + @"\Microsoft\Windows\WER\ReportArchive", L + @"\Microsoft\Windows\WER\ReportQueue" } },
            new CleanGroup { Name = "Miniaturas e cache de ícones", Default = true, Desc = "O Explorer recria sozinho. Os que estiverem em uso são pulados.", Paths = thumbs },
            new CleanGroup { Name = "Cache de Otimização de Entrega", Default = true, Desc = "Pedaços de atualizações que o Windows guarda para compartilhar com outros PCs.",
                Paths = { W + @"\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache" } },
            new CleanGroup { Name = "Downloads do Windows Update", Default = false, Desc = "Instaladores de atualizações já baixados. Use se o Windows Update estiver travado; ele baixa de novo o que faltar.",
                Paths = { W + @"\SoftwareDistribution\Download" }, Services = new[] { "wuauserv", "bits" } },
            new CleanGroup { Name = "Esvaziar a Lixeira", Default = false, Desc = "Apaga de vez tudo que está na Lixeira. Marque só se tiver certeza.", RecycleBin = true },
        };
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, uint flags);

    // Roda em segundo plano (Doka.Work). onGroup(indice, texto) atualiza a linha do grupo na janela.
    public static CleanStats Run(bool dry, IList<int> indices, Action<int, string> onGroup)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var total = new CleanStats();
        Doka.Log(Doka.T(dry ? "── ANÁLISE (nada é apagado) ──" : "── LIMPEZA ──"));
        foreach (int i in indices)
        {
            var g = Groups[i];
            Doka.Status(Doka.T(dry ? "Analisando" : "Limpando") + ": " + Doka.T(g.Name));
            if (g.RecycleBin)
            {
                int hr = dry ? 0 : SHEmptyRecycleBin(IntPtr.Zero, null, 0x7);      // sem confirmacao, sem barra de progresso, sem som
                bool failed = hr < 0 && hr != unchecked((int)0x8000FFFF);          // E_UNEXPECTED = a Lixeira ja estava vazia
                Doka.Log("  " + Doka.T(g.Name) + ": " + (failed ? Doka.F("não deu para esvaziar (código 0x{0:X8})", hr) : Doka.T(dry ? "será esvaziada" : "feito")));
                continue;
            }
            var st = new CleanStats();
            var stopped = new List<ServiceController>();
            if (!dry && g.Services != null)
                foreach (string svc in g.Services)
                    try
                    {
                        var sc = new ServiceController(svc);
                        if (sc.Status == ServiceControllerStatus.Running) { sc.Stop(); stopped.Add(sc); sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20)); }      // entra na lista antes de esperar: se demorar, ainda e religado no fim
                    }
                    catch { }
            foreach (string p in g.Paths)
            {
                if (string.IsNullOrEmpty(p) || !seen.Add(p)) continue;
                if (Directory.Exists(p)) ClearDir(p, dry, st, g.Exclude);
                else if (File.Exists(p)) RemoveFile(new FileInfo(p), dry, st);
            }
            foreach (var sc in stopped) try { sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20)); sc.Start(); } catch { Doka.Log("  " + Doka.F("Não deu para religar o serviço {0}; ele volta sozinho quando o Windows precisar.", sc.ServiceName)); }
            Doka.Log("  " + Doka.F("{0}: {1} em {2:N0} arquivos", Doka.T(g.Name), Doka.Size(st.Bytes), st.Files) + (st.Skipped > 0 ? "  " + Doka.F("({0} em uso, pulados)", st.Skipped) : ""));
            int idx = i; string txt = dry ? (st.Bytes == 0 ? Doka.T("vazio") : Doka.Size(st.Bytes)) : Doka.T("limpo");
            Doka.UI(() => onGroup(idx, txt));
            total.Bytes += st.Bytes; total.Files += st.Files; total.Skipped += st.Skipped;
        }
        Doka.Log(Doka.F("{0}: {1} ({2:N0} arquivos)", Doka.T(dry ? "Dá para liberar" : "Liberado"), Doka.Size(total.Bytes), total.Files));
        Doka.Log("");
        return total;
    }
}
