// Exercise the portable executable's own form and button handlers against real sites.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;

internal static class LiveRun
{
    private static readonly BindingFlags Fields=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
    private static object Field(object obj,string name){return obj.GetType().GetField(name,Fields).GetValue(obj);}
    private static IEnumerable<Control> Children(Control root){
        foreach(Control child in root.Controls){yield return child;foreach(var sub in Children(child))yield return sub;}
    }
    [DllImport("user32.dll")]private static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
    private static void Capture(Form form,string file){
        using(var bmp=new Bitmap(form.Width,form.Height))using(var g=Graphics.FromImage(bmp)){
            var dc=g.GetHdc();try{if(!PrintWindow(form.Handle,dc,2))throw new IOException("Window capture failed");}finally{g.ReleaseHdc(dc);}
            bmp.Save(file,ImageFormat.Png);
        }
    }
    private static void CaptureCard(Form form,string file){
        var panel=(Control)Field(form,"activeCard");
        panel.Update();using(var bmp=new Bitmap(panel.Width,panel.Height))using(var g=Graphics.FromImage(bmp)){
            var dc=g.GetHdc();try{if(!PrintWindow(panel.Handle,dc,2))throw new IOException("Card capture failed");}finally{g.ReleaseHdc(dc);}
            bmp.Save(file,ImageFormat.Png);
        }
    }
    private static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
    private static object Quote(Form form,int i,int j){
        var q=((Array)Field(Field(form,"Product"),"Prices")).GetValue(i,j);
        return q==null?null:new{amount=Field(q,"Amount"),basis=Field(q,"Basis"),at=Field(q,"At")};
    }
    private static async Task<object> ReferenceCase(Form form,TextBox name,Button start,Array panes,string input,string marker,string folder){
        name.Text=input;var watch=Stopwatch.StartNew();start.PerformClick();
        var label=(Label)Field(form,"referenceText");var button=(Button)Field(form,"referenceButton");
        for(int i=0;i<45&&!label.Text.Contains(marker);i++)await Task.Delay(100);
        bool recognized=label.Text.Contains(marker);
        if(recognized&&button.Enabled)button.PerformClick();
        for(int i=0;i<195&&(!recognized||label.Text.Contains("查询中")||label.Text.Contains("待查询"));i++)await Task.Delay(100);
        long elapsed=watch.ElapsedMilliseconds;
        string result=label.Text;var a=Quote(form,1,0);var b=Quote(form,1,1);
        long cachedMs=-1;
        if(result.Contains("¥")&&button.Enabled){var cache=Stopwatch.StartNew();button.PerformClick();cachedMs=cache.ElapsedMilliseconds;}
        await Task.Delay(800);
        Capture(form,Path.Combine(folder,marker+".png"));CaptureCard(form,Path.Combine(folder,marker+"-卡片.png"));
        return new{input,recognized,reference=result,evidence=((ToolTip)Field(form,"tips")).GetToolTip(label),product=((Label)Field(form,"heading")).Text,
            elapsedMs=elapsed,cachedMs,taobaoWebA=a,taobaoWebB=b};
    }
    private static async Task<object> Page(object pane){
        if(pane==null)return null;
        var core=((WebView2)Field(pane,"Browser")).CoreWebView2;if(core==null)return null;
        const string js=@"(()=>{const t=(document.body?.innerText||'').slice(0,6000),p=document.querySelector('.price-seo .price-box'),h=document.querySelector('h1,.sku-name,.sku-name-seo')?.innerText||'';
          return {host:location.hostname,path:location.pathname.slice(0,130),title:document.title.slice(0,120),heading:h.slice(0,100),
          mainPrice:p?.innerText?.trim()||'',visiblePrice:!!p&&p.getClientRects().length>0,
          notices:['登录查看到手价','登录','安全验证','访问验证','Bad Gateway','Forbidden','ERR_CONNECTION','ERR_TIMED_OUT','ERR_PROXY','502 Bad Gateway'].filter(k=>t.includes(k)),
          hasModel:t.toUpperCase().includes('M185'),characters:t.length};})()";
        return Json.DeserializeObject(await core.ExecuteScriptAsync(js));
    }
    [STAThread]private static int Main(string[] args){
        string app=Path.GetFullPath(args[0]),profile=Path.GetFullPath(args[1]),outDir=Path.GetFullPath(args[2]);
        Directory.CreateDirectory(profile);Directory.CreateDirectory(outDir);
        var assembly=Assembly.LoadFrom(app);var routeType=assembly.GetType("TwinShop.Routes");
        var routes=Activator.CreateInstance(routeType,true);routeType.GetField("A",Fields).SetValue(routes,"direct");
        routeType.GetField("B",Fields).SetValue(routes,"http://127.0.0.1:15236");
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        var form=(Form)Activator.CreateInstance(assembly.GetType("TwinShop.CompareBoard"),Fields,null,new object[]{profile,routes},null);
        var data=new Dictionary<string,object>();int code=1;
        form.StartPosition=FormStartPosition.Manual;form.Location=new Point(-7500,60);form.ShowInTaskbar=false;
        form.Shown+=async delegate{
            try{
                await Task.Delay(900);
                var name=(TextBox)Field(form,"name");var spec=(TextBox)Field(form,"spec");
                var start=Children(form).OfType<Button>().Single(c=>c.Text=="四站比价");
                var states=(Label[])Field(form,"priceNotes");var pairs=(Label[])Field(form,"pricePairs");
                var header=(Label)Field(form,"heading");
                name.Text="罗技 M185";spec.Text="黑色灰边";
                var timer=new Stopwatch();long painted=-1,titleMs=-1;long[] first={-1,-1,-1,-1},firstPrices={-1,-1,-1,-1};
                header.TextChanged+=delegate{if(timer.IsRunning&&titleMs<0&&header.Text.Contains("M185"))titleMs=timer.ElapsedMilliseconds;};
                header.Paint+=delegate{if(timer.IsRunning&&painted<0&&header.Text.Contains("M185"))painted=timer.ElapsedMilliseconds;};
                for(int i=0;i<4;i++){
                    int k=i;states[k].TextChanged+=delegate{
                        string s=states[k].Text;if(timer.IsRunning&&first[k]<0&&new[]{"待登录","需平台验证","平台连接失败","搜索参考","待选择同款","详情参考"}.Any(s.Contains))
                            first[k]=timer.ElapsedMilliseconds;
                    };
                    pairs[k].TextChanged+=delegate{if(timer.IsRunning&&firstPrices[k]<0&&pairs[k].Text.Any(Char.IsDigit))firstPrices[k]=timer.ElapsedMilliseconds;};
                }
                timer.Start();start.PerformClick();data["clickReturnMs"]=timer.ElapsedMilliseconds;
                await Task.Delay(12000);timer.Stop();
                data["firstProductPaintMs"]=painted;data["productTitleSetMs"]=titleMs;data["firstMarketStatusMs"]=first;data["firstMarketPriceMs"]=firstPrices;
                var panes=(Array)Field(Field(form,"Work"),"Panes");
                var rows=new List<object>();
                for(int i=0;i<4;i++)rows.Add(new{platform=new[]{"京东","淘宝","拼多多","1688"}[i],
                    state=states[i].Text,pair=pairs[i].Text,webA=Quote(form,i,0),webB=Quote(form,i,1),pageA=await Page(panes.GetValue(i,0)),pageB=await Page(panes.GetValue(i,1))});
                data["search"]=rows;Capture(form,Path.Combine(outDir,"四站搜索.png"));
                {
                    const string nameForDetail="https://item.jd.com/product/pWrkPb75a1pc2I1p5op2pw.html";
                    name.Text=nameForDetail;spec.Clear();
                    var direct=Stopwatch.StartNew();long recognized=-1,price=-1,peerMs=-1;object pricePage=null;
                    start.PerformClick();
                    for(int i=0;i<120;i++){await Task.Delay(100);
                        if(peerMs<0){
                            var peer=((Array)Field(Field(form,"Product"),"Prices")).GetValue(0,1);
                            if(peer!=null&&(string)Field(peer,"Link")==nameForDetail)peerMs=direct.ElapsedMilliseconds;
                        }
                        if(recognized<0&&header.Text!="罗技 M185"&&header.Text.Contains("M185"))recognized=direct.ElapsedMilliseconds;
                        if(price<0&&recognized>=0&&pairs[0].Text.Any(Char.IsDigit)){
                            var prices=(Array)Field(Field(form,"Product"),"Prices");var quote=prices.GetValue(0,0);
                            if(quote!=null&&(string)Field(quote,"Link")==nameForDetail){
                                price=direct.ElapsedMilliseconds;pricePage=await Page(panes.GetValue(0,0));
                                Capture(form,Path.Combine(outDir,"京东页面首次报价.png"));
                            }
                        }
                    }
                    data["detail"]=new{url=nameForDetail,product=header.Text,pair=pairs[0].Text,status=states[0].Text,webA=Quote(form,0,0),webB=Quote(form,0,1),
                        recognizedMs=recognized,displayedPriceMs=price,peerPriceMs=peerMs,firstPricePage=pricePage,pageA=await Page(panes.GetValue(0,0)),pageB=await Page(panes.GetValue(0,1))};
                    Capture(form,Path.Combine(outDir,"京东商品详情.png"));
                    CaptureCard(form,Path.Combine(outDir,"京东双网页-卡片.png"));
                }
                data["taobaoReference"]=await ReferenceCase(form,name,start,panes,"https://detail.tmall.com/item.htm?id=710340315934","淘宝接口参考",outDir);
                data["barcodeReference"]=await ReferenceCase(form,name,start,panes,"6971196385162","条码历史价",outDir);
                data["routes"]=new{A="本地直连",B="本机 Veee HTTP 代理配置"};data["time"]=DateTimeOffset.Now.ToString("o");
                File.WriteAllText(Path.Combine(outDir,"result.json"),Json.Serialize(data),new UTF8Encoding(false));code=0;
            }catch(Exception e){Console.WriteLine(e); }finally{form.Close();}
        };
        Application.Run(form);form.Dispose();return code;
    }
}
