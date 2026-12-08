using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace TwinShop
{
    internal sealed partial class CompareBoard
    {
        private FlowLayoutPanel catalog;
        private TableLayoutPanel activeCard;
        private ColumnStyle photoWidth;
        private ProductPicture picture;
        private Label heading, detail, imageSource, empty, pageCount;
        private Panel previewPager;
        private Label referenceText;
        private Button referenceButton;
        private Button previousPage,nextPage;
        private readonly Label[] pricePairs=new Label[4],priceNotes=new Label[4];
        private readonly TableLayoutPanel[] previewCards=new TableLayoutPanel[2];
        private readonly Label[] previewNames=new Label[2],previewFacts=new Label[2];
        private readonly ProductPicture[] previewPhotos=new ProductPicture[2];
        private readonly ShopPane.Observation[] previewItems=new ShopPane.Observation[2];
        private ShopPane.Observation[] suggestions=new ShopPane.Observation[0];
        private ShopPane sourcePane;
        private Uri sourcePage;
        private int suggestionVersion,firstSuggestion;
        private Comparison drawnProduct;
        private static readonly Color PriceInk=Color.FromArgb(163,62,29);

        private Control BuildCatalog()
        {
            var area=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=Padding.Empty};
            area.RowStyles.Add(new RowStyle(SizeType.Absolute,42));area.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            var bar=Ui.Row();Ui.Flex(bar);Ui.Fixed(bar,122);Ui.Fixed(bar,95);
            var title=Ui.Label("商品比价",Ui.Ink);title.Font=new Font(Ui.Body.FontFamily,13,FontStyle.Bold);bar.Controls.Add(title,0,0);
            referenceButton=Ui.Button("查接口参考价",117,async delegate{await FetchReferences();});
            bar.Controls.Add(referenceButton,1,0);bar.Controls.Add(Ui.Button("商品标识",89,delegate{EditReference();}),2,0);area.Controls.Add(bar,0,0);
            catalog=new FlowLayoutPanel{Dock=DockStyle.Fill,Margin=Padding.Empty,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true};
            area.Controls.Add(catalog,0,1);
            empty=Ui.Label("粘贴商品链接查价，或从平台网页选择商品。",Ui.Muted);
            empty.Dock=DockStyle.None;empty.Height=82;empty.BackColor=Color.White;empty.Padding=new Padding(20,0,10,0);catalog.Controls.Add(empty);
            activeCard=new TableLayoutPanel{Name="ActiveCard",Height=445,RowCount=2,ColumnCount=2,Padding=new Padding(14),Margin=new Padding(0,0,0,10),BackColor=Color.White};
            activeCard.RowStyles.Add(new RowStyle(SizeType.Percent,100));activeCard.RowStyles.Add(new RowStyle(SizeType.Absolute,54));
            photoWidth=new ColumnStyle(SizeType.Absolute,174);activeCard.ColumnStyles.Add(photoWidth);Ui.Flex(activeCard);
            var visual=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=new Padding(0,0,14,0)};
            visual.RowStyles.Add(new RowStyle(SizeType.Percent,100));visual.RowStyles.Add(new RowStyle(SizeType.Absolute,29));
            picture=new ProductPicture(root,activeRoutes){Margin=Padding.Empty};visual.Controls.Add(picture,0,0);
            picture.OpenSource+=async delegate{var d=Product;if(d!=null&&d.ImageStore>=0)await ViewSite(d.ImageStore,d.ImageAccount,d.ImagePage);};
            imageSource=Ui.Label("",Ui.Muted);visual.Controls.Add(imageSource,0,1);activeCard.Controls.Add(visual,0,0);
            var body=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=7,Margin=Padding.Empty};
            foreach(int h in new[]{52,26,28})body.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
            for(int i=0;i<4;i++)body.RowStyles.Add(i==2?new RowStyle(SizeType.Absolute,82):new RowStyle(SizeType.Percent,1));
            heading=Ui.Label("",Ui.Ink);heading.Font=new Font(Ui.Body.FontFamily,15,FontStyle.Bold);
            detail=Ui.Label("",Ui.Muted);body.Controls.Add(heading,0,0);body.Controls.Add(detail,0,1);
            var legend=Ui.Label("网页账号 A / 账号 B",Ui.Teal);legend.Font=new Font(Ui.Body,FontStyle.Bold);body.Controls.Add(legend,0,2);
            for(int i=0;i<4;i++){
                int store=i;
                var line=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=4,RowCount=2,Margin=Padding.Empty};
                Ui.Fixed(line,55);Ui.Flex(line);Ui.Fixed(line,68);Ui.Fixed(line,66);
                line.RowStyles.Add(new RowStyle(SizeType.Percent,i==2?39:61));line.RowStyles.Add(new RowStyle(SizeType.Percent,i==2?61:39));
                pricePairs[i]=Ui.Label("",PriceInk);pricePairs[i].Font=new Font(Ui.Body.FontFamily,14,FontStyle.Bold);
                pricePairs[i].Name="Pair"+i;line.Controls.Add(pricePairs[i],1,0);line.SetColumnSpan(pricePairs[i],i==2?1:3);
                priceNotes[i]=Ui.Label("",Ui.Muted);priceNotes[i].Name="QuoteStatus"+i;line.Controls.Add(priceNotes[i],0,1);line.SetColumnSpan(priceNotes[i],i==2?4:2);
                line.Controls.Add(TextAction("核价 A",delegate{Confirm(store,0);}),2,i==2?0:1);
                line.Controls.Add(TextAction("核价 B",delegate{Confirm(store,1);}),3,i==2?0:1);
                var open=TextAction(Store.All[i].Name,async delegate{
                    int account=browseAccount.SelectedIndex;var q=Product.Prices[store,account];
                    var pane=Work==null?null:Work.Panes[store,account];
                    bool keepGate=store==2&&pane!=null&&Store.IsPddChallenge(pane.CurrentAddress);
                    await ViewSite(store,account,keepGate?null:q==null?AddressFor(store,account):q.Link);
                });
                open.Font=new Font(Ui.Body.FontFamily,10,FontStyle.Bold);open.LinkColor=Brands[i];line.Controls.Add(open,0,0);
                tips.SetToolTip(open,"打开"+Store.All[i].Name+"商品网页");body.Controls.Add(line,0,i+3);
            }
            activeCard.Controls.Add(body,1,0);
            referenceText=Ui.Label("",Ui.Teal);activeCard.Controls.Add(referenceText,0,1);activeCard.SetColumnSpan(referenceText,2);
            catalog.Controls.Add(activeCard);
            previewPager=new Panel{Height=35,Margin=Padding.Empty};var nav=Ui.Row();Ui.Flex(nav);Ui.Fixed(nav,73);Ui.Fixed(nav,73);
            pageCount=Ui.Label("",Ui.Muted);nav.Controls.Add(pageCount,0,0);
            previousPage=Ui.Button("上一页",69,delegate{firstSuggestion-=2;DrawSuggestions();});
            nextPage=Ui.Button("下一页",69,delegate{firstSuggestion+=2;DrawSuggestions();});
            nav.Controls.Add(previousPage,1,0);nav.Controls.Add(nextPage,2,0);previewPager.Controls.Add(nav);catalog.Controls.Add(previewPager);
            for(int i=0;i<previewCards.Length;i++)BuildPreview(i);
            catalog.ClientSizeChanged+=delegate{SizeCards();};
            SizeCards();DrawSuggestions();return area;
        }
        private static LinkLabel TextAction(string label,Action action)
        {
            var link=new LinkLabel{Text=label,Dock=DockStyle.Fill,Margin=Padding.Empty,TextAlign=ContentAlignment.MiddleLeft,
                AutoEllipsis=true,LinkColor=Ui.Teal,ActiveLinkColor=Ui.Ink,LinkBehavior=LinkBehavior.HoverUnderline};
            link.LinkClicked+=delegate{action();};return link;
        }
        private void SizeCards()
        {
            int width=Math.Max(220,catalog.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-2);
            foreach(Control c in catalog.Controls)if(c.Width!=width)c.Width=width;
            photoWidth.Width=width<645?116:width<780?150:183;
        }
        internal void Draw()
        {
            heading.Text=Product==null?"":ProductTitle();tips.SetToolTip(heading,heading.Text);
            detail.Text=Product==null?"":(Product.Spec.Length==0?"规格待核对":Product.Spec)+"   ·   A "+RouteName(activeRoutes.A)+" / B "+RouteName(activeRoutes.B);
            tips.SetToolTip(detail,"当前网页网络配置   A "+Routes.Label(activeRoutes.A)+" / B "+Routes.Label(activeRoutes.B));
            bool apiPhoto=Product!=null&&Product.ImageUrl.Length==0&&Product.CatalogPhoto!="";
            if(apiPhoto)ShowReferencePhoto(Product.CatalogPhoto);else picture.Display(Product);
            imageSource.Text=apiPhoto?"淘宝接口 · 商品图":Product==null||Product.ImageStore<0||Product.ImageUrl.Length==0?"":Store.All[Product.ImageStore].Name+" · 商品图";
            if(Product!=null){
                for(int i=0;i<4;i++){
                    var a=Product.Prices[i,0];var b=Product.Prices[i,1];
                    if(i==2){if(a!=null&&a.Basis=="搜索参考")a=null;if(b!=null&&b.Basis=="搜索参考")b=null;}
                    string stateA=WebState(a,status[i,0]),stateB=WebState(b,status[i,1]);
                    string value=(a==null?"—":a.Price)+" / "+(b==null?"—":b.Price);
                    pricePairs[i].Text=value;pricePairs[i].ForeColor=a!=null||b!=null?PriceInk:Ui.Muted;
                    bool different=a!=null&&b!=null&&!Store.SameDetail(Store.All[i],a.Link,b.Link);
                    bool auto=Product.MatchedLinks[i]!=null;
                    priceNotes[i].Text=(auto?"已自动选款 · ":"")+(different?"不同链接 · ":"")+"A "+stateA+" / B "+stateB;
                    if(i==2)priceNotes[i].Text="A  "+stateA+"\nB  "+stateB;
                    string info="网页账号 A / B   "+value+"\n"+WebEvidence("A",a,stateA)+"\n"+WebEvidence("B",b,stateB);
                    if(i==2)for(int j=0;j<2;j++){
                        var scan=pddScans[j];
                        if(scan.Version==lookupVersion&&scan.Cards!=null)info+="\n"+(j==0?"A":"B")+"  "+scan.Cards+"。已尝试 "+scan.Tried.Count+" 张";
                    }
                    if(auto)info+="\n自动选择："+Product.MatchedTitles[i]+"\n"+Product.MatchedLinks[i];
                    if(i==2)priceNotes[i].AccessibleDescription=info;
                    tips.SetToolTip(pricePairs[i],info);tips.SetToolTip(priceNotes[i],info);
                }
            }
            DrawReferences();
            activeCard.Visible=Product!=null;
            if(Product!=drawnProduct){drawnProduct=Product;firstSuggestion=0;DrawSuggestions();catalog.AutoScrollPosition=Point.Empty;}
            empty.Visible=Product==null&&suggestions.Length==0;
        }
        private async void ShowReferencePhoto(string url){await picture.Display(1,Product.ImageAccount,url);}
        private static string RouteName(string route){return route.Length==0||route==Routes.Direct?Routes.Label(route):"代理";}
        private static string WebState(Offer offer,string state){
            if(offer==null)return state??"待查询";
            string basis=offer.Confirmed?"已核对应付":offer.Basis;
            return (offer.SeenThisRun?"":"上次")+basis+(state==null||state==offer.Basis?"":" · "+state);
        }
        private static string WebEvidence(string account,Offer offer,string state){
            return account+" "+state+(offer==null?"":"   "+offer.At+"   "+(offer.Route==null?"采价网络未记录":Routes.Label(offer.Route))+"\n"+offer.Name+"   "+offer.MatchNote+"\n"+offer.Link);
        }
        private void BuildPreview(int slot)
        {
            var card=new TableLayoutPanel{Height=138,BackColor=Color.White,ColumnCount=2,RowCount=3,Padding=new Padding(12),Margin=new Padding(0,0,0,8)};
            Ui.Fixed(card,132);Ui.Flex(card);card.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute,25));card.RowStyles.Add(new RowStyle(SizeType.Absolute,31));
            previewCards[slot]=card;var photo=new ProductPicture(root,activeRoutes);previewPhotos[slot]=photo;
            card.Controls.Add(photo,0,0);card.SetRowSpan(photo,3);photo.OpenSource+=delegate{ChoosePreview(slot);};
            var label=Ui.Label("",Ui.Ink);label.Font=new Font(Ui.Body.FontFamily,12,FontStyle.Bold);previewNames[slot]=label;card.Controls.Add(label,1,0);
            previewFacts[slot]=Ui.Label("",Ui.Muted);card.Controls.Add(previewFacts[slot],1,1);
            var pick=TextAction("比较这件商品 →",delegate{ChoosePreview(slot);});pick.Name="PickPreview"+slot;
            card.Controls.Add(pick,1,2);catalog.Controls.Add(card);
        }
        private void ChoosePreview(int slot)
        {
            var item=previewItems[slot];
            if(item==null||sourcePane==null||sourcePage==null||!IsBrowsed(sourcePane)||sourcePane.CurrentAddress!=sourcePage.AbsoluteUri){
                Notice("平台网页已切换，请重新选取商品。");RefreshSuggestions();return;
            }
            PickCard(sourcePane,item,sourcePage);
        }
        private bool IsBrowsed(ShopPane pane)
        {
            return Work!=null&&pane!=null&&browseStore.SelectedIndex>=0&&browseAccount.SelectedIndex>=0&&
                Work.Panes[browseStore.SelectedIndex,browseAccount.SelectedIndex]==pane;
        }
        private async void RefreshSuggestions()
        {
            if(closing||Work==null||browseStore.SelectedIndex<0||browseAccount.SelectedIndex<0)return;
            int version=++suggestionVersion;var pane=Work.Panes[browseStore.SelectedIndex,browseAccount.SelectedIndex];Uri page;
            if(sourcePane!=null&&(sourcePane!=pane||sourcePage==null||pane==null||pane.CurrentAddress!=sourcePage.AbsoluteUri)){
                suggestions=new ShopPane.Observation[0];sourcePane=null;sourcePage=null;firstSuggestion=0;DrawSuggestions();
            }
            if(pane==null||!Uri.TryCreate(pane.CurrentAddress,UriKind.Absolute,out page)||Store.For(page)!=pane.Market||Store.IsProduct(page))return;
            try{
                foreach(int wait in new[]{300,800,1800,3200}){
                    await Task.Delay(wait);
                    if(closing||version!=suggestionVersion||!IsBrowsed(pane)||pane.CurrentAddress!=page.AbsoluteUri)return;
                    var items=await pane.Cards();
                    if(closing||version!=suggestionVersion||!IsBrowsed(pane)||pane.CurrentAddress!=page.AbsoluteUri)return;
                    if(items.Length==0)continue;
                    sourcePane=pane;sourcePage=page;suggestions=items;DrawSuggestions();return;
                }
            }catch(Exception){/* A navigation can replace the page while it is being read. */}
        }
        private void DrawSuggestions()
        {
            var items=suggestions.Where(c=>Product==null||Product.ImageUrl!=c.image||Product.Name!=c.title).ToArray();
            int pages=(items.Length+1)/2;firstSuggestion=Math.Max(0,Math.Min(firstSuggestion,(pages-1)*2));
            previewPager.Visible=items.Length>0;previousPage.Visible=nextPage.Visible=pages>1;
            previousPage.Enabled=firstSuggestion>0;nextPage.Enabled=firstSuggestion+2<items.Length;
            pageCount.Text=sourcePane==null?"":sourcePane.Market.Name+"网页中的商品 · 账号 "+sourcePane.Account+(pages>1?"    "+(firstSuggestion/2+1)+" / "+pages:"");
            for(int i=0;i<previewCards.Length;i++){
                int k=firstSuggestion+i;var item=k<items.Length?items[k]:null;previewItems[i]=item;previewCards[i].Visible=item!=null;
                if(item==null)continue;
                previewNames[i].Text=item.title;tips.SetToolTip(previewNames[i],item.title);
                Uri u;bool detailPage=Store.TryLink(item.url,out u)&&Store.For(u)==sourcePane.Market&&Store.IsProduct(u);
                decimal amount;
                if(detailPage&&DeviceCheck.TryAmount(item.amount,out amount)){
                    string price="¥"+amount.ToString("0.##");
                    previewFacts[i].Text=(sourcePane.Account=="A"?price+" / —":"— / "+price)+"    "+sourcePane.Market.Name+" · 网页列表参考";
                }else previewFacts[i].Text="— / —    "+sourcePane.Market.Name+(detailPage?" · 两个账号待核价":" · 列表商品，待提供详情");
                ShowPreviewPhoto(i,sourcePane.Market.Index,sourcePane.Account=="A"?0:1,item.image);
            }
            empty.Visible=Product==null&&items.Length==0;
        }
        private async void ShowPreviewPhoto(int slot,int store,int account,string url){await previewPhotos[slot].Display(store,account,url);}
    }
}
