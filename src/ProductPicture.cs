using System;
using System.Drawing;
using System.IO;
using System.Net;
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
        private int serial;
        private readonly Label placeholder;
        internal event Action OpenSource;
        internal ProductPicture(string folder,Routes settings)
        {
            root=folder;routes=settings;BackColor=Color.White;Dock=DockStyle.Fill;Margin=new Padding(0,3,12,3);
            placeholder=Ui.Label("商品主图待提供",Ui.Muted);placeholder.TextAlign=ContentAlignment.MiddleCenter;Controls.Add(placeholder);
        }
        internal async void Display(Comparison product)
        { await Display(product==null?-1:product.ImageStore,product==null?0:product.ImageAccount,product==null?"":product.ImageUrl); }
        internal async Task Display(int store,int j,string url)
        {
            if(store<0 || !Store.All[store].AllowsPhoto(url))url="";
            string next=j+"|"+url;if(next==key)return;key=next;int version=++serial;
            foreach(var v in views)if(v!=null)v.Visible=false;
            placeholder.Visible=true;
            if(url.Length==0)return;
            try {
                if(views[j]==null) {
                    var view=new WebView2{Dock=DockStyle.Fill,Margin=Padding.Empty,DefaultBackgroundColor=Color.White,Visible=false};
                    views[j]=view;Controls.Add(view);var handle=view.Handle;
                    ready[j]=Initialize(view,j);
                }
                await ready[j];
                if(IsDisposed||version!=serial)return;
                string host=new Uri(url).GetLeftPart(UriPartial.Authority);
                var html="<!doctype html><html><head><meta charset='utf-8'><meta name='referrer' content='no-referrer'><meta http-equiv='Content-Security-Policy' content=\"default-src 'none'; img-src "+WebUtility.HtmlEncode(host)+"; style-src 'unsafe-inline'\"><style>*{box-sizing:border-box}html,body{margin:0;height:100%;overflow:hidden;font:13px 'Microsoft YaHei UI';color:#536966}a{height:100%;display:flex;align-items:center;justify-content:center;background:#f4f7f6}img{display:block;min-width:0;min-height:0;width:100%;height:100%;object-fit:contain}</style></head><body><a href='https://twinshop.invalid/open'><img alt='主图未加载，点击查看原商品' src='"+WebUtility.HtmlEncode(url)+"'></a></body></html>";
                views[j].CoreWebView2.NavigateToString(html);views[j].Visible=true;views[j].BringToFront();placeholder.Visible=false;
            }catch(Exception){if(!IsDisposed&&version==serial){placeholder.Text="主图暂未加载";placeholder.Visible=true;}}
        }
        private async Task Initialize(WebView2 view,int j)
        {
            string profile=Path.Combine(root,"profiles",j==0?"A":"B");
            var env=await ShopPane.CreateEnvironment(profile,j==0?routes.A:routes.B);
            if(IsDisposed)return;
            await view.EnsureCoreWebView2Async(env);
            if(IsDisposed)return;
            var core=view.CoreWebView2;core.Settings.AreHostObjectsAllowed=false;core.Settings.IsWebMessageEnabled=false;
            core.Settings.AreDefaultContextMenusEnabled=false;core.Settings.IsStatusBarEnabled=false;
            core.NavigationStarting+=delegate(object s,CoreWebView2NavigationStartingEventArgs e){
                if(e.Uri=="about:blank" || (!e.IsUserInitiated&&e.Uri.StartsWith("data:text/html",StringComparison.OrdinalIgnoreCase)))return;e.Cancel=true;
                if(e.Uri=="https://twinshop.invalid/open"&&OpenSource!=null)OpenSource();
            };
            core.NewWindowRequested+=delegate(object s,CoreWebView2NewWindowRequestedEventArgs e){e.Handled=true;};
        }
    }
}
