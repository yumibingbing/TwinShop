using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml.Linq;

namespace TwinShop
{
    internal sealed class SmsLoginWindow : Form
    {
        private readonly string root;
        private readonly Phones phones;
        private readonly ShopPane[] panes=new ShopPane[8];
        private readonly string[] states=new string[8];
        private readonly bool[] busy=new bool[8],attempted=new bool[8],request=new bool[8];
        private readonly Label[] labels=new Label[8];
        private readonly TextBox[] codes=new TextBox[8];
        private readonly DateTimeOffset?[] opened=new DateTimeOffset?[8],sent=new DateTimeOffset?[8];
        private readonly Label entryNote=Ui.Label("",Ui.Muted);
        private readonly Panel browserHost=new Panel();
        private bool closing;
        private static readonly string[] keys={"jdA","jdB","tbA","tbB","pddA","pddB","1688A","1688B"};
        internal SmsLoginWindow(string folder,Routes routes,string[] args){
            root=folder;phones=Phones.Load(root);
            Text="同屏比价 · 四站双账号集中登录";Icon=BoardStyle.AppIcon;Font=Ui.Body;MinimumSize=new Size(1080,680);Size=new Size(1350,820);
            StartPosition=FormStartPosition.CenterScreen;
            string select=args.FirstOrDefault(x=>x.StartsWith("--request=",StringComparison.Ordinal))??"";
            var requested=select.Length==0?new string[0]:select.Substring(10).Split(',');
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(12),RowCount=3,ColumnCount=2};
            Ui.Fixed(layout,460);Ui.Flex(layout);layout.RowStyles.Add(new RowStyle(SizeType.Absolute,44));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,42));Controls.Add(layout);
            var heading=Ui.Label("四平台短信登录　·　账号 A / B 并行",Ui.Ink);heading.Font=new Font(Ui.Body,FontStyle.Bold);
            layout.Controls.Add(heading,0,0);layout.Controls.Add(Ui.Label("A  "+Routes.Label(routes.A)+"     B  "+Routes.Label(routes.B),Ui.Muted),1,0);
            var table=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=11,Padding=new Padding(0,0,10,0)};
            Ui.Fixed(table,96);Ui.Flex(table);Ui.Fixed(table,85);
            table.RowStyles.Add(new RowStyle(SizeType.Absolute,28));
            for(int i=0;i<8;i++)table.RowStyles.Add(new RowStyle(SizeType.Absolute,41));
            table.RowStyles.Add(new RowStyle(SizeType.Absolute,48));table.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            table.Controls.Add(Ui.Label("官方页面",Ui.Muted),0,0);table.Controls.Add(Ui.Label("请求状态",Ui.Muted),1,0);
            table.Controls.Add(Ui.Label("验证码",Ui.Muted),2,0);layout.Controls.Add(table,0,1);
            browserHost.Dock=DockStyle.Fill;layout.Controls.Add(browserHost,1,1);
            for(int i=0;i<8;i++){
                int slot=i;var market=Store.All[i/2];int acct=i%2;
                request[i]=requested.Contains(keys[i])||requested.Contains("all");
                states[i]="准备中";labels[i]=Ui.Label(states[i],Ui.Ink);
                table.Controls.Add(Ui.Button(market.Name+" "+(acct==0?"A":"B"),90,delegate{SelectPane(slot);}),0,i+1);
                table.Controls.Add(labels[i],1,i+1);
                codes[i]=new TextBox{MaxLength=8,UseSystemPasswordChar=true,Anchor=AnchorStyles.Left|AnchorStyles.Right,AccessibleName=market.Name+(acct==0?" A":" B")+" 验证码"};
                table.Controls.Add(codes[i],2,i+1);
                var pane=new ShopPane(acct==0?"A":"B",root,acct==0?routes.A:routes.B,market);panes[i]=pane;
                browserHost.Controls.Add(pane);
                pane.PhoneAction+=async delegate(ShopPane unused,bool send){await Act(slot,send,false);};
                pane.Open(market.Login);
            }
            SelectPane(0);
            var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,Margin=Padding.Empty};
            actions.Controls.Add(Ui.Button("粘贴整组验证码",138,delegate{PasteCodes();}));
            actions.Controls.Add(Ui.Button("填写并登录",130,async delegate{await Task.WhenAll(Enumerable.Range(0,8).Select(Apply));}));
            table.Controls.Add(actions,0,9);table.SetColumnSpan(actions,3);
            entryNote.Text="可逐格填写，或按上面的顺序粘贴 8 项。空缺用 - 占位。";
            entryNote.TextAlign=ContentAlignment.TopLeft;table.Controls.Add(entryNote,0,10);table.SetColumnSpan(entryNote,3);
            var all=Ui.Button("同时请求 A、B 的四站短信",285,async delegate{
                for(int i=0;i<8;i++)request[i]=true;
                await Task.WhenAll(Enumerable.Range(0,8).Select(i=>Act(i,true,false)));});
            layout.Controls.Add(all,0,2);
            layout.Controls.Add(Ui.Label("点平台名称可处理该路的官方验证。",Ui.Muted),1,2);
            FormClosing+=delegate{closing=true;};
            Shown+=async delegate{await Task.WhenAll(Enumerable.Range(0,8).Select(i=>Act(i,request[i],true)));};
        }
        private void SelectPane(int slot){
            // Keep each Chromium viewport laid out while its platform renders the login form.
            panes[slot].BringToFront();
        }
        internal static string[] ParseCodes(string raw){
            var cells=Regex.Split((raw??"").Trim(),@"[\s,，/]+");
            if(cells.Length!=8||cells.Any(v=>!Regex.IsMatch(v,@"^(?:[0-9]{4,8}|-|—)$")))return null;
            return cells.Select(v=>v=="-"||v=="—"?"":v).ToArray();
        }
        private void PasteCodes(){
            string[] values;
            try{values=ParseCodes(Clipboard.GetText());}catch(System.Runtime.InteropServices.ExternalException){entryNote.Text="暂时无法读取剪贴板。";return;}
            if(values==null){entryNote.Text="请粘贴 8 项，用空格或换行分开。未收到的用 - 占位。";return;}
            for(int i=0;i<8;i++)codes[i].Text=values[i];
            entryNote.Text="已按行填入，可核对后点击“填写并登录”。";
        }
        private readonly bool[] submitting=new bool[8],applied=new bool[8];
        private async Task Apply(int i){
            string code=codes[i].Text;
            if(code==""||closing||submitting[i])return;
            if(!Regex.IsMatch(code,@"^[0-9]{4,8}$")){Status(i,"请检查验证码格式");return;}
            submitting[i]=true;
            try{
                var pane=panes[i];string feedback=await pane.SmsFeedback();
                if(feedback=="challenge"||feedback=="agreement"){Feedback(i,feedback);return;}
                string result=await pane.ApplyLoginCode(i%2==0?phones.A:phones.B,code);
                if(closing)return;
                if(result=="submitted"||result=="codeFilled"){codes[i].Clear();applied[i]=true;}
                Status(i,result=="submitted"?"已提交登录，结果见平台页":result=="codeFilled"?"已填验证码，请在平台官网确认":result=="badLength"?"请核对验证码长度":"请检查对应页面的手机号和验证码框");
            }catch(Exception){if(!closing)Status(i,"提交结果未确认，请查看平台页");}
            finally{submitting[i]=false;}
        }
        private void Status(int i,string state){
            if(closing)return;states[i]=state;labels[i].Text=state;panes[i].Status(state);
            try{Comparison.Write(Path.Combine(root,"sms-session.xml"),new XElement("sms",new XAttribute("updated",DateTimeOffset.Now.ToString("o")),
                Enumerable.Range(0,8).Select(k=>new XElement("session",new XAttribute("key",keys[k]),new XAttribute("attempted",attempted[k]),
                    opened[k].HasValue?new XAttribute("started",opened[k].Value.ToString("o")):null,
                    sent[k].HasValue?new XAttribute("requested",sent[k].Value.ToString("o")):null,states[k]))));}
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        private bool Feedback(int i,string feedback){
            switch(feedback){
                case "countdown":attempted[i]=true;Status(i,"页面已显示发送提示或倒计时");return true;
                case "challenge":Status(i,"平台要求手动验证");return true;
                case "agreement":Status(i,"请在平台页核对协议");return true;
                case "limited":Status(i,"平台提示失败或操作频繁");return true;
                default:return false;
            }
        }
        private async Task<bool> PreparePhone(int i,string phone){
            ShopPane pane=panes[i];
            var timer=System.Diagnostics.Stopwatch.StartNew();
            int reloads=0;string result="unavailable",lastError=null;
            while(!closing && timer.Elapsed.TotalSeconds<85){
                lastError=await pane.LoginLoadFailure();
                if(lastError!=null){
                    bool transient=Regex.IsMatch(lastError,@"^(ERR_(PROXY_CONNECTION_FAILED|TUNNEL_CONNECTION_FAILED|CONNECTION_(RESET|CLOSED|TIMED_OUT|REFUSED)|TIMED_OUT|NAME_NOT_RESOLVED)|CannotConnect|Timeout|ConnectionAborted|ConnectionReset|Disconnected|HostNameNotResolved)$");
                    if(!transient||reloads>=2||attempted[i])break;
                    reloads++;
                    Status(i,"登录页连接失败，重试打开 "+reloads+"/2");
                    await Task.Delay(1000*reloads);
                    if(closing)return false;
                    pane.Open(pane.Market.Login);
                }else if(pane.DocumentReady){
                    if(Feedback(i,await pane.SmsFeedback()))return false;
                    var center=await pane.AccountCenterState();
                    if(center!=null){Status(i,center);return false;}
                    result=await pane.UsePhone(phone,false);
                    if(result=="filled")return true;
                }
                await Task.Delay(500);
            }
            if(!closing)Status(i,lastError!=null?"登录页连接失败 · "+lastError:
                !pane.DocumentReady?"登录页加载超时":result=="noPhone"?"登录页已打开，未出现短信框":"当前页面未提供可识别的官方短信表单");
            return false;
        }
        private async Task Act(int i,bool send,bool initialize){
            if(busy[i]||closing)return;busy[i]=true;
            try{
                var pane=panes[i];string phone=i%2==0?phones.A:phones.B;
                if(initialize){opened[i]=DateTimeOffset.Now;Status(i,"正在打开登录页");var handle=pane.Browser.Handle;await pane.Initialize();}
                if(closing)return;
                if(String.IsNullOrEmpty(phone)||!Phones.Valid(phone)){Status(i,"请先在主窗口设置手机号");return;}
                if(await AlreadyHandled(i,pane,send))return;
                if(!await PreparePhone(i,phone)||closing)return;
                Status(i,"已自动填写手机号");if(!send&&!(initialize&&request[i]))return;
                if(i%2==1&&phones.A==phones.B){Status(i,"同号已填，请用 A 收码");return;}
                if(await AlreadyHandled(i,pane,true))return;
                attempted[i]=true;Status(i,"正在请求验证码");
                string result=await pane.UsePhone(phone,true);
                if(closing)return;
                if(result!="clicked"&&result!="uncertain"){
                    attempted[i]=false;Status(i,result=="noButton"?"已填号码，未找到发送按钮":"页面已变化，请检查登录框");return;
                }
                if(result=="clicked")sent[i]=DateTimeOffset.Now;
                Status(i,result=="clicked"?"已点击发送，等待平台反馈":"发送结果待核对");
                for(int n=0;n<24;n++){await Task.Delay(450);if(closing||applied[i]||Feedback(i,await pane.SmsFeedback()))return;}
                Status(i,result=="clicked"?"已点击发送，平台尚未确认":"发送结果待核对");
            }catch(Exception){if(!closing)Status(i,attempted[i]?"请求状态未确认，请检查网页":"登录页加载失败，请检查网页");}
            finally{busy[i]=false;}
        }
        private async Task<bool> AlreadyHandled(int i,ShopPane pane,bool send){
            if(Feedback(i,await pane.SmsFeedback()))return true;
            if(send&&attempted[i]){Status(i,"本次已请求，请查看平台反馈");return true;}
            return false;
        }
    }
}
