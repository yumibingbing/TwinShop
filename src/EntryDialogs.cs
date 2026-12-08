using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace TwinShop
{
    internal class EntryDialog : Form
    {
        protected readonly TableLayoutPanel Grid;
        protected EntryDialog(string title,int height)
        {
            Text=title;Font=Ui.Body;BackColor=Color.White;StartPosition=FormStartPosition.CenterParent;
            FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;MinimizeBox=false;ShowInTaskbar=false;
            ClientSize=new Size(560,height);
            Grid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,Padding=new Padding(17),Margin=Padding.Empty};
            Ui.Fixed(Grid,94);Ui.Flex(Grid);Controls.Add(Grid);
        }
        protected void Line(string label,Control control,int row,int height)
        {
            Grid.RowStyles.Add(new RowStyle(SizeType.Absolute,height));Grid.Controls.Add(Ui.Label(label,Ui.Muted),0,row);
            control.Anchor=AnchorStyles.Left|AnchorStyles.Right;Grid.Controls.Add(control,1,row);
        }
        protected void SaveButton(string label,int row,EventHandler action)
        {
            Grid.RowStyles.Add(new RowStyle(SizeType.Absolute,40));
            var b=Ui.Button(label,138,action);Ui.Active(b,true);b.Anchor=AnchorStyles.Right;Grid.Controls.Add(b,1,row);AcceptButton=b;
        }
    }
    internal sealed class PhoneDialog : EntryDialog
    {
        internal Phones Value;
        internal PhoneDialog(Phones current):base("手机号设置",220)
        {
            var a=new TextBox{Text=current.A,MaxLength=11};var b=new TextBox{Text=current.B,MaxLength=11};
            Line("账号 A",a,0,39);Line("账号 B",b,1,39);
            Line("",Ui.Label("填入中国大陆手机号，可留空。验证码由平台页面接收和验证。",Ui.Muted),2,50);
            SaveButton("保存手机号",3,delegate{
                if(!Phones.Valid(a.Text.Trim())||!Phones.Valid(b.Text.Trim())){MessageBox.Show(this,"请输入 11 位中国大陆手机号，或留空。");return;}
                Value=new Phones{A=a.Text.Trim(),B=b.Text.Trim()};DialogResult=DialogResult.OK;
            });
        }
    }
    internal sealed class IdentityDialog : EntryDialog
    {
        internal Identity Value;
        internal IdentityDialog(string caption,Identity old):base(caption,355){
            var labels=new[]{"商品条码","品牌","厂家型号/货号","颜色","容量/尺寸","每包装件数"};
            var data=new[]{old.gtin,old.brand,old.model,old.color,old.size,old.pack};var fields=new TextBox[6];
            for(int i=0;i<fields.Length;i++){fields[i]=new TextBox{Text=data[i]??"",MaxLength=100};Line(labels[i],fields[i],i,40);}
            Line("",Ui.Label("条码仅填商品包装 GTIN。缺失项可留空。",Ui.Muted),6,32);
            SaveButton("保存商品标识",7,delegate{
                string gtin=fields[0].Text.Trim();if(gtin!=""&&Identity.Barcode(gtin)==""){MessageBox.Show(this,"条码长度或校验位有误。");return;}
                Value=new Identity{gtin=gtin,brand=fields[1].Text.Trim(),model=fields[2].Text.Trim(),color=fields[3].Text.Trim(),size=fields[4].Text.Trim(),pack=fields[5].Text.Trim()};
                DialogResult=DialogResult.OK;
            });
        }
    }
    internal sealed class QuoteDialog : EntryDialog
    {
        internal int Account;
        internal Offer Value;
        internal QuoteDialog(Comparison product,Store market,int initial,MarketWorkspace workspace):base(market.Name+" · 核对报价",480)
        {
            var account=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};account.Items.AddRange(new object[]{"账号 A","账号 B"});
            var title=new TextBox{MaxLength=200};var amount=new TextBox{MaxLength=18};var url=new TextBox{MaxLength=5000};
            Line("比价商品",Ui.Label(product.Terms,Ui.Ink),0,43);Line("账号",account,1,40);
            Line("平台商品/规格",title,2,43);Line("应付金额（元）",amount,3,43);
            Line("商品网址",url,4,43);
            Line("",Ui.Label("请核对同款、规格、数量和运费。拼多多注意拼单条件，1688 注意起批量。",Ui.Muted),5,62);
            Identity observed=new Identity();
            var evidence=Ui.Button("查看 / 填写候选商品标识",220,delegate{
                using(var edit=new IdentityDialog("该平台商品标识",observed)){if(edit.ShowDialog(this)==DialogResult.OK)observed=edit.Value;}
            });Line("商品身份",evidence,6,38);
            var terms=new CheckBox{Text="已核对同一变体和购买数量；运费、券、拼团或起批条件可比",AutoSize=true};Line("交易条件",terms,7,42);
            url.TextChanged+=delegate {observed=new Identity();terms.Checked=false;};
            account.SelectedIndexChanged+=delegate {
                int j=account.SelectedIndex;var old=product.Prices[market.Index,j];
                var pane=workspace==null?null:workspace.Panes[market.Index,j];Uri u;
                string viewed=pane==null?"":pane.CurrentAddress;
                if(!Uri.TryCreate(viewed,UriKind.Absolute,out u)||!Store.IsProduct(u)||Store.For(u)!=market)viewed="";
                title.Text=old==null?product.Terms:old.Name;amount.Text=old==null?"":old.Amount.ToString(CultureInfo.InvariantCulture);
                url.Text=viewed.Length>0?viewed:old==null?"":old.Link;
                if(old!=null && viewed.Length>0 && viewed!=old.Link){amount.Clear();title.Text=product.Terms;}
                observed=old!=null&&old.Link==url.Text?old.Identity:new Identity();terms.Checked=false;
            };
            account.SelectedIndex=initial;
            SaveButton("保存已核对报价",8,delegate{
                decimal v;Uri source;
                if(!Decimal.TryParse(amount.Text.Trim(),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out v)||v<=0||v>999999999||Decimal.Round(v,2)!=v){
                    MessageBox.Show(this,"请输入大于零的人民币金额，最多保留两位小数。");return;}
                if(String.IsNullOrWhiteSpace(title.Text)){MessageBox.Show(this,"请填写核对的商品及规格。");return;}
                if(!Store.TryLink(url.Text,out source)||Store.For(source)!=market||!Store.IsProduct(source)){MessageBox.Show(this,"请提供该平台的具体商品详情链接，以便回查。");return;}
                string match=Identity.Compare(product.Reference,product.Terms,observed,title.Text);
                if(match.StartsWith("排除")||!terms.Checked){MessageBox.Show(this,match.StartsWith("排除")?match:"请先核实商品规格和交易条件。");return;}
                Account=account.SelectedIndex;Value=new Offer{Amount=v,Name=title.Text.Trim(),Link=source.AbsoluteUri,Basis="已核对",At=Comparison.Now(),TermsChecked=true,Identity=observed,MatchNote=match+"；人工复核"};
                DialogResult=DialogResult.OK;
            });
        }
    }
}
