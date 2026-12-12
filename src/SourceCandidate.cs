using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TwinShop
{
    // A discovery result is never a four-platform Offer. A listing name can
    // group cards, but only the corresponding detail may identify a company.
    internal sealed class SourceCandidate : IDisposable
    {
        internal const int VisibleCount=3, MaxDetails=5, MaxPhotos=40;
        internal readonly ShopPane.Observation Item;
        internal readonly int Position;
        internal readonly string Listed,Key,Clue;
        internal readonly int Initial;
        internal readonly bool TradeName;
        internal string Link,Stage="待核对",Issue;
        internal int? Distance;
        internal System.Drawing.Bitmap Thumbnail;
        internal ShopPane.Observation Detail;
        internal FactoryCard Card;
        internal bool Rejected,Checked,Pending,FromDetail;
        internal string Price="—",PriceKind="价格待核",PriceHelp="";
        internal string Name {get{return Card!=null?Card.Company:Listed.Length==0?"供应商待识别":Listed;}}
        internal static string NameKey(string name){
            return Regex.Replace((name??"").Normalize(NormalizationForm.FormKC),@"\s+","").ToUpperInvariant();
        }
        private static readonly Regex Audit=new Regex(@"^(?:实地验厂|深度验厂|已验厂|验厂通过|工厂已验厂)$");
        private static readonly Regex Mark=new Regex(@"^(?:生产厂家|生产型企业|超级工厂|源头工厂|实力工厂)$");
        private static readonly Regex Maker=new Regex(@"(?:制造厂|制品厂|加工厂|工厂|厂)(?:\(个体工商户\))?$|制造|生产加工|实业|工贸|制品");
        private static readonly Regex Sales=new Regex(@"商贸|贸易|电子商务|电商|经销|批发部|供应链|代理商|商行|销售中心");
        private static readonly Regex Generic=new Regex(@"厂家直销|源头厂家|源头工厂|厂家|工厂|定制|专用|现货|直销|批发|供应|同款|热销|包邮|新款|跨境|商贸|贸易|旗舰店|有限公司|有限责任公司|生产|制造|加工|销售|正品|通用|集团");
        private static readonly Regex Token=new Regex(@"[\u3400-\u9fff]{2,}|[a-z0-9]{2,}",RegexOptions.IgnoreCase);
        private static readonly Regex Model=new Regex(@"(?<![a-z0-9])[a-z]{1,10}[-_]?\d{2,}[a-z0-9]*(?![a-z0-9])",RegexOptions.IgnoreCase);
        private static HashSet<string> Words(string text){
            var words=new HashSet<string>();
            foreach(Match m in Token.Matches(Generic.Replace(NameKey(text)," "))){
                if(m.Value[0]<0x3400)words.Add(m.Value);
                else for(int j=1;j<m.Length;j++)words.Add(m.Value.Substring(j-1,2));
            }
            return words;
        }
        internal static bool Relevant(string query,string variant,string title){
            if(String.IsNullOrWhiteSpace(title))return false;
            var wanted=(query+" "+variant).Trim();
            if(Regex.IsMatch(title,@"(?:仅售|单卖|单独售卖|不含主机)(?:配件|外壳|接收器|杯盖|替换件)|空包装|维修服务")&&
               !Regex.IsMatch(wanted,@"配件|外壳|接收器|杯盖|替换件|包装|维修"))return false;
            if(wanted.Length==0)return true;
            if(Identity.Compare(null,wanted,null,title).StartsWith("排除",StringComparison.Ordinal))return false;
            string[] models=Model.Matches(wanted.ToLowerInvariant()).Cast<Match>().Select(x=>x.Value.Replace("-","").Replace("_","")).Distinct().ToArray();
            if(models.Length==1){
                var seen=Model.Matches(title.ToLowerInvariant()).Cast<Match>().Select(x=>x.Value.Replace("-","").Replace("_","")).ToArray();
                if(seen.Length>0&&!seen.Contains(models[0]))return false;
            }
            return true;
        }
        internal SourceCandidate(ShopPane.Observation item,int pos,string query){
            Item=item;Position=pos;Listed=item.seller==null?"":(item.seller.ShopName??"").Trim();Key=NameKey(Listed);
            Link=Store.DetailAddress(Store.All[3],item.url);
            string kind=item.seller==null?"":item.seller.ShopKind??"";
            TradeName=Sales.IsMatch(Key);
            int origin=0;
            if(Audit.IsMatch(kind)){origin=42;Clue=kind;}
            else if(Mark.IsMatch(kind)){origin=29;Clue=kind;}
            else if(Maker.IsMatch(Key)){origin=13;Clue="厂名线索";}
            else if(TradeName)Clue="经销线索";
            var terms=Words(query);
            var names=Words(Listed);
            var product=Words(item.title);
            int common=names.Count(product.Contains);
            if(String.IsNullOrEmpty(Clue)&&common>0)Clue="名称与商品相关";
            Initial=origin+(TradeName?-21:0)+(Key.Length==0?-20:0)+Math.Min(12,common*6)+
                (terms.Count==0?0:Math.Min(23,23*terms.Count(product.Contains)/terms.Count))+
                Math.Max(0,14-pos);
            SetHint(item.hint);
        }
        internal int Priority{
            get{
                int n=Initial+(Distance.HasValue?(Distance<8?48:Distance<26?26:Distance>=48?-42:0):0);
                if(Rejected)return -1000;
                if(Card==null)return Checked?n-40:n;
                var p=Card.Profile;
                if(p!=null&&(p.CodeMismatch(Card.Seller)||p.Conflict))return -950;
                if(Card.GradeLabel=="D级")return -900;
                if(Card.GradeLabel=="C级")return n-90;
                if(Card.GradeLabel=="A级"||Card.GradeLabel=="B级"){
                    n+=Card.GradeLabel=="A级"?160:100;
                    if(IndustryMatch())n+=35;
                }
                if(Card.Seller.Badges.Any(Audit.IsMatch))n+=16;
                return n;
            }
        }
        // Restrict a product clue to a manufacturing clause. A sales clause
        // elsewhere in the same registration does not establish production.
        internal bool IndustryMatch(){
            if(Card==null||Card.Profile==null||!FactoryEvidence)return false;
            var product=Words(Item.title);
            var groups=new[]{"文具|订书|订钉|装订|签字笔|铅笔|圆珠笔","保温杯|杯壶|水杯|保温瓶|保温容器|金属制日用品",
                "鼠标|键盘|计算机外围设备|计算机外设","化妆品|爽肤水|乳液|精华液|护肤品","鞋靴|鞋业|运动鞋|鞋制造"};
            foreach(string part in Regex.Split(Card.Profile.Scope??"",@"[。；;，,]")){
                if(!SellerLookup.ProductionScope(part))continue;
                if(Words(part).Overlaps(product)||groups.Any(g=>Regex.IsMatch(Item.title,g)&&Regex.IsMatch(part,g)))return true;
            }
            return false;
        }
        internal bool Eligible {
            get{
                if(Rejected)return false;
                if(Card==null)return Key.Length!=0;
                if(Card.GradeLabel=="C级"||Card.GradeLabel=="D级")return false;
                var p=Card.Profile;
                return p==null||!p.Conflict&&!p.CodeMismatch(Card.Seller);
            }
        }
        internal bool FactoryEvidence {get{return Card!=null&&(Card.GradeLabel=="A级"||Card.GradeLabel=="B级");}}
        internal string Reason {
            get{
                if(!String.IsNullOrEmpty(Issue))return Issue;
                if(Card!=null&&!Card.Loading){
                    if(FactoryEvidence){
                        bool audited=Card.Seller.Badges.Any(Audit.IsMatch);
                        string basis=IndustryMatch()?"经营范围含相关制造":"经营范围含生产";
                        return audited?"有验厂标识 · "+basis:basis+" · 待验厂";
                    }
                    if(Card.GradeLabel=="C级")return "仅见销售范围";
                    if(Card.GradeLabel=="D级")return "企业登记风险";
                    if(Card.Profile!=null&&Card.Profile.CodeMismatch(Card.Seller))return "信用代码不符";
                    if(Card.Profile!=null)return "自有生产待核";
                }
                return Stage;
            }
        }
        internal string Evidence{
            get{
                var reasons=new List<string>();
                if(Distance.HasValue)reasons.Add(PhotoSignature.Description(Distance.Value));
                if(!String.IsNullOrEmpty(Clue))reasons.Add(Clue);
                if(!String.IsNullOrEmpty(Reason))reasons.Add(Reason);
                return String.Join(" · ",reasons);
            }
        }
        private static string Money(decimal amount){return amount.ToString("0.00",CultureInfo.InvariantCulture);}
        private void SetHint(ShopPane.PriceHint hint,bool detail=false){
            decimal low,high;
            if(hint==null||!DeviceCheck.TryAmount(hint.low,out low))return;
            high=low;
            if(!String.IsNullOrEmpty(hint.high)&&(!DeviceCheck.TryAmount(hint.high,out high)||high<low))return;
            FromDetail=detail;
            Price="¥"+Money(low)+(high>low?"–"+Money(high):"");
            PriceKind=hint.kind+(String.IsNullOrEmpty(hint.minimum)?"":" · "+hint.minimum+"起");
            PriceHelp=PriceKind+"，尚未确认同规格到手价";
        }
        internal void UseDetail(ShopPane.Observation detail,string variant){
            Detail=detail;
            decimal amount;
            if(detail.status=="商品不可售"){
                Rejected=true;Price="—";PriceKind=Issue=detail.status;PriceHelp="";return;
            }
            if(detail.status=="详情参考"&&DeviceCheck.TryAmount(detail.amount,out amount)&&
               (String.IsNullOrWhiteSpace(variant)||!String.IsNullOrWhiteSpace(detail.variant))){
                FromDetail=true;Price="¥"+Money(amount);
                PriceKind=String.IsNullOrEmpty(detail.variant)?"详情参考":"指定规格";
                PriceHelp=PriceKind+" "+detail.variant+"，未核结算条件";
            }else if(detail.hint!=null)SetHint(detail.hint,true);
        }
        internal static IEnumerable<SourceCandidate> Distinct(IEnumerable<SourceCandidate> items,bool preferDetails=false){
            var seen=new HashSet<string>();
            var links=new HashSet<string>();
            var codes=new HashSet<string>();
            // The final order must never let a list-only supplier displace a
            // verified merchant even when a catalogue image is an exact match.
            foreach(var c in items.OrderByDescending(v=>preferDetails&&v.Card!=null)
                .ThenByDescending(v=>v.Priority).ThenBy(v=>v.Position)){
                string key=c.Card==null?c.Key:NameKey(c.Card.Company);
                string listing=c.Link==null?"":DeviceCheck.Listing(Store.All[3],c.Link);
                string code=c.Card==null?"":c.Card.Seller.PlatformCreditCode??"";
                if(key!=""&&seen.Contains(key)||listing!=""&&links.Contains(listing)||code!=""&&codes.Contains(code))continue;
                if(key!="")seen.Add(key);
                if(listing!="")links.Add(listing);
                if(code!="")codes.Add(code);
                yield return c;
            }
        }
        public void Dispose(){if(Thumbnail!=null){Thumbnail.Dispose();Thumbnail=null;}}
    }
}
