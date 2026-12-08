from pathlib import Path
cs = r'''using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;

namespace TwinShop {
internal sealed class VerifyAssistB : Form {
  readonly string logPath;
  readonly ShopPane jdB, aliB;
  readonly Label tip;
  DateTime deadline;
  bool done;

  protected override bool ShowWithoutActivation { get { return true; } }
  protected override CreateParams CreateParams {
    get {
      var cp = base.CreateParams;
      cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
      return cp;
    }
  }

  public VerifyAssistB(string root, string log) {
    logPath = log;
    Text = "TwinShop · 账号B 平台验证";
    Width = 1100; Height = 720;
    StartPosition = FormStartPosition.Manual;
    Location = new Point(80, 80);
    ShowInTaskbar = true;
    TopMost = false;
    tip = new Label {
      Dock = DockStyle.Top, Height = 36, Padding = new Padding(10, 8, 10, 0),
      Text = "账号 B · 京东 / 1688 验证页（本窗不抢焦点；过完会自动继续）"
    };
    Controls.Add(tip);
    var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterDistance = 540 };
    Controls.Add(split);
    split.BringToFront();
    tip.SendToBack();

    // Build panes via CompareBoard workspace to reuse profile routing
    // Simpler: embed two WebView2 with profiles\B directly
    jdB = null; aliB = null;
    var board = new CompareBoard(root, Routes.Load(root));
    // We will host panes from MarketWorkspace after Show
    Tag = board;
  }

  static void Log(string path, string line) {
    File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss") + " " + line + "\r\n", new System.Text.UTF8Encoding(false));
    Console.WriteLine(DateTime.Now.ToString("HH:mm:ss") + " " + line);
  }

  protected override async void OnShown(EventArgs e) {
    base.OnShown(e);
    deadline = DateTime.Now.AddMinutes(35);
    var board = (CompareBoard)Tag;
    board.Opacity = 0; board.ShowInTaskbar = false; board.Location = new Point(-9000, 0);
    board.Show();
    try {
      await board.Work.PrepareAccount(1);
      await board.ShowWorkspace(0, 1); // JD B
      await board.ShowWorkspace(3, 1); // 1688 B
      var paneJd = board.Work.Panes[0, 1];
      var paneAli = board.Work.Panes[3, 1];
      string q = "得力 订书机 TA304";
      paneJd.Open(Store.All[0].Search(q));
      paneAli.Open(Store.All[3].Search(q));
      Log(logPath, "OPENED JD+1688 B search for verify");

      // Dock visible browsers into this form
      var split = (SplitContainer)Controls[0];
      if (Controls[0] is Label) split = (SplitContainer)Controls[1];
      foreach (Control c in Controls) if (c is SplitContainer) { split = (SplitContainer)c; break; }
      // Reparent WebView controls if accessible
      TryHost(split.Panel1, paneJd, "京东 B");
      TryHost(split.Panel2, paneAli, "1688 B");

      int code = 2;
      while (DateTime.Now < deadline && !done) {
        await Task.Delay(8000);
        string uJ = paneJd.CurrentAddress ?? "";
        string uA = paneAli.CurrentAddress ?? "";
        bool jdRisk = IsJdRisk(uJ);
        bool aliPunish = IsAliPunish(uA);
        Log(logPath, "POLL jdRisk=" + jdRisk + " aliPunish=" + aliPunish + " | JD=" + Trim(uJ, 120) + " | 1688=" + Trim(uA, 120));
        if (!jdRisk && !aliPunish) {
          // confirm not still loading blank challenge
          string titleJ = ""; string titleA = "";
          try {
            if (paneJd.Browser.CoreWebView2 != null)
              titleJ = await paneJd.Browser.CoreWebView2.ExecuteScriptAsync("document.title");
            if (paneAli.Browser.CoreWebView2 != null)
              titleA = await paneAli.Browser.CoreWebView2.ExecuteScriptAsync("document.title");
          } catch {}
          Log(logPath, "TITLES JD=" + titleJ + " 1688=" + titleA);
          if (!LooksChallengeTitle(titleJ) && !LooksChallengeTitle(titleA)) {
            Log(logPath, "CLEARED both sides");
            code = 0; done = true; break;
          }
        }
        // If one cleared, keep waiting for the other; re-open search if navigated away to home
      }
      if (!done) Log(logPath, "TIMEOUT still blocked");
      // write status file for parent poller
      File.WriteAllText(Path.Combine(Path.GetDirectoryName(logPath), "verify-b-status.txt"),
        (done && code == 0 ? "CLEARED" : "PENDING") + "\n" + DateTime.Now.ToString("o"), new System.Text.UTF8Encoding(false));
      board.Close();
      Close();
      Environment.ExitCode = done && code == 0 ? 0 : 2;
    } catch (Exception ex) {
      Log(logPath, "ERR " + ex);
      Environment.ExitCode = 3;
      Close();
    }
  }

  static void TryHost(Control panel, ShopPane pane, string caption) {
    try {
      panel.Controls.Clear();
      var lab = new Label { Dock = DockStyle.Top, Height = 22, Text = caption };
      panel.Controls.Add(lab);
      var browser = pane.Browser;
      if (browser != null) {
        browser.Dock = DockStyle.Fill;
        // Host a note if reparent fails due to existing parent
        try {
          if (browser.Parent != null) browser.Parent.Controls.Remove(browser);
          panel.Controls.Add(browser);
          browser.BringToFront();
        } catch {
          panel.Controls.Add(new Label { Dock = DockStyle.Fill, Text = caption + " · 请在同屏比价账号B中完成验证（本辅助窗未能嵌入）", TextAlign = ContentAlignment.MiddleCenter });
        }
      }
    } catch {}
  }

  static bool IsJdRisk(string u) {
    return !string.IsNullOrEmpty(u) && (u.IndexOf("risk_handler", StringComparison.OrdinalIgnoreCase) >= 0
      || u.IndexOf("cfe.m.jd.com", StringComparison.OrdinalIgnoreCase) >= 0);
  }
  static bool IsAliPunish(string u) {
    return !string.IsNullOrEmpty(u) && (u.IndexOf("_____tmd_____", StringComparison.OrdinalIgnoreCase) >= 0
      || u.IndexOf("/punish", StringComparison.OrdinalIgnoreCase) >= 0);
  }
  static bool LooksChallengeTitle(string raw) {
    if (string.IsNullOrEmpty(raw)) return false;
    return raw.IndexOf("验证", StringComparison.Ordinal) >= 0 || raw.IndexOf("punish", StringComparison.OrdinalIgnoreCase) >= 0;
  }
  static string Trim(string s, int n) { if (s == null) return ""; return s.Length <= n ? s : s.Substring(0, n) + "..."; }

  [STAThread] static int Main() {
    Console.OutputEncoding = new System.Text.UTF8Encoding(false);
    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
    string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TwinShopDesk");
    string log = Path.Combine(@"F:\玉米饼饼创业\防杀熟软件\build\qa", "verify-b-wait.log");
    File.WriteAllText(log, "", new System.Text.UTF8Encoding(false));
    File.WriteAllText(Path.Combine(@"F:\玉米饼饼创业\防杀熟软件\build\qa", "verify-b-status.txt"), "WAITING\n", new System.Text.UTF8Encoding(false));
    Application.Run(new VerifyAssistB(root, log));
    return Environment.ExitCode;
  }
}
}
'''
Path(r'F:\玉米饼饼创业\防杀熟软件\build\qa\VerifyAssistB.cs').write_text(cs, encoding='utf-8')
print('wrote', len(cs))
