using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace TwinShop {
internal static class PddSoldInspect {
  [STAThread] static int Main() {
    Console.OutputEncoding = new System.Text.UTF8Encoding(false);
    Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
    string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TwinShopDesk");
    using (var board = new CompareBoard(root, Routes.Load(root))) {
      board.ShowInTaskbar = false; board.StartPosition = FormStartPosition.Manual; board.Location = new Point(-8100, 240); board.Opacity = 0;
      board.Shown += async delegate {
        try {
          await board.ShowWorkspace(2, 0); await board.Work.PrepareAccount(1);
          string link = board.Product != null ? board.Product.MatchedLinks[2] : null;
          if (string.IsNullOrEmpty(link)) link = "https://mobile.yangkeduo.com/goods.html?goods_id=1039267123945";
          Console.WriteLine("MATCHED_LINK " + link);
          for (int j = 0; j < 2; j++) {
            var pane = board.Work.Panes[2, j];
            pane.Open(link);
          }
          await Task.Delay(9000);
          for (int j = 0; j < 2; j++) {
            var pane = board.Work.Panes[2, j];
            string who = j == 0 ? "A" : "B";
            var core = pane.Browser.CoreWebView2;
            const string js = @"(()=>{const t=(document.body&&document.body.innerText||'').replace(/[\u200b-\u200d\ufeff]/g,'');
              const head=t.slice(0,280);
              return JSON.stringify({href:location.href,title:document.title,chars:t.length,
                sold:/商品已售罄/.test(t), recommend:/推荐以下相似商品/.test(t),
                verify:/安全验证|滑动验证|访问验证/.test(t+document.title),
                login:/登录/.test(document.title),
                gray:/灰边/.test(t),
                priceBar:document.querySelector('.SkePSPI2')?document.querySelector('.SkePSPI2').innerText.slice(0,80):'',
                head:head});})()";
            string raw = core == null ? "null" : await core.ExecuteScriptAsync(js);
            Console.WriteLine(who + " URL=" + pane.CurrentAddress);
            Console.WriteLine(who + " PAGE=" + raw);
          }
        } catch (Exception ex) { Console.WriteLine("ERR " + ex.GetBaseException().Message); }
        finally { board.Close(); }
      };
      Application.Run(board);
    }
    return 0;
  }
}
}
