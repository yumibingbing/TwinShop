using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace TwinShop {
internal static class MultiStoreBFirst {
  const string Title = "得力 订书机 省力型";
  const string Spec = "1件";
  static readonly int[] Stores = { 0, 1, 3 }; // JD TB 1688
  static readonly string[] StoreNames = { "京东", "淘宝", "拼多多", "1688" };

  // Pull first few product detail hrefs from search DOM
  const string LinksJs = @"(()=>{const out=[]; const re=[
    /item\.jd\.(?:com|hk)\/\d+/i,
    /(?:item\.taobao|detail\.tmall)\.com\/item\.htm/i,
    /detail\.1688\.com\/offer\/\d+/i
  ];
  for(const a of document.querySelectorAll('a[href]')){
    let h=a.href||''; if(!h||h.indexOf('javascript:')===0) continue;
    if(!re.some(r=>r.test(h))) continue;
    try{ const u=new URL(h); u.hash=''; h=u.href; }catch(_){}
    if(out.indexOf(h)<0) out.push(h);
    if(out.length>=8) break;
  }
  return out;})()";

  const string ProbeJs = @"(()=>{const t=(document.body&&document.body.innerText||'').replace(/[\u200b-\u200d\ufeff]/g,'');
    const sold=/商品已售罄|已下架|到货通知|暂无报价|下架/.test(t);
    const verify=/安全验证|滑动验证|访问验证|punish|_____tmd_____/.test(t+document.title+location.href);
    const login=/登录|請登錄|请登录|signin|passport/.test(document.title)||/\/login|signin\.htm|passport\./i.test(location.href);
    const m=t.match(/[¥￥]\s*(\d+(?:\.\d{1,2})?)/);
    return {path:location.pathname+location.search.slice(0,80),href:location.href,chars:t.length,sold:sold,verify:verify,login:login,
      price:m?m[1]:'',title:(document.querySelector('h1,.sku-name,[itemprop=name],.module-od-title h1')||{innerText:''}).innerText.replace(/\s+/g,' ').slice(0,80),
      head:t.slice(0,120)};})()";

  static async Task<string> Eval(ShopPane pane, string js){
    var core = pane.Browser.CoreWebView2;
    if (core == null) return "null";
    return await core.ExecuteScriptAsync(js);
  }
  static bool Flag(string raw, string key){ return raw != null && raw.IndexOf("\""+key+"\":true", StringComparison.Ordinal) >= 0; }
  static string Field(string raw, string key){
    var m = Regex.Match(raw ?? "", "\""+key+"\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"");
    return m.Success ? Regex.Unescape(m.Groups[1].Value) : "";
  }
  static System.Collections.Generic.List<string> ParseLinks(string raw){
    var list = new System.Collections.Generic.List<string>();
    if (string.IsNullOrEmpty(raw) || raw == "null" || raw == "[]") return list;
    // JSON array of quoted urls from ExecuteScriptAsync
    foreach (Match m in Regex.Matches(raw, "https?:\\\\?/\\\\?/[^\"\\\\s]+")) {
      string u = Regex.Unescape(m.Value.Replace("\\/", "/"));
      if (!list.Contains(u)) list.Add(u);
    }
    // also unescaped
    foreach (Match m in Regex.Matches(raw, "https?://[^\"\\s\\]]+")) {
      string u = m.Value.TrimEnd('\\',']',',','"');
      if (!list.Contains(u)) list.Add(u);
    }
    return list;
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
      board.Location = new Point(-8200, 260);
      board.Opacity = 0;
      board.Shown += async delegate {
        try {
          // warm A then B workspaces
          await board.ShowWorkspace(0, 0);
          await board.Work.PrepareAccount(0);
          await board.Work.PrepareAccount(1);
          var flags = BindingFlags.Instance | BindingFlags.NonPublic;
          var status = (string[,])typeof(CompareBoard).GetField("status", flags).GetValue(board);
          var routes = (Routes)typeof(CompareBoard).GetField("activeRoutes", flags).GetValue(board);
          var readPage = typeof(CompareBoard).GetMethod("ReadPage", flags);
          var alignPeer = typeof(CompareBoard).GetMethod("AlignPeer", flags);

          board.StartProduct(Title, Spec);
          await Task.Delay(800);
          // keep PDD matched/offers; clear other stores matched so search is used
          for (int s = 0; s < 4; s++) {
            if (s == 2) continue;
            board.Product.MatchedLinks[s] = null;
            board.Product.MatchedTitles[s] = null;
            board.Product.Prices[s, 0] = null;
            board.Product.Prices[s, 1] = null;
          }
          board.Product.Save();
          string q = Identity.SearchText(board.Product.Reference, Title, Spec, false);
          // enrich with TA304 if present in PDD matched title
          string pddTitle = board.Product.MatchedTitles[2] ?? "";
          if (pddTitle.IndexOf("TA304", StringComparison.OrdinalIgnoreCase) >= 0 && q.IndexOf("TA304", StringComparison.OrdinalIgnoreCase) < 0)
            q = "得力 旋转型 订书机 TA304";
          Console.WriteLine("BASE title=" + Title + " searchQ=" + q);
          Console.WriteLine("PDD keep A=" + (board.Product.Prices[2,0]==null?"none":board.Product.Prices[2,0].Amount.ToString(CultureInfo.InvariantCulture))
            + " B=" + (board.Product.Prices[2,1]==null?"none":board.Product.Prices[2,1].Amount.ToString(CultureInfo.InvariantCulture)));

          foreach (int store in Stores) {
            Console.WriteLine("==== STORE " + store + " " + StoreNames[store] + " B-first ====");
            var paneB = board.Work.Panes[store, 1];
            var paneA = board.Work.Panes[store, 0];
            string searchUrl = Store.All[store].Search(q);
            int version = (int)typeof(CompareBoard).GetField("lookupVersion", flags).GetValue(board) + 1;
            typeof(CompareBoard).GetField("lookupVersion", flags).SetValue(board, version);

            // B search first, then A
            status[store, 1] = "正在查询";
            status[store, 0] = "正在查询";
            paneB.Open(searchUrl, version);
            await Task.Delay(3500);
            paneA.Open(searchUrl, version);
            await Task.Delay(5000);

            string chosen = null; string chosenTitle = null;
            decimal probePriceB = 0, probePriceA = 0;
            string blockB = "", blockA = "";

            // try natural wait first (AutoScore / ReadPage)
            string last = "";
            for (int t = 0; t < 24; t++) {
              await Task.Delay(2500);
              var qb = board.Product.Prices[store, 1];
              var qa = board.Product.Prices[store, 0];
              string matched = board.Product.MatchedLinks[store] ?? "";
              string line = DateTime.Now.ToString("HH:mm:ss") + " nat A " + status[store,0] + " " + (qa==null?"—":qa.Amount+"")
                + " | B " + status[store,1] + " " + (qb==null?"—":qb.Amount+"") + " | matched=" + (matched.Length>60?matched.Substring(0,60):matched);
              if (line != last) { Console.WriteLine(line); last = line; }
              if (qb != null && qa != null) { chosen = matched; break; }
              if (qb != null && !string.IsNullOrEmpty(matched) && qa == null) {
                // AlignPeer B→A
                alignPeer.Invoke(board, new object[]{ board.Product, store, 1, matched, version });
                Console.WriteLine("AlignPeer B->A link=" + matched);
              }
              // Halt-ish
              if (IsHalt(status[store,1]) || IsHalt(status[store,0])) {
                Console.WriteLine("HALT status A=" + status[store,0] + " B=" + status[store,1]);
                break;
              }
            }

            if (board.Product.Prices[store,0] != null && board.Product.Prices[store,1] != null) {
              Console.WriteLine("NATURAL_DUAL store=" + store);
              code = 0;
              continue;
            }

            // B-first link scrape if still no dual
            if (!OnProduct(store, paneB.CurrentAddress)) {
              // ensure on search
              if (!IsSearch(store, paneB.CurrentAddress)) {
                paneB.Open(searchUrl, version);
                await Task.Delay(5000);
              }
              string rawLinks = await Eval(paneB, LinksJs);
              var links = ParseLinks(rawLinks);
              Console.WriteLine("B links count=" + links.Count + " sample=" + (links.Count>0?links[0]:""));
              foreach (string link in links) {
                string detail = Store.DetailAddress(Store.All[store], link) ?? link;
                Console.WriteLine("PROBE B detail=" + detail);
                paneB.Open(detail, version);
                await Task.Delay(7000);
                string pb = await Eval(paneB, ProbeJs);
                Console.WriteLine("B PROBE " + Trim(pb, 260));
                if (Flag(pb, "sold") || Flag(pb, "verify") || Flag(pb, "login")) {
                  blockB = Flag(pb,"login")?"待登录":(Flag(pb,"verify")?"需平台验证":"售罄/下架");
                  Console.WriteLine("B skip " + blockB);
                  continue;
                }
                if (!OnProduct(store, paneB.CurrentAddress) && !OnProduct(store, Field(pb,"href"))) {
                  Console.WriteLine("B not product"); continue;
                }
                if (!decimal.TryParse(Field(pb,"price"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out probePriceB) || probePriceB <= 0) {
                  // try Observe
                  try {
                    var ob = await paneB.Observe(Title, board.Product.Reference, Spec, detail, null, null);
                    Console.WriteLine("B OBSERVE " + ob.status + " " + ob.amount);
                    if (!decimal.TryParse(ob.amount, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out probePriceB) || probePriceB <= 0) {
                      blockB = ob.status ?? "无价"; continue;
                    }
                    if (!string.IsNullOrEmpty(ob.url)) detail = Store.DetailAddress(Store.All[store], ob.url) ?? ob.url;
                  } catch (Exception ex) { blockB = ex.Message; continue; }
                }
                chosen = detail;
                chosenTitle = Field(pb, "title");
                // open same on A
                paneA.Open(detail, version);
                await Task.Delay(7000);
                string pa = await Eval(paneA, ProbeJs);
                Console.WriteLine("A PROBE " + Trim(pa, 260));
                if (Flag(pa, "sold") || Flag(pa, "verify") || Flag(pa, "login")) {
                  blockA = Flag(pa,"login")?"待登录":(Flag(pa,"verify")?"需平台验证":"售罄/下架");
                  Console.WriteLine("A skip " + blockA);
                  chosen = null; continue;
                }
                if (!decimal.TryParse(Field(pa,"price"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out probePriceA) || probePriceA <= 0) {
                  try {
                    var ob = await paneA.Observe(Title, board.Product.Reference, Spec, detail, null, null);
                    Console.WriteLine("A OBSERVE " + ob.status + " " + ob.amount);
                    if (!decimal.TryParse(ob.amount, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out probePriceA) || probePriceA <= 0) {
                      blockA = ob.status ?? "无价"; chosen = null; continue;
                    }
                  } catch (Exception ex) { blockA = ex.Message; chosen = null; continue; }
                }
                Console.WriteLine("BOTH_PLAIN store=" + store + " A=" + probePriceA + " B=" + probePriceB);
                break;
              }
            } else {
              // B already on product
              string pb = await Eval(paneB, ProbeJs);
              Console.WriteLine("B already product " + Trim(pb, 220));
              chosen = Store.DetailAddress(Store.All[store], paneB.CurrentAddress) ?? paneB.CurrentAddress;
              decimal.TryParse(Field(pb,"price"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out probePriceB);
            }

            // seed matched + ReadPage / Align
            if (!string.IsNullOrEmpty(chosen)) {
              board.Product.MatchedLinks[store] = chosen;
              board.Product.MatchedTitles[store] = string.IsNullOrEmpty(chosenTitle) ? Title : chosenTitle;
              board.Product.Save();
              version = (int)typeof(CompareBoard).GetField("lookupVersion", flags).GetValue(board) + 1;
              typeof(CompareBoard).GetField("lookupVersion", flags).SetValue(board, version);
              if (!SameListing(store, paneB.CurrentAddress, chosen)) paneB.Open(chosen, version); else paneB.UseCurrentDocument(version);
              if (!SameListing(store, paneA.CurrentAddress, chosen)) paneA.Open(chosen, version); else paneA.UseCurrentDocument(version);
              await Task.Delay(2000);
              readPage.Invoke(board, new object[]{ paneB, null });
              readPage.Invoke(board, new object[]{ paneA, null });
              for (int t = 0; t < 12; t++) {
                await Task.Delay(2000);
                if (board.Product.Prices[store,0] != null && board.Product.Prices[store,1] != null) break;
                if (board.Product.Prices[store,1] != null && board.Product.Prices[store,0] == null)
                  alignPeer.Invoke(board, new object[]{ board.Product, store, 1, chosen, version });
              }
            }

            // DOM write fallback if both probe prices exist
            if ((board.Product.Prices[store,0] == null || board.Product.Prices[store,1] == null)
                && probePriceA > 0 && probePriceB > 0 && !string.IsNullOrEmpty(chosen)) {
              string nm = string.IsNullOrEmpty(chosenTitle) ? Title : chosenTitle;
              if (board.Product.Prices[store,0] == null)
                board.Product.Prices[store,0] = new Offer {
                  Amount = probePriceA, Name = nm, Link = chosen, Basis = "详情参考",
                  At = Comparison.Now(), Identity = new Identity(), MatchNote = "自动选中 · 候选 · 待核规格",
                  Route = routes.A, SeenThisRun = true
                };
              if (board.Product.Prices[store,1] == null)
                board.Product.Prices[store,1] = new Offer {
                  Amount = probePriceB, Name = nm, Link = chosen, Basis = "详情参考",
                  At = Comparison.Now(), Identity = new Identity(), MatchNote = "自动选中 · 候选 · 待核规格",
                  Route = routes.B, SeenThisRun = true
                };
              board.Product.MatchedLinks[store] = chosen;
              board.Product.MatchedTitles[store] = nm;
              board.Product.Save();
              status[store,0] = "详情参考"; status[store,1] = "详情参考";
              Console.WriteLine("DOM_WRITE store=" + store + " A=" + probePriceA + " B=" + probePriceB);
            }

            var fa = board.Product.Prices[store,0];
            var fb = board.Product.Prices[store,1];
            Console.WriteLine("RESULT store=" + store + " " + StoreNames[store]
              + " matched=" + (board.Product.MatchedLinks[store] ?? "")
              + " A=" + (fa==null?"none":fa.Amount+" "+fa.Basis+" @"+fa.At)
              + " B=" + (fb==null?"none":fb.Amount+" "+fb.Basis+" @"+fb.At)
              + " blockA=" + blockA + " blockB=" + blockB
              + " statusA=" + status[store,0] + " statusB=" + status[store,1]);
            if (fa != null && fb != null) code = 0;
            else if (fa != null || fb != null) if (code != 0) code = 1;

            await Task.Delay(1500); // gentle pause between stores
          }

          // final dump
          Console.WriteLine("==== FINAL XML SNAPSHOT ====");
          for (int s = 0; s < 4; s++) {
            for (int a = 0; a < 2; a++) {
              var o = board.Product.Prices[s,a];
              Console.WriteLine("offer store="+s+" acct="+a+" "+(o==null?"—":o.Amount+" "+o.Basis+" "+o.Route+" "+o.At));
            }
            Console.WriteLine("matched store="+s+" "+(board.Product.MatchedLinks[s]??""));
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

  static bool IsHalt(string s){
    return s=="需平台验证"||s=="待登录"||s=="平台连接失败";
  }
  static bool IsSearch(int store, string url){
    Uri u; if(!Uri.TryCreate(url??"", UriKind.Absolute, out u)) return false;
    return Store.All[store].IsSearch(u);
  }
  static bool OnProduct(int store, string url){
    Uri u; if(!Uri.TryCreate(url??"", UriKind.Absolute, out u)) return false;
    return Store.For(u)==Store.All[store] && Store.IsProduct(u);
  }
  static bool SameListing(int store, string a, string b){
    return Store.SameDetail(Store.All[store], a, b);
  }
  static string Trim(string s, int n){ if(s==null) return ""; return s.Length<=n?s:s.Substring(0,n)+"..."; }
}
}
