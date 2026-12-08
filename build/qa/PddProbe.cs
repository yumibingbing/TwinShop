using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Threading.Tasks;
namespace TwinShop{
internal static class PddProbe{
 static string target="罗技（Logitech）M185鼠标 无线鼠标 办公鼠标 对称鼠标 黑色灰边 带无线2.4G接收器";
 static async Task Probe(ShopPane p){
   var s=p.Market;
   var initialized=p.Initialize();if(await Task.WhenAny(initialized,Task.Delay(22000))!=initialized){Console.WriteLine(p.Account+" initialization timeout");return;}await initialized;
   var tried=new System.Collections.Generic.HashSet<string>();
   foreach(var q in Enumerable.Repeat("罗技 m185 鼠标",5)){
     p.Open(s.Search(q)); await Task.Delay(3000);
     ShopPane.Observation[] cards=new ShopPane.Observation[0];
     string status="";
     for(int t=0;t<4;t++){
       Uri current;if(Uri.TryCreate(p.CurrentAddress,UriKind.Absolute,out current)&&s.IsSearch(current)&&p.DocumentReady){
         var task=p.Cards(true);if(await Task.WhenAny(task,Task.Delay(2200))==task)cards=await task;
         if(cards.Length>0)break;
       }
       status=p.NavigationFailure??"";if(status!="")break;await Task.Delay(1250);
     }
     Console.WriteLine(p.Account+" QUERY "+q+" | "+status+" | "+cards.Length+" cards | "+ShopPane.Json.Serialize(cards.Where(c=>(c.title??"").ToUpperInvariant().Contains("M185")).Select(c=>c.title).Take(12).ToArray()));
     if(status!=""||p.CurrentAddress.Contains("/login")||p.CurrentAddress.Contains("/verification"))break;
     if(q=="罗技 m185 鼠标"){
       var sample=cards.Where(c=>Identity.AutoScore(null,target,"1件",c.identity,c.title,true)>0 && tried.Add(ShopPane.CardKey(c,c.url))).FirstOrDefault();
       if(sample!=null){if(String.IsNullOrEmpty(sample.url))await p.OpenResultCard(sample);else if(Store.DetailAddress(s,sample.url)!=null)p.Open(sample.url);
         await Task.Delay(4500);Uri page;if(Uri.TryCreate(p.CurrentAddress,UriKind.Absolute,out page)&&Store.IsProduct(page)){
           var js=File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"PddInspect.js"));
           await p.Browser.CoreWebView2.ExecuteScriptAsync("(()=>{const leaf=[...document.querySelectorAll('.pApAfrwF span,.pApAfrwF div')].reverse().find(e=>e.innerText.trim()==='查看全部'&&e.getClientRects().length);if(leaf)leaf.click()})()");
           await Task.Delay(350);Console.WriteLine(p.Account+" DETAIL "+Store.DetailAddress(s,page.AbsoluteUri)+" | "+await p.Browser.CoreWebView2.ExecuteScriptAsync(js));
         }else Console.WriteLine(p.Account+" detail not opened "+(Uri.TryCreate(p.CurrentAddress,UriKind.Absolute,out page)?page.AbsolutePath:"pending"));
       }
     }
   }
 }
 [STAThread]static int Main(){Console.OutputEncoding=new System.Text.UTF8Encoding(false);Application.EnableVisualStyles();
   var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TwinShopDesk");var r=Routes.Load(root);
   using(var f=new Form{Size=new Size(1150,790),ShowInTaskbar=false,Opacity=0}){
     var split=new SplitContainer{Dock=DockStyle.Fill};f.Controls.Add(split);
     var a=new ShopPane("A",root,r.A,Store.All[2]);var b=new ShopPane("B",root,r.B,Store.All[2]);
     split.Panel1.Controls.Add(a);split.Panel2.Controls.Add(b);
     int result=0;f.Shown+=async delegate{try{await Task.WhenAll(Probe(a),Probe(b));}catch(Exception e){Console.WriteLine("ERROR "+e.GetBaseException().Message);result=1;}finally{f.Close();}};
     Application.Run(f);return result;}
 }
}}
