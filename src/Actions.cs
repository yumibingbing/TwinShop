using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;

namespace TwinShop
{
    internal sealed partial class ShopPane
    {
        internal readonly Store Market;
        internal event Action<ShopPane,bool> PhoneAction;
        internal event Action<ShopPane> PageChanged;
        private readonly List<CoreWebView2Frame> frames=new List<CoreWebView2Frame>();
        internal static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
        private static string Script(string file)
        {
            using(var r=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("TwinShop."+file)))
                return r.ReadToEnd();
        }
        private static readonly string Sms=Script("sms.js"), Quote=Script("quote.js"), CardsScript=Script("cards.js");
        internal async Task<Observation[]> Cards(bool automatic=false,bool onlyOffers=false)
        {
            Uri page;
            if(!Uri.TryCreate(CurrentAddress,UriKind.Absolute,out page)||Store.For(page)!=Market||page.Scheme!="https")return new Observation[0];
            string script=onlyOffers?CardsScript+"(null,true)":CardsScript+"()";
            var cards=Json.Deserialize<Observation[]>(await Browser.CoreWebView2.ExecuteScriptAsync(script))??new Observation[0];
            return cards.Where(c=>(Market.AllowsPhoto(c.image)||(automatic&&Market.Index==2&&Market.IsSearch(page)))&&!String.IsNullOrWhiteSpace(c.title)).ToArray();
        }
        private Uri openingCardFrom;
        private bool SameCardSearch(string address){
            Uri current;
            if(openingCardFrom==null||!Uri.TryCreate(address,UriKind.Absolute,out current)||
                current.GetLeftPart(UriPartial.Path)!=openingCardFrom.GetLeftPart(UriPartial.Path)||current.Fragment!=openingCardFrom.Fragment)return false;
            return CardSearchParameters(openingCardFrom).SequenceEqual(CardSearchParameters(current),StringComparer.Ordinal);
        }
        private static IEnumerable<string> CardSearchParameters(Uri page){
            return page.Query.TrimStart('?').Split(new[]{'&'},StringSplitOptions.RemoveEmptyEntries)
                .Where(q=>!System.Text.RegularExpressions.Regex.IsMatch(q,@"^(?:page_id|list_id|flip|is_back|item_index|is_back_cached|sp)="))
                .Select(q=>Uri.UnescapeDataString(q.Replace("+"," ")))
                .OrderBy(q=>q,StringComparer.Ordinal);
        }
        internal async Task<bool> OpenResultCard(Observation card,int queryVersion=-1,Func<bool> currentQuery=null){
            Uri page;
            if(Market.Index!=2||!String.IsNullOrEmpty(card.url)||!Uri.TryCreate(CurrentAddress,UriKind.Absolute,out page)||!Market.IsSearch(page))return false;
            var core=Browser.CoreWebView2;
            if(queryVersion<0)return "true"==await core.ExecuteScriptAsync(CardsScript+"("+Json.Serialize(new{card.title,card.image})+")");
            if(QueryVersion!=queryVersion)return false;
            int command=navigationCommand;
            string ticket=Guid.NewGuid().ToString("N"),literal=Json.Serialize(ticket);
            string readTransit="(()=>{try{let x=JSON.parse(sessionStorage.getItem('twinShop.cardTransit'));"+
                "if(!window.__twinShopManualInput&&x?.ticket==="+literal+"){sessionStorage.removeItem('twinShop.cardTransit');return x.url}}catch{}return ''})()";
            Func<bool> active=()=>!IsDisposed&&navigationCommand==command&&(currentQuery==null||currentQuery());
            openingCardFrom=page;
            try{
                string raw=await core.ExecuteScriptAsync(CardsScript+"("+Json.Serialize(new{card.title,card.image,capture=ticket})+")");
                if(raw=="false")return false;
                for(int attempt=0;attempt<48 && active();attempt++){
                    string where=CurrentAddress;ulong document=DocumentId;
                    if(DocumentReady&&Store.IsPddChallenge(where))return false;
                    if(DocumentReady&&Store.DetailAddress(Market,where)!=null){
                        string expected=Json.Deserialize<string>(await core.ExecuteScriptAsync(readTransit));
                        if(!active()||!DocumentReady||DocumentId!=document||CurrentAddress!=where||String.IsNullOrEmpty(expected)||
                            !Store.SameDetail(Market,expected,where))return false;
                        UseCurrentDocument(queryVersion);
                        if(PageChanged!=null)PageChanged(this);
                        return true;
                    }
                    if(DocumentReady&&SameCardSearch(where)){
                        raw=await core.ExecuteScriptAsync("window.__twinShopManualInput?false:(window.__twinShopCardTarget?.ticket==="+literal+"?window.__twinShopCardTarget.url:'')");
                        if(raw=="false")return false;
                        string link=Json.Deserialize<string>(raw);
                        string detail=String.IsNullOrEmpty(link)?null:Store.DetailAddress(Market,link);
                        if(detail!=null&&active()&&DocumentReady&&DocumentId==document&&SameCardSearch(CurrentAddress)){
                            Open(detail,queryVersion);return true;
                        }
                    }
                    await Task.Delay(240);
                }
                return false;
            }finally{if(Object.ReferenceEquals(openingCardFrom,page))openingCardFrom=null;}
        }
        private void TrackFrames(CoreWebView2 core)
        {
            core.FrameCreated+=delegate(object s,CoreWebView2FrameCreatedEventArgs e){RegisterFrame(e.Frame);};
        }
        private void RegisterFrame(CoreWebView2Frame frame)
        {
            frames.Add(frame);
            frame.Destroyed+=delegate {frames.Remove(frame);};
            frame.FrameCreated+=delegate(object s,CoreWebView2FrameCreatedEventArgs e){RegisterFrame(e.Frame);};
        }
        internal async Task<string> UsePhone(string number,bool send)
        {
            if(Market==null || !Phones.Valid(number) || String.IsNullOrEmpty(number)) return "missing";
            var core=Browser.CoreWebView2;
            if(core==null || stopped) return "unavailable";
            Uri outer;
            if(!Uri.TryCreate(core.Source,UriKind.Absolute,out outer) || outer.Scheme!="https" ||
                (Store.For(outer)!=Market && !(Market.Index==3 && outer.IdnHost=="login.taobao.com"))) return "unavailable";
            string last="unavailable";
            string probe=Sms+"("+Json.Serialize(new{store=Market.Index,probe=true})+")";
            for(int attempt=0;attempt<5;attempt++){
                bool switched=false;
                string fill=Sms+"("+Json.Serialize(new{store=Market.Index,phone=number,send=false,switchMode=true})+")";
                var toTry=new List<Func<string,Task<string>>>{core.ExecuteScriptAsync};
                toTry.AddRange(frames.ToArray().Select<CoreWebView2Frame,Func<string,Task<string>>>(frame=>frame.ExecuteScriptAsync));
                foreach(var run in toTry) {
                    string answer;
                    try {
                        if(Json.Deserialize<string>(await run(probe))!="trusted")continue;
                        answer=Json.Deserialize<string>(await run(fill));
                        if(answer=="filled" && send) {
                            await Task.Delay(220);
                            if(Json.Deserialize<string>(await run(probe))!="trusted")return "unavailable";
                            string click=Sms+"("+Json.Serialize(new{store=Market.Index,phone=number,send=true,switchMode=false})+")";
                            try{return Json.Deserialize<string>(await run(click))??"uncertain";}
                            catch(System.Runtime.InteropServices.COMException){return "uncertain";}
                            catch(InvalidOperationException){return "uncertain";}
                        }
                    }
                    catch(System.Runtime.InteropServices.COMException) {continue;}
                    catch(InvalidOperationException) {continue;}
                    if(answer=="clicked" || answer=="filled" || answer=="noButton") return answer;
                    if(answer=="noPhone") last=answer;
                    if(answer=="modeChanged") {switched=true;break;}
                }
                if(!switched)break;
                await Task.Delay(350);
            }
            return last;
        }
        internal async Task<string> LoginLoadFailure(){
            var error=NavigationFailure;
            if(error==null || Browser.CoreWebView2==null)return error;
            const string script=@"(()=>{if(location.protocol!=='chrome-error:')return '';return (document.body?.innerText||'').match(/\bERR_[A-Z_]+\b/)?.[0]||''})()";
            try{
                string detail=Json.Deserialize<string>(await Browser.CoreWebView2.ExecuteScriptAsync(script));
                return NavigationFailure==null?null:String.IsNullOrEmpty(detail)?error:detail;
            }catch(System.Runtime.InteropServices.COMException){return error;}
            catch(InvalidOperationException){return error;}
        }
        internal async Task<string> AccountCenterState(){
            Uri page;
            if(Market==null||!Uri.TryCreate(CurrentAddress,UriKind.Absolute,out page)||page.Scheme!="https"||!page.IsDefaultPort)return null;
            bool taobao=Market.Index==1 && page.IdnHost=="i.taobao.com" &&
                (page.AbsolutePath=="/my_itaobao"||page.AbsolutePath=="/my_taobao.htm");
            bool alibaba=Market.Index==3 && page.IdnHost=="work.1688.com" && page.AbsolutePath=="/";
            if(!taobao&&!alibaba)return null;
            const string script=@"(()=>{if(location.origin+location.pathname!==EXPECTED||!document.body)return null;
                const text=document.body.innerText||'';
                if(!text.trim())return null;
                return /安全退出|退出登录|退出账号/.test(text)?'signedIn':'accountPage';})()";
            string state=Json.Deserialize<string>(await Browser.CoreWebView2.ExecuteScriptAsync(
                script.Replace("EXPECTED",Json.Serialize(page.GetLeftPart(UriPartial.Path)))));
            return state=="signedIn"?"已登录，账号中心提供退出入口":state=="accountPage"?"已进入账号中心，请核对登录状态":null;
        }
        internal async Task<string> ApplyLoginCode(string number,string code){
            if(Market==null||Browser.CoreWebView2==null||!Phones.Valid(number)||
                !System.Text.RegularExpressions.Regex.IsMatch(code??"",@"^[0-9]{4,8}$"))return "unavailable";
            var core=Browser.CoreWebView2;Uri outer;
            if(!Uri.TryCreate(core.Source,UriKind.Absolute,out outer)||outer.Scheme!="https"||
                (Store.For(outer)!=Market&&!(Market.Index==3&&outer.IdnHost=="login.taobao.com")))return "unavailable";
            var readers=new List<Func<string,Task<string>>>{core.ExecuteScriptAsync};
            readers.AddRange(frames.ToArray().Select<CoreWebView2Frame,Func<string,Task<string>>>(frame=>frame.ExecuteScriptAsync));
            foreach(var run in readers){
                string probe=Sms+"("+Json.Serialize(new{store=Market.Index,probe=true})+")";
                try{if(Json.Deserialize<string>(await run(probe))!="trusted")continue;}
                catch(System.Runtime.InteropServices.COMException){continue;}catch(InvalidOperationException){continue;}
                var result=Json.Deserialize<string>(await run(Sms+"("+Json.Serialize(new{store=Market.Index,phone=number,code=code})+")"));
                if(result=="submitted"||result=="codeFilled"||result=="badLength")return result;
            }
            return "noMatchingForm";
        }
        internal async Task<string> SmsFeedback(){
            if(Market==null||Browser.CoreWebView2==null)return "none";
            var core=Browser.CoreWebView2;Uri outer;
            if(!Uri.TryCreate(core.Source,UriKind.Absolute,out outer)||outer.Scheme!="https"||
                (Store.For(outer)!=Market&&!(Market.Index==3&&outer.IdnHost=="login.taobao.com")))return "none";
            var readers=new List<Func<string,Task<string>>>{core.ExecuteScriptAsync};
            readers.AddRange(frames.ToArray().Select<CoreWebView2Frame,Func<string,Task<string>>>(frame=>frame.ExecuteScriptAsync));
            string script=Sms+"("+Json.Serialize(new{store=Market.Index,inspect=true})+")";
            foreach(var read in readers){
                try{var state=Json.Deserialize<string>(await read(script));
                    if(state=="challenge"||state=="countdown"||state=="agreement"||state=="limited")return state;
                }catch(System.Runtime.InteropServices.COMException){}catch(InvalidOperationException){}
            }
            return "none";
        }
        internal sealed class PriceHint {
            public string low {get;set;}
            public string high {get;set;}
            public string kind {get;set;}
            public string minimum {get;set;}
        }
        internal sealed class Observation { public PriceHint hint {get;set;} public string status {get;set;} public string amount {get;set;} public int minimum {get;set;} public string title {get;set;} public string variant {get;set;} public string skuProof {get;set;} public string url {get;set;} public string image {get;set;} public Identity identity {get;set;} public SellerDetails seller {get;set;} public Observation[] candidates {get;set;} public string cardSummary {get;set;} public string pageType {get;set;} public string excerpt {get;set;} internal string navigationUrl; }
        internal async Task<Observation> ReadSeller(string page,ulong document){
            if(IsDisposed||stopped||environment==null||Browser.CoreWebView2==null||!DocumentReady||DocumentId!=document||CurrentAddress!=page)return null;
            var job=Browser.CoreWebView2.ExecuteScriptAsync("window.__twinShopManualInput ? null : "+Quote+"("+Json.Serialize(new{store=Market.Index,sellerOnly=true})+")");
            if(await Task.WhenAny(job,Task.Delay(1500))!=job||!DocumentReady||DocumentId!=document||CurrentAddress!=page)return null;
            return Json.Deserialize<Observation>(await job);
        }
        internal static string CardKey(Observation c,string link){return String.IsNullOrEmpty(link)?((c.title??"")+"\n"+(c.image??"")):link;}
        internal async Task<Observation> Observe(string terms,Identity reference=null,string spec="",string selectedLink=null,HashSet<string> excluded=null,HashSet<string> tried=null,bool queryRead=false)
        {
            var core=Browser.CoreWebView2;
            Uri u;
            if(core==null || stopped || !Uri.TryCreate(core.Source,UriKind.Absolute,out u)) return new Observation{status="等待网页"};
            if(Store.For(u)!=Market) return new Observation{status=Market.Index==3&&u.IdnHost=="login.taobao.com"?"待登录":"请检查平台网页"};
            if(NavigationFailure=="HTTP 403"||NavigationFailure=="HTTP 429")return new Observation{status="需平台验证"};
            int count=Identity.OrderCount(spec);
            var color=Market.Index==2?Identity.WantedColour(reference,terms,spec):"";
            string js=Quote+"("+Json.Serialize(new{store=Market.Index,terms=terms,spec=spec,quantity=count,detail=Store.IsProduct(u),
                probeSku=Market.Index==2&&tried!=null&&(tried.Count>0||selectedLink!=null),color=color})+")";
            if(queryRead)js="window.__twinShopManualInput ? ({status:'浏览中'}) : "+js;
            var seen=Json.Deserialize<Observation>(await core.ExecuteScriptAsync(js)) ?? new Observation{status="等待网页"};
            string variant=seen.variant;
            if(Market.Index==2&&!String.IsNullOrEmpty(variant))
                variant=Identity.PddEdgeEvidence(variant,color);
            if(!String.IsNullOrEmpty(terms)&&!String.IsNullOrEmpty(variant)&&!Identity.VariantAgrees(reference,terms,spec,variant)){
                seen.amount=null;seen.status="已选商品 · 详情规格不符";
            }
            if(!Market.IsSearch(u)||String.IsNullOrWhiteSpace(terms))return seen;
            if(seen.candidates==null && seen.status!="待选择同款" && !(Market.Index==2&&seen.status=="等待页面加载"))return seen;
            var rows=(seen.candidates??new Observation[0]).ToList();
            // PDD search cards are often linkless; quote.js may return a few weak anchors first.
            // Always merge image-card scrape so provisional same-model cards can still open for color checks.
            if(Market.Index==2){
                foreach(var card in await Cards(true)){
                    string key=CardKey(card,Store.DetailAddress(Market,card.url));
                    if(rows.Any(c=>CardKey(c,Store.DetailAddress(Market,c.url))==key))continue;
                    rows.Add(card);
                }
            }
            var scored=rows.Where(c=>!String.IsNullOrWhiteSpace(c.title)).Select(c=>new{card=c,link=Store.DetailAddress(Market,c.url),
                    score=Identity.AutoScore(reference,terms,spec,c.identity,c.title,Market.Index==2)}).ToArray();
            string summary=Market.Index!=2?null:"读取 "+scored.Length+" 张商品卡"+(scored.Length==0?"":"。"+
                String.Join("；",scored.Take(3).Select(x=>x.card.title.Substring(0,Math.Min(x.card.title.Length,36))+"（"+x.score+" 分）")));
            var best=scored.Where(x=>x.card.minimum<=count&&x.score>0&&(x.link!=null||(Market.Index==2&&String.IsNullOrEmpty(x.card.url)))&&
                    (excluded==null||!excluded.Contains(x.link??x.card.image))&&(tried==null||!tried.Contains(CardKey(x.card,x.link)))&&
                    (selectedLink==null||Store.SameDetail(Market,selectedLink,x.link)))
                .OrderByDescending(x=>x.score).ThenByDescending(x=>x.link!=null)
                .ThenByDescending(x=>!String.IsNullOrEmpty(x.card.amount)).FirstOrDefault();
            if(best==null)return new Observation{status="尚无明确同款",cardSummary=summary};
            Uri navigation;
            if(Market.Index==2&&best.link!=null&&Store.TryLink(best.card.url,out navigation)&&Store.For(navigation)==Market)
                best.card.navigationUrl=navigation.AbsoluteUri;
            best.card.url=best.link;
            best.card.cardSummary=summary;
            best.card.status=Market.Index==2?"待核候选":"搜索参考";
            if(Market.Index==2)best.card.amount=null;
            return best.card;
        }
    }
}
