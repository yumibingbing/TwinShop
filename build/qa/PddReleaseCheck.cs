using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

class PddReleaseCheck {
    const BindingFlags Instance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static object Field(object o,string name){return o.GetType().GetField(name,Instance).GetValue(o);}
    static object Prop(object o,string name){return o.GetType().GetProperty(name,Instance).GetValue(o,null);}
    [STAThread]
    static int Main(string[] args){
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        Console.OutputEncoding=new System.Text.UTF8Encoding(false);
        var app=Assembly.LoadFrom(Path.GetFullPath(args[0]));
        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TwinShopDesk");
        var routes=app.GetType("TwinShop.Routes").GetMethod("Load",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{root});
        using(var board=(Form)Activator.CreateInstance(app.GetType("TwinShop.CompareBoard"),Instance,null,new object[]{root,routes},null)){
            var product=Field(board,"Product");if(product==null||!Field(product,"Name").ToString().Contains("M185"))return 2;
            board.StartPosition=FormStartPosition.Manual;board.Location=new Point(-8100,200);board.ShowInTaskbar=false;
            int code=1;
            bool onlyA=args.Length>1&&args[1]=="A";
            bool pddOnly=onlyA||(args.Length>1&&args[1]=="AB");
            var pump=pddOnly?new Form{ShowInTaskbar=false,Opacity=0}:board;
            pump.Shown+=async delegate{
                try {
                    if(pddOnly){
                        var handle=board.Handle;
                        var search=board.GetType().GetMethod("SearchAgain",Instance);
                        search.Invoke(board,new object[]{0,2});
                        if(!onlyA)search.Invoke(board,new object[]{1,2});
                    }
                    var row=board.Controls.Find("QuoteStatus2",true).Single();string last="";
                    bool[] initFailed=new bool[2];
                    for(int t=0;t<60;t++){
                        await Task.Delay(2000);
                        var work=Field(board,"Work");if(work==null)continue;
                        var panes=(Array)Field(work,"Panes");var scans=(Array)Field(board,"pddScans");bool done=true;
                        string snapshot=row.Text.Replace("\n"," | ")+" | "+((Control)Field(board,"note")).Text;
                        for(int j=0;j<(onlyA?1:2);j++){
                            var pane=panes.GetValue(2,j);var scan=scans.GetValue(j);
                            if(pane==null){done=false;continue;}
                            var init=(Task)((Array)Field(work,"ready")).GetValue(2,j);
                            if(init!=null&&init.IsFaulted){
                                if(!initFailed[j])Console.WriteLine((j==0?"A":"B")+" WebView initialization: "+init.Exception.GetBaseException().Message);
                                initFailed[j]=true;continue;
                            }
                            done&=(bool)Field(scan,"Finished");
                            Uri u;string address=(string)Prop(pane,"CurrentAddress");
                            string page=Uri.TryCreate(address,UriKind.Absolute,out u)?u.AbsolutePath:"pending";
                            if(page.Contains("goods"))page+=" "+System.Text.RegularExpressions.Regex.Match(u.Query,@"goods_id=\d+").Value;
                            if(page.Contains("search_result"))page+=" "+Uri.UnescapeDataString(System.Text.RegularExpressions.Regex.Match(u.Query,@"search_key=([^&]+)").Groups[1].Value);
                            snapshot+=" | "+(j==0?"A ":"B ")+page+" q="+Prop(pane,"QueryVersion")+" "+Field(scan,"Cards")+" tried="+Prop(Field(scan,"Tried"),"Count");
                            snapshot+=" opens="+Field(scan,"AutoOpens")+" back="+Field(scan,"SearchBounces");
                            if(u!=null&&page.Contains("goods")&&(bool)Prop(pane,"DocumentReady")){
                                var read=pane.GetType().GetMethod("Observe",Instance);
                                var task=(Task)read.Invoke(pane,new object[]{"",null,"",null,null,null,false});
                                await task;
                                var ob=Prop(task,"Result");
                                snapshot+=" detail="+Prop(ob,"title")+" variant="+Prop(ob,"variant")+" basis="+Prop(ob,"status");
                                var core=Prop(Field(pane,"Browser"),"CoreWebView2");
                                const string inspect=@"(()=>{const t=document.body?.innerText||'';
                                    return {chars:t.length,gray:/灰色?边|黑灰/.test(t),sku:/选择规格|已选规格|选择颜色/.test(t),
                                    appOnly:/请在拼多多[\sA-Za-z]*打开|打开拼多多查看更多|去App查看/i.test(t),
                                    verify:/安全验证|滑动验证/.test(t),mainPrice:document.querySelector('.SkePSPI2')?.innerText.slice(0,55)||''}})()";
                                var observation=(Task<string>)core.GetType().GetMethod("ExecuteScriptAsync").Invoke(core,new object[]{inspect});
                                snapshot+=" page="+await observation;
                            }
                        }
                        if(snapshot!=last){Console.WriteLine(DateTime.Now.ToString("HH:mm:ss")+" "+snapshot);last=snapshot;}
                        if(done){code=initFailed.Any(f=>f)?3:0;break;}
                    }
                    Console.WriteLine("matched="+(((string[])Field(product,"MatchedLinks"))[2]??"none")+" | "+board.Controls.Find("Pair2",true).Single().Text);
                }catch(Exception ex){Console.WriteLine("Live check error: "+ex.GetBaseException().Message);}finally{board.Close();if(pddOnly)pump.Close();}
            };Application.Run(pump);return code;
        }
    }
}
