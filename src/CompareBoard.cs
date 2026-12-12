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
        private readonly SellerLookup companies;
        private readonly Dictionary<string,Task<PublicCompany>> pendingCompanies=new Dictionary<string,Task<PublicCompany>>(StringComparer.Ordinal);
        private bool companyLookupReady;
        private readonly Routes activeRoutes;
        private Routes savedRoutes;
        private Phones phones;
        internal Comparison Product;
        internal MarketWorkspace Work;
        private readonly TextBox name, spec;
        private readonly Label note;
        private readonly Panel browseHost;
        private readonly Label browserHint;
        private readonly ComboBox browseStore,browseAccount;
        private bool changingBrowser;
        private int lookupVersion;
        private ShopPane selectingPane;
        private int selectingVersion;
        private readonly string[,] status=new string[4,2];
        private readonly int[,] scans=new int[4,2];
        private readonly int[,] sellerRuns=new int[4,2];
        private readonly int[,] sellerReadRuns=new int[4,2];
        private readonly ulong[,] sellerReadDocuments=new ulong[4,2];
        private readonly string[,] sellerReadStatus=new string[4,2];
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
        private readonly bool[,] triedListPrice=new bool[4,2];
        private readonly bool[,] openedPeerDetail=new bool[4,2];
        private readonly bool[,] busy=new bool[4,2];
        private readonly DateTime[,] lastSend=new DateTime[4,2];
        private readonly ToolTip tips=new ToolTip();
        private bool closing;
        private static readonly Color[] Brands={Color.FromArgb(186,32,48),Color.FromArgb(183,70,8),Color.FromArgb(174,32,75),Color.FromArgb(167,68,9)};

        internal CompareBoard(string folder,Routes routes):this(folder,routes,new ReferencePrices()){}
        internal CompareBoard(string folder,Routes routes,ReferencePrices sources,SellerLookup companies=null)
        {
            references=sources;this.companies=companies??new SellerLookup();root=folder;activeRoutes=routes;savedRoutes=routes;phones=Phones.Load(root);
            this.companies.AttachRegistry(this,root);
            Text="同屏比价 · 1688 找厂与四站比价";Font=Ui.Body;BackColor=BoardStyle.Paper;StartPosition=FormStartPosition.CenterScreen;
            try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            SuspendLayout();AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
            MinimumSize=new Size(1020,620);Size=new Size(1390,872);
            var page=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(18,4,18,3)};
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            foreach(int h in new[]{58,60}) page.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
            page.RowStyles.Add(new RowStyle(SizeType.Percent,100));page.RowStyles.Add(new RowStyle(SizeType.Absolute,29));Controls.Add(page);
            var top=Ui.Row();Ui.Fixed(top,49);Ui.Flex(top);Ui.Fixed(top,100);Ui.Fixed(top,105);Ui.Fixed(top,100);Ui.Fixed(top,122);Ui.Fixed(top,114);
            var mark=new Panel{Size=new Size(39,39),Margin=Padding.Empty,Anchor=AnchorStyles.Left};
            mark.Paint+=BoardStyle.DrawMark;top.Controls.Add(mark,0,0);
            var brand=BoardStyle.Label("同屏比价",BoardStyle.Text,new Font(Ui.Body.FontFamily,17,FontStyle.Bold));top.Controls.Add(brand,1,0);
            var restore=BoardStyle.Button("上次比价",92,delegate{RestoreComparison();});restore.Name="LastComparison";
            top.Controls.Add(restore,2,0);
            top.Controls.Add(BoardStyle.Button("手机号设置",97,delegate{EditPhones(this);}),3,0);
            top.Controls.Add(BoardStyle.Button("网络设置",92,delegate{EditRoutes();}),4,0);
            top.Controls.Add(BoardStyle.Button("打开四站网页",114,async delegate{await ShowWorkspace(-1,0);}),5,0);
            top.Controls.Add(BoardStyle.Button("四站同时发码",114,delegate{System.Diagnostics.Process.Start(Application.ExecutablePath,"--sms-login --request=all");}),6,0);page.Controls.Add(top,0,0);
            var search=BoardStyle.Row();search.Padding=new Padding(17,7,10,7);BoardStyle.Surface(search,Color.White);
            search.TabIndex=0;top.TabIndex=1;
            Ui.Fixed(search,76);search.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,60));Ui.Fixed(search,98);
            search.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,40));Ui.Fixed(search,126);Ui.Fixed(search,109);
            search.Controls.Add(BoardStyle.Label("商品搜索",BoardStyle.Sub,BoardStyle.Bold),0,0);
            name=Field("商品链接、分享文本或型号");name.MaxLength=5000;spec=Field("规格及采购数量");spec.Name="ProductSpec";
            search.Controls.Add(SearchField(name,"粘贴商品链接或输入商品名、型号"),1,0);
            var caption=BoardStyle.Label("规格 / 数量",BoardStyle.Sub,BoardStyle.Bold);caption.TextAlign=ContentAlignment.MiddleCenter;
            search.Controls.Add(caption,2,0);search.Controls.Add(SearchField(spec,"颜色、型号或件数"),3,0);
            var start=BoardStyle.Button("四站比价",101,delegate{BeginSearch();});start.Height=39;start.Anchor=AnchorStyles.Right;
            start.Name="CompareAll";search.Controls.Add(start,5,0);
            var factorySearch=BoardStyle.Primary("1688 找厂",114,async delegate{await FindSuppliers();});
            factorySearch.Name="FindSuppliers";factorySearch.Height=39;factorySearch.Anchor=AnchorStyles.Right;
            search.Controls.Add(factorySearch,4,0);page.Controls.Add(search,0,1);
            name.KeyDown+=EnterSearch;spec.KeyDown+=EnterSearch;
            var split=Ui.Row();split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,62));Ui.Fixed(split,15);split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,38));
            page.Controls.Add(split,0,2);
            var left=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=Padding.Empty,RowCount=2,ColumnCount=1};
            left.RowStyles.Add(new RowStyle(SizeType.Absolute,52));left.RowStyles.Add(new RowStyle(SizeType.Percent,100));split.Controls.Add(left,2,0);
            var tools=Ui.Row();Ui.Flex(tools);Ui.Fixed(tools,82);Ui.Fixed(tools,81);Ui.Fixed(tools,118);
            var browseTitle=BoardStyle.Label("平台网页",BoardStyle.Text,BoardStyle.Section);tools.Controls.Add(browseTitle,0,0);
            browseStore=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Anchor=AnchorStyles.Left|AnchorStyles.Right,AccessibleName="浏览平台"};
            foreach(var s in Store.All)browseStore.Items.Add(s.Name);browseStore.SelectedIndex=3;
            browseAccount=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Anchor=AnchorStyles.Left|AnchorStyles.Right,AccessibleName="浏览账号"};
            browseAccount.Items.AddRange(new object[]{"账号 A","账号 B"});browseAccount.SelectedIndex=0;
            tools.Controls.Add(browseStore,1,0);tools.Controls.Add(browseAccount,2,0);
            var pick=BoardStyle.Primary("查当前供应商",113,async delegate{
                if(browseStore.SelectedIndex==3)await InspectCurrentSupplier();
                else await PickCurrent();
            });
            pick.Name="PickPlatformPage";pick.Anchor=AnchorStyles.Right;tools.Controls.Add(pick,3,0);
            browseStore.SelectedIndexChanged+=delegate{pick.Text=browseStore.SelectedIndex==3?"查当前供应商":"选为比价商品";};
            left.Controls.Add(tools,0,0);browseHost=new Panel{Dock=DockStyle.Fill,BackColor=Color.White,Margin=Padding.Empty};left.Controls.Add(browseHost,0,1);
            browserHint=BoardStyle.Label("",BoardStyle.Sub);
            browserHint.TextAlign=ContentAlignment.MiddleCenter;browseHost.Controls.Add(browserHint);
            browseStore.SelectedIndexChanged+=delegate{if(!changingBrowser){ClosePhotoView();RestoreBrowser();}};browseAccount.SelectedIndexChanged+=delegate{if(!changingBrowser){ClosePhotoView();RestoreBrowser();}};
            split.Controls.Add(BuildCatalog(),0,0);
            note=Ui.Label("",BoardStyle.Sub);note.UseMnemonic=false;page.Controls.Add(note,0,3);
            note.TextChanged+=delegate{tips.SetToolTip(note,note.Text);};
            browserHint.Text="点击打开 1688 网页  →\n\n选中商品后，在这里核对店铺和规格。";
            browserHint.Cursor=Cursors.Hand;browserHint.Click+=delegate{RestoreBrowser();};
            Shown+=ResumeWorkspace;
            FormClosing+=delegate{closing=true;EndSources();if(Work!=null){Work.ShuttingDown=true;Work.Close();Work.Dispose();}};
            FormClosed+=delegate{tips.Dispose();};
            Disposed+=delegate{foreach(var dialog in savedDialogs)if(dialog!=null)dialog.Dispose();};
            ResumeLayout(true);
            Draw();
        }
        private void ResumeWorkspace(object sender,EventArgs e){
            companyLookupReady=true;
        }
        // Finding a supplier never reads a previous product or starts unrelated shops.
        internal void RestoreComparison(){
            try{
                var last=Comparison.Last(root);
                if(last==null){Notice("没有可恢复的四站比价记录。");return;}
                ++lookupVersion;ClosePhotoView();supplierList=false;Product=last;name.Text=last.Name;spec.Text=last.Spec;
                if(last.Picked){
                    changingBrowser=true;browseStore.SelectedIndex=last.ImageStore;browseAccount.SelectedIndex=last.ImageAccount;changingBrowser=false;
                }
                for(int s=0;s<4;s++)for(int a=0;a<2;a++){scans[s,a]++;status[s,a]=null;}
                Notice("已恢复上次比价，正在重新查询四站报价和 1688 供应商。");
                QueryPages(-1,-1);DockStartedPage();RefreshAutomaticReferences();
            }catch(Exception ex){Notice("未能恢复上次比价 · "+ex.Message);}
            finally{changingBrowser=false;}
        }
        private void DockStartedPage(){
            int i=browseStore.SelectedIndex,j=browseAccount.SelectedIndex;
            if(Work!=null&&Work.Panes[i,j]!=null)RestoreBrowser();
            else browserHint.Text=status[i,j]=="需平台验证"?"需平台验证，点击左侧平台名称打开网页。":"网页暂未打开，可重新选择平台。";
        }
        internal void PreparingBrowser(int i,int j){
            browserHint.Text="正在打开 "+Store.All[i].Name+"  ·  账号 "+(j==0?"A":"B");
        }
        private static TextBox Field(string label){return new TextBox{AccessibleName=label,Anchor=AnchorStyles.Left|AnchorStyles.Right,
            ForeColor=BoardStyle.Text,BackColor=BoardStyle.Paper,BorderStyle=BorderStyle.None,Font=new Font(Ui.Body.FontFamily,10.5F),Margin=Padding.Empty,MaxLength=160};}
        [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr handle,int message,IntPtr arg,string text);
        private static Control SearchField(TextBox field,string placeholder){
            var shell=BoardStyle.Row();Ui.Flex(shell);shell.Padding=new Padding(11,0,11,0);shell.Margin=new Padding(0,3,0,3);
            BoardStyle.Surface(shell,BoardStyle.Paper,BoardStyle.Line,7);
            field.HandleCreated+=delegate{SendMessage(field.Handle,0x1501,new IntPtr(1),placeholder);};
            shell.Click+=delegate{field.Focus();};
            field.GotFocus+=delegate{shell.Invalidate();};field.LostFocus+=delegate{shell.Invalidate();};
            shell.Paint+=delegate(object sender,PaintEventArgs e){
                if(!field.Focused||shell.Width<3||shell.Height<3)return;
                e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using(var pen=new Pen(BoardStyle.Green))using(var path=BoardStyle.Round(new Rectangle(0,0,shell.Width-1,shell.Height-1),BoardStyle.Px(7)))
                    e.Graphics.DrawPath(pen,path);
            };
            shell.Controls.Add(field,0,0);return shell;
        }
        private async void EnterSearch(object s,KeyEventArgs e){
            if(e.Control&&e.KeyCode==Keys.V&&photoStart.Visible){
                try{
                    if(Clipboard.ContainsImage()&&!Clipboard.ContainsText()){
                        e.SuppressKeyPress=true;await FindWithPhoto(null,true);return;
                    }
                }catch(System.Runtime.InteropServices.ExternalException){}
            }
            if(e.KeyCode!=Keys.Enter)return;
            e.SuppressKeyPress=true;
            Uri url;
            if(Store.TryLink(name.Text,out url)&&Store.For(url)!=Store.All[3])BeginSearch();
            else await FindSuppliers();
        }
        internal void Notice(string s){if(!closing)note.Text=s;}
        private void EnsureWork(){if(Work==null){Work=new MarketWorkspace(this,root,activeRoutes);var h=Work.Handle;}}
        internal string AddressFor(int s,int a){
            if(Product==null)return Store.All[s].Home;
            bool picked=Product.Picked&&Product.ImageStore==s;
            string link=picked?Product.ImagePage:Product.MatchedLinks[s];
            if(s==2&&link!=null){
                var pane=Work==null?null:Work.Panes[s,a];
                string current=pane==null?null:pane.CurrentAddress;
                if(Store.SameDetail(Store.All[s],link,current)){
                    if(new Uri(current).Query.TrimStart('?').Split('&').Contains("refer_page_name=search_result"))return current;
                    return link;
                }
                string item=DeviceCheck.Listing(Store.All[s],link);
                if(item!=""&&item==DeviceCheck.Listing(Store.All[s],current))return link;
                if(picked&&a!=Product.ImageAccount)link=Store.DetailAddress(Store.All[s],link);
                if(!picked)return Store.All[s].Search(Identity.SearchText(Product.Reference,ProductTitle(),Product.Spec,true));
            }
            return link??Store.All[s].Search(Identity.SearchText(Product.Reference,ProductTitle(),Product.Spec,s==2));
        }
        internal async void RestoreBrowser(){
            if(closing||!Visible||browseStore.SelectedIndex<0||browseAccount.SelectedIndex<0)return;
            try{EnsureWork();await Work.DockFor(browseHost,browseStore.SelectedIndex,browseAccount.SelectedIndex);RefreshSuggestions();}
            catch(Exception ex){if(!closing){browserHint.Text="网页暂未打开，可重新选择平台。";Notice("浏览区启动失败 · "+ex.Message);}}
        }
        internal async Task ViewSite(int i,int j,string link){
            try{EnsureWork();changingBrowser=true;browseStore.SelectedIndex=i;browseAccount.SelectedIndex=j;changingBrowser=false;
                Uri uri;string target=!String.IsNullOrEmpty(link)&&Store.TryLink(link,out uri)&&Store.For(uri)==Store.All[i]?uri.AbsoluteUri:null;
                if(Work.Visible)Work.Hide();await Work.DockFor(browseHost,i,j,target);
                RefreshSuggestions();
            }catch(Exception ex){if(!closing){browserHint.Text="网页暂未打开，可重新选择平台。";Notice("商品网页未打开 · "+ex.Message);}}finally{changingBrowser=false;}
        }
        internal async void BeginSearch(){
            ClosePhotoView();
            Uri link;if(Store.TryLink(name.Text,out link)){await LookupLink(link);return;}
            if(name.Text.Length>220||name.Text.TrimStart().StartsWith("http",StringComparison.OrdinalIgnoreCase)){Notice("请粘贴四个平台之一的商品链接，或输入简短的商品名和规格。");return;}
            StartProduct(name.Text,spec.Text);
        }
        internal async Task LookupLink(Uri link){
            ClosePhotoView();supplierList=false;
            int version=++lookupVersion,i=Store.For(link).Index,j=browseAccount.SelectedIndex;
            string listing=DeviceCheck.Listing(Store.All[i],link.AbsoluteUri);
            if(listing.Length>0){
                bool sameItem=Product!=null&&Product.Picked&&Store.SameDetail(Store.All[i],Product.ImagePage,link.AbsoluteUri);
                if(!sameItem||Product.SupplierOnly||Product.Spec!=spec.Text.Trim()){
                    Product=Comparison.Open(root,sameItem?Product.Name:Store.All[i].Name+"商品 "+listing,spec.Text);
                    if(!Store.SameDetail(Store.All[i],Product.ImagePage,link.AbsoluteUri)){Product.ClearQuotes();Product.Reference=new Identity();Product.ImageUrl="";}
                    Product.SupplierOnly=false;Product.Picked=true;Product.ImageStore=i;Product.ImageAccount=j;Product.ImagePage=link.AbsoluteUri;Product.Save();
                }
                for(int s=0;s<4;s++)for(int a=0;a<2;a++){scans[s,a]++;status[s,a]=s==i?"正在查询":"待识别商品";}
                sellerRuns[i,j]++;
                if(i==3)Product.BeginSupplierRead(j);
                else if(Product.ResetIncompleteSeller(i,j))Product.Save();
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
            if(PhotoView&&sourcePane!=null&&Store.IsImageResults(sourcePage)){
                ImageStatus("请在左侧选择对应商品卡，先查看实物图和规格。");return;
            }
            ClosePhotoView();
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
                bool named=same&&!prior.SupplierOnly&&prior.Name!=p.Market.Name+"商品 "+DeviceCheck.Listing(p.Market,ob.url);
                var selected=named?prior:Comparison.Open(root,ob.title.Trim(),same?prior.Spec:"");
                var newReference=ob.identity??(same?prior.Reference:new Identity());
                if(!selected.Picked||!Store.SameDetail(p.Market,selected.ImagePage,ob.url)||
                    Identity.Compare(selected.Reference,selected.Terms,newReference,ob.title).StartsWith("排除"))selected.ClearQuotes();
                if(same&&!prior.SupplierOnly)for(int a=0;a<2;a++){
                    var q=prior.Prices[i,a];
                    if(q!=null&&Store.SameDetail(p.Market,q.Link,ob.url)&&!Identity.Compare(newReference,ob.title,q.Identity,q.Name).StartsWith("排除"))selected.Prices[i,a]=q;
                }
                selected.Reference=newReference;selected.SupplierOnly=false;
                supplierList=false;Product=selected;selected.Picked=true;selected.ImageStore=i;selected.ImageAccount=j;selected.ImagePage=ob.url;selected.ImageUrl=p.Market.AllowsPhoto(ob.image)?ob.image:"";selected.Save();
                name.Text=selected.Name;spec.Text=selected.Spec;
                for(int s=0;s<4;s++)for(int a=0;a<2;a++){scans[s,a]++;status[s,a]=null;}
                QueryPages(-1,-1,i,j);
                p.UseCurrentDocument(version);
                sellerRuns[i,j]++;
                if(i==3)selected.BeginSupplierRead(j);
                else if(selected.ResetIncompleteSeller(i,j))selected.Save();
                ReadPage(p,ob);Draw();RefreshAutomaticReferences();Notice("已选此商品，其他平台正在查询同款。");
            }catch(Exception ex){Notice("选定商品失败 · "+ex.Message);}
        }
        private async Task InspectCurrentSupplier(){
            int account=browseAccount.SelectedIndex;
            var pane=Work==null||account<0?null:Work.Panes[3,account];
            if(pane==null||!pane.DocumentReady){Notice("请先在右侧打开 1688 商品详情。");return;}
            if(pane.PhotoGate()!=null){Notice(pane.PhotoGate()+"，已停止自动查询。");return;}
            string page=pane.CurrentAddress,chosen=Store.DetailAddress(Store.All[3],page);
            if(chosen==null){Notice("请在左侧选一件货源，或在右侧进入 1688 商品详情。");return;}
            ulong doc=pane.DocumentId;int version=lookupVersion;string variant=spec.Text.Trim();
            try{
                var ob=await pane.Observe("",null,variant);
                if(closing||version!=lookupVersion||!IsBrowsed(pane)||doc!=pane.DocumentId||
                    !pane.DocumentReady||page!=pane.CurrentAddress||spec.Text.Trim()!=variant)return;
                if(IsHaltStatus(ob.status)||pane.PhotoGate()!=null){
                    if(ob.status=="需平台验证")pane.MarkInlineGate();
                    Notice(pane.PhotoGate()??ob.status);return;
                }
                if(!Store.SameDetail(Store.All[3],chosen,ob.url)){Notice("商品详情还没加载完整，请稍候。");return;}
                ClosePhotoView();lookupVersion++;
                string title=String.IsNullOrWhiteSpace(ob.title)?"1688商品 "+DeviceCheck.Listing(Store.All[3],chosen):ob.title.Trim();
                StartSupplierDetail(account,chosen,title,pane.Market.AllowsPhoto(ob.image)?ob.image:"",variant,pane,ob);
            }catch(Exception ex){Notice("当前供应商暂时无法读取 · "+ex.Message);}
        }
        private void StartSupplierDetail(int account,string chosen,string title,string image,string variant,ShopPane current=null,ShopPane.Observation first=null){
            // Only live pages may supply the company, its owners, or a rating.
            var d=new Comparison(root,title,variant){SupplierOnly=true,Picked=true,ImagePage=chosen,
                ImageUrl=image??"",ImageStore=3,ImageAccount=account};
            supplierList=false;Product=d;name.Text=d.Name;spec.Text=d.Spec;
            ++suggestionVersion;sourcePane=null;sourcePage=null;suggestions=new ShopPane.Observation[0];scrollToSuppliers=false;
            for(int s=0;s<4;s++)for(int j=0;j<2;j++){scans[s,j]++;status[s,j]=null;sellerReadStatus[s,j]=null;}
            Notice("正在核对 1688 商品详情和供应商全称。点击信用评级可查看股东、参保年度和评级依据。");
            if(current==null){SearchAgain(account,3);return;}
            companies.BeginCompanyQuery();pendingCompanies.Clear();sellerRuns[3,account]++;
            current.UseCurrentDocument(lookupVersion);status[3,account]="正在查询";
            Draw();ReadPage(current,first);
        }
        internal void PickCard(ShopPane pane,ShopPane.Observation card,Uri page,bool supplierOnly=false,string imageVariant=null){
            ClosePhotoView();
            lookupVersion++;
            if(pane.CurrentAddress!=page.AbsoluteUri||Store.For(page)!=pane.Market||!pane.Market.AllowsPhoto(card.image)){Notice("平台网页已变化，请重新选取商品。");return;}
            Uri item;bool detailed=Store.TryLink(card.url,out item)&&Store.For(item)==pane.Market&&Store.IsProduct(item);
            if(supplierOnly&&(!detailed||pane.Market.Index!=3)){Notice("请在 1688 选择有商品详情链接的结果。");return;}
            string chosen=detailed?(supplierOnly?Store.DetailAddress(pane.Market,item.AbsoluteUri):item.AbsoluteUri):page.AbsoluteUri;
            if(supplierOnly){StartSupplierDetail(pane.Account=="A"?0:1,chosen,card.title,card.image,imageVariant??spec.Text);return;}
            string variant="";
            string productKey=imageVariant==null?card.title:Comparison.ImageResultName(root,card.title,variant,chosen);
            var d=Comparison.Open(root,productKey,variant);
            if(d.Picked!=detailed || (detailed?!Store.SameDetail(pane.Market,d.ImagePage,chosen):d.ImagePage!=chosen||d.ImageUrl!=card.image)){d.ClearQuotes();d.Reference=new Identity();}
            if(productKey!=card.title)d.AutoTitle=card.title;
            d.SupplierOnly=false;d.Picked=detailed;d.ImagePage=chosen;d.ImageUrl=card.image;d.ImageStore=pane.Market.Index;d.ImageAccount=pane.Account=="A"?0:1;d.Save();
            supplierList=false;Product=d;name.Text=d.Name;spec.Text=d.Spec;
            if(detailed&&sourcePane==pane){
                // The next navigation replaces the list. Do not start loading
                // two more thumbnails that the user cannot select anymore.
                suggestionVersion++;sourcePane=null;sourcePage=null;suggestions=new ShopPane.Observation[0];
            }
            for(int s=0;s<4;s++)for(int j=0;j<2;j++){scans[s,j]++;status[s,j]=null;}
            QueryPages(-1,-1,detailed?-1:d.ImageStore,d.ImageAccount);
            RefreshAutomaticReferences();Notice(detailed?"已按所选商品查询，详情规格仍需核对。":"已选此卡的实物图。列表未公开详情链接，可继续查找同款。");
        }
        internal void StartProduct(string title,string variant)
        {
            ClosePhotoView();supplierList=false;
            lookupVersion++;
            if(String.IsNullOrWhiteSpace(title)){Notice("先填商品名称或型号，再开始四站比价。");name.Focus();return;}
            try {
                var origin=Product;
                if(origin!=null&&origin.SupplierOnly&&(title.Trim()==origin.Name||title.Trim()==origin.AutoTitle)){
                    string liveTitle=ProductTitle();
                    string key=Comparison.ImageResultName(root,liveTitle,variant,origin.ImagePage);
                    Product=Comparison.Open(root,key,variant);
                    if(!Product.Picked||!Store.SameDetail(Store.All[3],Product.ImagePage,origin.ImagePage))Product.ClearQuotes();
                    Product.Picked=true;Product.ImagePage=origin.ImagePage;Product.ImageStore=3;Product.ImageAccount=origin.ImageAccount;
                    Product.ImageUrl=origin.ImageUrl;Product.Reference=origin.Reference;Product.AutoTitle=key==liveTitle?"":liveTitle;
                    Product.SupplierOnly=false;Product.Save();
                }else Product=Comparison.Open(root,title,variant);
                name.Text=Product.Name;spec.Text=Product.Spec;
                if(Identity.Barcode(title)!=""&&String.IsNullOrEmpty(Product.Reference.gtin)){Product.Reference.gtin=title.Trim();Product.Save();}
                for(int i=0;i<4;i++)for(int j=0;j<2;j++){scans[i,j]++;status[i,j]=null;}
                var selected=Product;int version=lookupVersion;
                Notice("正在查询四个平台，已有报价先显示。");Draw();
                BeginInvoke(new Action(delegate{
                    if(closing||version!=lookupVersion||Product!=selected)return;
                    QueryPages(-1,-1);
                    if(Work!=null&&!Work.Visible&&!browseHost.Controls.OfType<ShopPane>().Any())DockStartedPage();
                    RefreshAutomaticReferences();
                }));
            }catch(Exception ex){Notice(ex.Message);}
        }
        internal void SearchAgain(int a,int which){QueryPages(a,which);}
        // Start both account requests per marketplace before rendering a single
        // progress update. Each page retains its own verification and read state.
        private async void QueryPages(int account,int which,int skipStore=-1,int skipAccount=-1)
        {
            try{EnsureWork();var tasks=new System.Collections.Generic.List<Task>();bool sellersReset=false;
                if(which<0||which==3){companies.BeginCompanyQuery();pendingCompanies.Clear();}
                for(int i=0;i<4;i++)for(int a=0;a<2;a++){
                    if((which>=0&&i!=which)||(account>=0&&a!=account)||(i==skipStore&&a==skipAccount))continue;
                    var pane=Work.Panes[i,a];
                    sellerRuns[i,a]++;
                    sellerReadStatus[i,a]=null;
                    if(i==3&&Product!=null)Product.BeginSupplierRead(a);
                    var offer=Product==null?null:Product.Prices[i,a];
                    var observed=Product==null?null:Product.UnpricedSellers[i,a];
                    var cachedSeller=offer==null?(observed==null?null:observed.Item2):offer.Seller;
                    if(i==1&&Product!=null)Product.TraceSeller(i,a,"店名/注册公司",null,"开始观察同账号页面",null,
                        pane==null?null:pane.CurrentAddress,"详情",null);
                    if(pane==null&&cachedSeller!=null&&cachedSeller.DetailGate==SellerLookup.Blocked){
                        status[i,a]="需平台验证";
                        if(i==1)RecordSellerRestriction(Product,i,a,status[i,a],null,null);
                        Notice(Store.All[i].Name+" 账号 "+(a==0?"A":"B")+" · 上次访问需平台验证，请在平台网页手动核对。");continue;
                    }
                    // Only freeze on official verification/risk pages. Login may be left by an explicit 四站比价.
                    if(i==2&&pane!=null&&(Store.IsPddVerification(pane.CurrentAddress)||Store.IsPddRisk(pane.CurrentAddress))){
                        string reason=Store.PddChallengeStatus(pane.CurrentAddress);
                        status[2,a]=reason;
                        pddScans[a]=new PddScan{Version=lookupVersion,Query=Product==null?null:Identity.SearchText(Product.Reference,ProductTitle(),Product.Spec,true),Finished=true};
                        pane.UseCurrentDocument(-1);
                        Notice("拼多多 账号 "+pane.Account+" · "+reason+"（已停止自动刷新）。");
                        continue;
                    }
                    Uri address;
                    if(pane!=null&&(pane.HasInlineGate||Uri.TryCreate(pane.CurrentAddress,UriKind.Absolute,out address)&&
                        Store.For(address)==pane.Market&&pane.Market.SellerPageGate(address)==SellerLookup.Blocked)){
                        status[i,a]="需平台验证";pane.UseCurrentDocument(-1);
                        if(i==1&&Product!=null)RecordSellerRestriction(Product,i,a,status[i,a],pane.CurrentAddress,null);
                        Notice(pane.Market.Name+" 账号 "+pane.Account+" · 需平台验证（已停止自动刷新）。");continue;
                    }
                    if(Product!=null)sellersReset|=Product.ResetIncompleteSeller(i,a);
                    status[i,a]="正在查询";if(offer!=null)offer.SeenThisRun=false;
                    triedListPrice[i,a]=openedPeerDetail[i,a]=false;
                    if(i==2){
                        pddScans[a]=new PddScan{Version=lookupVersion,Query=Product==null?null:Identity.SearchText(Product.Reference,ProductTitle(),Product.Spec,true)};
                        if(Product!=null)CheckPddDeadline(a,pddScans[a],Product);
                    }
                    if(i!=2)CheckPageDeadline(i,a,sellerRuns[i,a],Product,lookupVersion);
                    try{tasks.Add(Work.Navigate(i,a,AddressFor(i,a),Product==null?-1:lookupVersion));}
                    catch(Exception ex){
                        status[i,a]="平台网页未能启动";
                        Notice(Store.All[i].Name+" "+(a==0?"A":"B")+" · "+ex.Message);
                    }
                }
                if(sellersReset)Product.Save();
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
        private static void RecordSellerRestriction(Comparison product,int store,int account,string status,string address,string excerpt){
            var prior=product.SellerRestrictions[store,account];
            if(prior!=null&&prior.ResolveBasis==status)return;
            const string reason="平台验证";
            product.SellerRestrictions[store,account]=new SellerDetails{ShopReason=reason,CompanyReason=reason,ResolveBasis=status};
            product.TraceSeller(store,account,"店名/注册公司",prior==null?null:prior.ResolveBasis,status,reason,address,status=="待登录"?"登录":"验证",excerpt);
            product.Save();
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
        private async void CheckPageDeadline(int store,int account,int request,Comparison product,int version){
            await Task.Delay(20000);
            if(closing||request!=sellerRuns[store,account]||product!=Product||version!=lookupVersion)return;
            if(new[]{"正在查询","等待网页","等待页面加载","已自动选中 · 正在读取详情","打开同一商品详情"}.Contains(status[store,account])){
                status[store,account]="读取超时，可重新比价";
                if(store==1&&product!=null){
                    sellerReadStatus[store,account]="同账号网页读取超时，未进店";
                    var pane=Work.Panes[store,account];
                    product.TraceSeller(store,account,"店名/注册公司",null,"未启动淘宝资质路径",sellerReadStatus[store,account],pane==null?null:pane.CurrentAddress,"详情",null);
                }
                Draw();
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
            }else if(peer.QueryVersion==version&&peer.Market.IsSearch(page))OpenPeerDetail(peer,i,1-account,link,version);
        }
        private void OpenPeerDetail(ShopPane pane,int i,int account,string link,int version){
            if(i==2||pane.HasInlineGate||IsHaltStatus(status[i,account])||openedPeerDetail[i,account])return;
            openedPeerDetail[i,account]=true;
            status[i,account]="打开同一商品详情";Draw();pane.Open(link,version);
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
                // An official challenge can arrive through a client-side redirect that ends query ownership.
                if(Store.IsPddChallenge(p.CurrentAddress)){
                    var productAtGate=Product;var q=productAtGate.Prices[i,j];
                    string chosenAtGate=q!=null?q.Link:productAtGate.Picked&&productAtGate.ImageStore==i?productAtGate.ImagePage:productAtGate.MatchedLinks[i];
                    string gate=Store.PddChallengeStatus(p.CurrentAddress);
                    RecordSellerRestriction(productAtGate,i,j,gate,p.CurrentAddress,p.Browser.CoreWebView2.DocumentTitle);
                    if(q!=null&&q.Seller!=null){
                        if(String.IsNullOrWhiteSpace(q.Seller.ShopName))q.Seller.ShopReason="平台验证";
                        productAtGate.Save();
                    }else if(Store.DetailAddress(p.Market,chosenAtGate)!=null){
                        productAtGate.UnpricedSellers[i,j]=Tuple.Create(chosenAtGate,new SellerDetails{ShopReason="平台验证",CompanyReason=SellerDetails.CompanyOnly1688,LookupStatus=SellerDetails.CompanySkipped});
                        productAtGate.Save();
                    }
                    FinishPdd(j,pdd,gate);return;
                }
                if(pdd.Finished)return;
            }
            if(p.QueryVersion!=lookupVersion)return;
            int serial=++scans[i,j],version=lookupVersion;var product=Product;ulong document=p.DocumentId;
            string listing=p.CurrentAddress;
            var saved=product.Prices[i,j];
            string selected=product.Picked&&product.ImageStore==i?product.ImagePage:product.MatchedLinks[i];
            if((saved==null||saved.Seller==null||saved.Seller.NeedsRefresh(i))&&
                (Store.SameDetail(p.Market,selected,listing)||saved!=null&&Store.SameDetail(p.Market,saved.Link,listing)))
                ReadLateSeller(product,p,j,listing,document,version);
            try{
                bool supplierDetail=i==3&&product.Picked&&product.ImageStore==3&&Store.SameDetail(p.Market,product.ImagePage,listing);
                foreach(int delay in supplierDetail?new[]{0,130,210,310,480,850,1800,3500,5500}:new[]{0,250,750,1800,3500,5500}) {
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
                    if(ob.status=="浏览中"){p.UseCurrentDocument(-1);status[i,j]="浏览中，已停止自动读取";Draw();return;}
                    if(probe!=null&&(probe!=pddScans[j]||probe.Finished))return;
                    if(title!=ProductTitle())continue;
                    status[i,j]=ob.status;
                    if(ob.status=="需平台验证"||ob.status=="待登录")RecordSellerRestriction(product,i,j,ob.status,where,ob.excerpt);
                    else if(product.SellerRestrictions[i,j]!=null&&ob.excerpt!=null){product.SellerRestrictions[i,j]=null;product.Save();}
                    if(ob.status=="需平台验证")p.MarkInlineGate();
                    if(probe!=null){
                        if(ob.cardSummary!=null)probe.Cards=ob.cardSummary;
                        if(IsHaltStatus(ob.status)||(UnavailablePddOffer(ob.status)&&(!probe.Pending||product.MatchedLinks[i]!=null))){
                            FinishPdd(j,probe,ob.status);return;
                        }
                    }
                    if(ob.status=="读取超时，可重新比价"){
                        if(i==1){
                            sellerReadStatus[i,j]="同账号网页读取超时";
                            product.TraceSeller(i,j,"店名/注册公司",null,"详情观察超时",sellerReadStatus[i,j],where,"详情",null);
                        }
                        Draw();return;
                    }
                    Uri current;
                    if(!Uri.TryCreate(where,UriKind.Absolute,out current))return;
                    bool search=p.Market.IsSearch(current);
                    string chosen=product.MatchedLinks[i];
                    bool referencePage=product.Picked&&product.ImageStore==i;
                    if(i==2&&!referencePage&&search){
                        var query=System.Text.RegularExpressions.Regex.Match(current.Query,@"[?&]search_key=([^&]*)");
                        if(!query.Success||Uri.UnescapeDataString(query.Groups[1].Value.Replace("+"," "))!=probe.Query)return;
                        if(ob.status=="待登录"||ob.status=="需平台验证"||ob.status=="平台连接失败"){Draw();return;}
                        if(chosen!=null&&probe.AutoOpens>=3){
                            FinishPdd(j,probe,"同款详情反复回到搜索页");return;
                        }
                        if(chosen!=null&&ob.status=="待核候选"&&Store.SameDetail(p.Market,chosen,ob.url)){
                            OpenPddMatch(j,p,ob.navigationUrl??chosen,version);return;
                        }
                        if(chosen!=null&&delay>=3500){OpenPddMatch(j,p,chosen,version);return;}
                        if(probe.Tried.Count>=3||probe.AutoOpens>=3){FinishPdd(j,probe,probe.LastMiss??"候选详情未核实同款");return;}
                        if(ob.status=="待核候选"&&probe.Tried.Add(ShopPane.CardKey(ob,ob.url))){
                            probe.Pending=true;probe.ExpectedLink=ob.url;probe.AutoOpens++;status[i,j]="正在核对拼多多商品详情";Draw();
                            if(ob.url!=null){p.Open(ob.navigationUrl??ob.url,version);return;}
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
                        if(IsHaltStatus(ob.status)||p.HasInlineGate){Draw();return;}
                        if(ob.status=="搜索参考"){
                            if(ob.url!=null&&SelectListing(product,i,j,ob.url,ob.title)){
                                chosen=product.MatchedLinks[i];
                                decimal listPrice;
                                if(DeviceCheck.TryAmount(ob.amount,out listPrice) && (product.Prices[i,j]==null||!product.Prices[i,j].Confirmed)){
                                    triedListPrice[i,j]=true;
                                    product.Prices[i,j]=new Offer{Amount=listPrice,Name=ob.title,Link=chosen,Basis="搜索参考",At=Comparison.Now(),
                                         Identity=ob.identity??new Identity(),Seller=product.CachedSeller(i,j,chosen),MatchNote="自动选中 · 同一商品链接，列表标价",Route=j==0?activeRoutes.A:activeRoutes.B,SeenThisRun=true};
                                    product.Save();
                                }
                                if(product.ImageUrl.Length==0&&p.Market.AllowsPhoto(ob.image)){
                                    product.ImageStore=i;product.ImageAccount=j;product.ImagePage=chosen;product.ImageUrl=ob.image;product.Save();
                                }
                                status[i,j]="已自动选中 · 正在读取详情";Draw();p.Open(chosen,version);return;
                            }
                        }
                        // After three reads (~1 s) prefer the other account's
                        // verified listing over waiting through every empty poll.
                        // This account still has to read its own price and SKU.
                        if(chosen!=null&&delay>=(triedListPrice[i,j]?5500:750)&&!openedPeerDetail[i,j]){
                            OpenPeerDetail(p,i,j,chosen,version);return;
                        }
                        Draw();continue;
                    }
                    if(product.SupplierOnly&&i==3&&j==product.ImageAccount&&Store.SameDetail(p.Market,product.ImagePage,ob.url)&&
                        Store.SameDetail(p.Market,where,ob.url)&&!IsHaltStatus(ob.status)&&!String.IsNullOrWhiteSpace(ob.title)){
                        if(product.AutoTitle=="")product.AutoTitle=System.Text.RegularExpressions.Regex.Replace(ob.title.Trim(),@"\s*[-_]\s*阿里巴巴$","");
                        if(name.Text==product.Name&&product.Name.StartsWith("1688商品 ",StringComparison.Ordinal)&&product.AutoTitle!="")
                            name.Text=product.AutoTitle;
                        if(product.ImageUrl.Length==0&&p.Market.AllowsPhoto(ob.image))product.ImageUrl=ob.image;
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
                    var known=product.Prices[i,j];
                    // Tie seller evidence to the selected listing and account even without a detail price.
                    bool existing=known!=null&&Store.SameDetail(p.Market,known.Link,ob.url);
                    bool sellerBound=existing||Store.SameDetail(p.Market,referencePage?product.ImagePage:chosen,ob.url);
                    SellerDetails boundSeller=null;
                    if(sellerBound&&Store.SameDetail(p.Market,where,ob.url)){
                          boundSeller=ApplySeller(product,p,j,ob.url,ob.seller,ob.identity==null?null:ob.identity.brand);
                         ReadLateSeller(product,p,j,ob.url,document,version);
                    }
                    decimal value;Uri uri;
                    if(Decimal.TryParse(ob.amount,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value)&&value>0&&
                       Uri.TryCreate(ob.url,UriKind.Absolute,out uri)&&Store.For(uri)==p.Market) {
                         bool pinned=referencePage;
                        if(pinned&&!Store.SameDetail(p.Market,product.ImagePage,ob.url))status[i,j]="其他商品或规格";
                        else if(i==2&&chosen!=null&&!CompatiblePddProof(product.PddVariant,ob.skuProof))status[i,j]="此账号详情规格不符";
                        else if(chosen!=null && (!Store.SameDetail(p.Market,chosen,ob.url)||!matchesDetail))status[i,j]="已选商品 · 详情规格待核";
                        else if(!pinned&&chosen==null)status[i,j]="尚无明确同款";
                        else if(known==null||!known.Confirmed){
                            if(i==2&&chosen!=null&&product.PddVariant=="title:single"&&!priceOnly)product.PddVariant=ob.skuProof;
                             product.Prices[i,j]=new Offer{Amount=value,Name=ob.title,Link=chosen??uri.AbsoluteUri,Basis=ob.status,At=Comparison.Now(),Identity=ob.identity??new Identity(),Seller=boundSeller,MatchNote=chosen==null?match:"自动选中 · "+match+(i==2?" · "+(priceOnly?ob.status:ob.variant??ob.skuProof):""),Route=j==0?activeRoutes.A:activeRoutes.B,SeenThisRun=true};
                             product.UnpricedSellers[i,j]=null;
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
                            product.TraceSeller(i,j,"店名/注册公司",boundSeller==null?null:boundSeller.LookupStatus,"规格价回退搜索",null,where,ob.pageType,ob.excerpt);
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
        private SellerDetails ApplySeller(Comparison product,ShopPane pane,int account,string listing,SellerDetails seen,string brand=null){
            int i=pane.Market.Index;
            var prior=product.CachedSeller(i,account,listing);
            if(seen==null)return prior;
            if(seen.DetailGate==SellerLookup.Blocked)pane.MarkInlineGate();
            seen.KeepKnownNames(prior);
            if(i==3&&!String.IsNullOrWhiteSpace(brand))seen.ProductBrand=brand.Trim();
            seen.ApplyCompanyPolicy(i);
            if(!String.IsNullOrEmpty(seen.ShopName))sellerReadStatus[i,account]=null;
            if(prior!=null&&prior.ShopName==seen.ShopName&&prior.DetailGate==seen.DetailGate&&
                 prior.PlatformCompany==seen.PlatformCompany&&prior.PlatformCreditCode==seen.PlatformCreditCode&&prior.LookupStatus==seen.LookupStatus&&prior.ProductBrand==seen.ProductBrand&&
                prior.ShopKind==seen.ShopKind&&prior.ShopBadges==seen.ShopBadges&&prior.SourceHint==seen.SourceHint&&
                (String.IsNullOrEmpty(seen.ShopLink)||prior.ShopLink==seen.ShopLink))return prior;
            if(String.IsNullOrWhiteSpace(seen.ShopName))seen.ShopReason=SellerDetails.Reason(seen.DetailGate,"页面无此信息");
            product.TraceSeller(i,account,"店名",prior==null||String.IsNullOrWhiteSpace(prior.ShopName)?"空":"有值",String.IsNullOrWhiteSpace(seen.ShopName)?"空":"有值",seen.ShopReason,listing,"详情",null);
            product.TraceSeller(i,account,"注册公司",prior==null?null:prior.LookupStatus,seen.LookupStatus,seen.CompanyReason,listing,"详情",null);
            product.SetSeller(i,account,listing,seen);
            product.Save();
            return seen;
        }
        private async void ReadLateSeller(Comparison product,ShopPane pane,int account,string listing,ulong document,int version){
            int i=pane.Market.Index,run=sellerRuns[i,account];
            if(sellerReadRuns[i,account]==run&&sellerReadDocuments[i,account]==document)return;
            sellerReadRuns[i,account]=run;sellerReadDocuments[i,account]=document;
            Func<bool> current=()=>{
                if(closing||product!=Product||version!=lookupVersion||sellerRuns[i,account]!=run||!pane.DocumentReady||
                    pane.DocumentId!=document||!Store.SameDetail(pane.Market,listing,pane.CurrentAddress))return false;
                var q=product.Prices[i,account];
                string selected=product.Picked&&product.ImageStore==i?product.ImagePage:product.MatchedLinks[i];
                return Store.SameDetail(pane.Market,selected,listing)||q!=null&&Store.SameDetail(pane.Market,q.Link,listing);
            };
            try{
                string miss="商品详情未找到可确认的店名或进店入口",reason="页面无此信息",excerpt=null,kind="详情";
                foreach(int delay in i==3?new[]{120,230,900,2000,3500,5000}:new[]{350,900,2000,3500,5000}){
                    await Task.Delay(delay);
                    if(!current())return;
                    string page=pane.CurrentAddress;
                    var observed=await pane.ReadSeller(page,document);
                    if(!current())return;
                    if(observed==null){
                        miss="店铺观察未返回（页面切换、正在手动浏览或脚本超时）";reason=SellerDetails.TimedOut;
                        continue;
                    }
                    excerpt=observed.excerpt;kind=observed.pageType??"详情";
                    reason=SellerDetails.Reason(observed.status,"页面无此信息");
                    product.TraceSeller(i,account,"店名",null,observed.seller==null?"未观察到店铺":"观察到店铺",
                        SellerDetails.Reason(observed.status,observed.seller==null?"页面无此信息":null),page,observed.pageType,observed.excerpt);
                    if(observed.seller==null){
                        if(IsHaltStatus(observed.status)||observed.status==SellerLookup.Blocked){
                            miss=observed.status;
                            if(i==1&&(observed.status=="待登录"||observed.status==SellerLookup.Login))
                                RecordSellerRestriction(product,i,account,"待登录",page,excerpt);
                            if(observed.status=="需平台验证"||observed.status==SellerLookup.Blocked)
                                ApplySeller(product,pane,account,page,new SellerDetails{DetailGate=SellerLookup.Blocked});
                            break;
                        }
                        if(observed.status=="平台不提供"){miss="网页提示打开拼多多 App 查看信息";break;}
                        miss="商品详情未找到可确认的店名或进店入口";continue;
                    }
                      var actual=ApplySeller(product,pane,account,page,observed.seller,observed.identity==null?null:observed.identity.brand);Draw();
                     if(actual.DetailGate==SellerLookup.Blocked||!actual.NeedsRefresh(i))return;
                }
                if(current()){
                    var q=product.Prices[i,account];var observed=product.UnpricedSellers[i,account];
                    var seller=q!=null&&Store.SameDetail(pane.Market,q.Link,listing)?q.Seller:
                        observed!=null&&Store.SameDetail(pane.Market,observed.Item1,listing)?observed.Item2:null;
                    if(seller==null||String.IsNullOrWhiteSpace(seller.ShopName)){
                        sellerReadStatus[i,account]=miss;
                         if(seller==null){
                             seller=new SellerDetails{ShopReason=reason};
                             seller.ApplyCompanyPolicy(i);
                             if(i==3)seller.CompanyReason=reason;
                             product.TraceSeller(i,account,"注册公司",null,seller.LookupStatus,seller.CompanyReason,listing,kind,null);
                            product.UnpricedSellers[i,account]=Tuple.Create(listing,seller);
                        }else if(seller.ShopReason==null)seller.ShopReason=reason;
                        product.TraceSeller(i,account,"店名","未查","空",seller.ShopReason,listing,kind,excerpt);
                        product.Save();
                    }
                    Draw();
                }
            }catch(Exception ex){if(current()){
                sellerReadStatus[i,account]="店铺观察执行失败";
                 product.TraceSeller(i,account,"店名",null,"店铺观察执行失败",ex.Message,listing,"详情",null);
                Draw();Notice(pane.Market.Name+" · 店铺重读未完成："+ex.Message);
            }}
        }
        private void EditReference()
        {
                if(Product==null){Notice("请先选定或输入一个商品。");return;}
                using(var edit=new IdentityDialog("基准商品标识",Product.Reference)){
                    if(edit.ShowDialog(this)!=DialogResult.OK)return;
                    if(System.Xml.Linq.XNode.DeepEquals(Product.Reference.Xml("id"),edit.Value.Xml("id")))return;
                    lookupVersion++;Product.Reference=edit.Value;
                    if(Product.SupplierOnly){
                        SearchAgain(Product.ImageAccount,3);Notice("正在按新的商品标识核对当前 1688 货源。");return;
                    }
                    Array.Clear(Product.MatchedLinks,0,4);Array.Clear(Product.MatchedTitles,0,4);Product.RejectedLinks.Clear();
                    Array.Clear(Product.UnpricedSellers,0,Product.UnpricedSellers.Length);
                    Array.Clear(Product.Devices,0,Product.Devices.Length);
                    for(int s=0;s<4;s++)for(int a=0;a<2;a++){var q=Product.Prices[s,a];if(q==null)continue;
                        string m=Identity.Compare(Product.Reference,Product.Terms,q.Identity,q.Name);
                        if(m.StartsWith("排除")){Product.Prices[s,a]=null;status[s,a]=m;}else{q.MatchNote=m;q.TermsChecked=false;}
                    }
                    Product.Save();Draw();QueryPages(-1,-1);RefreshAutomaticReferences();Notice("正在按新的规格重新选择同款。");
                }
        }
        internal void Confirm(int i,int j)
        {
            if(Product==null){Notice("请输入商品名称，再核对各平台报价。");return;}
            using(var dlg=new QuoteDialog(Product,Store.All[i],j,Work)) {
                if(dlg.ShowDialog(Work!=null&&Work.Visible?(IWin32Window)Work:this)!=DialogResult.OK)return;
                if(Product.Picked&&Product.ImageStore==i&&!Store.SameDetail(Store.All[i],Product.ImagePage,dlg.Value.Link)){Notice("商品或规格链接有变化，请重新选择该商品再核价。");return;}
                try{dlg.Value.Route=dlg.Account==0?activeRoutes.A:activeRoutes.B;dlg.Value.SeenThisRun=true;
                    var previous=Product.Prices[i,dlg.Account];
                    if(previous!=null&&Store.SameDetail(Store.All[i],previous.Link,dlg.Value.Link))dlg.Value.Seller=previous.Seller;
                    var observed=Product.UnpricedSellers[i,dlg.Account];
                    if(dlg.Value.Seller==null&&observed!=null&&Store.SameDetail(Store.All[i],observed.Item1,dlg.Value.Link))dlg.Value.Seller=observed.Item2;
                    Product.UnpricedSellers[i,dlg.Account]=null;
                    Product.Prices[i,dlg.Account]=dlg.Value;Product.Save();Draw();Notice(Store.All[i].Name+(Product.SupplierOnly?"报价仅用于本次找厂。":"报价已保存。"));}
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
