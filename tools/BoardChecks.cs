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
    internal sealed partial class ShopPane {
        internal Action<CoreWebView2> SourceInterceptor;
        partial void ConfigureSourceCheck(CoreWebView2 core){if(SourceInterceptor!=null)SourceInterceptor(core);}
    }
    internal static partial class BoardChecks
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
            if(mode=="factory-live"){
                var live=new SellerLookup().SearchPublicCompany(args[2]).GetAwaiter().GetResult();
                Console.WriteLine("PUBLIC "+live.Name+" | "+(live.Factory==null?live.SocialInsurance.Reason:
                    live.Factory.EquityText+" | "+live.Factory.Status)+" | "+live.Source);
                return live.Factory!=null&&live.Factory.Owners.Length>0?0:2;
            }
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            // Closed loopback endpoint keeps all synthetic browser traffic off the internet.
            var routes=mode=="shots"?new Routes{A=Routes.Direct,B="http://127.0.0.1:15236"}:mode=="live"?new Routes():new Routes{A="http://127.0.0.1:1",B="http://127.0.0.1:1"};
            var references=mode=="shots"||mode=="live"?new ReferencePrices():new ReferencePrices(new HttpClient(new FixtureClient()));
            var sellerFixtures=new CompanyFixtureClient();
            var companies=mode=="shots"||mode=="live"?new SellerLookup():new SellerLookup(new HttpClient(sellerFixtures));
            using(var board=new CompareBoard(root,routes,references,companies)){
                board.StartPosition=FormStartPosition.Manual;board.Location=new Point(-8100,80);board.ShowInTaskbar=false;
                board.Shown+=async delegate{
                    try {
                        if(mode=="shots")await ReviewShots.Run(board,root);
                        else if(mode=="live")await Live(board);
                        else if(mode=="restart")await Restart(board);
                        else if(mode=="factory-check")await FactoryChecks(board,root,companies,sellerFixtures);
                        else if(mode=="image-check")await ImageChecks(board,root);
                        else if(mode=="sources-check")await SourceChecks(board,root,sellerFixtures);
                        else if(mode=="halt-check")await PddHaltChecks(board,root);
                        else if(mode=="sku-check"){
                            await board.ShowWorkspace(2,0);await board.Work.PrepareAccount(1);
                            for(int j=0;j<2;j++)Intercept(board.Work.Panes[2,j]);
                            await PddTitleChecks(board,root);
                        }
                        else await Fixtures(board,root,companies,sellerFixtures);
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
        private static readonly string[] Registered={"测试京东贸易有限公司","测试淘宝商贸有限公司","测试拼多多零售有限公司","测试供应有限公司"};
        private sealed class CompanyFixtureClient : HttpMessageHandler{
            internal int Searches,BlockedRequests,UnauthenticatedQualifications;
            internal bool TestSources;
            internal int RegistryBlockAfter=-1;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,System.Threading.CancellationToken cancel){
                var url=request.RequestUri;
                string html="<main></main>";var code=HttpStatusCode.OK;
                if(TestCompanySource(url,this,out html,out code)){
                    return Task.FromResult(new HttpResponseMessage(code){Content=new StringContent(html,Encoding.UTF8,"text/html")});
                }
                html="<main></main>";code=HttpStatusCode.OK;
                if(url.AbsolutePath=="/fixture-qualification"){
                    UnauthenticatedQualifications++;code=HttpStatusCode.Unauthorized;
                }else if(url.IdnHost=="www.bing.com"){
                    Searches++;
                    string query=Uri.UnescapeDataString(url.Query);
                    int i=Array.FindIndex(Registered,n=>query.Contains("\""+n+"\""));
                    if(query.Contains("\"测试拼多多店 B\""))i=4;
                    if(query.Contains("\"测试加工店\""))i=5;
                    if(query.Contains("\"测试需登录店\""))i=6;
                    if(query.Contains("\"测试被拦店\""))i=7;
                     if(i>=0)html=i==6?"<a href='https://www.qcc.com/firm/106.html'>企业档案</a>":"<a href='https://www.tianyancha.com/company/"+(i+100)+"'>企业档案</a>";
                     if(i==3&&query.Contains(" site:gsxt.gov.cn"))html+="<a href='https://www.gsxt.gov.cn/company/103'>企业公示</a>";
                 }else if(url.IdnHost=="www.gsxt.gov.cn"&&url.AbsolutePath=="/company/103"){
                     html="<h1>企业信用信息公示</h1><p>企业名称："+Registered[3]+"</p><p>经营范围：文具制造</p>";
                }else if(url.IdnHost=="www.qcc.com")html="<h1>请登录后查看</h1>";
                else if(url.IdnHost=="www.tianyancha.com"){
                    int i=Int32.Parse(url.Segments.Last())-100;
                    if(i==7){BlockedRequests++;code=HttpStatusCode.Forbidden;}
                    else{
                        html="<h1>"+(i<4?Registered[i]:i==4?"测试店铺贸易有限公司":"测试加工有限公司")+"</h1>"+
                            "<p>企业名称："+(i<4?Registered[i]:i==4?"测试店铺贸易有限公司":"测试加工有限公司")+"</p>"+
                            (i==4?"<p>平台：拼多多</p><p>店铺名称：测试拼多多店 B</p>":i==5?"<p>平台：京东</p><p>店铺名称：测试加工店</p>":"")+
                            "<p>登记状态：存续</p><p>经营范围："+(i==3||i==5?"文具制造；塑料零件加工":"日用品批发、零售")+"</p>"+
                            "<table><tr><th>股东名称</th><th>持股比例</th></tr><tr><td>测试控股有限公司</td><td>100%</td></tr></table><p>对外投资企业：测试关联有限公司</p>"+
                            "<script>不应读取</script><p hidden>股东名称：无关人员</p>";
                    }
                }
                return Task.FromResult(new HttpResponseMessage(code){Content=new StringContent(html,Encoding.UTF8,"text/html")});
            }
        }
        private static async Task Until(Func<bool> check,int seconds,string why) {
            for(int i=0;i<seconds*5;i++){if(check())return;await Task.Delay(200);}throw new Exception(why);
        }
        private static async Task ImageChecks(CompareBoard board,string root){
            // A drag must stop at the preview. It is not consent to transmit.
            var drop=board.Controls.Find("DropPhoto",true).Single();
            Check(drop.Visible&&drop.AllowDrop&&board.Work==null,"Missing local photo entry");
            string jpg=Path.Combine(root,"preview-test.jpg");
            using(var bmp=new Bitmap(120,95))bmp.Save(jpg,System.Drawing.Imaging.ImageFormat.Jpeg);
            var data=new DataObject();data.SetData(DataFormats.FileDrop,new[]{jpg});
            var args=new DragEventArgs(data,0,0,0,DragDropEffects.Copy,DragDropEffects.Copy);
            var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
            bool inspected=false,ready=false;int ticks=0;
            using(var timer=new Timer{Interval=120}){
                timer.Tick+=delegate{
                    var ui=Application.OpenForms.OfType<ImageSearchDialog>().FirstOrDefault();
                    if(ui==null)return;
                    var image=(PictureBox)ui.Controls.Find("PhotoPreview",true).Single();
                    if(++ticks<22&&image.Image==null)return;
                    ready=image.Image!=null&&image.Image.Width==120&&!ui.MainPhoto&&ui.Controls.Find("SubmitPhoto",true).Single().Enabled&&board.Work==null;
                    timer.Stop();ui.Close();inspected=true;
                };
                timer.Start();typeof(Control).GetMethod("OnDragDrop",flags).Invoke(drop,new object[]{args});
                await Until(()=>inspected,6,"Drag did not open a preview");
            }
            Check(ready&&board.Work==null&&board.Product==null&&drop.Visible,"Dropping or cancelling a photo changed the product or started a browser");
            Console.WriteLine("PASS drag opens the local preview, cancellation makes no network request");
            // Local replay of the two-step picker and the different result host.
            // No real image or marketplace session is used by this check.
            await board.ViewSite(3,0,null);
            var pane=board.Work.Panes[3,0];var core=pane.Browser.CoreWebView2;
            const string result="https://s.1688.com/youyuan/index.htm?imageId=local";
            const string redirected="https://air.1688.com/kapp/1688-search/pc-image-search/?imageId=local";
            const string verify="https://s.1688.com/youyuan/index.htm/_____tmd_____/punish";
            string home=Store.All[3].Home;
            Check(Store.IsImageResults(new Uri(result))&&Store.IsImageResults(new Uri(redirected))&&
                !Store.IsImageResults(new Uri("https://s.1688.com.invalid/youyuan/index.htm?imageId=1"))&&
                !Store.IsImageResults(new Uri(verify+"?imageId=1")),"Result host rules");
            int runs=0,other=0;
            string scenario="normal";
            core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
            core.WebResourceRequested+=(s,e)=>{
                string addr=e.Request.Uri,html="<meta charset=utf-8><body data-fixture=yes>";
                if(addr==home){
                    html+=@"<input type=file id=feedback><div class='imageSearchWrap--v1'>
                        <div class='imageSearchBtn'><input id=photo type=file accept='.jpg,.jpeg,.png' aria-label='以图搜款'></div>
                        <div id=panel class='imageSearchPopover'></div></div>";
                    if(scenario=="busy")html+="<script>panel.innerHTML='<div class=previewList><img></div>'</script>";
                    if(scenario=="blocked")html+="<div>请完成验证</div>";
                    html+=@"<script>
                      photo.onchange=()=>{
                        const f=photo.files[0];
                        if(!f || f.name!=='product.jpg' || f.type!=='image/jpeg' || feedback.files.length) return;
                        panel.innerHTML='<div class=previewList><img>已上传1张图</div><button id=go>搜索</button>';
                        go.onclick=()=>window.open('"+result+@"');
                      };</script>";
                }else if(addr==result){
                    runs++;
                    html+="<script>location.replace('"+redirected+"')</script>";
                }else if(addr==redirected){
                    html+=@"<div id=offer-list><div class=searchOfferWrapper>
                       <div data-offer-id=123456><img class=mainImg width=125 height=125 src=https://cbu01.alicdn.com/one.jpg></div>
                       <div class=offerTitle>桌面文具 旋转订书机</div><div>测试供应有限公司</div><div>生产厂家</div><a href='https://air.1688.com/chat'>采购咨询</a>
                       </div><div class=searchOfferWrapper><img class=mainImg width=125 height=125 src=https://cbu01.alicdn.com/two.jpg
                          onclick=""window.open('https://detail.1688.com/offer/222222.html')"">
                       <div class=offerTitle>办公文具 省力订书机</div><div>多家供应有限公司</div><div>其他供应有限公司</div><a href='https://air.1688.com/chat'>采购咨询</a>
                       </div><div class=searchOfferWrapper data-offer-id=999998>
                       <img class=mainImg width=125 src=https://cbu01.alicdn.com/three.jpg>
                       <div class=offerTitle>商品编号冲突的候选</div><a href='https://detail.1688.com/offer/999999.html'>详情</a>
                       </div></div>";
                }else if(addr==Source(3)&&scenario=="manual"){
                    html+="<h1>订书机外壳供货</h1><div class='od-shop-navigation'>"+
                          "<a class='shop-company-name' href='/shop/fixture'>测试市方正文具厂</a></div>";
                }else if(addr==verify)html+="安全验证";
                else if(addr.Contains("/chat")||addr.Contains("/offer/"))other++;
                var body=new MemoryStream(Encoding.UTF8.GetBytes(html));
                e.Response=core.Environment.CreateWebResourceResponse(body,200,"OK","Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
            };
            var jpeg=new byte[]{255,216,255,217};
            await Load(pane,home);
            string problem=await pane.SubmitPhoto(jpeg,()=>true);
            Check(problem==null,"One confirmed image search: "+problem+" on "+pane.CurrentAddress+" result pages="+runs);
            await Until(()=>pane.DocumentReady&&pane.CurrentAddress==redirected,8,"Scoped image result popup");
            var items=await pane.Cards(false,true);
            Check(items.Length==2&&items[0].url==Source(3)&&items[1].url==""&&items.All(x=>x.pageType=="imageOffer"&&x.amount==""),
                "Real offers isolated from chat links and contradictory IDs");
            Check(items[0].seller!=null&&items[0].seller.ShopName=="测试供应有限公司"&&items[0].seller.ShopKind=="生产厂家"&&
                items[0].seller.PlatformCompany==null&&items[1].seller==null,"A search caption cannot establish a legal entity and ambiguous names must be ignored");
            var filterRows=new[]{items[0],new ShopPane.Observation{title="同一家第二款",seller=new SellerDetails{ShopName=items[0].seller.ShopName}},items[1]};
            Check(CompareBoard.FilterOffers(filterRows,0).Length==3&&CompareBoard.FilterOffers(filterRows,1).SequenceEqual(items)&&
                CompareBoard.FilterOffers(filterRows,2).Single()==items[0],"Supplier filters must not merge unknown stores or infer production from a title");
            Check(await pane.ResolveImageOffer(items[1],new Uri(redirected))=="https://detail.1688.com/offer/222222.html",
                "User-picked image-only offer");
            await pane.Browser.CoreWebView2.ExecuteScriptAsync(@"const lazy=document.querySelectorAll('.mainImg')[1];
                lazy.setAttribute('data-url','//detail.1688.com/offer/333333.html');");
            Check(await pane.ResolveImageOffer(items[1],new Uri(redirected))=="https://detail.1688.com/offer/333333.html",
                "A late direct link takes priority over a simulated click");
            await pane.Browser.CoreWebView2.ExecuteScriptAsync(@"document.querySelectorAll('.mainImg')[1].setAttribute('data-offer-id','222222');");
            Check(await pane.ResolveImageOffer(items[1],new Uri(redirected))==null,"Two offer IDs must not resolve to one item");
            Check(other==0&&runs==1&&board.Product==null&&board.Work.Panes[3,1]==null,"No hidden purchase, second account or quote changes");
            scenario="manual";await Load(pane,Source(3));
            ulong originalDoc=pane.DocumentId;
            ((Button)board.Controls.Find("PickPlatformPage",true).Single()).PerformClick();
            await Until(()=>board.Product!=null&&board.Product.CachedSeller(3,0,Source(3))!=null,8,"No seller from current page");
            Check(board.Product.SupplierOnly&&board.Product.CachedSeller(3,0,Source(3)).PlatformCompany=="测试市方正文具厂"&&
                board.Work.Panes.Cast<ShopPane>().Count(x=>x!=null)==1&&pane.DocumentId==originalDoc&&board.Product.Prices[3,0]==null&&
                !File.Exists(Path.Combine(root,"last-product.xml"))&&!Directory.Exists(Path.Combine(root,"products"))&&
                !File.Exists(Path.Combine(root,"seller-trace.log")),"Current page must identify this supplier without a quote, navigation or product record");
            Console.WriteLine("PASS current 1688 detail, factory name, no price, no extra navigation and no product files");
            await Load(pane,verify);
            Check((await pane.SubmitPhoto(jpeg,()=>true)).Contains("验证")&&pane.CurrentAddress==verify,"Verification gate must stop");
            scenario="busy";await Load(pane,home);
            Check((await pane.SubmitPhoto(jpeg,()=>true)).Contains("已有图片"),"Never replace an existing upload");
            scenario="blocked";await Load(pane,redirected);await Load(pane,home);
            Check((await pane.SubmitPhoto(jpeg,()=>true)).Contains("验证")&&pane.HasInlineGate&&runs==1,"Inline verification must stop");
            var prior=new Comparison(root,items[0].title,""){ImageStore=3,ImagePage=items[0].url,Picked=true};
            prior.Prices[3,0]=new Offer{Amount=20,Basis="已核对",TermsChecked=true,Link=prior.ImagePage};prior.Save();
            var next=Comparison.ImageResultName(root,prior.Name,"","https://detail.1688.com/offer/222222.html");
            Check(next!=prior.Name&&Comparison.ImageResultName(root,prior.Name,"",prior.ImagePage)==prior.Name&&
                  Comparison.Last(root).Prices[3,0].Confirmed,"Two different image matches with identical titles must not share a quote");
            Console.WriteLine("PASS image picker, redirect, chat rejection, click-only listing, no price writes, blocked pages and account isolation");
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
        private const string JdPromotion="企业会员6000元补贴，办公设备/易耗品一站式采购！";
        private const string PromotionOnly="https://item.jd.com/910024.html";
        private const string SupplierCaption="https://detail.1688.com/offer/910025.html";
        private static bool latePddSeller;
        private static bool taoInlineGate;
        private static int taoDetailReads;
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
                 if(u.AbsoluteUri==Source(i)){
                     if(i==1&&j==1)taoDetailReads++;
                     if(i==0)inner+="<div id='shopInfo'><a class='shop-name' href='/shop/promo'>"+JdPromotion+"</a></div>"+
                         (j==0?"<div class='shop-plugin'><div class='top-name'>测试京东工厂店</div><span class='shop-type'>自营</span><a href='/fixture-qualification'>营业执照</a></div>":JdShopAction);
                    if(i==1&&j==0)inner+="<div class='shopHeader--fixture'><a class='detailWrap--fixture' href='/shop/fixture'><div class='shopNameLevelWrapper--fixture'><span class='shopName--fixture'>测试淘宝店</span> 4.9 好评率99%</div></a><span class='shop-type'>旗舰店</span>"+
                        "<button type='button' data-href='/shop/fixture'>进店铺</button></div>";
                     if(i==2)inner+=PddSeller(p.Account,latePddSeller);
                    if(i==3)inner="<h1>测试型号 X9 500ml</h1><strong itemprop='price'>¥"+(130+j)+"</strong>"+
                        "<section class='module-od-seller'><a class='shop-name'>测试供货店</a><span class='shop-type'>工厂店</span>"+
                         "<span class='shop-badge'>超级工厂</span>"+(j==0?"<a href='/fixture-qualification'>企业档案</a>":
                         "<button type='button' onclick=\"document.querySelector('[data-shop-qualification]').hidden=false\">查看资质</button>")+
                         (j==0?"<p>公司名称："+Registered[3]+"</p><p>统一社会信用代码：91330000TEST000001</p>":"")+
                         "<span class='business-model'>经营模式：生产厂家</span><span hidden class='shop-badge'>厂家直销</span></section>"+
                         (j==1?"<section data-shop-qualification hidden><h2>店铺资质</h2><p>公司名称："+Registered[i]+"</p></section>":"");
                     inner+="<aside data-recommendations><div data-product-seller><a data-shop-name>无关店铺</a><span data-shop-badge>源头工厂</span></div></aside>"+
                         "<span data-source-hint>工厂直营</span>";
                     if(i==1&&j==1&&taoInlineGate)inner="<h1>访问异常提示</h1>";
                }
                 if(u.AbsoluteUri==PromotionOnly)inner="<h1>无价测试商品</h1><div id='shopInfo'><a class='shopName' href='/shop/promo'>"+JdPromotion+"</a></div>";
                 if(u.AbsoluteUri==SupplierCaption)inner="<h1>供应商展示名测试商品</h1><div class='od-shop-navigation'>"+
                     "<a class='shop-company-name' href='/shop/fixture'>测试供应有限公司</a></div>"+
                     "<aside><img itemprop='image' src='https://cbu01.alicdn.com/recommend.jpg'></aside>"+
                     "<div class='module-od-picture-gallery'><div class='od-gallery-preview'><ul class='od-gallery-list'>"+
                     "<li><img class='preview-img' src='https://cbu01.alicdn.com/product-cover.jpg'></li></ul></div></div>";
                if(i==0&&u.AbsolutePath=="/910023.html")inner="<h1>无价测试商品</h1><div id='shopInfo'><a class='shopName'>测试无价店</a><span class='shop-type'>工厂店</span></div>";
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
        private const string JdShopAction="<div class='shop-plugin' data-vender-id='765432'><div class='top-name'>测试京东账号B店</div></div>"+
            "<div class='left-tabs-item'><div class='top-stroll top-shop-btn' onclick=\"const w=window.open('','_blank');setTimeout(()=>{if(w)w.location='/shop/fixture'},100)\">进店逛逛，享更多优惠</div></div>";
        private static string PddSeller(string account,bool late=false){
            var shop=account=="B"?"<section class='mall-section' data-fixture-seller><a class='mall-title'>测试拼多多店 B</a><a href='/psnl_verification.html'>营业执照</a></section>":
                "<div class='goods-container-v2'><div class='IJa5396j' data-fixture-seller><div class='VpqUiHdC'>测试拼多多店 A</div><span>本店已拼7件</span>"+
                "<a role='button' onclick=\"window.open('/shop/fixture','_blank')\">进店逛逛</a></div></div>";
            return late?shop.Replace("data-fixture-seller","data-fixture-seller hidden")+
                "<script>setTimeout(()=>history.replaceState({},'',location.href+'&fixture_decoration=1'),150);"+
                "setTimeout(()=>{document.querySelector('[data-fixture-seller]').hidden=false},1400)</script>":shop;
        }
        private static async Task FactoryChecks(CompareBoard b,string root,SellerLookup companies,CompanyFixtureClient fixtures){
            string name=Registered[3],url="https://www.qcc.com/firm/123.html",error;
            string body="<p>企业名称："+name+"</p><p>统一社会信用代码：91330000TEST000001</p><p>登记状态：存续</p><p>经营范围：文具制造；日用品销售</p>";
            string owners="<table><tr><th>股东名称</th><th>持股比例</th><th>认缴出资额（万元）</th><th>实缴出资额</th></tr>"+
                "<tr><td>测试文具集团有限公司</td><td>65.5%</td><td>655</td><td>400万元</td></tr>"+
                "<tr><td>测试股东乙</td><td>34.5％</td><td>345</td><td>未公示</td></tr></table>";
            string latest=(DateTime.Today.Year-1).ToString();
            string html=body+"<h3>2023 年度报告</h3>"+owners.Replace("股东乙","股东丙")+"<h3>"+latest+" 年度报告</h3>"+owners+
                "<div hidden>"+owners+"</div><h3>对外投资</h3>"+owners.Replace("股东乙","股东丁");
            var result=SellerLookup.ParsePublicCompany(html,url,name);
            var p=result.Factory;
            Check(p.Year==latest&&p.Balanced&&p.Owners.Length==2&&p.Owners[0].Subscribed=="655万元"&&p.Owners[0].Paid=="400万元"&&
                p.Owners[1].Name=="测试股东乙"&&p.Owners[1].Percent==34.5m&&String.IsNullOrEmpty(p.Owners[1].Paid),"Ownership period or amounts incorrect");
            Check(SellerLookup.ParsePublicCompany(html,url,"别家有限公司")==null&&
                SellerLookup.VisibleRegistry("https://www.qcc.com.fake.invalid/firm/123.html",html,name,out error)==null&&
                SellerLookup.VisibleRegistry(url,"<h1>安全验证</h1>"+html,name,out error)==null,"Unrelated company or gate accepted");
            string head="<title>国家企业信用信息公示系统</title><h1>"+name+"</h1>";
            Check(SellerLookup.ParsePublicCompany(head+owners,url,name)==null&&
                SellerLookup.ParsePublicCompany(head+"<p>统一社会信用代码：91330000TEST000001</p>"+owners,url,name).Factory.Balanced,
                "A company heading without a company-name field must require a unique credit code");
            var s=new SellerDetails{PlatformCompany=name,PlatformCreditCode="91330000TEST000001",ShopBadges="实地验厂",ShopName="测试供应店",CompanyPublicInfo=result};
            Check(FactoryAssessment.Evaluate(s,p,false).Grade.StartsWith("A")&&FactoryAssessment.Evaluate(s,p,true).Grade.StartsWith("B"),"Audit evidence or manual cap");
            s.PlatformCreditCode="91330000TEST000002";
            Check(FactoryAssessment.Evaluate(s,p,false).Grade=="待核实","Credit code mismatch should not get a grade");
            s.PlatformCreditCode="91330000TEST000001";
            s.ShopBadges="超级工厂";
            Check(FactoryAssessment.Evaluate(s,p,false).Grade.StartsWith("B"),"Marketing alone must not earn A");
            var conflict=SellerLookup.ParsePublicCompany(body+owners.Replace("34.5","84.5"),url,name).Factory;
            Check(conflict.Conflict&&FactoryAssessment.Evaluate(s,conflict,false).Grade=="待核实","Above 100 percent accepted");
            var trade=SellerLookup.ParsePublicCompany(body.Replace("文具制造","文具销售"),url,name).Factory;
            Check(FactoryAssessment.Evaluate(s,trade,false).Grade.StartsWith("C"),"Trading scope");
            trade.Status="吊销，未注销";
            Check(FactoryAssessment.Evaluate(s,trade,false).Grade.StartsWith("D"),"Revocation risk");
            var history=SellerLookup.ParsePublicCompany("<p>企业名称："+name+"</p><h3>2023 年度报告</h3><p>登记状态：注销</p>"+owners,url,name);
            Check(FactoryAssessment.Evaluate(s,history.Factory,false).Grade=="待核实","A prior annual report is not current registration");
            trade.Retrieved=DateTime.Now.AddDays(-31);
            Check(FactoryAssessment.Evaluate(s,trade,false).Grade=="待更新"&&!SellerLookup.ProductionScope("不得生产；委托加工；制造设备销售"),"Stale or excluded scope");
            var voted=SellerLookup.ParsePublicCompany(body+owners.Replace("持股比例","表决权比例"),url,name);
            Check(voted.Factory.Owners.All(o=>!o.Percent.HasValue)&&!voted.Factory.Balanced&&voted.ParentCompany.Status!=PublicFact.Disclosed,"Voting or contribution inferred as ownership");
            string pasted="企业名称："+name+"\r\n登记状态：在业\n经营范围：电子元件加工\n股东名称\t持股比例\t认缴出资额\n测试甲\t80%\t8万元\n测试乙\t20%\t2万元";
            var manual=SellerLookup.ImportFactory(name,pasted,out error);
            Check(manual!=null&&manual.Balanced&&manual.Owners.Length==2,"Visible text import "+error);
            var risk=new SellerDetails{PlatformCompany=name,CompanyPublicInfo=SellerLookup.ParsePublicCompany(body.Replace("存续","注销"),url,name)};
            Check(FactoryAssessment.Evaluate(risk,manual,true).Grade=="待核实","Manual evidence must not conceal registration risk");
            Check(SellerLookup.ImportFactory(name,pasted.Replace(name,"其他有限公司"),out error)==null&&
                SellerLookup.ImportFactory(name,pasted.Replace("测试乙","测试甲"),out error)==null,"Manual mismatched or duplicated names");
            var noPercent=SellerLookup.ImportFactory(name,name+"\n股东 | 认缴出资额（万元） | 实缴出资额（万元）\n测试甲 | 10 | 5",out error);
            Check(noPercent!=null&&noPercent.Owners.Single().Percent==null&&noPercent.Owners.Single().Paid=="5万元","GSXT contributions without percentages "+error);
            Console.WriteLine("PASS exact company, latest period, direct owners, paid vs subscribed, conflict, stale, status and A/B/C/D gates");
            b.Product=new Comparison(root,"股权测试","1件");var d=b.Product;d.MatchedLinks[3]=Source(3);
            d.Prices[3,0]=new Offer{Amount=52,Link=Source(3),Seller=new SellerDetails{PlatformCompany=name,ShopName="测试店"}};
            d.Prices[3,1]=new Offer{Amount=55,Link=Source(3),Seller=new SellerDetails{ShopName="测试店"}};
            b.Draw();
            await Until(()=>d.Prices[3,0].Seller.CompanyPublicInfo!=null,6,"Async profile");
            Check(fixtures.Searches==1&&b.Controls.Find("FactoryReview0",true).Single().Visible&&!b.Controls.Find("FactoryReview1",true).Single().Visible&&
                d.Prices[3,1].Seller.CompanyPublicInfo==null,"Account isolation / row visibility");
            d.Prices[3,1].Seller.PlatformCompany=name;d.Prices[3,0].Seller.SelectedFactory=manual;b.Draw();d.Save();
            var saved=Comparison.Last(root);
            Check(fixtures.Searches==1&&d.Prices[3,0].Seller.SelectedFactory.Balanced&&d.Prices[3,1].Seller.SelectedFactory==null&&
                d.Prices[3,1].Seller.CompanyPublicInfo.Factory.Balanced&&saved.Prices[3,1].Amount==55&&
                saved.Prices[3,0].Seller==null&&saved.Prices[3,1].Seller==null,"A/B deduplication and price-only restore");
            string path=Directory.GetFiles(Path.Combine(root,"products"),"*.xml").Single();
            var xml=System.Xml.Linq.XElement.Load(path);
            Check(!xml.Descendants("seller").Any()&&!xml.ToString().Contains(name),"Company details leaked into price history");
            var legacy=new System.Xml.Linq.XElement("seller",new System.Xml.Linq.XAttribute("platformCompany",name),
                new System.Xml.Linq.XElement("publicCompany",new System.Xml.Linq.XAttribute("name",name)));
            xml.Element("offer").Add(legacy);xml.Save(path);
            Check(Comparison.Last(root).Prices[3,0].Seller==null,"Legacy company data was reused");
            xml.SetAttributeValue("scope","supplier");xml.Save(path);
            Check(Comparison.Last(root)==null&&Comparison.Open(root,d.Name,d.Spec,true).Prices[3,0]==null,"Legacy supplier searches cannot open as price comparisons");
            xml.SetAttributeValue("scope",null);xml.Save(path);
            var transient=new Comparison(Path.Combine(root,"supplier-test"),d.Name,d.Spec){SupplierOnly=true,ImageStore=3,Picked=true,ImagePage=Source(3)};
            transient.Prices[3,0]=d.Prices[3,0];transient.Save();transient.TraceSeller(3,0,"字段","","公司",null,Source(3),"详情",null);
            Check(!Directory.Exists(transient.Root),"Supplier search must not write local product, trace or company files");
            companies.BeginCompanyQuery();
            var live=await companies.SearchPublicCompany(name);
            Check(fixtures.Searches==2&&live!=d.Prices[3,0].Seller.CompanyPublicInfo,"A new query must not reuse previous company information");
            var changed=d.Prices[3,0].Seller;changed.PlatformCompany="别家有限公司";changed.ApplyCompanyPolicy(3);
            Check(changed.SelectedFactory==null&&changed.CompanyPublicInfo==null,"Old equity survived changed seller");
            d.BeginSupplierRead(1);
            Check(d.Prices[3,1].Seller==null&&d.CachedSeller(3,1,Source(3))==null&&d.Prices[3,1].Amount==55,"New search kept stale company or lost price");
            var blocked=await companies.SearchPublicCompany("测试被拦店");
            Check(blocked.Factory==null&&blocked.SocialInsurance.Status==PublicFact.Unavailable&&
                await companies.SearchPublicCompany("测试被拦店")==blocked&&fixtures.BlockedRequests==1,"Blocked registry retries");
            Console.WriteLine("PASS fresh online lookup per query, no local company history, no supplier writes, legacy isolation and gates");
            using(var dialog=new FactoryDialog(new FactoryCard(d,Source(3),s,"测试公司信息"),0,root,companies,delegate{return true;})){
                dialog.StartPosition=FormStartPosition.Manual;dialog.Location=new Point(-8000,80);dialog.Show(b);await Task.Delay(160);
                var grid=(DataGridView)dialog.Controls.Find("DirectOwners",true).Single();
                Check(grid.Rows.Count==2&&grid.Rows[0].Cells[1].Value.ToString()=="65.5%"&&dialog.Controls.Find("FactoryGrade",true).Single().Text.Contains("B级 ·"),"Factory dialog content");
                using(var bitmap=new Bitmap(dialog.Width,dialog.Height)){
                    dialog.DrawToBitmap(bitmap,new Rectangle(Point.Empty,dialog.Size));bitmap.Save(Path.Combine(root,"factory.png"));
                }
                s.PlatformCreditCode="91330000TEST000002";
                dialog.Present(new FactoryCard(d,Source(3),s,"信用代码不一致"));
                Check(grid.Rows.Count==0&&dialog.Controls.Find("FactoryGrade",true).Single().Text.Contains("待核实"),"Mismatched credit code must hide equity");
                dialog.Close();
            }
            using(var browser=new RegistryDialog(root,name)){
                var view=browser.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<Microsoft.Web.WebView2.WinForms.WebView2>().Single();
                view.CreationProperties.AdditionalBrowserArguments="--proxy-server=http://127.0.0.1:1";
                view.CoreWebView2InitializationCompleted+=(sender,e)=>{
                    if(!e.IsSuccess)return;
                    var engine=view.CoreWebView2;
                    engine.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
                    engine.WebResourceRequested+=(s1,r)=>{
                        string response="<html><body>"+html+"<div style='display:none'>"+owners+"</div></body></html>";
                        if(r.Request.Uri.StartsWith("https://www.tianyancha.com/company/")){
                            string count=r.Request.Uri.EndsWith("001")?"-":"0人";
                            string organization=r.Request.Uri.EndsWith("001")?"示范集团<br/>示范集团有限公司":
                                "<a href='/company/101'>示范集团</a> <a href='/company/101'>示范集团有限公司</a>";
                            if(r.Request.Uri.EndsWith("003"))organization=organization.Replace("101'>示范集团有限公司","102'>示范集团有限公司");
                            response="<html><head><title>"+name+"_工商信息</title></head><body><h1>"+name+"</h1>"+
                                "<table><tr><td>统一社会信用代码</td><td>91330000TEST000001</td><td>登记状态</td><td>存续</td></tr>"+
                                "<tr><td>参保人数</td><td>"+count+" （"+latest+"年报）</td></tr></table>"+
                                "<table><tr><th>股东名称</th><th>持股比例</th></tr>"+
                                "<tr><td>张<br/>张甲乙<br/>受益所有人<br/>实际控制人</td><td>50%</td></tr>"+
                                "<tr><td>李 <a href='/human/2233'>李乙丙</a> 6</td><td>30%</td></tr>"+
                                "<tr><td>"+organization+"</td><td>20%</td></tr></table></body></html>";
                        }
                        var data=new MemoryStream(Encoding.UTF8.GetBytes(response));
                        r.Response=engine.Environment.CreateWebResourceResponse(data,200,"OK","Content-Type: text/html; charset=utf-8");
                    };
                };
                browser.StartPosition=FormStartPosition.Manual;browser.Location=new Point(-8000,80);browser.Show(b);
                await Until(()=>view.CoreWebView2!=null&&view.CoreWebView2.Source.Contains("www.gsxt.gov.cn"),10,"Company browser did not open");
                var core=view.CoreWebView2;
                core.Navigate(url);
                string visible=null;
                for(int i=0;i<30;i++){
                    await Task.Delay(150);visible=ShopPane.Json.Deserialize<string>(await core.ExecuteScriptAsync(RegistryDialog.VisibleHtml));
                    if(core.Source==url&&visible!=null&&visible.Contains(name))break;
                }
                var shown=SellerLookup.VisibleRegistry(core.Source,visible,name,out error);
                Check(shown!=null&&shown.Balanced&&shown.Owners.Length==2&&shown.Year==latest,"Browser profile DOM "+error);
                foreach(string number in new[]{"001","002","003"}){
                    string test="https://www.tianyancha.com/company/123"+number;
                    core.Navigate(test);
                    for(int n=0;n<30;n++){
                        await Task.Delay(120);visible=ShopPane.Json.Deserialize<string>(await core.ExecuteScriptAsync(RegistryDialog.VisibleHtml));
                        if(core.Source==test&&visible!=null&&visible.Contains("张甲乙")&&visible.Contains(number=="001"?"<td>-</td>":"<td>0人</td>")&&
                            visible.Contains(number=="003"?"<td>未披露</td>":"<td>示范集团有限公司</td>"))break;
                    }
                    var data=SellerLookup.ParsePublicCompany(visible,test,name);
                    var expected=number=="003"?new[]{"张甲乙","李乙丙"}:new[]{"张甲乙","李乙丙","示范集团有限公司"};
                    Check(data!=null&&data.Factory.Owners.Select(o=>o.Name).SequenceEqual(expected)&&data.Factory.Balanced==(number!="003")&&
                        data.SocialInsurance.Year==latest&&(number=="001"?data.SocialInsurance.Status==PublicFact.Unpublished:data.SocialInsurance.Value=="0 人")&&
                        FactoryAssessment.Evaluate(new SellerDetails{PlatformCompany=name},data.Factory,false).Grade=="待核实",
                        "Visible owner names, unavailable headcount, explicit zero, or missing scope");
                }
                browser.Close();
            }
            Console.WriteLine("PASS Windows dialog, WebView2 visible-only profile extraction, hidden and investment rows excluded");
        }
        private static async Task Fixtures(CompareBoard b,string root,SellerLookup companies,CompanyFixtureClient sellerFixtures){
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
            await Until(()=>b.Product.Prices[3,1].Seller!=null&&b.Product.Prices[3,0].Seller!=null&&
                b.Product.Prices[0,0].Seller!=null&&b.Product.Prices[0,1].Seller!=null&&b.Product.Prices[1,0].Seller!=null&&
                b.Product.Prices[2,0].Seller!=null&&b.Product.Prices[2,1].Seller!=null,12,"Seller observations did not reach both account rows");
            for(int i=0;i<4;i++)for(int j=0;j<2;j++) Check(b.Product.Prices[i,j].Amount==100+i*10+j && b.Product.Prices[i,j].Basis==(i>=2?"详情参考":"搜索参考"),"Wrong quotation");
            var persisted=Comparison.Last(root);
            for(int i=0;i<4;i++){
                Check(b.Product.MatchedLinks[i]==Source(i)&&persisted.MatchedLinks[i]==Source(i),"Shared listing was not saved");
                for(int j=0;j<2;j++)Check(b.Product.Prices[i,j].Link==Source(i),"Account quote belongs to different listing");
                await Until(()=>Store.SameDetail(Store.All[i],b.Work.Panes[i,0].CurrentAddress,Source(i))&&
                    Store.SameDetail(Store.All[i],b.Work.Panes[i,1].CurrentAddress,Source(i)),12,"Automatic detail navigation");
            }
            Console.WriteLine("PASS four shared auto-selected links across eight browser sessions, persisted selection, size/trim/model and minimum-order conflicts");
            var jd=persisted.Prices[0,0].Seller;var tao=persisted.Prices[1,0].Seller;var factory=b.Product.Prices[3,0].Seller;
            Check(persisted.Prices[3,0].Seller==null&&persisted.Prices[3,1].Seller==null,"1688 seller must never be restored from price records");
            Check(jd.ShopName=="测试京东工厂店"&&jd.ShopKind=="自营"&&tao.ShopName=="测试淘宝店"&&tao.ShopKind=="旗舰店"&&
                factory.ShopName=="测试供货店"&&factory.ShopKind=="工厂店"&&factory.ShopBadges=="超级工厂"&&
                factory.SourceHint=="经营模式：生产厂家","Visible seller fields round-trip; hidden and unrelated evidence excluded");
            for(int i=0;i<3;i++)for(int j=0;j<2;j++){
                var label=b.Controls.Find("Seller"+i+j,true).Single();
                Check(!label.Text.Contains("注册公司")&&label.AccessibleDescription.Contains("注册公司原因："+SellerDetails.CompanyOnly1688),
                    "Non-1688 row must show why the company is missing: "+Store.All[i].Name+" "+j);
                var seller=persisted.Prices[i,j].Seller;
                if(i==1&&j==1)continue; // This row has no seller observation.
                Check(seller.PlatformCompany==null&&seller.CompanyName==null&&seller.ResolvedCompany==null&&seller.LookupQuery==null&&
                    seller.CompanyLevel==null&&seller.LookupStatus==SellerDetails.CompanySkipped&&seller.CompanyReason==SellerDetails.CompanyOnly1688,
                    "Non-1688 seller must not retain company data: "+Store.All[i].Name+" "+j);
            }
            var hiddenCompany=b.Product.Prices[3,1].Seller;
            Check(factory.PlatformCompany==Registered[3]&&factory.PlatformCreditCode=="91330000TEST000001"&&factory.CompanyLevel==SellerDetails.PlatformDisplay&&factory.CompanyName==null&&
                factory.ResolvedCompany==null&&factory.ResolveBasis=="1688商品详情店铺处可见登记主体字段"&&
                b.Controls.Find("Seller30",true).Single().Text=="A  工厂 / 供应商  "+Registered[3],"Visible 1688 company must retain platform-only provenance");
            Check(hiddenCompany.ShopName=="测试供货店"&&hiddenCompany.PlatformCompany==null&&hiddenCompany.CompanyLevel==null&&
                hiddenCompany.CompanyReason=="1688 商品详情未直接展示公司名"&&
                b.Controls.Find("Seller31",true).Single().Text=="B  测试供货店 · 注册公司：未取到","Hidden 1688 company must not be opened or borrowed from account A");
            Check(persisted.Prices[0,1].Seller.ShopName=="测试京东账号B店","JD B must retain its own shop name");
            await Until(()=>b.Product.Prices[3,0].Seller.CompanyPublicInfo!=null,5,"Missing automatic 1688 profile");
            Check(sellerFixtures.UnauthenticatedQualifications==0&&sellerFixtures.Searches==1&&
                b.Product.Prices[3,0].Seller.CompanyPublicInfo.Factory.Balanced&&hiddenCompany.CompanyPublicInfo==null,
                "Only the directly named 1688 supplier may trigger a public lookup, without opening qualifications");
            var jdDirect=(await b.Work.Panes[0,1].ReadSeller(Source(0),b.Work.Panes[0,1].DocumentId)).seller;
            Check(jdDirect.ShopLink=="https://mall.jd.com/index-765432.html"&&!jdDirect.ShopAction,"JD must resolve the scoped shop ID without activating the entry control");
            Check(persisted.Prices[1,1].Seller==null&&b.Controls.Find("Seller11",true).Single().Text=="B   店铺未取到", "Missing seller must not borrow from account A or recommendations");
            Check(b.Controls.Find("Seller20",true).Single().Text=="A   测试拼多多店 A"&&
                b.Controls.Find("Seller21",true).Single().Text=="B   测试拼多多店 B", "Seller evidence must align with each account price");
            var choice=b.Controls.Find("SourceChoice",true).Single();var sourceReason=b.Controls.Find("SourceReason",true).Single();
            Check(b.Controls.Find("FactoryReview0",true).Single().Text.Contains("信用评级 B级")&&!b.Controls.Find("FactoryReview1",true).Single().Visible&&sourceReason.Text.Contains("测试控股有限公司"),
                "A visible company name and an explicit producer badge must not imply verified origin or a recommendation");
            Console.WriteLine("PASS seller fields across four platforms, 1688-only company display, XML and account isolation");
            // Standalone legacy lookups have a separate cache from the 1688 profile.
            var trading=await companies.Search(Store.All[0],Registered[0],"测试京东工厂店");
            Check(trading.FactoryJudgement==SellerLookup.Trading,"Standalone lookup must distinguish trading from manufacturing");
            var publicFactory=SellerDetails.Read((await companies.Search(Store.All[3],Registered[3],null)).Xml());
            Check(publicFactory.Shareholders=="测试控股有限公司"&&publicFactory.RelatedCompanies=="测试关联有限公司"&&
                publicFactory.EquitySummary.Contains("非完整控股链")&&publicFactory.FactoryJudgement==SellerLookup.Factory&&
                publicFactory.FactoryBasis.Contains("文具制造"),"Standalone public evidence must round-trip without hidden fields");
            int searches=sellerFixtures.Searches;
            Check((await companies.Search(Store.All[0],Registered[0],"不同账号店名")).LookupStatus==SellerLookup.Found&&sellerFixtures.Searches==searches,"Company search should reuse result across accounts");
            Check((await companies.Search(Store.All[0],null,"测试加工店")).FactoryJudgement==SellerLookup.Factory,"Explicit shop/company match with manufacturing scope");
            Check((await companies.Search(Store.All[1],null,"测试空结果店")).LookupStatus==SellerLookup.Missing,"Empty search must stay unknown");
            Check((await companies.Search(Store.All[1],null,"测试需登录店")).LookupStatus==SellerLookup.Login,"Public profile login gate must remain explicit");
            var inferred=new SellerDetails();inferred.UsePublicCompany(await companies.Search(Store.All[2],null,"测试拼多多店 B"),false);
            Check(inferred.CompanyName==null&&inferred.CompanyLevel==SellerDetails.Inferred,"Standalone search inference must not populate the registered company field");
            var blockedCompany=await companies.Search(Store.All[1],null,"测试被拦店");
            Check(blockedCompany.LookupStatus==SellerLookup.Blocked&&blockedCompany.FactoryJudgement==SellerLookup.Unknown&&blockedCompany.ResolvedCompany==null&&
                (await companies.Search(Store.All[0],null,"测试被拦店")).LookupStatus==SellerLookup.Blocked&&sellerFixtures.BlockedRequests==1,
                "Public profile throttle must stop repeated requests across searches");
            var refresh=new[]{new SellerDetails{ShopName=JdPromotion,CompanyName="错误旧主体",LookupStatus=SellerLookup.Found},new SellerDetails(),
                new SellerDetails{CompanyName="旧登记名称",LookupStatus=SellerLookup.Missing}};
            var refreshedShops=new[]{"测试京东工厂店","测试淘宝店","测试拼多多店 A"};
            var untouched=b.Product.Prices[2,1].Seller;
            for(int i=0;i<refresh.Length;i++)b.Product.Prices[i,0].Seller=refresh[i];
            latePddSeller=true;
            for(int i=0;i<refresh.Length;i++){
                b.SearchAgain(0,i);
                Check(b.Product.Prices[i,0].Seller==null,"Refresh must discard an incomplete old Seller immediately");
            }
            await Until(()=>Enumerable.Range(0,refresh.Length).All(i=>{
                var q=b.Product.Prices[i,0];return q!=null&&q.Seller!=null&&q.Seller.ShopName==refreshedShops[i]&&
                    q.Seller.CompanyName==null&&q.Seller.LookupStatus==SellerDetails.CompanySkipped;
            }),15,"Refresh did not reacquire seller, including the shop block rendered after the detail price");
            latePddSeller=false;
            Check(b.Product.Prices[2,1].Seller==untouched,"Seller refresh must not disturb the other account");
            Console.WriteLine("PASS stale/late seller refresh and account isolation");
            b.Product.Prices[0,1].Seller=null;b.Product.Prices[2,0].Seller=null;b.Product.Prices[2,1].Seller=new SellerDetails();b.Product.Save();
            latePddSeller=true;
            b.StartProduct(b.Product.Name,b.Product.Spec);
            await Until(()=>b.Product.Prices[0,1].Seller!=null&&b.Product.Prices[0,1].Seller.ShopName=="测试京东账号B店"&&
                Enumerable.Range(0,2).All(j=>b.Product.Prices[2,j].Seller!=null&&b.Product.Prices[2,j].Seller.ShopName=="测试拼多多店 "+(j==0?"A":"B")),24,
                "Four-site refresh did not rebuild empty JD B and delayed PDD A/B sellers");
            var refreshed=Comparison.Last(root);
            Check(refreshed.Prices[0,1].Seller.ShopName=="测试京东账号B店"&&refreshed.Prices[2,0].Seller.ShopName=="测试拼多多店 A"&&
                refreshed.Prices[2,1].Seller.ShopName=="测试拼多多店 B","Four-site refresh must write each seller back to its own XML row");
            Check(b.Product.Prices[2,1].Seller!=untouched,"Four-site refresh must replace the incomplete PDD B seller with its own new observation");
            var ledger=new Comparison(root,"卖家写回测试","");
            string item=Source(2);
            var pending=new SellerDetails{ShopName="测试店 B",LookupStatus=SellerDetails.Querying};
            ledger.Prices[2,1]=new Offer{Link=item,Seller=pending};
            // Use 1688 for the incomplete-company reset: a known PDD shop no longer needs company refresh.
            string supplier=Source(3);
            ledger.Prices[3,1]=new Offer{Link=supplier,Seller=pending};
            Check(ledger.ResetIncompleteSeller(3,1)&&ledger.Prices[3,1].Seller==null&&
                ledger.SellerFallback(3,1,supplier).ShopName=="测试店 B","Seller reset must retain last known fallback while leaving the incomplete slot open");
            Check(!ledger.ResetIncompleteSeller(2,1)&&ledger.Prices[2,1].Seller==pending,"A known PDD shop must not reset for missing company data");
            ledger.Prices[2,1]=new Offer{Link=item+"&share=1"};
            ledger.SetSeller(2,1,item,new SellerDetails{ShopName=pending.ShopName,CompanyName=Registered[2],PlatformCompany=Registered[2]});
            Check(ledger.Prices[2,1].Seller.ShopName=="测试店 B"&&ledger.Prices[2,1].Seller.CompanyName==null&&
                ledger.Prices[2,1].Seller.PlatformCompany==null&&ledger.CachedSeller(2,0,item)==null,"Late shop data must reach its own replacement quote without carrying PDD company data");
            ledger.SetSeller(2,1,item,new SellerDetails());
            Check(ledger.Prices[2,1].Seller.ShopName=="测试店 B","Blank observations must not overwrite known seller names");
            Check(pending.EndTimedOut()&&!pending.EndTimedOut()&&pending.LookupStatus==SellerDetails.TimedOut&&
                pending.CompanyReason==SellerDetails.TimedOut&&pending.ShopName=="测试店 B"&&
                SellerDetails.Read(pending.Xml()).CompanyReason==SellerDetails.TimedOut,"Timeout must be terminal, preserve known fields, and round-trip its reason");
            Console.WriteLine("PASS keyed late writeback after reset, PDD B renewal, blank merge and terminal timeout XML");
            latePddSeller=false;
            var aliPane=b.Work.Panes[3,0];await Load(aliPane,SupplierCaption);
            var observedSupplier=await aliPane.Observe("");
            Check(observedSupplier.image=="https://cbu01.alicdn.com/product-cover.jpg","1688 detail must use its gallery before recommendations");
            var companyCaption=observedSupplier.seller;
            Check(companyCaption!=null&&companyCaption.ShopName==Registered[3]&&companyCaption.PlatformCompany==Registered[3]&&
                companyCaption.CompanyName==null&&companyCaption.ResolveBasis.Contains("未单独核验执照"),
                "1688 company-style supplier display field needs explicit provenance");
            var display=new SellerDetails{PlatformCompany=companyCaption.PlatformCompany,CompanyLevel=SellerDetails.PlatformDisplay};
            display.UsePublicCompany(await companies.Search(Store.All[3],Registered[3],null,true),true);
            Check(SellerDetails.Read(display.Xml()).CompanyLevel==SellerDetails.OfficialMatch&&display.CompanyName==Registered[3],"1688 supplier requires same-name confirmation from the official register");
            var unresolved=new SellerDetails{PlatformCompany=Registered[0],CompanyLevel=SellerDetails.PlatformDisplay};
            unresolved.UsePublicCompany(await companies.Search(Store.All[3],Registered[0],null,true),true);
            Check(unresolved.CompanyName==null&&unresolved.CompanyLevel==SellerDetails.PlatformDisplay,"Commercial directory alone must not verify a supplier display name");
            Console.WriteLine("PASS four-site refresh rebuilds same-listing JD B and both delayed PDD rows in XML; 1688 supplier-caption provenance");
            var jdPane=b.Work.Panes[0,0];await Load(jdPane,PromotionOnly);
            Check((await jdPane.Observe("无价测试商品")).seller==null&&
                SellerDetails.Read(new SellerDetails{ShopName=JdPromotion,CompanyName="错误旧主体"}.Xml())==null,"JD promotion must not be a shop even in a marked node, link, or legacy XML");
            Console.WriteLine("PASS JD promotion ignored in live-shaped markup and stale XML");
            foreach(int i in new[]{0,3}){
                var pane=b.Work.Panes[i,1];
                string gate=new Uri(new Uri(Source(i)),i==0?"/risk_handler.html":"/punish/check").AbsoluteUri;
                await Load(pane,gate);
                ulong blockedDocument=pane.DocumentId;
                b.SearchAgain(1,i);b.SearchAgain(1,i);
                Check(pane.DocumentReady&&pane.QueryVersion<0&&pane.CurrentAddress==gate&&pane.DocumentId==blockedDocument,
                    "Refresh must not retry a known platform gate: "+pane.Market.Name);
                await Load(pane,Source(i));
            }
            Console.WriteLine("PASS JD risk_handler and 1688 punish stop automated retries");
            taoInlineGate=true;b.SearchAgain(1,1);
            await Until(()=>b.Work.Panes[1,1].HasInlineGate&&b.Product.Prices[1,1].Seller!=null&&
                b.Product.Prices[1,1].Seller.DetailGate==SellerLookup.Blocked&&String.IsNullOrWhiteSpace(b.Product.Prices[1,1].Seller.ShopName)&&
                b.Product.Prices[1,1].Seller.CompanyReason==SellerDetails.CompanyOnly1688,10,"Taobao inline access gate must be recorded without a fake seller name");
            int blockedReads=taoDetailReads;b.SearchAgain(1,1);b.SearchAgain(1,1);
            Check(taoDetailReads==blockedReads&&Comparison.Last(root).Prices[1,1].Seller.DetailGate==SellerLookup.Blocked,
                "Taobao inline gate must survive refresh and persist to XML");
            var gateEvidence=Comparison.Last(root).SellerRestrictions[1,1];
            Check(gateEvidence!=null&&gateEvidence.ShopReason=="平台验证"&&gateEvidence.CompanyReason=="平台验证"&&
                File.ReadAllText(Path.Combine(root,"seller-trace.log")).Contains("访问异常提示"),"Gate evidence must persist per account and field with a readable trace");
            taoInlineGate=false;await Load(b.Work.Panes[1,1],Source(1));
            Console.WriteLine("PASS Taobao inline gate persists and does not retry");
            var pdd=b.Work.Panes[2,0];
            await b.ViewSite(2,0,null);
            await Load(pdd,Source(2));
            await pdd.Browser.CoreWebView2.ExecuteScriptAsync("document.body.innerHTML='<main><div data-store-info><span data-store-name>测试拼多多新布局店</span></div></main>'");
            var mall=await pdd.ReadSeller(Source(2),pdd.DocumentId);
            Check(mall.seller.ShopName=="测试拼多多新布局店"&&mall.excerpt.Contains(mall.seller.ShopName),"PDD semantic store block and visible evidence must be captured together");
            await pdd.Browser.CoreWebView2.ExecuteScriptAsync("document.body.innerHTML='<main>打开拼多多APP查看店铺</main>'");
            var appGate=await pdd.ReadSeller(Source(2),pdd.DocumentId);
            Check(appGate.seller==null&&appGate.status=="平台不提供"&&appGate.excerpt.Contains("APP查看店铺"),"PDD app-only restriction must not be treated as a shop name");
            await Load(pdd,pdd.Market.Search("M185")+"&card_fixture=1");
            var preview=b.Controls.Find("PreviewTitle0",true).Single();
            await Until(()=>preview.Visible&&preview.Text=="罗技 M185 鼠标 黑色灰边",6,"Manual search did not refresh the suggestion card");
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
            // Non-dialable placeholders for the isolated, local fixture pages.
            var phones=new Phones{A="1"+new string('0',9)+"1",B="1"+new string('0',9)+"2"};phones.Save(root);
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
            b.Product=new Comparison(root,"无价测试商品",""){Picked=true,ImageStore=0,ImagePage="https://item.jd.com/910023.html"};
            b.SearchAgain(0,0);
            await Until(()=>b.Controls.Find("Seller00",true).Single().Text=="A   测试无价店",10,"Missing price should not hide an observed seller");
            var unpriced=Comparison.Open(root,"无价测试商品","");Check(unpriced.UnpricedSellers[0,0]!=null&&unpriced.UnpricedSellers[0,0].Item2.ShopName=="测试无价店","Unpriced seller observation must be persisted");
            Check(b.Product.Prices[0,0]==null&&choice.Text=="源头工厂：未核验","An unpriced seller must not create a quote or recommendation");
            Console.WriteLine("PASS selected detail keeps visible seller when its price is unavailable without creating an offer");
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
            Check(b.Product==null&&b.Work==null,"Startup should wait for an explicit action");
            ((Button)b.Controls.Find("LastComparison",true).Single()).PerformClick();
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
