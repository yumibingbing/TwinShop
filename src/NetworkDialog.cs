using System;
using System.Drawing;
using System.Windows.Forms;

namespace TwinShop
{
    internal sealed class NetworkDialog : Form
    {
        internal Routes Value;
        private readonly ComboBox a,b;
        internal NetworkDialog(Routes old)
        {
            Text="网页网络设置"; Font=Ui.Body; FormBorderStyle=FormBorderStyle.FixedDialog; StartPosition=FormStartPosition.CenterParent;
            MinimizeBox=false; MaximizeBox=false; ShowInTaskbar=false; ClientSize=new Size(500,245); BackColor=Color.White;
            var t=new TableLayoutPanel { Dock=DockStyle.Fill,Padding=new Padding(16),ColumnCount=2,RowCount=5 };
            Ui.Fixed(t,64); Ui.Flex(t);
            foreach(int h in new[]{55,37,37,39,40}) t.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
            Controls.Add(t);
            var hint=Ui.Label("为每个账号选择本地直连、跟随系统，或输入可用的网页代理地址。",Ui.Ink);
            t.Controls.Add(hint,0,0); t.SetColumnSpan(hint,2);
            a=AddField(t,1,"账号 A",old.A); b=AddField(t,2,"账号 B",old.B);
            var example=Ui.Label("格式示例   http://127.0.0.1:8080  ·  使用免密代理端点",Ui.Muted);
            t.Controls.Add(example,0,3); t.SetColumnSpan(example,2);
            var save=Ui.Button("保存，下次启动生效",170,delegate {
                var next = new Routes();
                if (!Routes.Parse(a.Text,out next.A) || !Routes.Parse(b.Text,out next.B)) {
                    MessageBox.Show(this,"请选择本地直连、跟随系统，或填写 协议://主机:端口。","代理格式有误"); return;
                }
                Value=next; DialogResult=DialogResult.OK;
            });
            Ui.Active(save,true); save.Anchor=AnchorStyles.Right; t.Controls.Add(save,1,4); AcceptButton=save;
        }
        private static ComboBox AddField(TableLayoutPanel t,int row,string name,string value)
        {
            t.Controls.Add(Ui.Label(name,Ui.Ink),0,row);
            var field=new ComboBox { DropDownStyle=ComboBoxStyle.DropDown,Anchor=AnchorStyles.Left | AnchorStyles.Right, AccessibleName=name+" 网络" };
            field.Items.AddRange(new object[]{Routes.DirectLabel,Routes.SystemLabel});
            if (value.Length>0 && value!=Routes.Direct) field.Items.Add(value);
            field.Text=Routes.Label(value);
            t.Controls.Add(field,1,row); return field;
        }
    }
}
