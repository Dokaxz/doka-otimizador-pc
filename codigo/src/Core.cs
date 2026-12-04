// Base do Doka: pastas, preferencias, backup, idioma, atividade e execucao de tarefas sem travar a janela.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Threading;

public class Settings
{
    public string Restore = "ask";          // ask = ainda nao perguntou; yes; no
    public bool AutoMem, Hotkey, AutoGame, AutoClean;
    public bool Timer = true;               // relogio em 0,5 ms no Modo Jogo
    public List<string> Games = new List<string>();   // ligam o Modo Jogo sozinhos
    public List<string> Kill = new List<string>();    // o Modo Jogo fecha ao ligar
    public long Freed; public int Cleans; public string LastClean = "", LastUpdate = "";
    public string Lang = "";                // pt (padrao) ou en
}

public static class Doka
{
    public static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Doka");
    public static readonly string BackupFile = Path.Combine(DataDir, "backup.json");
    public static readonly string SettingsFile = Path.Combine(DataDir, "settings.json");
    public static readonly string Sys32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
    public static readonly string SysDrive = Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\');
    public static readonly string ExePath = Assembly.GetExecutingAssembly().Location;
    public static Settings S = new Settings();
    public static Dispatcher D;
    public static bool En;                  // interface em ingles
    public static CultureInfo Culture = CultureInfo.CurrentCulture;

    static readonly Regex NameRx = new Regex(@"^[\w .\-]{1,64}$");
    public static readonly string[] Protected = { "explorer", "csrss", "winlogon", "wininit", "services", "lsass", "smss", "svchost", "dwm", "System", "Idle", "Registry",
        "fontdrvhost", "sihost", "ctfmon", "audiodg", "spoolsv", "MsMpEng", "SecurityHealthService", "conhost", "Doka", "powershell", "taskhostw", "RuntimeBroker" };
    public static bool IsProtected(string n) { return Protected.Any(p => string.Equals(p, n, StringComparison.OrdinalIgnoreCase)); }
    public static bool ValidName(string n) { return n != null && NameRx.IsMatch(n); }

    // ── JSON ──
    public static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
    public static Dictionary<string, object> ReadJson(string path)
    {
        try { if (File.Exists(path)) return Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(path, Encoding.UTF8)); } catch { }
        return null;
    }
    public static void WriteJson(string path, object obj)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, Json.Serialize(obj), new UTF8Encoding(false));      // grava inteiro antes de trocar: nunca deixa o arquivo pela metade
        if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
    }
    public static string Str(object o) { return o == null ? "" : Convert.ToString(o, CultureInfo.InvariantCulture); }

    // ── preferencias ──
    public static void LoadSettings()
    {
        // O app ja teve outros nomes: aproveita o backup e as preferencias de quem ja usou.
        foreach (string old in new[] { "DocaNZS", "GameTuner" })
        {
            string od = Path.Combine(Path.GetDirectoryName(DataDir), old);
            if (!Directory.Exists(DataDir) && Directory.Exists(od))
                try { Directory.CreateDirectory(DataDir); foreach (string f in Directory.GetFiles(od)) File.Copy(f, Path.Combine(DataDir, Path.GetFileName(f))); } catch { }
        }
        var j = ReadJson(SettingsFile);
        if (j != null)
        {
            Func<string, bool> flag = k => j.ContainsKey(k) && j[k] is bool && (bool)j[k];
            S.AutoMem = flag("AutoMem"); S.Hotkey = flag("Hotkey"); S.AutoGame = flag("AutoGame"); S.AutoClean = flag("AutoClean");
            if (j.ContainsKey("Timer") && j["Timer"] is bool) S.Timer = (bool)j["Timer"];
            string r = Str(j.ContainsKey("Restore") ? j["Restore"] : null);
            if (r == "yes" || r == "no" || r == "ask") S.Restore = r;
            S.Games = Names(j, "Games", false); S.Kill = Names(j, "Kill", true);
            try { S.Freed = Convert.ToInt64(j.ContainsKey("Freed") ? j["Freed"] : 0); S.Cleans = Convert.ToInt32(j.ContainsKey("Cleans") ? j["Cleans"] : 0); } catch { }
            DateTime d;
            string lc = Str(j.ContainsKey("LastClean") ? j["LastClean"] : null);
            if (DateTime.TryParse(lc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out d)) S.LastClean = lc;
            S.LastUpdate = Str(j.ContainsKey("LastUpdate") ? j["LastUpdate"] : null);
            string lang = Str(j.ContainsKey("Lang") ? j["Lang"] : null);
            if (lang == "pt" || lang == "en") S.Lang = lang;
        }
        En = S.Lang == "en";      // portugues por padrao (muito Windows de jogador vem em ingles); ingles so escolhendo em Ajustes
        string forced = Environment.GetEnvironmentVariable("DOKA_LANG");      // so para testes
        if (forced == "en" || forced == "pt") En = forced == "en";
        Culture = CultureInfo.GetCultureInfo(En ? "en-US" : "pt-BR");
        Thread.CurrentThread.CurrentCulture = Culture;
        LoadLanguage();
    }
    static List<string> Names(Dictionary<string, object> j, string key, bool kill)
    {
        var list = new List<string>();
        var arr = j.ContainsKey(key) ? j[key] as IEnumerable : null;
        if (arr == null || j[key] is string) return list;
        foreach (object o in arr)
        {
            string n = o as string;
            if (ValidName(n) && !(kill && IsProtected(n)) && !list.Contains(n) && list.Count < 30) list.Add(n);
        }
        return list;
    }
    public static void SaveSettings()
    {
        try
        {
            WriteJson(SettingsFile, new Dictionary<string, object> {
                { "Restore", S.Restore }, { "AutoMem", S.AutoMem }, { "Hotkey", S.Hotkey }, { "AutoGame", S.AutoGame }, { "AutoClean", S.AutoClean },
                { "Timer", S.Timer }, { "Games", S.Games }, { "Kill", S.Kill }, { "Freed", S.Freed }, { "Cleans", S.Cleans },
                { "LastClean", S.LastClean }, { "LastUpdate", S.LastUpdate }, { "Lang", S.Lang } });
        }
        catch (Exception e) { Log(T("Não deu para salvar as preferências") + ": " + e.Message); }
    }

    // ── idioma ──
    // O texto do app e escrito em portugues; lang\en.txt traz "portugues ⇒ ingles" para cada frase (\n = quebra de linha).
    static Dictionary<string, string> en = new Dictionary<string, string>();
    static void LoadLanguage()
    {
        if (!En) return;
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("en.txt"))
        {
            if (s == null) return;
            using (var r = new StreamReader(s, Encoding.UTF8))
            {
                string line;
                while ((line = r.ReadLine()) != null)
                {
                    int sep = line.IndexOf(" ⇒ ");
                    if (sep > 0) en[line.Substring(0, sep)] = line.Substring(sep + 3).Replace("\\n", "\n");
                }
            }
        }
    }
    public static string T(string pt)
    {
        if (!En || string.IsNullOrEmpty(pt)) return pt;
        string v;
        return en.TryGetValue(pt.Replace("\n", "\\n"), out v) || en.TryGetValue(pt, out v) ? v : pt;
    }
    public static string F(string pt, params object[] a) { return string.Format(Culture, T(pt), a); }

    public static string Size(long b)
    {
        // troca de unidade aos 1000 (e nao 1024) para nunca mostrar "1.001 KB"
        if (b >= 1000L << 20) return string.Format(Culture, "{0:N2} GB", b / 1073741824.0);
        if (b >= 1000L << 10) return string.Format(Culture, "{0:N1} MB", b / 1048576.0);
        return string.Format(Culture, "{0:N0} KB", b / 1024.0);
    }
    public static string Plural(int n, string one, string many) { return n == 1 ? T(one) : T(many); }

    // ── atividade e status (podem ser chamados de qualquer thread) ──
    public static Action<string> LogSink, StatusSink;
    public static void Log(string s) { if (LogSink != null) UI(() => LogSink(s)); }
    public static void Status(string s) { if (StatusSink != null) UI(() => StatusSink(s)); }
    public static void UI(Action a)
    {
        if (D == null || D.CheckAccess()) a(); else D.BeginInvoke(a);
    }
    public static T2 UIGet<T2>(Func<T2> f) { return D == null || D.CheckAccess() ? f() : (T2)D.Invoke(f); }

    // ── tarefa em segundo plano com a janela ocupada ──
    // A janela continua respondendo (o laco de mensagens roda enquanto espera); a tarefa nao pode mexer na janela direto: usa UI().
    public static bool Busy;
    public static Action<bool> BusySink;
    public static void Work(Action job)
    {
        if (Busy) return;
        Busy = true;
        if (BusySink != null) BusySink(true);
        Exception err = null;
        var frame = new DispatcherFrame();
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try { job(); } catch (Exception e) { err = e; }
            D.BeginInvoke(new Action(() => frame.Continue = false));
        });
        Dispatcher.PushFrame(frame);
        Busy = false;
        if (BusySink != null) BusySink(false);
        if (err != null) Log(T("Falhou") + ": " + err.Message);
    }
    // Deixa a janela processar o que esta na fila (desenho, cliques).
    public static void Pump() { D.Invoke(DispatcherPriority.Background, new Action(() => { })); }
    // Espera sem travar a janela (para tarefas que ja rodam no fio da janela).
    public static void Wait(Func<bool> done, int ms = 50)
    {
        while (!done())
        {
            var frame = new DispatcherFrame();
            var t = new DispatcherTimer(TimeSpan.FromMilliseconds(ms), DispatcherPriority.Background, (s, e) => { ((DispatcherTimer)s).Stop(); frame.Continue = false; }, D);
            t.Start();
            Dispatcher.PushFrame(frame);
        }
    }

    // Roda um programa do Windows e manda a saida para a atividade; linhas com % vao para o status (progresso).
    // CmdErrors conta os comandos que sairam com erro (as Ferramentas zeram antes e conferem depois).
    public static int CmdErrors;
    public static int RunCmd(string exe, string args, Encoding enc = null, bool progress = true)
    {
        if (enc == null) enc = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
        var psi = new System.Diagnostics.ProcessStartInfo(Path.Combine(Sys32, exe), args)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = enc, StandardErrorEncoding = enc
        };
        using (var p = System.Diagnostics.Process.Start(psi))
        {
            var errTask = p.StandardError.ReadToEndAsync();
            string line;
            var pct = new Regex(@"\d\s*%");
            while ((line = p.StandardOutput.ReadLine()) != null)
            {
                line = line.Trim();
                if (progress && pct.IsMatch(line)) Status(line);
                else if (line != "") Log("  " + line);
            }
            p.WaitForExit();
            string e = errTask.Result.Trim();
            if (e != "") Log("  " + e);
            if (p.ExitCode != 0) { CmdErrors++; Log("  " + F("{0} terminou com código de erro {1}.", exe, p.ExitCode)); }
            return p.ExitCode;
        }
    }
}
