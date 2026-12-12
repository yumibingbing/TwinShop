using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace TwinShop
{
    internal sealed class MarketWorkspace : Form
    {
        internal readonly ShopPane[,] Panes = new ShopPane[4,2];
        private readonly Task[,] ready=new Task[4,2];
        private readonly TableLayoutPanel grid;
        private readonly Panel[] slots=new Panel[4];
        private readonly CompareBoard owner;
        private readonly string root;
        private readonly Routes routes;
        private readonly ComboBox account;
        private ShopPane expanded;
        private ShopPane docked;
        private int dockVersion;
        internal bool ShuttingDown;

        internal MarketWorkspace(CompareBoard board,string folder,Routes network)
        {
            owner=board;root=folder;routes=network; Text="四站网页 · 同屏比价";Icon=BoardStyle.AppIcon; Font=Ui.Body;
            StartPosition=FormStartPosition.CenterScreen; Size=new Size(1340,850); MinimumSize=new Size(900,590);
            BackColor=Ui.Canvas;
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(8)};
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,42));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,36));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            Controls.Add(layout);
            var bar=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Padding=new Padding(0,2,0,1)};
            bar.Controls.Add(Ui.Button("← 报价总览",105,delegate{Hide();owner.Activate();}));
            account=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=116,Margin=new Padding(10,3,8,0)};
            account.Items.AddRange(new object[]{"账号 A 的网页","账号 B 的网页"});account.SelectedIndex=0;
            bar.Controls.Add(account);
            bar.Controls.Add(Ui.Button("四站同屏",90,delegate{SetExpanded(null);}));
            bar.Controls.Add(Ui.Button("返回商品搜索",128,delegate{owner.SearchAgain(account.SelectedIndex,expanded==null?-1:expanded.Market.Index);}));
            bar.Controls.Add(Ui.Button("手机号设置",102,delegate {owner.EditPhones(this);}));
            bar.Controls.Add(Ui.Button("平台官网",88,async delegate {
                try {int j=account.SelectedIndex;
                    if(expanded!=null)await Navigate(expanded.Market.Index,j,expanded.Market.Home);
                    else {var tasks=new Task[4];for(int i=0;i<4;i++)tasks[i]=Navigate(i,j,Store.All[i].Home);await Task.WhenAll(tasks);}
                }catch(Exception ex){owner.Notice(ex.Message);}
            }));
            var links=Ui.Row();Ui.Fixed(links,70);Ui.Flex(links);Ui.Fixed(links,94);
            links.Controls.Add(Ui.Label("商品网址",Ui.Muted),0,0);
            var address=new TextBox{Anchor=AnchorStyles.Left|AnchorStyles.Right,Margin=new Padding(3,2,9,0),AccessibleName="平台商品网址"};
            links.Controls.Add(address,1,0);
            var go=Ui.Button("打开链接",85,async delegate{
                Uri u;
                if(!Store.TryLink(address.Text,out u)){MessageBox.Show(this,"请粘贴四个平台之一的商品网址或含网址的分享文本。");return;}
                int i=Store.For(u).Index,j=account.SelectedIndex;
                try{await Navigate(i,j,u.AbsoluteUri);SetExpanded(Panes[i,j]);}catch(Exception ex){owner.Notice(ex.Message);}
            });
            links.Controls.Add(go,2,0);
            address.KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;go.PerformClick();}};
            layout.Controls.Add(bar,0,0);
            layout.Controls.Add(links,0,1);
            grid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=2,Margin=Padding.Empty};
            for(int i=0;i<2;i++){grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));grid.RowStyles.Add(new RowStyle(SizeType.Percent,50));}
            for(int i=0;i<4;i++){slots[i]=new Panel{Dock=DockStyle.Fill,Margin=new Padding(3)};grid.Controls.Add(slots[i],i%2,i/2);}
            layout.Controls.Add(grid,0,2);
            account.SelectedIndexChanged+=async delegate {
                try { await PrepareAccount(account.SelectedIndex); ShowAccount(account.SelectedIndex); }
                catch(Exception ex) { owner.Notice(ex.Message); }
            };
            FormClosing+=delegate(object s,FormClosingEventArgs e){if(!ShuttingDown && e.CloseReason==CloseReason.UserClosing) {e.Cancel=true;Hide();owner.Activate();}};
            VisibleChanged+=delegate{if(!Visible && !ShuttingDown)owner.RestoreBrowser();};
        }
        private Task Prepare(int i,int j,string initial=null,int queryVersion=-1)
        {
            if(ready[i,j]!=null) return ready[i,j];
            var pane=new ShopPane(j==0?"A":"B",root,j==0?routes.A:routes.B,Store.All[i]);
            Panes[i,j]=pane;slots[i].Controls.Add(pane);
            pane.Visible=(j==account.SelectedIndex); pane.ToggleFocus+=async p=>{
                if(p==docked)await owner.ShowWorkspace(i,j);else SetExpanded(expanded==p?null:p);
            };
            pane.ShareAddress+=p=>owner.Confirm(p.Market.Index,p.Account=="A"?0:1);
            pane.PhoneAction+=owner.PhoneAction;
            pane.PageChanged+=owner.Changed;
            pane.Open(initial??owner.AddressFor(i,j),queryVersion);
            ready[i,j]=pane.Initialize();return ready[i,j];
        }
        internal async Task PrepareAccount(int j)
        {
            var tasks=new Task[4];
            for(int i=0;i<4;i++) tasks[i]=Prepare(i,j);
            await Task.WhenAll(tasks);
        }
        internal async Task OpenFor(int index,int j)
        {
            dockVersion++;ReleaseDocked();
            Show();Activate();
            if(account.SelectedIndex!=j) account.SelectedIndex=j;
            await PrepareAccount(j);
            ShowAccount(j);
            SetExpanded(index<0?null:Panes[index,j]);
        }
        private void ReleaseDocked()
        {
            if(docked==null)return;
            var p=docked;docked=null;
            slots[p.Market.Index].Controls.Add(p);p.Visible=p.Account==(account.SelectedIndex==0?"A":"B");
        }
        internal async Task DockFor(Panel host,int i,int j,string target=null)
        {
            int request=++dockVersion;
            // A direct search must not first navigate the home page, or race
            // another selection that completed while the WebView initialized.
            var current=Panes[i,j];
            if(docked==null||docked!=current){
                ReleaseDocked();owner.PreparingBrowser(i,j);
            }
            bool openDetail=target!=null&&current!=null&&current.DocumentReady&&current.NavigationFailure==null&&
                current.CurrentAddress==target&&Store.IsProduct(new Uri(target));
            if(target==null||openDetail)await Prepare(i,j);else await Navigate(i,j,target);
            if(IsDisposed || host.IsDisposed || Visible || request!=dockVersion)return;
            var p=Panes[i,j];
            if(docked!=p){ReleaseDocked();host.Controls.Add(p);docked=p;}
            p.Visible=true;p.Dock=DockStyle.Fill;p.Expanded(false);p.BringToFront();
        }
        internal Task Navigate(int store,int j,string url,int queryVersion=-1)
        {
            if(ready[store,j]==null)return Prepare(store,j,url,queryVersion);
            if(!IsDisposed)Panes[store,j].Open(url,queryVersion);
            return ready[store,j];
        }
        private void ShowAccount(int j)
        {
            if(j!=account.SelectedIndex) return;
            for(int i=0;i<4;i++) for(int k=0;k<2;k++) if(Panes[i,k]!=null) Panes[i,k].Visible=(k==j);
            if(expanded!=null) SetExpanded(Panes[expanded.Market.Index,j]);
        }
        private void SetExpanded(ShopPane pane)
        {
            expanded=pane;int n=pane==null?-1:pane.Market.Index;
            grid.SuspendLayout();
            for(int i=0;i<2;i++){grid.ColumnStyles[i].Width=n<0?50:(i==n%2?100:0);grid.RowStyles[i].Height=n<0?50:(i==n/2?100:0);}
            for(int i=0;i<4;i++){slots[i].Visible=n<0||i==n; for(int j=0;j<2;j++) if(Panes[i,j]!=null) Panes[i,j].Expanded(Panes[i,j]==pane);}
            grid.ResumeLayout(true);
        }
    }
}
