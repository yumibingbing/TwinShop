using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace TwinShop
{
    internal sealed class Store
    {
        internal readonly string Name;
        internal readonly string Home;
        private readonly string[] domains;

        private Store(string name, string home, params string[] suffixes)
        { Name = name; Home = home; domains = suffixes; }

        internal static readonly Store[] All = {
            new Store("京东", "https://www.jd.com/", "jd.com", "jd.hk", "3.cn", "jd.cn", "jingxi.com"),
            new Store("淘宝", "https://www.taobao.com/", "taobao.com", "tmall.com", "tmall.hk", "tb.cn", "taobao.cn"),
            new Store("拼多多", "https://mobile.yangkeduo.com/", "yangkeduo.com", "pinduoduo.com", "pinduoduo.net"),
            new Store("1688", "https://www.1688.com/", "1688.com", "1688.cn")
        };

        internal static Store For(Uri u)
        {
            return All.FirstOrDefault(s => s.domains.Any(d =>
                u.IdnHost.Equals(d, StringComparison.OrdinalIgnoreCase) ||
                u.IdnHost.EndsWith("." + d, StringComparison.OrdinalIgnoreCase)));
        }
        internal int Index { get { return Array.IndexOf(All,this); } }
        internal bool AllowsPhoto(string url)
        {
            Uri u;
            if(!Uri.TryCreate(url,UriKind.Absolute,out u)||u.Scheme!="https"||!String.IsNullOrEmpty(u.UserInfo)||!u.IsDefaultPort)return false;
            var extra=Index==0?new[]{"360buyimg.com","jdimg.com"}:Index==2?new[]{"pddpic.com"}:new[]{"alicdn.com","taobaocdn.com","tbcdn.cn"};
            return For(u)==this || extra.Any(d=>u.IdnHost==d||u.IdnHost.EndsWith("."+d,StringComparison.OrdinalIgnoreCase));
        }
        internal string Search(string text)
        {
            string term=Uri.EscapeDataString(text);
            return new[]{"https://search.jd.com/Search?keyword=", "https://s.taobao.com/search?q=",
                "https://mobile.yangkeduo.com/search_result.html?search_key=",
                "https://s.1688.com/selloffer/offer_search.htm?charset=utf8&keywords="}[Index]+term;
        }
        internal string Login { get { return new[]{"https://passport.jd.com/new/login.aspx",
            "https://login.taobao.com/member/login.jhtml","https://mobile.yangkeduo.com/login.html",
            "https://login.1688.com/member/signin.htm"}[Index]; } }
        internal bool IsSearch(Uri page){
            return page.Scheme=="https" && page.IsDefaultPort && For(page)==this &&
                (page.IdnHost=="search.jd.com"||page.IdnHost=="s.taobao.com"||page.IdnHost=="s.1688.com"||IsImageResults(page)||
                (Index==2&&page.AbsolutePath=="/search_result.html"));
        }
        internal static bool IsImageResults(Uri page){
            return page!=null&&page.IsAbsoluteUri&&page.Scheme=="https"&&page.IsDefaultPort&&page.UserInfo==""&&
                ((page.IdnHost=="s.1688.com"&&page.AbsolutePath=="/youyuan/index.htm")||
                 (page.IdnHost=="air.1688.com"&&page.AbsolutePath.TrimEnd('/')=="/kapp/1688-search/pc-image-search"))&&
                Regex.IsMatch(page.Query,@"[?&]imageId=[^&]+",RegexOptions.IgnoreCase);
        }
        internal static bool IsPddVerification(string url){
            Uri u;
            return Uri.TryCreate(url,UriKind.Absolute,out u)&&u.Scheme=="https"&&u.IsDefaultPort&&For(u)==All[2]&&
                u.AbsolutePath.Equals("/psnl_verification.html",StringComparison.OrdinalIgnoreCase);
        }
        internal static bool IsPddRisk(string url){
            Uri u;
            if(!Uri.TryCreate(url,UriKind.Absolute,out u)||u.Scheme!="https"||!u.IsDefaultPort||For(u)!=All[2])return false;
            string path=u.AbsolutePath;
            return path.IndexOf("_____tmd_____",StringComparison.OrdinalIgnoreCase)>=0||
                (path.IndexOf("verification",StringComparison.OrdinalIgnoreCase)>=0&&
                 !path.Equals("/psnl_verification.html",StringComparison.OrdinalIgnoreCase));
        }
        internal static bool IsPddChallenge(string url){
            return IsPddVerification(url)||IsPddRisk(url)||IsPddLogin(url);
        }
        internal static bool IsPddLogin(string url){
            Uri u;
            return Uri.TryCreate(url,UriKind.Absolute,out u)&&u.Scheme=="https"&&u.IsDefaultPort&&For(u)==All[2]&&
                u.AbsolutePath.Equals("/login.html",StringComparison.OrdinalIgnoreCase);
        }
        internal static string PddChallengeStatus(string url){
            if(IsPddLogin(url))return "待登录";
            return "需平台验证";
        }
        internal string SellerPageGate(Uri u){
            if(u.IdnHost=="pass.1688.com"||IsPddVerification(u.AbsoluteUri)||IsPddRisk(u.AbsoluteUri)||
                Regex.IsMatch(u.AbsolutePath,@"/(?:punish|risk_handler|_____tmd_____|captcha|verification)(?:[/._-]|$)",RegexOptions.IgnoreCase))return SellerLookup.Blocked;
            if(Regex.IsMatch(u.IdnHost,@"^(?:login|passport|plogin)\.",RegexOptions.IgnoreCase)||
                Regex.IsMatch(u.AbsolutePath,@"/(?:login|signin)(?:[/._-]|$)",RegexOptions.IgnoreCase))return SellerLookup.Login;
            return null;
        }

        internal static bool IsProduct(Uri u)
        {
            if (For(u) == null) return false;
            string host = u.IdnHost.ToLowerInvariant(), path = u.AbsolutePath.ToLowerInvariant();
            if (host == "item.jd.com" || host == "item.m.jd.com")
                return Regex.IsMatch(path, @"^/(product/)?\d+\.html$")||
                    (host=="item.jd.com"&&Regex.IsMatch(u.AbsolutePath,@"^/product/[A-Za-z0-9_-]+\.html$"));
            if (host == "h5.m.taobao.com" || host == "m.taobao.com")
                return path == "/awp/core/detail.htm" && Regex.IsMatch(u.Query, @"[?&]id=\d+(&|$)");
            if (host == "item.taobao.com" || host == "detail.tmall.com" || host == "detail.m.tmall.com" || host == "a.m.taobao.com" || host == "m.tb.cn")
                return Regex.IsMatch(path, @"(item\.htm|/i\d+\.htm|/h\.)");
            if (host == "detail.1688.com" || host == "m.1688.com")
                return Regex.IsMatch(path, @"^/offer/\d+\.html");
            return (host == "mobile.yangkeduo.com" || host == "mobile.pinduoduo.com") &&
                (path.StartsWith("/goods") || path == "/duo_coupon_landing.html");
        }

        internal static bool TryLink(string input, out Uri uri)
        {
            uri = null;
            string raw = (input ?? "").Trim();
            Match m = Regex.Match(raw, @"https?://[^\s<>""'【】《》，。；！？、]+", RegexOptions.IgnoreCase);
            string value = m.Success ? m.Value.TrimEnd(')', ']', '）', ',', ';') : "https://" + raw;
            Uri u;
            if (!Uri.TryCreate(value, UriKind.Absolute, out u) || (u.Scheme != "http" && u.Scheme != "https") ||
                !String.IsNullOrEmpty(u.UserInfo) || !u.IsDefaultPort || For(u) == null) return false;
            uri = u.Scheme == "http" ? new UriBuilder(u) { Scheme = "https", Port = -1 }.Uri : u;
            return true;
        }
        internal static string DetailAddress(Store store,string url){
            Uri uri;
            if(!TryLink(url,out uri)||For(uri)!=store||!IsProduct(uri)||DeviceCheck.Listing(store,uri.AbsoluteUri)=="")return null;
            var keep=Regex.Matches(uri.Query,@"(?:[?&])((?:id|goods_id|skuId|sku_id|specId|spec_id)=[a-zA-Z0-9_%.-]+)(?=&|$)",RegexOptions.IgnoreCase)
                .Cast<Match>().Select(m=>m.Groups[1].Value);
            return new UriBuilder(uri){Query=String.Join("&",keep),Fragment=""}.Uri.AbsoluteUri;
        }
        internal static bool SameDetail(Store store,string left,string right)
        {
            string id=DeviceCheck.Listing(store,left);
            if(id.Length==0||id!=DeviceCheck.Listing(store,right))return false;
            Uri a,b;if(!TryLink(left,out a)||!TryLink(right,out b))return false;
            const string variant=@"(?:^|[?&])(skuId|sku_id|specId|spec_id)=([^&]*)";
            Func<Uri,string[]> variants=u=>Regex.Matches(u.Query,variant,RegexOptions.IgnoreCase).Cast<Match>()
                .Select(m=>m.Groups[1].Value.Replace("_","").ToLowerInvariant()+"="+m.Groups[2].Value).OrderBy(x=>x).ToArray();
            return variants(a).SequenceEqual(variants(b));
        }
        internal static bool OnlyPddSessionTagChanged(string previous,string current)
        {
            Uri a,b;
            if(!TryLink(previous,out a)||!TryLink(current,out b)||For(a)!=All[2]||For(b)!=All[2]||
                !IsProduct(a)||!IsProduct(b)||a.GetLeftPart(UriPartial.Path)!=b.GetLeftPart(UriPartial.Path)||
                a.Fragment!=b.Fragment||a.Query==b.Query||!SameDetail(All[2],previous,current))return false;
            Func<Uri,string[]> withoutTag=u=>u.Query.TrimStart('?').Split(new[]{'&'},StringSplitOptions.RemoveEmptyEntries)
                .Where(q=>!q.StartsWith("uin=",StringComparison.Ordinal)).ToArray();
            return withoutTag(a).SequenceEqual(withoutTag(b),StringComparer.Ordinal);
        }
    }

    internal sealed class Routes
    {
        internal const string Direct = "direct";
        internal const string DirectLabel = "本地直连";
        internal const string SystemLabel = "跟随系统";
        internal string A = "";
        internal string B = "";
        internal static string Label(string route)
        {
            if (route == Direct) return DirectLabel;
            return route.Length == 0 ? SystemLabel : route;
        }
        internal static string BrowserArguments(string route)
        {
            if (route == Direct) return "--no-proxy-server";
            return route.Length == 0 ? "" : "--proxy-server=" + route;
        }
        internal static bool Parse(string raw, out string normalized)
        {
            normalized = "";
            string entry = (raw ?? "").Trim();
            if (entry.Length == 0 || entry == SystemLabel) return true;
            if (entry == DirectLabel || String.Equals(entry, Direct, StringComparison.OrdinalIgnoreCase)) {
                normalized = Direct;
                return true;
            }
            if (!Regex.IsMatch(entry, @"^(http|https|socks5)://(\[[0-9a-f:]+\]|[a-z0-9][a-z0-9.\-]*):[0-9]{1,5}/?$", RegexOptions.IgnoreCase)) return false;
            Uri uri;
            if (!Uri.TryCreate(entry, UriKind.Absolute, out uri) || uri.Port < 1 || uri.Port > 65535) return false;
            normalized = uri.Scheme + "://" + uri.Host + ":" + uri.Port;
            return true;
        }
        internal static Routes Load(string root)
        {
            string path = Path.Combine(root, "network.xml");
            if (!File.Exists(path)) return new Routes();
            var xml = XElement.Load(path);
            var v = new Routes();
            if (xml.Name != "network" || xml.Element("A") == null || xml.Element("B") == null ||
                !Parse((string)xml.Element("A"), out v.A) || !Parse((string)xml.Element("B"), out v.B))
                throw new InvalidDataException("网络配置损坏，请检查 " + path);
            return v;
        }
        internal void Save(string root)
        {
            Directory.CreateDirectory(root);
            string path = Path.Combine(root, "network.xml");
            string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            new XElement("network", new XElement("A", A), new XElement("B", B)).Save(tmp);
            if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
        }
    }
}
