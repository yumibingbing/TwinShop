using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace TwinShop
{
    internal sealed partial class ShopPane
    {
        // Both readers use the originating pane's exact WebView2 environment
        // (including its account, cookies and network route). Neither replaces it.
        partial void ConfigureSourceCheck(CoreWebView2 core);
        private async Task PrepareSourceView(WebView2 view,Control host,CancellationToken cancel){
            if(environment==null||Market!=Store.All[3]||IsDisposed)throw new InvalidOperationException();
            view.TabStop=false;view.DefaultBackgroundColor=Color.White;
            view.Location=new Point(-view.Width-50,0);host.Controls.Add(view);view.SendToBack();
            var handle=view.Handle;
            var ready=view.EnsureCoreWebView2Async(environment);
            if(await Task.WhenAny(ready,Task.Delay(6000,cancel))!=ready)throw new TimeoutException();
            await ready;cancel.ThrowIfCancellationRequested();
            var core=view.CoreWebView2;
            Secure(core);
            core.NewWindowRequested+=(s,e)=>e.Handled=true;
            core.LaunchingExternalUriScheme+=(s,e)=>e.Cancel=true;
            core.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
            core.ScriptDialogOpening+=(s,e)=>{};
            core.Settings.AreDefaultScriptDialogsEnabled=false;
            ConfigureSourceCheck(core);
        }

        // Render only approved catalogue thumbnails, with no page content or
        // script. All crops are in memory and tied to one exact image URL.
        internal async Task ReadSourceImages(Control host,SourceCandidate[] pool,PhotoSignature reference,CancellationToken cancel){
            if(pool.Length==0)return;
            var items=pool.Where(c=>Market.AllowsPhoto(c.Item.image)&&c.Item.image.Length<=2048)
                .GroupBy(c=>c.Item.image).Take(SourceCandidate.MaxPhotos).ToArray();
            if(items.Length==0)return;
            int across=Math.Min(items.Length>12?6:4,items.Length);
            int side=items.Length>12?108:132;
            using(var view=new WebView2{Size=new Size(side*across,side*((items.Length+across-1)/across))}){
                await PrepareSourceView(view,host,cancel);
                var core=view.CoreWebView2;
                // NavigateToString may use an internal data:text/html URL for
                // its first navigation. Never allow a second document to load.
                bool initializing=true;
                core.NavigationStarting+=(s,e)=>{
                    if(e.Uri=="about:blank"&&initializing)return;
                    if(!initializing||!e.Uri.StartsWith("data:text/html",StringComparison.OrdinalIgnoreCase))e.Cancel=true;
                    initializing=false;
                };
                core.Settings.IsScriptEnabled=false;
                var hosts=String.Join(" ",items.Select(x=>new Uri(x.Key).GetLeftPart(UriPartial.Authority)).Distinct());
                string markup="<!DOCTYPE html><meta name='referrer' content='no-referrer'><meta http-equiv='Content-Security-Policy' content=\"default-src 'none'; img-src "+
                    WebUtility.HtmlEncode(hosts)+"; style-src 'unsafe-inline'\"><style>*{margin:0}body{display:grid;grid-template-columns:repeat("+
                    across+",1fr);grid-template-rows:repeat("+((items.Length+across-1)/across)+",1fr);height:100vh;overflow:hidden;background:white}img{display:block;width:100%;height:100%;min-height:0;min-width:0;object-fit:contain}</style><body>"+
                    String.Join("",items.Select(x=>"<img alt='' src='"+WebUtility.HtmlEncode(x.Key)+"'>"));
                core.NavigateToString(markup);
                int[] loaded=null;
                for(int n=0;n<22;n++){
                    await Task.Delay(115,cancel);
                    var raw=await core.ExecuteScriptAsync("[...document.images].map(i=>!i.complete?0:i.naturalWidth>=50&&i.naturalHeight>=50?1:-1)");
                    loaded=Json.Deserialize<int[]>(raw);
                    if(loaded!=null&&loaded.Length==items.Length&&loaded.All(x=>x!=0))break;
                }
                if(loaded==null||loaded.Length!=items.Length||!loaded.Contains(1))return;
                await Task.Delay(80,cancel);
                using(var stream=new MemoryStream()){
                    await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,stream);
                    cancel.ThrowIfCancellationRequested();
                    stream.Position=0;
                    using(var all=new Bitmap(stream)){
                        int w=all.Width/across,h=all.Height/((items.Length+across-1)/across);
                        for(int i=0;i<items.Length;i++){
                            if(loaded[i]!=1)continue;
                            using(var crop=all.Clone(new Rectangle((i%across)*w,(i/across)*h,w,h),all.PixelFormat)){
                                // WebView may not have painted yet. A white rectangle is not a match.
                                bool ink=false;
                                for(int y=6;y<h&&!ink;y+=7)for(int x=6;x<w;x+=7)if(crop.GetPixel(x,y).GetBrightness()<.84){ink=true;break;}
                                if(!ink)continue;
                                int? d=reference==null?(int?)null:reference.Distance(new PhotoSignature(crop));
                                foreach(var row in items[i]){row.Thumbnail=new Bitmap(crop);row.Distance=d;}
                            }
                        }
                    }
                }
            }
        }

        internal sealed class SourceReader : IDisposable
        {
            private readonly ShopPane pane;
            private readonly WebView2 view=new WebView2{Size=new Size(1250,880),Visible=false};
            private string expected,problem;
            private ulong nav;
            private bool loaded;
            private readonly CancellationToken cancel;
            internal SourceReader(ShopPane owner,CancellationToken cancellation){pane=owner;cancel=cancellation;}
            internal async Task Initialize(Control host){
                await pane.PrepareSourceView(view,host,cancel);
                var core=view.CoreWebView2;
                core.NavigationStarting+=(s,e)=>{
                    Uri u;
                    if(!Uri.TryCreate(e.Uri,UriKind.Absolute,out u)||cancel.IsCancellationRequested){e.Cancel=true;return;}
                    if(e.Uri=="about:blank"&&expected==null)return;
                    var gate=pane.Market.SellerPageGate(u);
                    if(gate!=null){e.Cancel=true;problem=gate==SellerLookup.Login?"待登录":"需平台验证";return;}
                    if(u.Scheme!="https"||!u.IsDefaultPort||!String.IsNullOrEmpty(u.UserInfo)||!Store.SameDetail(pane.Market,expected,e.Uri)||
                        !Regex.IsMatch(u.AbsolutePath,@"^/offer/\d+\.html$")){
                        e.Cancel=true;problem="商品链接已变更";return;
                    }
                    nav=e.NavigationId;loaded=false;
                };
                core.DOMContentLoaded+=(s,e)=>{if(nav==e.NavigationId)loaded=true;};
                core.NavigationCompleted+=(s,e)=>{
                    if(nav!=e.NavigationId||problem!=null)return;
                    if(e.HttpStatusCode==403||e.HttpStatusCode==429)problem="需平台验证";
                    else if(e.HttpStatusCode==401)problem="待登录";
                    else if(e.HttpStatusCode>=400||!e.IsSuccess)problem="详情未打开";
                };
            }
            internal async Task<Observation> Read(string link,string variant){
                cancel.ThrowIfCancellationRequested();
                if(Store.DetailAddress(pane.Market,link)==null)return null;
                var core=view.CoreWebView2;
                nav=0;loaded=false;problem=null;expected=link;
                var timer=System.Diagnostics.Stopwatch.StartNew();
                string script=Quote+"("+Json.Serialize(new{store=3,terms="",spec=variant,quantity=Identity.OrderCount(variant),detail=true,shortlist=true})+")";
                core.Navigate(link);
                Observation latest=null;
                long namedAt=-1;
                while(timer.ElapsedMilliseconds<11000){
                    await Task.Delay(latest==null?160:300,cancel);
                    if(problem!=null)return new Observation{status=problem};
                    if(!loaded||nav==0||!Store.SameDetail(pane.Market,link,core.Source))continue;
                    ulong doc=nav;
                    var command=core.ExecuteScriptAsync(script);
                    if(await Task.WhenAny(command,Task.Delay(1800,cancel))!=command)break;
                    string raw=await command;
                    if(cancel.IsCancellationRequested||doc!=nav||problem!=null||!loaded||!Store.SameDetail(pane.Market,link,core.Source))continue;
                    var ob=Json.Deserialize<Observation>(raw);
                    if(ob==null)continue;
                    if(ob.status=="需平台验证"||ob.status=="待登录"||ob.status=="商品不可售")return ob;
                    if(!Store.SameDetail(pane.Market,link,ob.url))continue;
                    latest=ob;
                    if(ob.seller!=null&&!String.IsNullOrWhiteSpace(ob.seller.PlatformCompany)){
                        if(namedAt<0)namedAt=timer.ElapsedMilliseconds;
                        if(timer.ElapsedMilliseconds-namedAt>2200||(ob.amount!=null||ob.hint!=null)&&timer.ElapsedMilliseconds-namedAt>=400)return ob;
                    }
                    if(namedAt<0&&timer.ElapsedMilliseconds>6100&&!String.IsNullOrEmpty(ob.title))break;
                }
                if(problem!=null)return new Observation{status=problem};
                return loaded&&Store.SameDetail(pane.Market,link,core.Source)?latest:null;
            }
            public void Dispose(){view.Dispose();}
        }
    }
}
