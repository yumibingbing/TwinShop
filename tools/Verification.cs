using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace TwinShop
{
    // Independent loopback endpoints answer the same synthetic origin with a route label.
    internal sealed class LocalEndpoint : IDisposable
    {
        private readonly TcpListener listener = new TcpListener(IPAddress.Loopback,0);
        private readonly string name;
        internal readonly string Proxy;
        internal LocalEndpoint(string name)
        {
            this.name=name; listener.Start();
            Proxy="http://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port;
            Serve();
        }
        private async void Serve()
        {
            try { while (true) Handle(await listener.AcceptTcpClientAsync()); }
            catch (ObjectDisposedException) { } catch (SocketException) { }
        }
        private async void Handle(TcpClient client)
        {
            try { using(client) using(var stream=client.GetStream()) using(var reader=new StreamReader(stream,Encoding.ASCII)) {
                string first=await reader.ReadLineAsync(), line;
                do { line=await reader.ReadLineAsync(); } while (!String.IsNullOrEmpty(line));
                bool ok=first!=null && first.StartsWith("GET http://twinshop.test/");
                string body=ok?"<title>"+name+"</title><p>Route "+name+"</p>":"Denied";
                byte[] data=Encoding.ASCII.GetBytes("HTTP/1.1 "+(ok?"200 OK":"403 Forbidden")+"\r\nContent-Type: text/html\r\nCache-Control: no-store\r\nConnection: close\r\nContent-Length: "+body.Length+"\r\n\r\n"+body);
                await stream.WriteAsync(data,0,data.Length);
            }} catch (IOException) { } catch (ObjectDisposedException) { }
        }
        public void Dispose() { listener.Stop(); }
    }

    internal static class Verification
    {
        private static int outcome = 1;
        [STAThread]
        public static int Main(string[] args)
        {
            if(args.Length!=2) { Console.WriteLine("verify.exe routes|persist|sites|broken|exits <test-directory>"); return 2; }
            Console.OutputEncoding = new UTF8Encoding(false);
            string root=Path.GetFullPath(args[1]); Directory.CreateDirectory(root);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using(var mockA=new LocalEndpoint("A")) using(var mockB=new LocalEndpoint("B")) {
                bool live=args[0]=="sites";
                bool exits=args[0]=="exits";
                var cfg=live?new Routes():new Routes { A=mockA.Proxy, B=mockB.Proxy };
                if(exits) cfg=Routes.Load(root);
                if(args[0]=="broken") { mockB.Dispose(); }
                using(var form=new Desk(root,cfg)) {
                    form.StartPosition=FormStartPosition.Manual; form.Location=new Point(-8100,80); form.ShowInTaskbar=false;
                    if(exits) {
                        string target="https://www.cloudflare.com/cdn-cgi/trace?check="+Guid.NewGuid().ToString("N");
                        form.LeftShop.Open(target);form.RightShop.Open(target);
                    } else if(!live) { form.LeftShop.Open("http://twinshop.test/check");form.RightShop.Open("http://twinshop.test/check"); }
                    form.Shown += async delegate {
                        try {
                            await Timeout(form.Ready,25000);
                            if(form.LeftShop.Browser.CoreWebView2==null || form.RightShop.Browser.CoreWebView2==null)
                                throw new Exception("WebView initialization failed");
                            if(exits) {
                                var result=await Task.WhenAll(ExitAddress(form.LeftShop),ExitAddress(form.RightShop));
                                if(result[0].Equals(result[1])) throw new Exception("Both embedded accounts used the same public address");
                                Console.WriteLine("PASS two distinct public exits");
                            }
                            else if(live) await Sites(form,root);
                            else if(args[0]=="broken") await Broken(form);
                            else await RoutesCheck(form,args[0]=="persist");
                            outcome=0;
                        } catch(Exception ex) { Console.WriteLine("FAIL "+ex); }
                        finally { form.Close(); }
                    };
                    Application.Run(form);
                }
            }
            return outcome;
        }
        private static async Task Timeout(Task t,int ms)
        {
            if(await Task.WhenAny(t,Task.Delay(ms))!=t) throw new TimeoutException();
            await t;
        }
        private static async Task<string> Eval(ShopPane p,string script)
        { return await p.Browser.CoreWebView2.ExecuteScriptAsync(script); }
        private static async Task<IPAddress> ExitAddress(ShopPane pane)
        {
            for(int i=0;i<90;i++){
                string raw=ShopPane.Json.Deserialize<string>(await Eval(pane,"document.body?.innerText || ''")) ?? "";
                var lines=raw.Split('\n');
                string ipLine=lines.FirstOrDefault(x=>x.StartsWith("ip="));
                string region=lines.FirstOrDefault(x=>x.StartsWith("loc="));
                IPAddress ip;
                if(ipLine!=null && region!=null && IPAddress.TryParse(ipLine.Substring(3).Trim(),out ip)){
                    byte[] bytes=ip.GetAddressBytes();
                    string masked=bytes.Length==4?String.Join(".",bytes.Take(3))+".x":BitConverter.ToString(bytes,0,6).Replace("-","")+"…";
                    Console.WriteLine("WebView "+pane.Account+" "+masked+" "+region.Trim());return ip;
                }
                await Task.Delay(200);
            }
            throw new Exception("No public-network diagnostic response in account "+pane.Account);
        }
        private static async Task Expect(ShopPane p,string script,string expected)
        {
            string got="";
            for(int k=0;k<35;k++) {
                got=await Eval(p,script);
                if(got==expected) return;
                await Task.Delay(250);
            }
            throw new Exception(p.Account+" expected "+expected+" got "+got+" at "+p.CurrentAddress);
        }
        private static async Task RoutesCheck(Desk f,bool persisted)
        {
            var a=f.LeftShop; var b=f.RightShop;
            await Expect(a,"document.title","\"A\""); await Expect(b,"document.title","\"B\"");
            if(!persisted) {
                await Expect(b,"document.cookie + (localStorage.getItem('cart')||'')","\"\"");
                await Eval(a,"document.cookie='account=Alice; path=/; max-age=3600';localStorage.setItem('cart','left')");
                await Expect(b,"document.cookie + (localStorage.getItem('cart')||'')","\"\"");
                await Eval(b,"document.cookie='account=Bob; path=/; max-age=3600';localStorage.setItem('cart','right')");
            }
            await Expect(a,"document.cookie+'|'+localStorage.cart","\"account=Alice|left\"");
            await Expect(b,"document.cookie+'|'+localStorage.cart","\"account=Bob|right\"");
            Console.WriteLine("PASS separate embedded routes A/B, same origin; cookies and localStorage isolated; restart="+persisted);
            if(!persisted) {
                var wide=Buttons(a).First(x=>x.Text=="展开"); wide.PerformClick();
                if(b.Visible || wide.Text!="双窗") throw new Exception("Could not expand the left pane");
                wide.PerformClick();
                if(!b.Visible) throw new Exception("Could not restore both panes");
                Uri parsed;
                foreach(string value in new[]{"https://item.jd.com/12345.html","https://item.taobao.com/item.htm?id=123",
                    "https://mobile.yangkeduo.com/goods.html?goods_id=123","https://detail.1688.com/offer/123.html"}) {
                    if(!Store.TryLink("商品分享 "+value+" 【打开】",out parsed) || !Store.IsProduct(parsed)) throw new Exception("Link not recognized: "+value);
                }
                if(Store.TryLink("https://www.jd.com.example.org/",out parsed)) throw new Exception("Invalid domain accepted");
                await Eval(a,"window.open('/auth','testAuth');true");
                Form popup=null;
                for(int i=0;i<25;i++) {
                    popup=Application.OpenForms.Cast<Form>().FirstOrDefault(x=>x!=f && x.Text.Contains("twinshop.test/auth"));
                    if(popup!=null) break;
                    await Task.Delay(200);
                }
                if(popup==null) throw new Exception("No same-account popup");
                var child=popup.Controls.OfType<Microsoft.Web.WebView2.WinForms.WebView2>().Single();
                string token=await child.CoreWebView2.ExecuteScriptAsync("document.cookie+'|'+localStorage.cart");
                if(token!="\"account=Alice|left\"") throw new Exception("Popup did not retain the opening account");
                popup.Close();
                Console.WriteLine("PASS four platform product links, expand/restore, account-bound popup");
            }
        }
        private static IEnumerable<Button> Buttons(Control root)
        {
            foreach(Control item in root.Controls) { var button=item as Button; if(button!=null) yield return button;
                foreach(var nested in Buttons(item)) yield return nested; }
        }
        private static Task<CoreWebView2NavigationCompletedEventArgs> Next(ShopPane pane,string expected)
        {
            var tcs=new TaskCompletionSource<CoreWebView2NavigationCompletedEventArgs>();
            var core=pane.Browser.CoreWebView2;
            ulong? navigation=null;
            EventHandler<CoreWebView2NavigationStartingEventArgs> starting=delegate(object s,CoreWebView2NavigationStartingEventArgs e) {
                if(e.Uri==expected && !e.IsRedirected) navigation=e.NavigationId;
            };
            core.NavigationStarting += starting;
            EventHandler<CoreWebView2NavigationCompletedEventArgs> done=null;
            done=delegate(object sender, CoreWebView2NavigationCompletedEventArgs e) {
                if(e.NavigationId!=navigation) return;
                core.NavigationStarting -= starting; core.NavigationCompleted -= done; tcs.TrySetResult(e);
            };
            core.NavigationCompleted += done; return tcs.Task;
        }
        private static async Task Broken(Desk f)
        {
            var b=f.RightShop; var next=Next(b,"http://twinshop.test/unavailable");
            b.Open("http://twinshop.test/unavailable");
            await Timeout(next,15000);
            var ev=await next;
            if(ev.IsSuccess) throw new Exception("Unexpected success on unreachable proxy");
            await Expect(f.LeftShop,"document.title","\"A\"");
            Console.WriteLine("PASS unavailable B proxy failed ("+ev.WebErrorStatus+"); A still reached its own proxy");
        }
        private static async Task Sites(Desk f,string root)
        {
            foreach(var store in Store.All) {
                var a=f.LeftShop; var b=f.RightShop;
                var doneA=Next(a,store.Home); var doneB=Next(b,store.Home);
                f.Tabs[store].PerformClick();
                try { await Timeout(Task.WhenAll(doneA,doneB),16000); } catch(TimeoutException) { }
                await Task.Delay(3800);
                foreach(var pane in new[]{a,b}) {
                    var observation=await Eval(pane,"JSON.stringify({url:location.href,title:document.title,body:(document.body?.innerText||'').replace(/[\\u200B-\\u200D\\uFEFF]/g,'').trim().replace(/\\s+/g,' ').slice(0,170), viewport:[innerWidth,innerHeight]})");
                    var nav=pane==a?doneA:doneB;
                    string status=nav.IsCompleted?nav.Result.IsSuccess+"/"+nav.Result.HttpStatusCode+"/"+nav.Result.WebErrorStatus:"pending";
                    Console.WriteLine(store.Name+" "+pane.Account+" "+status+" "+observation);
                }
                using(var output=File.Create(Path.Combine(root,"site-"+Array.IndexOf(Store.All,store)+".png")))
                    await a.Browser.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,output);
            }
        }
    }
}
