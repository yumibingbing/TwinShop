from pathlib import Path
cs = r'''using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace TwinShop {
internal static class VerifyAssistB {
  static string LogPath = @"F:\玉米饼饼创业\防杀熟软件\build\qa\verify-b-wait.log";
  static string StatusPath = @"F:\玉米饼饼创业\防杀熟软件\build\qa\verify-b-status.txt";
  static void Log(string line) {
    try {
      string s = DateTime.Now.ToString("HH:mm:ss.fff") + " " + line + "\r\n";
      File.AppendAllText(LogPath, s, new System.Text.UTF8Encoding(false));
    } catch {}
    try { Console.WriteLine(line); } catch {}
  }
  static void Status(string st) {
    try { File.WriteAllText(StatusPath, st + "\n" + DateTime.Now.ToString("o") + "\n", new System.Text.UTF8Encoding(false)); } catch {}
  }
  static bool IsJdRisk(string u) {
    return !string.IsNullOrEmpty(u) && u.IndexOf("risk_handler", StringComparison.OrdinalIgnoreCase) >= 0;
  }
  static bool IsAliPunish(string u) {
    return !string.IsNullOrEmpty(u) && (u.IndexOf("_____tmd_____", StringComparison.OrdinalIgnoreCase) >= 0
      || u.IndexOf("/punish", StringComparison.OrdinalIgnoreCase) >= 0);
  }
  static string Trim(string s, int n) { if (s == null) return ""; return s.Length <= n ? s : s.Substring(0, n) + "..."; }

  [STAThread] static int Main() {
    try {
      File.WriteAllText(LogPath, "", new System.Text.UTF8Encoding(false));
      Log("MAIN_ENTER");
      Status("WAITING");
      Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
      Application.ThreadException += (s, e) => { Log("THREAD_EX " + e.Exception); Status("ERR"); };
      AppDomain.CurrentDomain.UnhandledException += (s, e) => { Log("DOMAIN_EX " + e.ExceptionObject); Status("ERR"); };
      Application.EnableVisualStyles();
      Application.SetCompatibleTextRenderingDefault(false);
      string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TwinShopDesk");
      Log("ROOT " + root);
      int code = 2;
      Log("NEW_BOARD");
      var board = new CompareBoard(root, Routes.Load(root));
      Log("BOARD_OK");
      board.Text = "TwinShop B verify JD/1688";
      board.ShowInTaskbar = true;
      board.TopMost = false;
      board.Opacity = 1;
      board.StartPosition = FormStartPosition.Manual;
      board.Location = new Point(60, 60);
      board.ClientSize = new Size(1200, 760);
      board.Shown += async delegate {
        Log("SHOWN_HANDLER");
        try {
          await board.Work.PrepareAccount(1);
          Log("PREPARED_B");
          await board.ShowWorkspace(0, 1);
          Log("WS_JD_B");
          board.StartProduct("得力 订书机 省力型", "1件");
          await Task.Delay(1000);
          var paneJd = board.Work.Panes[0, 1];
          var paneAli = board.Work.Panes[3, 1];
          paneJd.Open(Store.All[0].Search("得力 订书机 TA304"));
          Log("OPEN_JD " + (paneJd.CurrentAddress ?? ""));
          await Task.Delay(2000);
          await board.ShowWorkspace(3, 1);
          paneAli.Open(Store.All[3].Search("得力 订书机 TA304"));
          Log("OPEN_1688 " + (paneAli.CurrentAddress ?? ""));
          Status("OPEN_FOR_VERIFY");
          DateTime deadline = DateTime.Now.AddMinutes(35);
          while (DateTime.Now < deadline) {
            await Task.Delay(10000);
            string uJ = paneJd.CurrentAddress ?? "";
            string uA = paneAli.CurrentAddress ?? "";
            bool jdRisk = IsJdRisk(uJ);
            bool aliPunish = IsAliPunish(uA);
            Log("POLL jdRisk=" + jdRisk + " aliPunish=" + aliPunish + " JD=" + Trim(uJ, 150) + " | 1688=" + Trim(uA, 150));
            Status("PENDING jdRisk=" + jdRisk + " aliPunish=" + aliPunish);
            if (!jdRisk && !aliPunish) {
              await Task.Delay(4000);
              uJ = paneJd.CurrentAddress ?? ""; uA = paneAli.CurrentAddress ?? "";
              if (!IsJdRisk(uJ) && !IsAliPunish(uA)) {
                Log("CLEARED"); Status("CLEARED"); code = 0; break;
              }
            }
          }
          if (code != 0) { Log("TIMEOUT"); Status("TIMEOUT"); }
        } catch (Exception ex) {
          Log("SHOWN_ERR " + ex);
          Status("ERR");
          code = 3;
        } finally {
          try { board.Close(); } catch {}
        }
      };
      Log("RUN");
      Application.Run(board);
      Log("RUN_DONE code=" + code);
      return code;
    } catch (Exception ex) {
      Log("MAIN_ERR " + ex);
      Status("ERR");
      return 3;
    }
  }
}
}
'''
Path(r'F:\玉米饼饼创业\防杀熟软件\build\qa\VerifyAssistB.cs').write_text(cs, encoding='utf-8')
print('written')
