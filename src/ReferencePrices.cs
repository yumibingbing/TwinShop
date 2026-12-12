using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace TwinShop
{
    internal sealed class ReferencePrice
    {
        internal string Text, Evidence, Title="",Photo="";
        internal bool Priced;
        internal DateTime Fetched=DateTime.UtcNow;
    }

    // Only public item IDs and barcodes leave the application. WebView sessions are independent.
    internal sealed class ReferencePrices
    {
        internal const string Trial="速 API（免 Key 测试）", Catalog="淘客易", History="Open Prices";
        internal readonly string Token=(Environment.GetEnvironmentVariable("TWINSHOP_TKY_TOKEN")??"").Trim();
        internal string TaoProvider {get{return Token==""?Trial:Catalog;}}
        private static readonly Lazy<HttpClient> Client=new Lazy<HttpClient>(()=>new HttpClient(new HttpClientHandler{
            UseCookies=false,AllowAutoRedirect=false,AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate,
            SslProtocols=System.Security.Authentication.SslProtocols.Tls12
        }){Timeout=TimeSpan.FromSeconds(16),MaxResponseContentBufferSize=512*1024});
        private readonly Dictionary<string,ReferencePrice> cache=new Dictionary<string,ReferencePrice>();
        private readonly Dictionary<string,Task<ReferencePrice>> pending=new Dictionary<string,Task<ReferencePrice>>();
        private readonly HttpClient http;
        internal ReferencePrices(HttpClient client=null){http=client;}

        internal static string TaoLink(Comparison product)
        {
            if(product==null)return "";
            var market=Store.All[1];string link="";
            if(product.Picked&&product.ImageStore==1)link=product.ImagePage;
            else{
                var a=product.Prices[1,0];var b=product.Prices[1,1];
                if(a!=null&&b!=null&&Store.SameDetail(market,a.Link,b.Link))link=a.Link;
                else if(a!=null&&a.Confirmed&&b==null)link=a.Link;
                else if(b!=null&&b.Confirmed&&a==null)link=b.Link;
            }
            string id=DeviceCheck.Listing(market,link);Uri uri;
            if(id.Length==0||!Store.TryLink(link,out uri))return "";
            return (uri.IdnHost.EndsWith(".tmall.com",StringComparison.OrdinalIgnoreCase)?
                "https://detail.tmall.com/item.htm?id=":"https://item.taobao.com/item.htm?id=")+id;
        }
        internal ReferencePrice Recent(string key)
        {
            ReferencePrice result;
            return cache.TryGetValue(key,out result)&&DateTime.UtcNow-result.Fetched<TimeSpan.FromMinutes(5)?result:null;
        }
        internal bool Busy(string key){return pending.ContainsKey(key);}
        internal Task<ReferencePrice> Get(string provider,string id)
        {
            string key=provider+"|"+id;
            Task<ReferencePrice> job;if(pending.TryGetValue(key,out job))return job;
            var saved=Recent(key);if(saved!=null&&saved.Priced)return Task.FromResult(saved);
            job=Read(provider,id);pending[key]=job;return Finish(key,job);
        }
        private async Task<ReferencePrice> Finish(string key,Task<ReferencePrice> job)
        {
            try{var value=await job;
                if(cache.Count>=100&&!cache.ContainsKey(key))cache.Remove(cache.OrderBy(x=>x.Value.Fetched).First().Key);
                cache[key]=value;return value;
            }finally{pending.Remove(key);}
        }
        private static Dictionary<string,object> Object(object value){return value as Dictionary<string,object>;}
        private static object Field(Dictionary<string,object> obj,string key){
            object value;return obj!=null&&obj.TryGetValue(key,out value)?value:null;
        }
        private static string Str(Dictionary<string,object> obj,string key){return Convert.ToString(Field(obj,key),CultureInfo.InvariantCulture);}
        private static ReferencePrice Message(string text){return new ReferencePrice{Text=text,Evidence=text};}
        private async Task<ReferencePrice> Read(string provider,string id){
            try{
                string url;
                if(provider==History)url="https://prices.openfoodfacts.org/api/v1/prices?location__osm_address_country_code=CN&currency=CNY&size=1&order_by=-date&product_code="+Uri.EscapeDataString(id);
                else if(provider==Catalog)url="https://www.tky.com/openapi/v1/goods/byitem/"+DeviceCheck.Listing(Store.All[1],id);
                else url="https://suapi.net/api/taobao/shopinfo?url="+Uri.EscapeDataString(id);
                using(var request=new HttpRequestMessage(HttpMethod.Get,url)){
                    request.Headers.UserAgent.ParseAdd("TwinShopDesk/1.0");
                    if(provider==Catalog)request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",Token);
                    using(var response=await (http??Client.Value).SendAsync(request)){
                        if(!response.IsSuccessStatusCode){
                            int code=(int)response.StatusCode;
                            return Message(code==401||code==403?"授权未通过":code==404?"未收录此商品":code==429?"已达限额，稍后重试":"服务暂不可用（HTTP "+code+"）");
                        }
                        var payload=await response.Content.ReadAsStringAsync();
                        return Parse(provider,id,payload);
                    }
                }
            }catch(TaskCanceledException){return Message("请求超时，可重试");}
             catch(HttpRequestException){return Message("连接失败，可重试");}
             catch(Exception){return Message("响应无法核实");}
        }
        internal static ReferencePrice Parse(string provider,string id,string json){
            var root=Object(new JavaScriptSerializer().DeserializeObject(json));
            Dictionary<string,object> row;string title,amount,extra="";
            if(provider==History){
                var items=Field(root,"items") as object[];
                if(items==null)return Message("响应格式有变");
                if(items.Length==0)return Message("未收录该条码的中国人民币历史价");
                row=Object(items[0]);DateTime date;
                if(Identity.Barcode(id)==""||Identity.Barcode(Str(row,"product_code"))!=Identity.Barcode(id)||Str(row,"currency")!="CNY"||
                    Str(Object(Field(row,"location")),"osm_address_country_code")!="CN"||Str(row,"type")!="PRODUCT"||
                    !DateTime.TryParseExact(Str(row,"date"),"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out date))return Message("历史记录与查询条件不符");
                amount=Str(row,"price");title="条码 "+id;
                string unit=Str(row,"price_per");extra=(unit==""?"":" / "+unit)+" · "+date.ToString("yyyy-MM-dd");
                if(Field(row,"price_is_discounted") is bool&&(bool)Field(row,"price_is_discounted"))extra+=" · 促销";
            }else{
                bool trial=provider==Trial;
                if(Str(root,"code")!=(trial?"200":"0"))return Message("服务未返回该商品报价");
                var data=Object(Field(root,"data"));row=trial?Object(Field(data,"shop")):data;
                if(!trial){
                    string wanted=DeviceCheck.Listing(Store.All[1],id),returned=DeviceCheck.Listing(Store.All[1],Str(row,"itemlink"));
                    if(wanted==""||returned!=wanted)return Message("返回的商品编号无法核对");
                    DateTime expiry;
                    if(DateTime.TryParse(Str(row,"validuntil"),CultureInfo.InvariantCulture,DateTimeStyles.None,out expiry)&&
                        expiry<DateTime.UtcNow.AddHours(8))return Message("收录的优惠已过期");
                }
                amount=Str(row,"price");title=Str(row,"title");
                if(String.IsNullOrWhiteSpace(title))return Message("缺少商品标题");
                extra=trial?" · 商品级":" · 活动到手参考";
            }
            decimal price;if(!DeviceCheck.TryAmount(amount,out price))return Message("缺少有效人民币金额");
            var result=new ReferencePrice{Priced=true};
            result.Text="¥"+price.ToString("0.##",CultureInfo.InvariantCulture)+extra;
            if(provider!=History){
                result.Title=title.Trim();if(result.Title.Length>200)result.Title=result.Title.Substring(0,200);
                string photo=provider==Trial?Str(Object(Field(row,"image")),"PictUrl"):Str(row,"mainimage");
                if(Store.All[1].AllowsPhoto(photo))result.Photo=photo;
            }
            result.Evidence=provider+"   "+result.Text+"\n"+title+"\n"+id+"   查询于 "+result.Fetched.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
            return result;
        }
    }

    internal sealed partial class CompareBoard
    {
        private readonly ReferencePrices references;
        private Comparison searchedFromReference;
        private ReferencePrice SelectedTaoReference(){
            if(Product==null||!Product.Picked||Product.ImageStore!=1)return null;
            var id=DeviceCheck.Listing(Store.All[1],Product.ImagePage);
            if(id.Length==0||Product.Name!=Store.All[1].Name+"商品 "+id)return null;
            var result=references.Recent(references.TaoProvider+"|"+ReferencePrices.TaoLink(Product));
            return result!=null&&result.Priced?result:null;
        }
        private string ProductTitle(){
            return Product.AutoTitle!=""?Product.AutoTitle:Product.CatalogTitle==""?Product.Name:Product.CatalogTitle;
        }
        private void ReferenceInputs(out string tao,out string code){
            tao=ReferencePrices.TaoLink(Product);
            code=Product==null?"":(Product.Reference.gtin??"").Trim();
            if(Identity.Barcode(code)=="")code="";
        }
        private void DrawReferences(){
            if(referenceButton==null||referenceText==null)return;
            string tao,code;ReferenceInputs(out tao,out code);
            var lines=new List<string>();var details=new List<string>();bool busy=false;
            foreach(var entry in new[]{new[]{references.TaoProvider,tao},new[]{ReferencePrices.History,code}}){
                if(entry[1]=="")continue;
                string key=entry[0]+"|"+entry[1];var result=references.Recent(key);
                bool loading=references.Busy(key);busy|=loading;
                lines.Add((entry[0]==ReferencePrices.History?"条码历史价":"淘宝接口参考")+" · "+entry[0]+"   "+(loading?"查询中…":result==null?"待查询":result.Text));
                if(result!=null)details.Add(result.Evidence);
            }
            referenceText.Text=String.Join("\n",lines);
            referenceButton.Enabled=lines.Count>0&&!busy;
            SetTip(referenceText,details.Count>0?String.Join("\n",details):referenceText.Text);
            string hint=lines.Count==0?"需淘宝商品链接或有效商品条码":"按公开商品编号或条码查询。淘宝免 Key 服务仅供测试。";
            referenceButton.AccessibleDescription=hint;SetTip(referenceButton,hint);
            FitCard();
        }
        internal async Task FetchReferences(){
            string tao,code;ReferenceInputs(out tao,out code);var jobs=new List<Task>();
            if(tao!="")jobs.Add(RefreshReference(references.TaoProvider,tao));
            if(code!="")jobs.Add(RefreshReference(ReferencePrices.History,code));
            DrawReferences();await Task.WhenAll(jobs);
        }
        private async void RefreshAutomaticReferences(){
            string tao,code;ReferenceInputs(out tao,out code);
            var jobs=new List<Task>();
            if(code!=""&&references.Recent(ReferencePrices.History+"|"+code)==null)jobs.Add(RefreshReference(ReferencePrices.History,code));
            if(tao!=""&&references.Token!=""&&references.Recent(ReferencePrices.Catalog+"|"+tao)==null)jobs.Add(RefreshReference(ReferencePrices.Catalog,tao));
            DrawReferences();await Task.WhenAll(jobs);
        }
        private async Task RefreshReference(string provider,string id){
            await references.Get(provider,id);if(closing)return;
            var result=SelectedTaoReference();
            if(provider==references.TaoProvider&&id==ReferencePrices.TaoLink(Product)&&result!=null&&searchedFromReference!=Product){
                searchedFromReference=Product;
                Product.CatalogTitle=result.Title;Product.CatalogPhoto=result.Photo;Product.CatalogSource=provider;
                try{Product.Save();}catch(Exception ex){Notice("本次商品信息未能写入本机 · "+ex.Message);}
                for(int i=0;i<4;i++)if(i!=1)RepeatActiveSearches(i);
            }
            Draw();
        }
    }
}
