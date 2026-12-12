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
        private readonly TableLayoutPanel[] offerRows=new TableLayoutPanel[4];
        private readonly TableLayoutPanel[] sellerFields=new TableLayoutPanel[2];
        private readonly bool[,] hasSeller=new bool[4,2];
        private TableLayoutPanel productHead,sourcePanel;
        private Label accounts;
        private bool fittingCard,layoutQueued;
        private bool layoutDirty=true;
        private int fittedWidth=-1,fittedRows=-1;
        private bool scrollToSuppliers;
        private ColumnStyle photoWidth;
        private ProductPicture picture;
        private Label heading, detail, imageSource, empty, pageCount;
        private Panel previewPager;
        private ComboBox supplierFilter;
        private Label referenceText;
        private Label sourceChoice,sourceReason;
        private Button referenceButton;
        private Button previousPage,nextPage;
        private readonly Label[] pricePairs=new Label[4],priceNotes=new Label[4];
        private readonly Label[,] sellerNotes=new Label[4,2];
        private readonly TableLayoutPanel[] previewCards=new TableLayoutPanel[2];
        private readonly Label[] previewNames=new Label[2],previewFacts=new Label[2];
        private readonly ProductPicture[] previewPhotos=new ProductPicture[2];
        private readonly ShopPane.Observation[] previewItems=new ShopPane.Observation[2];
        private ShopPane.Observation[] suggestions=new ShopPane.Observation[0];
        private static readonly int[] SupplierWaits=new[]{0,90,120,150,170,180}.Concat(Enumerable.Repeat(200,6))
            .Concat(new[]{250,300,450,750,1150,1550}).ToArray();
        private static readonly int[] SuggestionWaits={300,800,1800,3200};
        private ShopPane sourcePane;
        private Uri sourcePage;
        private int suggestionVersion,firstSuggestion;
        private readonly Label[] sellerReasons=new Label[2];
        private readonly Button[] publicCompanyLinks=new Button[2];
        private readonly Label[] socialNotes=new Label[2];
        private readonly LinkLabel[] supplierPicks=new LinkLabel[2];
        private readonly FactoryDialog[] publicCompanyDialogs=new FactoryDialog[2];
        private readonly FactoryDialog[] savedDialogs=new FactoryDialog[2];
        private readonly FactoryCard[] factoryCards=new FactoryCard[2];
        private readonly Label[] previewCompanies=new Label[2];
        private bool supplierList;
        private Comparison drawnProduct;
        private static readonly Color PriceInk=BoardStyle.Coral;
        private void SetTip(Control control,string text){
            if(tips.GetToolTip(control)!=(text??""))tips.SetToolTip(control,text);
        }

        private Control BuildCatalog()
        {
            var area=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=Padding.Empty};
            area.RowStyles.Add(new RowStyle(SizeType.Absolute,52));area.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            var bar=Ui.Row();Ui.Flex(bar);Ui.Fixed(bar,111);Ui.Fixed(bar,121);Ui.Fixed(bar,91);
            var title=BoardStyle.Label("找厂与比价",BoardStyle.Text,BoardStyle.Section);bar.Controls.Add(title,0,0);
            findPhoto=BoardStyle.Primary("以图找厂",103,async delegate{await FindWithPhoto();});
            findPhoto.Name="FindByImage";SetTip(findPhoto,"使用当前商品图、电脑图片或剪贴板图片查找 1688 供应商");
            bar.Controls.Add(findPhoto,1,0);
            referenceButton=BoardStyle.Button("查接口参考价",113,async delegate{await FetchReferences();});
            bar.Controls.Add(referenceButton,2,0);bar.Controls.Add(BoardStyle.Button("商品标识",91,delegate{EditReference();}),3,0);area.Controls.Add(bar,0,0);
            catalog=new FlowLayoutPanel{Dock=DockStyle.Fill,Margin=Padding.Empty,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true};
            area.Controls.Add(catalog,0,1);
            BuildPhotoStart();
            empty=BoardStyle.Label("",BoardStyle.Sub);
            empty.Dock=DockStyle.None;empty.Height=115;empty.TextAlign=ContentAlignment.MiddleCenter;
            empty.Margin=Padding.Empty;BoardStyle.Surface(empty,Color.White);catalog.Controls.Add(empty);
            activeCard=new TableLayoutPanel{Name="ActiveCard",Height=420,RowCount=7,ColumnCount=1,
                Padding=new Padding(18,17,18,13),Margin=new Padding(0,0,0,10)};
            activeCard.SuspendLayout();
            BoardStyle.Surface(activeCard,Color.White);Ui.Flex(activeCard);
            for(int r=0;r<7;r++)activeCard.RowStyles.Add(new RowStyle(SizeType.Absolute,0));
            productHead=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=new Padding(0,0,0,14),ColumnCount=2,RowCount=4};
            photoWidth=new ColumnStyle(SizeType.Absolute,0);productHead.ColumnStyles.Add(photoWidth);Ui.Flex(productHead);
            foreach(int h in new[]{24,0,30,26})productHead.RowStyles.Add(new RowStyle(h==0?SizeType.Percent:SizeType.Absolute,h==0?100:h));
            picture=new ProductPicture(root,activeRoutes,true){Margin=new Padding(0,0,18,0)};
            productHead.Controls.Add(picture,0,0);productHead.SetRowSpan(picture,4);
            picture.OpenSource+=async delegate{var d=Product;if(d!=null&&d.ImageStore>=0)await ViewSite(d.ImageStore,d.ImageAccount,d.ImagePage);};
            imageSource=BoardStyle.Label("",BoardStyle.Coral,BoardStyle.Bold);productHead.Controls.Add(imageSource,1,0);
            heading=BoardStyle.Label("",BoardStyle.Text,BoardStyle.Title);heading.Name="ProductName";productHead.Controls.Add(heading,1,1);
            detail=BoardStyle.Label("",BoardStyle.Sub);detail.Name="ProductVariant";productHead.Controls.Add(detail,1,2);
            accounts=BoardStyle.Label("",BoardStyle.Sub,BoardStyle.Bold);productHead.Controls.Add(accounts,1,3);
            activeCard.Controls.Add(productHead,0,0);
            for(int i=0;i<4;i++)BuildOfferRow(i);
            sourcePanel=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=2,ColumnCount=1,Padding=new Padding(13,7,13,7),Margin=new Padding(0,6,0,0)};
            BoardStyle.Surface(sourcePanel,Color.FromArgb(242,248,247),Color.FromArgb(224,239,235),8);Ui.Flex(sourcePanel);
            sourcePanel.RowStyles.Add(new RowStyle(SizeType.Percent,50));sourcePanel.RowStyles.Add(new RowStyle(SizeType.Percent,50));
            sourceChoice=BoardStyle.Label("",BoardStyle.Green,BoardStyle.Heavy);sourceChoice.Name="SourceChoice";
            sourceReason=BoardStyle.Label("",BoardStyle.Sub);sourceReason.Name="SourceReason";
            sourcePanel.Controls.Add(sourceChoice,0,0);sourcePanel.Controls.Add(sourceReason,0,1);activeCard.Controls.Add(sourcePanel,0,5);
            referenceText=BoardStyle.Label("",BoardStyle.Sub,Ui.Body);referenceText.Margin=new Padding(0,6,0,0);activeCard.Controls.Add(referenceText,0,6);
            activeCard.ResumeLayout(false);catalog.Controls.Add(activeCard);
            BuildImageStrip();
            previewPager=new Panel{Height=39,Margin=Padding.Empty};var nav=Ui.Row();Ui.Flex(nav);Ui.Fixed(nav,124);Ui.Fixed(nav,73);Ui.Fixed(nav,73);
            supplierFilter=new ComboBox{Name="FilterSuppliers",AccessibleName="筛选当前货源",DropDownStyle=ComboBoxStyle.DropDownList,
                Font=BoardStyle.Normal,Anchor=AnchorStyles.Left|AnchorStyles.Right};
            supplierFilter.Items.AddRange(new object[]{"全部货源","每家一款","生产线索"});
            supplierFilter.SelectedIndex=0;
            supplierFilter.SelectedIndexChanged+=delegate{firstSuggestion=0;DrawSuggestions();};
            SetTip(supplierFilter,"每家一款按本页显示的供应商全称合并。生产线索来自列表标识或厂名，不能确认实际生产关系。");
            pageCount=Ui.Label("",Ui.Muted);nav.Controls.Add(pageCount,0,0);
            previousPage=BoardStyle.Button("上一页",69,delegate{firstSuggestion-=2;DrawSuggestions();});
            nextPage=BoardStyle.Button("下一页",69,delegate{firstSuggestion+=2;DrawSuggestions();});
            nav.Controls.Add(supplierFilter,1,0);nav.Controls.Add(previousPage,2,0);nav.Controls.Add(nextPage,3,0);previewPager.Controls.Add(nav);catalog.Controls.Add(previewPager);
            for(int i=0;i<previewCards.Length;i++)BuildPreview(i);
            // Only these labels participate in measuring the card. Revisiting the
            // same DOM status must not reflow all the marketplace tables.
            EventHandler measure=delegate{layoutDirty=true;};
            foreach(Control field in new Control[]{heading,detail,sourceChoice,sourceReason,referenceText})
                field.TextChanged+=measure;
            for(int i=0;i<4;i++){
                pricePairs[i].TextChanged+=measure;priceNotes[i].TextChanged+=measure;
            }
            for(int j=0;j<2;j++){
                sellerNotes[3,j].TextChanged+=measure;sellerReasons[j].TextChanged+=measure;
                publicCompanyLinks[j].TextChanged+=measure;socialNotes[j].TextChanged+=measure;
            }
            catalog.SizeChanged+=delegate{
                SizeCards();
                // FlowLayoutPanel computes its scroll extent before its children
                // have reflowed. Recalculate once at the final window width.
                if(!IsHandleCreated||layoutQueued||closing)return;
                layoutQueued=true;
                BeginInvoke(new Action(delegate{
                    layoutQueued=false;if(!closing&&!catalog.IsDisposed)catalog.PerformLayout();
                }));
            };
            SizeCards();DrawSuggestions();return area;
        }
        private void BuildOfferRow(int store)
        {
            var row=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=5,RowCount=4,Margin=Padding.Empty,Padding=new Padding(0,3,0,5)};
            row.SuspendLayout();
            offerRows[store]=row;BoardStyle.TopLine(row);
            Ui.Fixed(row,79);Ui.Fixed(row,170);Ui.Flex(row);Ui.Fixed(row,67);Ui.Fixed(row,62);
            for(int r=0;r<4;r++)row.RowStyles.Add(new RowStyle(SizeType.Absolute,0));
            var open=TextAction(Store.All[store].Name,async delegate{
                int account=browseAccount.SelectedIndex;var q=Product.Prices[store,account];
                var pane=Work==null?null:Work.Panes[store,account];
                bool keepGate=store==2&&pane!=null&&Store.IsPddChallenge(pane.CurrentAddress);
                await ViewSite(store,account,keepGate?null:q==null?AddressFor(store,account):q.Link);
            });
            open.Font=BoardStyle.Heavy;open.LinkColor=Brands[store];open.TextAlign=ContentAlignment.MiddleCenter;
            open.Dock=DockStyle.None;open.Anchor=AnchorStyles.Left;open.Size=new Size(63,27);
            var tint=store==0?Color.FromArgb(255,237,240):store==2?Color.FromArgb(255,238,245):BoardStyle.CoralWash;
            BoardStyle.Surface(open,tint,tint,6);row.Controls.Add(open,0,0);
            SetTip(open,"打开"+Store.All[store].Name+"商品网页");
            pricePairs[store]=new PricePairLabel{Name="Pair"+store};row.Controls.Add(pricePairs[store],1,0);
            priceNotes[store]=BoardStyle.Label("",BoardStyle.Sub,Ui.Body);priceNotes[store].Name="QuoteStatus"+store;
            row.Controls.Add(priceNotes[store],2,0);
            TableLayoutPanel shops=null;
            if(store!=3){
                shops=BoardStyle.Row();
                shops.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));shops.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
                row.Controls.Add(shops,0,2);row.SetColumnSpan(shops,5);
            }
            for(int j=0;j<2;j++){
                int account=j;
                var check=BoardStyle.Button("核价 "+(j==0?"A":"B"),60,delegate{Confirm(store,account);});
                check.Height=28;check.ForeColor=BoardStyle.Green;check.Anchor=AnchorStyles.Right;
                row.Controls.Add(check,3+j,0);
                var seller=BoardStyle.Label("",BoardStyle.Sub,Ui.Body);seller.Name="Seller"+store+j;
                sellerNotes[store,j]=seller;
                if(store==3){
                    var fields=BoardStyle.Row();sellerFields[j]=fields;
                    Ui.Flex(fields);Ui.Fixed(fields,0);Ui.Fixed(fields,0);
                    var reason=BoardStyle.Label("",BoardStyle.Sub,Ui.Body);reason.Name="SellerReason"+store+j;
                    sellerReasons[j]=reason;
                    fields.Controls.Add(seller,0,0);fields.Controls.Add(reason,1,0);
                    row.Controls.Add(fields,0,2+j);row.SetColumnSpan(fields,5);
                    var publicInfo=BoardStyle.Button("信用评级 ›",112,delegate{ShowPublicCompany(account);});
                    publicInfo.Name="FactoryReview"+j;publicInfo.Font=BoardStyle.Heavy;publicInfo.Height=31;
                    publicInfo.Anchor=AnchorStyles.Left;publicInfo.Visible=false;
                    fields.Controls.Add(publicInfo,2,0);publicCompanyLinks[j]=publicInfo;
                    var social=BoardStyle.Label("",BoardStyle.Text,BoardStyle.Heavy);social.Name="FactoryInsurance"+j;
                    social.TextAlign=ContentAlignment.MiddleRight;social.Visible=false;
                    socialNotes[j]=social;Ui.Fixed(fields,0);fields.Controls.Add(social,3,0);
                }else shops.Controls.Add(seller,j,0);
            }
            row.ResumeLayout(false);
            activeCard.Controls.Add(row,0,store+1);
        }
        private static LinkLabel TextAction(string label,Action action)
        {
            var link=new LinkLabel{Text=label,Dock=DockStyle.Fill,Margin=Padding.Empty,TextAlign=ContentAlignment.MiddleLeft,
                AutoEllipsis=true,LinkColor=Ui.Teal,ActiveLinkColor=Ui.Ink,LinkBehavior=LinkBehavior.HoverUnderline};
            link.LinkClicked+=delegate{action();};return link;
        }
        private void SizeCards()
        {
            int width=Math.Max(220,catalog.Width-SystemInformation.VerticalScrollBarWidth-2);
            catalog.SuspendLayout();
            try{
                foreach(Control c in catalog.Controls)if(c.Width!=width)c.Width=width;
                FitSources();
                if(drawnProduct!=null)FitCard();
            }finally{catalog.ResumeLayout(true);}
        }
        private static int TextWidth(Control c){
            return TextRenderer.MeasureText(c.Text,c.Font,new Size(Int32.MaxValue,Int32.MaxValue),TextFormatFlags.NoPrefix).Width;
        }
        private static int TextHeight(Control c,int width){
            return TextRenderer.MeasureText(c.Text,c.Font,new Size(Math.Max(1,width),Int32.MaxValue),
                TextFormatFlags.NoPrefix|TextFormatFlags.WordBreak|TextFormatFlags.TextBoxControl).Height;
        }
        private bool FactoryOnly(){
            return Product.Picked&&Product.ImageStore==3&&Enumerable.Range(0,3).All(k=>
                Product.Prices[k,0]==null&&Product.Prices[k,1]==null&&status[k,0]==null&&status[k,1]==null);
        }
        private void FitCard(){
            if(fittingCard||activeCard==null||Product==null||referenceText==null||activeCard.Width<350)return;
            bool focused=FactoryOnly(),hasPhoto=imageSource.Text.Length!=0;
            int rows=(focused?1:0)|(hasPhoto?2:0);
            for(int i=0;i<4;i++)for(int j=0;j<2;j++)rows=rows*2+(hasSeller[i,j]?1:0);
            for(int j=0;j<2;j++)rows=rows*2+(factoryCards[j]!=null?1:0);
            rows=rows*2+(Product.Prices[3,0]!=null||Product.Prices[3,1]!=null?1:0);
            if(!layoutDirty&&fittedWidth==activeCard.Width&&fittedRows==rows)return;
            fittedWidth=activeCard.Width;fittedRows=rows;layoutDirty=false;
            fittingCard=true;activeCard.SuspendLayout();
            try{
                int width=activeCard.Width-activeCard.Padding.Horizontal;
                int side=BoardStyle.Px(!hasPhoto?0:focused&&width>BoardStyle.Px(650)?165:145);
                photoWidth.Width=side==0?0:side+picture.Margin.Right;
                picture.Visible=hasPhoto;productHead.RowStyles[0].Height=hasPhoto?BoardStyle.Px(24):0;
                int titleWidth=width-(int)photoWidth.Width;
                var large=TextRenderer.MeasureText(heading.Text,BoardStyle.LargeTitle).Width;
                heading.Font=large>titleWidth&&large<titleWidth*1.17?BoardStyle.Title:BoardStyle.LargeTitle;
                int titleH=Math.Min(TextHeight(heading,titleWidth),heading.Font.Height*3);
                int specH=Math.Min(TextHeight(detail,titleWidth),detail.Font.Height*2);
                productHead.RowStyles[2].Height=Math.Max(BoardStyle.Px(28),specH+BoardStyle.Px(6));
                int head=Math.Max(side,titleH+(int)productHead.RowStyles[0].Height+(int)productHead.RowStyles[2].Height+
                    (int)productHead.RowStyles[3].Height+BoardStyle.Px(8));
                activeCard.RowStyles[0].Height=head+productHead.Margin.Bottom;
                int commonPrice=BoardStyle.Px(147);
                foreach(var label in pricePairs)commonPrice=Math.Max(commonPrice,TextWidth(label)+BoardStyle.Px(7));
                for(int i=0;i<4;i++){
                    var row=offerRows[i];bool visible=!focused||i==3;
                    row.Visible=visible;
                    if(!visible){activeCard.RowStyles[1+i].Height=0;continue;}
                    row.SuspendLayout();
                    int available=Math.Max(2,width-(int)(row.ColumnStyles[0].Width+row.ColumnStyles[3].Width+row.ColumnStyles[4].Width));
                    var label=priceNotes[i];
                    int remain=available-commonPrice;
                    bool below=remain<BoardStyle.Px(150)||TextHeight(label,remain)>BoardStyle.Px(40);
                    row.ColumnStyles[1].Width=Math.Min(available-1,below?available-1:commonPrice);
                    if(row.GetRow(label)!=(below?1:0)){
                        row.SetColumnSpan(label,1);
                        row.SetCellPosition(label,new TableLayoutPanelCellPosition(below?0:2,below?1:0));
                        row.SetColumnSpan(label,below?5:1);
                    }
                    row.RowStyles[0].Height=BoardStyle.Px(below?40:48);
                    row.RowStyles[1].Height=below?Math.Min(label.Font.Height*2,TextHeight(label,width))+BoardStyle.Px(5):0;
                    if(i!=3){
                        row.RowStyles[2].Height=hasSeller[i,0]||hasSeller[i,1]?BoardStyle.Px(23):0;
                    }else for(int j=0;j<2;j++){
                        var fields=sellerFields[j];var link=publicCompanyLinks[j];var social=socialNotes[j];
                        bool hasCompany=factoryCards[j]!=null;
                        fields.Visible=hasSeller[i,j];
                        int chip=hasCompany?TextWidth(link)+BoardStyle.Px(32):0;
                        int people=hasCompany?TextWidth(social)+BoardStyle.Px(19):0;
                        int why=hasCompany||sellerReasons[j].Text==""?0:Math.Min(TextWidth(sellerReasons[j])+BoardStyle.Px(6),width/2);
                        var name=sellerNotes[i,j];
                        name.Font=!hasCompany?BoardStyle.Normal:width-chip-people<BoardStyle.Px(320)?BoardStyle.Bold:BoardStyle.Heavy;
                        int nameWidth=width-chip-people-why;
                        if(hasCompany)nameWidth=Math.Min(nameWidth,TextWidth(name)+BoardStyle.Px(12));
                        fields.ColumnStyles[0].SizeType=SizeType.Absolute;fields.ColumnStyles[0].Width=Math.Max(1,nameWidth);
                        fields.ColumnStyles[1].Width=why;
                        fields.ColumnStyles[2].SizeType=SizeType.Percent;fields.ColumnStyles[2].Width=100;
                        fields.ColumnStyles[3].Width=people;
                        int h=Math.Min(name.Font.Height*2,TextHeight(name,width-chip-people-why))+BoardStyle.Px(6);
                        row.RowStyles[2+j].Height=!hasSeller[i,j]?0:Math.Max(BoardStyle.Px(hasCompany?40:26),h);
                    }
                    activeCard.RowStyles[1+i].Height=row.RowStyles.Cast<RowStyle>().Sum(r=>r.Height)+row.Padding.Vertical;
                    row.ResumeLayout(true);
                }
                bool showSource=factoryCards.Any(c=>c!=null)||hasSeller[3,0]||hasSeller[3,1]||
                    Product.Prices[3,0]!=null||Product.Prices[3,1]!=null;
                sourcePanel.Visible=showSource;
                int sourceWidth=width-sourcePanel.Padding.Horizontal;
                int lines=Math.Max(TextHeight(sourceChoice,sourceWidth),TextHeight(sourceReason,sourceWidth));
                activeCard.RowStyles[5].Height=showSource?Math.Min(BoardStyle.Px(42),Math.Max(BoardStyle.Px(23),lines+BoardStyle.Px(3)))*2+
                    sourcePanel.Padding.Vertical+sourcePanel.Margin.Vertical:0;
                activeCard.RowStyles[6].Height=referenceText.Text.Length==0?0:Math.Min(BoardStyle.Px(70),TextHeight(referenceText,width)+BoardStyle.Px(10));
                activeCard.Height=activeCard.Padding.Vertical+(int)activeCard.RowStyles.Cast<RowStyle>().Sum(r=>r.Height);
            }finally{activeCard.ResumeLayout(true);fittingCard=false;}
        }
        internal void Draw()
        {
            heading.Text=Product==null?"":ProductTitle();SetTip(heading,heading.Text);
            detail.Text=Product==null?"":(Product.Spec.Length==0?"规格待核对":"规格    "+Product.Spec);
            SetTip(detail,detail.Text);
            accounts.Text="账号 A  ·  "+RouteName(activeRoutes.A)+"      /      账号 B  ·  "+RouteName(activeRoutes.B);
            SetTip(accounts,"当前网页网络配置   A "+Routes.Label(activeRoutes.A)+" / B "+Routes.Label(activeRoutes.B));
            bool apiPhoto=Product!=null&&Product.ImageUrl.Length==0&&Product.CatalogPhoto!="";
            if(apiPhoto)ShowReferencePhoto(Product.CatalogPhoto);else picture.Display(Product);
            string source=apiPhoto?"淘宝接口 · 商品图":Product==null||Product.ImageStore<0||Product.ImageUrl.Length==0?"":Store.All[Product.ImageStore].Name+"  ·  商品主图";
            imageSource.Text=source+(source!=""&&Product.Spec.Length!=0?"    颜色和款式以所选规格为准":"");
            if(Product!=null){
                for(int i=0;i<4;i++){
                    var a=Product.Prices[i,0];var b=Product.Prices[i,1];
                    if(i==2){if(a!=null&&a.Basis=="搜索参考")a=null;if(b!=null&&b.Basis=="搜索参考")b=null;}
                    string stateA=WebState(a,i,0),stateB=WebState(b,i,1);
                    string value=(a==null?"—":a.Price)+" / "+(b==null?"—":b.Price);
                    pricePairs[i].Text=value;pricePairs[i].ForeColor=a!=null||b!=null?PriceInk:Ui.Muted;
                    bool different=a!=null&&b!=null&&!Store.SameDetail(Store.All[i],a.Link,b.Link);
                    bool auto=Product.MatchedLinks[i]!=null;
                    priceNotes[i].Text=i==2?"A  "+ShortPddState(stateA,0)+"\nB  "+ShortPddState(stateB,1):
                        (auto?"已自动选款 · ":"")+(different?"不同链接 · ":"")+"A "+stateA+" / B "+stateB;
                    string info="网页账号 A / B   "+value+"\n"+WebEvidence("A",a,stateA)+"\n"+WebEvidence("B",b,stateB);
                    if(i==2)for(int j=0;j<2;j++){
                        var scan=pddScans[j];
                        if(scan.Version==lookupVersion&&scan.Cards!=null)info+="\n"+(j==0?"A":"B")+"  "+scan.Cards+"。已尝试 "+scan.Tried.Count+" 张";
                    }
                    if(auto)info+="\n自动选择："+Product.MatchedTitles[i]+"\n"+Product.MatchedLinks[i];
                    DrawSeller(i,0,a);DrawSeller(i,1,b);
                    if(!hasSeller[i,0]&&!hasSeller[i,1]&&(a!=null||b!=null))
                        info+="\n"+sellerNotes[i,0].AccessibleDescription+"\n"+sellerNotes[i,1].AccessibleDescription;
                    priceNotes[i].AccessibleDescription=info;
                    SetTip(pricePairs[i],info);SetTip(priceNotes[i],info);
                }
                DrawSourceChoice();
            }
            DrawReferences();
            activeCard.Visible=Product!=null&&!PhotoView&&!supplierList;
            for(int j=0;j<2;j++){
                var cached=savedDialogs[j];
                if(cached!=null&&(Product==null||!cached.Reusable(factoryCards[j]))){
                    savedDialogs[j]=null;cached.Dispose();
                }
            }
            if(Product!=drawnProduct){drawnProduct=Product;firstSuggestion=0;DrawSuggestions();catalog.AutoScrollPosition=Point.Empty;}
            photoStart.Visible=!PhotoView&&Product==null&&!supplierList&&suggestions.Length==0;
            empty.Visible=!PhotoView&&supplierList&&suggestions.Length==0;
        }
        private string ShortPddState(string state,int account){
            string cards=pddScans[account].Cards;
            // The complete diagnostics remain in the account tooltip. One long
            // search-card summary must never push the other account offscreen.
            if(!String.IsNullOrEmpty(cards)&&state.EndsWith(" · "+cards,StringComparison.Ordinal))
                return state.Substring(0,state.Length-cards.Length-3);
            return state;
        }
        private SellerDetails CardSeller(int i,int j,Offer offer,out string selected){
            var s=offer==null?null:offer.Seller;
            selected=offer!=null?offer.Link:Product.Picked&&Product.ImageStore==i?Product.ImagePage:Product.MatchedLinks[i];
            if(s==null){
                var observed=Product.UnpricedSellers[i,j];
                if(observed!=null&&Store.SameDetail(Store.All[i],selected,observed.Item1))s=observed.Item2;
            }
            return s;
        }
        private void DrawSeller(int i,int j,Offer offer)
        {
            string selected;var s=CardSeller(i,j,offer,out selected);
            var fallback=i==3?null:Product.SellerFallback(i,j,selected);
            string shopName=s==null?null:s.ShopName;
            if(fallback!=null&&String.IsNullOrWhiteSpace(shopName)&&!String.IsNullOrWhiteSpace(fallback.ShopName))shopName=fallback.ShopName+"（上次）";
            string account=j==0?"A":"B",shop=String.IsNullOrWhiteSpace(shopName)?"店铺未取到":shopName;
            string platformCompany=i==3&&s!=null?s.PlatformCompany:null;
            var label=sellerNotes[i,j];
            string caption=i!=3?account+"   "+shop:String.IsNullOrWhiteSpace(platformCompany)?
                account+"  "+shop+" · 注册公司：未取到":account+"  工厂 / 供应商  "+platformCompany;
            string missing=sellerReadStatus[i,j]??(IsHaltStatus(status[i,j])?status[i,j]:null);
            string info=caption+"\n主体依据："+(i!=3?SellerDetails.CompanyOnly1688:SellerField(s==null?missing:s.ResolveBasis))+
                "\n页面备注："+SellerField(s==null?null:String.Join("、",new[]{s.ShopKind,s.SourceHint}.Concat(s.Badges).Where(v=>!String.IsNullOrWhiteSpace(v))));
            string shopReason=s!=null&&String.IsNullOrWhiteSpace(s.ShopName)?s.ShopReason:null;
            string companyReason=i!=3?SellerDetails.CompanyOnly1688:s==null?null:s.CompanyReason;
            var restriction=Product.SellerRestrictions[i,j];
            // With no seller evidence on either side, reserve the row for prices.
            // Keep the per-account explanation in the quote's accessible details.
            hasSeller[i,j]=s!=null||fallback!=null||restriction!=null;
            if(restriction!=null){
                if(String.IsNullOrWhiteSpace(shopName))shopReason=restriction.ShopReason;
                if(i==3&&String.IsNullOrWhiteSpace(platformCompany))companyReason=restriction.CompanyReason;
                info+="\n当前网页："+restriction.ResolveBasis;
            }
            if(String.IsNullOrWhiteSpace(shopName)&&String.IsNullOrEmpty(shopReason))shopReason=missing;
            if(!String.IsNullOrWhiteSpace(platformCompany))companyReason=null;
            else if(String.IsNullOrEmpty(companyReason))companyReason=missing;
            if(!String.IsNullOrEmpty(shopReason))info+="\n店名原因："+shopReason;
            if(!String.IsNullOrEmpty(companyReason))info+="\n注册公司原因："+companyReason;
            if(i==3){
                var publicInfo=publicCompanyLinks[j];
                publicInfo.Visible=!String.IsNullOrWhiteSpace(platformCompany);
                string detail=PublicCompanyText(s,platformCompany,offer);
                publicInfo.Tag=detail;
                var card=factoryCards[j]=detail==null?null:new FactoryCard(Product,selected,s,detail,
                    pendingCompanies.ContainsKey(PublicCompany.Key(platformCompany)));
                var social=socialNotes[j];social.Visible=card!=null;
                if(card!=null){
                    string grade="信用评级 "+card.GradeLabel+"  ›";
                    if(publicInfo.Text!=grade){
                        publicInfo.Text=grade;
                        publicInfo.MinimumSize=new Size(TextWidth(publicInfo)+BoardStyle.Px(22),BoardStyle.Px(31));
                        publicInfo.Size=publicInfo.MinimumSize;
                    }
                    publicInfo.ForeColor=BoardStyle.GradeInk(card.GradeLabel);
                    publicInfo.BackColor=BoardStyle.GradeWash(card.GradeLabel);
                    publicInfo.AccessibleName=account+" · "+platformCompany+"，"+card.GradeLabel+"，查看信用评级依据";
                    social.Text="社保 "+card.Headcount;
                    SetTip(social,"缴纳社保人数  "+(card.Insurance==null?card.Headcount:card.Insurance.Display()));
                }
                SetTip(publicInfo,card==null?null:card.Assessment.Grade+" · "+card.Assessment.Reason+"\n点开查看评级依据、参保年度及直接股东");
                if(detail!=null)info+="\n\n"+detail;
                if(publicCompanyDialogs[j]!=null)publicCompanyDialogs[j].Present(card);
            }
            bool idle=!hasSeller[i,j]&&offer==null&&status[i,j]==null;
            if(i!=3){
                label.ForeColor=String.IsNullOrWhiteSpace(shopName)?BoardStyle.Sub:BoardStyle.Text;
                if(!hasSeller[i,j]&&offer==null)caption=account+"   "+(idle?"尚未查询":"暂未取得店名");
            }else{
                var reason=sellerReasons[j];
                reason.Text=factoryCards[j]!=null||idle?"":String.Join(" · ",
                    new[]{shopReason==null?null:"店名："+shopReason,companyReason==null?null:"公司："+companyReason}.Where(x=>x!=null));
                SetTip(reason,info);
                if(idle)caption=account+"  尚未查询";
                label.ForeColor=idle?Ui.Muted:Ui.Ink;
            }
            label.Text=caption;
            label.AccessibleDescription=info;SetTip(label,info);
        }
        private string PublicCompanyText(SellerDetails seller,string displayed,Offer offer){
            if(String.IsNullOrWhiteSpace(displayed))return null;
            bool current=seller!=null&&!String.IsNullOrWhiteSpace(seller.PlatformCompany);
            var profile=seller==null?null:seller.CompanyPublicInfo;
            if(current&&(profile==null||profile.Factory==null)&&companyLookupReady&&!closing){
                var task=companies.SearchPublicCompany(seller.PlatformCompany);
                if(task.Status==TaskStatus.RanToCompletion){
                    if(profile!=task.Result&&(task.Result.Factory!=null||profile==null||profile.SocialInsurance.Status==PublicFact.Unavailable)){
                        profile=seller.CompanyPublicInfo=task.Result;
                    }
                }
                else{
                    string key=PublicCompany.Key(seller.PlatformCompany);Task<PublicCompany> existing;
                    if(!pendingCompanies.TryGetValue(key,out existing)||existing!=task){
                        pendingCompanies[key]=task;RefreshPublicCompany(key,task);
                    }
                }
            }
            string brand=offer!=null&&offer.Identity!=null&&!String.IsNullOrWhiteSpace(offer.Identity.brand)?offer.Identity.brand:seller==null?null:seller.ProductBrand;
            if(profile!=null&&profile.Factory!=null&&profile.Factory.CodeMismatch(seller))
                return "平台直接展示："+displayed+"\n同名企业的统一社会信用代码不一致，未引用查询结果。";
            string missing=current&&companyLookupReady&&!closing?"正在查询企业公开信息":"本次尚未查到企业公开信息";
            var facts=profile==null?new PublicFact[5]:new[]{profile.SocialInsurance,profile.Revenue,profile.TaxPaid,profile.ParentCompany,profile.BrandRelationship(brand)};
            string[] labels={"社保人数","营业额","纳税额","母公司 / 控股 / 集团","与品牌的关系"+(String.IsNullOrWhiteSpace(brand)?"":"（"+brand+"）")};
            return "平台直接展示："+displayed+"\n企业信息按公司全称匹配。请核对店铺登记主体和商品实际生产商。\n\n"+
                String.Join("\n\n",labels.Select((label,i)=>label+"："+(facts[i]==null?missing:facts[i].Display())));
        }
        private async void RefreshPublicCompany(string company,Task<PublicCompany> task){
            // Defer redraw even when the shared task completes during a draw.
            await Task.Yield();
            await task;
            Task<PublicCompany> current;
            if(!pendingCompanies.TryGetValue(company,out current)||current!=task)return;
            pendingCompanies.Remove(company);
            if(!closing&&!IsDisposed&&Product!=null)Draw();
        }
        private void ShowPublicCompany(int account){
            var card=factoryCards[account];if(card==null)return;
            var dialog=savedDialogs[account];savedDialogs[account]=null;
            if(dialog!=null&&dialog.Reusable(card))dialog.Reopen(card);
            else{
                if(dialog!=null)dialog.Dispose();
                dialog=CreateFactoryDialog(account,card);
            }
            publicCompanyDialogs[account]=dialog;
            try{dialog.ShowDialog(this);}
            finally{
                publicCompanyDialogs[account]=null;
                if(!closing&&Product==card.Product&&dialog.Reusable(factoryCards[account]))savedDialogs[account]=dialog;
                else dialog.Dispose();
            }
        }
        private FactoryDialog CreateFactoryDialog(int account,FactoryCard card){
            return new FactoryDialog(card,account,root,companies,delegate(FactoryProfile selected,PublicCompany fresh){
                var now=factoryCards[account];
                if(!card.Matches(now)||Product!=card.Product)return false;
                var s=now.Seller;
                if(selected!=null&&(selected.Company!=now.Company||selected.CodeMismatch(s)))return false;
                if(fresh!=null){
                    foreach(var peer in factoryCards)
                        if(peer!=null&&peer.Company==fresh.Name)peer.Seller.CompanyPublicInfo=fresh;
                }
                else s.SelectedFactory=selected;
                Draw();
                return true;
            });
        }
        private static string SellerField(string value){return String.IsNullOrWhiteSpace(value)?"未取到":value;}
        private void DrawSourceChoice()
        {
            var cards=factoryCards.Where(c=>c!=null).ToArray();
            var card=cards.FirstOrDefault();
            bool same=card!=null&&cards.All(c=>c.Company==card.Company&&
                c.GradeLabel==card.GradeLabel&&c.Assessment.Reason==card.Assessment.Reason&&c.Headcount==card.Headcount&&
                c.Profile==card.Profile);
            sourceChoice.Text=card==null?"源头工厂：未核验":!same?"A / B 的资料来源不同，请分别查看信用评级":card.Loading?"正在查询同名企业的公开信息…":
                card.Assessment.Reason;
            sourceChoice.ForeColor=same?BoardStyle.GradeInk(card.GradeLabel):BoardStyle.Sub;
            string explanation=card==null?"1688 商品详情展示公司全称后可查看信用评级。":"点击公司名后的信用评级查看股东、社保和判断依据。";
            if(same&&card.Profile!=null&&!card.Profile.CodeMismatch(card.Seller)&&!card.Profile.Conflict&&card.Profile.Owners.Length>0){
                var owner=card.Profile.Owners.First();
                explanation="直接股东  "+owner.Name+"  "+OwnerRow.Pct(owner.Percent)+(card.Profile.Owners.Length>1?"  等 "+card.Profile.Owners.Length+" 名":"")+
                    (card.Insurance!=null&&!String.IsNullOrEmpty(card.Insurance.Year)?"    ·    参保人数来自 "+card.Insurance.Year+" 年报":"");
            }
            sourceReason.Text=explanation;
            SetTip(sourceChoice,sourceChoice.Text+"\n"+sourceReason.Text);
            SetTip(sourceReason,sourceReason.Text);
        }
        private void ShowReferencePhoto(string url){picture.Display(1,Product.ImageAccount,url);}
        private static string RouteName(string route){return route.Length==0||route==Routes.Direct?Routes.Label(route):"代理";}
        private string WebState(Offer offer,int store,int account){
            string state=status[store,account];
            if(offer==null){
                if(!String.IsNullOrEmpty(state))return state;
                if(Product.SupplierOnly&&store==3&&account!=Product.ImageAccount)return "未查询";
                string listing;
                var saved=CardSeller(store,account,null,out listing);
                if(saved!=null&&store==3&&!String.IsNullOrWhiteSpace(saved.PlatformCompany))return "已读供应商，未取得规格价";
                return saved!=null&&!String.IsNullOrWhiteSpace(saved.ShopName)?"已读店铺，未取得报价":"待查询";
            }
            string basis=offer.Confirmed?"已核对应付":offer.Basis;
            return (offer.SeenThisRun?"":"上次")+basis+(state==null||state==offer.Basis?"":" · "+state);
        }
        private static string WebEvidence(string account,Offer offer,string state){
            return account+" "+state+(offer==null?"":"   "+offer.At+"   "+(offer.Route==null?"采价网络未记录":Routes.Label(offer.Route))+"\n"+offer.Name+"   "+offer.MatchNote+"\n"+offer.Link);
        }
        private void BuildPreview(int slot)
        {
            var card=new TableLayoutPanel{Height=158,ColumnCount=2,RowCount=4,Padding=new Padding(14),Margin=new Padding(0,0,0,9)};
            BoardStyle.Surface(card,Color.White);
            Ui.Fixed(card,146);Ui.Flex(card);card.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute,31));card.RowStyles.Add(new RowStyle(SizeType.Absolute,0));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
            previewCards[slot]=card;var photo=new ProductPicture(root,activeRoutes);previewPhotos[slot]=photo;
            card.Controls.Add(photo,0,0);card.SetRowSpan(photo,4);photo.OpenSource+=delegate{ChoosePreview(slot,supplierPicks[slot].Visible);};
            var label=BoardStyle.Label("",BoardStyle.Text,BoardStyle.Section);label.Name="PreviewTitle"+slot;previewNames[slot]=label;card.Controls.Add(label,1,0);
            previewFacts[slot]=BoardStyle.Label("",BoardStyle.Sub);card.Controls.Add(previewFacts[slot],1,1);
            var supplier=BoardStyle.Label("",BoardStyle.Green,BoardStyle.Bold);
            supplier.Name="PreviewSupplier"+slot;supplier.AutoEllipsis=true;previewCompanies[slot]=supplier;card.Controls.Add(supplier,1,2);
            var actions=Ui.Row();Ui.Fixed(actions,136);Ui.Flex(actions);
            var pick=TextAction("比较这件商品 →",delegate{ChoosePreview(slot);});pick.Name="PickPreview"+slot;
            previewPicks[slot]=pick;
            supplierPicks[slot]=TextAction("查这家工厂 →",delegate{ChoosePreview(slot,true);});supplierPicks[slot].Name="SupplierPick"+slot;
            pick.Font=BoardStyle.Bold;pick.LinkColor=BoardStyle.Sub;supplierPicks[slot].Font=BoardStyle.Heavy;
            supplierPicks[slot].LinkColor=BoardStyle.Green;
            actions.Controls.Add(supplierPicks[slot],0,0);actions.Controls.Add(pick,1,0);
            card.Controls.Add(actions,1,3);catalog.Controls.Add(card);
        }
        private async Task FindSuppliers(){
            ClosePhotoView();
            string query=name.Text.Trim();
            Uri direct;bool linked=Store.TryLink(query,out direct);
            if(linked&&(Store.For(direct)!=Store.All[3]||!Store.IsProduct(direct))){
                Notice("请粘贴 1688 商品详情链接。其他平台可先点「四站比价」，再用商品主图找厂。");return;
            }
            if(!linked&&(query.Length==0||query.Length>220||query.StartsWith("http",StringComparison.OrdinalIgnoreCase))){
                Notice("请输入商品关键词或 1688 商品详情链接，也可点「以图找厂」。");name.Focus();return;
            }
            int account=Math.Max(0,browseAccount.SelectedIndex);
            var pane=Work==null?null:Work.Panes[3,account];Uri address;
            if(pane!=null&&(pane.HasInlineGate||Uri.TryCreate(pane.CurrentAddress,UriKind.Absolute,out address)&&
                Store.All[3].SellerPageGate(address)==SellerLookup.Blocked)){
                await ViewSite(3,account,null);Notice("1688 需要平台验证，已停止自动查询。");return;
            }
            if(linked){
                string chosen=Store.DetailAddress(Store.All[3],direct.AbsoluteUri);
                if(String.IsNullOrEmpty(chosen)){Notice("未识别到 1688 商品编号。");return;}
                ++lookupVersion;StartSupplierDetail(account,chosen,"1688商品 "+DeviceCheck.Listing(Store.All[3],chosen),"",spec.Text);
                await ViewSite(3,account,null);return;
            }
            Notice("正在搜索 1688，将自动筛选并对比供应商。");
            RequestSources(account,query,false);
            ++suggestionVersion;suggestions=new ShopPane.Observation[0];sourcePane=null;sourcePage=null;firstSuggestion=0;
            supplierList=true;scrollToSuppliers=true;empty.Text="正在搜索 1688 货源…";supplierFilter.SelectedIndex=0;DrawSuggestions();
            catalog.AutoScrollPosition=Point.Empty;
            await ViewSite(3,account,Store.All[3].Search(query));
        }
        private async void ChoosePreview(int slot,bool supplierOnly=false)
        {
            var item=previewItems[slot];
            if(item==null||sourcePane==null||sourcePage==null||!sourcePane.DocumentReady||!IsBrowsed(sourcePane)||sourcePane.CurrentAddress!=sourcePage.AbsoluteUri){
                Notice("平台网页已切换，请重新选取商品。");RefreshSuggestions();return;
            }
            if(Store.IsImageResults(sourcePage))await SelectImageResult(sourcePane,item,sourcePage,supplierOnly);
            else PickCard(sourcePane,item,sourcePage,supplierOnly);
            if(supplierOnly)catalog.AutoScrollPosition=Point.Empty;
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
            if(currentSources!=null&&!SameSearch(currentSources))EndSources();
            if(sourcePane!=null&&(sourcePane!=pane||sourcePage==null||pane==null||pane.CurrentAddress!=sourcePage.AbsoluteUri)){
                suggestions=new ShopPane.Observation[0];sourcePane=null;sourcePage=null;firstSuggestion=0;DrawSuggestions();
            }
            if(pane==null||!pane.DocumentReady||!Uri.TryCreate(pane.CurrentAddress,UriKind.Absolute,out page))return;
            // The old document may finish while the requested search is still
            // queued in WebView2. It cannot end or consume a new shortlist.
            if(sourceRequest>=0&&pane.AwaitingNavigation)return;
            if(supplierList&&scrollToSuppliers&&pane.Market.Index==3&&!pane.Market.IsSearch(page)&&pane.PhotoGate(false)==null)return;
            if(PhotoView){
                if(pane.PhotoGate()!=null){StopImageSearch(pane.PhotoGate()+"，已停止自动请求。");return;}
                if(!Store.IsImageResults(page)){
                    if(pane.CurrentAddress!=Store.All[3].Home)ClosePhotoView();
                    return;
                }
            }
            if(supplierList&&(pane.Market.Index!=3||!pane.Market.IsSearch(page)&&!scrollToSuppliers)){
                supplierList=false;DrawSuggestions();
            }
            if(supplierList&&pane.Market.Index==3&&pane.PhotoGate()!=null){
                sourceRequest=-1;empty.Text=pane.PhotoGate()+"，已停止自动查询。";Notice(empty.Text);return;
            }
            if(Store.For(page)!=pane.Market||Store.IsProduct(page))return;
            try{
                bool suppliers=pane.Market.Index==3&&pane.Market.IsSearch(page),byImage=Store.IsImageResults(page);
                ulong document=pane.DocumentId;
                bool partial=false;
                // Search results arrive asynchronously after DOMContentLoaded.
                // Inspect only offer links during the short, frequent reads.
                foreach(int wait in suppliers?SupplierWaits:SuggestionWaits){
                    if(wait>0)await Task.Delay(wait);
                    if(closing||version!=suggestionVersion||!IsBrowsed(pane)||pane.CurrentAddress!=page.AbsoluteUri||
                        !pane.DocumentReady||pane.DocumentId!=document||pane.HasInlineGate)return;
                    // A DOM read doesn't navigate. Ignore the navigation header
                    // until there are actual selectable product links.
                    if((byImage||sourceRequest>=0&&suppliers)&&await pane.ImagePageBlocked()){
                        if(version==suggestionVersion&&IsBrowsed(pane)&&!pane.AwaitingNavigation&&pane.DocumentId==document&&pane.CurrentAddress==page.AbsoluteUri){
                            sourceRequest=-1;
                            if(byImage)StopImageSearch("1688 需要平台验证，已停止自动请求。");
                            else{empty.Text="1688 需要平台验证，已停止自动查询。";Notice(empty.Text);}
                        }
                        return;
                    }
                    var items=await pane.Cards(false,suppliers&&wait<1400);
                    if(closing||version!=suggestionVersion||!IsBrowsed(pane)||pane.CurrentAddress!=page.AbsoluteUri)return;
                    if(pane.DocumentId!=document||!pane.DocumentReady||pane.HasInlineGate)return;
                    if(items.Length==0)continue;
                    if(partial){
                        // Keep the first cards stable under the mouse even when
                        // the website renders later rows in a different order.
                        Func<ShopPane.Observation,string> key=x=>Store.DetailAddress(pane.Market,x.url)??x.title+"\n"+x.image+"\n"+(x.seller==null?"":x.seller.ShopName);
                        var seen=new System.Collections.Generic.HashSet<string>(suggestions.Select(key));
                        var more=items.Where(x=>seen.Add(key(x))).ToArray();
                        if(more.Length>0){suggestions=suggestions.Concat(more).Take(40).ToArray();DrawSuggestions();}
                        if(suggestions.Length>=8||wait>=450){StartSources(pane,page,document);return;}
                        continue;
                    }
                    sourcePane=pane;sourcePage=page;suggestions=items;
                    if(byImage&&PhotoView&&currentSources==null)ImageStatus("正在按主图、公司名称和生产线索筛选候选货源。");
                    bool showResults=scrollToSuppliers&&pane.Market.Index==3&&pane.Market.IsSearch(page);
                    if(showResults){
                        firstSuggestion=0;scrollToSuppliers=false;
                        if(!byImage)Notice("已读到 1688 货源，正在合并同名供应商。");
                    }
                    DrawSuggestions();
                    if(showResults)catalog.AutoScrollPosition=Point.Empty;
                    partial=suppliers&&items.Length<8&&wait<450;
                    if(!partial){StartSources(pane,page,document);return;}
                }
                if(partial){StartSources(pane,page,document);return;}
                if(PhotoView&&byImage&&!partial&&version==suggestionVersion)StopImageSearch("未读到可选的商品卡，请在右侧核对 1688 图搜结果。");
                else if(supplierList&&!partial&&version==suggestionVersion){
                    sourceRequest=-1;empty.Text="本次没有读到可选的 1688 货源，请查看右侧网页或换个关键词。";Notice(empty.Text);
                }
            }catch(Exception){
                if(version!=suggestionVersion)return;
                if(PhotoView)StopImageSearch("图搜结果读取中断，请查看右侧网页。");
                else if(supplierList){sourceRequest=-1;empty.Text="未能读取本次货源，请查看右侧 1688 网页。";Notice(empty.Text);}
            }
        }
        internal static ShopPane.Observation[] FilterOffers(ShopPane.Observation[] rows,int mode){
            if(mode==2)return rows.Where(x=>x.seller!=null&&!String.IsNullOrWhiteSpace(x.seller.ShopKind)).ToArray();
            if(mode!=1)return rows;
            var names=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            return rows.Where(x=>x.seller==null||String.IsNullOrWhiteSpace(x.seller.ShopName)||names.Add(x.seller.ShopName.Trim())).ToArray();
        }
        private void DrawSuggestions()
        {
            var items=suggestions.Where(c=>PhotoView||sourcePane!=null&&sourcePane.Market.Index==3||Product==null||Product.ImageUrl!=c.image||Product.Name!=c.title).ToArray();
            bool suppliers=sourcePane!=null&&sourcePane.Market.Index==3;
            supplierFilter.Visible=suppliers;
            if(suppliers)items=FilterOffers(items,supplierFilter.SelectedIndex);
            int pages=(items.Length+1)/2;firstSuggestion=Math.Max(0,Math.Min(firstSuggestion,(pages-1)*2));
            previewPager.Visible=items.Length>0||suppliers&&suggestions.Length>0;previousPage.Visible=nextPage.Visible=pages>1;
            previousPage.Enabled=firstSuggestion>0;nextPage.Enabled=firstSuggestion+2<items.Length;
            pageCount.Text=sourcePane==null?"":sourcePane.Market.Name+"网页中的商品 · 账号 "+sourcePane.Account+(pages>1?"    "+(firstSuggestion/2+1)+" / "+pages:"");
            if(suppliers){
                int names=items.Where(x=>x.seller!=null&&!String.IsNullOrWhiteSpace(x.seller.ShopName)).Select(x=>x.seller.ShopName).Distinct().Count();
                pageCount.Text="1688 "+(PhotoView?"图搜":"货源")+" "+sourcePane.Account+"   ·   "+items.Length+" 款   ·   "+names+" 个供应商名称"+
                    (pages>1?"    "+(firstSuggestion/2+1)+" / "+pages:"");
                SetTip(pageCount,"仅统计本次返回的货源和可识别的名称。同名店铺仍需核对登记主体。");
                if(items.Length==0&&suggestions.Length>0)pageCount.Text="未见明确生产线索，可切回全部货源";
            }
            for(int i=0;i<previewCards.Length;i++){
                int k=firstSuggestion+i;var item=k<items.Length?items[k]:null;previewItems[i]=item;previewCards[i].Visible=item!=null;
                if(item==null)continue;
                previewNames[i].Text=item.title;SetTip(previewNames[i],item.title);
                bool ali=suppliers;
                var supplier=previewCompanies[i];
                string shop=ali&&item.seller!=null?item.seller.ShopName:null;
                string kind=ali&&item.seller!=null?item.seller.ShopKind:null;
                supplier.Text=(String.IsNullOrWhiteSpace(kind)?"供应商":kind=="厂名线索"?kind:"平台标识「"+kind+"」")+" · "+
                    (String.IsNullOrWhiteSpace(shop)?"全称待查，请查看详情":shop);
                supplier.ForeColor=String.IsNullOrWhiteSpace(shop)?BoardStyle.Sub:BoardStyle.Green;
                supplier.Visible=ali;SetTip(supplier,supplier.Text+"。列表仅供选品，主体和评级以本次详情查询为准。");
                previewCards[i].Height=BoardStyle.Px(ali?188:158);
                previewCards[i].RowStyles[2].Height=BoardStyle.Px(ali?30:0);
                SetTip(previewFacts[i],"");
                if(PhotoView){
                    supplierPicks[i].Visible=true;
                    ShowPreviewPhoto(i,3,imageAccount,item.image);
                    previewFacts[i].Text="1688 外观候选    ·    规格和生产方待核对";
                    CompareVisiblePhoto(i,item,imageEpoch);
                    continue;
                }
                Uri u;bool detailPage=Store.TryLink(item.url,out u)&&Store.For(u)==sourcePane.Market&&Store.IsProduct(u);
                supplierPicks[i].Visible=sourcePane.Market.Index==3&&(detailPage||Store.IsImageResults(sourcePage));
                decimal amount;
                if(detailPage&&DeviceCheck.TryAmount(item.amount,out amount)){
                    string price="¥"+amount.ToString("0.##");
                    previewFacts[i].Text=(sourcePane.Account=="A"?price+" / —":"— / "+price)+"    "+sourcePane.Market.Name+" · 网页列表参考";
                }else previewFacts[i].Text=sourcePane.Market.Name+(detailPage?"  ·  打开详情核对规格价":"  ·  列表商品，待提供详情");
                ShowPreviewPhoto(i,sourcePane.Market.Index,sourcePane.Account=="A"?0:1,item.image);
            }
            activeCard.Visible=Product!=null&&!PhotoView&&!supplierList;
            photoStart.Visible=!PhotoView&&Product==null&&!supplierList&&suggestions.Length==0;
            empty.Visible=!PhotoView&&supplierList&&suggestions.Length==0;
        }
        private void ShowPreviewPhoto(int slot,int store,int account,string url){previewPhotos[slot].Display(store,account,url);}
    }
}
