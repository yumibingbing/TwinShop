using System;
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
        public bool TermsChecked;
        public bool Confirmed { get { return Basis=="已核对" && TermsChecked; } }
        internal string Price { get {return "¥"+Amount.ToString("0.##",CultureInfo.InvariantCulture);} }
    }

    internal sealed class Comparison
    {
        internal readonly string Name, Spec;
        internal readonly Offer[,] Prices=new Offer[4,2];
        internal readonly string[] MatchedLinks=new string[4],MatchedTitles=new string[4];
        internal string PddVariant="";
        internal readonly System.Collections.Generic.HashSet<string> RejectedLinks=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        internal readonly DeviceCheck[,] Devices=new DeviceCheck[4,2];
        internal readonly string Root;
        internal string ImageUrl="", ImagePage="",AutoTitle="";
        internal string CatalogTitle="",CatalogPhoto="",CatalogSource="";
        internal int ImageStore=-1, ImageAccount;
        internal bool Picked;
        internal Identity Reference=new Identity();
        internal string Terms { get { return (Name+" "+Spec).Trim(); } }
        internal Comparison(string root,string name,string spec) {Root=root;Name=name.Trim();Spec=spec.Trim();}
        internal void ClearQuotes()
        {
            Array.Clear(Prices,0,Prices.Length);
            Array.Clear(MatchedLinks,0,4);Array.Clear(MatchedTitles,0,4);
            RejectedLinks.Clear();AutoTitle="";PddVariant="";
            Array.Clear(Devices,0,Devices.Length);
            CatalogTitle=CatalogPhoto=CatalogSource="";
        }
        private string DataFile {
            get {using(var sha=SHA256.Create()) return Path.Combine(Root,"products",
                BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Name+"\n"+Spec))).Replace("-","")+".xml");}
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
                var q=Prices[i,j]; if(q==null) continue;
                xml.Add(new XElement("offer",new XAttribute("store",i),new XAttribute("account",j),new XAttribute("price",q.Amount),
                    new XAttribute("basis",q.Basis),new XAttribute("time",q.At),new XAttribute("termsChecked",q.TermsChecked),new XAttribute("match",q.MatchNote??""),
                    q.Route==null?null:new XAttribute("route",q.Route),q.Identity.Xml("identity"),new XElement("title",q.Name),new XElement("url",q.Link)));
            }
            Write(DataFile,xml);
        }
        internal static Comparison Open(string root,string name,string spec)
        {
            var d=new Comparison(root,name,spec);
            if(File.Exists(d.DataFile)) {
                var xml=XElement.Load(d.DataFile);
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
                        Route=(string)e.Attribute("route"),Identity=Identity.Read(e.Element("identity")),TermsChecked=(bool?)e.Attribute("termsChecked")??false};
                }
                foreach(var e in xml.Elements("devices")) {
                    int i=(int?)e.Attribute("store")??-1,j=(int?)e.Attribute("account")??-1;
                    if(i>=0&&i<4&&j>=0&&j<2) d.Devices[i,j]=DeviceCheck.Read(e,Store.All[i]);
                }
            }
            Write(Path.Combine(root,"last-product.xml"),new XElement("last",new XAttribute("name",d.Name),new XAttribute("spec",d.Spec)));
            return d;
        }
        internal static Comparison Last(string root)
        {
            string path=Path.Combine(root,"last-product.xml");
            if(!File.Exists(path)) return null;
            var xml=XElement.Load(path); return Open(root,(string)xml.Attribute("name"),(string)xml.Attribute("spec"));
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
