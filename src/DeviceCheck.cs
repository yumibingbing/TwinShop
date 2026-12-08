using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace TwinShop
{
    internal sealed class DevicePrice
    {
        internal readonly string Label;
        internal readonly decimal Amount;
        internal const string Android="安卓 App", Web="网页版", Other="其他";
        internal readonly string Channel;
        internal DevicePrice(string label, decimal amount, string channel=null) {
            Label=label; Amount=amount;
            if(channel==null){
                if(label=="本机网页版")channel=Web;
                else if(Regex.IsMatch(label,@"^安卓 App · 手机 \d+$"))channel=Android;
            }
            Channel=channel==Web||channel==Android?channel:Other;
        }
    }

    internal sealed class DeviceCheck
    {
        internal string Link, Variant;
        internal DateTimeOffset Observed;
        internal List<DevicePrice> Prices=new List<DevicePrice>();
        internal string ChannelPrice(string channel)
        {
            var amounts=Prices.Where(p=>p.Channel==channel).Select(p=>p.Amount).OrderBy(v=>v).ToArray();
            if(amounts.Length==0)return "—";
            string low="¥"+amounts[0].ToString("0.##",CultureInfo.InvariantCulture);
            return amounts[0]==amounts[amounts.Length-1]?low:low+"–"+amounts[amounts.Length-1].ToString("0.##",CultureInfo.InvariantCulture);
        }
        internal string Spread {
            get {
                if(Prices.Count<2)return "还需另一台设备";
                decimal low=Prices.Min(p=>p.Amount),difference=Prices.Max(p=>p.Amount)-low;
                if(difference==0)return "各端同价";
                return "差 ¥"+difference.ToString("0.##")+" · 高 "+(difference/low).ToString("0.##%",CultureInfo.InvariantCulture);
            }
        }
        internal string Details {
            get { return Variant+"\n"+String.Join("\n",Prices.Select(p=>p.Label+"  ¥"+p.Amount.ToString("0.##")))+
                "\n"+Spread+"（相对最低价）\n核价时间 "+Observed.LocalDateTime.ToString("yyyy-MM-dd HH:mm"); }
        }

        // App and desktop URLs may use different hosts and tracking parameters.
        internal static string Listing(Store market,string text)
        {
            Uri uri;
            if(!Store.TryLink(text,out uri)||Store.For(uri)!=market||!Store.IsProduct(uri))return "";
            Match match;
            switch(market.Index){
                case 0: match=Regex.Match(uri.AbsolutePath,@"(?:^|/)([A-Za-z0-9_-]+)\.html$");break;
                case 1: match=Regex.Match(uri.Query,@"[?&]id=(\d+)(?:&|$)");
                        if(!match.Success)match=Regex.Match(uri.AbsolutePath,@"/i(\d+)\.htm$");break;
                case 2: match=Regex.Match(uri.Query,@"[?&]goods_id=(\d+)(?:&|$)");break;
                default: match=Regex.Match(uri.AbsolutePath,@"/offer/(\d+)\.html$");break;
            }
            return match.Success?match.Groups[1].Value:"";
        }
        internal static bool TryAmount(string text,out decimal amount)
        {
            return Decimal.TryParse(text,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out amount)&&
                amount>0&&amount<=999999999&&Decimal.Round(amount,2)==amount;
        }
        internal XElement ToXml(int store,int account)
        {
            return new XElement("devices",new XAttribute("store",store),new XAttribute("account",account),
                new XAttribute("observed",Observed.ToString("o")),new XElement("url",Link),new XElement("variant",Variant),
                Prices.Select(p=>new XElement("reading",new XAttribute("label",p.Label),new XAttribute("channel",p.Channel),new XAttribute("amount",p.Amount))));
        }
        internal static DeviceCheck Read(XElement xml,Store market)
        {
            DateTimeOffset when;
            var result=new DeviceCheck{Link=(string)xml.Element("url")??"",Variant=(string)xml.Element("variant")??""};
            if(Listing(market,result.Link)==""||result.Variant==""||!DateTimeOffset.TryParse((string)xml.Attribute("observed"),
                CultureInfo.InvariantCulture,DateTimeStyles.None,out when))return null;
            result.Observed=when;
            var labels=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var row in xml.Elements("reading")){
                string label=((string)row.Attribute("label")??"").Trim();decimal amount;
                if(label==""||!labels.Add(label)||!TryAmount((string)row.Attribute("amount"),out amount))return null;
                result.Prices.Add(new DevicePrice(label,amount,(string)row.Attribute("channel")));
            }
            return result.Prices.Count==0?null:result;
        }
    }
}
