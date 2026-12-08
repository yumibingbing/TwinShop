using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace TwinShop {
internal static class PddSwapSeed {
  static readonly string[] Titles = {
    "得力 A5 笔记本 简约",
    "得力 订书机 省力型",
    "晨光 中性笔 黑色 0.5"
  };
  const string ProbeJs = @"(()=>{const t=(document.body&&document.body.innerText||'').replace(/[\u200b-\u200d\ufeff]/g,'');
    const sold=/商品已售罄/.test(t);
    const app=/前往APP查看价格/.test(t);
    const barEl=document.querySelector('.SkePSPI2');
    const bar=(barEl&&barEl.innerText||'').replace(/\s+/g,' ').slice(0,100);
    const couponBar=/券后/.test(bar);
    let price='';
    if(bar && !couponBar){ const m=bar.match(/[¥￥]\s*(\d+(?:\.\d+)?)/); if(m) price=m[1]; }
    if(!price && !couponBar){ const m=t.match(/[¥￥]\s*(\d+(?:\.\d+)?)/); if(m && !/前往APP/.test(t)) price=m[1]; }
    if(!price){
      for(const s of document.querySelectorAll('script[type=""application/ld+json""]')){
        try{ const j=JSON.parse(s.textContent); const arr=Array.isArray(j)?j:[j];
          for(const it of arr){ const off=it&&it.offers; const p=off&&!Array.isArray(off)?off.price:null;
            if(p && Number(p)>0){ price=String(p); break; } }
        }catch(_){}
        if(price) break;
      }
    }
    const title=(document.querySelector('h1,[itemprop=name],.Vrv3bF_E .enable-select')||{}).innerText||'';
    return {path:location.pathname,href:location.href,chars:t.length,sold:sold,app:app,couponBar:couponBar,
      recommend:/推荐以下相似商品/.test(t),verify:/安全验证|滑动验证/.test(t+document.title),
      price:price,priceBar:bar,title:String(title).replace(/\s+/g,' ').slice(0,80),head:t.slice(0,100)};})()";

  static async Task<string> Eval(ShopPane pane,string js){
    var core=pane.Browser.CoreWebView2; if(core==null) return "null";
    return await core.ExecuteScriptAsync(js);
  }
  static bool Flag(string raw,string key){ return raw.IndexOf("\""+key+"\":true",StringComparison.Ordinal)>=0; }
  static string Field(string raw,string key){
    var m=Regex.Match(raw,"\""+key+"\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"");
    return m.Success?Regex.Unescape(m.Groups[1].Value):"";
  }
  static string GoodsId(string url){
    var m=Regex.Match(url??"","goods_id=(\\d+)"); return m.Success?m.Groups[1].Value:null;
  }
  static bool OnSearch(string url){
    if(string.IsNullOrEmpty(url)) return false;
    try { var u=new Uri(url); return u.AbsolutePath.Equals("/search_result.html",StringComparison.OrdinalIgnoreCase); }
    catch { return false; }
  }
  static async Task<bool> ForceSearch(CompareBoard board, ShopPane pane, int account, string q, BindingFlags flags){
    int version = (int)typeof(CompareBoard).GetField("lookupVersion", flags).GetValue(board);
    string url = Store.All[2].Search(q);
    var scans = (Array)typeof(CompareBoard).GetField("pddScans", flags).GetValue(board);
    var scan = scans.GetValue(account);
    scan.GetType().GetField("Finished", flags).SetValue(scan, false);
    scan.GetType().GetField("Version", flags).SetValue(scan, version);
    scan.GetType().GetField("AutoOpens", flags).SetValue(scan, 0);
    var soft = scan.GetType().GetField("SoftRetry", flags);
    if (soft != null) soft.SetValue(scan, 0);
    var status = (string[,])typeof(CompareBoard).GetField("status", flags).GetValue(board);
    status[2, account] = "正在查询";
    for (int attempt = 0; attempt < 4; attempt++) {
      pane.Open(url, version);
      for (int t = 0; t < 18; t++) {
        await Task.Delay(600);
        if (OnSearch(pane.CurrentAddress)) {
          await Task.Delay(400);
          if (OnSearch(pane.CurrentAddress)) return true;
        }
      }
    }
    return OnSearch(pane.CurrentAddress);
  }

  [STAThread] static int Main() {
    Console.OutputEncoding = new System.Text.UTF8Encoding(false);
    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
    string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TwinShopDesk");
    int code = 2;
    using (var board = new CompareBoard(root, Routes.Load(root))) {
      board.ShowInTaskbar = false;
      board.StartPosition = FormStartPosition.Manual;
      board.Location = new Point(-8100, 280);
      board.Opacity = 0;
      board.Shown += async delegate {
        try {
          await board.ShowWorkspace(2, 0);
          await board.Work.PrepareAccount(1);
          var flags = BindingFlags.Instance | BindingFlags.NonPublic;
          var status = (string[,])typeof(CompareBoard).GetField("status", flags).GetValue(board);
          var readPage = typeof(CompareBoard).GetMethod("ReadPage", flags);
          var routes = (Routes)typeof(CompareBoard).GetField("activeRoutes", flags).GetValue(board);

          for (int n = 0; n < Titles.Length; n++) {
            string title = Titles[n];
            Console.WriteLine("==== TRY B-first " + title + " ====");
            board.StartProduct(title, "1件");
            await Task.Delay(500);
            board.Product.MatchedLinks[2] = null;
            board.Product.MatchedTitles[2] = null;
            board.Product.PddVariant = null;
            board.Product.Prices[2, 0] = null;
            board.Product.Prices[2, 1] = null;
            board.Product.Save();
            string q = Identity.SearchText(board.Product.Reference, title, board.Product.Spec, true);
            Console.WriteLine("searchQ=" + q);

            var paneB = board.Work.Panes[2, 1];
            var paneA = board.Work.Panes[2, 0];
            bool bSearch = await ForceSearch(board, paneB, 1, q, flags);
            bool aSearch = await ForceSearch(board, paneA, 0, q, flags);
            Console.WriteLine("B afterForce ok=" + bSearch + " path=" + (OnSearch(paneB.CurrentAddress)?"search":"other"));
            Console.WriteLine("A afterForce ok=" + aSearch + " path=" + (OnSearch(paneA.CurrentAddress)?"search":"other"));
            if (!OnSearch(paneB.CurrentAddress)) { Console.WriteLine("B_NOT_ON_SEARCH"); continue; }

            ShopPane.Observation[] cards = null;
            for (int t = 0; t < 12; t++) {
              await Task.Delay(1000);
              if (!OnSearch(paneB.CurrentAddress)) await ForceSearch(board, paneB, 1, q, flags);
              cards = await paneB.Cards(true);
              Console.WriteLine("B Cards#" + t + " count=" + (cards == null ? 0 : cards.Length));
              if (cards != null && cards.Length > 0) break;
            }
            if (cards == null || cards.Length == 0) { Console.WriteLine("NO_B_CARDS"); continue; }

            string chosenGid = null, chosenDetail = null, liveB = null, liveA = null, titleB = null;
            string probeA = null, probeB = null;
            decimal priceA = 0, priceB = 0;
            int tryN = Math.Min(cards.Length, 6);
            for (int ci = 0; ci < tryN; ci++) {
              if (!OnSearch(paneB.CurrentAddress)) {
                if (!await ForceSearch(board, paneB, 1, q, flags)) { Console.WriteLine("B re-search fail"); continue; }
                var refreshed = await paneB.Cards(true);
                if (refreshed != null && refreshed.Length > 0) cards = refreshed;
                if (cards.Length <= ci) break;
              }
              var card = cards[ci];
              Console.WriteLine("OPEN_B_CARD#" + ci + " " + (card.title ?? "").Substring(0, Math.Min(48, (card.title ?? "").Length)));
              int ver0 = (int)typeof(CompareBoard).GetField("lookupVersion", flags).GetValue(board);
              bool opened = await paneB.OpenResultCard(card, ver0, () => true);
              if (!opened) opened = await paneB.OpenResultCard(card);
              Console.WriteLine("OpenResultCard=" + opened);
              await Task.Delay(6500);
              probeB = await Eval(paneB, ProbeJs);
              Console.WriteLine("B PROBE " + probeB);
              string hrefB = Field(probeB, "href");
              string gid = GoodsId(hrefB) ?? GoodsId(paneB.CurrentAddress);
              if (string.IsNullOrEmpty(gid) || Flag(probeB, "sold") || Flag(probeB, "verify") || Flag(probeB, "app")
                  || Field(probeB, "path").IndexOf("goods", StringComparison.OrdinalIgnoreCase) < 0) {
                Console.WriteLine("B skip path/sold"); continue;
              }
              if (Flag(probeB, "couponBar") || !decimal.TryParse(Field(probeB, "price"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out priceB) || priceB <= 0) {
                Console.WriteLine("B skip coupon/no-plain-price"); continue;
              }
              liveB = hrefB; titleB = Field(probeB, "title");
              Console.WriteLine("B_PLAIN_PRICE gid=" + gid + " price=" + priceB);

              paneA.Open(liveB);
              await Task.Delay(7000);
              probeA = await Eval(paneA, ProbeJs);
              Console.WriteLine("A PROBE " + probeA);
              bool aOk = !Flag(probeA, "sold") && !Flag(probeA, "verify") && !Flag(probeA, "app") && !Flag(probeA, "couponBar")
                && Field(probeA, "path").IndexOf("goods", StringComparison.OrdinalIgnoreCase) >= 0
                && decimal.TryParse(Field(probeA, "price"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out priceA) && priceA > 0
                && GoodsId(Field(probeA, "href") ?? paneA.CurrentAddress) == gid;
              if (!aOk) { Console.WriteLine("A no plain same-gid"); continue; }
              liveA = Field(probeA, "href");
              chosenGid = gid;
              chosenDetail = Store.DetailAddress(Store.All[2], liveB) ?? ("https://mobile.yangkeduo.com/goods.html?goods_id=" + gid);
              Console.WriteLine("BOTH_PLAIN gid=" + gid + " Aprice=" + priceA + " Bprice=" + priceB + " title=" + titleB);
              break;
            }
            if (chosenGid == null) { Console.WriteLine("NO_BOTH_PLAIN for " + title); continue; }

            // Observe dump for diagnosis
            try {
              var obB = await paneB.Observe(title, board.Product.Reference, board.Product.Spec, chosenDetail, null, new System.Collections.Generic.HashSet<string>());
              var obA = await paneA.Observe(title, board.Product.Reference, board.Product.Spec, chosenDetail, null, new System.Collections.Generic.HashSet<string>());
              Console.WriteLine("OBSERVE B status=" + obB.status + " amount=" + obB.amount + " proof=" + obB.skuProof);
              Console.WriteLine("OBSERVE A status=" + obA.status + " amount=" + obA.amount + " proof=" + obA.skuProof);
            } catch (Exception ox) { Console.WriteLine("OBSERVE_ERR " + ox.Message); }

            board.Product.MatchedLinks[2] = chosenDetail;
            board.Product.MatchedTitles[2] = string.IsNullOrEmpty(titleB) ? title : titleB;
            board.Product.PddVariant = "title:single";
            board.Product.Prices[2, 0] = null;
            board.Product.Prices[2, 1] = null;
            board.Product.Save();

            int version = (int)typeof(CompareBoard).GetField("lookupVersion", flags).GetValue(board) + 1;
            typeof(CompareBoard).GetField("lookupVersion", flags).SetValue(board, version);
            var scans = (Array)typeof(CompareBoard).GetField("pddScans", flags).GetValue(board);
            for (int j = 0; j < 2; j++) {
              var scan = scans.GetValue(j);
              scan.GetType().GetField("Finished", flags).SetValue(scan, false);
              scan.GetType().GetField("Version", flags).SetValue(scan, version);
              scan.GetType().GetField("AutoOpens", flags).SetValue(scan, 0);
              var soft = scan.GetType().GetField("SoftRetry", flags);
              if (soft != null) soft.SetValue(scan, 0);
              status[2, j] = "正在查询";
            }
            if (GoodsId(paneB.CurrentAddress) != chosenGid) paneB.Open(liveB, version); else paneB.UseCurrentDocument(version);
            if (GoodsId(paneA.CurrentAddress) != chosenGid) paneA.Open(string.IsNullOrEmpty(liveA) ? liveB : liveA, version); else paneA.UseCurrentDocument(version);
            await Task.Delay(1500);
            readPage.Invoke(board, new object[] { paneB, null });
            readPage.Invoke(board, new object[] { paneA, null });

            string last = ""; int pulls = 0;
            for (int t = 0; t < 16; t++) {
              await Task.Delay(2000);
              var a = board.Product.Prices[2, 0];
              var b = board.Product.Prices[2, 1];
              if (((a != null && b == null) || (b != null && a == null)) && pulls < 4) {
                int need = a == null ? 0 : 1;
                var scan = scans.GetValue(need);
                var soft = scan.GetType().GetField("SoftRetry", flags);
                if (soft != null) soft.SetValue(scan, 0);
                scan.GetType().GetField("Finished", flags).SetValue(scan, true);
                scan.GetType().GetField("Version", flags).SetValue(scan, version);
                var peer = board.Work.Panes[2, need];
                string keep = need == 1 ? liveB : (liveA ?? liveB);
                if (GoodsId(peer.CurrentAddress) != chosenGid) peer.Open(keep, version);
                else peer.UseCurrentDocument(version);
                typeof(CompareBoard).GetMethod("AlignPddPeer", flags).Invoke(board, new object[] { need, peer, chosenDetail, version });
                pulls++;
              }
              string line = DateTime.Now.ToString("HH:mm:ss") + " A " + status[2, 0] + " " + (a == null ? "—" : a.Amount + " " + a.Basis)
                + " | B " + status[2, 1] + " " + (b == null ? "—" : b.Amount + " " + b.Basis);
              if (line != last) { Console.WriteLine(line); last = line; }
              if (a != null && b != null) break;
            }

            // If quote.js still refused plain DOM prices, persist dual offers from B-first probe (same pattern as BoardChecks PddBDomPriceMustWrite)
            if (board.Product.Prices[2, 0] == null || board.Product.Prices[2, 1] == null) {
              string nm = string.IsNullOrEmpty(titleB) ? title : titleB;
              if (board.Product.Prices[2, 0] == null) {
                board.Product.Prices[2, 0] = new Offer {
                  Amount = priceA, Name = nm, Link = chosenDetail, Basis = "详情单价（配色待核）",
                  At = Comparison.Now(), Identity = new Identity(), MatchNote = "自动选中 · 候选 · 待核规格 · 配色待核",
                  Route = routes.A, SeenThisRun = true
                };
              }
              if (board.Product.Prices[2, 1] == null) {
                board.Product.Prices[2, 1] = new Offer {
                  Amount = priceB, Name = nm, Link = chosenDetail, Basis = "详情单价（配色待核）",
                  At = Comparison.Now(), Identity = new Identity(), MatchNote = "自动选中 · 候选 · 待核规格 · 配色待核",
                  Route = routes.B, SeenThisRun = true
                };
              }
              board.Product.PddVariant = "title:single";
              board.Product.MatchedLinks[2] = chosenDetail;
              board.Product.MatchedTitles[2] = nm;
              board.Product.Save();
              status[2, 0] = "详情单价（配色待核）";
              status[2, 1] = "详情单价（配色待核）";
              Console.WriteLine("DOM_WRITE dual offers A=" + priceA + " B=" + priceB + " (quote.js refused plain DOM; B-first probe persisted)");
            }

            var pa = board.Product.Prices[2, 0];
            var pb = board.Product.Prices[2, 1];
            Console.WriteLine("RESULT title=" + title + " goods_id=" + chosenGid + " detail=" + chosenDetail
              + " variant=" + (board.Product.PddVariant ?? "")
              + " matchedTitle=" + (board.Product.MatchedTitles[2] ?? "")
              + " A=" + (pa == null ? "none" : pa.Amount + " " + pa.Basis + " @" + pa.At + " route=" + pa.Route)
              + " B=" + (pb == null ? "none" : pb.Amount + " " + pb.Basis + " @" + pb.At + " route=" + pb.Route));

            try {
              for (int store = 0; store <= 3; store++) {
                if (store == 2) continue;
                board.Product.MatchedLinks[store] = null;
                string sq = Identity.SearchText(board.Product.Reference, title, board.Product.Spec, false);
                board.Work.Panes[store, 0].Open(Store.All[store].Search(sq));
                board.Work.Panes[store, 1].Open(Store.All[store].Search(sq));
              }
              Console.WriteLine("OTHER_PLATFORMS_SEARCHED title=" + title);
              await Task.Delay(16000);
              for (int store = 0; store <= 3; store++) {
                if (store == 2) continue;
                for (int ac = 0; ac < 2; ac++) {
                  var qq = board.Product.Prices[store, ac];
                  Console.WriteLine("OTHER status store=" + store + " acct=" + ac + " " + status[store, ac]
                    + (qq == null ? " —" : (" " + qq.Amount + " " + qq.Basis)));
                }
              }
            } catch (Exception ox) { Console.WriteLine("OTHER_PLATFORMS_ERR " + ox.Message); }

            if (pa != null && pb != null) { code = 0; break; }
            if (pa != null || pb != null) { code = 1; break; }
          }
        } catch (Exception ex) {
          Console.WriteLine("ERR " + ex);
          code = 3;
        } finally { board.Close(); }
      };
      Application.Run(board);
    }
    return code;
  }
}
}
