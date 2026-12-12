using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace TwinShop
{
    internal sealed class FactoryCard
    {
        internal readonly Comparison Product;
        internal readonly SellerDetails Seller;
        internal readonly FactoryProfile Profile;
        internal readonly FactoryAssessment Assessment;
        internal readonly PublicFact Insurance;
        internal string Headcount{
            get{
                if(Insurance==null)return Loading?"查询中":"未取得";
                return Insurance.Status==PublicFact.Disclosed?Insurance.Value:Insurance.Status;
            }
        }
        internal string GradeLabel{
            get{return Loading?"查询中":Assessment.Grade.Split(' ')[0];}
        }
        internal readonly string Listing,Company,Details;
        internal readonly bool Loading;
        internal FactoryCard(Comparison product,string listing,SellerDetails seller,string details,bool loading=false){
            Product=product;Listing=listing;Seller=seller;Details=details;
            Company=PublicCompany.Key(seller.PlatformCompany);
            Profile=seller.SelectedFactory??(seller.CompanyPublicInfo==null?null:seller.CompanyPublicInfo.Factory);
            Loading=loading&&Profile==null;
            if(Profile!=null&&!Profile.CodeMismatch(seller)){
                Insurance=Profile.Insurance;
                var auto=seller.CompanyPublicInfo;
                if(Insurance==null&&auto!=null&&auto.Factory!=null&&!auto.Factory.CodeMismatch(seller)&&
                    (String.IsNullOrEmpty(auto.Factory.CreditCode)||String.IsNullOrEmpty(Profile.CreditCode)||auto.Factory.CreditCode==Profile.CreditCode))
                    Insurance=auto.SocialInsurance;
            }else if(Profile==null&&seller.CompanyPublicInfo!=null)Insurance=seller.CompanyPublicInfo.SocialInsurance;
            Assessment=FactoryAssessment.Evaluate(seller,Profile,Profile!=null&&Profile.Source.StartsWith("用户粘贴",StringComparison.Ordinal));
        }
        internal bool Matches(FactoryCard other){
            return other!=null&&Product==other.Product&&Company==other.Company&&Listing==other.Listing;
        }
    }

    internal sealed class FactoryDialog : Form
    {
        private readonly FactoryCard initial;
        private readonly Func<FactoryProfile,PublicCompany,bool> save;
        private readonly Label grade=BoardStyle.Label("",Color.White,BoardStyle.Section),
            reason=BoardStyle.Label("",BoardStyle.Text,BoardStyle.Heavy),next=BoardStyle.Label("",BoardStyle.Sub,Ui.Body),
            overview=BoardStyle.Label("",BoardStyle.Sub,Ui.Body),notice=BoardStyle.Label("",BoardStyle.Sub,Ui.Body);
        private readonly DataGridView table=new DataGridView();
        private readonly Label insured=BoardStyle.Label("",BoardStyle.Text,BoardStyle.Amount),period=BoardStyle.Label("",BoardStyle.Sub,Ui.Body);
        private readonly TableLayoutPanel equity=new TableLayoutPanel(),score=new TableLayoutPanel();
        private readonly TableLayoutPanel page=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=7,Padding=new Padding(20,7,20,10)};
        private readonly Label[] factValues=new Label[5];
        private readonly FlowLayoutPanel basis=new FlowLayoutPanel{AutoScroll=true,WrapContents=false,FlowDirection=FlowDirection.TopDown,
            Dock=DockStyle.Fill,BackColor=Color.White,Margin=Padding.Empty};
        private string basisText;
        private string[] profileSections;
        private readonly Action<int> select;
        private readonly ToolTip tips=new ToolTip();
        private readonly Button refresh,lookup,paste,restore;
        private bool busy,editable;
        private FactoryProfile shown;
        private void SizeProfile(){
            basis.SuspendLayout();
            int width=Math.Max(200,basis.Width-SystemInformation.VerticalScrollBarWidth-10);
            foreach(Control field in basis.Controls){
                field.Width=width;
                var box=field as TextBox;
                if(box!=null){
                    int last=Math.Max(0,box.TextLength-1);
                    int lines=box.GetLineFromCharIndex(last)+1;
                    int native=box.GetPositionFromCharIndex(last).Y+box.Font.Height;
                    box.Height=Math.Max(native,Math.Max(lines,box.Lines.Length)*box.Font.Height)+BoardStyle.Px(7);
                }
            }
            basis.ResumeLayout(true);
        }
        private void BindProfile(){
            var sections=profileSections;
            if(sections==null)return;
            string content=String.Join("\n",sections);
            if(content==basisText)return;
            basisText=content;basis.SuspendLayout();
            for(int i=0;i<sections.Length;i+=2){
                if(basis.Controls.Count<=i){
                    var title=BoardStyle.Label(sections[i],BoardStyle.Green,BoardStyle.Heavy);
                    title.Dock=DockStyle.None;title.Height=BoardStyle.Px(32);title.Margin=Padding.Empty;
                    if(i>0)BoardStyle.TopLine(title);
                    basis.Controls.Add(title);
                    basis.Controls.Add(new TextBox{ReadOnly=true,BorderStyle=BorderStyle.None,BackColor=Color.White,
                        AccessibleName=sections[i],ForeColor=BoardStyle.Text,Font=BoardStyle.Normal,Multiline=true,
                        Margin=Padding.Empty,WordWrap=true,TabStop=true});
                }
                basis.Controls[i+1].Text=sections[i+1].Replace("\r\n","\n").Replace("\n",Environment.NewLine);
            }
            basis.ResumeLayout(true);
        }
        internal bool Reusable(FactoryCard card){
            return !IsDisposed&&!Disposing&&!busy&&initial.Matches(card)&&initial.Seller==card.Seller;
        }
        internal void Reopen(FactoryCard card){
            if(page.Parent==null)Controls.Add(page);
            notice.Text="";select(0);Present(card);
            if(table.Rows.Count>0)table.FirstDisplayedScrollingRowIndex=0;
            table.ClearSelection();
        }
        internal FactoryDialog(FactoryCard card,int account,string root,SellerLookup companies,Func<FactoryProfile,PublicCompany,bool> apply){
            initial=card;save=apply;
            Text="1688  ·  工厂信用评级    /    账号 "+(account==0?"A":"B");
            StartPosition=FormStartPosition.CenterParent;ShowInTaskbar=false;ShowIcon=false;
            SuspendLayout();AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
            Font=Ui.Body;BackColor=BoardStyle.Paper;ClientSize=new Size(888,663);MinimumSize=new Size(764,603);
            page.SuspendLayout();
            Ui.Flex(page);
            foreach(int h in new[]{57,105,52,0,34,42,24})page.RowStyles.Add(new RowStyle(h==0?SizeType.Percent:SizeType.Absolute,h==0?100:h));
            Controls.Add(page);
            var heading=BoardStyle.Row();Ui.Flex(heading);Ui.Fixed(heading,96);
            var company=BoardStyle.Label(card.Company,BoardStyle.Text,BoardStyle.LargeTitle);
            tips.SetToolTip(company,card.Company);heading.Controls.Add(company,0,0);
            heading.Controls.Add(BoardStyle.Button("复制全称",96,delegate{
                try{Clipboard.SetText(initial.Company);notice.Text="已复制 1688 展示的公司全称。";}
                catch(System.Runtime.InteropServices.ExternalException){notice.Text="剪贴板正忙，请稍后再试。";}
            }),1,0);page.Controls.Add(heading,0,0);
            page.Controls.Add(Summary(),0,1);
            var tabs=BoardStyle.Row();var stack=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty};
            BoardStyle.Surface(stack,Color.White);stack.Padding=new Padding(15,8,15,10);
            var pages=new Control[]{Ownership(),basis,null};
            var buttons=new Button[pages.Length];
            select=delegate(int current){
                stack.SuspendLayout();
                if(pages[current]==null)stack.Controls.Add(pages[current]=Rules());
                if(pages[current]==basis)BindProfile();
                for(int j=0;j<pages.Length;j++){
                    bool active=j==current;
                    if(pages[j]!=null)pages[j].Visible=active;
                    buttons[j].BackColor=active?BoardStyle.Green:Color.White;
                    buttons[j].ForeColor=active?Color.White:BoardStyle.Sub;
                    buttons[j].Font=active?BoardStyle.Bold:Ui.Body;
                    buttons[j].AccessibleDescription=active?"当前页面":"打开"+buttons[j].Text;
                }
                pages[current].BringToFront();stack.ResumeLayout(true);
                if(pages[current]==basis)SizeProfile();
                pages[current].PerformLayout();
                FitTable();
            };
            string[] captions={"股权与依据","公司公开信息","评级规则"};
            for(int i=0;i<pages.Length;i++){
                int index=i;
                if(pages[i]!=null)stack.Controls.Add(pages[i]);
                Ui.Fixed(tabs,120);
                var tab=buttons[i]=BoardStyle.Button(captions[i],112,delegate{select(index);});
                tab.Name="FactoryTab"+i;tabs.Controls.Add(tab,i,0);
            }
            Ui.Flex(tabs);page.Controls.Add(tabs,0,2);page.Controls.Add(stack,0,3);
            basis.Name="FactoryBasis";basis.AccessibleName="公司公开信息及来源";
            basis.Font=BoardStyle.Normal;basis.ForeColor=BoardStyle.Text;
            basis.SizeChanged+=delegate{if(basis.Visible)SizeProfile();};
            page.Controls.Add(BoardStyle.Label("本地评级只衡量生产方证据。直接持股不代表实际控制权，评级不保证产品质量或履约。",BoardStyle.Sub,Ui.Body),0,4);
            var actions=BoardStyle.Row();foreach(int w in new[]{123,122,122,128})Ui.Fixed(actions,w);Ui.Flex(actions);Ui.Fixed(actions,86);
            lookup=BoardStyle.Primary("在线查企业",115,delegate{
                using(var browser=new RegistryDialog(root,initial.Company)){
                    if(browser.ShowDialog(this)==DialogResult.OK)Use(browser.Result);
                }
            });
            paste=BoardStyle.Button("粘贴公示资料",114,delegate{PasteProfile();});
            refresh=BoardStyle.Button("刷新公开查询",114,async delegate{
                busy=true;refresh.Enabled=false;notice.Text="正在按公司全称查询，原有资料暂时保留…";
                try{
                    var fresh=await companies.SearchPublicCompany(initial.Company,true);
                    if(IsDisposed||Disposing)return;
                    if(fresh.Factory==null)notice.Text="未更新 · "+fresh.SocialInsurance.Reason;
                    else if(!save(null,fresh))notice.Text="当前商品或主体已变化，请重新核对。";
                    else notice.Text=restore.Visible?"公开查询已更新。正在显示自行选取的资料。":"已更新同名企业的公开信息。";
                }finally{busy=false;if(!IsDisposed)refresh.Enabled=editable;}
            });
            restore=BoardStyle.Button("改用自动查询",120,delegate{Use(null);});
            actions.Controls.Add(lookup,0,0);actions.Controls.Add(paste,1,0);actions.Controls.Add(refresh,2,0);actions.Controls.Add(restore,3,0);
            var close=BoardStyle.Button("关闭",86,delegate{Close();});CancelButton=close;actions.Controls.Add(close,5,0);
            page.Controls.Add(actions,0,5);page.Controls.Add(notice,0,6);
            notice.TextChanged+=delegate{tips.SetToolTip(notice,notice.Text);};
            // ShowDialog destroys its top-level window on close. Keep the child
            // controls alive only while this exact product and seller are cached.
            FormClosed+=delegate{if(Modal&&!busy)Controls.Remove(page);};
            Disposed+=delegate{if(!page.IsDisposed)page.Dispose();tips.Dispose();};
            Shown+=delegate{table.ClearSelection();};
            select(0);Present(card);page.ResumeLayout(true);ResumeLayout(true);
        }
        private Control Summary(){
            var band=BoardStyle.Row();Ui.Fixed(band,204);Ui.Fixed(band,160);Ui.Flex(band);
            score.Dock=DockStyle.Fill;score.Margin=new Padding(0,0,10,0);
            score.Padding=new Padding(16,12,10,13);Ui.Flex(score);
            BoardStyle.Surface(score,BoardStyle.Green);
            score.RowStyles.Add(new RowStyle(SizeType.Percent,42));score.RowStyles.Add(new RowStyle(SizeType.Percent,58));
            score.Controls.Add(BoardStyle.Label("工厂信用评级",Color.White),0,0);
            grade.Name="FactoryGrade";score.Controls.Add(grade,0,1);band.Controls.Add(score,0,0);
            var number=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,
                Margin=new Padding(0,0,10,0),Padding=new Padding(14,8,6,8)};
            BoardStyle.Surface(number,Color.White);Ui.Flex(number);
            foreach(int n in new[]{29,42,29})number.RowStyles.Add(new RowStyle(SizeType.Percent,n));
            insured.Name="InsuranceCount";
            number.Controls.Add(BoardStyle.Label("缴纳社保人数",BoardStyle.Sub),0,0);
            number.Controls.Add(insured,0,1);number.Controls.Add(period,0,2);band.Controls.Add(number,1,0);
            var why=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Margin=Padding.Empty,Padding=new Padding(14,8,12,8)};
            BoardStyle.Surface(why,Color.White);Ui.Flex(why);
            foreach(int n in new[]{25,47,28})why.RowStyles.Add(new RowStyle(SizeType.Percent,n));
            why.Controls.Add(BoardStyle.Label("评级依据",BoardStyle.Sub),0,0);
            why.Controls.Add(reason,0,1);why.Controls.Add(next,0,2);band.Controls.Add(why,2,0);
            return band;
        }
        private Control Ownership(){
            equity.Dock=DockStyle.Fill;equity.Margin=Padding.Empty;equity.RowCount=3;equity.ColumnCount=1;Ui.Flex(equity);
            equity.RowStyles.Add(new RowStyle(SizeType.Absolute,39));equity.RowStyles.Add(new RowStyle(SizeType.Absolute,75));
            equity.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            var top=BoardStyle.Row();Ui.Fixed(top,100);Ui.Flex(top);
            top.Controls.Add(BoardStyle.Label("直接股东",BoardStyle.Text,BoardStyle.Section),0,0);
            overview.Name="EquitySummary";overview.TextAlign=ContentAlignment.MiddleRight;top.Controls.Add(overview,1,0);
            equity.Controls.Add(top,0,0);
            table.Name="DirectOwners";table.ReadOnly=true;table.AllowUserToAddRows=false;table.AllowUserToDeleteRows=false;
            table.AllowUserToResizeRows=false;table.RowHeadersVisible=false;table.BackgroundColor=Color.White;table.GridColor=BoardStyle.Line;
            table.Dock=DockStyle.Fill;table.Margin=Padding.Empty;table.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
            table.BorderStyle=BorderStyle.None;table.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
            table.EnableHeadersVisualStyles=false;table.ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None;
            table.ColumnHeadersDefaultCellStyle.BackColor=BoardStyle.Paper;table.ColumnHeadersDefaultCellStyle.ForeColor=BoardStyle.Sub;
            table.ColumnHeadersDefaultCellStyle.Padding=new Padding(10,0,10,0);
            table.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            table.ColumnHeadersHeight=BoardStyle.Px(33);table.RowTemplate.Height=BoardStyle.Px(40);
            table.DefaultCellStyle.Padding=new Padding(10,0,10,0);
            table.DefaultCellStyle.Font=BoardStyle.Normal;table.DefaultCellStyle.ForeColor=BoardStyle.Text;
            table.DefaultCellStyle.SelectionBackColor=BoardStyle.Mint;table.DefaultCellStyle.SelectionForeColor=BoardStyle.Green;
            table.SelectionMode=DataGridViewSelectionMode.FullRowSelect;table.MultiSelect=false;
            foreach(string label in new[]{"股东姓名或名称","持股比例","认缴出资","实缴出资"}){
                int i=table.Columns.Add(label,label);var col=table.Columns[i];col.FillWeight=new[]{40,18,21,21}[i];
                col.SortMode=DataGridViewColumnSortMode.NotSortable;
                if(i>0)col.HeaderCell.Style.Alignment=col.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleRight;
            }
            table.Columns[1].DefaultCellStyle.ForeColor=BoardStyle.Green;table.Columns[1].DefaultCellStyle.Font=BoardStyle.Heavy;
            table.CellPainting+=delegate(object sender,DataGridViewCellPaintingEventArgs e){
                if(e.ColumnIndex!=1||e.RowIndex<0||shown==null||shown.Conflict||e.RowIndex>=shown.Owners.Length)return;
                decimal? value=shown.Owners[e.RowIndex].Percent;
                if(!value.HasValue||(e.State&DataGridViewElementStates.Selected)!=0)return;
                e.PaintBackground(e.CellBounds,false);
                var rect=Rectangle.Inflate(e.CellBounds,-BoardStyle.Px(10),0);
                rect.Y=rect.Bottom-BoardStyle.Px(7);rect.Height=BoardStyle.Px(3);
                using(var empty=new SolidBrush(BoardStyle.Line))e.Graphics.FillRectangle(empty,rect);
                rect.Width=(int)(rect.Width*value.Value/100m);
                using(var fill=new SolidBrush(BoardStyle.Green))e.Graphics.FillRectangle(fill,rect);
                e.PaintContent(e.CellBounds);e.Handled=true;
            };
            equity.Controls.Add(table,0,1);
            var facts=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=Padding.Empty,Padding=new Padding(0,7,0,0),ColumnCount=2,RowCount=5};
            Ui.Fixed(facts,145);Ui.Flex(facts);
            var labels=new[]{"登记状态","统一社会信用代码","1688 店铺标识","资料来源","参保人数口径"};
            for(int i=0;i<labels.Length;i++){
                facts.RowStyles.Add(new RowStyle(SizeType.Percent,20));
                var key=BoardStyle.Label(labels[i],BoardStyle.Sub);key.Padding=new Padding(10,0,0,0);facts.Controls.Add(key,0,i);
                factValues[i]=BoardStyle.Label("",BoardStyle.Text);factValues[i].Name="FactoryEvidence"+i;facts.Controls.Add(factValues[i],1,i);
            }
            equity.Controls.Add(facts,0,2);equity.SizeChanged+=delegate{FitTable();};return equity;
        }
        private void FitTable(){
            if(equity.RowStyles.Count<3||equity.Height<=0)return;
            int room=Math.Max(table.ColumnHeadersHeight+table.RowTemplate.Height,
                equity.ClientSize.Height-(int)equity.RowStyles[0].Height-BoardStyle.Px(135));
            int rows=Math.Max(1,(room-table.ColumnHeadersHeight)/table.RowTemplate.Height);
            equity.RowStyles[1].Height=table.Rows.Count==0?0:table.ColumnHeadersHeight+
                Math.Min(rows,table.Rows.Count)*table.RowTemplate.Height;
            table.Visible=table.Rows.Count>0;
        }
        private static Control Rules(){
            var list=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoScroll=true,WrapContents=false,FlowDirection=FlowDirection.TopDown,Margin=Padding.Empty};
            foreach(var rule in FactoryAssessment.Rules.Split(new[]{"\n\n"},StringSplitOptions.RemoveEmptyEntries)){
                var lines=rule.Split(new[]{'\n'},2);var row=BoardStyle.Row();row.Dock=DockStyle.None;
                Ui.Fixed(row,173);Ui.Flex(row);BoardStyle.TopLine(row);
                var tag=BoardStyle.Label(lines[0],BoardStyle.GradeInk(lines[0].Split(' ')[0]),BoardStyle.Heavy);
                var text=BoardStyle.Label(lines[1],BoardStyle.Text);row.Controls.Add(tag,0,0);row.Controls.Add(text,1,0);
                list.Controls.Add(row);
            }
            list.SizeChanged+=delegate{
                list.SuspendLayout();
                foreach(TableLayoutPanel row in list.Controls){
                    row.Width=Math.Max(200,list.Width-SystemInformation.VerticalScrollBarWidth-2);
                    var text=row.Controls[1];
                    int h=TextRenderer.MeasureText(text.Text,text.Font,new Size(Math.Max(100,row.Width-(int)row.ColumnStyles[0].Width),Int32.MaxValue),
                        TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height;
                    row.Height=Math.Max(BoardStyle.Px(49),h+BoardStyle.Px(18));
                }
                list.ResumeLayout(true);
            };
            return list;
        }
        private void Use(FactoryProfile selected){
            if(selected!=null&&selected.CodeMismatch(initial.Seller)){notice.Text="信用代码与 1688 展示值不符，未替换当前资料。";return;}
            if(!editable||!save(selected,null)){notice.Text="当前商品或公司发生变化，请重新核对。";return;}
            notice.Text=selected==null?"已恢复自动查询结果。":"所选资料只用于本次查询。可随时改用自动查询。";
        }
        internal void Present(FactoryCard card){
            if(IsDisposed)return;
            bool same=initial.Matches(card);
            editable=same;
            lookup.Enabled=paste.Enabled=restore.Enabled=editable;refresh.Enabled=editable&&!busy;
            if(!same){notice.Text="商品或公司已切换，当前窗口仅显示原查询结果。";return;}
            restore.Visible=card.Seller.SelectedFactory!=null;
            var p=card.Profile;var a=card.Assessment;
            bool mismatch=p!=null&&p.CodeMismatch(card.Seller);
            if(mismatch)p=null;
            grade.Text=card.Loading?"查询中":a.Grade;score.BackColor=BoardStyle.GradeInk(card.GradeLabel);
            insured.Text=card.Headcount;
            insured.Font=TextRenderer.MeasureText(insured.Text,BoardStyle.Amount).Width>BoardStyle.Px(124)?BoardStyle.Section:BoardStyle.Amount;
            period.Text=card.Insurance!=null&&!String.IsNullOrEmpty(card.Insurance.Year)?card.Insurance.Year+" 年报":card.Loading?"正在查询":"年度未明确";
            tips.SetToolTip(insured,card.Insurance==null?card.Headcount:card.Insurance.Display());
            reason.Text=card.Loading?"正在查询同名企业…":a.Reason;next.Text=card.Loading?"股权与参保数据会在这里更新。":a.Next;
            tips.SetToolTip(reason,reason.Text);tips.SetToolTip(next,next.Text);
            var auto=card.Seller.CompanyPublicInfo;
            overview.Text=mismatch?"主体不一致，未引用该企业的股权信息":p!=null?p.EquityText:auto==null?
                (card.Loading?"正在查询同名企业…":"未取得同名企业的股东表"):"未读到股东表  ·  "+(auto.SocialInsurance.Reason??"请刷新公开查询");
            tips.SetToolTip(overview,overview.Text);
            if(p!=shown){
                table.Rows.Clear();
                if(p!=null)foreach(var row in p.Owners)table.Rows.Add(row.Name,OwnerRow.Pct(row.Percent),
                    String.IsNullOrEmpty(row.Subscribed)?"—":row.Subscribed,String.IsNullOrEmpty(row.Paid)?"—":row.Paid);
                table.ClearSelection();shown=p;table.Invalidate();FitTable();
            }
            string origin=mismatch?"信用代码与 1688 不一致，未引用这份资料":p==null?
                (card.Loading?"正在查询…":"未查到同名企业"):ShortSource(p.Source)+"    ·    "+
                (card.Seller.SelectedFactory!=null?"自行选取":"本次在线查询")+"    ·    读取于 "+p.Retrieved.ToString("yyyy-MM-dd HH:mm");
            string badges=card.Seller.Badges.Length==0?"未取得店铺标识":String.Join("、",card.Seller.Badges);
            bool matched=p!=null&&!String.IsNullOrEmpty(p.CreditCode)&&p.CreditCode==card.Seller.PlatformCreditCode;
            string code=mismatch?"公示代码与 1688 不一致，股东信息已隐藏":p==null||String.IsNullOrEmpty(p.CreditCode)?
                "公示页未提供信用代码":p.CreditCode+(matched?"    ·    与 1688 一致":"    ·    仅按公司全称匹配");
            string insuranceNote=card.Insurance==null?(card.Loading?"正在查询…":"暂无可核对的参保人数"):
                card.Insurance.Status==PublicFact.Disclosed?"企业公示的参保人数，不代表生产线人数，不直接参与评级。":card.Insurance.Status+"    ·    "+card.Insurance.Reason;
            var facts=new[]{p==null||String.IsNullOrEmpty(p.Status)?"未取得":p.Status,code,badges,origin,insuranceNote};
            for(int i=0;i<facts.Length;i++){
                factValues[i].Text=facts[i];
                tips.SetToolTip(factValues[i],i==3&&p!=null?origin+"\n"+p.Source:facts[i]);
            }
            string notes=mismatch?"1688 信用代码   "+card.Seller.PlatformCreditCode+"\n公示信用代码   "+card.Profile.CreditCode:
                p==null?"可在线查企业，选中同名企业后读取，或粘贴可见的股东表。":
                "登记状态    "+facts[0]+"     ·     "+origin+"\n信用代码    "+code+"\n来源    "+p.Source;
            string insurance=card.Insurance==null?card.Headcount:card.Insurance.Display();
            profileSections=new[]{"登记与主体匹配",notes+"\n1688 店铺标识    "+badges,
                "缴纳社保人数",insurance,"经营范围",p==null||String.IsNullOrWhiteSpace(p.Scope)?"未取得":p.Scope,
                "本次评级",reason.Text+"\n"+next.Text,"自动查询的公开信息",card.Details};
            if(basis.Visible){BindProfile();SizeProfile();}
            if(notice.Text=="")notice.Text="请核对店铺营业执照、验厂报告和这件商品的实际生产商。";
        }
        private static string ShortSource(string source){
            Uri u;
            if(!Uri.TryCreate(source,UriKind.Absolute,out u))return source;
            foreach(string suffix in new[]{"tianyancha.com","qcc.com","gsxt.gov.cn","aiqicha.baidu.com"}){
                if(u.Host!=suffix&&!u.Host.EndsWith("."+suffix,StringComparison.OrdinalIgnoreCase))continue;
                switch(suffix){
                    case "tianyancha.com":return "天眼查";
                    case "qcc.com":return "企查查";
                    case "gsxt.gov.cn":return "国家企业信用信息公示系统";
                    case "aiqicha.baidu.com":return "爱企查";
                }
            }
            return u.Host;
        }
        private void PasteProfile(){
            using(var form=new Form{Text="粘贴公示资料  ·  "+initial.Company,Font=Ui.Body,StartPosition=FormStartPosition.CenterParent,
                ShowInTaskbar=false,ClientSize=new Size(655,407),MinimumSize=new Size(610,370),BackColor=Color.White}){
                var panel=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(14),ColumnCount=1,RowCount=4};
                foreach(int h in new[]{82,0,50,36})panel.RowStyles.Add(new RowStyle(h==0?SizeType.Percent:SizeType.Absolute,h==0?100:h));
                form.Controls.Add(panel);
                panel.Controls.Add(Ui.Label("请粘贴同一企业的公示原文，保留企业全称。登记状态、经营范围各占一行。\n股东表须含列名，列间用制表符或 | 分开。支持持股比例、认缴出资额、实缴出资额。\n仅用于本次查询，标注为用户粘贴。请勿粘贴身份证号、电话或住址。",Ui.Ink),0,0);
                var text=new TextBox{Dock=DockStyle.Fill,MaxLength=64000,Multiline=true,AcceptsTab=true,ScrollBars=ScrollBars.Both,WordWrap=false};
                panel.Controls.Add(text,0,1);var hint=Ui.Label("示例表头    股东名称 | 持股比例 | 认缴出资额 | 实缴出资额",Ui.Muted);panel.Controls.Add(hint,0,2);
                var submit=Ui.Button("本次使用",120,delegate{
                    string error;var p=SellerLookup.ImportFactory(initial.Company,text.Text,out error);
                    if(p==null){hint.Text=error;hint.ForeColor=Color.Firebrick;return;}
                    Use(p);form.Close();
                });Ui.Active(submit,true);panel.Controls.Add(submit,0,3);form.ShowDialog(this);
            }
        }
    }
}
