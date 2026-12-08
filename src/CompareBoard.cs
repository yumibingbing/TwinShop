using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace TwinShop
{
    internal sealed partial class CompareBoard : Form
    {
        private readonly string root;
        private readonly Routes activeRoutes;
        private Routes savedRoutes;
        private Phones phones;
        internal Comparison Product;
        internal MarketWorkspace Work;
        private readonly TextBox name, spec;
        private readonly Label note;
        private readonly Panel browseHost;
        private readonly ComboBox browseStore,browseAccount;
        private bool changingBrowser;
        private int lookupVersion;
        private ShopPane selectingPane;
        private int selectingVersion;
        private readonly string[,] status=new string[4,2];
        private readonly int[,] scans=new int[4,2];
        private const string PddMissingDetail="详情未能确认同款规格或读到单价";
        private static bool UnavailablePddOffer(string reason){return reason=="商品已售罄"||reason=="网页提示到 App 查看价格";}
        private sealed class PddScan {
            internal readonly HashSet<string> Tried=new HashSet<string>(StringComparer.Ordinal);
            internal string ExpectedLink;
            internal string Query;
            internal bool Pending;
            internal int Version=-1;
            internal string Cards,LastMiss;
            internal bool Finished;
            internal ulong FinishedDocument;
            internal string FinishedAddress;
            internal int SearchBounces;
            internal int AutoOpens;
            internal int SoftRetry;
        }
        private readonly PddScan[] pddScans={new PddScan(),new PddScan()};
        private readonly int[] taoRequests=new int[2];
        private readonly bool[,] triedListPrice=new bool[4,2];
        private readonly bool[,] busy=new bool[4,2];
        private readonly DateTime[,] lastSend=new DateTime[4,2];
        private readonly ToolTip tips=new ToolTip();
        private bool closing;
        private static readonly Color[] Brands={Color.FromArgb(180,51,49),Color.FromArgb(177,80,21),Color.FromArgb(160,50,78),Color.FromArgb(153,84,33)};

        internal CompareBoard(string folder,Routes routes):this(folder,routes,new ReferencePrices()){}
        internal CompareBoard(string folder,Routes routes,ReferencePrices sources)
        {
            references=sources;root=folder;activeRoutes=routes;savedRoutes=routes;phones=Phones.Load(root);Product=Comparison.Last(root);
            Text="同屏比价 · 四平台报价";Font=Ui.Body;BackColor=Ui.Canvas;StartPosition=FormStartPosition.CenterScreen;
            MinimumSize=new Size(1020,620);Size=new Size(1390,846);AutoScaleMode=AutoScaleMode.Dpi;
            var page=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(15,8,15,4)};
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            foreach(int h in new[]{48,49}) page.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
            page.RowStyles.Add(new RowStyle(SizeType.Percent,100));page.RowStyles.Add(new RowStyle(SizeType.Absolute,31));Controls.Add(page);
            var top=Ui.Row();Ui.Flex(top);Ui.Fixed(top,105);Ui.Fixed(top,101);Ui.Fixed(top,126);Ui.Fixed(top,130);
            var brand=Ui.Label("同屏比价",Ui.Teal);brand.Font=new Font(Ui.Body.FontFamily,19,FontStyle.Bold);top.Controls.Add(brand,0,0);
            top.Controls.Add(Ui.Button("手机号设置",94,delegate{EditPhones(this);}),1,0);
            top.Controls.Add(Ui.Button("网络设置",90,delegate{EditRoutes();}),2,0);
            top.Controls.Add(Ui.Button("打开四站网页",119,async delegate{await ShowWorkspace(-1,0);}),3,0);
            top.Controls.Add(Ui.Button("四站同时发码",123,delegate{System.Diagnostics.Process.Start(Application.ExecutablePath,"--sms-login --request=all");}),4,0);page.Controls.Add(top,0,0);
            var search=Ui.Row();Ui.Fixed(search,119);search.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,59));Ui.Fixed(search,95);
            search.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,41));Ui.Fixed(search,121);
            search.Controls.Add(Ui.Label("商品链接 / 名称",Ui.Muted),0,0);
            name=Field("商品链接、分享文本或型号");name.MaxLength=5000;spec=Field("规格及采购数量");spec.Name="ProductSpec";
            search.Controls.Add(name,1,0);search.Controls.Add(Ui.Label("   规格 / 数量",Ui.Muted),2,0);search.Controls.Add(spec,3,0);
            var start=Ui.Button("四站比价",112,delegate{BeginSearch();});Ui.Active(start,true);start.Anchor=AnchorStyles.Right;
            search.Controls.Add(start,4,0);page.Controls.Add(search,0,1);
            name.KeyDown+=EnterSearch;spec.KeyDown+=EnterSearch;
            var split=Ui.Row();split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,62));Ui.Fixed(split,15);split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,38));
            page.Controls.Add(split,0,2);
            var left=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=Padding.Empty,RowCount=2,ColumnCount=1};
            left.RowStyles.Add(new RowStyle(SizeType.Absolute,42));left.RowStyles.Add(new RowStyle(SizeType.Percent,100));split.Controls.Add(left,2,0);
            var tools=Ui.Row();Ui.Flex(tools);Ui.Fixed(tools,94);Ui.Fixed(tools,88);Ui.Fixed(tools,140);
            var browseTitle=Ui.Label("平台网页",Ui.Ink);browseTitle.Font=new Font(Ui.Body.FontFamily,12,FontStyle.Bold);tools.Controls.Add(browseTitle,0,0);
            browseStore=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Anchor=AnchorStyles.Left|AnchorStyles.Right,AccessibleName="浏览平台"};
            foreach(var s in Store.All)browseStore.Items.Add(s.Name);browseStore.SelectedIndex=2;
            browseAccount=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Anchor=AnchorStyles.Left|AnchorStyles.Right,AccessibleName="浏览账号"};
            browseAccount.Items.AddRange(new object[]{"账号 A","账号 B"});browseAccount.SelectedIndex=0;
            tools.Controls.Add(browseStore,1,0);tools.Controls.Add(browseAccount,2,0);
            var pick=Ui.Button("选为比价商品",130,async delegate{await PickCurrent();});Ui.Active(pick,true);pick.Anchor=AnchorStyles.Right;tools.Controls.Add(pick,3,0);
            left.Controls.Add(tools,0,0);browseHost=new Panel{Dock=DockStyle.Fill,BackColor=Color.White,Margin=Padding.Empty};left.Controls.Add(browseHost,0,1);
            browseStore.SelectedIndexChanged+=delegate{if(!changingBrowser)RestoreBrowser();};browseAccount.SelectedIndexChanged+=delegate{if(!changingBrowser)RestoreBrowser();};
            split.Controls.Add(BuildCatalog(),0,0);
            note=Ui.Label("",Ui.Muted);page.Controls.Add(note,0,3);
            if(Product!=null){name.Text=Product.Name;spec.Text=Product.Spec;}
            if(Product!=null&&Product.Picked){browseStore.SelectedIndex=Product.ImageStore;browseAccount.SelectedIndex=Product.ImageAccount;}
            Shown+=delegate{RestoreBrowser();if(Product!=null){SearchAgain(0,-1);SearchAgain(1,-1);}};
            FormClosing+=delegate{closing=true;if(Work!=null){Work.ShuttingDown=true;Work.Close();Work.Dispose();}};
            Draw();
        }
        private static TextBox Field(string label){return new TextBox{AccessibleName=label,Anchor=AnchorStyles.Left|AnchorStyles.Right,Font=new Font(Ui.Body.FontFamily,11), Margin=new Padding(0,0,8,0),MaxLength=160};}
        private void EnterSearch(object s,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;BeginSearch();}}
        internal void Notice(string s){if(!closing)note.Text=s;}
        private void EnsureWork(){if(Work==null){Work=new MarketWorkspace(this,root,activeRoutes);var h=Work.Handle;}}
        internal string AddressFor(int s,int a){
            if(Product==null)return Store.All[s].Home;
            bool picked=Product.Picked&&Product.ImageStore==s;
            string link=picked?Product.ImagePage:Product.MatchedLinks[s];
            if(s==2&&link!=null){
                var pane=Work==null?null:Work.Panes[s,a];
                string current=pane==null?null:pane.CurrentAddress;
                if(Store.SameDetail(Store.All[s],link,current)&&
                    new Uri(current).Query.TrimStart('?').Split('&').Contains("refer_page_name=search_result"))return current;
                if(picked&&a!=Product.ImageAccount)link=Store.DetailAddress(Store.All[s],link);
            }
            return link??Store.All[s].Search(Identity.SearchText(Product.Reference,ProductTitle(),Product.Spec,s==2));
        }
        internal async void RestoreBrowser(){
            if(closing||!Visible||browseStore.SelectedIndex<0||browseAccount.SelectedIndex<0)return;
            try{EnsureWork();await Work.DockFor(browseHost,browseStore.SelectedIndex,browseAccount.SelectedIndex);RefreshSuggestions();}catch(Exception ex){Notice("浏览区启动失败 · "+ex.Message);}
        }
        internal async Task ViewSite(int i,int j,string link){
            try{EnsureWork();changingBrowser=true;browseStore.SelectedIndex=i;browseAccount.SelectedIndex=j;changingBrowser=false;
                if(Work.Visible)Work.Hide();await Work.DockFor(browseHost,i,j);
                Uri uri;if(!String.IsNullOrEmpty(link)&&Store.TryLink(link,out uri)&&Store.For(uri)==Store.All[i])await Work.Navigate(i,j,uri.AbsoluteUri);
                RefreshSuggestions();
            }catch(Exception ex){Notice("商品网页未打开 · "+ex.Message);}finally{changingBrowser=false;}
        }
        internal async void BeginSearch(){
            Uri link;if(Store.TryLink(name.Text,out link)){await LookupLink(link);return;}
            if(name.Text.Length>220||name.Text.TrimStart().StartsWith("http",StringComparison.OrdinalIgnoreCase)){Notice("请粘贴四个平台之一的商品链接，或输入简短的商品名和规格。");return;}
            StartProduct(name.Text,spec.Text);
        }
        internal async Task LookupLink(Uri link){
            int version=++lookupVersion,i=Store.For(link).Index,j=browseAccount.SelectedIndex;
            string listing=DeviceCheck.Listing(Store.All[i],link.AbsoluteUri);
            if(listing.Length>0){
                bool sameItem=Product!=null&&Product.Picked&&Store.SameDetail(Store.All[i],Product.ImagePage,link.AbsoluteUri);
                if(!sameItem||Product.Spec!=spec.Text.Trim()){
                    Product=Comparison.Open(root,sameItem?Product.Name:Store.All[i].Name+"商品 "+listing,spec.Text);
                    if(!Store.SameDetail(Store.All[i],Product.ImagePage,link.AbsoluteUri)){Product.ClearQuotes();Product.Reference=new Identity();Product.ImageUrl="";}
                    Product.Picked=true;Product.ImageStore=i;Product.ImageAccount=j;Product.ImagePage=link.AbsoluteUri;Product.Save();
                }
                for(int s=0;s<4;s++)for(int a=0;a<2;a++){scans[s,a]++;status[s,a]=s==i?"正在查询":"待识别商品";}
                Draw();SearchAgain(1-j,i);RefreshAutomaticReferences();
            }
            await ViewSite(i,j,null);
            if(closing||version!=lookupVersion||Work==null)return;
            var pane=Work.Panes[i,j];if(pane==null||pane.Browser.CoreWebView2==null)return;
            selectingPane=pane;selectingVersion=version;scans[i,j]++;
            var core=pane.Browser.CoreWebView2; bool started=false,cancelled=false,committed=false;ulong navigation=0;
            EventHandler<Microsoft.Web.WebView2.Core.CoreWebView2NavigationStartingEventArgs> starting=delegate(object sender,Microsoft.Web.WebView2.Core.CoreWebView2NavigationStartingEventArgs e){
                if(e.Uri==link.AbsoluteUri)started=true;else if(started&&e.IsUserInitiated&&!e.IsRedirected)cancelled=true;
                if(started){navigation=e.NavigationId;committed=false;}
            };
            EventHandler<Microsoft.Web.WebView2.Core.CoreWebView2ContentLoadingEventArgs> content=delegate(object sender,Microsoft.Web.WebView2.Core.CoreWebView2ContentLoadingEventArgs e){if(started&&e.NavigationId==navigation)committed=true;};
            core.NavigationStarting+=starting;
            core.ContentLoading+=content;
            try{
                Notice("正在读取商品链接…");pane.Open(link.AbsoluteUri,version);
                for(int n=0;n<28;n++){
                    await Task.Delay(300);
                    if(closing||cancelled||version!=lookupVersion||browseStore.SelectedIndex!=i||browseAccount.SelectedIndex!=j)return;
                    Uri current;
                    if(!committed||pane.QueryVersion!=version||!Uri.TryCreate(pane.CurrentAddress,UriKind.Absolute,out current)||!pane.DocumentReady)continue;
                    if(!Store.IsProduct(current)||Store.For(current)!=pane.Market){
                        var gate=await pane.Observe("");
                        if(version!=lookupVersion||closing||cancelled)return;
                        if(gate.status=="待登录"||gate.status=="需平台验证"||gate.status=="平台连接失败"){
                            status[i,j]=gate.status;Draw();Notice(pane.Market.Name+" · "+gate.status+"，请在平台网页继续。");return;
                        }
                        continue;
                    }
                    if(listing!=""&&!Store.SameDetail(pane.Market,link.AbsoluteUri,current.AbsoluteUri)){
                        status[i,j]="详情链接或规格已变化";Draw();Notice("平台跳转到了另一详情链接，请核对商品与规格。");return;
                    }
                    var observed=await pane.Observe("");
                    if(version!=lookupVersion||cancelled||closing||pane.QueryVersion!=version||browseStore.SelectedIndex!=i||browseAccount.SelectedIndex!=j)return;
                    if(pane.CurrentAddress!=current.AbsoluteUri||observed.url!=current.AbsoluteUri||String.IsNullOrWhiteSpace(observed.title)||
                        (String.IsNullOrEmpty(observed.image)&&observed.identity==null&&String.IsNullOrEmpty(observed.amount)))continue;
                    await PickCurrent(observed);return;
                }
                Notice("网页尚未给出明确商品信息。可在平台网页登录、选择规格，再点“选为比价商品”。");
            }catch(Exception ex){if(!closing)Notice("链接读取失败 · "+ex.Message);}finally{
                if(selectingVersion==version)selectingPane=null;
                if(!closing){core.NavigationStarting-=starting;core.ContentLoading-=content;}
            }
        }
        internal async Task PickCurrent(ShopPane.Observation detail=null){
            int version=++lookupVersion;
            int i=browseStore.SelectedIndex,j=browseAccount.SelectedIndex;var p=Work==null?null:Work.Panes[i,j];Uri current;
            if(p==null||!Uri.TryCreate(p.CurrentAddress,UriKind.Absolute,out current)){Notice("请等待商品网页加载。");return;}
            ulong document=p.DocumentId;
            if(!Store.IsProduct(current)){
                try{var cards=await p.Cards();if(version!=lookupVersion||p.DocumentId!=document||p.CurrentAddress!=current.AbsoluteUri)return;
                    if(cards.Length==0){Notice("此处未读到图文商品卡。请滚动到商品列表，或直接打开商品详情。");return;}
                    using(var choose=new CardDialog(p,cards,root,activeRoutes)){if(choose.ShowDialog(this)==DialogResult.OK)PickCard(p,choose.Selected,current);}
                }catch(Exception ex){Notice("商品卡未载入 · "+ex.Message);}return;
            }
            try{
                await p.Browser.CoreWebView2.ExecuteScriptAsync("window.__twinShopManualInput=false");
                var ob=detail??await p.Observe("");
                if(version!=lookupVersion||p.DocumentId!=document||!p.DocumentReady||!IsBrowsed(p))return;
                if(p.CurrentAddress!=current.AbsoluteUri || ob.url!=current.AbsoluteUri || String.IsNullOrWhiteSpace(ob.title)){Notice("详情页还未提供商品信息，请完成平台提示后重试。");return;}
                var prior=Product;
                bool same=prior!=null&&prior.Picked&&Store.SameDetail(p.Market,prior.ImagePage,ob.url);
                bool named=same&&prior.Name!=p.Market.Name+"商品 "+DeviceCheck.Listing(p.Market,ob.url);
                var selected=named?prior:Comparison.Open(root,ob.title.Trim(),same?prior.Spec:"");
                var newReference=ob.identity??(same?prior.Reference:new Identity());
                if(!selected.Picked||!Store.SameDetail(p.Market,selected.ImagePage,ob.url)||
                    Identity.Compare(selected.Reference,selected.Terms,newReference,ob.title).StartsWith("排除"))selected.ClearQuotes();
                if(same)for(int a=0;a<2;a++){
                    var q=prior.Prices[i,a];
                    if(q!=null&&Store.SameDetail(p.Market,q.Link,ob.url)&&!Identity.Compare(newReference,ob.title,q.Identity,q.Name).StartsWith("排除"))selected.Prices[i,a]=q;
                }
                selected.Reference=newReference;
                Product=selected;selected.Picked=true;selected.ImageStore=i;selected.ImageAccount=j;selected.ImagePage=ob.url;selected.ImageUrl=p.Market.AllowsPhoto(ob.image)?ob.image:"";selected.Save();
                name.Text=selected.Name;spec.Text=selected.Spec;
                for(int s=0;s<4;s++)for(int a=0;a<2;a++){scans[s,a]++;status[s,a]=null;}
                for(int s=0;s<4;s++)for(int a=0;a<2;a++)if(i!=s||a!=j)SearchAgain(a,s);
                p.UseCurrentDocument(version);
                ReadPage(p,ob);Draw();RefreshAutomaticReferences();Notice("已选此商品，其他平台正在查询同款。");
            }catch(Exception ex){Notice("选定商品失败 · "+ex.Message);}
        }
        internal void PickCard(ShopPane pane,ShopPane.Observation card,Uri page){
            lookupVersion++;
            if(pane.CurrentAddress!=page.AbsoluteUri||Store.For(page)!=pane.Market||!pane.Market.AllowsPhoto(card.image)){Notice("平台网页已变化，请重新选取商品。");return;}
            Uri item;bool detailed=Store.TryLink(card.url,out item)&&Store.For(item)==pane.Market&&Store.IsProduct(item);
            var d=Comparison.Open(root,card.title,"");
            string chosen=detailed?item.AbsoluteUri:page.AbsoluteUri;
            if(d.Picked!=detailed || (detailed?!Store.SameDetail(pane.Market,d.ImagePage,chosen):d.ImagePage!=chosen||d.ImageUrl!=card.image)){d.ClearQuotes();d.Reference=new Identity();}
            d.Picked=detailed;d.ImagePage=chosen;d.ImageUrl=card.image;d.ImageStore=pane.Market.Index;d.ImageAccount=pane.Account=="A"?0:1;d.Save();
            Product=d;name.Text=d.Name;spec.Text=d.Spec;
            for(int s=0;s<4;s++)for(int j=0;j<2;j++){scans[s,j]++;status[s,j]=null;}
            for(int s=0;s<4;s++)for(int a=0;a<2;a++)if(s!=d.ImageStore||a!=d.ImageAccount||detailed)SearchAgain(a,s);
            Draw();RefreshAutomaticReferences();Notice(detailed?"已按所选商品查询，详情规格仍需核对。":"已选此卡的实物图。列表未公开详情链接，可继续查找同款。");
        }
        internal void StartProduct(string title,string variant)
        {
            lookupVersion++;
            if(String.IsNullOrWhiteSpace(title)){Notice("先填商品名称或型号，再开始四站比价。");name.Focus();return;}
            try {
                Product=Comparison.Open(root,title,variant);name.Text=Product.Name;spec.Text=Product.Spec;
                if(Identity.Barcode(title)!=""&&String.IsNullOrEmpty(Product.Reference.gtin)){Product.Reference.gtin=title.Trim();Product.Save();}
                for(int i=0;i<4;i++)for(int j=0;j<2;j++){scans[i,j]++;status[i,j]=null;}
                var selected=Product;int version=lookupVersion;
                Notice("正在查询四个平台，已有报价先显示。");Draw();
                BeginInvoke(new Action(delegate{
                    if(closing||version!=lookupVersion||Product!=selected)return;
                    SearchAgain(0,-1);SearchAgain(1,-1);RefreshAutomaticReferences();
                }));
            }catch(Exception ex){Notice(ex.Message);}
        }
        internal async void SearchAgain(int a,int which)
        {
            try{EnsureWork();var tasks=new System.Collections.Generic.List<Task>();
                for(int i=0;i<4;i++)if(which<0||i==which){
                    var pane=Work.Panes[i,a];
                    // Only freeze on official verification/risk pages. Login may be left by an explicit 四站比价.
                    if(i==2&&pane!=null&&(Store.IsPddVerification(pane.CurrentAddress)||Store.IsPddRisk(pane.CurrentAddress))){
                        string reason=Store.PddChallengeStatus(pane.CurrentAddress);
                        status[2,a]=reason;
                        pddScans[a]=new PddScan{Version=lookupVersion,Query=Product==null?null:Identity.SearchText(Product.Reference,ProductTitle(),Product.Spec,true),Finished=true};
                        pane.UseCurrentDocument(-1);
                        Notice("拼多多 账号 "+pane.Account+" · "+reason+"（已停止自动刷新）。");
                        continue;
                    }
                    status[i,a]="正在查询";var q=Product==null?null:Product.Prices[i,a];if(q!=null)q.SeenThisRun=false;
                    triedListPrice[i,a]=false;
                    if(i==2){
                        pddScans[a]=new PddScan{Version=lookupVersion,Query=Product==null?null:Identity.SearchText(Product.Reference,ProductTitle(),Product.Spec,true)};
                        if(Product!=null)CheckPddDeadline(a,pddScans[a],Product);
                    }
                    if(i==1)CheckTaoDeadline(a,++taoRequests[a],Product,lookupVersion);
                    tasks.Add(Work.Navigate(i,a,AddressFor(i,a),Product==null?-1:lookupVersion));
                }
                Draw();if(tasks.Count>0)await Task.WhenAll(tasks);
            }catch(Exception ex){Notice("网页启动失败 · "+ex.Message);}
        }
        internal async Task ShowWorkspace(int i,int a)
        {
            try{EnsureWork();await Work.OpenFor(i,a);}catch(Exception ex){Notice("平台网页未打开 · "+ex.Message);}
        }
        internal void Changed(ShopPane p){ReadPage(p,null);}
        private static bool IsHaltStatus(string reason){
            return reason=="需平台验证"||reason=="待登录"||reason=="平台连接失败";
        }
        private void FinishPdd(int account,PddScan scan,string reason){
            scan.Finished=true;scan.Pending=false;
            status[2,account]=reason;
            if(Work!=null){
                var pane=Work.Panes[2,account];
                if(pane!=null){
                    scan.FinishedDocument=pane.DocumentId;scan.FinishedAddress=pane.CurrentAddress;
                    pane.UseCurrentDocument(-1);
                }
            }
            Draw();
            if(IsHaltStatus(reason))Notice("拼多多 账号 "+(account==0?"A":"B")+" · "+reason+"（已停止自动刷新）。");
        }
        private async void CheckPddDeadline(int account,PddScan scan,Comparison product){
            await Task.Delay(100000);
            if(closing||product!=Product||scan!=pddScans[account]||scan.Version!=lookupVersion||scan.Finished)return;
            var pane=Work.Panes[2,account];
            string detail=product.MatchedLinks[2]??scan.ExpectedLink;
            bool onDetail=pane!=null&&!String.IsNullOrEmpty(detail)&&Store.SameDetail(pane.Market,detail,pane.CurrentAddress);
            string reason=pane!=null&&Store.IsPddChallenge(pane.CurrentAddress)?Store.PddChallengeStatus(pane.CurrentAddress):
                scan.LastMiss??(pane==null||pane.Browser.CoreWebView2==null?"平台网页未能启动":
                pane.NavigationFailure!=null?"平台连接失败":onDetail?PddMissingDetail:scan.Pending?"候选详情跳转未完成":"查询未完成，可重新比价");
            FinishPdd(account,scan,reason);
        }
        private void RepeatActiveSearches(int store){
            if(Work==null)return;
            for(int account=0;account<2;account++){
                var pane=Work.Panes[store,account];
                if(pane==null||!pane.HasQuery(lookupVersion))continue;
                if(store==2&&(IsHaltStatus(status[2,account])||Store.IsPddChallenge(pane.CurrentAddress)))continue;
                SearchAgain(account,store);
            }
        }
        private async void CheckTaoDeadline(int account,int request,Comparison product,int version){
            await Task.Delay(20000);
            if(closing||request!=taoRequests[account]||product!=Product||version!=lookupVersion)return;
            if(new[]{"正在查询","等待网页","等待页面加载","已自动选中 · 正在读取详情","打开同一商品详情"}.Contains(status[1,account])){
                status[1,account]="读取超时，可重新比价";Draw();
            }
        }
        private async void AlignPeer(Comparison product,int i,int account,string link,int version){
            // Let the other session read its own search-card price first.
            var peerScan=i==2?pddScans[1-account]:null;
            await Task.Delay(7500);
            if(closing||Work==null||Product!=product||version!=lookupVersion||product.MatchedLinks[i]!=link)return;
            var peer=Work.Panes[i,1-account];Uri page;
            if(peer==null||!peer.DocumentReady||IsHaltStatus(status[i,1-account])||
                (i==2&&Store.IsPddChallenge(peer.CurrentAddress)))return;
            if(!Uri.TryCreate(peer.CurrentAddress,UriKind.Absolute,out page))return;
            if(i==2){
                if(peerScan==pddScans[1-account])AlignPddPeer(1-account,peer,link,version);
            }else if(peer.QueryVersion==version&&peer.Market.IsSearch(page))peer.Open(link,version);
        }
        private void AlignPddPeer(int account,ShopPane peer,string link,int version){
            var scan=pddScans[account];
            if(peer==null||!peer.DocumentReady||scan.Version!=version||IsHaltStatus(status[2,account])||
                Store.IsPddChallenge(peer.CurrentAddress))return;
            if(Product!=null&&Product.Prices[2,account]!=null)return;
            bool same=Store.SameDetail(peer.Market,peer.CurrentAddress,link);
            if(same&&UnavailablePddOffer(status[2,account]))return;
            if(scan.Finished){
                // Same confirmed goods with no offer: re-observe even if AutoOpens is burned
                // or FinishedAddress/Document were never stamped (bare probe.Finished=true).
                if(same){
                    if(scan.SoftRetry>=2)return;
                    scan.SoftRetry++;
                    scan.Finished=false;
                    peer.UseCurrentDocument(version);
                    ReadPage(peer,null);
                    return;
                }
                if(scan.AutoOpens>=3)return;
                if(scan.FinishedAddress!=peer.CurrentAddress||scan.FinishedDocument!=peer.DocumentId)return;
                scan.Finished=false;
            }else if(same){
                if(peer.QueryVersion!=version){
                    peer.UseCurrentDocument(version);
                    ReadPage(peer,null);
                }
                return;
            }else if(peer.QueryVersion!=version)return;
            OpenPddMatch(account,peer,link,version);
        }
        private void OpenPddMatch(int account,ShopPane pane,string link,int version){
            var scan=pddScans[account];
            if(scan.Finished||scan.Version!=version||IsHaltStatus(status[2,account])||Store.IsPddChallenge(pane.CurrentAddress))return;
            if(scan.AutoOpens>=3){FinishPdd(account,scan,"同款详情反复回到搜索页");return;}
            scan.AutoOpens++;
            status[2,account]="打开同一商品详情";Draw();
            pane.Open(link,version);
        }
        private static bool CompatiblePddProof(string saved,string observed){
            return !String.IsNullOrEmpty(observed)&&(saved==observed||saved=="title:single"||observed=="title:single");
        }
        private bool SelectListing(Comparison product,int i,int account,string link,string title,string variant=null){
            if(i==2&&(String.IsNullOrEmpty(variant)||(product.MatchedLinks[i]!=null&&!CompatiblePddProof(product.PddVariant,variant))))return false;
            if(product.MatchedLinks[i]!=null){
                bool already=Store.SameDetail(Store.All[i],product.MatchedLinks[i],link);
                // Rematch on an already-chosen PDD link must still pull an unpaid peer.
                if(already&&i==2&&product.Prices[i,1-account]==null)AlignPeer(product,i,account,link,lookupVersion);
                return already;
            }
            for(int j=0;j<2;j++){
                var old=product.Prices[i,j];
                if(old!=null&&old.Confirmed&&!Store.SameDetail(Store.All[i],old.Link,link))return false;
            }
            product.MatchedLinks[i]=link;product.MatchedTitles[i]=title;
            if(i==2)product.PddVariant=variant;
            bool firstTitle=!product.Picked&&product.AutoTitle==""&&product.CatalogTitle=="";
            if(firstTitle)product.AutoTitle=title;
            for(int j=0;j<2;j++){
                var old=product.Prices[i,j];
                if(old!=null&&!Store.SameDetail(Store.All[i],old.Link,link))product.Prices[i,j]=null;
            }
            product.Save();AlignPeer(product,i,account,link,lookupVersion);
            if(firstTitle)for(int s=0;s<4;s++)if(s!=i)RepeatActiveSearches(s);
            return true;
        }
        private async void ReadPage(ShopPane p,ShopPane.Observation first)
        {
            if(closing||p==null||p.Market==null||!p.DocumentReady)return;
            if(selectingPane==p&&selectingVersion==lookupVersion)return;
            if(IsBrowsed(p))RefreshSuggestions();
            if(Product==null)return;
            int i=p.Market.Index,j=p.Account=="A"?0:1;
            var pdd=i==2?pddScans[j]:null;
            if(pdd!=null&&pdd.Version==lookupVersion){
                if(pdd.Finished)return;
                // An official challenge can arrive through a client-side redirect that ends query ownership.
                if(Store.IsPddChallenge(p.CurrentAddress)){FinishPdd(j,pdd,Store.PddChallengeStatus(p.CurrentAddress));return;}
            }
            if(p.QueryVersion!=lookupVersion)return;
            int serial=++scans[i,j],version=lookupVersion;var product=Product;ulong document=p.DocumentId;
            try{
                foreach(int delay in new[]{0,250,750,1800,3500,5500}) {
                    if(delay>0)await Task.Delay(delay);
                    if(closing||version!=lookupVersion||p.QueryVersion!=version||serial!=scans[i,j]||product!=Product||!p.DocumentReady||p.DocumentId!=document)return;
                    string where=p.CurrentAddress;
                    string title=ProductTitle(),terms=(title+" "+product.Spec).Trim();
                    var probe=i==2?pddScans[j]:null;
                    var ob=first;first=null;
                    if(ob==null){
                        var reading=p.Observe(title,product.Reference,product.Spec,product.MatchedLinks[i],product.RejectedLinks,probe==null?null:probe.Tried,true);
                        if(i==1&&await Task.WhenAny(reading,Task.Delay(12000))!=reading)
                            ob=new ShopPane.Observation{status="读取超时，可重新比价"};
                        else ob=await reading;
                    }
                    if(closing||version!=lookupVersion||p.QueryVersion!=version||serial!=scans[i,j]||product!=Product||where!=p.CurrentAddress||!p.DocumentReady||p.DocumentId!=document)return;
                    if(ob.status=="浏览中"){p.UseCurrentDocument(-1);return;}
                    if(probe!=null&&(probe!=pddScans[j]||probe.Finished))return;
                    if(title!=ProductTitle())continue;
                    status[i,j]=ob.status;
                    if(probe!=null){
                        if(ob.cardSummary!=null)probe.Cards=ob.cardSummary;
                        if(IsHaltStatus(ob.status)||(UnavailablePddOffer(ob.status)&&(!probe.Pending||product.MatchedLinks[i]!=null))){
                            FinishPdd(j,probe,ob.status);return;
                        }
                    }
                    if(ob.status=="读取超时，可重新比价"){Draw();return;}
                    Uri current;
                    if(!Uri.TryCreate(where,UriKind.Absolute,out current))return;
                    bool search=p.Market.IsSearch(current);
                    string chosen=product.MatchedLinks[i];
                    bool referencePage=product.Picked&&product.ImageStore==i;
                    if(i==2&&!referencePage&&search){
                        var query=System.Text.RegularExpressions.Regex.Match(current.Query,@"[?&]search_key=([^&]*)");
                        if(!query.Success||Uri.UnescapeDataString(query.Groups[1].Value.Replace("+"," "))!=probe.Query)return;
                        if(ob.status=="待登录"||ob.status=="需平台验证"||ob.status=="平台连接失败"){Draw();return;}
                        if(chosen!=null){OpenPddMatch(j,p,chosen,version);return;}
                        if(probe.Tried.Count>=3||probe.AutoOpens>=3){FinishPdd(j,probe,probe.LastMiss??"候选详情未核实同款");return;}
                        if(ob.status=="待核候选"&&probe.Tried.Add(ShopPane.CardKey(ob,ob.url))){
                            probe.Pending=true;probe.ExpectedLink=ob.url;probe.AutoOpens++;status[i,j]="正在核对拼多多商品详情";Draw();
                            if(ob.url!=null){p.Open(ob.url,version);return;}
                            if(await p.OpenResultCard(ob,version,()=>!closing&&Product==product&&lookupVersion==version&&pddScans[j]==probe&&!probe.Finished))return;
                            if(!closing&&probe==pddScans[j]&&!probe.Finished&&product==Product&&version==lookupVersion&&
                                p.DocumentReady&&!p.HasQuery(version)){
                                FinishPdd(j,probe,"候选详情跳转未完成");return;
                            }
                            if(closing||serial!=scans[i,j]||probe!=pddScans[j]||where!=p.CurrentAddress||product!=Product||version!=lookupVersion||p.QueryVersion!=version||document!=p.DocumentId||!p.DocumentReady)return;
                            probe.Pending=false;
                            if(probe.LastMiss==null)probe.LastMiss="候选卡未能打开详情";
                        }
                        if(delay==5500){
                            string reason=probe.LastMiss??(probe.Tried.Count>0?"候选详情未核实同款":"尚无可核实的同款");
                            if(probe.Tried.Count==0&&!String.IsNullOrEmpty(probe.Cards))
                                reason=reason+" · "+probe.Cards;
                            FinishPdd(j,probe,reason);
                            return;
                        }
                        Draw();continue;
                    }
                    if(search&&!referencePage){
                        if(ob.status=="搜索参考"){
                            if(ob.url!=null&&SelectListing(product,i,j,ob.url,ob.title)){
                                chosen=product.MatchedLinks[i];
                                decimal listPrice;
                                if(DeviceCheck.TryAmount(ob.amount,out listPrice) && (product.Prices[i,j]==null||!product.Prices[i,j].Confirmed)){
                                    triedListPrice[i,j]=true;
                                    product.Prices[i,j]=new Offer{Amount=listPrice,Name=ob.title,Link=chosen,Basis="搜索参考",At=Comparison.Now(),
                                        Identity=ob.identity??new Identity(),MatchNote="自动选中 · 同一商品链接，列表标价",Route=j==0?activeRoutes.A:activeRoutes.B,SeenThisRun=true};
                                    product.Save();
                                }
                                if(product.ImageUrl.Length==0&&p.Market.AllowsPhoto(ob.image)){
                                    product.ImageStore=i;product.ImageAccount=j;product.ImagePage=chosen;product.ImageUrl=ob.image;product.Save();
                                }
                                status[i,j]="已自动选中 · 正在读取详情";Draw();p.Open(chosen,version);return;
                            }
                        }
                        if(chosen!=null&&delay==5500){status[i,j]="打开同一商品详情";Draw();p.Open(chosen,version);return;}
                        Draw();continue;
                    }
                    string evidence=(ob.title+" "+ob.variant).Trim();
                    bool priceOnly=i==2&&ob.skuProof=="title:single";
                    if(i==2&&!priceOnly&&!String.IsNullOrEmpty(ob.skuProof))
                        evidence=Identity.PddEdgeEvidence(evidence,Identity.WantedColour(product.Reference,title,product.Spec));
                    bool sameSavedTitle=i==2&&!String.IsNullOrWhiteSpace(ob.title)&&ob.title==product.MatchedTitles[i]&&
                        Store.SameDetail(p.Market,chosen,where);
                    bool matchesDetail=!String.IsNullOrEmpty(ob.amount)&&
                        Identity.AutoScore(product.Reference,title,product.Spec,ob.identity,evidence,priceOnly,sameSavedTitle)>=(priceOnly?40:1);
                    if(i==2&&!referencePage&&probe.Pending&&Store.For(current)==p.Market&&Store.IsProduct(current)){
                        string cardLink=Store.DetailAddress(p.Market,where);
                        if(chosen!=null&&!Store.SameDetail(p.Market,chosen,where)){
                            probe.Pending=false;
                            OpenPddMatch(j,p,chosen,version);return;
                        }
                        if(cardLink!=null&&(chosen!=null||probe.ExpectedLink==null||Store.SameDetail(p.Market,probe.ExpectedLink,cardLink))&&
                            (ob.status=="详情参考"||priceOnly)&&matchesDetail&&SelectListing(product,i,j,cardLink,ob.title,ob.skuProof)){
                            probe.Pending=false;
                            chosen=product.MatchedLinks[i];
                            AlignPddPeer(1-j,Work.Panes[i,1-j],chosen,version);
                        }else{
                            if(ob.status=="待登录"||ob.status=="需平台验证"||ob.status=="平台连接失败"){Draw();return;}
                            string colour=Identity.WantedColour(product.Reference,title,product.Spec);
                            probe.LastMiss=UnavailablePddOffer(ob.status)?ob.status:PddMissingDetail;
                            status[i,j]=probe.LastMiss;Draw();
                            if(delay>=3500){
                                probe.Pending=false;
                                if(chosen==null&&probe.Tried.Count<3&&probe.SearchBounces<2&&probe.AutoOpens<3){
                                    if(probe.SearchBounces==0&&!String.IsNullOrWhiteSpace(colour)){
                                        string trim=colour.Length>2&&colour.EndsWith("边")?colour.Substring(colour.Length-2):colour;
                                        if(probe.Query.IndexOf(trim,StringComparison.OrdinalIgnoreCase)<0)probe.Query+=" "+trim;
                                    }
                                    probe.SearchBounces++;probe.AutoOpens++;
                                    status[i,j]="换候选继续核对";Draw();
                                    p.Open(p.Market.Search(probe.Query),version);return;
                                }
                                // Already matched: empty/slow DOM must not stop at 3.5s — wait full budget.
                                if(chosen!=null&&delay<5500){Draw();continue;}
                                FinishPdd(j,probe,probe.LastMiss??"候选详情未核实同款");
                                // Peer already priced on this goods: one soft re-read of this account.
                                if(chosen!=null&&product.Prices[i,1-j]!=null&&Store.SameDetail(p.Market,chosen,where))
                                    AlignPddPeer(j,p,chosen,version);
                                return;
                            }
                            continue;
                        }
                    }
                    string match=Identity.Compare(product.Reference,terms,ob.identity,i==2&&!String.IsNullOrEmpty(ob.skuProof)?evidence:ob.title);
                    if(ob.status=="已选商品 · 详情规格不符")match="排除 · 已选规格不同";
                    if(ob.url!=null&&match.StartsWith("排除")){
                        if(i==2&&chosen!=null&&Store.SameDetail(p.Market,chosen,ob.url)){
                            FinishPdd(j,probe,"此账号详情规格不符");return;
                        }
                        if(chosen!=null&&Store.SameDetail(p.Market,chosen,ob.url)){
                            if(Enumerable.Range(0,2).Any(a=>product.Prices[i,a]!=null&&product.Prices[i,a].Confirmed)){
                                status[i,j]=match;Draw();return;
                            }
                            product.RejectedLinks.Add(chosen);product.MatchedLinks[i]=null;product.MatchedTitles[i]=null;
                            for(int k=0;k<2;k++)if(product.Prices[i,k]!=null&&!product.Prices[i,k].Confirmed)product.Prices[i,k]=null;
                            product.Save();RepeatActiveSearches(i);return;
                        }
                        var previous=product.Prices[i,j];
                        if(previous!=null && !previous.Confirmed && previous.Link==ob.url){product.Prices[i,j]=null;product.Save();}
                        status[i,j]=match;Draw();return;
                    }
                    bool matches=title.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries).All(t=>(ob.title??"").IndexOf(t,StringComparison.OrdinalIgnoreCase)>=0);
                    Uri photoPage;
                    if(p.Market.AllowsPhoto(ob.image)&&Uri.TryCreate(ob.url,UriKind.Absolute,out photoPage)&&Store.For(photoPage)==p.Market &&
                        ((product.Picked&&i==product.ImageStore&&j==product.ImageAccount&&product.ImagePage==ob.url) ||
                         (!product.Picked&&product.ImageUrl.Length==0&&matches))){
                        if(product.ImageUrl!=ob.image){product.ImageUrl=ob.image;product.ImagePage=ob.url;product.ImageStore=i;product.ImageAccount=j;product.Save();}
                    }
                    decimal value;Uri uri;
                    if(Decimal.TryParse(ob.amount,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value)&&value>0&&
                       Uri.TryCreate(ob.url,UriKind.Absolute,out uri)&&Store.For(uri)==p.Market) {
                        var known=product.Prices[i,j];
                        bool pinned=referencePage;
                        if(pinned&&!Store.SameDetail(p.Market,product.ImagePage,ob.url))status[i,j]="其他商品或规格";
                        else if(i==2&&chosen!=null&&!CompatiblePddProof(product.PddVariant,ob.skuProof))status[i,j]="此账号详情规格不符";
                        else if(chosen!=null && (!Store.SameDetail(p.Market,chosen,ob.url)||!matchesDetail))status[i,j]="已选商品 · 详情规格待核";
                        else if(!pinned&&chosen==null)status[i,j]="尚无明确同款";
                        else if(known==null||!known.Confirmed){
                            if(i==2&&chosen!=null&&product.PddVariant=="title:single"&&!priceOnly)product.PddVariant=ob.skuProof;
                            product.Prices[i,j]=new Offer{Amount=value,Name=ob.title,Link=chosen??uri.AbsoluteUri,Basis=ob.status,At=Comparison.Now(),Identity=ob.identity??new Identity(),MatchNote=chosen==null?match:"自动选中 · "+match+(i==2?" · "+(priceOnly?ob.status:ob.variant??ob.skuProof):""),Route=j==0?activeRoutes.A:activeRoutes.B,SeenThisRun=true};
                            product.Save();
                            if(probe!=null)probe.Finished=true;
                            if(i==2&&product.Prices[i,1-j]==null&&!String.IsNullOrEmpty(chosen)&&Work!=null)
                                AlignPddPeer(1-j,Work.Panes[i,1-j],chosen,version);
                            Draw();return;
                        }
                        if(probe!=null)FinishPdd(j,probe,status[i,j]);
                        else Draw();
                        return;
                    }
                    if(i!=2&&delay>=1800 && ob.status=="请核对规格价"&&chosen!=null&&!triedListPrice[i,j]&&Store.SameDetail(p.Market,where,chosen)){
                        var last=product.Prices[i,j];
                        if(last==null||(!last.Confirmed&&!last.SeenThisRun)){
                            triedListPrice[i,j]=true;p.Open(p.Market.Search(Identity.SearchText(product.Reference,title,product.Spec)),version);return;
                        }
                    }
                    if(delay==5500 && ob.status=="等待页面加载")status[i,j]="搜索页尚无报价";
                    if(probe!=null&&delay==5500){
                        string miss=Store.IsProduct(current)?PddMissingDetail:status[i,j];
                        FinishPdd(j,probe,miss);
                        if(i==2&&miss==PddMissingDetail&&!String.IsNullOrEmpty(chosen)&&product.Prices[i,1-j]!=null&&
                           Store.SameDetail(p.Market,chosen,where))AlignPddPeer(j,p,chosen,version);
                        return;
                    }
                    Draw();if(ob.status=="待登录"||ob.status=="需平台验证"||ob.status=="平台连接失败")return;
                }
            }catch(Exception ex){if(!closing&&serial==scans[i,j]&&p.QueryVersion==version&&version==lookupVersion&&document==p.DocumentId){status[i,j]="暂未取得报价";Draw();Notice(p.Market.Name+" · "+ex.Message);}}
        }
        private void EditReference()
        {
                if(Product==null){Notice("请先选定或输入一个商品。");return;}
                using(var edit=new IdentityDialog("基准商品标识",Product.Reference)){
                    if(edit.ShowDialog(this)!=DialogResult.OK)return;
                    if(System.Xml.Linq.XNode.DeepEquals(Product.Reference.Xml("id"),edit.Value.Xml("id")))return;
                    lookupVersion++;Product.Reference=edit.Value;
                    Array.Clear(Product.MatchedLinks,0,4);Array.Clear(Product.MatchedTitles,0,4);Product.RejectedLinks.Clear();
                    Array.Clear(Product.Devices,0,Product.Devices.Length);
                    for(int s=0;s<4;s++)for(int a=0;a<2;a++){var q=Product.Prices[s,a];if(q==null)continue;
                        string m=Identity.Compare(Product.Reference,Product.Terms,q.Identity,q.Name);
                        if(m.StartsWith("排除")){Product.Prices[s,a]=null;status[s,a]=m;}else{q.MatchNote=m;q.TermsChecked=false;}
                    }
                    Product.Save();Draw();SearchAgain(0,-1);SearchAgain(1,-1);RefreshAutomaticReferences();Notice("正在按新的规格重新选择同款。");
                }
        }
        internal void Confirm(int i,int j)
        {
            if(Product==null){Notice("请输入商品名称，再核对各平台报价。");return;}
            using(var dlg=new QuoteDialog(Product,Store.All[i],j,Work)) {
                if(dlg.ShowDialog(Work!=null&&Work.Visible?(IWin32Window)Work:this)!=DialogResult.OK)return;
                if(Product.Picked&&Product.ImageStore==i&&!Store.SameDetail(Store.All[i],Product.ImagePage,dlg.Value.Link)){Notice("商品或规格链接有变化，请重新选择该商品再核价。");return;}
                try{dlg.Value.Route=dlg.Account==0?activeRoutes.A:activeRoutes.B;dlg.Value.SeenThisRun=true;
                    Product.Prices[i,dlg.Account]=dlg.Value;Product.Save();Draw();Notice(Store.All[i].Name+"报价已保存。");}
                catch(Exception err){Notice("保存失败 · "+err.Message);}
            }
        }
        internal void EditPhones(IWin32Window parent){
            using(var d=new PhoneDialog(phones)){if(d.ShowDialog(parent)!=DialogResult.OK)return;
                try{d.Value.Save(root);phones=d.Value;Notice("手机号已保存在本机。");}catch(Exception ex){MessageBox.Show(parent,ex.Message,"保存失败");}}
        }
        private void EditRoutes(){
            using(var d=new NetworkDialog(savedRoutes)){if(d.ShowDialog(this)!=DialogResult.OK)return;
                try{d.Value.Save(root);savedRoutes=d.Value;Notice("网络设置已保存，下次启动生效。");}catch(Exception ex){Notice(ex.Message);}}
        }
        internal async void PhoneAction(ShopPane p,bool send)
        {
            int i=p.Market.Index,j=p.Account=="A"?0:1;
            if(busy[i,j])return;
            string number=j==0?phones.A:phones.B;
            if(number.Length==0){EditPhones(Work);number=j==0?phones.A:phones.B;if(number.Length==0)return;}
            if(send && (DateTime.UtcNow-lastSend[i,j]).TotalSeconds<60){p.Status("请等待平台倒计时后重试");return;}
            busy[i,j]=true;
            try{
                var r=await p.UsePhone(number,send);
                if(r=="clicked"){lastSend[i,j]=DateTime.UtcNow;p.Status("已点击发送，请以平台提示为准");}
                else if(r=="filled")p.Status("手机号已填写");
                else if(r=="noButton")p.Status("已填号码；请在网页完成所需操作并点击发送");
                else p.Status("请先点登录，并在官方页面选择短信登录");
            }catch(Exception e){p.Status("请在官方登录页操作 · "+e.Message);}finally{busy[i,j]=false;}
        }
    }
}
