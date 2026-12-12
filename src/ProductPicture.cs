using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace TwinShop
{
    // Display the vendor image in the same account environment as its original page.
    internal sealed class ProductPicture : Panel
    {
        private readonly WebView2[] views=new WebView2[2];
        private readonly Task[] ready=new Task[2];
        private readonly string root;
        private readonly Routes routes;
        private string key;
        private bool keepPhoto;
        private int serial;
        private int pendingAccount;
        private string pendingUrl;
        private readonly PictureBox snapshot;
        private readonly Label placeholder;
        internal event Action OpenSource;
        internal ProductPicture(string folder,Routes settings,bool keepLast=false)
        {
            root=folder;routes=settings;BackColor=Color.White;Dock=DockStyle.Fill;Margin=new Padding(0,3,12,3);
            placeholder=Ui.Label("商品主图待提供",Ui.Muted);placeholder.TextAlign=ContentAlignment.MiddleCenter;Controls.Add(placeholder);
            if(keepLast){
                snapshot=new PictureBox{Name="LastProductPhoto",Dock=DockStyle.Fill,Visible=false,SizeMode=PictureBoxSizeMode.Zoom,
                    Cursor=Cursors.Hand,AccessibleName="本机缓存的商品主图，点击打开原商品"};
                snapshot.Click+=delegate{if(OpenSource!=null)OpenSource();};
                Controls.Add(snapshot);
            }
            VisibleChanged+=delegate{if(Visible&&pendingUrl!=null)QueuePhoto();};
            Disposed+=delegate{Application.Idle-=LoadWhenVisible;if(snapshot!=null&&snapshot.Image!=null)snapshot.Image.Dispose();};
        }
        internal void Display(Comparison product)
        { ShowPhoto(product==null?-1:product.ImageStore,product==null?0:product.ImageAccount,product==null?"":product.ImageUrl,product!=null&&!product.SupplierOnly); }
        // Only this image-only, CSP-restricted view can supply a product photo.
        // Never capture the shopping page or the desktop for a search.
        internal async Task<Bitmap> SearchPhoto(int store,int account,string url){
            string expected=store+"|"+account+"|"+url;
            if(store<0||store>=Store.All.Length||account<0||account>1||key!=expected||!Store.All[store].AllowsPhoto(url))return null;
            int version=serial;
            if(snapshot!=null&&snapshot.Image!=null)return new Bitmap(snapshot.Image);
            var view=views[account];
            if(view==null||view.IsDisposed||!view.Visible||view.CoreWebView2==null)return null;
            var core=view.CoreWebView2;
            string valid="Boolean(document.images.length===1 && document.images[0].dataset.preview === '"+version+
                "' && document.images[0].complete && document.images[0].naturalWidth>=64 && document.images[0].naturalHeight>=64)";
            if(await core.ExecuteScriptAsync(valid)!="true")return null;
            await Task.Delay(65);
            if(IsDisposed||version!=serial||!view.Visible||view.Width<64||view.Height<64)return null;
            using(var capture=new MemoryStream()){
                await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,capture);
                if(IsDisposed||version!=serial||capture.Length<256||capture.Length>8000000)return null;
                capture.Position=0;
                using(var img=Image.FromStream(capture,false,true))return new Bitmap(img);
            }
        }
        internal void Display(int store,int j,string url)
        {
            ShowPhoto(store,j,url,false);
        }
        private void ShowPhoto(int store,int j,string url,bool remember)
        {
            string next=store+"|"+j+"|"+url;if(next==key&&remember==keepPhoto)return;
            keepPhoto=remember;key=next;++serial;
            if(store<0 || !Store.All[store].AllowsPhoto(url))url="";
            foreach(var v in views)if(v!=null)v.Visible=false;
            if(snapshot!=null&&snapshot.Image!=null){
                snapshot.Visible=false;var previous=snapshot.Image;snapshot.Image=null;previous.Dispose();
            }
            placeholder.Text=url.Length==0?"商品主图待提供":"正在加载商品图…";
            placeholder.Visible=true;
            pendingAccount=j;pendingUrl=null;
            Application.Idle-=LoadWhenVisible;
            if(url.Length==0)return;
            if(keepPhoto&&snapshot!=null){
                RestorePhoto(j,url,next,serial);
                return;
            }
            // Prefetch only the two visible 1688 thumbnails (and the selected
            // image). Do not wait for the browser's message queue to go idle.
            if(store==3&&Visible&&IsHandleCreated){LoadPhoto(j,url,serial);return;}
            pendingUrl=url;
            QueuePhoto();
        }
        private async void RestorePhoto(int j,string url,string source,int version){
            // Local decryption can run while the board is laying out. A miss
            // queues normal navigation on the UI thread after the first paint.
            var bitmap=File.Exists(PhotoPath(j))?await Task.Run(()=>ReadPhoto(j,source)):null;
            if(IsDisposed||version!=serial){if(bitmap!=null)bitmap.Dispose();return;}
            if(bitmap!=null){
                snapshot.Image=bitmap;snapshot.Visible=true;snapshot.BringToFront();placeholder.Visible=false;
                return;
            }
            // Unlike a result thumbnail, the selected item is always needed.
            // Start it as soon as the cache misses, in parallel with layout.
            LoadPhoto(j,url,version);
        }
        // Wait for the text and actions to paint. A fast page change can replace
        // a pending thumbnail before any WebView controller or request is made.
        private void QueuePhoto(){
            Application.Idle-=LoadWhenVisible;
            if(pendingUrl!=null&&Visible)Application.Idle+=LoadWhenVisible;
        }
        private void LoadWhenVisible(object sender,EventArgs e){
            Application.Idle-=LoadWhenVisible;
            if(IsDisposed||!Visible||pendingUrl==null)return;
            string url=pendingUrl;int version=serial,j=pendingAccount;
            pendingUrl=null;
            LoadPhoto(j,url,version);
        }
        private async void LoadPhoto(int j,string url,int version){
            try {
                if(views[j]==null) {
                    var view=new WebView2{Dock=DockStyle.Fill,Margin=Padding.Empty,DefaultBackgroundColor=Color.White,Visible=false};
                    views[j]=view;Controls.Add(view);var handle=view.Handle;
                    ready[j]=Initialize(view,j);
                }
                await ready[j];
                if(IsDisposed||version!=serial)return;
                string host=new Uri(url).GetLeftPart(UriPartial.Authority);
                var html="<!doctype html><html><head><meta charset='utf-8'><meta name='referrer' content='no-referrer'><meta http-equiv='Content-Security-Policy' content=\"default-src 'none'; img-src "+WebUtility.HtmlEncode(host)+"; style-src 'unsafe-inline'\"><style>*{box-sizing:border-box}html,body{margin:0;height:100%;overflow:hidden;font:13px 'Microsoft YaHei UI';color:#536966}a{height:100%;display:flex;align-items:center;justify-content:center;background:#f4f7f6}img{display:block;min-width:0;min-height:0;width:100%;height:100%;object-fit:contain}</style></head><body><a href='https://twinshop.invalid/open'><img data-preview='"+version+"' alt='主图未加载，点击查看原商品' src='"+WebUtility.HtmlEncode(url)+"'></a></body></html>";
                views[j].CoreWebView2.NavigateToString(html);
                views[j].Visible=true;views[j].BringToFront();placeholder.Visible=false;
                views[j].Bounds=ClientRectangle;
            }catch(Exception){if(!IsDisposed&&version==serial){placeholder.Text="主图暂未加载";placeholder.Visible=true;}}
        }
        // Only the selected product's image-only view is eligible. One encrypted
        // preview per account, bound to its route, platform and complete image URL.
        private string PhotoPath(int j){return Path.Combine(root,j==0?"last-photo-A.bin":"last-photo-B.bin");}
        private byte[] PhotoKey(int j,string source){
            using(var sha=SHA256.Create())return sha.ComputeHash(Encoding.UTF8.GetBytes((j==0?routes.A:routes.B)+"\n"+source));
        }
        private Bitmap ReadPhoto(int j,string source){
            try{
                var file=new FileInfo(PhotoPath(j));
                if(!file.Exists||file.Length>1048576)return null;
                var age=DateTime.UtcNow-file.LastWriteTimeUtc;
                if(age<TimeSpan.Zero||age>TimeSpan.FromHours(1))return null;
                var bytes=ProtectedData.Unprotect(File.ReadAllBytes(file.FullName),PhotoKey(j,source),DataProtectionScope.CurrentUser);
                using(var stream=new MemoryStream(bytes))
                using(var image=Image.FromStream(stream,false,true)){
                    if(image.Width<32||image.Height<32||image.Width>1024||image.Height>1024)return null;
                    return new Bitmap(image);
                }
            }catch(Exception){return null;}
        }
        private async void RememberPhoto(WebView2 view,int j){
            if(!keepPhoto)return;
            int version=serial;string source=key;
            try{
                if(!view.Visible||view.IsDisposed||!Visible)return;
                var core=view.CoreWebView2;
                if(await core.ExecuteScriptAsync("Boolean(document.images[0]?.dataset.preview === '"+version+
                    "' && document.images[0].complete && document.images[0].naturalWidth > 0)")!="true")return;
                await Task.Delay(60);
                if(IsDisposed||version!=serial||!view.Visible||view.Width<32||view.Height<32)return;
                using(var capture=new MemoryStream()){
                    await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,capture);
                    if(IsDisposed||version!=serial||capture.Length<256||capture.Length>1000000)return;
                    var png=capture.ToArray();
                    await Task.Run(delegate{
                        var data=ProtectedData.Protect(png,PhotoKey(j,source),DataProtectionScope.CurrentUser);
                        File.WriteAllBytes(PhotoPath(j),data);
                    });
                }
            }catch(Exception){/* Preview is optional and must never delay or block a quote. */}
        }
        private Task<CoreWebView2Environment> EnvironmentFor(int j){
            string profile=Path.Combine(root,"profiles",j==0?"A":"B");
            return ShopPane.CreateEnvironment(profile,j==0?routes.A:routes.B);
        }
        private async Task Initialize(WebView2 view,int j)
        {
            var env=await EnvironmentFor(j);
            if(IsDisposed)return;
            await view.EnsureCoreWebView2Async(env);
            if(IsDisposed)return;
            var core=view.CoreWebView2;core.Settings.AreHostObjectsAllowed=false;core.Settings.IsWebMessageEnabled=false;
            if(snapshot!=null)core.NavigationCompleted+=delegate(object sender,CoreWebView2NavigationCompletedEventArgs e){
                if(e.IsSuccess)RememberPhoto(view,j);
            };
            core.Settings.AreDefaultContextMenusEnabled=false;core.Settings.IsStatusBarEnabled=false;
            core.NavigationStarting+=delegate(object s,CoreWebView2NavigationStartingEventArgs e){
                if(e.Uri=="about:blank" || (!e.IsUserInitiated&&e.Uri.StartsWith("data:text/html",StringComparison.OrdinalIgnoreCase)))return;e.Cancel=true;
                if(e.Uri=="https://twinshop.invalid/open"&&OpenSource!=null)OpenSource();
            };
            core.NewWindowRequested+=delegate(object s,CoreWebView2NewWindowRequestedEventArgs e){e.Handled=true;};
        }
    }
}
