// 한글 패치 적용기 (korean-patch-release 스킬의 틀로 생성)
// xdelta3.exe(내장)에 패치를 표준 입력으로 넣고, 나온 파일을 저장하면서 MD5를 함께 확인한다.
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("기렌의 야망 지온의 계보 한글 패치 v1.0")]
[assembly: AssemblyProduct("기렌의 야망 지온의 계보 한글 패치 v1.0")]
[assembly: AssemblyVersion("1.0.0.0")]

class Disc
{
    public string Name, Patch, PatchMd5, SrcMd5, OutMd5, Gap, Start; public long Size;
}

static class Info
{
    public const string Title = "기렌의 야망 지온의 계보 한글 패치 v1.0", Url = "https://github.com/hollantopia/gihren-korean-patch", OutDir = "한글판";
    public const string Filter = "디스크 이미지 (*.img, *.bin)|*.img;*.bin";
    // 원본과 한글판은 크기가 같다. 어느 디스크인지는 크기로 가리고, 맞는 원본인지는 MD5로 확인한다
    public static readonly Disc[] Discs =
    {
        new Disc { Name = "디스크 1 (지구연방군)", Size = 733976880L, Patch = "Gihren_KO_v1.0_disc1.xdelta", PatchMd5 = "d2af51f46310e86a47046eea3d659d29", SrcMd5 = "7cfc212f7735c9ebaf3a3e014f7186b7", OutMd5 = "c352b3a5a9609801901ffa19f71b391a", Gap = "68:10:61", Start = "68:12:61" },
        new Disc { Name = "디스크 2 (지온 공국군)", Size = 737965872L, Patch = "Gihren_KO_v1.0_disc2.xdelta", PatchMd5 = "ff3038ec4295f659065cc925654eb953", SrcMd5 = "552bb7c2753cd2b2d5ee966467a088fe", OutMd5 = "277083f3df009eb337f1aca515fc8864", Gap = "68:28:66", Start = "68:30:66" },
    };
    public static int Find(string f) { long n; try { n = new FileInfo(f).Length; } catch (Exception) { return -1; } return Array.FindIndex(Discs, d => d.Size == n); }
    // 폴더에서 디스크 이미지를 찾는다. 같은 크기가 둘 이상이면 첫 번째
    public static string[] Scan(string dir)
    {
        var r = new string[2]; string[] all; try { all = Directory.GetFiles(dir); } catch (Exception) { return r; }
        Array.Sort(all, StringComparer.OrdinalIgnoreCase);
        foreach (var f in all)
        {
            string e = Path.GetExtension(f).ToLowerInvariant(); if (e != ".img" && e != ".bin") continue;
            int i = Find(f); if (i >= 0 && r[i] == null) r[i] = f;
        }
        return r;
    }
}

class PatchError : Exception { public PatchError(string m) : base(m) { } }

// 창과 분리된 실제 작업. report(단계 문구, 0~1000)
class Job
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern uint GetShortPathName(string l, StringBuilder s, uint n);

    public volatile bool Cancel;
    readonly Action<string, int> report;
    public Job(Action<string, int> r) { report = r; }

    void Check() { if (Cancel) throw new OperationCanceledException(); }

    int lo, hi; void Report(string s, int v) { report(s, lo + (hi - lo) * v / 1000); }

    string Md5(string path, string label, int from, int to)
    {
        using (var h = MD5.Create())
        using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan))
        {
            var b = new byte[4 << 20]; long done = 0; int n;
            while ((n = f.Read(b, 0, b.Length)) > 0)
            {
                Check(); h.TransformBlock(b, 0, n, null, 0); done += n;
                Report(label, from + (int)((to - from) * done / f.Length));
            }
            h.TransformFinalBlock(b, 0, 0); return Hex(h.Hash);
        }
    }
    static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }

    // xdelta3는 시스템 코드 페이지에 없는 글자가 든 경로를 열지 못한다
    static string ToolPath(string p)
    {
        Func<string, bool> ok = s => Encoding.Default.GetString(Encoding.Default.GetBytes(s)) == s;
        if (ok(p)) return p;
        var sb = new StringBuilder(2048);
        if (GetShortPathName(p, sb, 2048) > 0 && ok(sb.ToString())) return sb.ToString();
        throw new PatchError("원본 파일의 경로에 처리할 수 없는 글자가 있습니다.\n파일과 폴더 이름을 영문으로 바꾼 뒤 다시 시도해 주세요.");
    }

    // srcs: 디스크 1, 2의 원본 (없으면 null). 결과는 dir에 원본과 같은 이름으로 만든다
    public void RunAll(string[] srcs, string pdir, string dir)
    {
        dir = Path.GetFullPath(dir); int n = 0, k = 0; long need = 64L << 20;
        for (int i = 0; i < 2; i++) if (srcs[i] != null)
        {
            var d = Info.Discs[i]; srcs[i] = Path.GetFullPath(srcs[i]); n++; need += d.Size;
            if (!File.Exists(srcs[i])) throw new PatchError(d.Name + " 원본 파일을 찾을 수 없습니다.");
            if (!File.Exists(Path.Combine(pdir, d.Patch))) throw new PatchError("패치 파일(" + d.Patch + ")을 찾을 수 없습니다.\n압축을 푼 폴더에 이 프로그램과 함께 두세요.");
            if (new FileInfo(srcs[i]).Length != d.Size) throw new PatchError(d.Name + "에 맞는 원본이 아닙니다.");
            string dst = Path.Combine(dir, Path.GetFileName(srcs[i]));
            foreach (var s in srcs) if (s != null && string.Equals(Path.GetFullPath(s), dst, StringComparison.OrdinalIgnoreCase)) throw new PatchError("원본이 있는 폴더에는 저장할 수 없습니다.\n다른 폴더를 골라 주세요.");
        }
        if (n == 0) throw new PatchError("원본 디스크 이미지를 찾을 수 없습니다.");
        if (n == 2 && string.Equals(Path.GetFileName(srcs[0]), Path.GetFileName(srcs[1]), StringComparison.OrdinalIgnoreCase)) throw new PatchError("두 디스크의 파일 이름이 같습니다.\n이름을 다르게 바꾼 뒤 다시 시도해 주세요.");
        if (!Directory.Exists(dir) && !Directory.Exists(Path.GetDirectoryName(dir))) throw new PatchError("저장할 폴더가 없습니다.");
        string root = Path.GetPathRoot(dir);
        if (root.Length == 3 && new DriveInfo(root).AvailableFreeSpace < need) throw new PatchError("디스크 공간이 부족합니다. " + root + " 드라이브에 약 " + (need / 1e9).ToString("0.0") + "GB가 필요합니다.");
        for (int i = 0; i < 2; i++) if (srcs[i] != null)
        {
            lo = 1000 * k / n; hi = 1000 * ++k / n;
            Run(Info.Discs[i], srcs[i], Path.Combine(pdir, Info.Discs[i].Patch), Path.Combine(dir, Path.GetFileName(srcs[i])));
        }
        report("완료", 1000);
    }

    void Run(Disc d, string src, string patch, string dst)
    {
        string dir = Path.GetDirectoryName(dst), tool = ToolPath(src), at = d.Name.Substring(0, 5) + " ";
        if (Md5(patch, at + "패치 파일 확인 중", 0, 60) != d.PatchMd5) throw new PatchError("패치 파일(" + d.Patch + ")이 손상되었습니다. 다시 내려받아 주세요.");
        string got = Md5(src, at + "원본 확인 중", 60, 200);
        if (got == d.OutMd5) throw new PatchError(d.Name + "\n이미 한글 패치가 적용된 파일입니다.\n패치하지 않은 원본을 골라 주세요.");
        if (got != d.SrcMd5) throw new PatchError(d.Name + "\n이 패치에 맞는 원본이 아닙니다.\n\n필요한 MD5: " + d.SrcMd5 + "\n고른 파일: " + got);

        string tmp = Path.Combine(Path.GetTempPath(), "kopatch_" + Guid.NewGuid().ToString("N")), exe = Path.Combine(tmp, "xdelta3.exe"), part = dst + ".part";
        Directory.CreateDirectory(tmp); Directory.CreateDirectory(dir); bool made = false;
        try
        {
            using (var r = Assembly.GetExecutingAssembly().GetManifestResourceStream("xdelta3.exe"))
            using (var w = File.Create(exe)) r.CopyTo(w);
            using (var o = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20)) { made = true; Decode(d, at, exe, tool, patch, o); }
            Check();
            if (File.Exists(dst)) File.Delete(dst);
            File.Move(part, dst); made = false; WriteCue(d, dst);
        }
        finally
        {
            if (made) try { File.Delete(part); } catch { }
            try { Directory.Delete(tmp, true); } catch { }
        }
    }

    // 에뮬레이터에서 여는 .cue. 게임 트랙과 음악 트랙의 위치는 디스크마다 정해져 있다. 이미 있으면 건드리지 않는다
    static void WriteCue(Disc d, string img)
    {
        string cue = Path.ChangeExtension(img, ".cue");
        if (!File.Exists(cue)) File.WriteAllText(cue, "FILE \"" + Path.GetFileName(img) + "\" BINARY\r\n  TRACK 01 MODE2/2352\r\n    INDEX 01 00:00:00\r\n  TRACK 02 AUDIO\r\n    INDEX 00 " + d.Gap + "\r\n    INDEX 01 " + d.Start + "\r\n", new UTF8Encoding(false));
    }

    void Decode(Disc d, string at, string exe, string src, string patch, Stream o)
    {
        var si = new ProcessStartInfo(exe, "-d -c -B 268435456 -s \"" + src + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using (var p = Process.Start(si))
        using (var h = MD5.Create())
        {
            var err = new StringBuilder(); p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (err) err.AppendLine(e.Data); }; p.BeginErrorReadLine();
            var feed = new Thread(() =>
            {
                try { using (var f = File.OpenRead(patch)) f.CopyTo(p.StandardInput.BaseStream, 1 << 20); } catch (IOException) { }
                try { p.StandardInput.Close(); } catch (IOException) { }
            }) { IsBackground = true };
            feed.Start();
            try
            {
                var b = new byte[1 << 20]; long done = 0; int n; var q = p.StandardOutput.BaseStream;
                while ((n = q.Read(b, 0, b.Length)) > 0)
                {
                    Check(); o.Write(b, 0, n); h.TransformBlock(b, 0, n, null, 0); done += n;
                    Report(at + "한글 패치 적용 중", 200 + (int)(Math.Min(1.0, (double)done / d.Size) * 795));
                }
                p.WaitForExit(); h.TransformFinalBlock(b, 0, 0);
                if (p.ExitCode != 0) throw new PatchError("패치 적용에 실패했습니다.\n\n" + err.ToString().Trim());
                if (done != d.Size || Hex(h.Hash) != d.OutMd5) throw new PatchError("만들어진 파일이 올바르지 않습니다. 다시 시도해 주세요.");
            }
            finally { try { if (!p.HasExited) { p.Kill(); p.WaitForExit(); } } catch (InvalidOperationException) { } }
        }
    }
}

class MainForm : Form
{
    readonly TextBox[] src = { new TextBox { ReadOnly = true }, new TextBox { ReadOnly = true } };
    readonly Button[] bs = { new Button { Text = "찾아보기..." }, new Button { Text = "찾아보기..." } };
    readonly TextBox dst = new TextBox { ReadOnly = true };
    readonly Button bd = new Button { Text = "바꾸기..." }, go = new Button { Text = "한글 패치 적용", Enabled = false };
    readonly ProgressBar bar = new ProgressBar { Maximum = 1000 };
    const string Hint = "원본 이미지를 고르거나, 원본이 든 폴더를 이 창에 끌어다 놓으세요.";
    readonly Label state = new Label { Text = Hint };
    readonly string here = AppDomain.CurrentDomain.BaseDirectory;
    Job job; bool closing;

    public MainForm(string[] first)
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        Text = Info.Title; Font = new Font("맑은 고딕", 9F); ClientSize = new Size(560, 330);
        FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen; AllowDrop = true;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Action<Control, int, int, int, int> put = (c, x, y, w, h) => { c.SetBounds(x, y, w, h); Controls.Add(c); };
        for (int i = 0; i < 2; i++)
        {
            int k = i, y = 14 + 60 * i;
            put(new Label { AutoSize = true, Text = Info.Discs[i].Name + " 원본 - SLPS-0257" + i }, 16, y, 420, 20); put(src[i], 16, y + 22, 420, 25); put(bs[i], 444, y + 21, 100, 27);
            bs[i].Click += (s, e) => { using (var d = new OpenFileDialog { Filter = Info.Filter + "|모든 파일|*.*", Title = Info.Discs[k].Name + " 원본 고르기" }) if (d.ShowDialog(this) == DialogResult.OK) Pick(new[] { d.FileName }); };
        }
        put(new Label { AutoSize = true, Text = "한글판을 저장할 폴더" }, 16, 134, 420, 20); put(dst, 16, 156, 420, 25); put(bd, 444, 155, 100, 27);
        put(bar, 16, 202, 528, 18); put(state, 16, 226, 528, 24); put(go, 394, 280, 150, 36);
        var link = new LinkLabel { AutoSize = true, Text = "설명서와 문의 (GitHub)" }; put(link, 16, 290, 260, 20);
        link.LinkClicked += (s, e) => { try { Process.Start(Info.Url); } catch (Win32Exception) { } };
        foreach (var c in new Control[] { bs[0], bs[1], bd, go }) c.BringToFront(); ResumeLayout(false); PerformLayout();

        bd.Click += (s, e) => { using (var d = new FolderBrowserDialog { Description = "한글판을 저장할 폴더를 고르세요. 원본이 있는 폴더는 쓸 수 없습니다.", SelectedPath = Directory.Exists(dst.Text) ? dst.Text : dst.Text == "" ? "" : Path.GetDirectoryName(dst.Text) }) if (d.ShowDialog(this) == DialogResult.OK) { dst.Text = d.SelectedPath; Ready(); } };
        DragEnter += (s, e) => { if (job == null && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
        DragDrop += (s, e) => { var f = (string[])e.Data.GetData(DataFormats.FileDrop); if (job == null) BeginInvoke((Action)(() => Pick(f))); };
        go.Click += (s, e) => { if (job == null) Start(); else Stop(); };
        FormClosing += (s, e) => { if (job != null) { e.Cancel = true; if (Stop()) closing = true; } };
        if (first.Length > 0) Shown += (s, e) => Pick(first);
    }

    // 고른 파일(또는 폴더)이 몇 번 디스크인지는 크기로 안다. 비어 있는 디스크는 같은 폴더에서 찾아 채운다
    void Pick(string[] files)
    {
        string dir = null; bool any = false;
        foreach (var f in files)
        {
            if (Directory.Exists(f)) { var r = Info.Scan(f); for (int i = 0; i < 2; i++) if (r[i] != null) { src[i].Text = r[i]; any = true; dir = f; } continue; }
            int k = Info.Find(f); if (k >= 0) { src[k].Text = f; any = true; dir = Path.GetDirectoryName(Path.GetFullPath(f)); }
        }
        if (!any)
        {
            MessageBox.Show(this, "이 패치에 맞는 디스크 이미지가 아닙니다.\n\n디스크 1: " + Info.Discs[0].Size.ToString("N0") + " 바이트\n디스크 2: " + Info.Discs[1].Size.ToString("N0") + " 바이트\n\n일본판(SLPS-02570, SLPS-02571)의 .img 또는 .bin 파일이 필요합니다.\nTrack 1, Track 2로 나뉜 이미지는 먼저 하나로 합쳐야 합니다.", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        var q = Info.Scan(dir); for (int i = 0; i < 2; i++) if (src[i].Text == "" && q[i] != null) src[i].Text = q[i];
        dst.Text = Path.Combine(dir, Info.OutDir); Ready();
    }
    void Ready()
    {
        bool a = src[0].Text != "", b = src[1].Text != ""; go.Enabled = (a || b) && dst.Text != ""; bar.Value = 0;
        if (go.Enabled) { ActiveControl = go; state.Text = (a && b ? "준비되었습니다. " : Info.Discs[a ? 0 : 1].Name + "만 패치합니다. ") + "원본 파일은 바뀌지 않습니다."; }
    }
    bool Stop()
    {
        if (MessageBox.Show(this, "패치를 중단할까요?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return false;
        if (job != null) job.Cancel = true; return true;
    }
    void Busy(bool b) { bs[0].Enabled = bs[1].Enabled = bd.Enabled = !b; go.Text = b ? "중단" : "한글 패치 적용"; }
    void Start()
    {
        var a = new string[2]; string b = dst.Text, old = "";
        for (int i = 0; i < 2; i++) if (src[i].Text != "") { a[i] = src[i].Text; string o = Path.Combine(b, Path.GetFileName(a[i])); if (File.Exists(o) && !string.Equals(o, a[i], StringComparison.OrdinalIgnoreCase)) old += "\n" + o; }
        if (old != "" && MessageBox.Show(this, "같은 이름의 파일이 이미 있습니다. 새로 만든 파일로 바꿀까요?\n" + old, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        int last = -1; string lastText = null;
        job = new Job((t, v) => { if (v == last && t == lastText) return; last = v; lastText = t; BeginInvoke((Action)(() => { bar.Value = v; state.Text = t + "... " + (v / 10) + "%"; })); });
        Busy(true);
        var w = new BackgroundWorker(); w.DoWork += (s, e) => job.RunAll(a, here, b);
        w.RunWorkerCompleted += (s, e) =>
        {
            job = null; Busy(false);
            if (e.Error == null)
            {
                state.Text = "완료했습니다. 저장한 폴더의 .cue 파일을 에뮬레이터로 여세요."; bar.Value = 1000;
                MessageBox.Show(this, "한글 패치가 끝났습니다.\n\n" + b + "\n\n이 폴더의 .cue 파일을 에뮬레이터로 여세요.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                bar.Value = 0; bool c = e.Error is OperationCanceledException; state.Text = c ? "중단했습니다." : "적용하지 못했습니다.";
                if (!c) MessageBox.Show(this, e.Error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            if (closing) Close();
        };
        w.RunWorkerAsync();
    }
}

static class Program
{
    [STAThread]
    static int Main(string[] a)
    {
        // 창 없이 적용: 패치프로그램.exe --cli 원본(파일 또는 폴더) 결과폴더 (종료 코드 0이면 성공, 실패 이유는 결과폴더.log)
        if (a.Length == 3 && a[0] == "--cli")
        {
            string log = a[2].TrimEnd('\\', '/') + ".log";
            try
            {
                if (File.Exists(log)) File.Delete(log);
                string[] s = new string[2];
                if (Directory.Exists(a[1])) s = Info.Scan(a[1]); else { int k = Info.Find(a[1]); if (k < 0) throw new PatchError("이 패치에 맞는 원본이 아닙니다."); s[k] = a[1]; }
                new Job((t, v) => { }).RunAll(s, AppDomain.CurrentDomain.BaseDirectory, a[2]); return 0;
            }
            catch (Exception e) { File.WriteAllText(log, e.Message, Encoding.UTF8); return 1; }
        }
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm(a)); return 0;
    }
}
