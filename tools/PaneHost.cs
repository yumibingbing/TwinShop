using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace TwinShop
{
    // Compact fixture host for the independent route, popup and persistent session tests.
    internal sealed class Desk : Form
    {
        internal readonly ShopPane LeftShop,RightShop;
        internal readonly Dictionary<Store,Button> Tabs=new Dictionary<Store,Button>();
        internal Task Ready;
        internal Desk(string root,Routes routes)
        {
            Size=new Size(1320,820);
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=2};
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,40));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));Controls.Add(layout);
            LeftShop=new ShopPane("A",root,routes.A);RightShop=new ShopPane("B",root,routes.B);
            layout.Controls.Add(LeftShop,0,1);layout.Controls.Add(RightShop,1,1);
            var actions=new FlowLayoutPanel{Dock=DockStyle.Fill};layout.Controls.Add(actions,0,0);layout.SetColumnSpan(actions,2);
            foreach(var store in Store.All){var captured=store;
                var b=Ui.Button(store.Name,85,delegate{LeftShop.Open(captured.Home);RightShop.Open(captured.Home);});
                Tabs.Add(store,b);actions.Controls.Add(b);}
            LeftShop.ToggleFocus+=delegate{RightShop.Visible=!RightShop.Visible;LeftShop.Expanded(!RightShop.Visible);};
            LeftShop.Open(Store.All[0].Home);RightShop.Open(Store.All[0].Home);
            Shown+=delegate{Ready=Task.WhenAll(LeftShop.Initialize(),RightShop.Initialize());};
        }
    }
}
