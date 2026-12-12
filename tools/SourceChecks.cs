using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace TwinShop
{
    // Intercept both the explicit registry dialog and the continuation browser
    // before either navigates. Compiled only into the offline board checker.
    internal sealed partial class RegistryDialog
    {
        internal static Action<CoreWebView2> RegistryFixture;
        static partial void ConfigureRegistryCheck(CoreWebView2 core){
            if(RegistryFixture!=null)RegistryFixture(core);
        }
        internal void TestRegistryStep(string link){
            if(view.CoreWebView2==null||!read.Enabled||!Visible)return;
            if(view.CoreWebView2.Source!=link)view.CoreWebView2.Navigate(link);
            else read.PerformClick();
        }
    }
    internal sealed partial class SellerLookup
    {
        internal void UseRegistryFixture(CompareBoard board,string root){rendered=new RegistrySearch(board,root);}
    }

    internal sealed partial class CompareBoard
    {
        internal bool CheckingSources {get{return currentSources!=null&&currentSources.Running;}}
        internal bool FinishedSources {get{return currentSources!=null&&!currentSources.Running;}}
        internal void TestSearchSources(string query,string variant=""){
            name.Text=query;spec.Text=variant;((Button)Controls.Find("FindSuppliers",true).Single()).PerformClick();
        }
        internal void EnableRegistryFixture(string dir){companies.UseRegistryFixture(this,dir);}
        internal void TestSwitchAccount(){browseAccount.SelectedIndex=1;}
        internal string SourceState {
            get{return "supplierList="+supplierList+" request="+sourceRequest+" current="+
                (currentSources==null?"none":currentSources.Phase)+" cards="+suggestions.Length+" state="+note.Text;}
        }
        internal int TableBottom {get{return sourcesTable.Bottom-catalog.ClientSize.Height;}}
        internal void TestSourceFilter(){supplierFilter.SelectedIndex=1;supplierFilter.SelectedIndex=2;supplierFilter.SelectedIndex=0;}
    }

    internal static partial class BoardChecks
    {
        private static readonly string[] SourceNames={"样例销售商贸有限公司","样例甲文具制造有限公司","样例乙文具加工厂",
            "样例丙文具制品有限公司","样例丁加工厂","样例戊工贸有限公司","样例己工贸有限公司","未核主体制品有限公司"};
        private static bool TestCompanySource(Uri u,CompanyFixtureClient fixture,out string html,out HttpStatusCode code){
            html="";code=HttpStatusCode.OK;
            if(!fixture.TestSources)return false;
            if(u.IdnHost=="www.bing.com"){
                int i=Array.FindIndex(SourceNames,x=>Uri.UnescapeDataString(u.Query).Contains(x));
                if(i<0)throw new InvalidDataException("Unrelated company lookup");
                fixture.Searches++;
                if(fixture.RegistryBlockAfter>=0&&fixture.Searches>fixture.RegistryBlockAfter){code=HttpStatusCode.Forbidden;return true;}
                html="<a href='https://www.tianyancha.com/company/"+(5000+i)+"'>公示</a>";return true;
            }
            if(u.IdnHost!="www.tianyancha.com")throw new InvalidDataException("Unexpected registry");
            int id=Int32.Parse(u.Segments.Last())-5000;
            html="<p>企业名称："+SourceNames[id]+"</p><p>登记状态：存续</p>"+
                "<p>经营范围："+(id==0?"日用品销售":"文具制造")+"</p>"+
                "<p>统一社会信用代码：91330000TEST00000"+id+"</p>"+
                "<table><tr><th>股东名称</th><th>持股比例</th></tr><tr><td>示例控股有限公司</td><td>100%</td></tr></table>"+
                "<table><tr><th>报告年度</th><th>参保人数</th></tr><tr><td>"+(DateTime.Today.Year-1)+"</td><td>"+
                (id==1?"0":id==2?"未公示":id==3?"48":"999")+"人</td></tr></table>";
            html=html.Replace("未公示人","未公示");return true;
        }
        private static byte[] PixelFixture(Color color){
            using(var image=new Bitmap(88,88))using(var output=new MemoryStream()){
                using(var g=Graphics.FromImage(image))g.Clear(color);
                image.Save(output,System.Drawing.Imaging.ImageFormat.Png);
                return output.ToArray();
            }
        }
        private static async Task CheckPhotoGrid(CompareBoard b,ShopPane pane,byte[] tile){
            var cards=Enumerable.Range(0,40).Select(i=>new SourceCandidate(new ShopPane.Observation{
                title="轻巧订书机",image="https://cbu01.alicdn.com/tile"+i+".png",url="https://detail.1688.com/offer/"+(700000+i)+".html",
                seller=new SellerDetails{ShopName="比对"+(i%36)+"文具厂"}},i,"")).ToArray();
            try{
                using(var stream=new MemoryStream(tile))using(var sample=Image.FromStream(stream))
                    await pane.ReadSourceImages(b,cards,new PhotoSignature(sample),System.Threading.CancellationToken.None);
                var ordered=SourceCandidate.Distinct(cards).ToArray();
                Check(cards.All(x=>x.Thumbnail!=null)&&cards[39].Distance<8&&cards[0].Distance>48&&ordered.Length==36&&ordered[0]==cards[39],
                    "Last image of 40 offers from 36 suppliers must outrank its duplicate ("+
                    cards.Count(c=>c.Thumbnail!=null)+" loaded, first="+cards[0].Distance+", last="+cards[39].Distance+")");
                var seller=new SellerDetails{PlatformCompany="样例文具制造有限公司",PlatformCreditCode="91330000TEST000001"};
                seller.SelectedFactory=new FactoryProfile{Company=seller.PlatformCompany,Status="注销",Scope="文具制造",Source="https://www.tianyancha.com/company/5001"};
                var row=cards[39];
                Action bind=()=>row.Card=new FactoryCard(null,row.Link,seller,"");
                bind();Check(!row.Eligible,"D grade must not appear as a factory candidate");
                seller.SelectedFactory.Status="存续";seller.SelectedFactory.Scope="零售、销售";bind();
                Check(!row.Eligible,"A reseller cannot be featured as a factory");
                seller.SelectedFactory.Scope="文具制造";seller.SelectedFactory.CreditCode="91330000TEST000002";bind();
                Check(!row.Eligible,"Conflicting credit code must exclude the company");
                seller.SelectedFactory.CreditCode=seller.PlatformCreditCode;bind();
                Check(row.Eligible&&row.FactoryEvidence&&row.IndustryMatch(),"An active manufacturer with relevant scope was dropped");
                cards[0].Card=new FactoryCard(null,cards[0].Link,new SellerDetails{PlatformCompany="样例企业有限公司"},"");
                Check(SourceCandidate.Distinct(new[]{cards[2],cards[0]},true).First()==cards[0],
                    "List-only result must never outrank a confirmed supplier");
                Console.WriteLine("PASS 40 photos, 36 suppliers, last card wins, sales-only, inactive or conflicting companies excluded");
            }finally{foreach(var card in cards)card.Dispose();}
        }
        private static void SaveShortlist(Control table,string folder,string file){
            using(var picture=new Bitmap(table.Width,table.Height)){
                table.DrawToBitmap(picture,new Rectangle(0,0,picture.Width,picture.Height));
                picture.Save(Path.Combine(folder,file),System.Drawing.Imaging.ImageFormat.Png);
            }
        }
        private static string SourceListing(int id,int shop,string badge="",string title="轻巧订书机"){
            return "<a style='display:block' href='https://detail.1688.com/offer/"+(600000+id)+".html'>"+
                "<img width='94' height='94' src='https://cbu01.alicdn.com/catalog"+id+".jpg'><div>"+title+"测试款</div>"+
                "<div>¥<br>3<br>.25<br>新人价</div><div>1件起批</div><div>"+SourceNames[shop]+"</div><div>"+badge+"</div></a>";
        }
        private static string SourceDetail(int id,string scene){
            if(scene=="blocked")return "<title>安全验证</title><h1>请拖动滑块</h1>";
            if(scene=="bad"&&id==1)return "<h1>商品已下架</h1>";
            int n=scene=="bad"&&id==2?7:id;
            return "<div class='od-shop-navigation'><a class='shop-company-name' href='/shop/fixture'>"+SourceNames[n]+"</a>"+
                "<div>统一社会信用代码：91330000TEST00000"+n+"</div>"+(id==1?"<span data-shop-badge>深度验厂</span>":"")+"</div>"+
                "<div class='module-od-title'><h1 class='title-content'>轻巧订书机</h1></div>"+
                "<div class='od-price-container'>"+(id==3?"2":"1")+"个起批</div>"+
                "<div class='expand-view-list'>"+
                "<div class='expand-view-item'><span>红色单款</span><span class='item-price-stock'>¥"+(id+10)+".50</span><span>库存 20</span></div>"+
                "<div class='expand-view-item'><span>蓝色单款</span><span class='item-price-stock'>¥"+(id+20)+".50</span><span>库存 20</span></div>"+
                "<div class='expand-view-item'><span>售罄</span><span class='item-price-stock'>¥0.02</span><span>库存 0</span></div></div>";
        }
        private static string RegistryPage(int i){
            string name=SourceNames[i],year=(DateTime.Today.Year-1).ToString();
            return "<html><title>"+name+"_企业信息</title><body><h1>"+name+"</h1><table>"+
                "<tr><td>统一社会信用代码</td><td>91330000TEST00000"+i+"</td></tr><tr><td>登记状态</td><td>存续</td></tr>"+
                "<tr><td>经营范围</td><td>文具制造</td></tr><tr><td>参保人数</td><td>"+(i+20)+"人（"+year+"年报）</td></tr></table>"+
                "<table><tr><th>股东名称</th><th>持股比例</th></tr><tr><td>示例控股有限公司</td><td>100%</td></tr></table></body></html>";
        }
        private static void CheckRegistryResume(CompareBoard b,string folder){
            var lookup=new RegistrySearch(b,folder);
            var seller=new SellerDetails{PlatformCompany=SourceNames[1],PlatformCreditCode="91330000TEST000001"};
            string address="https://www.tianyancha.com/company/5001";
            DateTime start=DateTime.Now;
            var page=new FactoryProfile{Company=SourceNames[1],CreditCode=seller.PlatformCreditCode,Status="存续",Source=address};
            Func<bool> accept=()=>lookup.AcceptVerifiedPage(page,seller,start);
            page.Company=SourceNames[2];Check(!accept(),"Accepted another company");
            page.Company=SourceNames[1];page.CreditCode="91330000TEST000002";Check(!accept(),"Accepted a different credit code");
            page.CreditCode=seller.PlatformCreditCode;page.Source="https://www.qcc.com/firm/xy1.html";Check(!accept(),"Wrong verification site");
            page.Source=address;page.Retrieved=start.AddSeconds(-15);Check(!accept(),"Accepted stale profile");
            page.Retrieved=DateTime.Now;page.Conflict=true;Check(!accept(),"Accepted contradictory registration");
            page.Conflict=false;Check(accept(),"Fresh matching legal entity rejected");
        }
        private static void PressResume(Control link,bool cancel){
            var watch=System.Diagnostics.Stopwatch.StartNew();
            using(var timer=new Timer{Interval=160}){
                timer.Tick+=delegate{
                    var dialog=Application.OpenForms.OfType<RegistryDialog>().FirstOrDefault();
                    if(dialog==null)return;
                    if(cancel||watch.ElapsedMilliseconds>10500)dialog.Close();
                    else dialog.TestRegistryStep("https://www.tianyancha.com/company/5001");
                };
                timer.Start();
                ((IButtonControl)link).PerformClick();
            }
            Check(watch.ElapsedMilliseconds<10500,"No readable matching company after verification");
        }
        private static async Task SourceChecks(CompareBoard b,string folder,CompanyFixtureClient companies){
            companies.TestSources=true;
            Check(!SourceCandidate.Relevant("罗技 M185 鼠标","","罗技 M186 无线鼠标")&&
                !SourceCandidate.Relevant("保温杯","500ml","380ml 保温杯")&&
                !SourceCandidate.Relevant("保温杯","","单卖杯盖 配件"),"Model, accessory or volume gate");
            await b.ViewSite(3,0,null);
            var pane=b.Work.Panes[3,0];
            string scene="normal";
            int pages=0,offers=0;
            byte[] firstTile=PixelFixture(Color.DarkBlue),lastTile=PixelFixture(Color.Red);
            Action<CoreWebView2> configure=core=>{
                core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
                core.WebResourceRequested+=(s,e)=>{
                    var u=new Uri(e.Request.Uri);
                    if(u.IdnHost=="cbu01.alicdn.com"&&u.AbsolutePath.StartsWith("/tile")){
                        var tile=u.AbsolutePath=="/tile39.png"?lastTile:firstTile;
                        e.Response=core.Environment.CreateWebResourceResponse(new MemoryStream(tile),200,"OK","Content-Type: image/png\r\nCache-Control: no-store");
                        return;
                    }
                    var body="<html><body>";
                    if(e.ResourceContext==CoreWebView2WebResourceContext.Document&&u.IdnHost=="s.1688.com"){
                        pages++;
                        body+=SourceListing(0,0,"","源头厂家直销大号订书机")+SourceListing(1,1,"深度验厂")+
                            SourceListing(11,1)+SourceListing(2,2,"超级工厂")+SourceListing(3,3,"生产厂家")+
                            SourceListing(4,4)+SourceListing(5,5)+SourceListing(6,6)+SourceListing(7,7,"深度验厂","仅售配件");
                    }else if(e.ResourceContext==CoreWebView2WebResourceContext.Document&&u.IdnHost=="detail.1688.com"){
                        offers++;int id=Int32.Parse(DeviceCheck.Listing(Store.All[3],u.AbsoluteUri))-600000;
                        if(id<0||id>=SourceNames.Length)throw new InvalidDataException("Duplicate seller was opened");
                        body+=SourceDetail(id,scene);
                    }
                    body+="</body></html>";
                    e.Response=core.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(body)),200,"OK",
                        "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
                };
            };
            pane.SourceInterceptor=configure;configure(pane.Browser.CoreWebView2);
            Func<string,Control> ui=id=>b.Controls.Find(id,true).Single();
            b.TestSearchSources("订书机","红色单款");
            try{await Until(()=>b.FinishedSources,30,"Initial shortlist");}
            catch{Console.WriteLine("DEBUG "+b.SourceState+" gate="+pane.PhotoGate()+" pages="+pages+" offers="+offers+" searches="+companies.Searches);throw;}
            for(int k=0;k<3;k++)Console.WriteLine("SOURCE "+ui("SourceCompany"+k).Text+" | "+ui("SourcePrice"+k).Text+
                " | "+ui("SourcePeople"+k).Text+" | "+ui("SourceGrade"+k).Text+" | "+ui("SourceReason"+k).Text);
            Check(offers==3&&companies.Searches==3&&pages==1,"Auto shortlist should stop at 3 manufacturers: "+offers+" "+companies.Searches+" "+pages);
            Check(ui("SourceCompany0").Text==SourceNames[1]&&ui("SourceGrade0").Text.StartsWith("A级")&&
                ui("SourcePrice0").Text=="¥11.50"&&ui("SourcePeople0").Text=="0 人"&&ui("SourceYear0").Text.Contains((DateTime.Today.Year-1).ToString()),
                "Grade, requested variant, year or actual zero");
            Check(ui("SourceCompany1").Text==SourceNames[2]&&ui("SourcePeople1").Text=="未公示"&&
                ui("SourcePrice2").Text=="¥13.50–23.50"&&ui("SourcePriceBasis2").Text.Contains("2个起"),"Unpublished or multi-SKU/minimum price");
            Check(b.Work.Panes.Cast<ShopPane>().Count(p=>p!=null)==1&&b.Product==null&&
                !File.Exists(Path.Combine(folder,"last-product.xml"))&&!Directory.Exists(Path.Combine(folder,"products")),"Unexpected second browser account or persistence");
            SaveShortlist(ui("SourceComparison"),folder,"normal.png");
            b.Size=b.MinimumSize;b.TestSourceFilter();await Task.Delay(550);
            SaveShortlist(ui("SourceComparison"),folder,"narrow.png");
            Check(b.TableBottom<=0&&pages==1&&offers==3,"Comparison clipped or list filters restarted the search: "+b.TableBottom);
            Console.WriteLine("PASS actual shortlist UI, duplicate names, production priority, price basis, zero/unpublished, year, narrow layout and no persistence");
            await CheckPhotoGrid(b,pane,lastTile);
            scene="bad";offers=0;b.TestSearchSources("小款订书机");
            await Until(()=>b.FinishedSources,36,"Replacement shortlist");
            Check(offers==5&&Enumerable.Range(0,3).All(i=>{var n=ui("SourceCompany"+i).Text;return n!=SourceNames[1]&&n!=SourceNames[2]&&n!=SourceNames[7];}),
                "Sold out or conflicting company was kept, or unbounded query count: "+offers);
            Console.WriteLine("PASS discontinued listing and conflicting legal entity excluded, budget capped at five");
            scene="blocked";offers=0;int before=companies.Searches;b.TestSearchSources("灰色订书机");
            await Until(()=>b.FinishedSources,20,"Gate handling");
            Check(offers==1&&companies.Searches==before&&ui("SourceProgress").Text.Contains("验证"),"Verification must end detail navigation");
            scene="normal";offers=0;companies.RegistryBlockAfter=before;b.TestSearchSources("学生订书机");
            await Until(()=>b.FinishedSources,28,"Company challenge");
            Check(offers==3&&companies.Searches==before+1&&ui("SourceProgress").Text.Contains("验证")&&ui("SourcePrice0").Text.StartsWith("¥"),
                "Registry block should stop subsequent registry calls while preserving marketplace prices");
            Console.WriteLine("PASS independent stops on 1688 and company verification without retries");
            CheckRegistryResume(b,folder);
            int searches=0,records=0;
            RegistryDialog.RegistryFixture=core=>{
                core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
                core.WebResourceRequested+=(s,e)=>{
                    var u=new Uri(e.Request.Uri);
                    var body="<html></html>";
                    if(e.ResourceContext==CoreWebView2WebResourceContext.Document&&u.IdnHost=="www.tianyancha.com"){
                        if(u.AbsolutePath=="/search"){
                            searches++;
                            int i=Array.FindIndex(SourceNames,x=>Uri.UnescapeDataString(u.Query).Contains(x));
                            if(i>=0)body="<html><body><a href='/company/"+(5000+i)+"'>"+SourceNames[i]+"</a></body></html>";
                        }else if(u.AbsolutePath.StartsWith("/company/")){
                            records++;
                            body=RegistryPage(Int32.Parse(u.Segments.Last())-5000);
                        }
                    }
                    e.Response=core.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(body)),200,"OK",
                        "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
                };
            };
            b.EnableRegistryFixture(folder);
            Check(ui("ResumeSources").Visible,"No single verification entry");
            SaveShortlist(ui("SourceComparison"),folder,"need-verification.png");
            var originalPrices=Enumerable.Range(0,3).Select(i=>ui("SourcePrice"+i).Text).ToArray();
            PressResume(ui("ResumeSources"),true);await Task.Delay(200);
            Check(b.FinishedSources&&ui("ResumeSources").Visible&&records==0&&offers==3&&companies.Searches==before+1,
                "Closing the registry dialog must keep all pending comparisons unchanged");
            int prior=searches;
            PressResume(ui("ResumeSources"),false);
            await Until(()=>b.FinishedSources&&!ui("ResumeSources").Visible,25,"Failed to resume remaining company lookups");
            Check(offers==3&&searches-prior==3&&records==3&&companies.Searches==before+1,
                "Resume repeated a product or registry page "+offers+" "+(searches-prior)+" "+records);
            foreach(int i in Enumerable.Range(0,3)){
                int k=Array.IndexOf(SourceNames,ui("SourceCompany"+i).Text);
                Check(k>=1&&k<=3&&ui("SourcePeople"+i).Text==(k+20)+" 人"&&ui("SourcePrice"+i).Text==originalPrices[k-1],
                    "Company facts must be bound to the original offer: "+k+" "+ui("SourcePeople"+i).Text);
            }
            Console.WriteLine("PASS cancel keeps shortlist, mismatched and stale pages rejected, verified continuation only reads remaining companies");
            offers=0;b.TestSearchSources("大号订书机");
            await Until(()=>b.CheckingSources,8,"Stop control");
            ((Button)ui("SourceOptions")).PerformClick();await Until(()=>b.FinishedSources,8,"Stop ignored");
            int stopped=offers;await Task.Delay(450);
            Check(offers==stopped&&!ui("SourcePeople0").Text.Contains("查询中"),"Stop must leave no late writes");
            b.TestSearchSources("中号订书机");await Until(()=>b.CheckingSources,8,"Account isolation start");
            b.TestSwitchAccount();await Task.Delay(600);
            Check(!b.CheckingSources&&!ui("SourceComparison").Visible&&b.Product==null,"Previous account retained a live shortlist");
            Console.WriteLine("PASS cancellation, account isolation, no late updates");
        }
    }
}
