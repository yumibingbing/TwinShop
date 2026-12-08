using System;
using System.Linq;
using System.Reflection;
using System.IO;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace TwinShop{
internal static class PddBoardLive{
  [STAThread]static int Main(){
    Console.OutputEncoding=new System.Text.UTF8Encoding(false);Application.EnableVisualStyles();
    string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TwinShopDesk");
    using(var b=new CompareBoard(root,Routes.Load(root))){
      if(b.Product==null||b.Product.Name.IndexOf("M185",StringComparison.OrdinalIgnoreCase)<0)return 2;
      b.ShowInTaskbar=false;b.StartPosition=FormStartPosition.Manual;b.Location=new Point(-8100,200);b.Opacity=0;
      var states=(string[,])typeof(CompareBoard).GetField("status",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(b);
      b.Shown+=async delegate{try{
        string last="";
        for(int t=0;t<24;t++){
          await Task.Delay(3000);string detail=String.Join(" | ",Enumerable.Range(0,2).Select(j=>{
            var p=b.Work.Panes[2,j];string url=p==null?"":p.CurrentAddress;Uri u;var o=b.Product.Prices[2,j];
            string page=Uri.TryCreate(url,UriKind.Absolute,out u)?u.IdnHost+u.AbsolutePath:"pending";
            string id=Store.DetailAddress(Store.All[2],url);
            return (j==0?"A ":"B ")+states[2,j]+" "+(id??page)+" "+(o!=null&&o.SeenThisRun?o.Basis+" "+o.Price:"—");
          }))+" | 淘宝A "+states[1,0];
          if(detail!=last){Console.WriteLine(DateTime.Now.ToString("HH:mm:ss")+" "+detail);last=detail;}
          if(b.Product.Prices[2,0]!=null&&b.Product.Prices[2,0].SeenThisRun&&b.Product.Prices[2,1]!=null&&b.Product.Prices[2,1].SeenThisRun)break;
        }
        Console.WriteLine("matched="+(b.Product.MatchedLinks[2]??"none"));
      }finally{b.Close();}};Application.Run(b);return 0;}
  }
}}
