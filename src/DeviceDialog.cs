using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace TwinShop
{
    internal sealed class DeviceDialog : EntryDialog
    {
        private readonly Store market;
        private readonly Comparison product;
        private readonly TextBox link,variant;
        private readonly DataGridView grid;
        private readonly CheckBox checkedTerms;
        private readonly DateTimePicker observed;
        private readonly Label difference;
        private DeviceCheck original;
        internal DeviceCheck Value;

        internal DeviceDialog(Comparison product,Store market,int account):base(market.Name+" · 账号 "+(account==0?"A":"B")+" · 设备比价",557)
        {
            this.product=product;this.market=market;
            original=product.Devices[market.Index,account];
            var web=product.Prices[market.Index,account];
            ClientSize=new Size(690,557);
            Line("比价商品",Ui.Label(product.Terms,Ui.Ink),0,36);
            string suggested=web!=null&&DeviceCheck.Listing(market,web.Link)!=""?web.Link:
                product.ImageStore==market.Index&&DeviceCheck.Listing(market,product.ImagePage)!=""?product.ImagePage:"";
            link=new TextBox{Text=original==null?suggested:original.Link,MaxLength=5000};
            Line("商品详情链接",link,1,34);
            variant=new TextBox{Text=original==null?product.Spec:original.Variant,MaxLength=180};
            Line("所选规格 / 数量",variant,2,34);
            observed=new DateTimePicker{Format=DateTimePickerFormat.Custom,CustomFormat="yyyy-MM-dd HH:mm",ShowUpDown=true,
                Value=original==null?DateTime.Now:original.Observed.LocalDateTime};
            Line("实际核价时间",observed,3,34);
            var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Margin=Padding.Empty};
            var copy=Ui.Button("复制商品链接",112,delegate{
                Uri u;if(DeviceCheck.Listing(market,link.Text)==""||!Store.TryLink(link.Text,out u)){Warn("请先填写该平台展开后的商品详情链接。");return;}
                try{Clipboard.SetText(u.AbsoluteUri);}catch(System.Runtime.InteropServices.ExternalException){Warn("剪贴板暂被占用，可选中网址手动复制。");}
            });
            var reset=Ui.Button("重新记录",92,delegate{original=null;FillRows(null);observed.Value=DateTime.Now;checkedTerms.Checked=false;});
            actions.Controls.Add(copy);actions.Controls.Add(reset);Grid.RowStyles.Add(new RowStyle(SizeType.Absolute,37));Grid.Controls.Add(actions,1,4);
            grid=new DataGridView{AllowUserToAddRows=true,AllowUserToDeleteRows=true,AutoGenerateColumns=false,
                RowHeadersVisible=true,RowHeadersWidth=30,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor=Color.White,BorderStyle=BorderStyle.FixedSingle,AllowUserToResizeRows=false,Dock=DockStyle.Fill};
            grid.Columns.Add(new DataGridViewTextBoxColumn{Name="device",HeaderText="设备 / 使用入口",MaxInputLength=64,FillWeight=65,SortMode=DataGridViewColumnSortMode.NotSortable});
            grid.Columns.Add(new DataGridViewTextBoxColumn{Name="amount",HeaderText="最终应付（元）",MaxInputLength=14,FillWeight=35,SortMode=DataGridViewColumnSortMode.NotSortable});
            var channelColumn=new DataGridViewComboBoxColumn{Name="channel",HeaderText="报价端",FillWeight=35,SortMode=DataGridViewColumnSortMode.NotSortable};
            channelColumn.Items.AddRange(DevicePrice.Android,DevicePrice.Web,DevicePrice.Other);grid.Columns.Add(channelColumn);
            grid.DefaultValuesNeeded+=delegate(object s,DataGridViewRowEventArgs e){e.Row.Cells["channel"].Value=DevicePrice.Other;};
            if(web!=null&&web.Confirmed){
                actions.Controls.Add(Ui.Button("带入已核对网页价",145,delegate{
                    string listing=DeviceCheck.Listing(market,link.Text);
                    if(listing==""||listing!=DeviceCheck.Listing(market,web.Link)){Warn("网页报价与当前链接的商品编号未对上。");return;}
                    if(MessageBox.Show(this,"网页报价为 "+web.Price+"，核价时间 "+web.At+"。确认与此次所选规格、数量和优惠条件一致？","带入网页价",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
                    var row=grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r=>!r.IsNewRow&&Convert.ToString(r.Cells["device"].Value)=="本机网页版");
                    if(row==null)grid.Rows.Add("本机网页版",web.Amount.ToString(CultureInfo.InvariantCulture),DevicePrice.Web);
                    else {row.Cells["amount"].Value=web.Amount.ToString(CultureInfo.InvariantCulture);row.Cells["channel"].Value=DevicePrice.Web;}
                    checkedTerms.Checked=false;
                }));
            }
            Grid.RowStyles.Add(new RowStyle(SizeType.Absolute,169));Grid.Controls.Add(grid,0,5);Grid.SetColumnSpan(grid,2);
            difference=Ui.Label("",Ui.Teal);
            grid.CellValueChanged+=delegate{Preview();};grid.RowsRemoved+=delegate{Preview();};
            FillRows(original);Line("设备差额",difference,6,34);
            string webHint=web!=null&&web.Confirmed?"本账号网页曾核对 "+web.Price+"（"+web.At+"）。请在同次核价时读取各端金额。":
                "在每台设备上打开同一商品，填写结算页应付金额。可添加设备或修改设备名称。";
            Line("",Ui.Label(webHint,Ui.Muted),7,43);
            checkedTerms=new CheckBox{Text="各端使用同一账号和店铺，在同一时段核对了规格、数量、地址、运费与优惠。",AutoSize=true};
            Line("核对条件",checkedTerms,8,44);
            SaveButton("保存设备报价",9,Save);
        }
        private void FillRows(DeviceCheck check)
        {
            grid.Rows.Clear();
            if(check==null){
                grid.Rows.Add("本机网页版","",DevicePrice.Web);grid.Rows.Add("安卓 App · 手机 1","",DevicePrice.Android);grid.Rows.Add("安卓 App · 手机 2","",DevicePrice.Android);
            }else foreach(var row in check.Prices)grid.Rows.Add(row.Label,row.Amount.ToString("0.##",CultureInfo.InvariantCulture),row.Channel);
            Preview();
        }
        private List<DevicePrice> ReadRows(out string issue)
        {
            var rows=new List<DevicePrice>();var labels=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            issue="";
            foreach(DataGridViewRow row in grid.Rows){
                string raw=Convert.ToString(row.Cells["amount"].Value).Trim();
                if(row.IsNewRow||raw=="")continue;
                string label=Convert.ToString(row.Cells["device"].Value).Trim();decimal amount;
                if(label==""||!labels.Add(label)){issue="请为每台设备填写不同的名称。";break;}
                if(!DeviceCheck.TryAmount(raw,out amount)){issue="请输入大于零的人民币金额，最多两位小数。";break;}
                rows.Add(new DevicePrice(label,amount,Convert.ToString(row.Cells["channel"].Value)));
            }
            return rows;
        }
        private void Preview()
        {
            if(difference==null)return;
            string issue;var rows=ReadRows(out issue);
            difference.Text=issue!=""?issue:rows.Count<2?"填写两台设备后可查看差额":new DeviceCheck{Prices=rows}.Spread+"（相对最低价）";
        }
        private void Warn(string text){MessageBox.Show(this,text,"设备比价");}
        private void Save(object sender,EventArgs e)
        {
            grid.EndEdit();
            string key=DeviceCheck.Listing(market,link.Text);Uri url;
            if(key==""||!Store.TryLink(link.Text,out url)){Warn("请填写展开后的商品详情链接，须能识别该平台的商品编号。");return;}
            if(original!=null&&DeviceCheck.Listing(market,original.Link)!=key){Warn("商品编号已变化。请点“重新记录”，再填写本次各端的金额。");return;}
            if(String.IsNullOrWhiteSpace(variant.Text)){Warn("请填写各端实际选择的规格和购买数量。");return;}
            string match=Identity.Compare(product.Reference,product.Terms,new Identity(),variant.Text);
            if(match.StartsWith("排除")){Warn(match);return;}
            string error;var rows=ReadRows(out error);
            if(error!=""||rows.Count==0){Warn(error==""?"请至少填写一台真实设备的应付金额。":error);return;}
            if(observed.Value>DateTime.Now.AddMinutes(1)){Warn("实际核价时间不能晚于当前时间。");return;}
            if(!checkedTerms.Checked){Warn("请先核对账号、商品和结算条件。");return;}
            Value=new DeviceCheck{Link=url.AbsoluteUri,Variant=variant.Text.Trim(),Observed=new DateTimeOffset(observed.Value),Prices=rows};
            DialogResult=DialogResult.OK;
        }
    }
}
