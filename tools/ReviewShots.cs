using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;

namespace TwinShop
{
    internal static class ReviewShots
    {
        [DllImport("user32.dll")]static extern bool PrintWindow(IntPtr hwnd,IntPtr dc,uint flags);
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr hwnd,out RECT r);
        [StructLayout(LayoutKind.Sequential)]struct RECT { public int Left,Top,Right,Bottom; }
        internal static void Capture(Form form,string path)
        {
            RECT box;if(!GetWindowRect(form.Handle,out box))throw new IOException("Window bounds unavailable");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using(var bmp=new Bitmap(box.Right-box.Left,box.Bottom-box.Top))using(var g=Graphics.FromImage(bmp)){
                var h=g.GetHdc();try{if(!PrintWindow(form.Handle,h,2))throw new IOException("Window capture failed");}finally{g.ReleaseHdc(h);}
                bmp.Save(path,ImageFormat.Png);
            }
        }
        private static T Child<T>(Control parent) where T:Control {
            foreach(Control c in parent.Controls){if(c is T)return (T)c;var child=Child<T>(c);if(child!=null)return child;}return null;
        }
        internal static async Task Run(CompareBoard board,string folder)
        {
            var outDir=Path.Combine(folder,"screens");
            await board.ViewSite(2,0,null);
            var pane=board.Work.Panes[2,0];
            ShopPane.Observation[] cards=null;
            for(int i=0;i<40;i++){await Task.Delay(400);cards=await pane.Cards();if(cards.Length>0)break;}
            if(cards==null||cards.Length==0)throw new Exception("No publicly displayed product card found for screenshot.");
            await pane.Browser.CoreWebView2.ExecuteScriptAsync("Array.from(document.images).find(i=>i.currentSrc==="+ShopPane.Json.Serialize(cards[0].image)+")?.scrollIntoView({block:'center'})");
            await Task.Delay(750);
            Capture(board,Path.Combine(outDir,"01-官方商品浏览.png"));
            using(var dialog=new CardDialog(pane,cards,folder,new Routes{A=Routes.Direct})){
                dialog.Show(board);await Task.Delay(1450);Capture(dialog,Path.Combine(outDir,"02-从真实商品卡选图.png"));dialog.Close();
            }
            var select=(LinkLabel)board.Controls.Find("PickPreview0",true).Single();
            for(int i=0;i<30&&!select.Visible;i++)await Task.Delay(200);
            if(!select.Visible)throw new Exception("No visible product card selection on main screen");
            ((IButtonControl)select).PerformClick();
            if(board.Product==null)throw new Exception("Choosing a product from the card list did not open comparison");
            var picture=Child<ProductPicture>(board);bool decoded=false;
            for(int i=0;i<45;i++){await Task.Delay(300);var view=Child<WebView2>(picture);
                if(view!=null && view.CoreWebView2!=null && await view.CoreWebView2.ExecuteScriptAsync("Boolean(document.images[0]?.complete && document.images[0]?.naturalWidth>0)")=="true"){decoded=true;break;}}
            if(!decoded){var v=Child<WebView2>(picture);
                string state=v==null||v.CoreWebView2==null?"view not ready":await v.CoreWebView2.ExecuteScriptAsync("({loc:location.href.slice(0,70),text:document.body?.innerText.slice(0,100),images:document.images.length,ready:document.images[0]?.complete,w:document.images[0]?.naturalWidth})");
                throw new Exception("Selected product's inline photo failed to decode: "+state);}
            if(board.Product.ImageUrl!=cards[0].image)throw new Exception("Photo belongs to another card");
            await Task.Delay(1600);Capture(board,Path.Combine(outDir,"03-商品图片与报价.png"));
            using(var network=new NetworkDialog(new Routes{A=Routes.Direct,B="http://127.0.0.1:15236"})){
                network.Show(board);await Task.Delay(250);Capture(network,Path.Combine(outDir,"04-网络设置.png"));network.Close();}
            using(var identity=new IdentityDialog("基准商品标识",new Identity())){
                identity.Show(board);await Task.Delay(250);Capture(identity,Path.Combine(outDir,"05-基准商品标识.png"));identity.Close();}
            var realProduct=board.Product;
            var example=new Comparison(folder,realProduct.Name,"【模拟金额示例】同款同规格 · 1 件"){
                ImageStore=realProduct.ImageStore,ImageAccount=realProduct.ImageAccount,ImageUrl=realProduct.ImageUrl,ImagePage=realProduct.ImagePage
            };
            for(int i=0;i<4;i++){
                decimal app=78+i*3,web=app+(i==1?0:5);
                if(i!=3)example.Prices[i,0]=new Offer{Amount=app,Basis="示例",At=Comparison.Now(),SeenThisRun=true};
                example.Prices[i,1]=new Offer{Amount=web,Basis="示例",At=Comparison.Now(),SeenThisRun=true};
            }
            board.Product=example;board.Text="商品卡片演示 · 所有价格均为模拟数据";
            board.Notice("模拟数据演示网页账号 A / B。");
            board.Draw();await Task.Delay(400);
            var pair=board.Controls.Find("Pair0",true).Single();if(pair.Text!="¥78 / ¥83"||!pair.Visible)throw new Exception("Paired card preview failed");
            Capture(board,Path.Combine(outDir,"08-商品卡片双端报价-模拟数据.png"));
            board.Size=board.MinimumSize;await Task.Delay(250);
            var range=pair.RectangleToScreen(pair.ClientRectangle);
            if(range.Width<TextRenderer.MeasureText(pair.Text,pair.Font).Width || !board.RectangleToScreen(board.ClientRectangle).Contains(range))
                throw new Exception("Price pair clipped at minimum window size");
            Console.WriteLine("PASS real goods card image, slash price preview, compact window layout; six screenshots");
        }
    }
}
