using System;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Web.WebView2.Core;

namespace TwinShop
{
    // Independent from both shopping accounts. Only reads a profile on explicit request.
    internal sealed partial class RegistryDialog : Form
    {
        internal FactoryProfile Result;
        private readonly WebView2 view=new WebView2{Dock=DockStyle.Fill};
        private readonly Label note=Ui.Label("",Ui.Muted);
        private readonly Button read;
        private readonly string company;
        private readonly bool batch;
        private int navigation;
        internal static string SearchAddress(string name){
            return "https://www.tianyancha.com/search?key="+Uri.EscapeDataString(name);
        }
        static partial void ConfigureRegistryCheck(CoreWebView2 core);
        internal static void Protect(CoreWebView2 core){
            ConfigureRegistryCheck(core);
            core.Settings.AreDevToolsEnabled=false;core.Settings.AreDefaultContextMenusEnabled=false;
            core.Settings.AreHostObjectsAllowed=false;core.LaunchingExternalUriScheme+=(s,e)=>e.Cancel=true;
            core.Settings.IsPasswordAutosaveEnabled=false;core.Settings.IsGeneralAutofillEnabled=false;core.Settings.IsWebMessageEnabled=false;
            core.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
            core.DownloadStarting+=(s,e)=>e.Cancel=true;
        }
        private static bool Allowed(string address){
            Uri u;
            return Uri.TryCreate(address,UriKind.Absolute,out u)&&u.Scheme=="https"&&u.UserInfo==""&&u.IsDefaultPort&&
                Regex.IsMatch(u.IdnHost,@"^(?:(?:[a-z0-9-]+\.)*gsxt\.gov\.cn|(?:www|m)\.qcc\.com|www\.tianyancha\.com|aiqicha\.baidu\.com)$");
        }
        internal RegistryDialog(string root,string name,bool continueBatch=false){
            company=name;batch=continueBatch;
            Text="核对企业公示信息  ·  "+name;Font=Ui.Body;BackColor=Color.White;AutoScaleMode=AutoScaleMode.Dpi;
            StartPosition=FormStartPosition.CenterParent;ShowInTaskbar=false;Size=new Size(1080,740);MinimumSize=new Size(820,500);
            var panel=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(9),RowCount=3,ColumnCount=1};
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute,42));panel.RowStyles.Add(new RowStyle(SizeType.Absolute,36));panel.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            var bar=Ui.Row();foreach(int w in new[]{138,81,81,81,75,99})Ui.Fixed(bar,w);Ui.Flex(bar);Ui.Fixed(bar,139);
            string q=Uri.EscapeDataString(name);
            string[] links={"https://www.gsxt.gov.cn/index.html","https://www.qcc.com/web/search?key="+q,
                SearchAddress(name),"https://aiqicha.baidu.com/s?q="+q};
            string[] sites={"国家企业公示系统","企查查","天眼查","爱企查"};
            for(int i=0;i<4;i++){
                int index=i;
                var site=Ui.Button(sites[i],i==0?132:76,delegate{view.Source=new Uri(links[index]);});
                site.Enabled=!batch||index==2;
                bar.Controls.Add(site,i,0);
            }
            bar.Controls.Add(Ui.Button("返回",69,delegate{if(view.CanGoBack)view.GoBack();}),4,0);
            bar.Controls.Add(Ui.Button("复制全称",92,delegate{
                try{Clipboard.SetText(company);note.Text="已复制 "+company+"，请在公示系统查询。";}
                catch(System.Runtime.InteropServices.ExternalException){note.Text="剪贴板正忙，请稍后再试。";}
            }),5,0);
            read=Ui.Button(batch?"读取并补查其余":"读取网页资料",134,async delegate{await ReadProfile();});Ui.Active(read,true);bar.Controls.Add(read,7,0);
            panel.Controls.Add(bar,0,0);panel.Controls.Add(note,0,1);panel.Controls.Add(view,0,2);Controls.Add(panel);
            view.CreationProperties=new CoreWebView2CreationProperties{UserDataFolder=Path.Combine(root,"company-browser"),IsInPrivateModeEnabled=true};
            bar.Enabled=false;
            Shown+=async delegate{
                try{
                    await view.EnsureCoreWebView2Async();
                    if(IsDisposed)return;
                    var core=view.CoreWebView2;Protect(core);
                    core.NewWindowRequested+=(s,e)=>{e.Handled=true;if(Allowed(e.Uri))core.Navigate(e.Uri);};
                    core.NavigationStarting+=(s,e)=>{
                        navigation++;e.Cancel=!Allowed(e.Uri);read.Enabled=false;
                        note.Text=e.Cancel?"已停止跳转到不支持的查询网站。":batch?
                            "请在天眼查完成验证，打开「"+name+"」详情。读取成功后，软件会继续核对表中其余缺失的企业。":
                            "请查询「"+name+"」，打开同名详情和股东表。如需验证请在站点内操作。";
                    };
                    core.NavigationCompleted+=(s,e)=>{
                        read.Enabled=e.IsSuccess;
                        if(!e.IsSuccess)note.Text="页面未打开，可选择其他公开站点或返回粘贴资料。";
                    };
                    bar.Enabled=true;core.Navigate(links[batch?2:0]);
                }catch(Exception){if(!IsDisposed)note.Text="无法打开企业查询窗口，可返回粘贴公示资料。";}
            };
        }

        // Reconstruct just visible text and table boundaries, without links, scripts, forms or cookies.
        internal const string VisibleHtml=@"(()=>{
          const out=document.createElement('main');
          const title=document.createElement('title');title.textContent=document.title;out.append(title);
          // A profile contains unrelated companies in the investment, activity and change tables.
          // Only read the current registration table and a direct shareholder table on this site.
          if(location.hostname==='www.tianyancha.com'&&/^\/company\/\d+/.test(location.pathname)){
            const visible=e=>e.getClientRects().length&&getComputedStyle(e).visibility!=='hidden'&&getComputedStyle(e).opacity!=='0';
            const tables=[...document.querySelectorAll('table')].filter(visible);
            const rows=t=>[...t.rows].filter(visible).map(r=>[...r.cells].map(c=>visible(c)?c.innerText.trim():''));
            const reg=tables.filter(t=>/统一社会信用代码/.test(t.innerText)&&/登记状态|经营范围/.test(t.innerText));
            const name=document.title.split(/[_|｜]/)[0].trim();
            if(reg.length===1&&name&&(document.body.innerText.split(/\r?\n/).some(v=>v.trim()===name)||
              [...document.querySelectorAll('h1')].some(h=>visible(h)&&h.innerText.trim()===name))){
              const add=(tag,text,parent=out)=>{const el=document.createElement(tag);el.textContent=text;parent.append(el);return el};
              const table=data=>{const t=add('table','');for(const r of data){const tr=add('tr','',t);for(const c of r)add('td',c,tr)}};
              add('p','企业名称：'+name);
              for(const cells of rows(reg[0]))for(let i=0;i+1<cells.length;i+=2){
                const key=cells[i].replace(/\s/g,''),value=cells[i+1];
                if(!value)continue;
                if(/^(参保人数|社保人数)$/.test(key)){
                  const m=value.match(/^([\d,]+\s*人?|未公示|未披露|暂无|[-—]{1,3})\s*[(（]?\s*((?:19|20)\d{2})\s*年(?:度报告|报)\s*[)）]?$/);
                  if(m){table([['报告年度',key],[m[2],m[1].trim()]]);continue}
                }
                if(/^(统一社会信用代码|登记状态|经营状态|经营范围|参保人数|社保人数|营业收入|纳税总额|母公司|所属集团)$/.test(key))
                  add('p',key+'：'+value.replace(/\s+/g,' '));
              }
              for(const t of tables){
                if(!/股东名称|股东姓名/.test(t.innerText)||!/持股比例|认缴出资/.test(t.innerText)||/历史股东|变更前|变更后/.test(t.innerText))continue;
                const values=rows(t);if(!values.length)continue;
                const i=values[0].findIndex(s=>/^股东(名称|姓名)$/.test(s));
                if(i<0)continue;
                // Some cells show a surname avatar, the name, person tags and a company count.
                // Keep the visible name only. Never concatenate several different people.
                const cleanOwner=value=>value.replace(/\s+/g,' ').trim()
                  .replace(/^([\u3400-\u9fff])\s+(?=\1[\u3400-\u9fff]{1,4}(?:\s|$))/,'')
                  .replace(/(?:\s+(?:控股股东|大股东|实际控制人|最终受益人|受益所有人|关联企业\s*\d+\s*家?|\d{1,5}))+$/,'').trim()
                  .replace(/^([\u3400-\u9fff]{2,10})\s+(?=\1\S*(?:有限公司|有限责任公司)$)/,'');
                const tr=[...t.rows].filter(visible);
                for(let j=1;j<values.length;j++){
                  const cell=tr[j].cells[i];if(!cell||!values[j][i])continue;
                  const links=[...cell.querySelectorAll('a[href]')].filter(e=>visible(e)&&/^\/(?:human|company)\/[^/]+/.test(e.pathname));
                  const ids=new Set(links.map(e=>e.origin+e.pathname.replace(/\/$/,'')));
                  if(ids.size>1){values[j][i]='未披露';continue}
                  const names=[...new Set(links.map(e=>cleanOwner(e.innerText)).filter(v=>v.length>=2&&!/^\d+$/.test(v)))];
                  // A logo abbreviation and the legal name may link to the same company.
                  const full=names.filter(v=>/(?:有限公司|有限责任公司)$/.test(v));
                  const alias=full.length===1&&names.every(v=>full[0].startsWith(v));
                  values[j][i]=names.length<=1?names[0]||cleanOwner(values[j][i]):alias?full[0]:'未披露';
                }
                table(values);
              }
              return out.innerHTML;
            }
          }
          let count=0;
          function walk(n,d){
            if(++count>50000)throw Error('size');
            if(n.nodeType===3){d.append(document.createTextNode(n.nodeValue));return;}
            if(n.nodeType!==1||n.matches('script,style,noscript,template,nav,aside,footer,form,input,textarea,iframe,svg,[hidden],[aria-hidden=true]'))return;
            const cs=getComputedStyle(n);
            if(cs.display==='none'||cs.visibility==='hidden'||cs.opacity==='0')return;
            const role=n.getAttribute('role');
            const t=role==='table'||role==='grid'?'table':role==='row'?'tr':role==='columnheader'?'th':role==='cell'||role==='gridcell'?'td':n.localName;
            const dest=/^(table|tr|td|th|h[1-6]|div|p|dt|dd|li|section|br)$/.test(t)?document.createElement(t):d;
            if(d!==dest)d.append(dest);
            for(const child of n.childNodes)walk(child,dest);
          }
          walk(document.body,out);
          return out.innerHTML.length<=600000?out.innerHTML:null;
        })()";
        private async System.Threading.Tasks.Task ReadProfile(){
            int id=navigation;read.Enabled=false;
            try{
                var core=view.CoreWebView2;string address=core.Source;Uri u;
                if(!Uri.TryCreate(address,UriKind.Absolute,out u)||!SellerLookup.Registry(u)){
                    note.Text="请进入同名企业的工商详情页。如站点地址不支持，可返回粘贴公示表。";return;
                }
                if(batch&&u.IdnHost!="www.tianyancha.com"){note.Text="请在天眼查打开同名企业详情后继续。";return;}
                string html=ShopPane.Json.Deserialize<string>(await core.ExecuteScriptAsync(VisibleHtml));
                if(IsDisposed||navigation!=id||address!=core.Source)return;
                string error;
                var profile=SellerLookup.VisibleRegistry(address,html,company,out error);
                if(profile==null){note.Text=error;return;}
                if(!batch&&MessageBox.Show(this,company+"\n"+profile.EquityText+"\n将此页作为当前商品的评级依据？","核对企业信息",
                    MessageBoxButtons.OKCancel,MessageBoxIcon.Information)!=DialogResult.OK||navigation!=id)return;
                if(navigation!=id||core.Source!=address)return;
                Result=profile;DialogResult=DialogResult.OK;
            }catch(Exception){if(!IsDisposed)note.Text="页面无法读取，请展开企业信息或返回粘贴公示资料。";}
            finally{if(!IsDisposed&&navigation==id)read.Enabled=true;}
        }
    }

    // Runs in the application's UI context using the same private profile as the interactive reader.
    // The only two destinations are a company-name search and its single exact-name result.
    internal sealed class RegistrySearch
    {
        private readonly Control host;
        private readonly string folder;
        private readonly SemaphoreSlim serial=new SemaphoreSlim(1);
        private DateTime pauseUntil;
        internal RegistrySearch(Control host,string root){this.host=host;folder=Path.Combine(root,"company-browser");}
        // Only a user-opened, successfully read live profile on the same
        // service can end its pause. A name, pasted text or timer cannot.
        internal bool AcceptVerifiedPage(FactoryProfile profile,SellerDetails seller,DateTime opened){
            Uri page;
            if(profile==null||seller==null||profile.Company!=PublicCompany.Key(seller.PlatformCompany)||
                profile.Retrieved<opened||profile.Retrieved>DateTime.Now.AddMinutes(1)||profile.CodeMismatch(seller)||profile.Conflict||
                !Uri.TryCreate(profile.Source,UriKind.Absolute,out page)||page.IdnHost!="www.tianyancha.com"||
                !SellerLookup.Registry(page)||String.IsNullOrWhiteSpace(profile.Status))return false;
            pauseUntil=DateTime.MinValue;return true;
        }
        private PublicCompany Pause(string company){
            pauseUntil=DateTime.UtcNow.AddMinutes(5);
            return PublicCompany.Failed(company,"企业查询网站需要登录或验证，已暂停自动查询",RegistryDialog.SearchAddress(company));
        }
        private static bool SafePage(string address){
            Uri u;
            return Uri.TryCreate(address,UriKind.Absolute,out u)&&u.Scheme=="https"&&u.IsDefaultPort&&u.UserInfo==""&&u.IdnHost=="www.tianyancha.com";
        }
        // Share just one private view within one shortlist. No persistent
        // company index, parallel lookups or new session after a challenge.
        internal sealed class Round : IDisposable {
            internal WebView2 View;
            internal bool Restricted;
            public void Dispose(){if(View!=null&&!View.IsDisposed)View.Dispose();}
        }
        internal async Task<PublicCompany> Lookup(string company,CancellationToken cancel,Round round=null){
            await Task.Yield();
            await serial.WaitAsync(cancel);
            var session=round??new Round();
            try{
                cancel.ThrowIfCancellationRequested();
                if(host.IsDisposed||host.Disposing)return null;
                if(DateTime.UtcNow<pauseUntil)return PublicCompany.Failed(company,"企业查询网站正在等待验证");
                if(session.Restricted)return Pause(company);
                if(session.View==null){
                    var view=session.View=new WebView2{Visible=false,Size=new Size(1200,820),CreationProperties=new CoreWebView2CreationProperties{
                        UserDataFolder=folder,IsInPrivateModeEnabled=true}};
                    host.Controls.Add(view);
                    var handle=view.Handle;
                    var init=view.EnsureCoreWebView2Async();
                    if(await Task.WhenAny(init,Task.Delay(8000,cancel))!=init){session.Dispose();return null;}
                    await init;
                    if(view.IsDisposed)return null;
                    var engine=view.CoreWebView2;RegistryDialog.Protect(engine);
                    engine.NewWindowRequested+=(s,e)=>e.Handled=true;
                    engine.NavigationStarting+=(s,e)=>{
                        if(!SafePage(e.Uri)||Regex.IsMatch(new Uri(e.Uri).AbsolutePath,@"/(?:login|captcha|verify|verification|safe-check|risk)(?:[./_-]|$)",RegexOptions.IgnoreCase)){
                            session.Restricted=true;e.Cancel=true;
                        }
                    };
                    engine.NavigationCompleted+=(s,e)=>{
                        if(e.HttpStatusCode==401||e.HttpStatusCode==403||e.HttpStatusCode==429)session.Restricted=true;
                    };
                }
                var browser=session.View;
                if(!browser.IsDisposed&&browser.CoreWebView2!=null){
                    var core=browser.CoreWebView2;
                    string address=RegistryDialog.SearchAddress(company);
                    string lookup=@"(()=>{const name="+ShopPane.Json.Serialize(company)+@";
                      const matches=new Set([...document.links].filter(a=>a.getClientRects().length&&a.innerText.replace(/\s/g,'')===name.replace(/\s/g,'')&&
                        a.origin===location.origin&&/^\/company\/\d+\/?$/.test(a.pathname)).map(a=>a.origin+a.pathname));
                      return matches.size===1?[...matches][0]:'';})()";
                    for(int step=0;step<2;step++){
                        cancel.ThrowIfCancellationRequested();
                        if(session.Restricted)return Pause(company);
                        core.Navigate(address);
                        bool next=false;
                        for(int attempt=0;attempt<26;attempt++){
                            await Task.Delay(attempt<4?250:450,cancel);
                            if(browser.IsDisposed||host.IsDisposed)return null;
                            if(session.Restricted)return Pause(company);
                            if(!SafePage(core.Source))continue;
                            if(Regex.IsMatch(core.DocumentTitle??"","安全验证|登录验证|访问验证|人机验证|登录注册|请求异常|访问受限"))return Pause(company);
                            var uri=new Uri(core.Source);
                            if(step==0&&uri.AbsolutePath!="/search"||step==1&&uri.GetLeftPart(UriPartial.Path)!=address)continue;
                            var ready=await core.ExecuteScriptAsync(@"(()=>{const s=document.body?.innerText||'';
                               if(/请完成安全验证|请拖动滑块|访问过于频繁|登录后查看完整信息|验证后继续访问/.test(s.slice(0,600)))return -1;
                               if(document.readyState==='loading')return 0;
                               return s.includes('统一社会信用代码')&&s.includes('登记状态')?2:1})()");
                            if(ready=="-1")return Pause(company);
                            if(ready=="0"||ready=="null")continue;
                            if(step==0){
                                var url=ShopPane.Json.Deserialize<string>(await core.ExecuteScriptAsync(lookup));
                                Uri target;if(!SafePage(url)||!Uri.TryCreate(url,UriKind.Absolute,out target)||!SellerLookup.Registry(target))continue;
                                address=target.GetLeftPart(UriPartial.Path);next=true;break;
                            }
                            if(ready!="2"||attempt<5)continue;
                            string html=ShopPane.Json.Deserialize<string>(await core.ExecuteScriptAsync(RegistryDialog.VisibleHtml));
                            if(session.Restricted)return Pause(company);
                            if(String.IsNullOrWhiteSpace(html)||!SafePage(core.Source)||new Uri(core.Source).GetLeftPart(UriPartial.Path)!=address)continue;
                            var result=await Task.Run(()=>SellerLookup.ParsePublicCompany(html,address,company));
                            if(result!=null&&(result.Factory.Owners.Length!=0||attempt>=12))return result;
                            if(attempt>=12)return null;
                        }
                        if(!next)break;
                    }
                }
            }catch(OperationCanceledException){throw;}
            catch(Exception ex){System.Diagnostics.Trace.WriteLine("公开企业档案："+ex.GetType().Name);}
            finally{if(round==null)session.Dispose();serial.Release();}
            return null;
        }
    }
}
