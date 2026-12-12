using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace TwinShop
{
    internal sealed partial class ShopPane : UserControl
    {
        internal readonly WebView2 Browser = new WebView2();
        internal readonly string Account;
        internal string CurrentAddress { get { return Browser.CoreWebView2 == null ? "" : Browser.CoreWebView2.Source; } }
        internal event Action<ShopPane> ShareAddress;
        internal event Action<ShopPane> ToggleFocus;
        private readonly Label address, state;
        private readonly Button back, reload, share, expand;
        private readonly ToolTip tips = new ToolTip();
        private readonly string profile, route;
        private CoreWebView2Environment environment;
        private string target;
        private Uri requestedAddress;
        private int requestedQuery=-1;
        internal bool HasInlineGate {get;private set;}
        private readonly HashSet<string> supersededAddresses=new HashSet<string>(StringComparer.Ordinal);
        private bool navigationReady;
        internal int QueryVersion { get; private set; }
        private int navigationCommand;
        internal bool HasQuery(int version){return QueryVersion==version||requestedQuery==version;}
        internal void UseCurrentDocument(int version){QueryVersion=version;}
        internal void MarkInlineGate(){HasInlineGate=true;}
        private ulong activeNavigation;
        internal bool DocumentReady {get;private set;}
        internal string NavigationFailure {get;private set;}
        internal ulong DocumentId {get{return activeNavigation;}}
        internal bool AwaitingNavigation {get{return requestedAddress!=null;}}
        private static readonly Dictionary<string,Task<CoreWebView2Environment>> environments=
            new Dictionary<string,Task<CoreWebView2Environment>>(StringComparer.OrdinalIgnoreCase);
        private bool stopped;

        internal ShopPane(string account, string root, string proxy, Store market = null)
        {
            Market = market;
            QueryVersion=-1;
            Account = account;
            profile = Path.Combine(root, "profiles", account);
            route = proxy;
            Dock = DockStyle.Fill; Margin = Padding.Empty; BackColor = Color.White;
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4,
                Margin = Padding.Empty, Padding = new Padding(1), BackColor = BoardStyle.Line };
            grid.SuspendLayout();
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            foreach (int h in new[]{46,30}) grid.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute,27));
            Controls.Add(grid);

            var bar = BoardStyle.Row(); bar.BackColor = Color.White; bar.Padding = new Padding(10,6,9,6);
            bar.SuspendLayout();
            Ui.Flex(bar); Ui.Fixed(bar,56); Ui.Fixed(bar,56); Ui.Fixed(bar,56); Ui.Fixed(bar,market==null?100:81);
            var name = BoardStyle.Label((market==null?"账号 ":market.Name+" · ")+account, account == "A" ? BoardStyle.Green : BoardStyle.Blue,BoardStyle.Heavy);
            back = BoardStyle.Button("后退",50,delegate { if (Browser.CoreWebView2 != null && Browser.CanGoBack) {navigationCommand++;CancelQuery();Browser.GoBack();} });
            reload = BoardStyle.Button("刷新",50,delegate { if (Browser.CoreWebView2 != null) {navigationCommand++;CancelQuery();Browser.Reload();} });
            share = BoardStyle.Button(account == "A" ? "同步到右侧 →" : "← 同步到左侧",100,delegate { if (ShareAddress != null) ShareAddress(this); });
            if(market!=null){share.Text="核对报价";share.Width=81;}
            share.BackColor=BoardStyle.Mint;share.ForeColor=BoardStyle.Green;share.Font=BoardStyle.Bold;
            expand = BoardStyle.Button("展开",50,delegate { if (ToggleFocus != null) ToggleFocus(this); });
            bar.Controls.Add(name,0,0); bar.Controls.Add(expand,1,0); bar.Controls.Add(back,2,0); bar.Controls.Add(reload,3,0); bar.Controls.Add(share,4,0);
            bar.ResumeLayout(false);grid.Controls.Add(bar,0,0);
            address = BoardStyle.Label("正在初始化浏览器", BoardStyle.Sub,Ui.Body); address.BackColor = BoardStyle.Paper; address.Padding = new Padding(10,0,0,0);
            grid.Controls.Add(address,0,1);
            Browser.DefaultBackgroundColor = Color.White; Browser.Dock = DockStyle.Fill; Browser.Margin = Padding.Empty;
            grid.Controls.Add(Browser,0,2);
            state = Ui.Label("", Ui.Muted); state.BackColor = Color.White; state.Padding = new Padding(10,0,0,0);
            var foot = Ui.Row(); foot.BackColor = Color.White; Ui.Flex(foot);
            foot.SuspendLayout();
            int ipColumn=1;
            if(market!=null) {
                foreach(string action in new[]{"登录","填号码","发验证码"}) {
                    string caption=action; Ui.Fixed(foot,caption.Length==4?65:56);
                    var act=new LinkLabel {Text=caption,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,LinkColor=Ui.Teal, LinkBehavior=LinkBehavior.HoverUnderline};
                    act.LinkClicked+=delegate { if(caption=="登录") Open(market.Login); else if(PhoneAction!=null) PhoneAction(this,caption=="发验证码"); };
                    foot.Controls.Add(act,ipColumn++,0);
                }
            }
            Ui.Fixed(foot,82);
            var ip = new LinkLabel { Text = "检查出口 IP", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
                LinkColor = Ui.Teal, Font = Ui.Body, LinkBehavior = LinkBehavior.HoverUnderline };
            ip.LinkClicked += delegate { InspectExit(); };
            foot.Controls.Add(state,0,0); foot.Controls.Add(ip,ipColumn,0);foot.ResumeLayout(false);
            grid.Controls.Add(foot,0,3);grid.ResumeLayout(true);
            UpdateButtons(); Status("准备就绪");
        }
        private void UpdateButtons()
        {
            bool ready = !stopped && Browser.CoreWebView2 != null;
            back.Enabled = ready && Browser.CanGoBack;
            reload.Enabled = ready;
            Uri actual;
            share.Enabled = ready && Uri.TryCreate(CurrentAddress,UriKind.Absolute,out actual) &&
                (Market!=null ? Store.For(actual)==Market : Store.IsProduct(actual));
        }
        internal void Status(string message)
        {
            state.Text = Routes.Label(route) + "   ·   " + message;
            tips.SetToolTip(state,state.Text);
        }
        private void CancelQuery(){
            QueryVersion=requestedQuery=-1;requestedAddress=null;supersededAddresses.Clear();
        }
        internal void Open(string url,int queryVersion=-1)
        {
            navigationCommand++;
            if (stopped) { Status("网页内核已退出，请重新启动软件"); return; }
            var next=new Uri(url);
            if(requestedAddress!=null&&requestedAddress.AbsoluteUri==next.AbsoluteUri){requestedQuery=queryVersion;return;}
            if(navigationReady&&requestedAddress!=null)supersededAddresses.Add(requestedAddress.AbsoluteUri);
            QueryVersion=-1;requestedQuery=queryVersion;requestedAddress=next;target=url;
            DocumentReady=false;NavigationFailure=null;
            if (navigationReady){
                var core=Browser.CoreWebView2;
                if(queryVersion>=0&&String.Equals(core.Source,next.AbsoluteUri,StringComparison.Ordinal))core.Reload();
                else core.Navigate(url);
            }
        }
        internal void Expanded(bool value) { expand.Text = value ? "双窗" : "展开"; }
        internal static async Task<CoreWebView2Environment> CreateEnvironment(string profile,string route)
        {
            string key=Path.GetFullPath(profile)+"|"+route;
            Task<CoreWebView2Environment> task;
            if(!environments.TryGetValue(key,out task)){task=NewEnvironment(profile,route);environments.Add(key,task);}
            try{return await task;}catch{Task<CoreWebView2Environment> current;
                if(environments.TryGetValue(key,out current)&&current==task)environments.Remove(key);throw;}
        }
        private static async Task<CoreWebView2Environment> NewEnvironment(string profile,string route)
        {
            var args = Routes.BrowserArguments(route);
            var options = new CoreWebView2EnvironmentOptions(args);
            var env = await CoreWebView2Environment.CreateAsync(null,profile,options);
            if (!Path.GetFullPath(env.UserDataFolder).TrimEnd('\\').Equals(Path.GetFullPath(profile).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("系统覆盖了账号数据目录，无法确保账号隔离。");
            return env;
        }
        internal async Task Initialize()
        {
            environment=await CreateEnvironment(profile,route);
            if (IsDisposed) return;
            if(!Browser.IsHandleCreated){var hwnd=Browser.Handle;}
            await Browser.EnsureCoreWebView2Async(environment);
            if (IsDisposed) return;
            var core = Browser.CoreWebView2;
            Secure(core);
            TrackFrames(core);
            core.NewWindowRequested += NewWindow;
            core.NavigationStarting += delegate(object sender, CoreWebView2NavigationStartingEventArgs e) {
                if (!Allow(e.Uri)) { e.Cancel = true; Status("该链接请求打开外部应用，当前仅支持网页"); return; }
                if(!e.IsRedirected||e.NavigationId!=activeNavigation){
                    Uri address;
                    // WebView2 also marks host-initiated Navigate calls as user initiated.
                    if(requestedAddress!=null&&Uri.TryCreate(e.Uri,UriKind.Absolute,out address)&&
                        String.Equals(requestedAddress.AbsoluteUri,address.AbsoluteUri,StringComparison.Ordinal)){
                        QueryVersion=requestedQuery;requestedAddress=null;requestedQuery=-1;supersededAddresses.Clear();
                    }else if(supersededAddresses.Remove(e.Uri))QueryVersion=-1;
                    else CancelQuery();
                }
                HasInlineGate=false;activeNavigation = e.NavigationId;DocumentReady=false;NavigationFailure=null; Status("正在打开网页…");
            };
            core.DOMContentLoaded+=delegate(object sender,CoreWebView2DOMContentLoadedEventArgs e){
                if(e.NavigationId!=activeNavigation||stopped||DocumentReady)return;
                DocumentReady=true;if(PageChanged!=null)PageChanged(this);
            };
            core.NavigationCompleted += delegate(object sender, CoreWebView2NavigationCompletedEventArgs e) {
                if (e.NavigationId != activeNavigation || stopped) return;
                if(e.WebErrorStatus!=CoreWebView2WebErrorStatus.OperationCanceled)
                    NavigationFailure=e.HttpStatusCode>=400?"HTTP "+e.HttpStatusCode:e.IsSuccess?null:e.WebErrorStatus.ToString();
                if(!DocumentReady&&e.WebErrorStatus!=CoreWebView2WebErrorStatus.OperationCanceled){
                    DocumentReady=true;if(PageChanged!=null)PageChanged(this);
                }
                if (e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                    Status(e.IsSuccess ? (e.HttpStatusCode >= 400 ? "平台返回 HTTP " + e.HttpStatusCode : "网页已加载")
                                       : "加载失败 · " + e.WebErrorStatus + "，可点刷新重试");
                UpdateButtons();
            };
            string lastSource=core.Source;
            core.SourceChanged += delegate(object sender,CoreWebView2SourceChangedEventArgs e){
                string previous=lastSource;lastSource=core.Source;
                Uri shownAddress;
                string item=Market==null?null:Store.DetailAddress(Market,core.Source);
                address.Text = item??(Uri.TryCreate(core.Source,UriKind.Absolute,out shownAddress)&&shownAddress.Scheme==Uri.UriSchemeHttps?
                    shownAddress.GetLeftPart(UriPartial.Path):core.Source);
                tips.SetToolTip(address,core.Source); UpdateButtons();
                if(Market!=null&&!e.IsNewDocument&&DocumentReady){
                    if(QueryVersion>=0&&SameCardSearch(core.Source))return;
                    if(QueryVersion<0||Market.Index!=2||!Store.SameDetail(Market,previous,lastSource))CancelQuery();
                    if(PageChanged!=null)PageChanged(this);
                }
            };
            core.HistoryChanged += delegate { UpdateButtons(); };
            core.ProcessFailed += delegate(object sender, CoreWebView2ProcessFailedEventArgs e) {
                if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) {
                    stopped=true; UpdateButtons(); Status("网页内核已退出，请重新启动软件");
                } else Status("网页进程异常 · " + e.ProcessFailedKind + "，请刷新或重新启动软件");
            };
            core.LaunchingExternalUriScheme += delegate(object sender, CoreWebView2LaunchingExternalUriSchemeEventArgs e) {
                e.Cancel = true; Status("平台请求打开外部应用，当前仅支持网页");
            };
            UpdateButtons();
            if(Market!=null)await core.AddScriptToExecuteOnDocumentCreatedAsync(
                "if(window===top){const touched=e=>{if(e.isTrusted){window.__twinShopManualInput=true;"+
                "if(window.__twinShopCardTarget)try{sessionStorage.removeItem('twinShop.cardTransit')}catch{}}};"+
                "addEventListener('pointerdown',touched,true);addEventListener('keydown',touched,true);}");
            if(IsDisposed)return;
            navigationReady=true;
            if (target != null) core.Navigate(target); else Status("准备就绪");
        }
        private static bool Allow(string link)
        {
            Uri u;
            return link == "about:blank" || (Uri.TryCreate(link,UriKind.Absolute,out u) &&
                (u.Scheme == "https" || u.Scheme == "http") && String.IsNullOrEmpty(u.UserInfo));
        }
        private static void Secure(CoreWebView2 core)
        {
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsWebMessageEnabled = false;
            core.Settings.IsStatusBarEnabled = true;
            core.DownloadStarting += delegate(object sender, CoreWebView2DownloadStartingEventArgs e) { e.Cancel = true; };
        }
        private async void InspectExit()
        {
            if (stopped || environment == null || Browser.CoreWebView2 == null) { Status("请检查账号窗口是否已就绪"); return; }
            var window = new Form { Text = "账号 " + Account + " · 网页公网出口（api64.ipify.org）",
                Width = 530, Height = 210, StartPosition = FormStartPosition.CenterParent };
            try {
                var view = new WebView2 { Dock = DockStyle.Fill };
                window.Controls.Add(view); window.Show(FindForm());
                await view.EnsureCoreWebView2Async(environment);
                if (window.IsDisposed) return;
                Secure(view.CoreWebView2);
                view.CoreWebView2.Navigate("https://api64.ipify.org/");
            } catch (Exception err) {
                if (!window.IsDisposed) window.Close();
                if (!IsDisposed) Status("出口查询失败 · " + err.Message);
            }
        }
        private async void NewWindow(object sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            if (!String.IsNullOrEmpty(e.Uri) && !Allow(e.Uri)) { e.Handled = true; Status("该链接需外部应用"); return; }
            Uri detail;
            if(sender==Browser.CoreWebView2&&TakeImageDetail(e))return;
            if(sender==Browser.CoreWebView2&&imageRequest!=null&&Market==Store.All[3]&&
                Uri.TryCreate(e.Uri,UriKind.Absolute,out detail)&&Store.IsImageResults(detail)){
                e.Handled=true;
                var active=imageRequest;
                string result=detail.AbsoluteUri;
                BeginInvoke(new Action(delegate{
                    if(!IsDisposed&&active==imageRequest&&active()&&imageDocument==DocumentId&&CurrentAddress==Market.Home&&!HasInlineGate){
                        imageRequest=null;
                        Open(result);
                    }
                }));
                return;
            }
            if (Uri.TryCreate(e.Uri,UriKind.Absolute,out detail) && Store.IsProduct(detail)) {
                e.Handled = true; Open(detail.AbsoluteUri); return;
            }
            var defer = e.GetDeferral();
            Form popup = null;
            try {
                popup = new Form { Width = 770, Height = 730, StartPosition = FormStartPosition.CenterParent,
                    Text = "账号 " + Account + " · 平台窗口", Font = Ui.Body };
                var view = new WebView2 { Dock = DockStyle.Fill };
                var returnToPane = Ui.Button("回到账号 " + Account + " 窗口查看此商品",240,delegate {
                    Uri product;
                    if (view.CoreWebView2 != null && Uri.TryCreate(view.CoreWebView2.Source,UriKind.Absolute,out product) && Store.IsProduct(product))
                    { Open(product.AbsoluteUri); popup.Close(); }
                });
                returnToPane.Dock = DockStyle.Top; returnToPane.Visible = false;
                popup.Controls.Add(view); popup.Controls.Add(returnToPane);
                popup.Show(FindForm());
                await view.EnsureCoreWebView2Async(environment);
                if (popup.IsDisposed) { e.Handled = true; return; }
                var child = view.CoreWebView2;
                Secure(child);
                child.NavigationStarting += delegate(object s, CoreWebView2NavigationStartingEventArgs ev) { if (!Allow(ev.Uri)) ev.Cancel = true; };
                child.SourceChanged += delegate { popup.Text = "账号 " + Account + " · " + child.Source;
                    Uri product;
                    returnToPane.Visible = Uri.TryCreate(child.Source,UriKind.Absolute,out product) && Store.IsProduct(product);
                };
                child.NewWindowRequested += NewWindow;
                child.LaunchingExternalUriScheme += delegate(object s, CoreWebView2LaunchingExternalUriSchemeEventArgs ev) { ev.Cancel = true; };
                child.WindowCloseRequested += delegate { popup.Close(); };
                e.NewWindow = child;
                e.Handled = true;
            } catch (Exception err) {
                e.Handled = true;
                if (popup != null && !popup.IsDisposed) popup.Close();
                if (!IsDisposed) Status("平台窗口未打开 · " + err.Message);
            } finally { defer.Complete(); }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) tips.Dispose();
            base.Dispose(disposing);
        }
    }
}
