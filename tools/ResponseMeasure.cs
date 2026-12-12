using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Globalization;
using System.Collections.Generic;

// The executable under measurement is loaded unchanged. No mock pages, temporary
// prices or production profile copies. Only the explicit search uses account A.
internal static class ResponseMeasure
{
    const BindingFlags All=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    static readonly Dictionary<string,double> numbers=new Dictionary<string,double>();
    static readonly Stopwatch clock=Stopwatch.StartNew();
    static double Now{get{return clock.Elapsed.TotalMilliseconds;}}
    static double initial;
    static Assembly app;
    static Form board;
    static string[] args;
    static string mode;
    static int status=1;
    static object Get(object value,string name){
        var f=value.GetType().GetField(name,All);
        return f!=null?f.GetValue(value):value.GetType().GetProperty(name,All).GetValue(value,null);
    }
    static void Set(string key,object value){board.GetType().GetField(key,All).SetValue(board,value);}
    static object Call(object obj,string name,params object[] values){
        return obj.GetType().GetMethod(name,All).Invoke(obj,values);
    }
    static object Create(string name,params object[] values){
        return Activator.CreateInstance(app.GetType("TwinShop."+name),All,null,values,null);
    }
    static Control Find(Control root,string name){
        return root.Controls.Find(name,true).Single();
    }
    static void Press(Control root,string name){((IButtonControl)Find(root,name)).PerformClick();}
    static void Assert(bool ok,string problem){if(!ok)throw new InvalidDataException(problem);}
    [STAThread] static int Main(string[] input){
        initial=(DateTime.Now-Process.GetCurrentProcess().StartTime).TotalMilliseconds-Now;
        args=input;mode=args[2];
        Console.OutputEncoding=new UTF8Encoding(false);
        System.Threading.Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        var exe=Path.GetFullPath(args[1]);var folder=Path.GetDirectoryName(exe);
        Environment.SetEnvironmentVariable("PATH",folder+";"+Environment.GetEnvironmentVariable("PATH"));
        Directory.SetCurrentDirectory(folder);
        app=Assembly.LoadFrom(exe);
        var actual=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TwinShopDesk");
        var routes=app.GetType("TwinShop.Routes").GetMethod("Load",All).Invoke(null,new object[]{actual});
        double start=Now;
        using(board=(Form)Create("CompareBoard",args[0],routes)){
            numbers["construct"]=Now-start;
            board.ShowInTaskbar=false;board.StartPosition=FormStartPosition.Manual;board.Location=new Point(10,10);
            if(mode!="boot"&&mode!="startup"){
                var resume=board.GetType().GetMethod("ResumeWorkspace",All);
                board.Shown-=(EventHandler)Delegate.CreateDelegate(typeof(EventHandler),board,resume);
            }
            // The new landing screen starts empty. Load only an explicitly requested
            // offline price fixture, without enabling shopping or company lookups.
            if((mode=="photo"||mode=="local")&&File.Exists(Path.Combine(args[0],"last-product.xml"))&&Get(board,"Product")==null){
                var restored=app.GetType("TwinShop.Comparison").GetMethod("Last",All).Invoke(null,new object[]{args[0]});
                Assert(restored!=null,"Select a four-site comparison, not a legacy supplier search");
                Set("Product",restored);Call(board,"Draw");
            }
            if(mode=="search"){
                ((ComboBox)Get(board,"browseStore")).SelectedIndex=3;
                Set("companyLookupReady",true);
                ((TextBox)Get(board,"name")).Text=args[3];
                ((TextBox)Get(board,"spec")).Text=args[5];
            }
            board.Shown+=delegate{
                numbers["shown"]=initial+Now;
                board.BeginInvoke(new Action(Measure));
            };
            Application.Run(board);
        }
        return status;
    }
    static async void Measure(){
        try{
            board.Update();
            var active=(Control)Get(board,"activeCard");
            if(Get(board,"Product")!=null){
                Assert(active.Visible&&Find(board,"ProductName").Text.Length!=0&&Find(board,"Pair3").Visible,"No visible product");
                active.Update();Find(board,"Pair3").Update();
            }
            numbers["interactive"]=initial+Now;
            if(mode=="boot"){
                // An early window is only useful if the normal background work
                // actually starts and the UI continues to dispatch messages.
                if(Get(board,"Product")==null)Press(board,"LastComparison");
                var product=Get(board,"Product");
                Assert(product!=null,"No four-site comparison to restore");
                var scope=product.GetType().GetField("SupplierOnly",All);
                int expected=scope!=null&&(bool)scope.GetValue(product)?1:8;
                int created=0;
                while(initial+Now<12000){
                    await Task.Delay(16);
                    var work=Get(board,"Work");
                    if(work==null)continue;
                    var panes=(Array)Get(work,"Panes");
                    created=panes.Cast<object>().Count(p=>p!=null);
                    if(created>=expected)break;
                }
                numbers["panes"]=created;numbers["afterDispatch"]=initial+Now;
                Assert(created==expected,"Unexpected number of platform pages on restore");
            }else if(mode=="photo"){
                await ObservePhoto();
            }else if(mode=="search"){
                await Search();
            }else if(mode=="local"&&Get(board,"Product")!=null){
                var timer=Stopwatch.StartNew();
                if(Find(board,"FactoryReview0").Visible){
                    for(int n=0;n<5;n++){
                        var elapsed=Rating();
                        if(n==0)numbers["firstRating"]=elapsed;
                        else numbers["repeatRating"]=numbers.ContainsKey("repeatRating")?numbers["repeatRating"]+elapsed/4:elapsed/4;
                    }
                }
                // Repeat the real refresh path without editing the product or its quotes.
                var draw=(Action)Delegate.CreateDelegate(typeof(Action),board,board.GetType().GetMethod("Draw",All));
                draw();timer.Restart();
                for(int k=0;k<30;k++)draw();
                numbers["sameDraw"]=timer.Elapsed.TotalMilliseconds/30;
            }
            if(Directory.Exists(Path.Combine(args[0],"second")))await SwitchProduct();
            Console.WriteLine("RESULT "+String.Join(" ",numbers.Select(x=>x.Key+"="+x.Value.ToString("F3"))));
            status=0;
        }catch(Exception e){Console.WriteLine(e.GetBaseException());}
        finally{board.Close();}
    }
    static async Task ObservePhoto(){
        var panel=(Control)Get(board,"picture");
        var saved=panel.Controls.OfType<PictureBox>().FirstOrDefault(c=>c.Name=="LastProductPhoto");
        Assert(panel.Visible,"No vendor image in this product");
        double start=Now;
        while(Now-start<16000){
            await Task.Delay(16);
            if(saved!=null&&saved.Visible&&saved.Image!=null){
                saved.Update();numbers["photo"]=initial+Now;numbers["reused"]=1;
                Assert(!panel.Controls.Cast<Control>().Any(c=>c.GetType().Name=="WebView2"),"Redundant photo browser");
                saved.Image.Save(Path.Combine(args[0],"displayed.png"),System.Drawing.Imaging.ImageFormat.Png);
                return;
            }
            var view=panel.Controls.Cast<Control>().FirstOrDefault(c=>c.Visible&&c.GetType().Name=="WebView2");
            if(view==null)continue;
            var core=Get(view,"CoreWebView2");
            if(core==null)continue;
            var token=saved==null?"":"document.images[0]?.dataset.preview==='"+
                Get(panel,"serial")+"' && ";
            var task=(Task<string>)Call(core,"ExecuteScriptAsync","Boolean("+token+"document.images[0]?.complete && document.images[0]?.naturalWidth > 0)");
            if(await task!="true")continue;
            view.Update();numbers["photo"]=initial+Now;numbers["reused"]=0;
            if(saved!=null){
                for(int n=0;n<120;n++){
                    using(var photo=Call(panel,"ReadPhoto",Get(Get(board,"Product"),"ImageAccount"),Get(panel,"key")) as Bitmap){
                        if(photo!=null)return;
                    }
                    await Task.Delay(25);
                }
                throw new InvalidDataException("No captured photo matching this URL");
            }
            return;
        }
        throw new InvalidDataException("The vendor image did not finish loading");
    }
    static async Task SwitchProduct(){
        var original=Get(board,"Product");
        var picture=(Control)Get(board,"picture");
        var next=original.GetType().GetMethod("Last",All).Invoke(null,new object[]{Path.Combine(args[0],"second")});
        var dialogs=(Array)Get(board,"savedDialogs");
        if(mode=="photo"){
            // Both reads are local. Even if the file is placed in the other
            // account's slot, the wrong account must not decrypt it.
            string key=(string)Get(picture,"key");
            using(var old=Call(picture,"ReadPhoto",0,key) as Bitmap)Assert(old!=null,"No authentic first image");
            File.Copy(Path.Combine(args[0],"last-photo-A.bin"),Path.Combine(args[0],"last-photo-B.bin"));
            string other=Get(original,"ImageStore")+"|1|"+Get(original,"ImageUrl");
            Assert(Call(picture,"ReadPhoto",1,other)==null,"Photo crossed accounts");
            string changed=Get(next,"ImageStore")+"|0|"+Get(next,"ImageUrl");
            Assert(changed!=key&&Call(picture,"ReadPhoto",0,changed)==null,"Photo crossed products");
            Console.WriteLine("PASS alternate account and different product both rejected the original thumbnail");
            if(Find(board,"FactoryReview0").Visible)Rating();
        }
        var previous=(Form)dialogs.GetValue(0);
        Assert(previous==null||!previous.IsDisposed,"A disposed company dialog was retained");
        var start=Now;Set("Product",next);Call(board,"Draw");board.Update();
        numbers["switchProduct"]=Now-start;
        Assert((previous==null||previous.IsDisposed)&&dialogs.GetValue(0)==null,"Previous company window survived a product change");
        for(int a=0;a<2;a++){
            var card=((Array)Get(board,"factoryCards")).GetValue(a);
            Assert(Find(board,"FactoryReview"+a).Visible==(card!=null),"Wrong company button visibility");
            if(card==null)continue;
            Assert(Get(card,"Product")==next&&Find(board,"Seller3"+a).Text.Contains((string)Get(card,"Company")),"Wrong company on product");
            Rating(a);
        }
        if(mode=="photo"){
            await ObservePhoto();
            Assert(numbers["reused"]==0,"Wrong product image displayed");
        }
        Console.WriteLine("PASS product change, company, account buttons and rating");
    }
    static double Rating(int account=0){
        var button=Find(board,"FactoryReview"+account);double elapsed=-1;
        var label=Find(board,"FactoryInsurance"+account).Text;
        bool valid=false;double start=Now;
        board.BeginInvoke(new Action(delegate{
            var dlg=(Form)((Array)Get(board,"publicCompanyDialogs")).GetValue(account);
            if(dlg==null)return;
            try{
                dlg.Update();
                var grade=Find(dlg,"FactoryGrade");var count=Find(dlg,"InsuranceCount");
                grade.Update();count.Update();
                elapsed=Now-start;
                valid=dlg.Visible&&grade.Visible&&count.Visible&&label.Contains(count.Text)&&dlg.Text.EndsWith(account==0?"A":"B")&&
                    button.Text.Contains(grade.Text.Split(' ')[0]);
            }finally{dlg.Close();}
        }));
        ((IButtonControl)button).PerformClick();
        Assert(elapsed>0&&valid,"Rating was not presented or does not match this company");
        return elapsed;
    }
    static async Task Search(){
        var actual=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TwinShopDesk");
        var work=(Form)Create("MarketWorkspace",board,actual,Get(board,"activeRoutes"));
        Set("Work",work);var handle=work.Handle;
        var results=(Array)Get(board,"suggestions");
        var pair=Find(board,"Pair3");var review=Find(board,"FactoryReview0");
        double started=Now;
        Press(board,"FindSuppliers");
        numbers["searchClick"]=Now-started;
        int pos=-1;
        while(Now-started<25000){
            results=(Array)Get(board,"suggestions");
            var pane=((Array)Get(work,"Panes")).GetValue(3,0);
            if(pane!=null&&(bool)Get(pane,"HasInlineGate"))throw new Exception("1688 verification required");
            if(pane!=null&&(bool)Get(pane,"DocumentReady")&&!numbers.ContainsKey("searchDom"))
                numbers["searchDom"]=Now-started;
            for(int n=0;n<results.Length;n++){
                var url=(string)Get(results.GetValue(n),"url");
                if(url!=null&&url.Contains("/offer/"+args[4]+".html")){pos=n;break;}
            }
            if(pos>=0)break;
            await Task.Delay(16);
        }
        Assert(pos>=0,"Requested offer not present in actual search results");
        numbers["results"]=Now-started;
        Set("firstSuggestion",pos/2*2);Call(board,"DrawSuggestions");
        var preview=Find(board,"SupplierPick"+pos%2);
        Assert(preview.Visible,"Search result card not selectable");
        var detailPane=((Array)Get(work,"Panes")).GetValue(3,0);
        var previousDocument=(ulong)Get(detailPane,"DocumentId");
        var since=Now;
        ((IButtonControl)preview).PerformClick();
        numbers["pickClick"]=Now-since;
        while(Now-since<35000){
            var product=Get(board,"Product");
            if((bool)Get(detailPane,"DocumentReady")&&(ulong)Get(detailPane,"DocumentId")!=previousDocument&&!numbers.ContainsKey("detailDom"))
                numbers["detailDom"]=Now-since;
            var quote=product==null?null:((Array)Get(product,"Prices")).GetValue(3,0);
            if(quote!=null&&pair.Visible&&pair.Text.StartsWith((string)Get(quote,"Price")+" / ")&&!numbers.ContainsKey("quote")){
                Assert((bool)Get(quote,"SeenThisRun")&&((string)Get(quote,"Link")).Contains("/offer/"+args[4]+".html")&&
                    (string)Get(product,"Spec")==args[5],"Quote must be for this query and the requested listing and specification");
                pair.Update();numbers["quote"]=Now-since;
            }
            if(review.Visible&&!review.Text.Contains("查询中")&&!numbers.ContainsKey("grade")){
                review.Update();numbers["grade"]=Now-since;
            }
            if(numbers.ContainsKey("grade")&&numbers.ContainsKey("quote")){
                numbers["total"]=Now-started;
                Console.WriteLine("OBSERVED "+Get(product,"Spec")+" "+pair.Text+" "+Find(board,"Seller30").Text+" "+review.Text+" "+Find(board,"FactoryInsurance0").Text);
                numbers["firstRating"]=Rating();return;
            }
            var state=(string)((Array)Get(board,"status")).GetValue(3,0);
            if(state=="需平台验证"||state=="待登录"||state=="平台连接失败")throw new Exception(state);
            await Task.Delay(16);
        }
        throw new TimeoutException("No complete quote / company pair");
    }
}
