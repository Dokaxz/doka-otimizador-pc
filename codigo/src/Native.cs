using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public static class DokaNative
{
    [StructLayout(LayoutKind.Sequential)]
    struct MEMORYSTATUSEX
    {
        public uint dwLength; public uint dwMemoryLoad;
        public ulong ullTotalPhys; public ulong ullAvailPhys; public ulong ullTotalPageFile; public ulong ullAvailPageFile;
        public ulong ullTotalVirtual; public ulong ullAvailVirtual; public ulong ullAvailExtendedVirtual;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct TOKPRIV { public int Count; public long Luid; public int Attr; }
    [StructLayout(LayoutKind.Sequential)]
    struct PERFINFO
    {
        public int cb;
        public IntPtr CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable, SystemCache, KernelTotal, KernelPaged, KernelNonpaged, PageSize;
        public int HandleCount, ProcessCount, ThreadCount;
    }

    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] static extern bool SetSystemFileCacheSize(IntPtr min, IntPtr max, int flags);
    [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr h);
    [DllImport("psapi.dll")] static extern bool GetPerformanceInfo(out PERFINFO pi, int cb);
    [DllImport("ntdll.dll")] static extern int NtSetSystemInformation(int cls, ref int info, int len);
    [DllImport("advapi32.dll")] static extern bool OpenProcessToken(IntPtr h, uint access, out IntPtr token);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValue(string sys, string name, out long luid);
    [DllImport("advapi32.dll")] static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TOKPRIV tp, int len, IntPtr prev, IntPtr ret);

    static long pIdle, pKernel, pUser;

    // { total, disponivel } em bytes
    public static ulong[] Memory()
    {
        MEMORYSTATUSEX m = new MEMORYSTATUSEX();
        m.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
        GlobalMemoryStatusEx(ref m);
        return new ulong[] { m.ullTotalPhys, m.ullAvailPhys };
    }

    // { bytes em cache (lista em espera + cache do sistema), numero de processos }
    public static ulong[] CacheAndProcesses()
    {
        PERFINFO pi;
        if (!GetPerformanceInfo(out pi, Marshal.SizeOf(typeof(PERFINFO)))) return new ulong[] { 0, 0 };
        return new ulong[] { (ulong)pi.SystemCache.ToInt64() * (ulong)pi.PageSize.ToInt64(), (ulong)pi.ProcessCount };
    }

    // uso de CPU (%) desde a chamada anterior
    public static double Cpu()
    {
        long idle, kernel, user;
        if (!GetSystemTimes(out idle, out kernel, out user)) return 0;
        long dIdle = idle - pIdle, dTotal = (kernel - pKernel) + (user - pUser);
        bool first = pKernel == 0 && pUser == 0;
        pIdle = idle; pKernel = kernel; pUser = user;
        if (first || dTotal <= 0) return 0;
        return Math.Max(0, Math.Min(100, 100.0 * (dTotal - dIdle) / dTotal));
    }

    static void EnablePrivilege(string name)
    {
        IntPtr token;
        if (!OpenProcessToken(Process.GetCurrentProcess().Handle, 0x28, out token)) return;
        try
        {
            TOKPRIV tp = new TOKPRIV(); tp.Count = 1; tp.Attr = 2;
            if (LookupPrivilegeValue(null, name, out tp.Luid)) AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
        }
        finally { CloseHandle(token); }
    }

    // Devolve ao sistema a memoria que os programas nao estao usando. Retorna quantos processos foram tratados.
    public static int TrimWorkingSets()
    {
        EnablePrivilege("SeDebugPrivilege");
        int n = 0;
        foreach (Process p in Process.GetProcesses())
        {
            try { if (EmptyWorkingSet(p.Handle)) n++; } catch { } finally { p.Dispose(); }
        }
        return n;
    }

    // Esvazia o cache da memoria: cache de arquivos do sistema, paginas modificadas e a lista em espera.
    public static bool PurgeCache()
    {
        EnablePrivilege("SeProfileSingleProcessPrivilege");
        EnablePrivilege("SeIncreaseQuotaPrivilege");
        SetSystemFileCacheSize(new IntPtr(-1), new IntPtr(-1), 0);
        int cmd = 3;                                             // MemoryFlushModifiedList
        NtSetSystemInformation(80, ref cmd, 4);                  // 80 = SystemMemoryListInformation
        cmd = 4;                                                 // MemoryPurgeStandbyList
        return NtSetSystemInformation(80, ref cmd, 4) == 0;
    }

    // ── Modo Jogo: quem esta em primeiro plano em tela cheia ──
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public int dwFlags; }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);

    // Id do processo dono da janela em primeiro plano, se ela cobre o monitor inteiro; senao 0.
    public static int ForegroundFullscreenPid()
    {
        IntPtr h = GetForegroundWindow();
        if (h == IntPtr.Zero) return 0;
        StringBuilder cls = new StringBuilder(64);
        GetClassName(h, cls, 64);
        string c = cls.ToString();
        if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd") return 0;      // area de trabalho e barra de tarefas
        RECT r; MONITORINFO mi = new MONITORINFO(); mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
        if (!GetWindowRect(h, out r) || !GetMonitorInfo(MonitorFromWindow(h, 2), ref mi)) return 0;
        if (r.L > mi.rcMonitor.L || r.T > mi.rcMonitor.T || r.R < mi.rcMonitor.R || r.B < mi.rcMonitor.B) return 0;
        uint pid; GetWindowThreadProcessId(h, out pid);
        return (int)pid;
    }

    // ── placa de video ──
    static Dictionary<string, CounterSample> gpuPrev = new Dictionary<string, CounterSample>();
    static PerformanceCounterCategory gpuCat;
    static bool gpuFailed;

    // Uso da placa de video (%), como no Gerenciador de Tarefas: a maior soma entre os tipos de motor de cada placa.
    // -1 = este Windows nao expoe o contador.
    public static double Gpu()
    {
        if (gpuFailed) return -1;
        try
        {
            if (gpuCat == null) gpuCat = new PerformanceCounterCategory("GPU Engine");
            InstanceDataCollection data = gpuCat.ReadCategory()["Utilization Percentage"];
            if (data == null) { gpuFailed = true; return -1; }
            Dictionary<string, CounterSample> now = new Dictionary<string, CounterSample>();
            Dictionary<string, double> byEngine = new Dictionary<string, double>();
            foreach (InstanceData d in data.Values)
            {
                string name = d.InstanceName;       // pid_N_luid_A_B_phys_0_eng_0_engtype_3D
                now[name] = d.Sample;
                CounterSample old;
                if (!gpuPrev.TryGetValue(name, out old)) continue;
                int a = name.IndexOf("luid_", StringComparison.Ordinal), b = name.IndexOf("_phys_", StringComparison.Ordinal), e = name.IndexOf("engtype_", StringComparison.Ordinal);
                string key = (a >= 0 && b > a && e > b) ? name.Substring(a, b - a) + name.Substring(e) : name;
                double sum; byEngine.TryGetValue(key, out sum);
                byEngine[key] = sum + CounterSample.Calculate(old, d.Sample);
            }
            gpuPrev = now;
            double max = 0;
            foreach (double v in byEngine.Values) if (v > max) max = v;
            return Math.Min(100, max);
        }
        catch { gpuFailed = true; return -1; }
    }

    // ── disco: tamanho das pastas e os maiores arquivos, em segundo plano ──
    public class DiskScan
    {
        public string Root;
        public volatile string Current = "";
        public volatile bool Done;
        public long Total;
        public List<KeyValuePair<string, long>> Folders = new List<KeyValuePair<string, long>>();
        public List<KeyValuePair<string, long>> Files = new List<KeyValuePair<string, long>>();
        const int Keep = 30;
        long minKept;

        void Offer(string path, long size)
        {
            if (Files.Count >= Keep && size <= minKept) return;
            Files.Add(new KeyValuePair<string, long>(path, size));
            if (Files.Count > Keep * 2) Trim();
        }
        void Trim()
        {
            Files.Sort((x, y) => y.Value.CompareTo(x.Value));
            if (Files.Count > Keep) Files.RemoveRange(Keep, Files.Count - Keep);
            minKept = Files.Count >= Keep ? Files[Files.Count - 1].Value : 0;
        }
        long Walk(DirectoryInfo dir)
        {
            long sum = 0;
            FileSystemInfo[] items;
            try { items = dir.GetFileSystemInfos(); } catch { return 0; }
            foreach (FileSystemInfo it in items)
            {
                if ((it.Attributes & FileAttributes.ReparsePoint) != 0) continue;       // nao segue atalhos de pasta
                DirectoryInfo d = it as DirectoryInfo;
                if (d != null) { sum += Walk(d); continue; }
                long len = 0;
                try { len = ((FileInfo)it).Length; } catch { }
                sum += len;
                Offer(it.FullName, len);
            }
            return sum;
        }
        public void Run()
        {
            try
            {
                long loose = 0;
                FileSystemInfo[] items;
                try { items = new DirectoryInfo(Root).GetFileSystemInfos(); } catch { items = new FileSystemInfo[0]; }
                foreach (FileSystemInfo it in items)
                {
                    if ((it.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    DirectoryInfo d = it as DirectoryInfo;
                    if (d != null)
                    {
                        Current = d.Name;
                        long s = Walk(d);
                        Folders.Add(new KeyValuePair<string, long>(d.FullName, s));
                        Total += s;
                        continue;
                    }
                    long len = 0;
                    try { len = ((FileInfo)it).Length; } catch { }
                    loose += len;
                    Offer(it.FullName, len);
                }
                Total += loose;
                Folders.Sort((x, y) => y.Value.CompareTo(x.Value));
                Trim();
            }
            finally { Done = true; }
        }
    }

    // ── atalho de teclado global ──
    // Uma thread propria espera a combinacao e limpa o cache na hora, mesmo com a janela escondida ou um jogo em tela cheia.
    [StructLayout(LayoutKind.Sequential)]
    struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam; public IntPtr lParam; public uint time; public int x; public int y; }
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] static extern int GetMessage(out MSG msg, IntPtr hWnd, uint min, uint max);
    [DllImport("user32.dll")] static extern bool PostThreadMessage(uint threadId, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool MessageBeep(uint type);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

    static uint hotThread;
    static Thread hotWorker;
    public static volatile int HotkeyHits;      // quantas vezes o atalho foi usado (a janela le e avisa)
    public static long HotkeyFreed;             // bytes liberados na ultima vez

    public static bool StartHotkey(uint mods, uint vk)
    {
        StopHotkey();
        bool ok = false;
        ManualResetEvent ready = new ManualResetEvent(false);
        Thread t = new Thread(delegate()
        {
            ok = RegisterHotKey(IntPtr.Zero, 1, mods | 0x4000, vk);      // 0x4000 = nao repete com a tecla segurada
            if (ok) hotThread = GetCurrentThreadId();
            ready.Set();
            if (!ok) return;
            MSG m;
            while (GetMessage(out m, IntPtr.Zero, 0, 0) > 0)
            {
                if (m.message != 0x0312) continue;                       // WM_HOTKEY
                long before = (long)CacheAndProcesses()[0];
                PurgeCache();
                Thread.Sleep(300);
                Interlocked.Exchange(ref HotkeyFreed, Math.Max(0, before - (long)CacheAndProcesses()[0]));
                HotkeyHits++;
                MessageBeep(0);
            }
            UnregisterHotKey(IntPtr.Zero, 1);
        });
        t.IsBackground = true;
        t.Start();
        ready.WaitOne();
        if (ok) hotWorker = t;
        return ok;
    }
    public static void StopHotkey()
    {
        if (hotThread == 0) return;
        PostThreadMessage(hotThread, 0x0012, IntPtr.Zero, IntPtr.Zero);      // WM_QUIT
        if (hotWorker != null) hotWorker.Join(2000);                         // espera soltar a combinacao antes de registrar de novo
        hotThread = 0; hotWorker = null;
    }

    // ── precisao do relogio do Windows (timer resolution) ──
    // Pede 0,5 ms enquanto o Modo Jogo esta ligado; o Windows volta ao normal ao liberar ou quando o app fecha.
    [DllImport("ntdll.dll")] static extern int NtSetTimerResolution(uint desired, bool set, out uint current);
    [DllImport("ntdll.dll")] static extern int NtQueryTimerResolution(out uint min, out uint max, out uint current);
    static bool timerHeld;
    public static double SetTimerResolution(bool on)      // devolve a resolucao atual em ms
    {
        uint cur;
        if (on != timerHeld)
        {
            uint min, max, now;
            NtQueryTimerResolution(out min, out max, out now);      // max = o mais fino que o PC aceita (5000 = 0,5 ms)
            NtSetTimerResolution(on ? Math.Max(max, 5000u) : 0, on, out cur);
            timerHeld = on;
        }
        uint a, b, c;
        NtQueryTimerResolution(out a, out b, out c);
        return c / 10000.0;
    }

    // ── tempo de resposta de um servidor DNS ──
    // Manda uma pergunta DNS de verdade (registro A) por UDP e mede quanto demora a resposta. -1 = nao respondeu.
    public static double DnsQueryMs(string server, string host, int timeoutMs)
    {
        try
        {
            List<byte> q = new List<byte>();
            ushort id = (ushort)new Random().Next(1, 65535);
            q.AddRange(new byte[] { (byte)(id >> 8), (byte)id, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0 });
            foreach (string part in host.Split('.')) { q.Add((byte)part.Length); q.AddRange(Encoding.ASCII.GetBytes(part)); }
            q.AddRange(new byte[] { 0, 0, 1, 0, 1 });
            using (System.Net.Sockets.UdpClient u = new System.Net.Sockets.UdpClient())
            {
                u.Client.ReceiveTimeout = timeoutMs;
                u.Connect(System.Net.IPAddress.Parse(server), 53);
                Stopwatch sw = Stopwatch.StartNew();
                u.Send(q.ToArray(), q.Count);
                System.Net.IPEndPoint ep = null;
                byte[] r = u.Receive(ref ep);
                sw.Stop();
                if (r.Length < 12 || r[0] != q[0] || r[1] != q[1]) return -1;
                return sw.Elapsed.TotalMilliseconds;
            }
        }
        catch { return -1; }
    }

    public static DiskScan StartDiskScan(string root)
    {
        DiskScan s = new DiskScan();
        s.Root = root;
        Thread t = new Thread(s.Run);
        t.IsBackground = true;
        t.Priority = ThreadPriority.BelowNormal;
        t.Start();
        return s;
    }
}

// Cores do menu da bandeja no tema do app (o padrao do Windows e claro).
public class DokaMenuColors : System.Windows.Forms.ProfessionalColorTable
{
    static readonly System.Drawing.Color Bg = System.Drawing.Color.FromArgb(18, 18, 18);
    static readonly System.Drawing.Color Hi = System.Drawing.Color.FromArgb(38, 38, 38);
    static readonly System.Drawing.Color Ln = System.Drawing.Color.FromArgb(46, 46, 46);
    public override System.Drawing.Color ToolStripDropDownBackground { get { return Bg; } }
    public override System.Drawing.Color ImageMarginGradientBegin { get { return Bg; } }
    public override System.Drawing.Color ImageMarginGradientMiddle { get { return Bg; } }
    public override System.Drawing.Color ImageMarginGradientEnd { get { return Bg; } }
    public override System.Drawing.Color MenuBorder { get { return Ln; } }
    public override System.Drawing.Color MenuItemBorder { get { return Hi; } }
    public override System.Drawing.Color MenuItemSelected { get { return Hi; } }
    public override System.Drawing.Color MenuItemSelectedGradientBegin { get { return Hi; } }
    public override System.Drawing.Color MenuItemSelectedGradientEnd { get { return Hi; } }
    public override System.Drawing.Color MenuItemPressedGradientBegin { get { return Hi; } }
    public override System.Drawing.Color MenuItemPressedGradientEnd { get { return Hi; } }
    public override System.Drawing.Color SeparatorDark { get { return Ln; } }
    public override System.Drawing.Color SeparatorLight { get { return Ln; } }
    public override System.Drawing.Color CheckBackground { get { return Hi; } }
    public override System.Drawing.Color CheckSelectedBackground { get { return Hi; } }
    public override System.Drawing.Color CheckPressedBackground { get { return Hi; } }
}