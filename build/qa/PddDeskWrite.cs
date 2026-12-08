using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace TwinShop {
internal static class PddDeskWrite {
  [STAThread] static int Main() {
    Console.OutputEncoding = new System.Text.UTF8Encoding(false);
    Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
    string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TwinShopDesk");
    int code = 2;
    using (var board = new CompareBoard(root, Routes.Load(root))) {
      if (board.Product == null || board.Product.Name.IndexOf("M185", StringComparison.OrdinalIgnoreCase) < 0) return 2;
      board.ShowInTaskbar = false; board.StartPosition = FormStartPosition.Manual; board.Location = new Point(-8100, 220); board.Opacity = 0;
      board.Shown += async delegate {
        try {
          var flags = BindingFlags.Instance | BindingFlags.NonPublic;
          var status = (string[,])typeof(CompareBoard).GetField("status", flags).GetValue(board);
          await board.ShowWorkspace(2, 0); await board.Work.PrepareAccount(1);
          // Drop only B so A rematch/save can AlignPddPeer; keep A on disk as fallback.
          board.Product.Prices[2, 1] = null; board.Product.Save();
          board.SearchAgain(0, 2); board.SearchAgain(1, 2);
          string link = board.Product.MatchedLinks[2];
          string last = ""; int pulls = 0;
          for (int t = 0; t < 50; t++) {
            await Task.Delay(2500);
            var a = board.Product.Prices[2, 0]; var b = board.Product.Prices[2, 1];
            int version = (int)typeof(CompareBoard).GetField("lookupVersion", flags).GetValue(board);
            var scans = (Array)typeof(CompareBoard).GetField("pddScans", flags).GetValue(board);
            object scanB = scans.GetValue(1);
            if (a != null && b == null && pulls < 3 && !string.IsNullOrEmpty(link) && board.Work.Panes[2, 1] != null) {
              var soft = scanB.GetType().GetField("SoftRetry", flags);
              if (soft != null) soft.SetValue(scanB, 0);
              scanB.GetType().GetField("Finished", flags).SetValue(scanB, true);
              scanB.GetType().GetField("Version", flags).SetValue(scanB, version);
              typeof(CompareBoard).GetMethod("AlignPddPeer", flags).Invoke(board, new object[] { 1, board.Work.Panes[2, 1], link, version });
              pulls++;
              Console.WriteLine(DateTime.Now.ToString("HH:mm:ss") + " AlignPddPeer pull#" + pulls);
            }
            string line = DateTime.Now.ToString("HH:mm:ss") + " A " + status[2, 0] + " " + (a == null ? "—" : a.Amount.ToString())
              + " | B " + status[2, 1] + " " + (b == null ? "—" : b.Amount.ToString() + " " + b.Basis)
              + " | " + (board.Product.PddVariant ?? "");
            if (line != last) { Console.WriteLine(line); last = line; }
            if (b != null && b.SeenThisRun) { code = 0; break; }
            bool done = true;
            for (int j = 0; j < 2; j++) done &= (bool)scans.GetValue(j).GetType().GetField("Finished", flags).GetValue(scans.GetValue(j));
            if (done && pulls >= 3) { code = b != null ? 0 : 1; break; }
          }
          Console.WriteLine("final A=" + (board.Product.Prices[2,0]==null?"none":board.Product.Prices[2,0].Amount+" "+board.Product.Prices[2,0].At)
            + " B=" + (board.Product.Prices[2,1]==null?"none":board.Product.Prices[2,1].Amount+" "+board.Product.Prices[2,1].Basis+" "+board.Product.Prices[2,1].At)
            + " variant=" + board.Product.PddVariant);
        } catch (Exception ex) { Console.WriteLine("ERR " + ex); code = 3; }
        finally { board.Close(); }
      };
      Application.Run(board);
    }
    return code;
  }
}
}
