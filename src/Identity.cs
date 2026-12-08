using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace TwinShop
{
    // Identifiers here describe the retail variant. A marketplace's local SKU is never a GTIN.
    internal sealed class Identity
    {
        public string gtin {get;set;}
        public string brand {get;set;}
        public string model {get;set;}
        public string color {get;set;}
        public string size {get;set;}
        public string pack {get;set;}
        internal XElement Xml(string tag)
        {
            return new XElement(tag,new XAttribute("gtin",gtin??""),new XAttribute("brand",brand??""),new XAttribute("model",model??""),
                new XAttribute("color",color??""),new XAttribute("size",size??""),new XAttribute("pack",pack??""));
        }
        internal static Identity Read(XElement x)
        {
            if(x==null)return new Identity();
            return new Identity{gtin=(string)x.Attribute("gtin"),brand=(string)x.Attribute("brand"),model=(string)x.Attribute("model"),
                color=(string)x.Attribute("color"),size=(string)x.Attribute("size"),pack=(string)x.Attribute("pack")};
        }
        internal static string Barcode(string input)
        {
            string s=(input??"").Trim();
            if(!Regex.IsMatch(s,@"^(?:[0-9]{8}|[0-9]{12,14})$")||s.All(c=>c=='0'))return "";
            int sum=0,weight=3;for(int i=s.Length-2;i>=0;i--){sum+=(s[i]-'0')*weight;weight=4-weight;}
            return (10-sum%10)%10==s[s.Length-1]-'0'?s.PadLeft(14,'0'):"";
        }
        private static string Key(string value){return Regex.Replace((value??"").Normalize(NormalizationForm.FormKC).ToLowerInvariant(),@"\s+","");}
        private static string Volume(string title)
        {
            var units=Regex.Matches(title,@"(?<![\d.])(\d+(?:\.\d+)?)\s*(ml|毫升|升|l)(?![a-z])",RegexOptions.IgnoreCase)
                .Cast<Match>().Select(m=>{decimal n;return Decimal.TryParse(m.Groups[1].Value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out n)&&n<10000000?
                    (n*(m.Groups[2].Value.Equals("l",StringComparison.OrdinalIgnoreCase)||m.Groups[2].Value=="升"?1000:1)).ToString("0.###",CultureInfo.InvariantCulture):"";})
                .Distinct().ToArray();
            return units.Length==1?units[0]:"";
        }
        private static string Count(string text){
            if(Regex.IsMatch(text,@"单[只件瓶支包装]|单个装"))return "1";
            var m=Regex.Match(text,@"(?:\d\s*(?:ml|l|g|kg|毫升|升|克|千克)\s*[x×*]\s*(\d+)(?![\d.])|(\d+)\s*(?:瓶|支|个|件|只|包)(?:装|套装))",RegexOptions.IgnoreCase);
            return m.Success?(m.Groups[1].Success?m.Groups[1].Value:m.Groups[2].Value):"";
        }
        private const string ColourPattern=@"([黑白红蓝绿粉银金灰紫])色?([黑白红蓝绿粉银金灰紫])色?边|([黑白红蓝绿粉银金灰紫])色?边|([黑白红蓝绿粉银金灰紫])色";
        private static string[] Colours(string text){
            return Regex.Matches(text??"",ColourPattern)
                .Cast<Match>().Select(m=>m.Groups[1].Success?m.Groups[1].Value+"色"+m.Groups[2].Value+"边":m.Value).Distinct().ToArray();
        }
        internal static string PddEdgeEvidence(string text,string wanted){
            if(wanted.Length<=2||!wanted.EndsWith("边"))return text;
            string edge=wanted.Substring(wanted.Length-2);
            return Regex.Replace(text,ColourPattern,m=>m.Groups[3].Success&&m.Groups[3].Value+"边"==edge?wanted:m.Value);
        }
        private static string Colour(string text){var colors=Colours(text);return colors.Length==1?colors[0]:"";}
        private static string DetailColour(string attribute,string title){
            string variant=Colour(title);
            return !String.IsNullOrEmpty(attribute)&&variant.StartsWith(attribute,StringComparison.Ordinal)?variant:First(attribute,variant);
        }
        internal static int OrderCount(string spec){
            var m=Regex.Match(spec??"",@"(?:^|数量\s*)\s*(\d+)\s*件(?:$|[，, ])");int count;
            return m.Success&&Int32.TryParse(m.Groups[1].Value,out count)&&count>0?count:1;
        }
        internal static string WantedColour(Identity id,string name,string spec){
            return DetailColour(id==null?null:id.color,(name??"")+" "+spec);
        }
        private const string ModelPattern=@"(?<![a-z0-9])(?:[a-z]{1,12}[-_]?\d+[a-z0-9]*(?:[-_][a-z0-9]+)*)(?![a-z0-9])";
        private static string ModelOf(Identity id,string name){
            if(id!=null&&!String.IsNullOrWhiteSpace(id.model))return Key(id.model);
            var models=Regex.Matches(KeySpaces(name),ModelPattern).Cast<Match>().Select(m=>m.Value).Distinct().ToArray();
            return models.Length==1?models[0]:"";
        }
        private static string KeySpaces(string text){return (text??"").Normalize(NormalizationForm.FormKC).ToLowerInvariant();}
        private static string[] Brands(Identity id,string name,string model){
            if(id!=null&&!String.IsNullOrWhiteSpace(id.brand))return new[]{Key(id.brand)};
            if(model=="")return new string[0];
            string s=KeySpaces(name);int cut=s.IndexOf(model,StringComparison.Ordinal);
            if(cut<1||cut>32)return new string[0];
            return Regex.Matches(s.Substring(0,cut),@"[\u4e00-\u9fff]{2,12}|[a-z]{2,24}")
                .Cast<Match>().Select(m=>m.Value).ToArray();
        }
        internal static string SearchText(Identity id,string name,string spec,bool pdd=false){
            string model=ModelOf(id,name);
            if(model=="")return (name+" "+spec).Trim();
            string kind=Regex.Match(name??"",@"鼠标|键盘|耳机|显示器|手机|洗发水|爽肤水|精华液").Value;
            var words=Brands(id,name,model).Take(1).Concat(pdd?new[]{model,kind}:new[]{model,kind,Colour((name??"")+" "+spec),spec});
            return String.Join(" ",words.Where(w=>!String.IsNullOrWhiteSpace(w)&&!Regex.IsMatch(w,@"^1\s*件$")).Distinct());
        }
        internal static int AutoScore(Identity reference,string name,string spec,Identity item,string title,bool probeMissingColor=false,bool sameSavedTitle=false){
            if(String.IsNullOrWhiteSpace(title))return 0;
            reference=reference??new Identity();item=item??new Identity();
            string wanted=(name+" "+spec).Trim(),result=Compare(reference,wanted,item,title);
            if(result.StartsWith("排除"))return 0;
            string text=KeySpaces(title),expected=KeySpaces(wanted),model=ModelOf(reference,name);
            if(Regex.IsMatch(text,@"多型号|随机(?:款|色)|颜色随机|(?:单卖|仅售|仅含|单独)(?:接收器|配件)|[a-z]+\d+[a-z]*\s*[/／]\s*(?:[a-z]+)?\d+",RegexOptions.IgnoreCase))return 0;
            if(probeMissingColor&&Regex.IsMatch(text,@"[a-z]+\d+[a-z]*\s*[/／]\s*$"))return 0;
            if(Colours(text).Length>1||Regex.IsMatch(text,@"多色可选|多款可选|颜色可选"))return 0;
            if(result.StartsWith("条码一致"))return 100;
            string color=Key(DetailColour(reference.color,expected)),seenColor=Key(DetailColour(item.color,text));
            bool pendingColor=color!=""&&seenColor=="";
            if(color!=""&&color!=seenColor&&!(probeMissingColor&&pendingColor&&model!=""))return 0;
            string volume=Volume(First(reference.size,expected)),pack=First(reference.pack,Count(expected));
            if(volume!=""&&volume!=Volume(First(item.size,text)))return 0;
            string size=Key(reference.size);
            if(size!=""&&!Regex.IsMatch(size,@"^\d+(?:\.\d+)?(?:ml|l|毫升|升)$") && !Key(text+" "+item.size).Contains(size))return 0;
            var qualifiers=Regex.Matches(expected,@"\d+(?:\.\d+)?\s*(?:gb|tb|kg|克|千克|cm|mm|英寸)(?![a-z])").Cast<Match>().Select(m=>Key(m.Value));
            if(qualifiers.Any(q=>!Regex.IsMatch(Key(text+" "+item.size),@"(?<![\d.])"+Regex.Escape(q)+@"(?![a-z])")))return 0;
            if(pack!=""&&pack!=First(item.pack,Count(text)))return 0;
            if(pack==""&&Count(text)!=""&&Count(text)!="1")return 0;
            bool partialMouse=Regex.IsMatch(expected,@"鼠标|滑鼠|mouse")&&!Regex.IsMatch(text,@"鼠标|滑鼠|mouse");
            if(partialMouse&&!(probeMissingColor&&model!=""))return 0;
            if(probeMissingColor&&partialMouse&&Regex.IsMatch(text,@"接收器|接收头|收发器|外壳|滚轮|微动|配件|适用|适配|键盘"))return 0;
            const string accessories=@"脚贴|鼠标垫|(?:专用|替换|备用)(?:接收器|外壳)|(?:适用|适配).{0,20}(?:接收器|外壳)";
            if(Regex.IsMatch(text,accessories)&&!Regex.IsMatch(expected,accessories))return 0;
            foreach(string modifier in new[]{"pro","max","plus","mini","ultra"})
                if(Regex.IsMatch(expected,@"(?<![a-z])"+modifier+@"(?![a-z])")!=Regex.IsMatch(text,@"(?<![a-z])"+modifier+@"(?![a-z])"))return 0;
            if(model!=""){
                var models=Regex.Matches(text,ModelPattern).Cast<Match>().Select(m=>m.Value).Distinct().ToArray();
                if(!models.Contains(model)&&Key(item.model)!=model)return 0;
                string family=Regex.Match(model,@"^[a-z]+").Value;
                if(family!=""&&models.Any(m=>m!=model&&Regex.Match(m,@"^[a-z]+").Value==family))return 0;
                var brands=Brands(reference,name,model);
                bool brandOnCard=brands.Length==0||brands.Any(b=>Key(title+" "+item.brand).Contains(b));
                // PDD search already carries the brand keyword; allow a provisional model-only score so
                // truncated cards without「罗技」can still open for colour/sku checks (probeMissingColor).
                if(!brandOnCard&&!(probeMissingColor&&pendingColor&&models.Contains(model)))return 0;
                if(pendingColor||partialMouse){
                    if(brandOnCard&&brands.Length>0)return partialMouse?30:40;
                    if(probeMissingColor&&pendingColor&&models.Contains(model))return partialMouse?20:25;
                    return 0;
                }
                return result.StartsWith("品牌型号一致")?90:80;
            }
            string plain=Key(name);
            string extra=Key(spec);
            return plain.Length>=2&&(Key(title).Contains(plain)||sameSavedTitle)&&(extra==""||Regex.IsMatch(extra,@"^\d+件$")||Key(title+" "+item.size).Contains(extra))?65:0;
        }
        internal static bool VariantAgrees(Identity reference,string name,string spec,string option){
            string wanted=KeySpaces(name+" "+spec),text=KeySpaces(option);
            var model=ModelOf(reference,name);
            if(model!=""&&Regex.Matches(text,ModelPattern).Cast<Match>().Any(m=>m.Value!=model&&Regex.Match(m.Value,@"^[a-z]+").Value==Regex.Match(model,@"^[a-z]+").Value))return false;
            string color=DetailColour(reference==null?null:reference.color,wanted),chosen=Colour(text);
            if(Different(color,chosen)&&!(chosen.EndsWith("边")&&color.EndsWith(chosen))&&!(chosen.EndsWith("色")&&color.StartsWith(chosen)))return false;
            return !Different(Volume(wanted),Volume(text))&&!Different(Count(wanted),Count(text));
        }
        private static bool Different(string a,string b){return a!="" && b!="" && a!=b;}
        private static string First(string a,string b){return String.IsNullOrWhiteSpace(a)?b:a;}
        internal static string Compare(Identity expected,string wanted,Identity seen,string title)
        {
            expected=expected??new Identity();seen=seen??new Identity();wanted=wanted??"";title=title??"";
            string a=Barcode(expected.gtin),b=Barcode(seen.gtin);
            if(Different(a,b))return "排除 · 商品条码不同";
            if(Different(Key(expected.brand),Key(seen.brand)))return "排除 · 品牌不同";
            if(Different(Key(expected.model),Key(seen.model)))return "排除 · 厂家型号不同";
            if(Different(Key(DetailColour(expected.color,wanted)),Key(DetailColour(seen.color,title))))return "排除 · 颜色不同";
            string sizeA=Key(expected.size),sizeB=Key(seen.size);
            if(Different(Volume(First(sizeA,wanted)),Volume(First(sizeB,title))))return "排除 · 容量不同";
            const string pureVolume=@"^\d+(?:\.\d+)?(?:ml|l|毫升|升)$";
            if(Different(sizeA,sizeB) && (!Regex.IsMatch(sizeA,pureVolume) || !Regex.IsMatch(sizeB,pureVolume)))return "排除 · 规格不同";
            if(Different(Key(First(expected.pack,Count(wanted))),Key(First(seen.pack,Count(title)))))return "排除 · 包装件数不同";
            foreach(string[] terms in new[]{new[]{"翻新","二手","官换机","拆机"},new[]{"保护壳","手机壳","保护套"},new[]{"替换杯盖","杯盖配件","单卖杯盖"},new[]{"贴膜","钢化膜"},new[]{"兼容款","平替款"}})
                if(terms.Any(title.Contains)!=terms.Any(wanted.Contains))return "排除 · 成色、配件或兼容品不同";
            if(a!=""&&a==b)return "条码一致 · 待核购买条件";
            if(Key(expected.brand)!=""&&Key(expected.brand)==Key(seen.brand)&&Key(expected.model)!=""&&Key(expected.model)==Key(seen.model))return "品牌型号一致 · 待核规格";
            return "候选 · 待核规格";
        }
    }
}
