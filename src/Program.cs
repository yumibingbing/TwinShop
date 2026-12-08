using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace TwinShop
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool sms=Array.IndexOf(args,"--sms-login")>=0;
            bool acquired;
            using (var instance = new Mutex(true, sms?@"Local\TwinShopDesk-BatchLogin":@"Local\TwinShopDesk-93B35A", out acquired))
            {
                if (!acquired) { MessageBox.Show("同屏比价已在运行，可以从任务栏切换到现有窗口。", "同屏比价"); return; }
                string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TwinShopDesk");
                try
                {
                    Directory.CreateDirectory(root);
                    var routes=Routes.Load(root);
                    if(sms)Application.Run(new SmsLoginWindow(root,routes,args));
                    else Application.Run(new CompareBoard(root,routes));
                }
                catch (Exception err) { MessageBox.Show(err.Message, "同屏比价启动失败", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
        }
    }

    internal static class Ui
    {
        internal static readonly Color Ink = Color.FromArgb(27, 48, 54);
        internal static readonly Color Muted = Color.FromArgb(79, 99, 103);
        internal static readonly Color Teal = Color.FromArgb(12, 99, 90);
        internal static readonly Color Canvas = Color.FromArgb(240, 245, 244);
        internal static readonly Color Border = Color.FromArgb(207, 220, 217);
        internal static readonly Font Body = new Font("Microsoft YaHei UI", 9F);
        internal static Button Button(string caption, int width, EventHandler click)
        {
            var b = new Button { Text = caption, Width = width, Height = 32, FlatStyle = FlatStyle.Flat,
                BackColor = Color.White, ForeColor = Ink, Font = Body, Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 6, 0), UseVisualStyleBackColor = false };
            b.FlatAppearance.BorderColor = Border;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(221, 237, 232);
            b.Click += click;
            return b;
        }
        internal static void Active(Button b, bool active)
        {
            b.BackColor = active ? Teal : Color.White;
            b.ForeColor = active ? Color.White : Ink;
            b.FlatAppearance.BorderColor = active ? Teal : Border;
            b.FlatAppearance.MouseOverBackColor = active ? Color.FromArgb(16, 109, 98) : Color.FromArgb(221,237,232);
        }
        internal static Label Label(string text, Color color)
        {
            return new Label { Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = color, AutoEllipsis = true, Font = Body, Margin = Padding.Empty };
        }
        internal static void Fixed(TableLayoutPanel t, int w) { t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, w)); }
        internal static void Flex(TableLayoutPanel t) { t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); }
        internal static TableLayoutPanel Row()
        {
            return new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 1, Margin = Padding.Empty,
                Padding = Padding.Empty, GrowStyle = TableLayoutPanelGrowStyle.AddColumns };
        }
    }
}
