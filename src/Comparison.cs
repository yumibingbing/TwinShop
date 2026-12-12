using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace TwinShop
{
    internal sealed class Offer
    {
        public decimal Amount;
        public string Name="", Link="", Basis="", At="";
        public string Route;
        internal bool SeenThisRun;
        public string MatchNote="";
        public Identity Identity=new Identity();
        public SellerDetails Seller;
        public bool TermsChecked;
        public bool Confirmed { get { return Basis=="已核对" && TermsChecked; } }
        internal string Price { get {return "¥"+Amount.ToString(Amount==decimal.Truncate(Amount)?"0":"0.00##########################",CultureInfo.InvariantCulture);} }
    }

    internal sealed class SellerDetails
    {
        public string ShopName {get;set;}
        public string ShopKind {get;set;}
        public string ShopBadges {get;set;}
        public string CompanyName {get;set;}
        public string PlatformCompany {get;set;}
        public string PlatformCreditCode {get;set;}
        public string CompanyLevel {get;set;}
        public string SourceHint {get;set;}
        public string LookupStatus {get;set;}
        public string LookupQuery {get;set;}
        public string ResolvedCompany {get;set;}
        public string ResolveBasis {get;set;}
        public string EquitySummary {get;set;}
        public string Shareholders {get;set;}
        public string RelatedCompanies {get;set;}
        public string FactoryJudgement {get;set;}
        public string FactoryBasis {get;set;}
        public string ShopLink {get;set;}
        public bool ShopAction {get;set;}
        public string DetailGate {get;set;}
        public string ShopReason {get;set;}
        public string CompanyReason {get;set;}
        internal PublicCompany CompanyPublicInfo;
        // User-selected evidence is scoped to this listing and account, never the shared lookup cache.
        internal FactoryProfile SelectedFactory;
        internal string ProductBrand;
        internal const string Querying="查询中", TimedOut="超时";
        internal const string PlatformDisplay="平台展示", OfficialMatch="已核验", Inferred="检索推断（低置信）";
        internal const string CompanyOnly1688="本版本仅从 1688 查找公司信息", CompanySkipped="已忽略公司抓取";
        private const string DetailRegistered="1688商品详情店铺处可见登记主体字段";
        private const string DetailSupplier="1688商品详情可见供应商全称（未单独核验执照）";
        internal void ApplyCompanyPolicy(int store){
            // Older records may have stored an explicit 1688 detail field as CompanyName.
            string basis=ResolveBasis??"";
            if(store!=3)PlatformCompany=null;
            else if(String.IsNullOrWhiteSpace(PlatformCompany)&&basis.StartsWith(DetailRegistered,StringComparison.Ordinal))PlatformCompany=CompanyName;
            if(store!=3||String.IsNullOrWhiteSpace(PlatformCompany))ProductBrand=null;
            if(store!=3||String.IsNullOrWhiteSpace(PlatformCompany)||!Regex.IsMatch(PlatformCreditCode??"","^[A-Z0-9]{18}$"))PlatformCreditCode=null;
            if(CompanyPublicInfo!=null&&(store!=3||PublicCompany.Key(PlatformCompany)!=CompanyPublicInfo.Name))CompanyPublicInfo=null;
            if(SelectedFactory!=null&&(store!=3||PublicCompany.Key(PlatformCompany)!=SelectedFactory.Company))SelectedFactory=null;
            CompanyName=ResolvedCompany=LookupQuery=EquitySummary=Shareholders=RelatedCompanies=FactoryBasis=null;
            FactoryJudgement=SellerLookup.Unknown;
            CompanyLevel=String.IsNullOrWhiteSpace(PlatformCompany)?null:PlatformDisplay;
            LookupStatus=store!=3?CompanySkipped:CompanyLevel==PlatformDisplay?"已取到":SellerLookup.Missing;
            CompanyReason=store!=3?CompanyOnly1688:CompanyLevel==PlatformDisplay?null:Reason(DetailGate,"1688 商品详情未直接展示公司名");
            ResolveBasis=CompanyLevel!=PlatformDisplay?CompanyReason:basis.StartsWith(DetailRegistered,StringComparison.Ordinal)?DetailRegistered:
                basis.StartsWith(DetailSupplier,StringComparison.Ordinal)?DetailSupplier:"1688 商品详情直接展示，未独立核验";
        }
        internal void UsePublicCompany(SellerDetails result,bool officialOnly){
            if(result.LookupStatus!=SellerLookup.Found)return;
            if(officialOnly&&result.ResolvedCompany==PlatformCompany){CompanyName=PlatformCompany;CompanyLevel=OfficialMatch;CompanyReason=null;}
            else if(!officialOnly&&String.IsNullOrWhiteSpace(CompanyName)&&!String.IsNullOrWhiteSpace(result.ResolvedCompany))CompanyLevel=Inferred;
        }
        internal bool EndTimedOut(){
            if(LookupStatus!=Querying)return false;
            LookupStatus=TimedOut;
            if(String.IsNullOrWhiteSpace(ShopName))ShopReason=TimedOut;
            if(String.IsNullOrWhiteSpace(CompanyName))CompanyReason=TimedOut;
            return true;
        }
        internal void KeepKnownNames(SellerDetails previous){
            if(previous==null)return;
            if(String.IsNullOrWhiteSpace(ShopName))ShopName=previous.ShopName;
            if(String.IsNullOrWhiteSpace(PlatformCompany)&&ShopName==previous.ShopName){
                PlatformCompany=previous.PlatformCompany;
                if(!String.IsNullOrWhiteSpace(PlatformCompany))ResolveBasis=previous.ResolveBasis;
            }
            if(!String.IsNullOrWhiteSpace(PlatformCompany)&&PublicCompany.Key(PlatformCompany)==PublicCompany.Key(previous.PlatformCompany)){
                if(CompanyPublicInfo==null)CompanyPublicInfo=previous.CompanyPublicInfo;
                if(String.IsNullOrEmpty(PlatformCreditCode))PlatformCreditCode=previous.PlatformCreditCode;
                if(SelectedFactory==null)SelectedFactory=previous.SelectedFactory;
                if(String.IsNullOrWhiteSpace(ProductBrand))ProductBrand=previous.ProductBrand;
            }
            if(!String.IsNullOrWhiteSpace(ShopName))ShopReason=null;
        }
        internal static string Reason(string status,string otherwise){
            return status==SellerLookup.Blocked||status==SellerLookup.Login||status=="需平台验证"||status=="待登录"?"平台验证":
                status=="平台不提供"||status=="选择器未命中"?status:(status??"").Contains("超时")?"超时":otherwise;
        }
        internal static bool IsPromotion(string name){return Regex.IsMatch(name??"",@"企业会员|会员专享|新人专享|\d\s*元|领取优惠|满减|限时抢|更多优惠|一站式采购");}
        internal bool NeedsRefresh(int store){return String.IsNullOrWhiteSpace(ShopName)||IsPromotion(ShopName)||
            store==3&&String.IsNullOrWhiteSpace(PlatformCompany);}
        public SellerDetails(){LookupStatus="未查";FactoryJudgement="不确定";}
        internal string[] Badges {get{return (ShopBadges??"").Split(new[]{'|'},StringSplitOptions.RemoveEmptyEntries);}}
        internal XElement Xml(){return new XElement("seller",new XAttribute("shopName",ShopName??""),new XAttribute("shopKind",ShopKind??""),
            new XAttribute("shopBadges",ShopBadges??""),new XAttribute("companyName",CompanyName??""),new XAttribute("sourceHint",SourceHint??""),
            new XAttribute("lookupStatus",LookupStatus),new XAttribute("lookupQuery",LookupQuery??""),new XAttribute("resolvedCompany",ResolvedCompany??""),
            new XAttribute("resolveBasis",ResolveBasis??""),new XAttribute("equitySummary",EquitySummary??""),new XAttribute("shareholders",Shareholders??""),
            new XAttribute("relatedCompanies",RelatedCompanies??""),new XAttribute("factoryJudgement",FactoryJudgement),new XAttribute("factoryBasis",FactoryBasis??""),
            String.IsNullOrEmpty(DetailGate)?null:new XAttribute("detailGate",DetailGate),
            String.IsNullOrEmpty(PlatformCompany)?null:new XAttribute("platformCompany",PlatformCompany),
            String.IsNullOrEmpty(PlatformCreditCode)?null:new XAttribute("platformCreditCode",PlatformCreditCode),
            String.IsNullOrEmpty(CompanyLevel)?null:new XAttribute("companyLevel",CompanyLevel),
            String.IsNullOrEmpty(ShopReason)?null:new XAttribute("shopReason",ShopReason),
            String.IsNullOrEmpty(CompanyReason)?null:new XAttribute("companyReason",CompanyReason),
            String.IsNullOrEmpty(ProductBrand)?null:new XAttribute("productBrand",ProductBrand));}
        internal static SellerDetails Read(XElement e){
            if(e==null||IsPromotion((string)e.Attribute("shopName")))return null;
            var seller=new SellerDetails{ShopName=(string)e.Attribute("shopName"),
            ShopKind=(string)e.Attribute("shopKind"),ShopBadges=(string)e.Attribute("shopBadges"),
            ShopReason=(string)e.Attribute("shopReason"),CompanyReason=(string)e.Attribute("companyReason"),
            DetailGate=(string)e.Attribute("detailGate")??(((string)e.Attribute("lookupStatus")==SellerLookup.Blocked&&
                ((string)e.Attribute("resolveBasis")??"").Contains("商品详情提示访问异常或需要平台验证"))?SellerLookup.Blocked:null),
            CompanyName=(string)e.Attribute("companyName"),PlatformCompany=(string)e.Attribute("platformCompany"),PlatformCreditCode=(string)e.Attribute("platformCreditCode"),
            CompanyLevel=(string)e.Attribute("companyLevel"),SourceHint=(string)e.Attribute("sourceHint"),
            LookupStatus=((string)e.Attribute("lookupStatus")=="查询中"?null:(string)e.Attribute("lookupStatus"))??"未查",
            LookupQuery=(string)e.Attribute("lookupQuery"),ResolvedCompany=(string)e.Attribute("resolvedCompany"),ResolveBasis=(string)e.Attribute("resolveBasis"),
            EquitySummary=(string)e.Attribute("equitySummary"),Shareholders=(string)e.Attribute("shareholders"),RelatedCompanies=(string)e.Attribute("relatedCompanies"),
            FactoryJudgement=(string)e.Attribute("factoryJudgement")??"不确定",FactoryBasis=(string)e.Attribute("factoryBasis"),
            ProductBrand=(string)e.Attribute("productBrand")};
            if(seller.CompanyLevel==null&&(seller.ResolveBasis??"").StartsWith("1688商品详情可见供应商全称",StringComparison.Ordinal)){
                seller.PlatformCompany=seller.CompanyName;seller.CompanyName=null;seller.CompanyLevel=PlatformDisplay;
                seller.LookupStatus="未查";seller.ResolvedCompany=null;seller.FactoryJudgement=SellerLookup.Unknown;
            }
            return seller;
        }
    }

    internal sealed class Comparison
    {
        internal readonly string Name, Spec;
        internal readonly Offer[,] Prices=new Offer[4,2];
        internal readonly Tuple<string,SellerDetails>[,] UnpricedSellers=new Tuple<string,SellerDetails>[4,2];
        internal readonly SellerDetails[,] SellerRestrictions=new SellerDetails[4,2];
        private readonly Dictionary<Tuple<int,int,string>,SellerDetails> sellers=new Dictionary<Tuple<int,int,string>,SellerDetails>();
        private readonly Dictionary<Tuple<int,int,string>,SellerDetails> sellerFallbacks=new Dictionary<Tuple<int,int,string>,SellerDetails>();
        internal readonly string[] MatchedLinks=new string[4],MatchedTitles=new string[4];
        internal string PddVariant="";
        internal readonly System.Collections.Generic.HashSet<string> RejectedLinks=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        internal readonly DeviceCheck[,] Devices=new DeviceCheck[4,2];
        internal readonly string Root;
        internal string ImageUrl="", ImagePage="",AutoTitle="";
        internal string CatalogTitle="",CatalogPhoto="",CatalogSource="";
        internal int ImageStore=-1, ImageAccount;
        internal bool Picked;
        internal bool SupplierOnly;
        internal Identity Reference=new Identity();
        internal string Terms { get { return (Name+" "+Spec).Trim(); } }
        internal Comparison(string root,string name,string spec) {Root=root;Name=name.Trim();Spec=spec.Trim();}
        private static Tuple<int,int,string> SellerKey(int store,int account,string listing){
            string item=DeviceCheck.Listing(Store.All[store],listing);
            return item==""?null:Tuple.Create(store,account,item);
        }
        internal SellerDetails CachedSeller(int store,int account,string listing){
            var key=SellerKey(store,account,listing);if(key==null)return null;
            SellerDetails seller;
            if(sellers.TryGetValue(key,out seller))return seller;
            var q=Prices[store,account];var observed=UnpricedSellers[store,account];
            return q!=null&&key.Equals(SellerKey(store,account,q.Link))?q.Seller:
                observed!=null&&key.Equals(SellerKey(store,account,observed.Item1))?observed.Item2:null;
        }
        internal void SetSeller(int store,int account,string listing,SellerDetails seller){
            var key=SellerKey(store,account,listing);if(key==null)return;
            seller.KeepKnownNames(CachedSeller(store,account,listing));
            seller.ApplyCompanyPolicy(store);
            sellers[key]=seller;
            var q=Prices[store,account];
            if(q!=null&&key.Equals(SellerKey(store,account,q.Link)))q.Seller=seller;
            else if(key.Equals(SellerKey(store,account,Picked&&ImageStore==store?ImagePage:MatchedLinks[store])))
                UnpricedSellers[store,account]=Tuple.Create(listing,seller);
        }
        internal SellerDetails SellerFallback(int store,int account,string listing){
            if(sellerFallbacks.Count==0||String.IsNullOrEmpty(listing))return null;
            var key=SellerKey(store,account,listing);SellerDetails s;
            return key!=null&&sellerFallbacks.TryGetValue(key,out s)?s:null;
        }
        private void ResetSellerKey(int store,int account,string listing,SellerDetails seller){
            var key=SellerKey(store,account,listing);if(key==null)return;
            if(!SellerDetails.IsPromotion(seller.ShopName)&&(!String.IsNullOrWhiteSpace(seller.ShopName)||!String.IsNullOrWhiteSpace(seller.PlatformCompany)))sellerFallbacks[key]=seller;
            SellerDetails active;
            if(!sellers.TryGetValue(key,out active)||active.LookupStatus!=SellerDetails.Querying)sellers.Remove(key);
        }
        // A new 1688 lookup must establish the seller from this account's current detail.
        internal void BeginSupplierRead(int account){
            UnpricedSellers[3,account]=null;
            SellerRestrictions[3,account]=null;
            if(Prices[3,account]!=null)Prices[3,account].Seller=null;
            foreach(var map in new[]{sellers,sellerFallbacks})
                foreach(var key in map.Keys.Where(k=>k.Item1==3&&k.Item2==account).ToArray())map.Remove(key);
        }
        internal void TraceSeller(int store,int account,string field,string before,string after,string reason,string url,string pageType,string excerpt){
            if(SupplierOnly||store==3)return;
            Uri uri;
            if(Uri.TryCreate(url,UriKind.Absolute,out uri)&&uri.Scheme=="https"){
                string item=DeviceCheck.Listing(Store.All[store],url);
                url=uri.GetComponents(UriComponents.SchemeAndServer|UriComponents.Path,UriFormat.UriEscaped)+(item==""?"":" [item="+item+"]");
            }else url="";
            excerpt=Regex.Replace(excerpt??"",@"[\r\n\t]+"," ");
            excerpt=Regex.Replace(excerpt,@"[\w.+-]+@[\w.-]+\.[\w-]+|\b\d{6,}\b","[已隐藏]");
            if(excerpt.Length>300)excerpt=excerpt.Substring(0,300);
            try{File.AppendAllText(Path.Combine(Root,"seller-trace.log"),String.Join("\t",DateTimeOffset.Now.ToString("o"),Store.All[store].Name,
                account==0?"A":"B",field,(before??"未查")+" → "+after,reason??"",url,pageType??"其他",excerpt)+Environment.NewLine);}
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        internal bool ResetIncompleteSeller(int store,int account){
            bool changed=false;
            var offer=Prices[store,account];
            if(offer!=null&&offer.Seller!=null&&offer.Seller.NeedsRefresh(store)){
                TraceSeller(store,account,"店名/注册公司",offer.Seller.LookupStatus,"重置待补读（保留可用回退值）",null,offer.Link,"详情",null);
                ResetSellerKey(store,account,offer.Link,offer.Seller);
                offer.Seller=null;changed=true;
            }
            var observed=UnpricedSellers[store,account];
            if(observed!=null&&observed.Item2.NeedsRefresh(store)){
                ResetSellerKey(store,account,observed.Item1,observed.Item2);
                UnpricedSellers[store,account]=null;changed=true;
            }
            return changed;
        }
        internal void ClearQuotes()
        {
            Array.Clear(Prices,0,Prices.Length);
            Array.Clear(UnpricedSellers,0,UnpricedSellers.Length);
            Array.Clear(SellerRestrictions,0,SellerRestrictions.Length);
            sellers.Clear();
            sellerFallbacks.Clear();
            Array.Clear(MatchedLinks,0,4);Array.Clear(MatchedTitles,0,4);
            RejectedLinks.Clear();AutoTitle="";PddVariant="";
            Array.Clear(Devices,0,Devices.Length);
            CatalogTitle=CatalogPhoto=CatalogSource="";
        }
        private string dataFile;
        private bool selectionRecorded;
        private string DataFile {
            get {
                if(dataFile==null)using(var sha=SHA256.Create())dataFile=Path.Combine(Root,"products",
                    BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Name+"\n"+Spec))).Replace("-","")+".xml");
                return dataFile;
            }
        }
        private void RememberSelection(){
            // Name and Spec are immutable. Subsequent quotes only change the
            // product file, and a late reply must not reselect an old item.
            if(selectionRecorded)return;
            Write(Path.Combine(Root,"last-product.xml"),new XElement("last",new XAttribute("name",Name),new XAttribute("spec",Spec)));
            selectionRecorded=true;
        }
        internal static void Write(string path,XElement contents)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            contents.Save(tmp);
            if(File.Exists(path)) File.Replace(tmp,path,null); else File.Move(tmp,path);
        }
        internal void Save()
        {
            // A supplier search is transient, including manual choices and late callbacks.
            if(SupplierOnly)return;
            var xml=new XElement("product",new XAttribute("name",Name),new XAttribute("spec",Spec));
            xml.Add(Reference.Xml("reference"));
            if(AutoTitle!="")xml.Add(new XElement("autoTitle",AutoTitle));
            for(int i=0;i<4;i++)if(!String.IsNullOrEmpty(MatchedLinks[i]))
                  xml.Add(new XElement("matched",new XAttribute("store",i),i==2?new XAttribute("variant",PddVariant):null,new XElement("url",MatchedLinks[i]),new XElement("title",MatchedTitles[i])));
            if(ImageStore>=0) xml.Add(new XElement("visual",new XAttribute("store",ImageStore),new XAttribute("account",ImageAccount),
                new XAttribute("selected",Picked),new XElement("page",ImagePage),new XElement("image",ImageUrl)));
            if(Picked&&ImageStore==1&&CatalogTitle!="")xml.Add(new XElement("catalogMetadata",
                new XAttribute("item",DeviceCheck.Listing(Store.All[1],ImagePage)),new XAttribute("source",CatalogSource),
                new XElement("title",CatalogTitle),new XElement("image",CatalogPhoto)));
            for(int i=0;i<4;i++) for(int j=0;j<2;j++) {
                if(Devices[i,j]!=null) xml.Add(Devices[i,j].ToXml(i,j));
                var restriction=SellerRestrictions[i,j];
                if(i!=3&&restriction!=null)xml.Add(new XElement("sellerRestriction",new XAttribute("store",i),new XAttribute("account",j),restriction.Xml()));
                var observed=UnpricedSellers[i,j];
                if(i!=3&&observed!=null&&(Prices[i,j]==null||Prices[i,j].Seller==null))xml.Add(new XElement("observedSeller",new XAttribute("store",i),new XAttribute("account",j),new XAttribute("url",observed.Item1),observed.Item2.Xml()));
                var q=Prices[i,j]; if(q==null) continue;
                xml.Add(new XElement("offer",new XAttribute("store",i),new XAttribute("account",j),new XAttribute("price",q.Amount),
                    new XAttribute("basis",q.Basis),new XAttribute("time",q.At),new XAttribute("termsChecked",q.TermsChecked),new XAttribute("match",q.MatchNote??""),
                    q.Route==null?null:new XAttribute("route",q.Route),i==3||q.Seller==null?null:q.Seller.Xml(),
                    q.Identity.Xml("identity"),new XElement("title",q.Name),new XElement("url",q.Link)));
            }
            Write(DataFile,xml);
            RememberSelection();
        }
        // Different suppliers often reuse the same listing title and photo.
        // Do not reuse the storage key of an unrelated saved comparison.
        internal static string ImageResultName(string root,string title,string spec,string detail){
            string id=DeviceCheck.Listing(Store.All[3],detail);
            if(id=="")throw new ArgumentException("未能确认 1688 商品编号。");
            var prior=Open(root,title,spec,true);
            if(!File.Exists(prior.DataFile)||(prior.Picked&&prior.ImageStore==3&&Store.SameDetail(Store.All[3],prior.ImagePage,detail)))
                return title;
            return title+" · 1688 "+id;
        }
        internal static Comparison Open(string root,string name,string spec,bool restoring=false)
        {
            var d=new Comparison(root,name,spec);
            if(File.Exists(d.DataFile)) {
                var xml=XElement.Load(d.DataFile);
                // Ignore pre-update supplier-only files, even if the user starts a
                // normal comparison for the same title later.
                if((string)xml.Attribute("scope")=="supplier"){
                    if(restoring)d.SupplierOnly=true;else d.RememberSelection();
                    return d;
                }
                d.Reference=Identity.Read(xml.Element("reference"));
                d.AutoTitle=(string)xml.Element("autoTitle")??"";
                foreach(var row in xml.Elements("matched")){
                    int i=(int?)row.Attribute("store")??-1;
                    if(i<0||i>=4)continue;
                    string link=Store.DetailAddress(Store.All[i],(string)row.Element("url"));
                    if(link==null)continue;
                    if(i==2){d.PddVariant=(string)row.Attribute("variant")??"";if(d.PddVariant=="")continue;}
                    d.MatchedLinks[i]=link;d.MatchedTitles[i]=(string)row.Element("title")??"";
                }
                var visual=xml.Element("visual");
                if(visual!=null){
                    int store=(int)visual.Attribute("store"),account=(int)visual.Attribute("account");Uri uri;
                    string page=(string)visual.Element("page"),photo=(string)visual.Element("image")??"";
                    if(store>=0&&store<4&&account>=0&&account<2&&Store.TryLink(page,out uri)&&Store.For(uri)==Store.All[store]){
                        d.ImageStore=store;d.ImageAccount=account;d.ImagePage=uri.AbsoluteUri;d.Picked=(bool)visual.Attribute("selected");
                        if(Store.All[store].AllowsPhoto(photo))d.ImageUrl=photo;
                    }
                }
                var metadata=xml.Element("catalogMetadata");
                if(metadata!=null&&d.Picked&&d.ImageStore==1&&(string)metadata.Attribute("item")==DeviceCheck.Listing(Store.All[1],d.ImagePage)){
                    d.CatalogTitle=(string)metadata.Element("title")??"";d.CatalogSource=(string)metadata.Attribute("source")??"";
                    string photo=(string)metadata.Element("image");if(Store.All[1].AllowsPhoto(photo))d.CatalogPhoto=photo;
                }
                foreach(var e in xml.Elements("offer")) {
                    int i=(int)e.Attribute("store"), j=(int)e.Attribute("account");
                    if(i<0||i>=4||j<0||j>1) continue;
                    d.Prices[i,j]=new Offer {Amount=(decimal)e.Attribute("price"),Basis=(string)e.Attribute("basis"),At=(string)e.Attribute("time"),
                        Name=(string)e.Element("title"),Link=(string)e.Element("url"),MatchNote=(string)e.Attribute("match")??"旧记录待复核",
                        Route=(string)e.Attribute("route"),Identity=Identity.Read(e.Element("identity")),Seller=i==3?null:SellerDetails.Read(e.Element("seller")),
                        TermsChecked=(bool?)e.Attribute("termsChecked")??false};
                    var seller=d.Prices[i,j].Seller;
                    if(seller!=null)seller.ApplyCompanyPolicy(i);
                }
                foreach(var e in xml.Elements("devices")) {
                    int i=(int?)e.Attribute("store")??-1,j=(int?)e.Attribute("account")??-1;
                    if(i>=0&&i<4&&j>=0&&j<2) d.Devices[i,j]=DeviceCheck.Read(e,Store.All[i]);
                }
                foreach(var e in xml.Elements("observedSeller")){
                    int i=(int?)e.Attribute("store")??-1,j=(int?)e.Attribute("account")??-1;
                    if(i==3)continue;
                    string url=(string)e.Attribute("url");var seller=SellerDetails.Read(e.Element("seller"));
                    if(i>=0&&i<4&&j>=0&&j<2&&seller!=null&&Store.DetailAddress(Store.All[i],url)!=null){
                        seller.ApplyCompanyPolicy(i);
                        d.UnpricedSellers[i,j]=Tuple.Create(url,seller);
                    }
                }
                foreach(var e in xml.Elements("sellerRestriction")){
                    int i=(int?)e.Attribute("store")??-1,j=(int?)e.Attribute("account")??-1;
                    if(i>=0&&i<3&&j>=0&&j<2){
                        var seller=SellerDetails.Read(e.Element("seller"));
                        if(seller!=null){seller.CompanyPublicInfo=null;seller.SelectedFactory=null;seller.ProductBrand=null;d.SellerRestrictions[i,j]=seller;}
                    }
                }
            }
            if(restoring)d.selectionRecorded=true;else d.RememberSelection();
            return d;
        }
        internal static Comparison Last(string root)
        {
            string path=Path.Combine(root,"last-product.xml");
            if(!File.Exists(path)) return null;
            var xml=XElement.Load(path);var last=Open(root,(string)xml.Attribute("name"),(string)xml.Attribute("spec"),true);
            return last.SupplierOnly?null:last;
        }
        internal static string Now() {return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");}
    }

    internal sealed class Phones
    {
        internal string A="", B="";
        private static readonly byte[] Salt=Encoding.UTF8.GetBytes("TwinShop local phones 1");
        internal static bool Valid(string s) {return String.IsNullOrEmpty(s)||Regex.IsMatch(s,@"^1[0-9]{10}$");}
        internal static Phones Load(string root)
        {
            string path=Path.Combine(root,"accounts.xml");
            if(!File.Exists(path)) return new Phones();
            var bytes=Convert.FromBase64String(XElement.Load(path).Value);
            string[] values=Encoding.UTF8.GetString(ProtectedData.Unprotect(bytes,Salt,DataProtectionScope.CurrentUser)).Split('\n');
            return new Phones {A=values[0],B=values[1]};
        }
        internal void Save(string root)
        {
            var data=ProtectedData.Protect(Encoding.UTF8.GetBytes(A+"\n"+B),Salt,DataProtectionScope.CurrentUser);
            Comparison.Write(Path.Combine(root,"accounts.xml"),new XElement("protected",Convert.ToBase64String(data)));
        }
    }
}
