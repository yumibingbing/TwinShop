using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace TwinShop
{
    internal sealed partial class SellerLookup
    {
        internal const string Found="已查", Missing="未查到", Login="需登录", Blocked="被拦截", Factory="更接近源头工厂", Trading="不像生产型", Unknown="不确定";
        private const string CompanyLabels="企业名称|公司名称|营业执照名称|营业执照登记名称|经营主体名称|经营主体|登记名称|注册名称|市场主体名称|商家主体名称";
        private static readonly Lazy<HttpClient> Client=new Lazy<HttpClient>(()=>new HttpClient(new HttpClientHandler{
            UseCookies=false,AllowAutoRedirect=false,AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate,
            SslProtocols=System.Security.Authentication.SslProtocols.Tls12
        }){Timeout=TimeSpan.FromSeconds(8),MaxResponseContentBufferSize=2*1024*1024});
        private static readonly TimeSpan Lifetime=TimeSpan.FromMinutes(5);
        private readonly HttpClient http;
        private readonly SemaphoreSlim serial=new SemaphoreSlim(1);
        private readonly Dictionary<string,Page> gates=new Dictionary<string,Page>();
        private readonly Dictionary<string,Tuple<DateTime,SellerDetails>> cache=new Dictionary<string,Tuple<DateTime,SellerDetails>>();
        private readonly Dictionary<string,Task<PublicCompany>> publicCompanies=new Dictionary<string,Task<PublicCompany>>(StringComparer.Ordinal);
        internal SellerLookup(HttpClient client=null){http=client;}
        private RegistrySearch rendered;
        internal void AttachRegistry(System.Windows.Forms.Control owner,string root){
            if(http==null)rendered=new RegistrySearch(owner,root);
        }

        private sealed class Page
        {
            internal string Html="",Status,Reason;
            internal DateTime At=DateTime.UtcNow;
            internal Uri Address;
        }
        private static bool Secure(Uri u){return u!=null&&u.Scheme==Uri.UriSchemeHttps&&u.IsDefaultPort&&u.UserInfo=="";}
        private static string Gate(Uri u,string[] lines){
            if(Regex.IsMatch(u.AbsolutePath,@"/(?:psnl_verification\.html|captcha|verification|verify|_____tmd_____|punish)(?:[/._-]|$)",RegexOptions.IgnoreCase)||
                lines.Take(8).Any(v=>Regex.IsMatch(v,@"^(?:访问受限|访问验证|安全验证|滑动验证|访问过于频繁|验证码拦截|请完成.{0,12}验证|Access Denied|Too Many Requests|Just a moment)(?:[！!。.…，,：:\s]|$)",RegexOptions.IgnoreCase)))return Blocked;
            if(Regex.IsMatch(u.IdnHost,@"^(?:login|passport|plogin)\.")||Regex.IsMatch(u.AbsolutePath,@"/(?:login|signin)(?:[/._-]|$)",RegexOptions.IgnoreCase)||
                lines.Take(8).Any(v=>Regex.IsMatch(v,@"^请(?:先)?登录(?:后查看|后访问|后继续|[！!。\s]|$)")))return Login;
            return null;
        }
        private async Task<Page> Read(Uri url,Func<Uri,bool> allowed,CancellationToken cancel=default(CancellationToken))
        {
            try{
                for(int i=0;i<3;i++){
                    if(!Secure(url))return new Page{Status=Missing,Reason="跳转不是允许的 HTTPS 地址"};
                    var gate=Gate(url,new string[0]);if(gate!=null)return new Page{Status=gate,Reason="入口跳转至登录或验证页"};
                    if(!allowed(url))return new Page{Status=Missing,Reason="跳转不在允许的公开站点"};
                    using(var response=await (http??Client.Value).GetAsync(url,cancel)){
                        int code=(int)response.StatusCode;
                        if(code>=300&&code<400&&response.Headers.Location!=null){url=new Uri(url,response.Headers.Location);continue;}
                        if(code==401||code==403||code==429)return new Page{Address=url,Status=code==401?Login:Blocked,Reason="HTTP "+code};
                        string html=await response.Content.ReadAsStringAsync();
                        gate=Gate(url,Lines(html));
                        if(gate!=null)return new Page{Address=url,Status=gate,Reason="公开页提示登录或访问验证"};
                        if(!response.IsSuccessStatusCode)return new Page{Address=url,Status=Missing,Reason="HTTP "+code};
                        return new Page{Html=html,Address=url};
                    }
                }
                return new Page{Status=Missing,Reason="公开入口跳转过多"};
            }catch(HttpRequestException){return new Page{Status=Missing,Reason="连接失败或响应过大"};}
            catch(TaskCanceledException){return new Page{Status=Missing,Reason="连接超时"};}
        }
        internal async Task<Tuple<string,string>> Qualification(Store market,string detail,string link)
        {
            Uri origin,url;
            if(!Uri.TryCreate(detail,UriKind.Absolute,out origin)||!Uri.TryCreate(origin,link,out url)||!Secure(url)||Store.For(url)!=market||
                url.GetLeftPart(UriPartial.Query)==origin.GetLeftPart(UriPartial.Query))return Tuple.Create("","入口非独立的同平台 HTTPS 页面");
            string entryGate=Gate(url,new string[0]);
            if(entryGate!=null)return Tuple.Create("",entryGate+"（店铺入口指向登录或验证页）");
            Page page;
            await serial.WaitAsync();
            try{page=await PublicPage(url,u=>Store.For(u)==market||market.Index==3&&u.IdnHost=="login.taobao.com");}
            finally{serial.Release();}
            if(page.Status!=null)return Tuple.Create("",page.Status+"（"+page.Reason+"）");
            var rows=Lines(page.Html);
            var names=Fields(rows,CompanyLabels+(rows.Take(8).Any(x=>x.Contains("营业执照"))?"|名称":"")).Where(ValidName).Distinct().ToArray();
            return names.Length==1?Tuple.Create(names[0],"（"+page.Address.GetLeftPart(UriPartial.Path)+"）"):
                Tuple.Create("",names.Length>1?"资质页有多个登记名称，无法唯一确认":"公开页未读到登记名称（可能需要在平台会话中打开、由脚本渲染或仅有执照图片）");
        }

        internal async Task<SellerDetails> Search(Store market,string registered,string shop,bool officialOnly=false)
        {
            bool exact=ValidName(registered);
            string query=exact?registered:shop;
            if(!ValidName(query))return Failure(Missing,"未取得可查询的注册公司名或店名");
            if(officialOnly&&!exact)return Failure(Missing,"没有可核对的企业全称");
            string key=(officialOnly?"official":exact?"company":market.Name)+"|"+query;
            await serial.WaitAsync();
            try{
                Tuple<DateTime,SellerDetails> recent;
                if(cache.TryGetValue(key,out recent)&&DateTime.UtcNow-recent.Item1<Lifetime)return recent.Item2;
                var result=await Find(market,query,exact,officialOnly);
                if(cache.Count>=100&&!cache.ContainsKey(key))cache.Remove(cache.OrderBy(x=>x.Value.Item1).First().Key);
                cache[key]=Tuple.Create(DateTime.UtcNow,result);return result;
            }finally{serial.Release();}
        }
        private async Task<Page> PublicPage(Uri url,Func<Uri,bool> allowed,CancellationToken cancel=default(CancellationToken)){
            Page cached;
            if(gates.TryGetValue(url.IdnHost,out cached)&&DateTime.UtcNow-cached.At<Lifetime)return cached;
            cancel.ThrowIfCancellationRequested();
            var page=await Read(url,allowed,cancel);
            if(page.Status==Login||page.Status==Blocked)gates[url.IdnHost]=page;
            return page;
        }
        // Share only lookups made within this comparison. A new user query
        // must resolve the current listing again, even for a familiar supplier.
        internal void BeginCompanyQuery(){
            lock(publicCompanies)publicCompanies.Clear();
        }
        internal Task<PublicCompany> SearchPublicCompany(string platformCompany,bool refresh=false){
            string company=PublicCompany.Key(platformCompany);
            lock(publicCompanies){
                Task<PublicCompany> pending;
                if(!publicCompanies.TryGetValue(company,out pending)||refresh&&pending.IsCompleted)
                    publicCompanies[company]=pending=ResolveProfile(company);
                return pending;
            }
        }
        internal bool ResumeVerifiedLookup(FactoryProfile profile,SellerDetails seller,DateTime opened){
            return rendered!=null&&rendered.AcceptVerifiedPage(profile,seller,opened);
        }
        internal async Task<PublicCompany> ResolveProfile(string company,CancellationToken cancel=default(CancellationToken),RegistrySearch.Round round=null){
            cancel.ThrowIfCancellationRequested();
            if(rendered!=null&&ValidName(company)){
                var profile=await rendered.Lookup(company,cancel,round);
                cancel.ThrowIfCancellationRequested();
                if(profile!=null)return profile;
            }
            return await Task.Run(()=>FindPublicCompany(company,cancel),cancel);
        }
        private async Task<PublicCompany> FindPublicCompany(string company,CancellationToken cancel){
            if(!ValidName(company))return PublicCompany.Failed(company,"1688 展示名称不是可检索的公司名");
            await serial.WaitAsync(cancel);
            try{
                var address=new Uri("https://www.bing.com/search?q="+Uri.EscapeDataString("\""+company+"\" (site:aiqicha.baidu.com OR site:tianyancha.com OR site:qcc.com OR site:gsxt.gov.cn)"));
                var search=await PublicPage(address,u=>u.IdnHost=="www.bing.com"||u.IdnHost=="cn.bing.com",cancel);
                if(search.Status!=null)return PublicCompany.Failed(company,"公开检索："+search.Status+"（"+search.Reason+"）",(search.Address??address).AbsoluteUri);
                string reason="公开检索未找到可读的同名企业档案",source=search.Address.AbsoluteUri;
                PublicCompany best=null;
                foreach(var url in ProfileLinks(search).Where(Registry).Distinct().Take(4)){
                    var page=await PublicPage(url,Registry,cancel);
                    source=(page.Address??url).AbsoluteUri;
                    if(page.Status!=null){
                        reason="公开企业档案："+page.Status+"（"+page.Reason+"）";
                        if(page.Status==Login||page.Status==Blocked)break;
                        continue;
                    }
                    var parsed=ParsePublicCompany(page.Html,source,company);
                    if(parsed!=null){
                        if(parsed.Factory.Owners.Length>0)return parsed;
                        if(best==null)best=parsed;
                        if(FieldGate.IsMatch(String.Join("\n",Lines(page.Html))))break;
                        continue;
                    }
                    reason="公开页未能按企业全称确认同名档案（可能仅有脚本渲染内容）";
                }
                return best??PublicCompany.Failed(company,reason,source);
            }catch(Exception){return PublicCompany.Failed(company,"公开检索或档案解析失败，未自动重试");}
            finally{serial.Release();}
        }
        private static IEnumerable<Uri> ProfileLinks(Page search){
            return Regex.Matches(search.Html,@"<a\b[^>]{0,4096}>",RegexOptions.IgnoreCase).Cast<Match>()
                .Select(x=>ResultLink(search.Address,Attr(x.Value,"href")));
        }
        private async Task<SellerDetails> Find(Store market,string query,bool exact,bool officialOnly)
        {
            var address=new Uri("https://www.bing.com/search?q="+Uri.EscapeDataString("\""+query+"\" "+(exact?"企业 股东 经营范围":market.Name+" 店铺 经营主体")+
                (officialOnly?" site:gsxt.gov.cn":" (site:aiqicha.baidu.com OR site:tianyancha.com OR site:qcc.com OR site:gsxt.gov.cn)")));
            var search=await PublicPage(address,u=>u.IdnHost=="www.bing.com"||u.IdnHost=="cn.bing.com");
            if(search.Status!=null)return Failure(search.Status,"公开检索："+search.Reason);
            Func<Uri,bool> registry=uri=>Registry(uri)&&(!officialOnly||uri.IdnHost.EndsWith(".gsxt.gov.cn",StringComparison.Ordinal));
            var links=ProfileLinks(search).Where(registry).Distinct().Take(4).ToArray();
            var matches=new List<SellerDetails>();Page problem=null;
            foreach(var url in links){
                var page=await PublicPage(url,u=>registry(u)||u.IdnHost==url.IdnHost&&Gate(u,new string[0])!=null);
                if(page.Status!=null){
                    if(problem==null||problem.Status==Missing)problem=page;
                    if(page.Status==Blocked||page.Status==Login)break;
                    continue;
                }
                var result=ParseCompany(page.Html,page.Address,market,query,exact,officialOnly);
                if(result!=null){
                    if(exact)return result;
                    matches.Add(result);
                }
            }
            if(matches.Select(r=>r.ResolvedCompany).Distinct().Count()>1)return Failure(Missing,"存在多个与店铺对应的主体，无法唯一确认");
            if(problem==null&&matches.Count>0)return matches[0];
            return problem==null?Failure(Missing,exact?"公开页未核到同名企业档案":"未核到明确列出该平台及店名的企业档案"):
                Failure(problem.Status,"公开企业档案："+problem.Reason);
        }
        private static Uri ResultLink(Uri source,string href){
            Uri link;
            if(!Uri.TryCreate(source,href,out link))return null;
            if(link.IdnHost==source.IdnHost&&link.AbsolutePath=="/ck/a"){
                var encoded=Regex.Match(link.Query,@"[?&]u=a1([^&]+)");
                if(!encoded.Success)return null;
                try{
                    string value=Uri.UnescapeDataString(encoded.Groups[1].Value).Replace('-','+').Replace('_','/');
                    if(!Uri.TryCreate(Encoding.UTF8.GetString(Convert.FromBase64String(value.PadRight((value.Length+3)/4*4,'='))),UriKind.Absolute,out link))return null;
                }catch(FormatException){return null;}
            }
            return link;
        }
        internal static bool Registry(Uri url){
            if(!Secure(url))return false;
            string host=url.IdnHost,path=url.AbsolutePath;
            return host=="aiqicha.baidu.com"&&Regex.IsMatch(path,@"^/company_detail_[A-Za-z0-9_-]+/?$")||
                host=="www.tianyancha.com"&&Regex.IsMatch(path,@"^/company/\d+/?$")||
                (host=="www.qcc.com"||host=="m.qcc.com")&&Regex.IsMatch(path,@"^/firm/[a-z0-9]+(?:\.html)?/?$")||
                (host=="gsxt.gov.cn"||host.EndsWith(".gsxt.gov.cn",StringComparison.Ordinal))&&Regex.IsMatch(path,@"^/(?:company|corp-query-entprise-info)[-/A-Za-z0-9_.]+$");
        }
        internal static FactoryProfile VisibleRegistry(string address,string html,string company,out string error){
            Uri page;
            error="请选择同名企业的详情页，列表页不能用于评级。";
            if(!Uri.TryCreate(address,UriKind.Absolute,out page)||!Registry(page)||String.IsNullOrWhiteSpace(html))return null;
            if(Gate(page,Lines(html))!=null){error="当前页面需登录或验证，未读取资料。";return null;}
            var result=ParsePublicCompany(html,page.GetLeftPart(UriPartial.Path),company);
            if(result==null){error="无法核对企业全称。请打开工商信息和股东表，或粘贴公示资料。";return null;}
            var p=result.Factory;
            p.Insurance=result.SocialInsurance;
            if(p.Owners.Length==0&&String.IsNullOrEmpty(p.Status)&&String.IsNullOrEmpty(p.Scope)){
                error="尚未读到登记或股东字段。请展开股东表或粘贴可见资料。";return null;
            }
            error=null;return p;
        }
        private static SellerDetails Failure(string status,string reason){return new SellerDetails{LookupStatus=status,FactoryBasis=reason};}
        private static bool ValidName(string s){return !String.IsNullOrWhiteSpace(s)&&s.Length>=2&&s.Length<=100&&
            !Regex.IsMatch(s,@"[<>|*…\r\n]|^(?:未取到|未公示|暂无|查看|请登录|点击查看|--|[-—\s]+)$");}

        private const string SocialLabels="社保人数|参保人数|社保参保人数|社会保险人数|社会保险参保人数|缴纳社保人数";
        private const string RevenueLabels="营业额|营业收入|营业收入总额|营业总收入";
        private const string TaxLabels="纳税额|纳税总额|实际纳税额";
        private const string ParentLabels="母公司|控股股东|所属集团";
        private const string BrandLabels="自有品牌|授权经销品牌|经授权销售品牌|生产品牌|销售品牌|仅销售品牌";
        private static readonly Regex ReportYear=new Regex(@"^(?:(?:报告年度|年报年度)\s*[:：]?\s*(?<year>(?:19|20)\d{2})(?:\s*年)?|(?<year>(?:19|20)\d{2})\s*年(?:度)?\s*(?:企业)?(?:年度报告|年报|报告)(?:详情)?)$");
        private static readonly Regex FieldGate=new Regex(@"登录后(?:查看|访问|继续)|请(?:先)?登录|登录查看|安全验证|访问受限|验证码|滑动验证");

        internal static PublicCompany ParsePublicCompany(string html,string source,string company){
            // A link to an annual report is not evidence that the following profile fields belong to that report.
            var rows=Lines(Regex.Replace(html,@"(<a\b[^>]*>)([^<]{1,100})(</a\s*>)",
                m=>ReportYear.IsMatch(WebUtility.HtmlDecode(m.Groups[2].Value).Trim())?" ":m.Value,RegexOptions.IgnoreCase),sectionHeadings:true);
            var names=Fields(rows,CompanyLabels).Where(ValidName).Distinct().ToArray();
            if(names.Length==0){
                var heading=Regex.Match(html,@"<title\b[^>]*>([^<]{1,250})</title\s*>",RegexOptions.IgnoreCase).Groups[1].Value;
                bool namedHeading=rows.Select((value,index)=>value==company&&index>0&&rows[index-1]=="\u001d").Any(found=>found);
                if(!rows.Contains(company)||(!namedHeading&&Regex.Split(WebUtility.HtmlDecode(heading),@"\s*[-_｜|]\s*").FirstOrDefault()!=company)||
                    Fields(rows,"统一社会信用代码").Where(x=>Regex.IsMatch(x,@"^[A-Z0-9]{18}$")).Distinct().Count()!=1)return null;
            }else if(names.Length!=1||names[0]!=company)return null;
            var reports=new List<Tuple<string,string[]>>();
            string year=null;
            var section=new List<string>();
            for(int i=0;i<rows.Length;i++){
                var match=ReportYear.Match(rows[i]);
                if(!match.Success&&i+1<rows.Length&&Regex.IsMatch(rows[i],@"^(?:报告年度|年报年度)[:：]?$")){
                    match=ReportYear.Match("报告年度："+rows[i+1]);
                    if(match.Success)i++;
                }
                if(match.Success){reports.Add(Tuple.Create(year,section.ToArray()));section.Clear();year=match.Groups["year"].Value;}
                else if(rows[i]=="\u001d"){
                    // A new named section can end an annual report. Keep undated fields undated.
                    if(i+1<rows.Length&&!ReportYear.IsMatch(rows[i+1])&&Regex.IsMatch(rows[i+1],@"^(?:工商信息|基本信息|企业基本信息|企业年报|股东信息|对外投资|关联企业|知识产权|商标信息|经营信息)$")){
                        reports.Add(Tuple.Create(year,section.ToArray()));section.Clear();year=null;
                    }
                }
                else section.Add(rows[i]);
            }
            reports.Add(Tuple.Create(year,section.ToArray()));
            var parents=new List<PublicFact>();
            var brands=new Dictionary<string,PublicFact>(StringComparer.OrdinalIgnoreCase);
            foreach(var report in reports){
                foreach(string label in ParentLabels.Split('|'))foreach(string name in Fields(report.Item2,label))
                    if(name!=company&&ValidName(name)&&Regex.IsMatch(name,@"(?:公司|集团)(?:\s*[（(][^（）()]{1,20}[）)])?$"))
                        parents.Add(new PublicFact(PublicFact.Disclosed,"公开页标注「"+label+"」",source,label+"："+name,report.Item1));
                foreach(string label in BrandLabels.Split('|'))foreach(string value in Fields(report.Item2,label))
                    foreach(string brand in Regex.Split(value,@"[、；;|]"))AddBrand(brands,brand.Trim(),label,source,report.Item1);
            }
            var tables=Tables(html).ToArray();
            // Do not use the status or scope of a historical annual report as current registration.
            var factory=ReadFactory(html,company,source,reports.Where(r=>r.Item1==null).SelectMany(r=>r.Item2).ToArray());
            foreach(var table in tables){
                string[] columns=table[0];
                int yearColumn=Array.FindIndex(columns,c=>c=="报告年度"||c=="年报年度");
                int namedBrand=Array.FindIndex(columns,c=>c=="品牌名称"||c=="品牌"||c=="商标名称");
                if(table.All(row=>row.Length==2)){
                    var mark=table.Where(row=>row[0]=="商标名称").Select(row=>row[1]).Distinct().ToArray();
                    if(mark.Length==1)foreach(var row in table.Where(row=>row[1]==company&&Regex.IsMatch(row[0],@"^(?:商标)?(?:申请人|权利人|注册人)$")))
                        AddBrand(brands,mark[0],row[0].StartsWith("商标",StringComparison.Ordinal)?row[0]:"商标"+row[0],source,null);
                }
                if(namedBrand<0)continue;
                for(int i=0;i<columns.Length;i++){
                    string role=columns[i];
                    if(!Regex.IsMatch(role,@"^(?:商标申请人|商标权利人|申请人|权利人|注册人|品牌权利人|授权经销商|生产厂家|销售商)$"))continue;
                    if(columns[namedBrand]!="商标名称"&&(role=="申请人"||role=="权利人"||role=="注册人"))continue;
                    if(role=="申请人"||role=="权利人"||role=="注册人")role="商标"+role;
                    foreach(var row in table.Skip(1))if(row[i]==company)AddBrand(brands,row[namedBrand],role,source,TableYear(row,yearColumn));
                }
            }
            var parent=SelectFact(parents.Where(f=>f.Value.StartsWith("母公司：",StringComparison.Ordinal)),source)??
                SelectFact(parents.Where(f=>f.Value.StartsWith("控股股东：",StringComparison.Ordinal)),source)??SelectFact(parents,source);
            if(parent==null&&!factory.Conflict){
                var majority=factory.Owners.FirstOrDefault(o=>o.Percent>50&&Regex.IsMatch(o.Name,@"(?:公司|集团)$"));
                if(majority!=null)parent=new PublicFact(PublicFact.Disclosed,"仅为直接持股比例，未核验实际控制关系",source,
                    "持股过半："+majority.Name+" "+OwnerRow.Pct(majority.Percent),factory.Year);
            }
            if(parent==null){
                var gate=Fields(rows,ParentLabels).FirstOrDefault(v=>FieldGate.IsMatch(v));
                parent=gate==null?new PublicFact(PublicFact.Unconfirmed,"同名公开档案未明确列出企业母公司、控股股东或所属集团",source):
                    new PublicFact(PublicFact.Unavailable,"控股或集团字段提示登录或验证，未继续请求",source);
            }
            var brandFallback=Fields(rows,BrandLabels+"|商标信息|品牌关系").Any(v=>FieldGate.IsMatch(v))?
                new PublicFact(PublicFact.Unavailable,"品牌或商标字段提示登录或验证，未继续请求",source):
                new PublicFact(PublicFact.Unconfirmed,"同名公开档案未列出与该品牌对应的权属、授权、生产或销售依据",source);
            return new PublicCompany(company,source,ReadMetric(reports,tables,SocialLabels,"人",source),
                ReadMetric(reports,tables,RevenueLabels,"(?:亿元|万元|千元|元)",source),ReadMetric(reports,tables,TaxLabels,"(?:亿元|万元|千元|元)",source),
                parent,brandFallback,brands,factory);
        }
        private static string TableYear(string[] row,int column){
            if(column<0)return null;
            var match=ReportYear.Match("报告年度："+row[column]);
            return match.Success?match.Groups["year"].Value:null;
        }
        private static void AddBrand(Dictionary<string,PublicFact> brands,string brand,string role,string source,string year){
            if(!ValidName(brand)&&!Regex.IsMatch(brand??"",@"^[\p{L}\p{N}]$"))return;
            if(FieldGate.IsMatch(brand)||Regex.IsMatch(brand,@"^(?:无|未披露|不公示|更多|详情|\d+)$"))return;
            var fact=new PublicFact(PublicFact.Disclosed,"公开档案列示；未核实本商品、商标类别或当前授权有效性",source,role+"："+brand,year);
            PublicFact prior;
            if(!brands.TryGetValue(brand,out prior)||String.CompareOrdinal(year,prior.Year)>0)brands[brand]=fact;
            else if(year==prior.Year&&prior.Value!=fact.Value&&!prior.Value.Split(new[]{"；"},StringSplitOptions.None).Contains(fact.Value))
                brands[brand]=new PublicFact(PublicFact.Disclosed,fact.Reason,source,prior.Value+"；"+fact.Value,year);
        }
        private static PublicFact SelectFact(IEnumerable<PublicFact> facts,string source){
            var items=facts.ToArray();if(items.Length==0)return null;
            string year=items.Where(f=>f.Year!=null).Select(f=>f.Year).OrderByDescending(y=>y,StringComparer.Ordinal).FirstOrDefault();
            var current=items.Where(f=>f.Year==year).ToArray();
            return current.Select(f=>f.Value).Distinct().Count()==1?current[0]:
                new PublicFact(PublicFact.Unconfirmed,"公开页同一期间列有不同值或角色，不能当作唯一结论",source,null,year);
        }
        private static PublicFact ReadMetric(IEnumerable<Tuple<string,string[]>> reports,string[][][] tables,string labels,string unit,string source){
            var facts=new List<PublicFact>();
            foreach(string label in labels.Split('|')){
                foreach(var report in reports)foreach(string value in Fields(report.Item2,label))
                    facts.Add(Metric(value,label,unit,source,report.Item1,unit=="人"?unit:null));
                var unitPattern=label+@"\s*[（(]\s*(?:单位\s*[:：])?\s*(?<unit>"+unit+@")\s*[）)]";
                foreach(var report in reports)foreach(string u in unit=="人"?new[]{"人"}:new[]{"亿元","万元","千元","元"}){
                    string namedUnit=unitPattern.Replace("(?<unit>"+unit+")",u);
                    foreach(string value in Fields(report.Item2,namedUnit))facts.Add(Metric(value,label,u,source,report.Item1,u));
                }
                foreach(var table in tables){
                    int yearColumn=Array.FindIndex(table[0],c=>c=="报告年度"||c=="年报年度");
                    if(yearColumn<0)continue;
                    for(int i=0;i<table[0].Length;i++){
                        var match=Regex.Match(table[0][i],"^"+unitPattern+"$");
                        if(!match.Success&&table[0][i]!=label)continue;
                        string explicitUnit=match.Success?match.Groups["unit"].Value:null;
                        foreach(var row in table.Skip(1)){
                            string y=TableYear(row,yearColumn);
                            if(y!=null)facts.Add(Metric(row[i],label,explicitUnit??unit,source,y,explicitUnit??(unit=="人"?unit:null)));
                        }
                    }
                }
            }
            if(facts.Count==0)return new PublicFact(PublicFact.Unpublished,"所读同名公开档案未展示该字段的公示数值",source);
            string year=facts.Select(f=>f.Year).OrderByDescending(y=>y,StringComparer.Ordinal).FirstOrDefault();
            var current=facts.Where(f=>f.Year==year).ToArray();
            return SelectFact(current.Where(f=>f.Status==PublicFact.Disclosed),source)??
                current.FirstOrDefault(f=>f.Status==PublicFact.Unavailable)??current[0];
        }
        private static PublicFact Metric(string value,string label,string unit,string source,string year,string defaultUnit){
            if(FieldGate.IsMatch(value))return new PublicFact(PublicFact.Unavailable,"字段提示登录或验证，未继续请求",source,null,year);
            if(Regex.IsMatch(value,@"^(?:未公示|不公示|企业选择不公示|未披露|不公开|企业选择不公开|暂无公示|暂无|[-—]{1,3})$"))
                return new PublicFact(PublicFact.Unpublished,"公开页未列出数值："+value,source,null,year);
            const string number=@"(?:\d+|\d{1,3}(?:,\d{3})+)";
            string amount=unit=="人"?number:@"(?:人民币\s*|[¥￥]\s*)?"+number+@"(?:\.\d+)?";
            var match=Regex.Match(value,"^(?<amount>"+amount+")\\s*(?<unit>"+unit+")"+(defaultUnit==null?"":"?")+"$");
            if(!match.Success)return new PublicFact(PublicFact.Unavailable,unit=="人"?"参保栏未能识别出明确人数":"未能识别金额及单位",source,null,year);
            return new PublicFact(PublicFact.Disclosed,"公开页字段「"+label+"」",source,
                match.Groups["amount"].Value+" "+(match.Groups["unit"].Success?match.Groups["unit"].Value:defaultUnit),year);
        }

        private static SellerDetails ParseCompany(string html,Uri source,Store market,string query,bool exact,bool officialOnly)
        {
            var rows=Lines(html);
            var heading=Regex.Match(html,@"<title\b[^>]*>([^<]{1,250})</title\s*>",RegexOptions.IgnoreCase).Groups[1].Value;
            var names=Fields(rows,CompanyLabels).Where(ValidName).Distinct().ToArray();
            var scopes=Fields(rows,"经营范围").Where(x=>x!="--"&&x!="暂无"&&x!="未公示").Distinct().ToArray();
            string shareholders=Names(Fields(rows,"股东名称|股东姓名|股东|股东名单").Concat(TableValues(html,"股东名称|股东姓名")));
            string related=Names(Fields(rows,"关联企业|关联公司|对外投资企业|对外投资公司").Concat(TableValues(html,"关联企业|关联公司|对外投资企业|对外投资公司|被投资企业名称")));
            string company=names.Length==1?names[0]:null;
            // A named heading can identify a profile whose business-information table has no name row.
            if(!officialOnly&&names.Length==0&&exact&&rows.Contains(query)&&Regex.Split(WebUtility.HtmlDecode(heading),@"\s*[-_｜|]\s*").FirstOrDefault()==query)company=query;
            if(company==null||exact&&company!=query)return null;
            if(!exact&&!Fields(rows,"店铺名称|网店名称|平台店铺").Contains(query)&&
                !Fields(rows,"店铺名称|网店名称|平台店铺").Contains(market.Name+"："+query))return null;
            if(!exact&&!Fields(rows,"平台|所属平台|电商平台").Contains(market.Name)&&
                !Fields(rows,"店铺名称|网店名称|平台店铺").Contains(market.Name+"："+query))return null;
            if(scopes.Length==0&&shareholders==""&&related==""&&!Fields(rows,"统一社会信用代码").Any(x=>Regex.IsMatch(x,@"^[A-Z0-9]{18}$")))return null;
            string scope=scopes.Length==1?scopes[0]:"";
            bool production=ProductionScope(scope);
            bool trade=Regex.IsMatch(scope,@"批发|零售|销售|贸易|经销")&&!Regex.IsMatch(scope,@"制造|生产|加工|组装");
            string evidence=source.GetLeftPart(UriPartial.Path);
            return new SellerDetails{LookupStatus=Found,ResolvedCompany=company,
                ResolveBasis=(officialOnly?"国家企业信用信息公示系统登记名称与平台展示全称一致；未核对统一社会信用代码或平台执照":exact?"按注册公司名与公开档案同名匹配，非统一社会信用代码核验":"按公开档案明确记载的平台和店名对应主体，非平台登记原文")+"（"+evidence+"）",
                Shareholders=shareholders,RelatedCompanies=related,
                EquitySummary=(shareholders==""?"可见股东未取到":"可见股东："+shareholders.Replace("|","、"))+"；"+(related==""?"关联企业未取到":"可见关联企业："+related.Replace("|","、"))+"；仅限公开页所列，非完整控股链。",
                FactoryJudgement=production?Factory:trade?Trading:Unknown,
                FactoryBasis=(scope==""?"未取得唯一可用的经营范围":"公开经营范围："+scope)+"（"+evidence+"）；不证明实际生产本商品。"};
        }
        private static string Names(IEnumerable<string> fields){return String.Join("|",fields.SelectMany(s=>Regex.Split(s,@"[|、；;]"))
            .Select(s=>s.Trim()).Where(s=>ValidName(s)&&!Regex.IsMatch(s,@"^(?:股东名称|持股比例|关联公司|更多|查看全部|姓名|\d+)$")).Distinct().Take(20));}
        private static IEnumerable<string> Fields(string[] rows,string labels){
            string pattern="^(?:"+labels+")\\s*[:：]\\s*(.*)$",label="^(?:"+labels+")\\s*[:：]?$";
            for(int i=0;i<rows.Length;i++){
                var m=Regex.Match(rows[i],pattern);
                if(m.Success&&m.Groups[1].Value.Length>0)yield return m.Groups[1].Value;
                else if(i+1<rows.Length&&Regex.IsMatch(rows[i],label)&&rows[i+1]!="\u001d"&&!Regex.IsMatch(rows[i+1],@"^.{1,16}[:：]|^(?:股东类型|持股比例|认缴出资额|营业期限|法定代表人|登记状态|经营范围|统一社会信用代码)$"))yield return rows[i+1];
            }
        }
        private static string Attr(string tag,string name){
            var m=Regex.Match(tag,"\\s"+name+"\\s*=\\s*(?:\"([^\"]*)\"|'([^']*)'|([^\\s>]+))",RegexOptions.IgnoreCase);
            return m.Success?WebUtility.HtmlDecode(m.Groups.Cast<Group>().Skip(1).First(g=>g.Success).Value):"";
        }
        private static IEnumerable<string> TableValues(string html,string labels){
            foreach(var rows in Tables(html)){
                int col=Array.FindIndex(rows[0],cell=>Regex.IsMatch(cell,"^(?:"+labels+")$"));
                if(col>=0)foreach(var row in rows.Skip(1))yield return row[col];
            }
        }
        private static IEnumerable<string[][]> Tables(string html){
            foreach(string table in String.Join("",Lines(html,true)).Split('\u001d')){
                var rows=table.Split('\u001e').Select(row=>row.Split('\u001f').Skip(1).Select(cell=>Regex.Replace(cell,@"\s+"," ").Trim()).ToArray())
                    .Where(cells=>cells.Length>=2).ToArray();
                if(rows.Length>=2)yield return rows.Where(row=>row.Length==rows[0].Length).ToArray();
            }
        }
        private static string[] Lines(string html,bool structured=false,bool sectionHeadings=false){
            var stack=new List<Tuple<string,bool>>();var text=new StringBuilder();
            foreach(Match token in Regex.Matches(html,@"<!--[\s\S]*?(?:-->|\z)|<(?:(?:""[^""]*"")|(?:'[^']*')|[^'""<>])*>|[^<]+|<")){
                string value=token.Value;
                if(value.StartsWith("<!--",StringComparison.Ordinal))continue;
                var tag=Regex.Match(value,@"^<(\/)?([a-z][a-z0-9-]*)\b",RegexOptions.IgnoreCase);
                if(tag.Success){
                    string name=tag.Groups[2].Value.ToLowerInvariant();
                    if(tag.Groups[1].Success){
                        int index=stack.FindLastIndex(x=>x.Item1==name);
                        if(index>=0)stack.RemoveRange(index,stack.Count-index);
                    }else if(!Regex.IsMatch(name,@"^(?:area|base|br|col|embed|hr|img|input|link|meta|param|source|track|wbr)$")){
                        bool hidden=(stack.Count>0&&stack[stack.Count-1].Item2)||Regex.IsMatch(name,@"^(?:script|style|template|noscript|nav|footer|aside)$")||
                            Regex.IsMatch(value,@"\shidden(?:\s|=|>)",RegexOptions.IgnoreCase)||Attr(value,"aria-hidden")=="true"||
                            Regex.IsMatch(Attr(value,"style"),@"display\s*:\s*none|visibility\s*:\s*hidden",RegexOptions.IgnoreCase);
                        stack.Add(Tuple.Create(name,hidden));
                    }
                    if((stack.Count==0||!stack[stack.Count-1].Item2)&&Regex.IsMatch(name,@"^(?:title|table|div|p|li|br|td|th|tr|dt|dd|section|h[1-6])$")){
                        if(!structured){
                            text.Append('\n');
                            if(sectionHeadings&&!tag.Groups[1].Success&&Regex.IsMatch(name,@"^h[1-6]$"))text.Append("\u001d\n");
                        }
                        else if(name=="table")text.Append('\u001d');
                        else if(sectionHeadings&&Regex.IsMatch(name,@"^h[1-6]$"))text.Append(tag.Groups[1].Success?'\u001b':'\u001c');
                        else if(!tag.Groups[1].Success)text.Append(name=="tr"?'\u001e':name=="th"||name=="td"?'\u001f':' ');
                    }
                }else if(!value.StartsWith("<",StringComparison.Ordinal)&&(stack.Count==0||!stack[stack.Count-1].Item2)){
                    string decoded=WebUtility.HtmlDecode(value);text.Append(structured?Regex.Replace(decoded,@"[\u001b-\u001f]", " "):decoded);
                }
            }
            if(structured)return new[]{text.ToString()};
            return text.ToString().Split('\n').Select(x=>Regex.Replace(x,@"\s+"," ").Trim()).Where(x=>x.Length>0&&x.Length<=1800).ToArray();
        }
    }
}
