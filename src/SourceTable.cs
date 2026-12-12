using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace TwinShop
{
    internal sealed partial class CompareBoard
    {
        private sealed class SourceLine
        {
            internal TableLayoutPanel Panel;
            internal PictureBox Photo;
            internal Label Name,Reason,Price,PriceKind,People,Year;
            internal Button Grade;
            internal LinkLabel Locate;
            internal SourceCandidate Row;
        }
        private SourceLine[] sourceRows;
        private TableLayoutPanel sourcesTable;
        private Label sourcesTitle,sourcesProgress,sourcesNote;
        private Button sourcesCommand;
        private LinkLabel resumeSources;
        private bool explainSources;
        private bool narrowSources;
        private void FitSources(){
            if(currentSources==null||sourcesTable==null||!sourcesTable.Visible)return;
            bool narrow=sourcesTable.Width<BoardStyle.Px(670);
            if(narrowSources!=narrow)PaintSources(currentSources);
        }
        private FactoryDialog sourceDialog;
        private SourceCandidate sourceDialogRow;
        private static Label SourceText(string text,Font font,Color color,bool centered=false){
            var c=BoardStyle.Label(text,color,font);
            if(centered)c.TextAlign=ContentAlignment.MiddleCenter;
            return c;
        }
        private static TableLayoutPanel SourceColumns(){
            var t=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=5,RowCount=2,Margin=Padding.Empty};
            Ui.Fixed(t,BoardStyle.Px(62));Ui.Flex(t);Ui.Fixed(t,BoardStyle.Px(134));Ui.Fixed(t,BoardStyle.Px(91));Ui.Fixed(t,BoardStyle.Px(82));
            t.RowStyles.Add(new RowStyle(SizeType.Percent,58));t.RowStyles.Add(new RowStyle(SizeType.Percent,42));
            return t;
        }
        private void BuildSourceTable(){
            var table=sourcesTable=new TableLayoutPanel{Name="SourceComparison",Visible=false,ColumnCount=1,RowCount=6,
                Padding=new Padding(BoardStyle.Px(11),BoardStyle.Px(3),BoardStyle.Px(11),BoardStyle.Px(5)),Margin=new Padding(0,0,0,BoardStyle.Px(8))};
            table.SuspendLayout();BoardStyle.Surface(table,Color.White);Ui.Flex(table);
            foreach(int size in new[]{40,28,75,75,75,29})table.RowStyles.Add(new RowStyle(SizeType.Absolute,BoardStyle.Px(size)));
            var top=BoardStyle.Row();Ui.Fixed(top,BoardStyle.Px(128));Ui.Flex(top);Ui.Fixed(top,BoardStyle.Px(86));
            sourcesTitle=SourceText("源头厂候选",BoardStyle.Section,BoardStyle.Text);
            sourcesProgress=SourceText("",Ui.Body,BoardStyle.Sub);sourcesProgress.Name="SourceProgress";
            sourcesCommand=BoardStyle.Button("停止核对",BoardStyle.Px(82),delegate{
                if(currentSources==null)return;
                if(currentSources.Running){currentSources.Stop.Cancel();sourcesCommand.Enabled=false;}
                else{explainSources=!explainSources;PaintSources(currentSources);}
            });
            sourcesCommand.Name="SourceOptions";sourcesCommand.Height=BoardStyle.Px(29);sourcesCommand.Anchor=AnchorStyles.Right;
            top.Controls.Add(sourcesTitle,0,0);top.Controls.Add(sourcesProgress,1,0);top.Controls.Add(sourcesCommand,2,0);
            table.Controls.Add(top,0,0);
            var labels=SourceColumns();labels.BackColor=BoardStyle.Paper;
            string[] captions={"商品","供应商 / 筛选依据","1688 参考价","参保人数","信用评级"};
            for(int i=0;i<captions.Length;i++){
                var caption=SourceText(captions[i],Ui.Body,BoardStyle.Sub,i!=1);
                labels.Controls.Add(caption,i,0);labels.SetRowSpan(caption,2);
            }
            table.Controls.Add(labels,0,1);
            sourceRows=new SourceLine[SourceCandidate.VisibleCount];
            for(int i=0;i<sourceRows.Length;i++){
                var line=sourceRows[i]=new SourceLine();
                var row=line.Panel=SourceColumns();
                if(i!=0)BoardStyle.TopLine(row);
                var picture=line.Photo=new PictureBox{Name="SourcePhoto"+i,Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,
                    Margin=new Padding(BoardStyle.Px(2),BoardStyle.Px(9),BoardStyle.Px(7),BoardStyle.Px(9)),BackColor=BoardStyle.Paper,Cursor=Cursors.Hand};
                picture.Click+=delegate{LocateSource(line.Row);};
                row.Controls.Add(picture,0,0);row.SetRowSpan(picture,2);
                var nameLabel=line.Name=SourceText("",BoardStyle.Heavy,BoardStyle.Text);
                nameLabel.Name="SourceCompany"+i;
                line.Reason=SourceText("",Ui.Body,BoardStyle.Green);
                line.Reason.Name="SourceReason"+i;
                line.Price=SourceText("",BoardStyle.Section,BoardStyle.Coral,true);line.Price.Name="SourcePrice"+i;
                line.PriceKind=SourceText("",Ui.Body,BoardStyle.Sub,true);line.PriceKind.Name="SourcePriceBasis"+i;
                line.People=SourceText("",BoardStyle.Heavy,BoardStyle.Text,true);line.People.Name="SourcePeople"+i;
                line.Year=SourceText("",Ui.Body,BoardStyle.Sub,true);line.Year.Name="SourceYear"+i;
                var grade=line.Grade=BoardStyle.Button("待核实",BoardStyle.Px(77),delegate{InspectSource(line.Row);});
                grade.Name="SourceGrade"+i;grade.Height=BoardStyle.Px(29);grade.Anchor=AnchorStyles.None;
                grade.Font=BoardStyle.Bold;
                line.Locate=TextAction("看货源 ↓",delegate{LocateSource(line.Row);});
                line.Locate.Name="LocateSource"+i;line.Locate.TextAlign=ContentAlignment.MiddleCenter;
                foreach(var c in new Control[]{line.Reason,line.PriceKind,line.Year,line.Locate})c.Margin=new Padding(0,0,0,BoardStyle.Px(6));
                row.Controls.Add(nameLabel,1,0);row.Controls.Add(line.Reason,1,1);
                row.Controls.Add(line.Price,2,0);row.Controls.Add(line.PriceKind,2,1);
                row.Controls.Add(line.People,3,0);row.Controls.Add(line.Year,3,1);
                row.Controls.Add(grade,4,0);row.Controls.Add(line.Locate,4,1);
                table.Controls.Add(row,0,i+2);
            }
            sourcesNote=SourceText("",Ui.Body,BoardStyle.Sub);sourcesNote.Name="SourcesNote";
            var foot=BoardStyle.Row();Ui.Flex(foot);Ui.Fixed(foot,0);
            resumeSources=TextAction("验证并补查 ›",ResumeSources);resumeSources.Name="ResumeSources";
            resumeSources.Font=BoardStyle.Bold;resumeSources.TextAlign=ContentAlignment.MiddleCenter;
            foot.Controls.Add(sourcesNote,0,0);foot.Controls.Add(resumeSources,1,0);
            table.Controls.Add(foot,0,5);table.ResumeLayout(false);
            catalog.Controls.Add(table);catalog.Controls.SetChildIndex(table,catalog.Controls.GetChildIndex(previewPager));
            table.Width=previewPager.Width;
        }
        private void PaintSources(SourceRound run){
            if(closing||run!=currentSources)return;
            if(sourcesTable==null)BuildSourceTable();
            var rows=run.Pool.Where(c=>!c.Rejected);
            if(!run.Running){
                var considered=rows.Where(c=>c.Eligible&&(c.Checked||run.Hold!=""||run.Attempts==0||run.Phase.Contains("停止")));
                rows=SourceCandidate.Distinct(considered,true);
            }
            run.Showing=rows.Take(SourceCandidate.VisibleCount).ToArray();
            bool narrow=narrowSources=sourcesTable.Width<BoardStyle.Px(670);
            sourcesTable.SuspendLayout();
            try{
                int count=run.Showing.Length;
                sourcesTitle.Text="源头厂候选";
                sourcesTable.RowStyles[0].Height=BoardStyle.Px(narrow?36:40);
                sourcesProgress.Text=run.Summary+"   "+run.Phase;
                sourcesProgress.ForeColor=run.Hold!=""||run.Phase.Contains("验证")?BoardStyle.Coral:BoardStyle.Sub;
                SetTip(sourcesProgress,sourcesProgress.Text);
                sourcesCommand.Enabled=!run.Running||!run.Stop.IsCancellationRequested;
                sourcesCommand.Text=run.Running?"停止核对":explainSources?"收起说明":"筛选依据";
                int have=run.Showing.Count(c=>c.FactoryEvidence);
                string foot=have>0?have+" 家有生产依据，仍需核实本款制造商。":"暂未核实自有生产能力。";
                if(run.Running)foot="正在按公司核对，已查到的结果会先显示。";
                if(count==0)foot="没有足够证据推荐源头厂，可在下方查看全部货源。";
                if(run.Phase.Contains("验证")||run.Hold!="")foot=(run.Hold!=""?run.Hold:run.Phase)+"，已保留本次取得的结果。";
                bool resume=!run.Running&&!explainSources&&run.Hold!=""&&HeldSources(run).Length!=0;
                resumeSources.Visible=resume;
                ((TableLayoutPanel)resumeSources.Parent).ColumnStyles[1].Width=resume?BoardStyle.Px(94):0;
                if(resume)foot="完成企业网站验证后，可一起补查缺失资料。";
                sourcesNote.Text=explainSources&&!run.Running?
                    "先按公司去重，结合主图、型号、验厂标识和经营范围排序。最多查 5 家，优先列出 3 家。排除主体冲突、登记风险和仅见经销的企业。价格、参保人数不参与评级。点评级看股东和来源。":
                    foot+(resume?"":"  价格未含全部结算条件。");
                int noteHeight=explainSources&&!run.Running?Math.Max(BoardStyle.Px(52),TextHeight(sourcesNote,sourcesTable.Width-sourcesTable.Padding.Horizontal)+BoardStyle.Px(9)):BoardStyle.Px(30);
                sourcesTable.RowStyles[1].Height=count==0?0:BoardStyle.Px(narrow?25:28);
                sourcesTable.RowStyles[5].Height=noteHeight;
                for(int i=0;i<sourceRows.Length;i++){
                    var line=sourceRows[i];
                    var c=line.Row=i<count?run.Showing[i]:null;
                    line.Panel.Visible=c!=null;
                    sourcesTable.RowStyles[i+2].Height=c==null?0:BoardStyle.Px(narrow?69:78);
                    line.Photo.Image=c==null?null:c.Thumbnail;
                    if(c==null)continue;
                    var card=c.Card;
                    var fact=card==null?null:card.Insurance;
                    line.Name.Text=c.Name;
                    line.Name.Font=narrow?BoardStyle.Bold:BoardStyle.Heavy;
                    line.Reason.Text=c.Distance<26&&!narrow?"主图相似 · "+c.Reason:c.Reason;
                    line.Reason.ForeColor=c.FactoryEvidence?BoardStyle.Green:c.Issue!=null?BoardStyle.Coral:BoardStyle.Sub;
                    if(c.FactoryEvidence&&narrow)line.Reason.Text=c.IndustryMatch()?"经营范围含相关制造":"经营范围含生产";
                    if(c.Thumbnail==null)line.Photo.AccessibleName="商品图未取得";
                    else line.Photo.AccessibleName=c.Item.title;
                    string help=c.Name+"\n"+c.Item.title+"\n"+c.Evidence;
                    SetTip(line.Photo,help);SetTip(line.Name,help);SetTip(line.Reason,help);
                    line.Price.Text=c.Price;line.PriceKind.Text=c.PriceKind;
                    if(!c.FromDetail&&c.Price!="—"){
                        line.PriceKind.Text=c.PriceKind.StartsWith("列表")?c.PriceKind:"列表"+c.PriceKind;
                        line.PriceKind.ForeColor=BoardStyle.Coral;
                    }else line.PriceKind.ForeColor=BoardStyle.Sub;
                    line.Price.Font=TextRenderer.MeasureText(c.Price,BoardStyle.Section).Width>BoardStyle.Px(132)?BoardStyle.Bold:BoardStyle.Section;
                    line.Price.ForeColor=c.Price=="—"?BoardStyle.Sub:BoardStyle.Coral;
                    SetTip(line.Price,c.Price+"  "+line.PriceKind.Text+"\n"+c.PriceHelp);SetTip(line.PriceKind,c.PriceHelp);
                    bool waiting=run.Running&&(!c.Checked||c.Pending||c.Stage=="等待查企业");
                    line.People.Text=card==null?(waiting?"查询中":"未取到"):card.Headcount=="未取得"?"未取到":card.Headcount;
                    line.Year.Text=fact!=null&&!String.IsNullOrWhiteSpace(fact.Year)?fact.Year+" 年报":waiting?"":fact==null||fact.Status!=PublicFact.Disclosed?"":"年份未明";
                    SetTip(line.People,fact==null?c.Reason:fact.Display());
                    string grade=card==null?(waiting?"查询中":"待核实"):card.GradeLabel;
                    line.Grade.Enabled=card!=null&&!card.Loading;
                    line.Grade.Text=grade+(line.Grade.Enabled?"  ›":"");
                    line.Grade.ForeColor=BoardStyle.GradeInk(grade);line.Grade.BackColor=BoardStyle.GradeWash(grade);
                    SetTip(line.Grade,card==null?c.Reason:card.Assessment.Reason+"\n点此查看直接股东、参保人数和评级依据");
                }
                sourcesTable.Height=sourcesTable.Padding.Vertical+sourcesTable.RowStyles.Cast<RowStyle>().Sum(s=>(int)s.Height);
                sourcesTable.Visible=true;
                if(PhotoView){
                    photoStrip.Height=BoardStyle.Px(narrow?61:79);photoStrip.RowStyles[0].Height=BoardStyle.Px(narrow?22:26);
                    photoStrip.Padding=new Padding(BoardStyle.Px(13),BoardStyle.Px(narrow?6:10),BoardStyle.Px(13),BoardStyle.Px(narrow?6:10));
                    imageHeadline.Text="以图找厂   ·   1688 账号 "+run.Pane.Account;
                    imageMessage.Text=run.Running?"正在自动筛选，无需逐家打开。":"同图可能来自多家店铺，请核对规格。";
                }
                if(sourceDialog!=null&&!sourceDialog.IsDisposed&&sourceDialogRow!=null)sourceDialog.Present(sourceDialogRow.Card);
                Notice("1688 账号 "+run.Pane.Account+"   "+sourcesProgress.Text+"    "+foot);
            }finally{sourcesTable.ResumeLayout(true);}
        }
        private void LocateSource(SourceCandidate row){
            var run=currentSources;
            if(row==null||run==null||!SameSearch(run))return;
            supplierFilter.SelectedIndex=0;
            int index=Array.IndexOf(suggestions,row.Item);
            if(index<0)index=Array.FindIndex(suggestions,x=>row.Link!=null&&Store.SameDetail(Store.All[3],x.url,row.Link)||
                x.title==row.Item.title&&x.image==row.Item.image&&SourceCandidate.NameKey(x.seller==null?"":x.seller.ShopName)==row.Key);
            if(index<0){Notice("列表已变化，请重新找厂。");return;}
            firstSuggestion=index-index%2;DrawSuggestions();
            catalog.ScrollControlIntoView(previewCards[index%2]);
            Notice("已定位到 "+row.Name+" 的商品，可核对规格或继续四站比价。");
        }
        private void InspectSource(SourceCandidate row){
            var run=currentSources;
            if(row==null||row.Card==null||run==null||!SameSearch(run)||row.Pending)return;
            var initial=row.Card;
            using(var dialog=new FactoryDialog(initial,run.Account,root,companies,delegate(FactoryProfile selected,PublicCompany fresh){
                if(!SameSearch(run)||!initial.Matches(row.Card))return false;
                var s=row.Card.Seller;
                if(selected!=null&&(selected.Company!=initial.Company||selected.CodeMismatch(s)))return false;
                if(fresh!=null){
                    if(fresh.Name!=initial.Company)return false;
                    s.CompanyPublicInfo=fresh;
                }else s.SelectedFactory=selected;
                row.Issue=null;RefreshSourceCard(row);PaintSources(run);
                return true;
            })){
                sourceDialog=dialog;sourceDialogRow=row;
                try{dialog.ShowDialog(this);}finally{sourceDialog=null;sourceDialogRow=null;}
            }
        }
    }
}
