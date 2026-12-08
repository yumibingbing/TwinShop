using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace TwinShop {
internal static class PddSwapLive {
  static readonly string[] Candidates = {
    "得力 订书机 省力型",
    "绿联 Type-C 数据线 1米",
    "得力 A5 笔记本 简约"
  };

  [STAThread] static int Main() {
    Console.OutputEncoding = new System.Text.UTF8Encoding(false);
    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
    string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TwinShopDesk");
    int code = 2;
    using (var board = new CompareBoard(root, Routes.Load(root))) {
      board.ShowInTaskbar = false;
      board.StartPosition = FormStartPosition.Manual;
      board.Location = new Point(-8100, 260);
      board.Opacity = 0;
      board.Shown += async delegate {
        try {
          await board.ShowWorkspace(2, 0);
          await board.Work.PrepareAccount(1);
          var flags = BindingFlags.Instance | BindingFlags.NonPublic;
          var status = (string[,])typeof(CompareBoard).GetField("status", flags).GetValue(board);
          foreach (string title in Candidates) {
            Console.WriteLine("==== TRY " + title + " ====");
            board.StartProduct(title, "1件");
            string last = "";
            bool soldA = false, soldB = false;
            for (int t = 0; t < 48; t++) {
              await Task.Delay(2500);
              var scans = (Array)typeof(CompareBoard).GetField("pddScans", flags).GetValue(board);
              var a = board.Product.Prices[2, 0];
              var b = board.Product.Prices[2, 1];
              string sa = status[2, 0] ?? "";
              string sb = status[2, 1] ?? "";
              soldA = sa.Contains("商品已售罄");
              soldB = sb.Contains("商品已售罄");
              string line = DateTime.Now.ToString("HH:mm:ss")
                + " A " + sa + " " + (a == null ? "—" : a.Amount + " " + a.Basis)
                + " | B " + sb + " " + (b == null ? "—" : b.Amount + " " + b.Basis)
                + " | matched=" + (board.Product.MatchedLinks[2] ?? "none")
                + " | variant=" + (board.Product.PddVariant ?? "");
              if (line != last) { Console.WriteLine(line); last = line; }
              bool done = true;
              for (int j = 0; j < 2; j++)
                done &= (bool)scans.GetValue(j).GetType().GetField("Finished", flags).GetValue(scans.GetValue(j));
              if (done) break;
              if (a != null && b != null && a.SeenThisRun && b.SeenThisRun) break;
            }
            // Page inspect both panes if on goods
            for (int j = 0; j < 2; j++) {
              var pane = board.Work.Panes[2, j];
              string who = j == 0 ? "A" : "B";
              try {
                var core = pane.Browser.CoreWebView2;
                if (core == null) { Console.WriteLine(who + " no webview"); continue; }
                const string js = @"(()=>{const t=(document.body&&document.body.innerText||'').replace(/[\u200b-\u200d\ufeff]/g,'');
                  return JSON.stringify({path:location.pathname+location.search.slice(0,80),chars:t.length,
                    sold:/商品已售罄/.test(t), recommend:/推荐以下相似商品/.test(t),
                    verify:/安全验证|滑动验证|访问验证/.test(t+document.title),
                    priceBar:(document.querySelector('.SkePSPI2')||{}).innerText||'',
                    head:t.slice(0,160)});})()";
                string raw = await core.ExecuteScriptAsync(js);
                Console.WriteLine(who + " PAGE=" + raw);
                Console.WriteLine(who + " URL=" + pane.CurrentAddress);
              } catch (Exception ex) { Console.WriteLine(who + " inspect " + ex.GetBaseException().Message); }
            }
            var pa = board.Product.Prices[2, 0];
            var pb = board.Product.Prices[2, 1];
            Console.WriteLine("RESULT title=" + title
              + " matched=" + (board.Product.MatchedLinks[2] ?? "none")
              + " variant=" + (board.Product.PddVariant ?? "")
              + " A=" + (pa == null ? "none" : pa.Amount + " " + pa.Basis + " @" + pa.At)
              + " B=" + (pb == null ? "none" : pb.Amount + " " + pb.Basis + " @" + pb.At)
              + " soldA=" + soldA + " soldB=" + soldB);
            if (soldA || soldB) {
              Console.WriteLine("SKIP sold-out on one side; next candidate");
              continue;
            }
            if (pa != null && pb != null) { code = 0; break; }
            // Not sold out but incomplete — still accept as this candidate's outcome and stop if both finished without sold
            code = (pa != null || pb != null) ? 1 : 2;
            // Prefer next candidate if neither priced
            if (pa == null && pb == null) continue;
            break;
          }
        } catch (Exception ex) {
          Console.WriteLine("ERR " + ex);
          code = 3;
        } finally {
          board.Close();
        }
      };
      Application.Run(board);
    }
    return code;
  }
}
}
