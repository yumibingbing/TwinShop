using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Text;

namespace TwinShop {
    internal sealed partial class CompareBoard {
        internal void OpenForReview(){Shown-=ResumeWorkspace;Product=Comparison.Last(root);Draw();browserHint.Text="";}
        internal async Task ReviewLayout(string dir){
            if(Product==null)throw new InvalidOperationException("No archived product.");
            for(int n=0;n<30&&Product.ImageUrl.Length>0;n++){
                await Task.Delay(220);
                var web=picture.Controls.OfType<Microsoft.Web.WebView2.WinForms.WebView2>().FirstOrDefault(v=>v.Visible&&v.CoreWebView2!=null);
                if(web!=null&&await web.CoreWebView2.ExecuteScriptAsync("Boolean(document.images[0]?.naturalWidth)")=="true")break;
            }
            foreach(int w in new[]{1390,1020,1200,1620}){
                Size=new Size(w,w==1020?620:872);await Task.Delay(220);
                Console.WriteLine("BOARD "+Width+" card="+activeCard.Size+" catalog="+catalog.ClientSize+" scroll="+
                    catalog.HorizontalScroll.Visible+"/"+catalog.VerticalScroll.Visible+" extent="+catalog.DisplayRectangle.Size+" company="+sellerNotes[3,0].Size);
                CheckCard();
                await CaptureCard(dir,"card-"+w);
                if(w==1390||w==1020)using(var bmp=new Bitmap(Width,Height)){
                    DrawToBitmap(bmp,new Rectangle(Point.Empty,Size));bmp.Save(Path.Combine(dir,"board-"+w+".png"));
                }
            }
            Width=1390;await Task.Delay(180);await CaptureLive(dir);
        }
        private void CheckCard(){
            if(catalog.HorizontalScroll.Visible)throw new InvalidDataException("Unexpected horizontal scrolling");
            foreach(var field in new[]{name,spec}){
                var box=field.Parent;
                if(field.Height<field.Font.Height||!box.ClientRectangle.Contains(field.Bounds)||!box.Parent.ClientRectangle.Contains(box.Bounds))
                    throw new InvalidDataException("Clipped search field "+field.AccessibleName);
            }
            for(int i=0;i<4;i++)if(offerRows[i].Visible){
                var price=pricePairs[i];
                if(!price.Visible||price.Height<price.Font.Height||price.Bounds.IntersectsWith(priceNotes[i].Bounds))
                    throw new Exception("Missing or clipped price at store "+i);
                var expected=String.Join(" / ",new[]{0,1}.Select(account=>{
                    var item=Product.Prices[i,account];
                    return item==null||i==2&&item.Basis=="搜索参考"?"—":item.Price;
                }));
                if(price.Text!=expected)throw new InvalidDataException("Account price mismatch at store "+i);
                for(int a=0;a<2;a++)if(hasSeller[i,a]){
                    if(i==3&&Product.Prices[i,a]==null&&Product.UnpricedSellers[i,a]!=null&&
                        factoryCards[a]!=null&&status[i,a]==null&&!priceNotes[i].Text.Contains((a==0?"A ":"B ")+"已读供应商，未取得规格价"))
                        throw new InvalidDataException("Observed supplier presented as unqueried");
                    var label=sellerNotes[i,a];
                    var rect=new Rectangle(offerRows[i].PointToClient(label.PointToScreen(Point.Empty)),label.Size);
                    if(!offerRows[i].ClientRectangle.Contains(rect)||!label.Visible)
                        throw new Exception("Clipped seller at "+i+"/"+a+": "+rect);
                }
            }
            for(int j=0;j<2;j++)if(factoryCards[j]!=null){
                var seller=sellerNotes[3,j];var link=publicCompanyLinks[j];var people=socialNotes[j];
                if(!link.Visible||!people.Visible||seller.Bounds.IntersectsWith(link.Bounds)||link.Bounds.IntersectsWith(people.Bounds)
                    ||link.Width<TextWidth(link)||people.Width<TextWidth(people)||seller.Height<TextHeight(seller,seller.Width))
                    throw new Exception("Supplier layout "+j+": "+seller.Bounds+" "+link.Bounds+" "+people.Bounds);
            }
        }
        internal void SetupLive(string profile,string term){
            changingBrowser=true;browseStore.SelectedIndex=3;changingBrowser=false;
            Work=new MarketWorkspace(this,profile,activeRoutes);var window=Work.Handle;
            name.Text=term;
        }
        // Exercise the same supplier filter and selectable cards as a person
        // would use. A listing hint is never passed to the registry as evidence.
        internal async Task<bool> ExerciseSources(string dir,string input,bool upload,string variant,bool marketOnly){
            if(marketOnly){companyLookupReady=false;Console.WriteLine("MARKET ONLY · 企业查询未启动");}
            var started=DateTime.Now.AddSeconds(-1);
            spec.Text=variant;
            if(upload){
                name.Text="";
                if(!File.Exists(input))throw new FileNotFoundException("Image missing");
                bool submitted=false;int ticks=0;
                using(var timer=new Timer{Interval=180}){
                    timer.Tick+=delegate{
                        var dialog=Application.OpenForms.OfType<ImageSearchDialog>().FirstOrDefault();
                        if(dialog==null)return;
                        if(++ticks>45){timer.Stop();dialog.Close();return;}
                        var go=(Button)dialog.Controls.Find("SubmitPhoto",true).Single();
                        if(!go.Enabled||dialog.MainPhoto)return;
                        timer.Stop();SaveView(dialog,Path.Combine(dir,"confirm.png"));submitted=true;go.PerformClick();
                    };
                    timer.Start();await FindWithPhoto(input);
                }
                if(!submitted)throw new Exception("Missing local photo confirmation");
            }else{
                name.Text=input;
                ((Button)Controls.Find("FindSuppliers",true).Single()).PerformClick();
            }
            for(int n=0;n<120&&currentSources==null;n++){
                await Task.Delay(220);
                if(note.Text.Contains("需平台验证")||note.Text.Contains("已停止")||note.Text.Contains("未发图"))break;
            }
            var run=currentSources;
            if(run==null)throw new Exception("Source results missing "+note.Text);
            var cards=suggestions;
            Console.WriteLine("RESULTS "+run.Summary+" named cards="+cards.Count(x=>x.seller!=null&&!String.IsNullOrWhiteSpace(x.seller.ShopName))+
                " with price="+cards.Count(x=>x.hint!=null)+" reference="+(upload?"photo":"keyword"));
            string last="";
            for(int n=0;n<400&&run.Running;n++){
                await Task.Delay(300);
                if(!SameSearch(run))throw new Exception("The supplier list was navigated away");
                if(run.Phase==last)continue;
                Console.WriteLine("PROGRESS "+run.Phase);last=run.Phase;
            }
            if(run.Running||run.Attempts>SourceCandidate.MaxDetails||!SameSearch(run)||!sourcesTable.Visible||Product!=null||
               run.Showing.Length>3||run.Showing.Select(c=>c.Name).Distinct().Count()!=run.Showing.Length||
               Work.Panes.Cast<ShopPane>().Count(x=>x!=null)!=1)throw new Exception("Unexpected batch, account or product state");
            foreach(var r in run.Pool){
                var p=r.Card==null?null:r.Card.Seller.CompanyPublicInfo;
                Console.WriteLine("SUPPLIER "+(Array.IndexOf(run.Showing,r)+1)+" "+r.Name+" "+r.Price+" "+r.PriceKind+" "+r.Evidence+
                    " photo="+r.Distance+" link="+r.Link+" nameCheck="+(r.Card==null?"none":r.Card.Company)+
                    " "+(r.Card==null?"":r.Card.GradeLabel+" "+r.Card.Headcount+" "+(r.Card.Insurance==null?"":r.Card.Insurance.Year))+
                    " "+(p==null?"":p.Source)+" "+(p==null||p.Factory==null?"":p.Factory.EquityText));
                if(p!=null&&p.Factory!=null&&(p.Name!=r.Card.Company||p.Factory.Retrieved<started))throw new Exception("Stale or unrelated profile");
            }
            foreach(int w in new[]{1390,1020}){
                Size=new Size(w,w==1390?872:620);
                await Task.Delay(240);Update();
                SaveView(sourcesTable,Path.Combine(dir,"sources-"+w+".png"));
                if(upload)SaveView(photoStrip,Path.Combine(dir,"query-"+w+".png"));
                Console.WriteLine("LAYOUT "+w+" "+sourcesTable.Bounds+" catalog="+catalog.ClientSize+" horizontal="+catalog.HorizontalScroll.Visible);
                foreach(var s in sourceRows.Where(x=>x.Row!=null)){
                    if(s.Row.Name!=s.Name.Text||s.Row.Price!=s.Price.Text||!s.Panel.Visible||!s.Price.Visible||
                        !s.Year.Visible||!s.People.Visible||!s.Grade.Visible||s.Grade.Right>s.Panel.Width)throw new Exception("Missing supplier cell");
                }
                if(catalog.HorizontalScroll.Visible||sourcesTable.Bottom>catalog.ClientSize.Height)throw new Exception("Shortlist extends past the visible window");
            }
            var first=sourceRows.FirstOrDefault(r=>r.Row!=null&&r.Grade.Enabled);
            if(first!=null){
                int tick=0;bool captured=false;
                using(var timer=new Timer{Interval=270}){
                    timer.Tick+=delegate{
                        var dialog=Application.OpenForms.OfType<FactoryDialog>().FirstOrDefault();
                        if(dialog==null||++tick<2)return;
                        timer.Stop();
                        SaveView(dialog,Path.Combine(dir,"evidence.png"));captured=true;dialog.Close();
                    };
                    timer.Start();first.Grade.PerformClick();
                }
                if(!captured)throw new Exception("Rating is not clickable");
            }
            if(Directory.Exists(Path.Combine(dir,"products"))||File.Exists(Path.Combine(dir,"last-product.xml"))||
               File.Exists(Path.Combine(dir,"seller-trace.log"))||Directory.GetFiles(dir,"last-photo-*").Any())
                throw new Exception("Shortlist must not persist a product or seller data");
            Console.WriteLine("SUMMARY compared="+run.Showing.Length+" producers="+run.Showing.Count(c=>c.FactoryEvidence)+
                " disclosed="+run.Showing.Count(c=>c.Card!=null&&c.Card.Insurance!=null&&c.Card.Insurance.Status==PublicFact.Disclosed)+
                " status="+run.Phase+" verified manually selected count=0");
            return run.Showing.Length>=2&&run.Showing.Count(c=>c.Card!=null&&c.Price!="—")>=2&&(marketOnly||run.Showing.Any(c=>c.FactoryEvidence));
        }
        internal async Task<string> DiscoverLive(string dir){
            for(int n=0;n<20&&suggestions.Length==0;n++)await Task.Delay(200);
            if(suggestions.Length==0)throw new InvalidDataException("本次未读到可选的供应商");
            string url=sourcePane.CurrentAddress;
            ulong document=sourcePane.DocumentId;
            supplierFilter.SelectedIndex=1;
            Console.WriteLine("GROUP "+pageCount.Text);
            var clues=FilterOffers(suggestions,2);
            supplierFilter.SelectedIndex=2;Console.WriteLine("CLUES "+pageCount.Text);
            if(clues.Length==0)supplierFilter.SelectedIndex=0;
            Console.WriteLine("FILTER "+supplierFilter.Text+" "+pageCount.Text);
            var first=previewItems[0];if(first==null)return null;
            await Task.Delay(1000);
            if(sourcePane==null||sourcePane.CurrentAddress!=url||sourcePane.DocumentId!=document||
               previewItems[0]!=first||!supplierPicks[0].Visible||sourcePane.HasInlineGate)
                throw new InvalidDataException("The results changed before selection");
            string link=Store.DetailAddress(Store.All[3],first.url);
            if(link==null)return null;
            SaveView(previewPager,Path.Combine(dir,"filter.png"));
            await CaptureProduct(previewCards[0],previewPhotos[0],Path.Combine(dir,"selection.png"));
            Console.WriteLine("LIST "+previewCompanies[0].Text);
            Console.WriteLine("CHOSEN "+link+" "+first.title);
            ((IButtonControl)supplierPicks[0]).PerformClick();
            return link;
        }
        internal async Task CheckPreviewOnly(string dir){
            if(Product==null||String.IsNullOrEmpty(Product.ImageUrl))return;
            // Wait until the previous modal has completely left its event loop.
            await Task.Delay(220);
            int count=0;bool ready=false;
            using(var timer=new Timer{Interval=200}){
                timer.Tick+=delegate{
                    var ui=Application.OpenForms.OfType<ImageSearchDialog>().FirstOrDefault();
                    if(ui==null)return;
                    var submit=(Button)ui.Controls.Find("SubmitPhoto",true).Single();
                    if(++count<45&&(!submit.Enabled||!ui.MainPhoto))return;
                    timer.Stop();
                    try{
                        ready=submit.Enabled&&ui.MainPhoto;
                        SaveView(ui,Path.Combine(dir,"preview-only.png"));
                    }finally{ui.Close();}
                };
                timer.Start();findPhoto.PerformClick();
            }
            if(!ready)throw new InvalidDataException("No preview image");
            Console.WriteLine("PREVIEW current photo, cancelled without submission");
        }
        internal async Task SelectLive(string id,string variant,string dir){
            spec.Text=variant;
            for(int i=0;i<20;i++){
                int pos=Array.FindIndex(suggestions,c=>c.url!=null&&c.url.Contains(id));
                if(pos>=0){
                    firstSuggestion=(pos/2)*2;DrawSuggestions();
                    var card=previewItems[pos%2];
                    if(card!=null&&card.url.Contains(id)&&supplierPicks[pos%2].Visible){
                        Console.WriteLine("LIST "+previewCompanies[pos%2].Text);
                        await Task.Delay(550);
                        await CaptureProduct(previewCards[pos%2],previewPhotos[pos%2],Path.Combine(dir,"selection.png"));
                        ((IButtonControl)supplierPicks[pos%2]).PerformClick();return;
                    }
                }
                await Task.Delay(250);
            }
            throw new Exception("网页与软件可选商品卡未对齐");
        }
        internal async Task SearchLive(){
            ((Button)Controls.Find("FindSuppliers",true).Single()).PerformClick();
            for(int n=0;n<30;n++){
                var p=Work.Panes[3,0];Uri url;
                if(p!=null&&p.Browser.CoreWebView2!=null&&(p.HasInlineGate||
                    Uri.TryCreate(p.CurrentAddress,UriKind.Absolute,out url)&&(p.Market.IsSearch(url)||Store.IsProduct(url))))return;
                await Task.Delay(200);
            }
        }
        internal string ResultState {get{return status[3,0];}}
        internal async Task CaptureLive(string dir){
            CheckCard();await CaptureCard(dir,"card");
            if(Work!=null){
                // Capture application controls only. Keep the account's shopping
                // web page, address and session details out of the UI evidence.
                var top=Controls[0];var lower=top.PointToClient(catalog.PointToScreen(Point.Empty)).Y;
                using(var frame=new Bitmap(top.Width,top.Height)){
                    top.DrawToBitmap(frame,new Rectangle(Point.Empty,top.Size));
                    using(var toolbar=frame.Clone(new Rectangle(0,0,frame.Width,lower),frame.PixelFormat))
                        toolbar.Save(Path.Combine(dir,"search.png"));
                }
            }
            if(factoryCards[0]==null)return;
            Console.WriteLine("ACTION "+publicCompanyLinks[0].Text+" | "+socialNotes[0].Text);
            Exception error=null;
            using(var timer=new Timer{Interval=550}){
                timer.Tick+=delegate{
                    timer.Stop();
                    var window=publicCompanyDialogs[0];
                    if(window==null){error=new Exception("Credit dialog did not open");return;}
                    try{
                        var p=factoryCards[0];
                        if(window.Controls.Find("InsuranceCount",true).Single().Text!=p.Headcount||
                            !window.Controls.Find("FactoryGrade",true).Single().Text.Contains(p.GradeLabel))
                            throw new InvalidDataException("Grade or insurance does not match the card");
                        var owners=(DataGridView)window.Controls.Find("DirectOwners",true).Single();
                        if(p.Profile!=null&&!p.Profile.CodeMismatch(p.Seller)){
                            if(owners.Rows.Count!=p.Profile.Owners.Length)throw new InvalidDataException("Wrong owner count");
                            for(int n=0;n<owners.Rows.Count;n++){
                                var r=p.Profile.Owners[n];
                                if((string)owners.Rows[n].Cells[0].Value!=r.Name||(string)owners.Rows[n].Cells[1].Value!=OwnerRow.Pct(r.Percent))
                                    throw new InvalidDataException("Wrong owner");
                            }
                        }
                        foreach(int tab in new[]{0,1,2,0}){
                            ((Button)window.Controls.Find("FactoryTab"+tab,true).Single()).PerformClick();window.Update();
                            string path=Path.Combine(dir,new[]{"company","profile","rules"}[tab]+".png");
                            if(tab==1){
                                var profile=window.Controls.Find("FactoryBasis",true).Single();
                                var text=String.Join("\n",profile.Controls.Cast<Control>().Select(c=>c.Text));
                                if(!profile.Visible||!text.Contains("缴纳社保人数")||!text.Contains("经营范围"))
                                    throw new InvalidDataException("Missing public evidence");
                                foreach(TextBox value in profile.Controls.OfType<TextBox>()){
                                    var last=value.GetPositionFromCharIndex(Math.Max(0,value.TextLength-1));
                                    if(!value.Visible||last.Y+value.Font.Height>value.Height)throw new InvalidDataException("Clipped profile "+value.AccessibleName+
                                        " text bottom="+(last.Y+value.Font.Height)+" field="+value.Bounds+" visible="+value.Visible);
                                }
                            }
                            SaveView(window,path);
                        }
                        window.Size=window.MinimumSize;window.Update();SaveView(window,Path.Combine(dir,"compact.png"));
                    }catch(Exception ex){error=ex;}finally{window.Close();}
                };
                timer.Start();((IButtonControl)publicCompanyLinks[0]).PerformClick();
            }
            if(error!=null)throw error;
        }
        private static void SaveView(Control window,string path){
            using(var bmp=new Bitmap(window.Width,window.Height)){
                window.DrawToBitmap(bmp,new Rectangle(Point.Empty,window.Size));bmp.Save(path);
            }
        }
        private Task CaptureCard(string dir,string key){return CaptureProduct(activeCard,picture,Path.Combine(dir,key+".png"));}
        private static async Task CaptureProduct(Control card,ProductPicture photo,string path){
            using(var bmp=new Bitmap(card.Width,card.Height)){
                card.DrawToBitmap(bmp,new Rectangle(Point.Empty,card.Size));
                // Native child windows are not included by WinForms DrawToBitmap.
                var web=photo.Controls.OfType<Microsoft.Web.WebView2.WinForms.WebView2>().FirstOrDefault(v=>v.Visible&&v.CoreWebView2!=null);
                if(web!=null)using(var stream=new MemoryStream()){
                    await web.CoreWebView2.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png,stream);
                    stream.Position=0;
                    using(var original=Image.FromStream(stream))using(var g=Graphics.FromImage(bmp)){
                        g.SetClip(new Rectangle(card.PointToClient(photo.PointToScreen(Point.Empty)),photo.ClientSize));
                        g.DrawImage(original,new Rectangle(card.PointToClient(web.PointToScreen(Point.Empty)),web.ClientSize));
                    }
                }
                bmp.Save(path);
            }
        }
    }
    internal static class LiveFactory {
        [STAThread] static int Main(string[] args){
            Console.OutputEncoding=new UTF8Encoding(false);
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            bool review=args.Length==2&&args[1]=="--review";
            if(!review&&args.Length<3){Console.WriteLine("live-factory.exe OUTPUT SEARCH_TERMS OFFER_ID [SKU] | ARCHIVE_COPY --review");return 2;}
            string dir=args[0],query=args[1];Directory.CreateDirectory(dir);
            if(!review&&File.Exists(Path.Combine(dir,"last-product.xml")))throw new IOException("请指定独立输出目录，避免覆盖当前商品。");
            int exitCode=1;
            string profile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TwinShopDesk");
            var routes=Routes.Load(profile);
            using(var b=new CompareBoard(dir,routes)){
                b.ShowInTaskbar=false;b.StartPosition=FormStartPosition.Manual;b.Location=new Point(25,20);
                if(review)b.OpenForReview();else b.SetupLive(profile,query);
                b.Shown+=async delegate{
                    try{
                        if(review){await b.ReviewLayout(dir);exitCode=0;return;}
                        if(args[2]=="--rank"||args[2]=="--rank-photo"){
                            exitCode=await b.ExerciseSources(dir,query,args[2]=="--rank-photo",args.Length>3?args[3]:"",args.Length>4&&args[4]=="--market-only")?0:3;return;
                        }
                        var started=DateTime.Now.AddSeconds(-1);
                        await Run(b,dir,query,args[2],args.Length>3?args[3]:"");
                        if(Directory.Exists(Path.Combine(dir,"products"))||File.Exists(Path.Combine(dir,"last-product.xml"))||
                            File.Exists(Path.Combine(dir,"seller-trace.log"))||Directory.GetFiles(dir,"last-photo-*").Any())
                            throw new InvalidDataException("Supplier search created a local record");
                        var d=b.Product;
                        if(d==null||!File.Exists(Path.Combine(dir,"company.png")))return;
                        var seller=d.CachedSeller(3,0,d.ImagePage);
                        var co=seller==null?null:seller.CompanyPublicInfo;
                        if(args[2]=="--discover"){
                            if(!d.SupplierOnly||co==null||co.Factory==null||co.Name!=seller.PlatformCompany||co.Factory.Retrieved<started||
                                co.Factory.CodeMismatch(seller)||String.IsNullOrEmpty(co.Source))return;
                            await b.CheckPreviewOnly(dir);
                            Console.WriteLine("已从本次实际搜索结果进入供应商详情并在线查询企业。仅核对企业查询，不据此确认单价或实际生产商。");
                            exitCode=0;return;
                        }
                        if(d.SupplierOnly&&d.Prices[3,0]!=null&&co!=null&&co.Factory!=null&&co.Name==seller.PlatformCompany&&co.Factory.Owners.Length>0&&
                            co.Factory.Retrieved>=started&&!String.IsNullOrEmpty(co.Source)&&
                            !co.Factory.CodeMismatch(seller)&&co.SocialInsurance.Status==PublicFact.Disclosed&&
                            b.Controls.Find("FactoryInsurance0",true).Single().Text.Contains(co.SocialInsurance.Value)&&
                            b.Controls.Find("Pair3",true).Single().Text.StartsWith(d.Prices[3,0].Price+" / ")){
                            await b.CheckPreviewOnly(dir);
                            Console.WriteLine("已核对真实详情报价、企业全称、股东、参保人数、信用评级入口。找厂未生成本机商品、主图或企业记录。");
                            exitCode=0;
                        }
                    }
                    catch(Exception ex){Console.WriteLine(ex.ToString());}
                    finally{b.Close();}
                };Application.Run(b);
            }
            return exitCode;
        }
        private static string Site(ShopPane pane){
            Uri uri;return Uri.TryCreate(pane.CurrentAddress,UriKind.Absolute,out uri)?uri.GetLeftPart(UriPartial.Path):"";
        }
        private static async Task Run(CompareBoard b,string dir,string query,string pick,string variant){
            Uri direct;
            bool linked=Store.TryLink(query,out direct)&&Store.For(direct)==Store.All[3]&&Store.IsProduct(direct);
            string link=null;
            if(linked)b.Controls.Find("ProductSpec",true).Single().Text=variant;
            await b.SearchLive();
            var pane=b.Work.Panes[3,0];
            if(pane==null){Console.WriteLine("1688 search could not start");return;}
            if(linked)link=Store.DetailAddress(Store.All[3],direct.AbsoluteUri);
            else{
            Console.WriteLine(Comparison.Now()+" 1688 A "+query);
            ShopPane.Observation[] items=null;
            for(int n=0;n<35;n++){
                await Task.Delay(500);if(!pane.DocumentReady)continue;
                if(n%4==1)Console.WriteLine("page "+Site(pane)+" "+pane.NavigationFailure+" "+pane.Browser.CoreWebView2.DocumentTitle);
                var state=await pane.Observe("");
                if(state.status=="需平台验证"||state.status=="待登录"||pane.HasInlineGate){Console.WriteLine(Site(pane)+" "+state.status);return;}
                items=await pane.Cards();
                if(items.Length>0&&n>8)break;
            }
            if(pane.Browser.CoreWebView2==null)return;
            Console.WriteLine("SEARCH "+Site(pane)+" "+pane.Browser.CoreWebView2.DocumentTitle);
            if(pick=="--discover"){
                link=await b.DiscoverLive(dir);
                if(link==null)return;
            }else{
            if(!System.Text.RegularExpressions.Regex.IsMatch(pick,"^[0-9]+$"))throw new ArgumentException("Specify the offer ID to select from the live results.");
            Console.WriteLine(await pane.Browser.CoreWebView2.ExecuteScriptAsync(@"[...document.querySelectorAll('a[href*=""detail.1688.com/offer/""]')].filter(a=>a.pathname.includes('"+pick+@"')).slice(0,2).map(a=>[a.pathname,a.innerText.slice(0,140)])"));
            if(items==null)return;
            foreach(var c in items.Take(12))Console.WriteLine("CARD "+c.title+" "+Store.DetailAddress(Store.All[3],c.url)+" "+c.amount);
            var choice=items.FirstOrDefault(c=>Store.DetailAddress(Store.All[3],c.url)!=null&&(pick==""||c.title.Contains(pick)||c.url.Contains(pick)));
            if(choice==null)return;
            link=Store.DetailAddress(Store.All[3],choice.url);
            Console.WriteLine("CHOSEN "+link+" "+choice.title);
            await b.SelectLive(pick,variant,dir);
            }
            }
            var d=b.Product;if(d==null)return;
            for(int i=0;i<65;i++){
                await Task.Delay(600);
                var s=d.CachedSeller(3,0,link);
                if(i%6==0)Console.WriteLine("DETAIL "+Site(pane)+" "+b.ResultState+" "+(s==null?"":s.PlatformCompany));
                if(pane.HasInlineGate||b.ResultState=="需平台验证"||b.ResultState=="待登录")break;
                if(i>=9&&s!=null&&s.CompanyPublicInfo!=null&&(d.Prices[3,0]!=null||i>=19))break;
            }
            Console.WriteLine("VIEW "+b.Controls.Find("Seller30",true).Single().Text+" | "+b.Controls.Find("Pair3",true).Single().Text+" | "+b.Controls.Find("SourceChoice",true).Single().Text);
            if(pick!="--discover"&&!pane.HasInlineGate&&Site(pane).StartsWith("https://detail.1688.com/offer/"))
                Console.WriteLine(await pane.Browser.CoreWebView2.ExecuteScriptAsync(@"({amount:document.querySelector('.od-price-container')?.innerText.slice(0,160),options:[...document.querySelectorAll('.expand-view-list .expand-view-item')].slice(0,4).map(r=>r.innerText.slice(0,94))})"));
            var seller=d.CachedSeller(3,0,link);
            if(d.Spec!=variant||d.ImagePage!=link||d.Prices[3,1]!=null)
                throw new InvalidDataException("The selected listing, variant or account changed");
            if(variant.Length>0&&d.Prices[3,0]!=null&&!pane.HasInlineGate){
                var values=await pane.Browser.CoreWebView2.ExecuteScriptAsync(@"Array.from(document.querySelectorAll('.expand-view-list .expand-view-item'))
                    .map(row=>row.innerText.trim().split(/\n/)).filter(v=>v[0].trim()==="+ShopPane.Json.Serialize(variant)+@")
                    .map(v=>(v[1]||'').replace(/[^0-9.]/g,''))");
                var found=ShopPane.Json.Deserialize<string[]>(values);
                decimal amt;
                if(found==null||found.Length!=1||!DeviceCheck.TryAmount(found[0],out amt)||amt!=d.Prices[3,0].Amount)
                    throw new InvalidDataException("Visible SKU price does not match the displayed price");
                Console.WriteLine("EXACT SKU "+variant+" "+amt);
            }
            var co=seller==null?null:seller.CompanyPublicInfo;
            if(co!=null)Console.WriteLine("LIVE "+co.Source+" "+co.Name+" "+co.SocialInsurance.Status+" "+co.SocialInsurance.Value+" "+co.SocialInsurance.Reason+" "+(co.Factory==null?"":co.Factory.EquityText));
            await b.CaptureLive(dir);
        }
    }
}
