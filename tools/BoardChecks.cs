using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace TwinShop
{
    internal static class BoardChecks
    {
        private static int code=1;
        private static int jdDetailPrice;
        private static bool pauseJdDetail;
        private static string pddScenario="";
        private static CoreWebView2Deferral heldJdDetail;
        private static readonly System.Collections.Generic.List<CoreWebView2Deferral> delayedSearches=new System.Collections.Generic.List<CoreWebView2Deferral>();
        private static void Check(bool value,string msg){if(!value)throw new Exception(msg);}
        [STAThread]
        internal static int Main(string[] args)
        {
            string mode=args[0],root=Path.GetFullPath(args[1]);Directory.CreateDirectory(root);
            Console.OutputEncoding=new UTF8Encoding(false);
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            // Closed loopback endpoint keeps all synthetic browser traffic off the internet.
            var routes=mode=="shots"?new Routes{A=Routes.Direct,B="http://127.0.0.1:15236"}:mode=="live"?new Routes():new Routes{A="http://127.0.0.1:1",B="http://127.0.0.1:1"};
            var references=mode=="shots"||mode=="live"?new ReferencePrices():new ReferencePrices(new HttpClient(new FixtureClient()));
            using(var board=new CompareBoard(root,routes,references)){
                board.StartPosition=FormStartPosition.Manual;board.Location=new Point(-8100,80);board.ShowInTaskbar=false;
                board.Shown+=async delegate{
                    try {
                        if(mode=="shots")await ReviewShots.Run(board,root);
                        else if(mode=="live")await Live(board);
                        else if(mode=="restart")await Restart(board);
                        else if(mode=="halt-check")await PddHaltChecks(board,root);
                        else if(mode=="sku-check"){
                            await board.ShowWorkspace(2,0);await board.Work.PrepareAccount(1);
                            for(int j=0;j<2;j++)Intercept(board.Work.Panes[2,j]);
                            await PddTitleChecks(board,root);
                        }
                        else await Fixtures(board,root);
                        code=0;
                    }catch(Exception ex){Console.WriteLine("FAIL "+ex);}
                    finally{board.Close();}
                };
                Application.Run(board);
            }
            return code;
        }
        private sealed class FixtureClient : HttpMessageHandler{
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,System.Threading.CancellationToken cancel){
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("{\"items\":[]}")});
            }
        }
        private static async Task Until(Func<bool> check,int seconds,string why) {
            for(int i=0;i<seconds*5;i++){if(check())return;await Task.Delay(200);}throw new Exception(why);
        }
        private static async Task Load(ShopPane p,string url) {
            p.Open(url);await Until(()=>p.CurrentAddress==url,10,"Navigation: "+url);
            for(int i=0;i<30;i++){
                if(await p.Browser.CoreWebView2.ExecuteScriptAsync("document.body?.dataset.fixture||''")=="\"yes\"") return;
                await Task.Delay(160);
            }throw new Exception("Fixture did not load: "+url);
        }
        private static string Source(int i){
            return new[]{"https://item.jd.com/123456.html","https://item.taobao.com/item.htm?id=123456",
                "https://mobile.yangkeduo.com/goods.html?goods_id=123456","https://detail.1688.com/offer/123456.html"}[i];
        }
        private static async Task PddHaltChecks(CompareBoard board,string root){
            const string title="罗技 M185 鼠标 黑色灰边";
            await board.ShowWorkspace(2,0);await board.Work.PrepareAccount(1);
            var a=board.Work.Panes[2,0];var b=board.Work.Panes[2,1];
            var status=board.Controls.Find("QuoteStatus2",true).Single();
            var failures=new System.Collections.Generic.List<string>();
            string gate="/psnl_verification.html",mode="success";
            string search=a.Market.Search(Identity.SearchText(null,title,"1件",true));
            int searches=0,details=0,bNavigations=0,peerOpens=0;
            var distinct=new System.Collections.Generic.HashSet<string>();
            b.Browser.CoreWebView2.NavigationStarting+=(s,e)=>bNavigations++;
            foreach(var pane in new[]{a,b}){
                var p=pane;var core=p.Browser.CoreWebView2;
                core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
                core.WebResourceRequested+=(s,e)=>{
                    var u=new Uri(e.Request.Uri);
                    string html="<body data-fixture='yes'>";string redirect=null;
                    if(p.Market.IsSearch(u)){
                        if(p==b){
                            if(mode=="align")html+="<p>加载商品</p>";
                            else if(gate=="inline")html="<title>安全验证</title>"+html;
                            else html+="<script>location.replace('"+gate+"')</script>";
                        }
                        else{
                            searches++;
                            for(int k=1;k<=5;k++)html+="<a href='/goods.html?goods_id=70000"+k+"' title='罗技 M185 鼠标'>罗技 M185 鼠标 ¥1</a>";
                        }
                    }else if(p==b&&mode=="align"&&Store.IsProduct(u)){
                        peerOpens++;
                        redirect=peerOpens>3?new Uri(u,"/psnl_verification.html").AbsoluteUri:search;
                    }else if(p==a&&Store.IsProduct(u)){
                        details++;distinct.Add(u.AbsoluteUri);
                        // Stop the local redirect fixture as soon as a fourth automatic reopen is observed.
                        if(mode=="redirect")redirect=details>=5?new Uri(u,"/psnl_verification.html").AbsoluteUri:search;
                        else if(mode=="success"||mode=="align")html+="<h1>"+title+"</h1><script type='application/ld+json'>{\"@type\":\"Product\",\"name\":\""+title+
                            "\",\"offers\":{\"@type\":\"Offer\",\"priceCurrency\":\"CNY\",\"price\":46}}</script>";
                        else html+="<h1>罗技 M185 鼠标 黑色红边</h1>";
                    }
                    var body=new MemoryStream(Encoding.UTF8.GetBytes(html+"</body>"));
                    string headers="Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store";
                    if(redirect!=null)headers+="\r\nLocation: "+redirect;
                    e.Response=core.Environment.CreateWebResourceResponse(body,redirect==null?200:302,redirect==null?"OK":"Found",headers);
                };
            }
            foreach(string path in new[]{"/psnl_verification.html","/_____tmd_____/check","/login.html","inline"}){
                board.Product=new Comparison(root,title,"1件"){AutoTitle=title};
                gate=path;await Load(b,b.Market.Home+"?fixture_reset="+Uri.EscapeDataString(path));board.SearchAgain(1,2);
                await Until(()=>(gate=="inline"?b.Market.IsSearch(new Uri(b.CurrentAddress)):new Uri(b.CurrentAddress).AbsolutePath==gate)&&
                    b.DocumentReady&&b.QueryVersion<0&&status.Text.Contains("B  "+(gate=="/login.html"?"待登录":"需平台验证")),10,"Gate did not halt: "+gate);
                int atHalt=bNavigations;
                if(path=="/psnl_verification.html"){
                    board.SearchAgain(0,2);
                    await Until(()=>board.Product.Prices[2,0]!=null,12,"A failed to record a price while B was blocked");
                    await Task.Delay(8000); // Includes the delayed AlignPeer callback.
                }else await Task.Delay(500);
                int background=bNavigations-atHalt;
                board.SearchAgain(1,2);await Task.Delay(1300);
                int retry=bNavigations-atHalt-background;
                Console.WriteLine("HALT "+path+" background="+background+" explicitRetry="+retry);
                if(background!=0)failures.Add(path+" background navigations="+background);
                // Official verification/risk pages must ignore explicit SearchAgain.
                // Ordinary login and an inline verification banner on the search URL may reload once when asked again.
                if((path=="/psnl_verification.html"||path=="/_____tmd_____/check")&&retry!=0)
                    failures.Add(path+" explicitRetry="+retry);
            }
            board.Product=new Comparison(root,title,"1件"){AutoTitle=title};
            searches=details=0;distinct.Clear();mode="candidates";
            board.SearchAgain(0,2);
            await Until(()=>details>0&&a.QueryVersion<0&&a.DocumentReady&&status.Text.Contains("详情"),35,"Candidate scan did not reach a terminal reason");
            int opens=details+searches-1;
            Console.WriteLine("CAP candidates="+distinct.Count+" searchReturns="+(searches-1)+" automaticOpens="+opens);
            if(distinct.Count>3||searches-1>2||opens>3)failures.Add("Unmatched candidates exceeded budget");
            mode="align";board.Product=new Comparison(root,title,"1件"){AutoTitle=title};
            await Load(b,b.Market.Home+"?fixture_reset=peer");board.SearchAgain(1,2);
            await Until(()=>b.DocumentReady&&b.QueryVersion>=0&&b.Market.IsSearch(new Uri(b.CurrentAddress)),10,"B search did not start");
            board.SearchAgain(0,2);
            await Until(()=>b.DocumentReady&&b.QueryVersion<0&&peerOpens>0,24,"Peer redirect did not finish");
            await Task.Delay(8000); // Delayed AlignPeer must also respect the stopped query.
            Console.WriteLine("PEER_MATCH automaticOpens="+peerOpens+" reason="+status.Text.Replace("\n"," | "));
            if(peerOpens>3||!status.Text.Contains("同款详情反复回到搜索页")||board.Product.Prices[2,0]==null||board.Product.Prices[2,1]!=null)
                failures.Add("Peer alignment exceeded its budget or did not retain A's independent quote");
            board.Product=new Comparison(root,title,"1件"){AutoTitle=title,PddVariant="option:gray185"};
            board.Product.MatchedLinks[2]=Source(2);board.Product.MatchedTitles[2]=title;
            searches=details=0;mode="redirect";board.SearchAgain(0,2);
            await Until(()=>searches>0&&details>0&&a.DocumentReady&&a.QueryVersion<0,24,"Saved-link redirect did not reach a measured terminal state");
            Console.WriteLine("SAVED_LINK detailRequests="+details+" automaticReopens="+(details>0?details-1:0)+" redirectedSearches="+searches);
            if(details>0&&details-1>3)failures.Add("Saved-link redirect exceeded three automatic reopens");
            if(details==0)failures.Add("Saved-link redirect never opened the matched detail");
            if(!status.Text.Contains("A  同款详情反复回到搜索页"))failures.Add("Saved-link redirect stopped for the wrong reason");
            Check(failures.Count==0,String.Join(" | ",failures));
        }
        private static void Intercept(ShopPane p){
            int i=p.Market.Index,j=p.Account=="A"?0:1;
            var core=p.Browser.CoreWebView2;core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
            core.WebResourceRequested+=delegate(object s,CoreWebView2WebResourceRequestedEventArgs e){
                Uri u=new Uri(e.Request.Uri);
                if(pauseJdDetail&&i==0&&j==0&&u.AbsoluteUri==Source(i)&&heldJdDetail==null)heldJdDetail=e.GetDeferral();
                if(i==1&&j==0&&p.Market.IsSearch(u)&&Uri.UnescapeDataString(u.Query).Contains("超时测试"))
                    delayedSearches.Add(e.GetDeferral());
                string inner="<a href='"+Source(i)+"' title='测试型号 X9 500ml'>测试型号 X9 500ml ¥"+(100+i*10+j)+"</a>";
                string wrong="<a href='"+Source(i).Replace("123456","654321")+"' title='测试型号 X9 750ml'>测试型号 X9 750ml ¥3</a>";
                string wholesale="<a href='"+Source(i).Replace("123456","777777")+"' title='测试型号 X9 500ml'>测试型号 X9 500ml ¥2 20件起批</a>";
                inner=j==0?wrong+wholesale+inner:wholesale+inner+wrong;
                if(u.AbsoluteUri==Source(i))inner="<h1>测试型号 X9</h1><script type='application/ld+json'>"+
                    "[{\"@type\":\"Product\",\"@id\":\"#recommend\",\"name\":\"相邻推荐商品\",\"gtin13\":\"4006381333931\"},"+
                    "{\"@type\":\"Product\",\"url\":\""+Source(i)+"\",\"name\":\"测试型号 X9\",\"gtin12\":\"036000291452\",\"mpn\":\"X9\"}]</script>";
                if(i==0&&(u.Query.Contains("browse_fixture")||(j==0&&jdDetailPrice>0&&u.AbsoluteUri==Source(i)))){
                    int amount=u.Query.Contains("browse_fixture")?7:jdDetailPrice;
                    inner="<h1>测试型号 X9 500ml</h1><strong>¥"+amount+"</strong><script type='application/ld+json'>"+
                        "{\"@type\":\"Product\",\"name\":\"测试型号 X9 500ml\",\"url\":\""+u.AbsoluteUri+"\","+
                        "\"offers\":{\"@type\":\"Offer\",\"priceCurrency\":\"CNY\",\"price\":"+amount+"}}</script>";
                }
                if(i==2&&u.AbsoluteUri==Source(i))inner="<h1>测试型号 X9 500ml</h1><script type='application/ld+json'>"+
                    "{\"@type\":\"Product\",\"name\":\"测试型号 X9 500ml\",\"url\":\""+Source(i)+"\",\"offers\":{\"@type\":\"Offer\",\"priceCurrency\":\"CNY\",\"price\":"+(120+j)+"}}</script>";
                if(i==2&&u.Query.ToLowerInvariant().Contains("m185")&&!u.Query.Contains("card_fixture")){
                    inner="<div><img width='100' height='100' alt='罗技 M185 无线鼠标' onclick=\"location.href='/goods.html?goods_id=300001'\"><span>罗技 M185 无线鼠标</span> ¥8</div>"+
                        "<div><img width='100' height='100' alt='罗技 M185 无线办公鼠标' onclick=\"location.href='/goods.html?goods_id=300002'\"><span>罗技 M185 无线办公鼠标</span> ¥9</div>";
                }
                if(i==2&&u.Query.Contains("goods_id=300001"))inner="<h1>罗技 M185 无线鼠标 黑色红边</h1><b>¥8</b>";
                if(i==2&&u.Query.Contains("goods_id=300002"))inner="<h1>罗技 M185 无线鼠标</h1><div data-sku-options>"+
                    "<span role='option' aria-selected='false' onclick=\"this.setAttribute('aria-selected','true')\">黑色灰边</span></div><strong data-sku-price>¥"+(41+j)+"</strong>";
                if(i==2&&p.Market.IsSearch(u)&&pddScenario!=""){
                    if(j==1)inner="<script>location.replace('/psnl_verification.html')</script>";
                    else if(pddScenario=="no-match")inner="<a href='/goods.html?goods_id=300003' title='罗技 M186 鼠标'>罗技 M186 鼠标 ¥1</a>";
                    else inner="<div role='button' onclick=\"history.pushState({},'',location.href);history.replaceState({},'',location.href+'&amp;list_id=test&amp;item_index=2');"+
                        (pddScenario=="manual"?"document.body.dataset.opened='yes'":"setTimeout(()=>location.href='/goods.html?goods_id=300004',50)")+"\"><img width='100' height='100' "+
                        "data-src='https://img.pddpic.com/m185.jpg' aria-label='罗技 M185'><span>商品图片</span></div>";
                    if(j==0&&pddScenario=="solo")inner="<a href='/goods.html?goods_id=300003' title='罗技 M186 鼠标'>"+
                        "<img width='100' height='100' data-src='https://img.pddpic.com/m186.jpg' alt='罗技 M186 鼠标'>"+
                        "<span>罗技 M186 鼠标</span> ¥1</a>"+inner;
                    if(j==0&&pddScenario=="title")inner="<div data-gid='300006'><img width='100' height='100' alt='M185无线办公鼠标使适用'><span>M185无线办公鼠标使适用</span> ¥3</div>"+
                        "<div data-gid='300005'><img width='100' height='100' alt='M185无线办公'><span>M185无线办公</span> ¥4</div>";
                    if((j==0&&pddScenario=="shell")||pddScenario=="mixed-shell")inner="<div data-gid='300007'><img width='100' height='100' alt='罗技 M185 鼠标 黑色灰边'><span>罗技 M185 鼠标 黑色灰边</span> ¥4</div>";
                }
                if(i==2&&u.Query.Contains("goods_id=300006"))inner="<main><h1>M185 无线鼠标 黑色灰边</h1><div class='SkePSPI2'>¥19</div></main>";
                if(i==2&&u.Query.Contains("goods_id=300005"))inner="<main><h1>罗技 M185 鼠标 黑色灰边</h1><div class='SkePSPI2'>¥47</div></main>";
                if(i==2&&u.Query.Contains("goods_id=300007"))inner="<main><h1>罗技 M185 鼠标 黑色灰边</h1><section class='sku-panel'></section><div class='SkePSPI2'>¥45</div></main>";
                if(i==2&&u.Query.Contains("goods_id=300010"))inner="<main><h1>罗技 M185 鼠标</h1><img width='100' height='100' alt='罗技 M185 黑色灰边'><section class='sku-panel'></section><div class='SkePSPI2'>¥41</div></main>";
                if(i==2&&u.Query.Contains("goods_id=300008"))inner="<main><h1>罗技 M185 鼠标 黑色灰边</h1><section data-sku-group><div role='option'>黑色红边</div><div role='option'>白色灰边</div></section><div class='SkePSPI2'>¥44</div></main>";
                if(i==2&&u.Query.Contains("goods_id=300007")&&pddScenario=="mixed-shell"){
                    inner="<main><h1>罗技 M185 鼠标</h1><section class='sku-panel'></section>"+
                        (j==0?"<div class='SkePSPI2'>¥45</div>":
                        "<section class='sku-panel'><div data-sku-group><button data-sku-id='white' aria-pressed='false'>白色灰边</button>"+
                        "<button data-sku-id='gray185' aria-pressed='false' onclick=\"this.setAttribute('aria-pressed','true');document.querySelector('output').textContent='¥48'\">标准款 灰边</button>"+
                        "<button data-sku-id='red' aria-pressed='false'>黑色红边</button></div><output data-sku-price></output></section>")+"</main>";
                }
                if(i==2&&u.Query.Contains("goods_id=300004")){
                    inner="<h1>罗技 M185 无线鼠标</h1><b class='SkePSPI2'>¥3 起</b>";
                    if(pddScenario=="solo")inner+="<button onclick=\"this.hidden=true;document.querySelector('section').hidden=false\">选择颜色</button>"+
                        "<section hidden data-sku-group><button aria-pressed='false' data-sku-id='gray185' "+
                        "onclick=\"this.setAttribute('aria-pressed','true');document.querySelector('output').textContent='¥46'\">黑色灰色边</button><output data-sku-price></output></section>";
                }
                if(i==2&&pddScenario=="manual"&&u.Query.Contains("goods_id=300009"))inner="<h1>罗技 M185 鼠标 黑色灰边</h1>"+
                    "<script type='application/ld+json'>{\"@type\":\"Product\",\"name\":\"罗技 M185 鼠标 黑色灰边\",\"offers\":{\"@type\":\"Offer\",\"priceCurrency\":\"CNY\",\"price\":10}}</script>";
                if(u.AbsoluteUri==p.Market.Login)inner=
                    "<button role='tab' onclick=\"this.hidden=true;document.querySelector('form').hidden=false\">短信 登录</button>"+
                    "<form hidden><input type='tel' placeholder='请输入手机号'><input type='tel' placeholder='请输入验证码'>"+
                    "<button type='button' onclick='document.body.dataset.clicked=Number(document.body.dataset.clicked||0)+1'>获取验证码</button>"+
                    "<button type='button' onclick='document.body.dataset.login=1'>登录</button></form>"+
                    "<input type='tel' placeholder='账号名/手机号/邮箱'>";
                if(i==2&&u.Query.Contains("card_fixture=1"))inner=
                    "<div><img width='100' height='100' data-src='https://img.pddpic.com/test-m185.jpg' alt='罗技 M185 鼠标 黑色灰边' onclick=\"location.href='"+Source(i)+"'\">"+
                    "<span>罗技 M185 鼠标 黑色灰边</span><span>¥ 42 .9</span></div>";
                string doc="<!doctype html><meta charset='utf-8'><title>本地交互测试</title><body data-fixture='yes'>"+inner+"</body>";
                e.Response=core.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(doc)),200,"OK","Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
            };
        }
        private static async Task Fixtures(CompareBoard b,string root){
            Check(Identity.Barcode("036000291452")==Identity.Barcode("0036000291452")&&Identity.Barcode("036000291452")!="","Valid GTIN-12/13 equivalence");
            Check(Identity.Barcode("036000291453")==""&&Identity.Barcode("00000000")=="","Invalid GTIN");
            var refId=new Identity{gtin="036000291452",model="X9"};
            Check(Identity.Compare(refId,"X9 500mL 黑色 单只装",new Identity{gtin="0036000291452",model="X9"},"X9 0.5L 黑色 单只装").StartsWith("条码一致"),"Equal quantity and GTIN");
            foreach(string variant in new[]{"X9 750mL","X9 500mL 白色","X9 500mL 2只装","X9 替换杯盖","X9 二手"})
                Check(Identity.Compare(refId,"X9 500mL 黑色 单只装",refId,variant).StartsWith("排除"),"Variant guard: "+variant);
            Check(Identity.Compare(refId,"X9",new Identity{gtin="4006381333931"},"X9").StartsWith("排除"),"Different valid GTIN");
            Check(Identity.Compare(refId,"X9 250mL×12",refId,"X9 250mL×6").StartsWith("排除"),"Bare multipack vs different pack");
            Check(Identity.Compare(new Identity{size="500ml / 30cm"},"",new Identity{size="500ml / 40cm"},"").StartsWith("排除"),"Dimensions with same volume");
            const string target="罗技（Logitech）M185 无线鼠标 黑色灰边";
            Check(Identity.AutoScore(null,target,"1件",null,"正品罗技 M185 无线办公鼠标 黑色灰色边")>0,"Same model and trim");
            foreach(string bad in new[]{"罗技 M185 鼠标 黑色红边","罗技 M185 / M186 鼠标 黑色灰边","罗技 M185S 鼠标 黑色灰边",
                "罗技 M185 鼠标 黑色灰边/红边","罗技 M185 鼠标 黑色灰边 2只装","罗技 M185 鼠标垫 黑色灰边","罗技 M185 无线鼠标"})
                Check(Identity.AutoScore(null,target,"1件",null,bad)==0,"Auto selection rejected "+bad);
            Check(!Store.SameDetail(Store.All[1],Source(1)+"&skuId=12",Source(1)+"&skuId=13"),"Variant resolution");
            Check(Identity.VariantAgrees(null,target,"1件","罗技【M185】无线鼠标 灰边")&&
                !Identity.VariantAgrees(null,target,"1件","罗技【M185】无线鼠标 红边"),"Selected SKU color");
            Check(!new Offer{Basis="已核对"}.Confirmed,"Old quote must be reconfirmed for terms");
            Console.WriteLine("PASS barcode check digit and normalization, colour/volume/pack/accessory/condition conflicts, historical quote gating");
            await b.ShowWorkspace(-1,0);await b.Work.PrepareAccount(1);
            for(int i=0;i<4;i++)for(int j=0;j<2;j++)Intercept(b.Work.Panes[i,j]);
            b.StartProduct("测试型号 X9","500ml");
            try{await Until(()=>b.Product.Prices.Cast<Offer>().All(x=>x!=null),22,"Missing platform quotations");}
            catch{foreach(var pane in b.Work.Panes){Console.WriteLine(pane.Market.Name+" "+pane.Account+" "+pane.CurrentAddress+" query="+pane.QueryVersion+" ready="+pane.DocumentReady);}throw;}
            for(int i=0;i<4;i++)for(int j=0;j<2;j++) Check(b.Product.Prices[i,j].Amount==100+i*10+j && b.Product.Prices[i,j].Basis==(i==2?"详情参考":"搜索参考"),"Wrong quotation");
            var persisted=Comparison.Last(root);
            for(int i=0;i<4;i++){
                Check(b.Product.MatchedLinks[i]==Source(i)&&persisted.MatchedLinks[i]==Source(i),"Shared listing was not saved");
                for(int j=0;j<2;j++)Check(b.Product.Prices[i,j].Link==Source(i),"Account quote belongs to different listing");
                await Until(()=>Store.SameDetail(Store.All[i],b.Work.Panes[i,0].CurrentAddress,Source(i))&&
                    Store.SameDetail(Store.All[i],b.Work.Panes[i,1].CurrentAddress,Source(i)),12,"Automatic detail navigation");
            }
            Console.WriteLine("PASS four shared auto-selected links across eight browser sessions, persisted selection, size/trim/model and minimum-order conflicts");
            var pdd=b.Work.Panes[2,0];
            await Load(pdd,pdd.Market.Search("M185")+"&card_fixture=1");
            var preview=b.Controls.Find("PickPreview0",true).Single().Parent;
            await Until(()=>preview.Controls.OfType<Label>().Any(label=>label.Text=="罗技 M185 鼠标 黑色灰边"),6,"Manual search did not refresh the suggestion card");
            var card=await pdd.Observe(target,new Identity(),"1件");
            Check(card.status=="待核候选"&&String.IsNullOrEmpty(card.amount)&&String.IsNullOrEmpty(card.url)&&await pdd.OpenResultCard(card),"Linkless PDD card must open without publishing its list price");
            await Until(()=>pdd.CurrentAddress==Source(2),5,"Open PDD product card");
            Console.WriteLine("PASS manual PDD search refreshes the suggestion card; linkless card opens with no provisional card price");
            Console.WriteLine("PASS one product, four platform rows, eight independent observed prices");
            b.Text="同屏比价 · 本地交互测试示例（商品和金额为模拟数据）";
            b.Work.Hide();await Task.Delay(450);
            ReviewShots.Capture(b,Path.Combine(root,"screens","06-八组报价-模拟数据.png"));
            await Devices(b,root);
            b.Draw();
            var pair=b.Controls.Find("Pair0",true).Single();
            Check(pair.Text=="¥100 / ¥101","Web sessions A and B shown together despite old device record");
            var savedB=b.Product.Prices[0,1];b.Product.Prices[0,1]=null;b.Draw();
            Check(pair.Text=="¥100 / —","Missing B must remain empty");
            b.Product.Prices[0,1]=savedB;b.Draw();
            Check(!Store.SameDetail(Store.All[1],Source(1)+"&skuId=3",Source(1)+"&skuId=4")&&
                Store.SameDetail(Store.All[1],Source(1)+"&spm=tracker",Source(1)),"Variant identity and tracking");
            Check(ReferencePrices.TaoLink(b.Product)==Source(1),"Build API input from agreed listing");
            var original=b.Product.Prices[1,1].Link;b.Product.Prices[1,1].Link=original+"0";
            Check(ReferencePrices.TaoLink(b.Product)=="","Two distinct search results must not produce an API reference");
            b.Product.Prices[1,1].Link=original;
            Check(!ReferencePrices.Parse(ReferencePrices.Catalog,Source(1),"{\"code\":0,\"data\":{\"price\":7,\"title\":\"X\",\"itemlink\":\"https://item.taobao.com/item.htm?id=999\"}}").Priced,"Catalog ID mismatch");
            Check(ReferencePrices.Parse(ReferencePrices.Catalog,Source(1),"{\"code\":0,\"data\":{\"price\":7,\"title\":\"X\",\"itemlink\":\""+Source(1)+"\"}}").Priced,"Free catalog price with matched ID");
            Check(!ReferencePrices.Parse(ReferencePrices.History,"6971196385162","{\"items\":[{\"product_code\":\"6926892575003\",\"type\":\"PRODUCT\",\"price\":7,\"currency\":\"CNY\"}]}").Priced,"No history from different GTIN");
            var oldXml=b.Product.Devices[0,0].ToXml(0,0);
            foreach(var reading in oldXml.Elements("reading"))reading.Attribute("channel").Remove();
            oldXml.Elements("reading").Last().SetAttributeValue("label","自定义终端");
            var oldGroup=DeviceCheck.Read(oldXml,Store.All[0]);
            Check(oldGroup.ChannelPrice(DevicePrice.Android)=="¥96"&&oldGroup.ChannelPrice(DevicePrice.Web)=="¥100"&&oldGroup.Prices.Last().Channel==DevicePrice.Other,"Legacy channel mapping");
            Console.WriteLine("PASS A/B slash pairs, missing web price, legacy compatibility and API identity checks");
            await BrowseIsolation(b,root);
            var a=b.Work.Panes[0,0];var other=b.Work.Panes[0,1];
            await Load(a,a.Market.Login);await Load(other,other.Market.Login);
            await a.Browser.CoreWebView2.ExecuteScriptAsync("document.cookie='fixture=A;path=/;max-age=3600';localStorage.setItem('s','left')");
            await other.Browser.CoreWebView2.ExecuteScriptAsync("document.cookie='fixture=B;path=/;max-age=3600';localStorage.setItem('s','right')");
            var phones=new Phones{A="13000000000",B="13100000000"};phones.Save(root);
            Check(Phones.Load(root).A==phones.A&&!File.ReadAllText(Path.Combine(root,"accounts.xml")).Contains(phones.A),"Phone storage");
            for(int i=0;i<4;i++){
                var p=b.Work.Panes[i,0];await Load(p,p.Market.Login);
                Check(await p.UsePhone(phones.A,false)=="filled","Fill phone at "+p.Market.Name);
                Check(await p.Browser.CoreWebView2.ExecuteScriptAsync("document.querySelectorAll('input')[1].value")== "\"\"","Code field modified");
                Check(await p.UsePhone(phones.A,true)=="clicked","SMS button at "+p.Market.Name);
                Check(await p.Browser.CoreWebView2.ExecuteScriptAsync("document.body.dataset.clicked")=="\"1\"","Wrong click count");
            }
            Check(await other.Browser.CoreWebView2.ExecuteScriptAsync("document.body.dataset.clicked||''")=="\"\"","SMS crossed accounts");
            var parsed=SmsLoginWindow.ParseCodes("100001 -\n100003 100004\n- 100006\n100007 100008");
            Check(parsed!=null&&parsed[1]==""&&parsed[4]==""&&parsed[7]=="100008"&&SmsLoginWindow.ParseCodes("123456 123456")==null,"Bulk input must preserve each slot");
            await Task.WhenAll(Enumerable.Range(0,8).Select(async k=>{
                var pane=b.Work.Panes[k/2,k%2];string phone=k%2==0?phones.A:phones.B;string otp=(100001+k).ToString();
                await Load(pane,pane.Market.Login);
                Check(await pane.UsePhone(phone,false)=="filled"&&await pane.UsePhone(phone,true)=="clicked","Parallel fixture request "+k);
                Check(await pane.ApplyLoginCode(k%2==0?phones.B:phones.A,otp)=="noMatchingForm","Wrong account accepted "+k);
                Check(await pane.ApplyLoginCode(phone,otp)=="submitted","Grouped code submission "+k);
                Check(await pane.Browser.CoreWebView2.ExecuteScriptAsync("document.querySelectorAll('input')[1].value")==ShopPane.Json.Serialize(otp)&&
                    await pane.Browser.CoreWebView2.ExecuteScriptAsync("document.body.dataset.login")=="\"1\"","Wrong code slot "+k);
            }));
            Console.WriteLine("PASS eight simultaneous local SMS flows, slot-preserving paste, matching-account code submission");
            foreach(int i in new[]{1,3}){
                var p=b.Work.Panes[i,0];
                await Load(p,i==1?"https://i.taobao.com/my_itaobao":"https://work.1688.com/");
                Check(await p.AccountCenterState()=="已进入账号中心，请核对登录状态","Portal redirect "+i);
                await p.Browser.CoreWebView2.ExecuteScriptAsync("document.body.innerText='退出登录'");
                Check(await p.AccountCenterState()=="已登录，账号中心提供退出入口","Signed-in portal "+i);
            }
            Console.WriteLine("PASS protected phone settings, four local login fixtures, literal single-button clicks; zero real SMS");
            Check(await other.Browser.CoreWebView2.ExecuteScriptAsync("document.cookie.includes('fixture=B')&&localStorage.s==='right'")=="true","Account isolation");
            b.Product.Prices[0,0].Basis="已核对";b.Product.Prices[0,0].TermsChecked=true;b.Product.Save();
            Console.WriteLine("PASS same-origin account isolation and persisted quote");
            var oldProduct=Comparison.Open(root,"测试型号 X9","");
            oldProduct.Prices[1,0]=new Offer{Amount=7,Name="历史商品",Link=Source(1),Basis="已核对",TermsChecked=true,Identity=new Identity{gtin="4006381333931"}};
            oldProduct.Devices[0,0]=b.Product.Devices[0,0];
            oldProduct.Save();b.StartProduct("测试型号 X9","");await b.LookupLink(new Uri(Source(0)));
            Check(b.AddressFor(0,0)==Source(0)&&b.AddressFor(0,1)==Source(0),"Both accounts must use identical detail URL");
            await Until(()=>b.Work.Panes[0,1].CurrentAddress==Source(0),10,"Peer did not open the selected detail");
            Check(b.Product.Reference.gtin=="036000291452","Reference GTIN came from a recommendation");
            Check(!b.Product.Prices.Cast<Offer>().Any(q=>q!=null&&q.Confirmed),"Previous reviewed quote attached to another reference");
            Check(b.Product.Devices.Cast<DeviceCheck>().All(g=>g==null),"Device group attached to changed product");
            b.Product.Prices[0,0]=new Offer{Name="X9",Link=Source(0),Amount=33,Basis="已核对",TermsChecked=true};b.Product.Save();
            ((TextBox)b.Controls.Find("ProductSpec",true).Single()).Text="2件";
            await b.LookupLink(new Uri(Source(0)));
            Check(b.Product.Spec=="2件"&&!b.Product.Prices.Cast<Offer>().Any(q=>q!=null&&q.Confirmed),"Changed purchasing quantity reused an old reviewed price");
            b.StartProduct(target,"1件");
            Check(Identity.SearchText(null,target,"1件",true)=="罗技 m185 鼠标","PDD query length");
            Check(Identity.AutoScore(null,target,"1件",null,"罗技 M185 无线鼠标",true)>0&&
                Identity.AutoScore(null,target,"1件",null,"罗技 M185 无线鼠标")==0,"Missing color is provisional only");
            try{await Until(()=>b.Product.Prices[2,0]!=null&&b.Product.Prices[2,1]!=null,35,"No verified PDD detail prices");}
            catch{Console.WriteLine(String.Join(", ",b.Controls.Find("Pair2",true).Single().Parent.Controls.Cast<Control>().Select(c=>c.Text)));throw;}
            for(int j=0;j<2;j++)Check(b.Product.Prices[2,j].Amount==41+j&&b.Product.Prices[2,j].Basis=="详情参考"&&
                b.Product.Prices[2,j].Link.EndsWith("goods_id=300002"),"Different SKU or search price leaked");
            Console.WriteLine("PASS PDD incomplete search card, reject first red trim, select exact gray trim, two independently verified detail prices");
            Check(Comparison.Last(root).PddVariant=="option:黑色灰边","Persist checked PDD variant");
            var pddRow=b.Controls.Find("Pair2",true).Single().Parent;
            var reason=pddRow.Controls.Find("QuoteStatus2",true).Single();
            pddScenario="solo";b.StartProduct(target+" 独立验收","1件");
            await Until(()=>b.Product.Prices[2,0]!=null&&reason.Text.Contains("B  需平台验证"),28,"A must finish even if B is challenged");
            var solo=Comparison.Last(root);
            Check(reason.AccessibleDescription.Contains("读取 2 张商品卡")&&reason.AccessibleDescription.Contains("罗技 M186 鼠标（0 分）")&&
                reason.AccessibleDescription.Contains("罗技 M185（"),"Weak anchor and linkless candidate must both survive the merge; duplicate anchor must count once");
            Check(solo.Prices[2,0].Amount==46&&solo.Prices[2,1]==null&&solo.MatchedLinks[2].EndsWith("goods_id=300004")&&
                solo.PddVariant=="option:gray185"&&Store.IsPddChallenge(b.Work.Panes[2,1].CurrentAddress),"A/B crossed on challenge or SKU");
            var blocked=b.Work.Panes[2,1];ulong challengeDocument=blocked.DocumentId;
            b.SearchAgain(1,2);await Task.Delay(400);
            Check(blocked.DocumentId==challengeDocument&&Store.IsPddChallenge(blocked.CurrentAddress)&&
                b.Product.Prices[2,1]==null,"Retry refreshed the official challenge");
            Console.WriteLine("PASS zero-score M186 anchor counted once, linkless M185 selected, gray SKU saved at 46 for A; B verification survives retry with no offer");
            await PddTitleChecks(b,root);
            pddScenario="missing-sku";b.StartProduct(target+" 缺规格验收","1件");
            await Until(()=>reason.Text.Contains("详情未能确认同款规格或读到单价")&&reason.AccessibleDescription.Contains("已尝试 1 张")&&
                b.Work.Panes[2,0].Market.IsSearch(new Uri(b.Work.Panes[2,0].CurrentAddress)),35,"Missing gray price did not end with a reason after returning to search");
            Check(b.Product.Prices[2,0]==null&&b.Product.MatchedLinks[2]==null,"Unscoped displayed price became an offer");
            pddScenario="no-match";b.StartProduct(target+" 候选诊断","1件");
            await Until(()=>reason.Text.Contains("尚无可核实的同款")&&reason.Text.Contains("B  需平台验证")&&
                reason.AccessibleDescription.Contains("罗技 M186 鼠标（0 分）"),26,"Missing candidate scores or account-specific terminal states");
            Check(b.Product.Prices[2,0]==null&&b.Product.Prices[2,1]==null,"Rejected card produced a price");
            pddScenario="manual";b.StartProduct(target+" 浏览中断验收","1件");
            var manualPane=b.Work.Panes[2,0];
            await Until(()=>manualPane.CurrentAddress.Contains("item_index=2")&&reason.Text.Contains("正在核对"),12,"No pending linkless card");
            await Load(manualPane,"https://mobile.yangkeduo.com/goods.html?goods_id=300009");
            Check((await manualPane.Observe("")).amount=="10","Manual detail fixture must expose a readable price");
            await Task.Delay(600);
            Check(b.Product.Prices[2,0]==null&&b.Product.MatchedLinks[2]==null,"Manual detail inherited an automatic card attempt");
            pddScenario="";
            Console.WriteLine("PASS missing gray price and zero-score cards show separate terminal reasons, scores and empty offers");
            var taoRow=b.Controls.Find("Pair1",true).Single().Parent;
            b.StartProduct("超时测试 T8","");
            try{
                await Until(()=>delayedSearches.Count>0&&taoRow.Controls.Cast<Control>().Any(c=>c.Text.Contains("A 读取超时")),26,"Taobao A remained stuck");
                Console.WriteLine("PASS Taobao A pending navigation reaches visible timeout");
            }finally{foreach(var held in delayedSearches)held.Complete();delayedSearches.Clear();}
            Comparison.Open(root,"测试型号 X9","500ml");
            Console.WriteLine("PASS pasted link selects matching detail product, ignores adjacent JSON-LD, invalidates old confirmed price");
        }


        // B soft-finished on an empty shell, then the same goods DOM shows a clear price — must write B.
        private static async Task PddBDomPriceMustWrite(CompareBoard board,string root){
            const string target="得力 笔记本 A5";
            const string goods="https://mobile.yangkeduo.com/goods.html?goods_id=300022";
            const string pageTitle="得力 笔记本 A5 简约";
            string html="<body data-fixture='yes'><main><h1>"+pageTitle+"</h1>"+
                "<script type='application/ld+json'>{\"@type\":\"Product\",\"name\":\""+pageTitle+"\","+
                "\"offers\":{\"@type\":\"Offer\",\"priceCurrency\":\"CNY\",\"price\":16}}</script>"+
                "<div class='SkePSPI2'>¥16</div></main></body>";
            var a=board.Work.Panes[2,0];var peer=board.Work.Panes[2,1];
            foreach(var pane in new[]{a,peer}){
                var core=pane.Browser.CoreWebView2;
                core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
                core.WebResourceRequested+=(s,e)=>{
                    var u=new Uri(e.Request.Uri);
                    if(!Store.IsProduct(u)||u.AbsoluteUri.IndexOf("goods_id=300022",StringComparison.Ordinal)<0)return;
                    var body=new MemoryStream(Encoding.UTF8.GetBytes(html));
                    e.Response=core.Environment.CreateWebResourceResponse(body,200,"OK",
                        "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
                };
            }
            board.Product=new Comparison(root,target,"1件"){AutoTitle=target};
            board.Product.MatchedLinks[2]=goods;board.Product.MatchedTitles[2]=pageTitle;board.Product.PddVariant="title:single";
            board.Product.Prices[2,0]=new Offer{Amount=16,Name=pageTitle,Link=goods,Basis="详情单价（配色待核）",At=Comparison.Now(),Identity=new Identity(),MatchNote="自动选中 · 配色待核",SeenThisRun=true};
            board.Product.Prices[2,1]=null;board.Product.Save();
            await Load(peer,goods+"&dom=1");
            var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            var scans=typeof(CompareBoard).GetField("pddScans",flags).GetValue(board);
            object scanB=((System.Array)scans).GetValue(1);
            var t=scanB.GetType();
            int version=(int)typeof(CompareBoard).GetField("lookupVersion",flags).GetValue(board);
            t.GetField("Finished",flags).SetValue(scanB,true);
            t.GetField("AutoOpens",flags).SetValue(scanB,0);
            t.GetField("Version",flags).SetValue(scanB,version);
            t.GetField("FinishedAddress",flags).SetValue(scanB,null);
            t.GetField("FinishedDocument",flags).SetValue(scanB,0UL);
            var soft=t.GetField("SoftRetry",flags); if(soft!=null)soft.SetValue(scanB,0);
            var status=(string[,])typeof(CompareBoard).GetField("status",flags).GetValue(board);
            status[2,1]="详情未能确认同款规格或读到单价";
            peer.UseCurrentDocument(-1);
            typeof(CompareBoard).GetMethod("AlignPddPeer",flags).Invoke(board,new object[]{1,peer,goods,version});
            await Until(()=>board.Product.Prices[2,1]!=null&&board.Product.Prices[2,1].Amount==16,20,
                "B DOM clear price was not written after soft-finish re-read");
            Check(board.Product.Prices[2,0].Amount==16,"A price disturbed while writing B DOM price");
            Console.WriteLine("PASS B DOM clear price must write after empty-page soft-finish");
        }
        private static async Task PddSoftPeerPriceCheck(CompareBoard board,string root){
            // Product-agnostic AlignPddPeer recovery: M185-shaped title AND a non-M185 SKU.
            await SoftPeerRecover(board,root,
                "罗技 M185 鼠标 黑色灰边","罗技 M185 无线鼠标 商务办公",
                "https://mobile.yangkeduo.com/goods.html?goods_id=300020",49,52);
            await SoftPeerRecover(board,root,
                "得力 订书机 省力型","得力 订书机 省力型 办公用品",
                "https://mobile.yangkeduo.com/goods.html?goods_id=300021",28,31);
            Console.WriteLine("PASS soft-peer recovery works for M185-shaped and non-M185 (stapler) listings");
            await PddBDomPriceMustWrite(board,root);
            await PddTaggedDetail(board,root);
            await PddPlainStapler(board,root);
        }
        private static async Task PddPlainStapler(CompareBoard board,string root){
            const string name="得力 订书机 省力型",title="得力旋转型订书机TA304省力办公商务礼品大号";
            const string link="https://mobile.yangkeduo.com/goods.html?goods_id=300023";
            board.Product=new Comparison(root,name,"1件"){PddVariant="title:single"};
            board.Product.MatchedLinks[2]=link;board.Product.MatchedTitles[2]=title;
            foreach(int account in new[]{1,0}){
                var pane=board.Work.Panes[2,account];var core=pane.Browser.CoreWebView2;
                string price=account==1?"12.31":"13.24";
                string entry=link+"&refer_page_name=search_result&_oak_query=fixture"+account;
                string html="<body data-fixture='yes'><div><div class='SkePSPI2'>¥<br>"+price+"<br>快要抢光</div></div>"+
                    "<div class='Vrv3bF_E'><span class='enable-select'>"+title+"</span></div>";
                core.WebResourceRequested+=(s,e)=>{
                    if(e.ResourceContext==CoreWebView2WebResourceContext.Document&&e.Request.Uri==entry)
                        e.Response=core.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(html)),200,"OK","Content-Type: text/html; charset=utf-8");
                };
                await Load(pane,entry);
                Check(board.AddressFor(2,account)==entry&&board.AddressFor(2,1-account)!=entry,"Search context was lost or shared with the other account");
                board.SearchAgain(account,2);
                await Until(()=>board.Product.Prices[2,account]!=null,12,"Ordinary TA304 price was not written for "+pane.Account);
            }
            var saved=Comparison.Open(root,name,"1件");
            Check(saved.Prices[2,1].Amount==12.31m&&saved.Prices[2,0].Amount==13.24m&&
                saved.Prices[2,1].Basis=="详情单价"&&saved.Prices[2,0].Link==link&&saved.Prices[2,1].Link==link,
                "TA304 accounts, stored price basis or listing mismatch");
            var b=board.Work.Panes[2,1];
            foreach(string field in new[]{"券后¥12.31","¥12.31 起","¥12.31 / ¥15.90"}){
                await b.Browser.CoreWebView2.ExecuteScriptAsync("document.querySelector('.SkePSPI2').textContent='"+field+"'");
                var observed=await b.Observe(name,null,"1件",link,null,new System.Collections.Generic.HashSet<string>());
                Check(String.IsNullOrEmpty(observed.amount),"TA304 conditional or ambiguous price accepted: "+field);
            }
            await b.Browser.CoreWebView2.ExecuteScriptAsync("document.querySelector('.SkePSPI2').textContent='¥12.31';document.body.insertAdjacentHTML('beforeend',\"<section data-sku-group><button role='option'>单只</button><button role='option'>套装</button></section>\")");
            var variants=await b.Observe(name,null,"1件",link,null,new System.Collections.Generic.HashSet<string>());
            Check(String.IsNullOrEmpty(variants.amount),"An unselected stapler package was priced");
            await b.Browser.CoreWebView2.ExecuteScriptAsync("document.body.innerHTML='<h1>得力 TA304 订书机</h1><p>前往APP查看价格</p><aside><div class=SkePSPI2>¥12.31</div></aside>'");
            var appOnly=await b.Observe(name,null,"1件",link,null,new System.Collections.Generic.HashSet<string>());
            Check(appOnly.status=="网页提示到 App 查看价格"&&String.IsNullOrEmpty(appOnly.amount),"App-only page reported a recommended price");
            Console.WriteLine("PASS B-first TA304 ordinary detail, independent disk prices; coupon, range and unselected packages rejected");
        }
        private static async Task PddTaggedDetail(CompareBoard board,string root){
            const string goods="https://mobile.yangkeduo.com/goods.html?goods_id=300022";
            const string title="罗技 M185 鼠标 黑色灰边";
            var b=board.Work.Panes[2,1];var core=b.Browser.CoreWebView2;
            int loads=0;
            bool soldOut=false;
            core.WebResourceRequested+=(s,e)=>{
                if(e.ResourceContext!=CoreWebView2WebResourceContext.Document||e.Request.Uri!=goods)return;
                loads++;
                const string html="<body data-fixture='yes'><main><section></section><div class='Vrv3bF_E'><span class='enable-select'>【罗技】M185无线鼠标USB商务办公</span></div></main></body>";
                const string unavailable="<body><main>\uE7BE<br>商品已售罄，推荐以下相似商品<br><article><h1>罗技 M185 鼠标 黑色灰边</h1><div class='SkePSPI2'>¥39</div></article></main></body>";
                e.Response=core.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(soldOut?unavailable:html)),200,"OK","Content-Type: text/html; charset=utf-8");
            };
            foreach(string change in new[]{"&uin=fixture","&uin=fixture&sku_id=other"}){
                board.Product=new Comparison(root,title,"1件"){AutoTitle=title,PddVariant="title:single"};
                board.Product.MatchedLinks[2]=goods;board.Product.Save();
                int before=loads;board.SearchAgain(1,2);
                await Until(()=>loads>before&&b.DocumentReady&&b.CurrentAddress==goods&&b.QueryVersion>=0,10,"Tagged PDD detail did not start");
                ulong document=b.DocumentId;
                await core.ExecuteScriptAsync("history.replaceState(null,'',location.href+'"+change+"');");
                await Until(()=>b.CurrentAddress==goods+change,5,"Missing history update");
                await core.ExecuteScriptAsync("document.querySelector('section').innerHTML='<div class=SkePSPI2>¥<br>49<br>最后13件<br>6人想拼</div>'");
                if(change.Contains("sku_id")){
                    await Until(()=>b.QueryVersion<0,4,"New SKU kept the old query");
                    Check(Comparison.Open(root,title,"1件").Prices[2,1]==null,"A changed SKU wrote a price");
                }else{
                    await Until(()=>board.Product.Prices[2,1]!=null,8,"PDD session tag cancelled the reader before its price rendered");
                    var saved=Comparison.Open(root,title,"1件").Prices[2,1];
                    Check(saved.Amount==49&&saved.Basis=="详情单价（配色待核）"&&saved.Link==goods,"Tagged price was not saved with its own evidence");
                }
                Check(b.DocumentId==document&&loads==before+1,"Session update navigated the detail again");
            }
            soldOut=true;board.SearchAgain(1,2);
            var reason=board.Controls.Find("QuoteStatus2",true).Single();
            await Until(()=>reason.Text.Contains("B  商品已售罄")&&b.QueryVersion<0,8,"Sold-out detail did not stop with an availability reason");
            Check(Comparison.Open(root,title,"1件").Prices[2,1]==null,"A recommended offer was attributed to sold-out goods");
            Console.WriteLine("PASS PDD session-tag update followed by a late price; SKU change cancels the query; sold-out recommendations cannot write a price");
        }
        private static async Task SoftPeerRecover(CompareBoard board,string root,string target,string pageTitle,string goods,decimal priceA,decimal priceB){
            string html="<body data-fixture='yes'><main><h1>"+pageTitle+"</h1>"+
                "<script type='application/ld+json'>{\"@type\":\"Product\",\"name\":\""+pageTitle+"\","+
                "\"offers\":{\"@type\":\"Offer\",\"priceCurrency\":\"CNY\",\"price\":PRICE}}</script>"+
                "<div class='SkePSPI2'>¥PRICE</div></main></body>";
            var a=board.Work.Panes[2,0];var peer=board.Work.Panes[2,1];
            // Fresh handlers per goods id; previous title-check may leave B halted.
            foreach(var pane in new[]{a,peer}){
                var core=pane.Browser.CoreWebView2;
                string accountHtml=html.Replace("PRICE",pane==peer?priceB.ToString(System.Globalization.CultureInfo.InvariantCulture):priceA.ToString(System.Globalization.CultureInfo.InvariantCulture));
                core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
                core.WebResourceRequested+=(s,e)=>{
                    var u=new Uri(e.Request.Uri);
                    if(!Store.IsProduct(u)||!Store.SameDetail(pane.Market,u.AbsoluteUri,goods))return;
                    var body=new MemoryStream(Encoding.UTF8.GetBytes(accountHtml));
                    e.Response=core.Environment.CreateWebResourceResponse(body,200,"OK",
                        "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
                };
            }
            board.Product=new Comparison(root,target,"1件"){AutoTitle=target};
            string loadUrl=goods+"&soft=1";
            await Load(peer,loadUrl);
            board.Product.MatchedLinks[2]=goods;
            board.Product.MatchedTitles[2]=pageTitle;
            board.Product.PddVariant="title:single";
            board.SearchAgain(0,2);
            await Until(()=>board.Product.Prices[2,0]!=null&&board.Product.Prices[2,0].Amount==priceA,20,
                "A did not read its own detail price for "+target);
            var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            var scans=typeof(CompareBoard).GetField("pddScans",flags).GetValue(board);
            object scanB=((System.Array)scans).GetValue(1);
            var t=scanB.GetType();
            // Each product gets its own stopped scan, including its in-place retry allowance.
            scanB=Activator.CreateInstance(t,true);
            ((Array)scans).SetValue(scanB,1);
            int version=(int)typeof(CompareBoard).GetField("lookupVersion",flags).GetValue(board);
            t.GetField("Finished",flags).SetValue(scanB,true);
            t.GetField("AutoOpens",flags).SetValue(scanB,3);
            t.GetField("Version",flags).SetValue(scanB,version);
            t.GetField("FinishedAddress",flags).SetValue(scanB,null);
            t.GetField("FinishedDocument",flags).SetValue(scanB,0UL);
            var soft=t.GetField("SoftRetry",flags); if(soft!=null)soft.SetValue(scanB,0);
            var status=(string[,])typeof(CompareBoard).GetField("status",flags).GetValue(board);
            status[2,1]="详情未能确认同款规格或读到单价";
            peer.UseCurrentDocument(-1);
            ulong document=peer.DocumentId;
            var align=typeof(CompareBoard).GetMethod("AlignPddPeer",flags);
            string variant=board.Product.PddVariant;
            // First refuse a priced, explicitly different SKU on this very document.
            // A rematch may already have pulled B's price; clear it so AlignPddPeer still evaluates.
            board.Product.Prices[2,1]=null;
            board.Product.PddVariant="option:previous-sku";board.Product.Save();
            await peer.Browser.CoreWebView2.ExecuteScriptAsync("document.querySelector('main').insertAdjacentHTML('beforeend',\"<section data-sku-group><button role='option' aria-selected='true' data-sku-id='other-sku'>黑色灰边 ¥"+priceB.ToString(System.Globalization.CultureInfo.InvariantCulture)+"</button></section>\")");
            align.Invoke(board,new object[]{1,peer,goods,version});
            await Until(()=>status[2,1]=="此账号详情规格不符",8,"Different selected SKU did not reach the mismatch status");
            var saved=Comparison.Open(root,target,"1件");
            Check((bool)t.GetField("Finished",flags).GetValue(scanB)&&(string)t.GetField("FinishedAddress",flags).GetValue(scanB)==peer.CurrentAddress&&
                (ulong)t.GetField("FinishedDocument",flags).GetValue(scanB)==document&&peer.DocumentId==document&&peer.QueryVersion<0&&
                saved.Prices[2,1]==null&&saved.Prices[2,0].Amount==priceA,"Refused B amount did not finish on its document or changed a saved price");
            await peer.Browser.CoreWebView2.ExecuteScriptAsync("document.querySelector('[data-sku-group]').remove()");
            board.Product.PddVariant=variant;board.Product.Save();
            t.GetField("FinishedAddress",flags).SetValue(scanB,null);
            t.GetField("FinishedDocument",flags).SetValue(scanB,0UL);
            align.Invoke(board,new object[]{1,peer,goods,version});
            await Until(()=>board.Product.Prices[2,1]!=null&&board.Product.Prices[2,1].Amount==priceB,20,
                "AlignPddPeer did not recover B price for "+target);
            saved=Comparison.Open(root,target,"1件");
            Check(saved.Prices[2,0].Amount==priceA&&saved.Prices[2,1].Amount==priceB&&
                saved.Prices[2,0].Link==goods&&saved.Prices[2,1].Link==goods&&peer.DocumentId==document&&
                (int)t.GetField("AutoOpens",flags).GetValue(scanB)==3,"Independent prices, saved links or navigation budget changed for "+target);
            Console.WriteLine("PASS soft-peer "+target+" A="+priceA+" B="+priceB);
        }
        private static async Task PddTitleChecks(CompareBoard board,string root){
            const string target="罗技 M185 鼠标 黑色灰边";
            const string detail="https://mobile.yangkeduo.com/goods.html?goods_id=300005";
            const string unbranded="https://mobile.yangkeduo.com/goods.html?goods_id=300006";
            pddScenario="title";
            var pane=board.Work.Panes[2,0];
            await Load(pane,pane.Market.Search("罗技 M185 鼠标")+"&fixture=gid");
            var card=await pane.Observe(target,null,"1件");
            Check(card.status=="待核候选"&&card.url==unbranded&&String.IsNullOrEmpty(card.amount)&&
                card.cardSummary.Contains("M185无线办公鼠标使适用（25 分）")&&card.cardSummary.Contains("M185无线办公（20 分）"),"Truncated cards must have provisional scores, valid links and no list quote");
            var second=await pane.Observe(target,null,"1件",null,null,new System.Collections.Generic.HashSet<string>{unbranded});
            Check(second.status=="待核候选"&&second.url==detail&&String.IsNullOrEmpty(second.amount),"Remaining 20-point card must be eligible for detail checking only");
            Check(Identity.AutoScore(null,target,"1件",null,"罗技 M185 无线鼠标",true)==40&&
                Identity.AutoScore(null,target,"1件",null,"罗技 M185 无线办公",true)==30,"Branded candidates must retain priority");
            foreach(string conflict in new[]{"M185/M186 无线鼠标","M185 无线接收器","M185 鼠标 黑色红边"})
                Check(Identity.AutoScore(null,target,"1件",null,conflict,true)==0,"Conflicting truncated card: "+conflict);
            await Load(pane,detail);
            var tried=new System.Collections.Generic.HashSet<string>{detail};
            var quote=await pane.Observe(target,null,"1件",null,null,tried);
            Console.WriteLine("TITLE observed="+quote.status+" amount="+quote.amount+" proof="+quote.skuProof);
            Check(quote.amount=="47"&&quote.skuProof=="title:黑色灰边","Visible gray product title and one current product price did not yield a quote");
            var manual=await pane.Observe(target,null,"1件");
            Check(String.IsNullOrEmpty(manual.amount)&&manual.status!="等待网页","Title fallback ran outside a SKU query");
            await pane.Browser.CoreWebView2.ExecuteScriptAsync("document.querySelector('.SkePSPI2').removeAttribute('class')");
            quote=await pane.Observe(target,null,"1件",null,null,tried);
            Check(quote.amount=="47"&&quote.skuProof=="title:黑色灰边","Single price next to the product title depended on a CSS class");
            await pane.Browser.CoreWebView2.ExecuteScriptAsync("document.querySelector('main').insertAdjacentHTML('beforeend',\"<section data-sku-group><button role='option' aria-selected='false'>标准款</button></section>\")");
            quote=await pane.Observe(target,null,"1件",null,null,tried);
            Check(quote.amount=="47"&&quote.skuProof=="title:黑色灰边","Unselected non-colour option blocked a title with the target colour");
            await pane.Browser.CoreWebView2.ExecuteScriptAsync("document.querySelector('h1').innerText='罗技 M185 鼠标'");
            quote=await pane.Observe(target,null,"1件",null,null,tried);
            Check(quote.amount=="47"&&quote.skuProof=="title:single"&&quote.status=="详情单价（配色待核）","Unselected non-colour option supplied unobserved colour evidence");
            foreach(string html in new[]{
                "<div class='SkePSPI2'>券后 <span>¥18</span></div>",
                "<div><span>拼单价</span><strong class='SkePSPI2'>¥18</strong></div>",
                "<div class='SkePSPI2'><span>¥29</span> 起</div>",
                "<aside>相似商品 <b class='SkePSPI2'>¥7</b></aside>",
                "<div class='SkePSPI2'>¥47</div><div class='SkePSPI2'>¥57</div>",
                "<section class='sku-panel'><button data-sku-id='gray' disabled>灰边</button></section><b class='SkePSPI2'>¥18</b>",
                "<section class='sku-panel'><button data-sku-id='white' aria-pressed='false'>白色灰边</button></section><b class='SkePSPI2'>¥18</b>",
                "<div data-selected-sku>黑色红边</div><b class='SkePSPI2'>¥18</b>",
                "<button>选择颜色</button><b class='SkePSPI2'>¥18</b>",
                "<script type='application/ld+json'>{\"@type\":\"Product\",\"name\":\""+target+"\",\"offers\":{\"@type\":\"AggregateOffer\",\"lowPrice\":18,\"highPrice\":70,\"priceCurrency\":\"CNY\"}}</script><b class='SkePSPI2'>¥18</b>"
            }){
                string markup="<h1>"+target+"</h1>"+html;
                await pane.Browser.CoreWebView2.ExecuteScriptAsync("document.querySelector('main').innerHTML="+new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(markup));
                quote=await pane.Observe(target,null,"1件",null,null,tried);
                Check(String.IsNullOrEmpty(quote.amount)&&quote.status!="等待网页","Ambiguous detail returned "+quote.status+" "+quote.amount+" for "+html);
            }
            var b=board.Work.Panes[2,1];
            await Load(b,b.Market.Home+"?fixture=title");
            board.Product=new Comparison(root,target,"1件"){AutoTitle=target};
            board.SearchAgain(1,2);
            await Until(()=>Store.IsPddChallenge(b.CurrentAddress)&&b.DocumentReady&&b.QueryVersion<0,12,"B challenge did not settle");
            ulong before=b.DocumentId;
            var searches=new System.Collections.Generic.List<string>();
            EventHandler<CoreWebView2NavigationStartingEventArgs> watch=(sender,e)=>{
                var url=new Uri(e.Uri);
                if(pane.Market.IsSearch(url))searches.Add(url.AbsoluteUri);
            };
            pane.Browser.CoreWebView2.NavigationStarting+=watch;
            board.SearchAgain(0,2);
            await Until(()=>pane.CurrentAddress==unbranded&&pane.DocumentReady,10,"First brandless candidate did not open");
            var firstQuote=await pane.Observe(target,null,"1件",null,null,new System.Collections.Generic.HashSet<string>{unbranded});
            Check(firstQuote.amount=="19"&&board.Product.Prices[2,0]==null&&board.Product.MatchedLinks[2]==null,"A visible variant price on an unbranded detail became a match");
            await Until(()=>board.Product.Prices[2,0]!=null,15,"A failed to record the title-matched quote");
            pane.Browser.CoreWebView2.NavigationStarting-=watch;
            string firstSearch=Identity.SearchText(null,target,"1件",true);
            Check(searches.SequenceEqual(new[]{pane.Market.Search(firstSearch),pane.Market.Search(firstSearch+" 灰边")}),"A missing colour must refine the existing return to search without an extra navigation");
            var saved=Comparison.Open(root,target,"1件");
            Check(saved.MatchedLinks[2]==detail&&saved.PddVariant=="title:黑色灰边"&&saved.Prices[2,0].Amount==47&&saved.Prices[2,1]==null&&b.DocumentId==before,"Title-matched price or challenged peer changed on persistence");
            await PddSoftPeerPriceCheck(board,root);
            pddScenario="shell";
            await Load(pane,"https://mobile.yangkeduo.com/goods.html?goods_id=300007");
            var shellTried=new System.Collections.Generic.HashSet<string>{"https://mobile.yangkeduo.com/goods.html?goods_id=300007"};
            var shellQuote=await pane.Observe(target,null,"1件",null,null,shellTried);
            Check(shellQuote.amount=="45"&&shellQuote.skuProof=="title:黑色灰边","Empty sku shell blocked title-coloured price");
            await Load(pane,"https://mobile.yangkeduo.com/goods.html?goods_id=300010");
            var altTried=new System.Collections.Generic.HashSet<string>{"https://mobile.yangkeduo.com/goods.html?goods_id=300010"};
            var altQuote=await pane.Observe(target,null,"1件",null,null,altTried);
            Check(altQuote.amount=="41"&&altQuote.skuProof=="title:黑色灰边","Main image alt with gray edge did not confirm the colour");
            await pane.Browser.CoreWebView2.ExecuteScriptAsync("const rec=document.createElement('aside');document.querySelector('main').append(rec);rec.append(document.querySelector('img'))");
            altQuote=await pane.Observe(target,null,"1件",null,null,altTried);
            Check(altQuote.amount=="41"&&altQuote.skuProof=="title:single","A recommended product image supplied colour evidence for the current product");
            await pane.Browser.CoreWebView2.ExecuteScriptAsync("const data=document.createElement('script');data.type='application/ld+json';data.textContent=JSON.stringify({'@type':'Product',name:'罗技 M185 鼠标',offers:{'@type':'Offer',priceCurrency:'CNY',price:41}});document.head.append(data)");
            altQuote=await pane.Observe(target,null,"1件",null,null,altTried);
            Check(altQuote.amount=="41"&&altQuote.skuProof=="title:single","A recommended image confirmed the colour of a structured offer");
            await pane.Browser.CoreWebView2.ExecuteScriptAsync("const other=document.createElement('article');other.className='mainPic';document.querySelector('main').append(other);other.append(document.querySelector('img'))");
            altQuote=await pane.Observe(target,null,"1件",null,null,altTried);
            Check(altQuote.skuProof=="title:single","Another product's nested main image confirmed the current offer");
            await pane.Browser.CoreWebView2.ExecuteScriptAsync("document.querySelector('h1').after(document.querySelector('img'))");
            var otherColour=await pane.Observe("罗技 M185 鼠标 黑色红边",null,"1件",null,null,altTried);
            Check(String.IsNullOrEmpty(otherColour.amount),"A gray-edge product image confirmed a red-edge offer");
            await Load(pane,"https://mobile.yangkeduo.com/goods.html?goods_id=300008");
            var chipTried=new System.Collections.Generic.HashSet<string>{"https://mobile.yangkeduo.com/goods.html?goods_id=300008"};
            var chipQuote=await pane.Observe(target,null,"1件",null,null,chipTried);
            Check(String.IsNullOrEmpty(chipQuote.amount),"Title overrode the actual red-edge and white/gray-edge options");
            await Load(pane,"https://mobile.yangkeduo.com/goods.html?goods_id=300007");
            await pane.Browser.CoreWebView2.ExecuteScriptAsync("document.querySelector('h1').innerText='罗技 M185 鼠标 灰边'");
            shellQuote=await pane.Observe(target,null,"1件",null,null,shellTried);
            Check(shellQuote.amount=="45"&&shellQuote.skuProof=="title:黑色灰边","Abbreviated trim in a product title was missed");
            await pane.Browser.CoreWebView2.ExecuteScriptAsync("document.querySelector('h1').innerText='罗技 M185 鼠标 白色灰边'");
            shellQuote=await pane.Observe(target,null,"1件",null,null,shellTried);
            Check(String.IsNullOrEmpty(shellQuote.amount),"A conflicting primary colour with the same trim was accepted");
            const string splitLayout="<div><div class='SkePSPI2'>¥36</div></div>"+
                "<div><span class='Vrv3bF_E'><span class='enable-select'>罗技 M185 鼠标</span></span></div>"+
                "<section class='sku-panel'><span class='selectedSku'>已选：</span></section>";
            var json=new System.Web.Script.Serialization.JavaScriptSerializer();
            await pane.Browser.CoreWebView2.ExecuteScriptAsync("document.body.innerHTML="+json.Serialize(splitLayout));
            shellQuote=await pane.Observe(target,null,"1件",null,null,shellTried);
            Check(shellQuote.amount=="36"&&shellQuote.skuProof=="title:single"&&String.IsNullOrEmpty(shellQuote.variant),"Separated PDD title and price panels or empty selected marker lost a single price");
            await pane.Browser.CoreWebView2.ExecuteScriptAsync("document.body.insertAdjacentHTML('beforeend',\"<div><div class='SkePSPI2'>¥43</div></div>\")");
            shellQuote=await pane.Observe(target,null,"1件",null,null,shellTried);
            Check(String.IsNullOrEmpty(shellQuote.amount),"Competing main price banners gave a spurious quote");
            string structured="<h1>"+target+"</h1><section class='sku-panel'></section><script type='application/ld+json'>"+
                "{\"@type\":\"Product\",\"name\":\""+target+"\",\"offers\":{\"@type\":\"Offer\",\"priceCurrency\":\"CNY\",\"price\":39}}</script>";
            await pane.Browser.CoreWebView2.ExecuteScriptAsync("document.body.innerHTML="+json.Serialize(structured));
            shellQuote=await pane.Observe(target,null,"1件",null,null,shellTried);
            Check(shellQuote.amount=="39"&&shellQuote.skuProof=="offer:single","Empty SKU shell blocked a product-scoped CNY Offer");
            pddScenario="mixed-shell";
            board.Product=new Comparison(root,target,"1件"){AutoTitle=target};
            board.SearchAgain(0,2);
            await Until(()=>board.Product.Prices[2,0]!=null,16,"One clear product price in an empty SKU shell was missed");
            Check(board.Product.PddVariant=="title:single"&&board.Product.Prices[2,0].Basis=="详情单价（配色待核）","Unspecified colour was recorded as a verified trim");
            await Load(b,b.Market.Home+"?fixture_reset=mixed");board.SearchAgain(1,2);
            await Until(()=>board.Product.Prices[2,1]!=null,16,"B did not select the unambiguous gray edge option");
            saved=Comparison.Open(root,target,"1件");
            Check(saved.Prices[2,0].Amount==45&&saved.Prices[2,0].Basis=="详情单价（配色待核）"&&saved.Prices[2,1].Amount==48&&
                saved.Prices[2,1].Basis=="详情参考"&&saved.PddVariant=="option:gray185"&&saved.Prices[2,0].Link==saved.Prices[2,1].Link,"Mixed-evidence A/B quotations did not persist correctly");
            pddScenario="";
            Console.WriteLine("PASS provisional search cards, empty SKU shell, gray edge alias, mixed evidence on the same listing: A 45 colour pending / B 48 selected gray; conflicting colours and ambiguous prices rejected");
        }
        private static async Task BrowseIsolation(CompareBoard board,string root){
            var pane=board.Work.Panes[0,0];
            var saved=board.Product.Prices[0,0];var peer=board.Product.Prices[0,1];
            Check(!saved.Confirmed&&saved.Amount==100,"Expected an unconfirmed starting quote");
            string sameListing=Source(0)+"?browse_fixture=1";
            string otherListing=Source(0).Replace("123456","888888")+"?browse_fixture=1";
            var otherPane=board.Work.Panes[0,1];
            await board.ShowWorkspace(0,1);await Load(otherPane,sameListing);
            Check((await otherPane.Observe("测试型号 X9")).amount=="7","Manual B fixture price not readable");
            await Task.Delay(400);
            Check(board.Product.Prices[0,1]==peer&&Comparison.Last(root).Prices[0,1].Amount==101,"Expanded account B changed a quote while browsing");
            await board.ViewSite(0,0,otherListing);
            foreach(string url in new[]{otherListing,sameListing}){
                if(url==sameListing)pane.Browser.CoreWebView2.Navigate(url);
                await Until(()=>pane.DocumentReady&&pane.CurrentAddress==url,8,"Manual detail did not load");
                Check((await pane.Observe("测试型号 X9")).amount=="7","Fixture must expose a readable different price");
                board.Changed(pane);await Task.Delay(400);
                var disk=Comparison.Last(root);
                Check(board.Product.Prices[0,0]==saved&&disk.Prices[0,0].Amount==100&&disk.Prices[0,0].At==saved.At&&
                    disk.Prices[0,0].Basis==saved.Basis&&disk.MatchedLinks[0]==Source(0)&&board.Product.Prices[0,1]==peer,
                    "Manual browsing changed the saved quote, listing, or peer");
            }
            jdDetailPrice=88;board.SearchAgain(0,0);
            await Until(()=>board.Product.Prices[0,0].Amount==88,10,"Explicit retry did not renew the query");
            await pane.Browser.CoreWebView2.ExecuteScriptAsync(
                "history.pushState({},'', '?browse_fixture=spa');const tag=document.querySelector('script[type=\"application/ld+json\"]');"+
                "const item=JSON.parse(tag.textContent);item.offers.price=6;tag.textContent=JSON.stringify(item);document.querySelector('strong').textContent='¥6'");
            await Until(()=>pane.CurrentAddress.EndsWith("browse_fixture=spa")&&pane.QueryVersion<0,5,"Same-document browsing retained query ownership");
            Check((await pane.Observe("测试型号 X9")).amount=="6"&&Comparison.Last(root).Prices[0,0].Amount==88,"Single-page navigation replaced the stored quote");
            pauseJdDetail=true;board.SearchAgain(0,0);
            try{
                await Until(()=>heldJdDetail!=null,8,"Fixture did not suspend the active query");
                pane.Browser.CoreWebView2.Navigate(sameListing);
                await Until(()=>pane.DocumentReady&&pane.CurrentAddress==sameListing,8,"Unexpected URL after leaving a pending query");
            }finally{pauseJdDetail=false;if(heldJdDetail!=null){heldJdDetail.Complete();heldJdDetail=null;}}
            Check((await pane.Observe("测试型号 X9")).amount=="7","Manual navigation did not expose the lower price");
            await Task.Delay(500);
            Check(Comparison.Last(root).Prices[0,0].Amount==88&&board.Product.Prices[0,1]==peer,"Navigation from a query retained write access");
            var confirmed=board.Product.Prices[0,0];confirmed.Basis="已核对";confirmed.TermsChecked=true;board.Product.Save();
            jdDetailPrice=75;board.SearchAgain(0,0);
            await Until(()=>pane.DocumentReady&&pane.CurrentAddress==Source(0),8,"Did not reload reviewed listing");
            Check((await pane.Observe("测试型号 X9")).amount=="75","Expected a real price change in the fixture");
            await Task.Delay(500);
            Check(board.Product.Prices[0,0]==confirmed&&Comparison.Last(root).Prices[0,0].Amount==88,"Query replaced a reviewed quote");
            jdDetailPrice=0;board.Product.Prices[0,0]=saved;board.Product.Save();board.Draw();
            Console.WriteLine("PASS manual other and same listing at 7 preserve unconfirmed 100 in memory and on disk; retry updates to 88; browsing and query preserve reviewed 88 and peer");
        }
        private static async Task Devices(CompareBoard b,string root){
            for(int i=0;i<4;i++)Check(DeviceCheck.Listing(Store.All[i],Source(i))=="123456","Unrecognized platform listing");
            Check(DeviceCheck.Listing(Store.All[0],"https://item.m.jd.com/product/123456.html?share=1")=="123456","JD mobile variant link");
            Check(DeviceCheck.Listing(Store.All[2],"https://mobile.yangkeduo.com/goods.html")==""&&DeviceCheck.Listing(Store.All[0],Source(1))=="","Ambiguous device source");
            using(var dialog=new DeviceDialog(b.Product,Store.All[0],0)){
                dialog.Text+=" · 本地模拟数据";
                dialog.Show(b);
                var panel=(TableLayoutPanel)dialog.Controls[0];
                var grid=panel.Controls.OfType<DataGridView>().Single();
                grid.Rows[0].Cells[1].Value="100";grid.Rows[1].Cells[1].Value="96";grid.Rows[2].Cells[1].Value="90";
                ((TextBox)panel.GetControlFromPosition(1,2)).Text="X9 500ml，1件";
                panel.Controls.OfType<CheckBox>().Single().Checked=true;
                await Task.Delay(300);
                ReviewShots.Capture(dialog,Path.Combine(root,"screens","07-三台设备比价-模拟数据.png"));
                dialog.AcceptButton.PerformClick();
                Check(dialog.Value!=null&&dialog.Value.Spread=="差 ¥10 · 高 11.11%","Device dialog saving and percent denominator");
                var group=dialog.Value; b.Product.Devices[0,0]=group;b.Product.Save();
                var xml=group.ToXml(0,0);
                xml.Elements("reading").Last().SetAttributeValue("label",group.Prices[0].Label);
                Check(DeviceCheck.Read(xml,Store.All[0])==null,"Duplicate devices");
                Check(new DeviceCheck{Prices=group.Prices.Take(1).ToList()}.Spread=="还需另一台设备","Single observation");
                Check(new DeviceCheck{Prices=group.Prices.Select(p=>new DevicePrice(p.Label,10)).ToList()}.Spread=="各端同价","Equal amounts");
                dialog.Close();
            }
            Console.WriteLine("PASS three separate devices, same platform and account; actual dialog save, amount, percent, equal and incomplete observations");
        }
        private static async Task Restart(CompareBoard b){
            Check(b.Product!=null&&b.Product.Prices.Cast<Offer>().All(x=>x!=null)&&b.Product.Prices[0,0].Confirmed,"Quote persistence");
            Check(b.Product.Devices[0,0]!=null&&b.Product.Devices[0,0].Prices.Count==3&&
                b.Product.Devices[0,0].Spread=="差 ¥10 · 高 11.11%"&&b.Product.Devices.Cast<DeviceCheck>().Count(g=>g!=null)==1,"Device group persistence and isolation");
            await b.ShowWorkspace(-1,0);await b.Work.PrepareAccount(1);
            for(int j=0;j<2;j++){
                var p=b.Work.Panes[0,j];Intercept(p);await Load(p,p.Market.Login);
                string val=await p.Browser.CoreWebView2.ExecuteScriptAsync("document.cookie+'|'+localStorage.s");
                Check(val==(j==0?"\"fixture=A|left\"":"\"fixture=B|right\""),"Persistent account "+j+" "+val);
            }Console.WriteLine("PASS independent persistent cookies, localStorage and four-platform quotes after app restart");
        }
        private static async Task Live(CompareBoard b){
            b.StartProduct("保温杯","");
            await Until(()=>b.Work!=null&&b.Work.Panes[3,0]!=null&&b.Work.Panes[3,0].Browser.CoreWebView2!=null,22,"Startup");
            await Task.Delay(14000);
            for(int i=0;i<4;i++){
                var p=b.Work.Panes[i,0];var ob=await p.Observe("保温杯");
                var msg=await p.Browser.CoreWebView2.ExecuteScriptAsync("({title:document.title,host:location.host,body:(document.body?.innerText||'').replace(/[\\u200b-\\u200d\\ufeff]/g,'').trim().slice(0,65)})");
                Console.WriteLine(p.Market.Name+" "+ob.status+" "+msg);
                Check(p.CurrentAddress.StartsWith("https://"),"Blank platform "+i);
            }
        }
    }
}
