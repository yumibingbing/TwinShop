using System;
using System.Collections.Generic;
using System.Linq;

namespace TwinShop
{
    internal sealed class PublicFact
    {
        internal const string Disclosed="已披露", Unpublished="未公示", Unavailable="未取到", Unconfirmed="无法确认";
        internal readonly string Status,Value,Reason,Source,Year;

        internal PublicFact(string status,string reason,string source=null,string value=null,string year=null){
            Status=status;Value=value;Reason=reason;Source=source;Year=year;
        }
        internal string Display(){
            return (Status==Disclosed?Value:Status)+(String.IsNullOrEmpty(Year)?"":"（"+Year+" 年度）")+
                (String.IsNullOrEmpty(Reason)?"":" · "+Reason)+"\n  来源："+(Source??"无可用公开页");
        }

    }

    internal sealed class PublicCompany
    {
        internal readonly string Name,Source;
        internal readonly PublicFact SocialInsurance,Revenue,TaxPaid,ParentCompany;
        internal readonly FactoryProfile Factory;
        private readonly PublicFact brandFallback;
        private readonly Dictionary<string,PublicFact> brands;

        internal PublicCompany(string name,string source,PublicFact socialInsurance,PublicFact revenue,PublicFact taxPaid,
            PublicFact parentCompany,PublicFact brandFallback,Dictionary<string,PublicFact> brands=null,FactoryProfile factory=null){
            Name=name;Source=source;SocialInsurance=socialInsurance;Revenue=revenue;TaxPaid=taxPaid;
            Factory=factory;
            ParentCompany=parentCompany;this.brandFallback=brandFallback;
            this.brands=brands??new Dictionary<string,PublicFact>(StringComparer.OrdinalIgnoreCase);
        }
        internal static string Key(string company){return (company??"").Trim();}
        internal static PublicCompany Failed(string name,string reason,string source=null){
            var failure=new PublicFact(PublicFact.Unavailable,reason,source);
            return new PublicCompany(name,source,failure,failure,failure,failure,failure);
        }
        internal PublicFact BrandRelationship(string brand){
            PublicFact fact;
            if(!String.IsNullOrWhiteSpace(brand)&&brands.TryGetValue(brand.Trim(),out fact))return fact;
            if(brandFallback.Status==PublicFact.Unavailable||!String.IsNullOrWhiteSpace(brand))return brandFallback;
            return new PublicFact(PublicFact.Unconfirmed,"商品没有明确的品牌字段，未按标题或店名推断",Source);
        }

    }
}
