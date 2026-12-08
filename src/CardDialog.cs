using System;
using System.Drawing;
using System.Windows.Forms;

namespace TwinShop
{
    internal sealed class CardDialog : Form
    {
        internal ShopPane.Observation Selected;
        internal CardDialog(ShopPane pane,ShopPane.Observation[] cards,string root,Routes routes)
        {
            Text=pane.Market.Name+" · 选择商品";Font=Ui.Body;StartPosition=FormStartPosition.CenterParent;ClientSize=new Size(630,355);
            var grid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=2,Padding=new Padding(12)};
            Ui.Fixed(grid,205);Ui.Flex(grid);grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));grid.RowStyles.Add(new RowStyle(SizeType.Absolute,44));Controls.Add(grid);
            var picture=new ProductPicture(root,routes);grid.Controls.Add(picture,0,0);var list=new ListBox{Dock=DockStyle.Fill,HorizontalScrollbar=true};
            foreach(var card in cards)list.Items.Add(card.title);
            grid.Controls.Add(list,1,0);
            list.SelectedIndexChanged+=delegate{if(list.SelectedIndex<0)return;Selected=cards[list.SelectedIndex];picture.Display(new Comparison(root,Selected.title,""){
                    ImageStore=pane.Market.Index,ImageAccount=pane.Account=="A"?0:1,ImageUrl=Selected.image
                });};list.SelectedIndex=0;
            var choose=Ui.Button("选为比价商品",145,delegate{DialogResult=DialogResult.OK;});
            Ui.Active(choose,true);choose.Anchor=AnchorStyles.Right;grid.Controls.Add(choose,1,1);AcceptButton=choose;
            list.DoubleClick+=delegate{if(Selected!=null)DialogResult=DialogResult.OK;};
        }
    }
}
