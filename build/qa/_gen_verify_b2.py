from pathlib import Path
cs = r'''using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace TwinShop {
internal static class VerifyAssistB {
  static string LogPath;
  static void Log(string line) {
    string s = DateTime.Now.ToString("HH:mm:ss") + " " + line;
    Console.WriteLine(s);
    try { File.AppendAllText(LogPath, s + "\r\n", new System.Text.UTF8Encoding(false)); } catch {}
  }
  static void Status(string st) {
    try {
      File.WriteAllText(@"F:\玉米饼饼创业\防杀熟软件\build\qa\verify-b-status.txt",
        st + "\n" + DateTime.Now.ToString("o") + "\n", new System.Text.UTF8Encoding(false));
    } catch {}
  }
  static bool IsJdRisk(string u) {
    return !string.IsNullOrEmpty(u) && (u.IndexOf("risk_handler", StringComparison.OrdinalIgnoreCase) >= 0
      || u.IndexOf("/risk_", StringComparison.OrdinalIgnoreCase) >= 0);
  }
  static bool IsAliPunish(string u) {
    return !string.IsNullOrEmpty(u) && (u.IndexOf("_____tmd_____", StringComparison.OrdinalIgnoreCase) >= 0
      || (u.IndexOf("/punish", StringComparison.OrdinalIgnoreCase) >= 0 && u.IndexOf("1688", StringComparison.OrdinalIgnoreCase) >= 0));
  }
  static string Trim(string s, int n) { if (s == null) return ""; return s.Length <= n ? s : s.Substring(0, n) + "..."; }

  [STAThread] static int Main() {
    Console.OutputEncoding = new System.Text.UTF8Encoding(false);
    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
    LogPath = @"F:\玉米饼饼创业\防杀熟软件\build\qa\verify-b-wait.log";
    File.WriteAllText(LogPath, "", new System.Text.UTF8Encoding(false));
    Status("WAITING");
    string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TwinShopDesk");
    int code = 2;
    using (var board = new CompareBoard(root, Routes.Load(root))) {
      // Visible, taskbar, no TopMost; place on primary screen without activating aggressively
      board.Text = "TwinShop · 账号B 京东/1688 验证";
      board.ShowInTaskbar = true;
      board.TopMost = false;
      board.Opacity = 1;
      board.StartPosition = FormStartPosition.Manual;
      board.Location = new Point(60, 60);
      board.Width = 1280;
      board.Height = 800;
      board.Shown += async delegate {
        try {
          Log("BOARD_SHOWN");
          await board.Work.PrepareAccount(1);
          // Show JD B then open searches on B for JD + 1688
          await board.ShowWorkspace(0, 1);
          board.StartProduct("得力 订书机 省力型", "1件");
          await Task.Delay(800);
          string qJd = "得力 订书机 TA304";
          string qAli = "得力 订书机 TA304";
          var paneJd = board.Work.Panes[0, 1];
          var paneAli = board.Work.Panes[3, 1];
          paneJd.Open(Store.All[0].Search(qJd));
          await Task.Delay(1500);
          await board.ShowWorkspace(3, 1);
          paneAli.Open(Store.All[3].Search(qAli));
          Log("OPENED searches JD+1688 on B");
          Status("OPEN_FOR_VERIFY");
          DateTime deadline = DateTime.Now.AddMinutes(35);
          bool cleared = false;
          while (DateTime.Now < deadline) {
            await Task.Delay(10000);
            string uJ = paneJd.CurrentAddress ?? "";
            string uA = paneAli.CurrentAddress ?? "";
            bool jdRisk = IsJdRisk(uJ);
            bool aliPunish = IsAliPunish(uA);
            Log("POLL jdRisk=" + jdRisk + " aliPunish=" + aliPunish + " JD=" + Trim(uJ, 140) + " | 1688=" + Trim(uA, 140));
            Status(jdRisk || aliPunish
              ? ("PENDING jdRisk=" + jdRisk + " aliPunish=" + aliPunish)
              : "CHECKING_CLEAR");
            if (!jdRisk && !aliPunish) {
              // both URLs look clear; double-check after short wait
              await Task.Delay(5000);
              uJ = paneJd.CurrentAddress ?? "";
              uA = paneAli.CurrentAddress ?? "";
              jdRisk = IsJdRisk(uJ);
              aliPunish = IsAliPunish(uA);
              if (!jdRisk && !aliPunish) {
                Log("CLEARED");
                Status("CLEARED");
                cleared = true;
                code = 0;
                break;
              }
            }
          }
          if (!cleared) { Log("TIMEOUT"); Status("TIMEOUT"); code = 2; }
        } catch (Exception ex) {
          Log("ERR " + ex.GetType().FullName + ": " + ex.Message);
          if (ex.InnerException != null) Log("INNER " + ex.InnerException.Message);
          Status("ERR");
          code = 3;
        } finally {
          try { board.Close(); } catch {}
        }
      };
      Application.Run(board);
    }
    return code;
  }
}
}
'''
Path(r'F:\玉米饼饼创业\防杀熟软件\build\qa\VerifyAssistB.cs').write_text(cs, encoding='utf-8')
print('ok', len(cs))
