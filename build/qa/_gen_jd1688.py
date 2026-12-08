from pathlib import Path

harvest = """(()=>{
  const hrefs=[...document.querySelectorAll('a[href]')].map(a=>a.href).filter(Boolean);
  const html=document.documentElement.innerHTML.slice(0,500000);
  const found=new Set();
  const add=u=>{ try{ const x=new URL(u,location.href); if(x.protocol==='http:'||x.protocol==='https:'){ x.hash=''; found.add(x.href.split('#')[0]); } }catch(_){} };
  for(const h of hrefs) add(h);
  let m; const reJd=/item\\.jd\\.(?:com|hk)\\/(\\d+)/gi;
  while((m=reJd.exec(html))) add('https://item.jd.com/'+m[1]+'.html');
  const re1688=/detail\\.1688\\.com\\/offer\\/(\\d+)/gi;
  while((m=re1688.exec(html))) add('https://detail.1688.com/offer/'+m[1]+'.html');
  const reOffer=/offer\\/(\\d{8,})\\.html/gi;
  while((m=reOffer.exec(html))) add('https://detail.1688.com/offer/'+m[1]+'.html');
  for(const el of document.querySelectorAll('[data-sku],[data-skuid],[data-offerid],[data-offer-id]')){
    const id=el.getAttribute('data-sku')||el.getAttribute('data-skuid')||el.getAttribute('data-offerid')||el.getAttribute('data-offer-id');
    if(/^\\d{5,}$/.test(id||'')){
      if(location.hostname.indexOf('jd')>=0) add('https://item.jd.com/'+id+'.html');
      if(location.hostname.indexOf('1688')>=0) add('https://detail.1688.com/offer/'+id+'.html');
    }
  }
  return {url:location.href, title:document.title, chars:(document.body&&document.body.innerText||'').length,
    head:(document.body&&document.body.innerText||'').replace(/\\s+/g,' ').slice(0,160),
    hrefCount:hrefs.length, links:[...found].slice(0,12)};
})()"""

probe = """(()=>{const t=(document.body&&document.body.innerText||'').replace(/[\\u200b-\\u200d\\ufeff]/g,'');
  const sold=/\\u5546\\u54c1\\u5df2\\u552e\\u7f44|\\u5df2\\u4e0b\\u67b6|\\u5230\\u8d27\\u901a\\u77e5|\\u6682\\u65e0\\u62a5\\u4ef7|\\u4e0b\\u67b6|\\u5931\\u6548/.test(t);
  const verify=/\\u5b89\\u5168\\u9a8c\\u8bc1|\\u6ed1\\u52a8\\u9a8c\\u8bc1|\\u8bbf\\u95ee\\u9a8c\\u8bc1|punish|_____tmd_____|\\u9a8c\\u8bc1\\u7801/.test(t+document.title+location.href);
  const login=/\\/login|signin\\.htm|passport\\.|login\\.taobao|login\\.1688/i.test(location.href);
  let price='';
  const meta=document.querySelector('[itemprop=price], .p-price .price, .summary-price .price, .price-text');
  if(meta){ const m=(meta.getAttribute('content')||meta.innerText||'').match(/(\\d+(?:\\.\\d{1,2})?)/); if(m) price=m[1]; }
  if(!price){ const m=t.match(/[\\u00a5\\uffe5]\\s*(\\d+(?:\\.\\d{1,2})?)/); if(m) price=m[1]; }
  return {href:location.href,path:location.pathname,chars:t.length,sold:sold,verify:verify,login:login,price:price,
    title:(document.querySelector('h1,.sku-name,[itemprop=name],.module-od-title h1,.title-text')||{innerText:''}).innerText.replace(/\\s+/g,' ').slice(0,90),
    head:t.replace(/\\s+/g,' ').slice(0,140)};})()"""

# Fix unicode escapes in probe for actual Chinese - rewrite sold/verify with real chars via unicode
probe = probe.replace('\\u5546\\u54c1\\u5df2\\u552e\\u7f44', '商品已售罄').replace('\\u5df2\\u4e0b\\u67b6','已下架').replace('\\u5230\\u8d27\\u901a\\u77e5','到货通知').replace('\\u6682\\u65e0\\u62a5\\u4ef7','暂无报价').replace('\\u4e0b\\u67b6','下架').replace('\\u5931\\u6548','失效')
probe = probe.replace('\\u5b89\\u5168\\u9a8c\\u8bc1','安全验证').replace('\\u6ed1\\u52a8\\u9a8c\\u8bc1','滑动验证').replace('\\u8bbf\\u95ee\\u9a8c\\u8bc1','访问验证').replace('\\u9a8c\\u8bc1\\u7801','验证码')
probe = probe.replace('[\\u00a5\\uffe5]', '[¥￥]')

def c_str(s):
    return '@"' + s.replace('"', '""') + '"'

cs = Path(r'F:\玉米饼饼创业\防杀熟软件\build\qa\MultiStoreBFirst.cs').read_text(encoding='utf-8')
# Instead of full rewrite, patch LinksJs in MultiStoreBFirst and add harvest logging - simpler: write new file from template
template = Path(r'F:\玉米饼饼创业\防杀熟软件\build\qa\MultiStoreBFirst.cs').read_text(encoding='utf-8')
# Replace LinksJs constant body
import re
new_links = c_str(harvest)
# Build standalone Jd1688 by adapting MultiStore - write compact new file
out = f'''using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace TwinShop {{
internal static class Jd1688BFirst {{
  const string Title = "得力 订书机 省力型";
  const string Spec = "1件";
  const string HarvestJs = {c_str(harvest)};
  const string ProbeJs = {c_str(probe)};
  static async Task<string> Eval(ShopPane p,string js){{ var c=p.Browser.CoreWebView2; return c==null?"null":await c.ExecuteScriptAsync(js); }}
  static bool Flag(string raw,string key){{ return (raw??"").IndexOf("\\""+key+"\\":true",StringComparison.Ordinal)>=0; }}
  static string Field(string raw,string key){{ var m=Regex.Match(raw??"","\\""+key+"\\"\\\\s*:\\\\s*\\"((?:\\\\\\\\.|[^\\"\\\\\\\\])*)\\""); return m.Success?Regex.Unescape(m.Groups[1].Value):""; }}
  static System.Collections.Generic.List<string> LinksFromHarvest(string raw){{
    var list=new System.Collections.Generic.List<string>();
    foreach(Match m in Regex.Matches(raw??"","https?://[^\\"\\\\s\\\\]]+")){{
      string u=m.Value.TrimEnd('\\\\',']',',','"');
      if(!list.Contains(u)) list.Add(u);
    }}
    return list;
  }}
  static string Trim(string s,int n){{ if(s==null)return""; return s.Length<=n?s:s.Substring(0,n)+"..."; }}

  [STAThread] static int Main(){{
    Console.OutputEncoding=new System.Text.UTF8Encoding(false);
    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
    string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TwinShopDesk");
    int code=2;
    using(var board=new CompareBoard(root, Routes.Load(root))){{
      board.ShowInTaskbar=false; board.StartPosition=FormStartPosition.Manual;
      board.Location=new Point(-8300,240); board.Opacity=0;
      board.Shown += async delegate {{
        try{{
          await board.ShowWorkspace(0,0);
          await board.Work.PrepareAccount(0);
          await board.Work.PrepareAccount(1);
          var flags=BindingFlags.Instance|BindingFlags.NonPublic;
          var status=(string[,])typeof(CompareBoard).GetField("status",flags).GetValue(board);
          var routes=(Routes)typeof(CompareBoard).GetField("activeRoutes",flags).GetValue(board);
          board.StartProduct(Title, Spec);
          await Task.Delay(600);
          board.Product.MatchedLinks[0]=null; board.Product.MatchedTitles[0]=null;
          board.Product.Prices[0,0]=null; board.Product.Prices[0,1]=null;
          board.Product.MatchedLinks[3]=null; board.Product.MatchedTitles[3]=null;
          board.Product.Prices[3,0]=null; board.Product.Prices[3,1]=null;
          board.Product.Save();
          Console.WriteLine("KEEP PDD+TB; retry JD+1688");
          foreach(int store in new int[]{{0,3}}){{
            string name=store==0?"京东":"1688";
            Console.WriteLine("==== RETRY "+name+" B-first ====");
            var paneB=board.Work.Panes[store,1];
            var paneA=board.Work.Panes[store,0];
            int version=(int)typeof(CompareBoard).GetField("lookupVersion",flags).GetValue(board)+1;
            typeof(CompareBoard).GetField("lookupVersion",flags).SetValue(board,version);
            string searchUrl=store==0?Store.All[0].Search("得力 订书机 TA304"):Store.All[3].Search("得力 旋转型 订书机 TA304");
            status[store,1]="正在查询"; status[store,0]="正在查询";
            paneB.Open(searchUrl, version);
            await Task.Delay(10000);
            string harvestTxt=await Eval(paneB, HarvestJs);
            Console.WriteLine("B HARVEST "+Trim(harvestTxt,560));
            var links=LinksFromHarvest(harvestTxt);
            links.RemoveAll(u=> store==0 ? u.IndexOf("item.jd.",StringComparison.OrdinalIgnoreCase)<0 : u.IndexOf("detail.1688.com/offer/",StringComparison.OrdinalIgnoreCase)<0);
            if(links.Count==0){{
              await Task.Delay(8000);
              harvestTxt=await Eval(paneB, HarvestJs);
              Console.WriteLine("B HARVEST2 "+Trim(harvestTxt,560));
              links=LinksFromHarvest(harvestTxt);
              links.RemoveAll(u=> store==0 ? u.IndexOf("item.jd.",StringComparison.OrdinalIgnoreCase)<0 : u.IndexOf("detail.1688.com/offer/",StringComparison.OrdinalIgnoreCase)<0);
            }}
            if(links.Count==0 && store==3){{
              paneB.Open(Store.All[3].Search("得力 订书机"), version);
              await Task.Delay(10000);
              harvestTxt=await Eval(paneB, HarvestJs);
              Console.WriteLine("B HARVEST_ALT "+Trim(harvestTxt,560));
              links=LinksFromHarvest(harvestTxt);
              links.RemoveAll(u=>u.IndexOf("detail.1688.com/offer/",StringComparison.OrdinalIgnoreCase)<0);
            }}
            Console.WriteLine("B candidate links="+links.Count);
            string chosen=null, title=""; decimal pa=0, pb=0; string blockA="", blockB="";
            int tryN=Math.Min(links.Count,5);
            for(int i=0;i<tryN;i++){{
              string detail=Store.DetailAddress(Store.All[store], links[i]) ?? links[i];
              Console.WriteLine("OPEN B "+detail);
              paneB.Open(detail, version);
              await Task.Delay(8000);
              string probeB=await Eval(paneB, ProbeJs);
              Console.WriteLine("B PROBE "+Trim(probeB,280));
              if(Flag(probeB,"login")){{ blockB="待登录"; continue; }}
              if(Flag(probeB,"verify")){{ blockB="需平台验证"; continue; }}
              if(Flag(probeB,"sold")){{ blockB="售罄/下架"; continue; }}
              if(!decimal.TryParse(Field(probeB,"price"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out pb) || pb<=0){{
                try{{
                  var ob=await paneB.Observe(Title, board.Product.Reference, Spec, detail, null, null);
                  Console.WriteLine("B OBS "+ob.status+" "+ob.amount);
                  if(!decimal.TryParse(ob.amount, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out pb) || pb<=0){{ blockB=ob.status??"无价"; continue; }}
                  if(!string.IsNullOrEmpty(ob.url)) detail=Store.DetailAddress(Store.All[store], ob.url)??ob.url;
                }}catch(Exception ex){{ blockB=ex.Message; continue; }}
              }}
              title=Field(probeB,"title");
              paneA.Open(detail, version);
              await Task.Delay(8000);
              string probeA=await Eval(paneA, ProbeJs);
              Console.WriteLine("A PROBE "+Trim(probeA,280));
              if(Flag(probeA,"login")){{ blockA="待登录"; continue; }}
              if(Flag(probeA,"verify")){{ blockA="需平台验证"; continue; }}
              if(Flag(probeA,"sold")){{ blockA="售罄/下架"; continue; }}
              if(!decimal.TryParse(Field(probeA,"price"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out pa) || pa<=0){{
                try{{
                  var ob=await paneA.Observe(Title, board.Product.Reference, Spec, detail, null, null);
                  Console.WriteLine("A OBS "+ob.status+" "+ob.amount);
                  if(!decimal.TryParse(ob.amount, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out pa) || pa<=0){{ blockA=ob.status??"无价"; continue; }}
                }}catch(Exception ex){{ blockA=ex.Message; continue; }}
              }}
              chosen=detail; Console.WriteLine("BOTH store="+store+" A="+pa+" B="+pb); break;
            }}
            if(!string.IsNullOrEmpty(chosen) && pa>0 && pb>0){{
              string nm=string.IsNullOrEmpty(title)?Title:title;
              board.Product.MatchedLinks[store]=chosen; board.Product.MatchedTitles[store]=nm;
              board.Product.Prices[store,0]=new Offer{{Amount=pa,Name=nm,Link=chosen,Basis="详情参考",At=Comparison.Now(),Identity=new Identity(),MatchNote="自动选中 · 候选 · 待核规格",Route=routes.A,SeenThisRun=true}};
              board.Product.Prices[store,1]=new Offer{{Amount=pb,Name=nm,Link=chosen,Basis="详情参考",At=Comparison.Now(),Identity=new Identity(),MatchNote="自动选中 · 候选 · 待核规格",Route=routes.B,SeenThisRun=true}};
              board.Product.Save(); status[store,0]="详情参考"; status[store,1]="详情参考";
              Console.WriteLine("DOM_WRITE store="+store+" A="+pa+" B="+pb); code=0;
            }} else {{
              board.SearchAgain(1, store); await Task.Delay(2000); board.SearchAgain(0, store);
              for(int t=0;t<12;t++){{
                await Task.Delay(2500);
                Console.WriteLine(DateTime.Now.ToString("HH:mm:ss")+" "+name+" A "+status[store,0]+" "+(board.Product.Prices[store,0]==null?"—":board.Product.Prices[store,0].Amount+"")+" | B "+status[store,1]+" "+(board.Product.Prices[store,1]==null?"—":board.Product.Prices[store,1].Amount+""));
                if(board.Product.Prices[store,0]!=null && board.Product.Prices[store,1]!=null){{ code=0; break; }}
                if(status[store,0]=="待登录"||status[store,0]=="需平台验证"||status[store,1]=="待登录"||status[store,1]=="需平台验证") break;
              }}
            }}
            Console.WriteLine("RESULT store="+store+" "+name+" matched="+(board.Product.MatchedLinks[store]??"")+" A="+(board.Product.Prices[store,0]==null?"none":board.Product.Prices[store,0].Amount+" "+board.Product.Prices[store,0].Basis)+" B="+(board.Product.Prices[store,1]==null?"none":board.Product.Prices[store,1].Amount+" "+board.Product.Prices[store,1].Basis)+" blockA="+blockA+" blockB="+blockB+" stA="+status[store,0]+" stB="+status[store,1]+" urlB="+paneB.CurrentAddress);
            await Task.Delay(1000);
          }}
          Console.WriteLine("==== FINAL ====");
          for(int s=0;s<4;s++) for(int a=0;a<2;a++){{ var o=board.Product.Prices[s,a]; Console.WriteLine("offer "+s+","+a+" "+(o==null?"—":o.Amount+" "+o.Basis+" "+o.At)); }}
        }}catch(Exception ex){{ Console.WriteLine("ERR "+ex); code=3; }}
        finally{{ board.Close(); }}
      }};
      Application.Run(board);
    }}
    return code;
  }}
}}
}}
'''
Path(r'F:\玉米饼饼创业\防杀熟软件\build\qa\Jd1688BFirst.cs').write_text(out, encoding='utf-8')
print('wrote cs bytes', len(out))
