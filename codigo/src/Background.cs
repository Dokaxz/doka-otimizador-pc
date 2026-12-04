// Segundo plano: abrir com o Windows, atalho Ctrl+Alt+M, limpeza semanal, procura de versao nova e icone perto do relogio.
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Forms;

static partial class App
{
    // ── abrir com o Windows ──
    // Tarefa agendada que roda o Doka.exe como administrador ao entrar na conta (sem pedir permissao a cada vez), ja escondido (--tray).
    const string TaskName = "Doka";
    static string Schtasks(string args, out int code)
    {
        var psi = new ProcessStartInfo(Path.Combine(Doka.Sys32, "schtasks.exe"), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using (var p = Process.Start(psi))
        {
            var err = p.StandardError.ReadToEndAsync();
            string o = p.StandardOutput.ReadToEnd(); p.WaitForExit(); code = p.ExitCode;
            return code == 0 ? o : err.Result;
        }
    }
    // Caminho do programa que a tarefa abre (null = nao existe).
    static string AutoStartTarget()
    {
        int code; string xml = Schtasks("/Query /TN \"" + TaskName + "\" /XML", out code);
        if (code != 0) return null;
        var m = Regex.Match(xml, "<Command>(.*?)</Command>");
        return m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value).Trim('"') : "";
    }
    static void SetAutoStart(bool on)
    {
        int code; string o;
        if (!on) { o = Schtasks("/Delete /TN \"" + TaskName + "\" /F", out code); if (code != 0) throw new Exception(o.Trim()); return; }
        string user = SecurityElement.Escape(WindowsIdentity.GetCurrent().Name);
        string xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?><Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">" +
            "<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + user + "</UserId><Delay>PT15S</Delay></LogonTrigger></Triggers>" +
            "<Principals><Principal id=\"Author\"><UserId>" + user + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>" +
            "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>" +
            "<ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Enabled>true</Enabled></Settings>" +
            "<Actions Context=\"Author\"><Exec><Command>" + SecurityElement.Escape(Doka.ExePath) + "</Command><Arguments>--tray</Arguments></Exec></Actions></Task>";
        string file = Path.Combine(Path.GetTempPath(), "doka-task.xml");
        File.WriteAllText(file, xml, Encoding.Unicode);
        try { o = Schtasks("/Create /TN \"" + TaskName + "\" /XML \"" + file + "\" /F", out code); } finally { File.Delete(file); }
        if (code != 0) throw new Exception(o.Trim());
    }
    // Se o exe mudou de pasta, a tarefa passa a abrir o lugar novo.
    static void RepairAutoStart()
    {
        string t = AutoStartTarget();
        if (t != null && !string.Equals(t, Doka.ExePath, StringComparison.OrdinalIgnoreCase)) try { SetAutoStart(true); } catch { }
    }

    // ── atalho Ctrl+Alt+M: a thread nativa limpa o cache; aqui so se registra o que aconteceu ──
    static int hotHits;
    static bool SetHotkey(bool on) { if (!on) { DokaNative.StopHotkey(); return true; } return DokaNative.StartHotkey(3, 0x4D); }      // 3 = Ctrl + Alt; 0x4D = M
    static void UpdateHotkey()
    {
        int n = DokaNative.HotkeyHits;
        if (n == hotHits) return;
        hotHits = n;
        Doka.Log(Doka.F("Atalho Ctrl+Alt+M: cache da memória limpo ({0:N1} GB liberados).", DokaNative.HotkeyFreed / 1073741824.0));
    }

    // ── limpeza semanal: com o app aberto (pode estar na bandeja), se a ultima tem 7 dias ou mais ──
    static bool WeeklyDue()
    {
        if (!Doka.S.AutoClean || Doka.Busy || game != null) return false;
        DateTime last;
        if (!DateTime.TryParse(Doka.S.LastClean, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out last)) return true;
        return (DateTime.Now - last.ToLocalTime()).TotalDays >= 7;
    }

    // ── versao nova ──
    // Procura a versao mais nova publicada no GitHub (Releases). Fica desligado enquanto UpdateRepo estiver vazio.
    // Para ligar: publique o Doka.exe num repositorio do GitHub e ponha aqui "usuario/repositorio".
    const string UpdateRepo = "";
    static Row UpdateRow;
    static Version AppVersion() { return typeof(App).Assembly.GetName().Version; }
    static void CheckUpdate(bool quiet)
    {
        if (UpdateRepo == "") return;
        string tag = null, url = null, err = null;
        Doka.Work(() =>
        {
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                using (var wc = new WebClient())
                {
                    wc.Headers[HttpRequestHeader.UserAgent] = "Doka";
                    var j = Doka.Json.Deserialize<System.Collections.Generic.Dictionary<string, object>>(wc.DownloadString("https://api.github.com/repos/" + UpdateRepo + "/releases/latest"));
                    tag = Doka.Str(j["tag_name"]); url = Doka.Str(j["html_url"]);
                }
            }
            catch (Exception e) { err = e.Message; }
        });
        if (err != null) { if (!quiet) Doka.Log(Doka.T("Não deu para procurar atualização") + " (" + err + ")."); return; }
        Doka.S.LastUpdate = DateTime.Now.ToString("o", CultureInfo.InvariantCulture); Doka.SaveSettings();
        Version v;
        if (!Version.TryParse(Regex.Replace(tag ?? "", "^[vV]", ""), out v)) return;
        if (v > AppVersion())
        {
            UpdateRow.Title.Text = Doka.F("Versão {0} disponível", v);
            UpdateRow.Desc.Text = Doka.T("Abre a página da versão nova para baixar. Feche o Doka antes de trocar o arquivo.");
            var b = (System.Windows.Controls.Button)UpdateRow.Slot.Content; b.Content = Doka.T("Baixar"); b.Tag = url;
            ShowTip(Doka.F("Doka {0} disponível. Veja em Ajustes.", v));
            Doka.Log(Doka.F("Doka {0} disponível.", v));
        }
        else if (!quiet) Doka.Log(Doka.T("O Doka já está na versão mais nova."));
    }

    // ── icone perto do relogio ──
    static NotifyIcon Tray; static ToolStripMenuItem TrayGame; static System.Drawing.Icon AppIcon;
    static void ShowMain()
    {
        W.Show();
        if (W.WindowState == WindowState.Minimized) W.WindowState = WindowState.Normal;
        W.Activate();
    }
    static void ShowTip(string text) { if (Tray != null && !W.IsVisible) Tray.ShowBalloonTip(4000, "Doka", text, ToolTipIcon.None); }
    static ToolStripMenuItem TrayItem(ToolStripItemCollection items, string text, Action click)
    {
        var i = new ToolStripMenuItem(Doka.T(text)) { ForeColor = System.Drawing.Color.White };
        if (click != null) i.Click += (s, e) => click();
        items.Add(i);
        return i;
    }
    static void InitTray()
    {
        Tray = new NotifyIcon { Icon = AppIcon, Text = "Doka" };
        var menu = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new DokaMenuColors()), ShowImageMargin = false, ShowCheckMargin = true };
        var open = TrayItem(menu.Items, "Abrir o Doka", ShowMain);
        open.Font = new System.Drawing.Font(open.Font, System.Drawing.FontStyle.Bold);
        menu.Items.Add(new ToolStripSeparator());
        TrayGame = TrayItem(menu.Items, "Modo Jogo", () => SetGameMode(game == null));
        TrayItem(menu.Items, "Limpar cache da memória", CacheClean);
        var plan = TrayItem(menu.Items, "Plano de energia", null);
        ((ToolStripDropDownMenu)plan.DropDown).ShowImageMargin = false;
        plan.DropDown.Renderer = menu.Renderer;
        foreach (var p in Plans) { string k = p.Key; TrayItem(plan.DropDownItems, p.Label, () => SetPlan(k)); }
        menu.Items.Add(new ToolStripSeparator());
        TrayItem(menu.Items, "Sair", () => W.Close());
        menu.Opening += (s, e) => TrayGame.Checked = game != null;
        Tray.ContextMenuStrip = menu;
        Tray.DoubleClick += (s, e) => ShowMain();
        Tray.Visible = true;
    }
}
