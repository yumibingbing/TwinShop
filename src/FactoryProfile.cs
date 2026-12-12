using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace TwinShop
{
    // One company's direct shareholders, from one source and one reporting period.
    internal sealed class OwnerRow
    {
        internal string Name,Subscribed,Paid;
        internal decimal? Percent;
        internal static string Pct(decimal? value){
            return value.HasValue?value.Value.ToString("0.############################",CultureInfo.InvariantCulture)+"%":"未取得";
        }
        internal static decimal? ParsePercent(string value){
            decimal d;
            if(!Regex.IsMatch(value??"", @"^[0-9]{1,3}(?:\.[0-9]{1,16})?\s*[%％]$")||
                !Decimal.TryParse(value.TrimEnd('%','％').Trim(),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out d)||d>100)return null;
            return d;
        }

    }

    internal sealed class FactoryProfile
    {
        internal string Company,Source,Status,Scope,Year,CreditCode;
        internal PublicFact Insurance;
        internal bool CodeMismatch(SellerDetails seller){
            return !String.IsNullOrEmpty(CreditCode)&&!String.IsNullOrEmpty(seller.PlatformCreditCode)&&seller.PlatformCreditCode!=CreditCode;
        }
        internal DateTime Retrieved=DateTime.Now;
        internal bool Conflict,Incomplete;
        internal OwnerRow[] Owners=new OwnerRow[0];
        internal decimal Total {get{return Owners.Sum(o=>o.Percent??0m);}}
        internal bool Balanced {get{return !Conflict&&!Incomplete&&Total==100m&&Owners.All(o=>o.Percent.HasValue);}}
        internal string EquityText {
            get {
                if(Conflict)return "股东数据冲突，暂不汇总比例";
                if(Owners.Length==0)return "未读到可核对的直接股东";
                string sum=Owners.Any(o=>o.Percent.HasValue)?"已列持股合计 "+OwnerRow.Pct(Total):"持股比例未取得";
                return (String.IsNullOrEmpty(Year)?"股权表未标年度":Year+" 年度")+"  ·  "+Owners.Length+" 名股东  ·  "+sum+
                    (Balanced?"":"  ·  资料不全");
            }
        }
        internal void CheckTotals(){
            if(Total>100m||Owners.GroupBy(o=>o.Name).Any(g=>g.Count()>1))Conflict=true;
            Owners=Owners.OrderByDescending(o=>o.Percent).ToArray();
        }
    }

    internal sealed class FactoryAssessment
    {
        internal string Grade,Reason,Next;
        private FactoryAssessment(string grade,string reason,string next){Grade=grade;Reason=reason;Next=next;}
        internal const string Rules="A级  ·  依据较充分\n登记在业，经营范围含生产，两处统一社会信用代码一致，持股列满 100%，1688 还需显示验厂标识。股东表如标注年度，限本年或上年。\n\n"+
            "B级  ·  有生产依据\n登记在业且经营范围含生产，仍有部分依据待核实。手录资料最高 B 级。\n\n"+
            "C级  ·  仅见经销\n登记在业，但可见经营范围仅列经销类项目。建议核对实际生产商和授权关系。\n\n"+
            "D级  ·  登记风险\n同名档案明确显示注销、吊销、撤销、清算中、停业或歇业。请核对最新官方记录。\n\n"+
            "待核实 / 待更新\n必要信息缺失、主体或股权信息冲突、读取时间超过 30 天等情况下暂不评级。"+
            "股东栏只列可见的直接持股，认缴、实缴及表决权均不用于推算持股。股权集中程度不参与评级。";
        internal static FactoryAssessment Evaluate(SellerDetails seller,FactoryProfile p,bool manual){
            if(p==null||seller==null||PublicCompany.Key(seller.PlatformCompany)!=p.Company)
                return new FactoryAssessment("待核实","未取得同名企业的有效档案","可补录公示信息，核对营业执照及验厂报告。");
            if(p.CodeMismatch(seller))
                return new FactoryAssessment("待核实","档案与 1688 展示的统一社会信用代码不一致","已隐藏这份档案的股东表，请核对经营主体。");
            var auto=seller.CompanyPublicInfo==null?null:seller.CompanyPublicInfo.Factory;
            if(auto!=null&&auto!=p&&!auto.CodeMismatch(seller)&&auto.Company==p.Company&&auto.Retrieved>=DateTime.Now.AddDays(-30)){
                if(!String.IsNullOrEmpty(auto.CreditCode)&&!String.IsNullOrEmpty(p.CreditCode)&&auto.CreditCode!=p.CreditCode)
                    return new FactoryAssessment("待核实","所选资料与自动查询的统一社会信用代码不一致","请先核对企业登记主体，再采用股东表。");
                if(Risk(auto.Status)&&!Risk(p.Status))return new FactoryAssessment("待核实","自动查询显示「"+auto.Status+"」，所选资料未确认这一状态","请按最新官方公示核查登记风险。");
            }
            if(p.Retrieved>DateTime.Now.AddMinutes(5)||p.Retrieved<DateTime.Now.AddDays(-30))
                return new FactoryAssessment("待更新","档案读取时间超过 30 天或时间异常","请刷新档案或补录最新公示资料。");
            string status=p.Status??"",scope=p.Scope??"";
            if(Risk(status))
                return new FactoryAssessment("D级 · 登记风险","档案登记状态为「"+status+"」","先核对最新登记状态、收款主体和合同主体。");
            if(p.Conflict)return new FactoryAssessment("待核实","同一档案的登记或股权数据有冲突","请核查最新公示的股东名单和比例。");
            if(!Regex.IsMatch(status,@"^(?:存续|在业|在营|开业|正常|在营（开业）企业)(?:[（(](?:在营|开业|在册|存续|、|，|,|\s)+[）)])?$"))
                return new FactoryAssessment("待核实","未确认当前登记状态","先核对企业是否存续，再核对生产范围。");
            if(String.IsNullOrWhiteSpace(scope))return new FactoryAssessment("待核实","本次未读到经营范围，无法判断是否生产","请在线查询营业执照、生产地点和商品型号。");
            bool production=SellerLookup.ProductionScope(scope);
            if(!production){
                if(Regex.IsMatch(scope,"批发|零售|销售|贸易|经销")&&!Regex.IsMatch(scope,"生产|制造|加工|组装|研发|服务|安装|维修|…"))
                    return new FactoryAssessment("C级 · 仅见经销","经营范围仅见销售等线索，未见生产项目","请索取实际制造商全称及供货授权。");
                return new FactoryAssessment("待核实","缺少明确的自有生产范围","请核查生产资质、工厂地址及委外加工情况。");
            }
            bool audited=seller.Badges.Any(b=>Regex.IsMatch(b,@"^(?:深度验厂|实地验厂|验厂通过|已验厂|工厂已验厂)$"));
            int year;
            bool oldYear=Int32.TryParse(p.Year,out year)&&(year<DateTime.Today.Year-1||year>DateTime.Today.Year);
            bool codeMatched=!String.IsNullOrEmpty(p.CreditCode)&&p.CreditCode==seller.PlatformCreditCode;
            if(audited&&codeMatched&&p.Balanced&&!manual&&!oldYear)
                return new FactoryAssessment("A级 · 依据较充分","信用代码一致，登记在业，经营范围含生产，持股合计 100%，有验厂标识","核对验厂报告的主体、地址、有效期和该商品的生产线。");
            var gaps=new List<string>();
            if(!codeMatched)gaps.Add("信用代码待核");
            if(!p.Balanced)gaps.Add("股权明细不全");
            if(oldYear)gaps.Add("股权年度待更新");
            if(!audited)gaps.Add("未见验厂标识");
            if(manual)gaps.Add("手录资料待核验");
            return new FactoryAssessment("B级 · 有生产依据","登记在业且经营范围含生产，"+String.Join("，",gaps),"索取近期验厂报告，核对生产地点和商品型号。");
        }
        private static bool Risk(string status){
            return Regex.IsMatch(status??"", @"^(?:注销|已注销|吊销|已吊销|撤销|已撤销|清算中|停业|歇业)(?:$|[（(，,、\s]|未注销|已注销)");
        }
    }
}
