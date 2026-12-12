using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace TwinShop
{
    internal sealed partial class SellerLookup
    {
        internal static bool ProductionScope(string scope){
            foreach(string part in Regex.Split(scope??"", @"[。；;，,]")){
                if(Regex.IsMatch(part,@"不得|不含|不涉及|不从事|禁止|除外|委托|外包|仅限|限分支|技术服务|技术开发|设备.{0,4}(?:销售|维修)|代办|咨询|培训"))continue;
                if(Regex.IsMatch(part,@"(?:制造|加工|(?<!安全)生产)(?=$|[、及和与（(\s]|销售|批发|零售)"))return true;
            }
            return false;
        }
        private const string OwnerLabel=@"^(?:股东(?:名称|姓名|信息|姓名或名称|名称或姓名|（发起人）|（发起人）名称)?|投资人(?:名称|姓名)?|出资人(?:名称|姓名)?)$";
        private const string StakeLabel=@"^(?:持股比例|持股占比|股权比例|持股比率)(?:[（(][%％][）)])?$";
        private const string AmountUnit=@"(?:亿|万|千)?元(?:人民币)?";
        private static string Capital(string[] row,string[] header,int col){
            if(col<0)return null;
            string value=row[col].Replace(" ","");
            if(!Regex.IsMatch(value,@"^(?:人民币)?[0-9]+(?:,[0-9]{3})*(?:\.[0-9]+)?(?:"+AmountUnit+")?$"))return null;
            if(value.Contains("元"))return value;
            var unit=Regex.Match(header[col],AmountUnit);
            return unit.Success?value+unit.Value:value+"（单位未列）";
        }
        private static string OneField(string[] rows,string labels,FactoryProfile profile){
            var values=Fields(rows,labels).Where(v=>!FieldGate.IsMatch(v)&&!Regex.IsMatch(v,@"^(?:未公示|未披露|暂无|--|—)$")).Distinct().ToArray();
            if(values.Length>1)profile.Conflict=true;
            return values.Length==1?values[0]:"";
        }
        private static FactoryProfile ReadFactory(string html,string company,string source,string[] rows){
            var profile=new FactoryProfile{Company=company,Source=source};
            string code=OneField(rows,"统一社会信用代码",profile);
            if(Regex.IsMatch(code,"^[A-Z0-9]{18}$"))profile.CreditCode=code;
            profile.Status=OneField(rows,"登记状态|经营状态|企业状态|存续状态",profile);
            profile.Scope=OneField(rows,"经营范围",profile);
            // Never pool periods, past owners, investments in other firms, or voting percentages.
            var groups=new Dictionary<string,List<OwnerRow>>();
            bool skip=false;string period="";
            foreach(string segment in Lines(html,true,true)[0].Split('\u001d')){
                foreach(Match heading in Regex.Matches(segment,@"\u001c([^\u001b]*)\u001b")){
                    string title=heading.Groups[1].Value.Trim();
                    skip=Regex.IsMatch(title,@"历史|变更|曾经|对外投资|间接持股|最终受益|股权穿透");
                    var y=ReportYear.Match(title);
                    if(y.Success)period=y.Groups["year"].Value;
                    else if(Regex.IsMatch(title,@"^(?:工商信息|基本信息|当前股东|企业基本信息)$"))period="";
                }
                if(skip||!segment.Contains('\u001e'))continue;
                var table=segment.Split('\u001e').Skip(1).Select(row=>row.Split('\u001f').Skip(1)
                    .Select(s=>Regex.Replace(s,@"\s+"," ").Trim()).ToArray()).Where(row=>row.Length>0).ToArray();
                int start=Array.FindIndex(table,r=>r.Any(s=>Regex.IsMatch(s,OwnerLabel)));
                if(start<0)continue;
                var header=table[start].Select(s=>s.Replace(" ","")).ToArray();
                int name=Array.FindIndex(header,c=>Regex.IsMatch(c,OwnerLabel));
                int stake=Array.FindIndex(header,c=>Regex.IsMatch(c,StakeLabel));
                int sub=Array.FindIndex(header,c=>Regex.IsMatch(c,@"^认缴(?:出资|出资额|额|出资金额)(?:$|[（(])"));
                int paid=Array.FindIndex(header,c=>Regex.IsMatch(c,@"^实缴(?:出资|出资额|额|出资金额)(?:$|[（(])"));
                int year=Array.FindIndex(header,c=>c=="报告年度"||c=="年报年度");
                if(header.Any(c=>Regex.IsMatch(c,"变更前|变更后|历史股东|被投资企业|间接持股")))continue;
                if(name<0||stake<0&&sub<0&&paid<0&&header.Length>1&&!header.Contains("股东类型"))continue;
                foreach(var row in table.Skip(start+1)){
                    if(row.Length!=header.Length){profile.Incomplete=true;continue;}
                    string owner=row[name],y=year<0?period:TableYear(row,year);
                    if(y==null||owner==company||!ValidName(owner)||FieldGate.IsMatch(owner)||
                        Regex.IsMatch(owner,@"^(?:合计|总计|小计|其他|未披露|股东名称|更多|查看全部|自然人|法人|[0-9]+)$|[\*＊×]|[:：]")){
                        if(!Regex.IsMatch(owner,@"^(合计|总计|小计)$"))profile.Incomplete=true;
                        continue;
                    }
                    string value=stake<0?"":row[stake];
                    if(stake>=0&&Regex.IsMatch(header[stake],"[%％]")&&Regex.IsMatch(value,@"^[0-9]+(?:\.[0-9]+)?$"))value+="%";
                    var pct=OwnerRow.ParsePercent(value);
                    if(!pct.HasValue&&Regex.IsMatch(value,@"^-?[0-9.]+\s*[%％]$"))profile.Conflict=true;
                    if(!groups.ContainsKey(y))groups[y]=new List<OwnerRow>();
                    groups[y].Add(new OwnerRow{Name=owner,Percent=pct,Subscribed=Capital(row,header,sub),Paid=Capital(row,header,paid)});
                }
            }
            if(groups.Count!=0){
                profile.Year=groups.ContainsKey("")?"":groups.Keys.OrderByDescending(x=>x,StringComparer.Ordinal).First();
                profile.Owners=groups[profile.Year].ToArray();
                profile.CheckTotals();
            }
            return profile;
        }

        // Pasted visible rows are data only. Never render the input or fetch a URL found in it.
        internal static FactoryProfile ImportFactory(string company,string input,out string error){
            error="请从同一份档案复制企业名称、登记信息及含表头的股东表。";
            if(String.IsNullOrWhiteSpace(input)||input.Length>64000||String.IsNullOrWhiteSpace(company))return null;
            var html=new StringBuilder();
            bool inTable=false;
            foreach(string line in input.Split('\n')){
                string raw=line.Trim('\r',' ','\u3000');
                if(Regex.IsMatch(raw,@"[\x00-\x08\x0B-\x1F]"))return null;
                var cells=Regex.Split(raw.TrimStart('\t'),@"\t|[|｜]| {2,}").Select(s=>s.Trim()).ToArray();
                if(cells.Length==1&&(inTable||Regex.IsMatch(raw,@"^股东(?:名称|姓名)?\s")))cells=Regex.Split(raw.Trim(),@"\s+");
                bool header=cells.Any(c=>Regex.IsMatch(c,OwnerLabel));
                if(inTable&&(cells.Length<2||header||ReportYear.IsMatch(raw.Trim())||Regex.IsMatch(cells[0],"^(?:"+CompanyLabels+"|经营范围|登记状态|经营状态)(?:[:：]|$)"))){
                    html.Append("</table>");inTable=false;
                }
                if(!inTable&&header&&cells.Length>1){html.Append("<table>");inTable=true;}
                if(inTable)html.Append("<tr><td>"+String.Join("</td><td>",cells.Select(WebUtility.HtmlEncode))+"</td></tr>");
                else if(raw.Trim()==company)html.Append("<p>企业名称："+WebUtility.HtmlEncode(company)+"</p>");
                else if(ReportYear.IsMatch(raw.Trim())||Regex.IsMatch(raw.Trim(),"^(历史股东|股东变更|对外投资|间接持股|股东信息|工商信息|企业基本信息)$"))
                    html.Append("<h3>"+WebUtility.HtmlEncode(raw.Trim())+"</h3>");
                else foreach(var cell in cells)html.Append("<p>"+WebUtility.HtmlEncode(cell)+"</p>");
            }
            if(inTable)html.Append("</table>");
            var rows=Lines(html.ToString());
            var names=Fields(rows,CompanyLabels).Distinct().ToArray();
            if(names.Length!=1||names[0]!=company){error="资料中须有唯一的企业全称，并与 1688 展示名称完全一致。";return null;}
            var p=ReadFactory(html.ToString(),company,"用户粘贴 · 未独立核验",rows.TakeWhile(r=>!ReportYear.IsMatch(r)).ToArray());
            var imported=ParsePublicCompany(html.ToString(),p.Source,company);
            if(imported!=null&&imported.SocialInsurance.Status==PublicFact.Disclosed)p.Insurance=imported.SocialInsurance;
            if(p.Conflict){error="资料冲突。请核查股东是否重复、占比是否超出 100%、是否混入其他档案。";return null;}
            if(p.Owners.Length==0&&String.IsNullOrEmpty(p.Status)&&String.IsNullOrEmpty(p.Scope))return null;
            if(p.Owners.Length==0&&input.Contains("股东")){error="未识别股东表。请保留股东名称、持股比例等列名和列间分隔符。";return null;}
            error=null;return p;
        }
    }
}
