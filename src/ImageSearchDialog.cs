using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace TwinShop
{
    // A relative visual distance for comparing photos, never a probability
    // of a matching SKU or evidence about the identity of the manufacturer.
    internal sealed class PhotoSignature
    {
        private const int Side=24;
        private readonly int[] channels=new int[Side*Side*3];
        internal PhotoSignature(Image image){
            using(var square=new Bitmap(Side,Side)){
                using(var g=Graphics.FromImage(square)){
                    g.Clear(Color.White);g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    float s=(float)Side/Math.Max(image.Width,image.Height);
                    float w=s*image.Width,h=s*image.Height;
                    g.DrawImage(image,(Side-w)/2,(Side-h)/2,w,h);
                }
                for(int y=0;y<Side;y++)for(int x=0;x<Side;x++){
                    var c=square.GetPixel(x,y);int i=(y*Side+x)*3;
                    channels[i]=c.R;channels[i+1]=c.G;channels[i+2]=c.B;
                }
            }
        }
        internal int Distance(PhotoSignature other){
            long sum=0;
            for(int i=0;i<channels.Length;i++){
                int d=channels[i]-other.channels[i];sum+=2*Math.Abs(d);
                if(i%(Side*3)>=3)sum+=Math.Abs(d-channels[i-3]+other.channels[i-3]);
                if(i>=Side*3)sum+=Math.Abs(d-channels[i-Side*3]+other.channels[i-Side*3]);
            }
            return (int)(sum/(4*channels.Length));
        }
        internal static string Description(int distance){
            if(distance<8)return "主图高度相似";
            if(distance<26)return "主图较相似";
            if(distance>=48)return "主图差异较大";
            return "请对照外观";
        }
    }

    internal sealed class ImageSearchDialog : Form
    {
        private readonly PictureBox preview;
        private readonly ProductPicture loader,cardImage;
        private readonly Label caption,hint;
        private readonly Button submit,choose,paste,reset;
        private readonly string productUrl;
        private readonly int store,sourceAccount,account;
        private int revision;
        internal bool MainPhoto;
        internal string InitialFile;
        internal bool InitialPaste,InitialPicker;
        internal Bitmap CopyPhoto(){return new Bitmap(preview.Image);}
        internal byte[] Jpeg(){
            using(var bytes=new MemoryStream()){
                preview.Image.Save(bytes,ImageFormat.Jpeg);return bytes.ToArray();
            }
        }
        internal ImageSearchDialog(string folder,Routes routes,Comparison product,ProductPicture current,int destination){
            cardImage=current;account=destination;
            bool api=product!=null&&product.ImageUrl==""&&product.CatalogPhoto!="";
            store=api?1:product==null?-1:product.ImageStore;
            sourceAccount=product==null?0:product.ImageAccount;
            productUrl=product==null?"":api?product.CatalogPhoto:product.ImageUrl;
            Text="同屏比价 · 以图找厂";ShowInTaskbar=false;StartPosition=FormStartPosition.CenterParent;
            FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=false;
            AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
            Font=Ui.Body;BackColor=BoardStyle.Paper;ClientSize=new Size(684,456);
            var body=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=3,Padding=new Padding(22,12,22,16)};
            Ui.Fixed(body,360);Ui.Flex(body);
            foreach(int h in new[]{52,0,62})body.RowStyles.Add(new RowStyle(h==0?SizeType.Percent:SizeType.Absolute,h==0?100:h));
            Controls.Add(body);
            var title=BoardStyle.Label("以图找厂",BoardStyle.Text,BoardStyle.LargeTitle);
            body.Controls.Add(title,0,0);
            var dest=BoardStyle.Label("1688   /   账号 "+(account==0?"A":"B"),BoardStyle.Green,BoardStyle.Bold);
            dest.TextAlign=ContentAlignment.MiddleRight;body.Controls.Add(dest,1,0);
            var frame=new Panel{Dock=DockStyle.Fill,Padding=new Padding(8),Margin=new Padding(0,0,14,0)};
            BoardStyle.Surface(frame,Color.White);body.Controls.Add(frame,0,1);
            // Separate image decoding from the visible preview. A WebView2
            // child window must never cover the exact bitmap being submitted.
            loader=new ProductPicture(folder,routes){Margin=Padding.Empty,Dock=DockStyle.None,
                Location=new Point(-520,0),Size=new Size(460,460)};
            frame.Controls.Add(loader);
            preview=new PictureBox{Name="PhotoPreview",Dock=DockStyle.Fill,BackColor=Color.White,SizeMode=PictureBoxSizeMode.Zoom};
            frame.Controls.Add(preview);preview.BringToFront();
            var tools=new TableLayoutPanel{ColumnCount=1,RowCount=5,Dock=DockStyle.Fill,Padding=new Padding(15,10,15,12),Margin=Padding.Empty};
            BoardStyle.Surface(tools,Color.White);body.Controls.Add(tools,1,1);Ui.Flex(tools);
            foreach(int h in new[]{42,53,53,53,0})tools.RowStyles.Add(new RowStyle(h==0?SizeType.Percent:SizeType.Absolute,h==0?100:h));
            caption=BoardStyle.Label("选择参考图",BoardStyle.Text,BoardStyle.Section);tools.Controls.Add(caption,0,0);
            reset=BoardStyle.Button("使用当前商品主图",210,async delegate{await LoadCurrent();});
            reset.Name="UseMainPhoto";reset.Enabled=store>=0&&productUrl.Length>0;
            choose=BoardStyle.Button("从电脑选择图片",210,delegate{ChooseFile();});choose.Name="ChooseImage";
            paste=BoardStyle.Button("粘贴图片    Ctrl + V",210,delegate{PasteImage();});paste.Name="PasteImage";
            int row=1;
            foreach(var button in new[]{reset,choose,paste}){
                button.Height=37;button.Anchor=AnchorStyles.Left|AnchorStyles.Right;tools.Controls.Add(button,0,row++);
            }
            hint=BoardStyle.Label("支持 JPG、PNG 和 BMP 图片。",BoardStyle.Sub);
            tools.Controls.Add(hint,0,4);
            var warning=BoardStyle.Label("确认后仅向所选账号的 1688 提交预览图。\n自动筛选供应商，最多核对 5 家，优先列出 3 家。",BoardStyle.Sub);
            body.Controls.Add(warning,0,2);
            var buttons=BoardStyle.Row();Ui.Flex(buttons);Ui.Fixed(buttons,172);
            var cancel=BoardStyle.Button("取消",86,delegate{DialogResult=DialogResult.Cancel;});CancelButton=cancel;
            submit=BoardStyle.Primary("发图到 1688 找厂",162,delegate{if(preview.Image!=null)DialogResult=DialogResult.OK;});
            submit.Name="SubmitPhoto";submit.Anchor=AnchorStyles.Right;submit.Height=cancel.Height=39;
            buttons.Controls.Add(cancel,0,0);buttons.Controls.Add(submit,1,0);body.Controls.Add(buttons,1,2);
            submit.Enabled=false;
            KeyPreview=true;
            KeyDown+=delegate(object s,KeyEventArgs e){if(e.Control&&e.KeyCode==Keys.V){e.SuppressKeyPress=true;PasteImage();}};
            Shown+=delegate{
                BeginInvoke(new Action(async delegate{
                    if(IsDisposed||revision!=0)return;
                    if(InitialFile!=null)LoadFile(InitialFile);
                    else if(InitialPaste)PasteImage();
                    else if(InitialPicker)ChooseFile();
                    else if(reset.Enabled)await LoadCurrent();
                    else hint.Text="先选择或粘贴一张商品照片。";
                }));
            };
            FormClosed+=delegate{revision++;};
        }
        protected override void Dispose(bool disposing){
            if(disposing&&preview!=null&&preview.Image!=null){preview.Image.Dispose();preview.Image=null;}
            base.Dispose(disposing);
        }
        private void SetPhoto(Bitmap photo,string label,bool fromCard){
            ++revision;
            var old=preview.Image;preview.Image=photo;if(old!=null)old.Dispose();
            caption.Text=label;MainPhoto=fromCard;submit.Enabled=photo!=null;
            hint.Text=photo==null?"请选择其他图片。":"发图前请检查地址、手机号等信息。";
        }
        private async Task<Bitmap> DownloadPhoto(int market,int owner,string url,int version,int tries){
            loader.Display(market,owner,url);
            for(int n=0;n<tries&&version==revision&&!IsDisposed;n++){
                await Task.Delay(120);
                if(IsDisposed||version!=revision)return null;
                var photo=await loader.SearchPhoto(market,owner,url);
                if(photo!=null)return photo;
            }
            return null;
        }
        private static async void ReleaseUnused(Task<Bitmap> task){
            try{var unused=await task;if(unused!=null)unused.Dispose();}catch(Exception){}
        }
        private async Task LoadCurrent(){
            SetPhoto(null,"正在加载商品主图",false);hint.Text="也可以直接选择其他图片。";
            int version=revision;
            Bitmap photo=null;
            try{
                var full=DownloadPhoto(store,sourceAccount,productUrl,version,36);
                if(await Task.WhenAny(full,Task.Delay(2500))==full)photo=await full;
                else{
                    // A paused preview controller should not block a usable
                    // product photo already visible on this exact listing.
                    if(!IsDisposed&&version==revision)photo=await cardImage.SearchPhoto(store,sourceAccount,productUrl);
                    if(photo==null)photo=await full;
                    else ReleaseUnused(full);
                }
                if(photo==null&&!IsDisposed&&version==revision)photo=await cardImage.SearchPhoto(store,sourceAccount,productUrl);
            }catch(Exception){/* The CDN can be unavailable. Local files are still supported. */}
            if(IsDisposed||version!=revision){if(photo!=null)photo.Dispose();return;}
            SetPhoto(photo,photo!=null?"当前商品主图":"主图加载失败",true);
        }
        private void ChooseFile(){
            using(var file=new OpenFileDialog{Title="选择商品图",Filter="商品图|*.jpg;*.jpeg;*.png;*.bmp",CheckFileExists=true}){
                if(file.ShowDialog(this)!=DialogResult.OK)return;
                LoadFile(file.FileName);
            }
        }
        private void LoadFile(string path){
            try{
                using(var stream=File.OpenRead(path)){
                    if(stream.Length>16*1024*1024)throw new InvalidDataException();
                    using(var photo=Image.FromStream(stream,false,true))SetPhoto(Clean(photo),"本机图片",false);
                }
            }catch(Exception){SetPhoto(null,"图片无法读取",false);hint.Text="请用不超过 16 MB、2400 万像素的商品图。";}
        }
        private void PasteImage(){
            try{
                using(var photo=Clipboard.GetImage()){
                    if(photo==null)throw new InvalidDataException();
                    SetPhoto(Clean(photo),"粘贴的图片",false);
                }
            }catch(Exception){SetPhoto(null,"未读取到图片",false);hint.Text="请先复制商品图，再粘贴。";}
        }
        // Rasterize into a fresh image. Filenames, EXIF and embedded location
        // information never go into the File supplied to the official form.
        internal static Bitmap Clean(Image source){
            if(source.Width<48||source.Height<48||(long)source.Width*source.Height>24000000)throw new InvalidDataException();
            if(source.PropertyIdList.Contains(274)){
                var bytes=source.GetPropertyItem(274).Value;
                int value=bytes.Length<2?0:BitConverter.ToUInt16(bytes,0);
                if(value>1&&value<=8)source.RotateFlip(new[]{RotateFlipType.RotateNoneFlipNone,RotateFlipType.RotateNoneFlipX,
                    RotateFlipType.Rotate180FlipNone,RotateFlipType.Rotate180FlipX,RotateFlipType.Rotate90FlipX,
                    RotateFlipType.Rotate90FlipNone,RotateFlipType.Rotate270FlipX,RotateFlipType.Rotate270FlipNone}[value-1]);
            }
            double s=Math.Min(1,1024.0/Math.Max(source.Width,source.Height));
            var result=new Bitmap(Math.Max(1,(int)(source.Width*s)),Math.Max(1,(int)(source.Height*s)),PixelFormat.Format24bppRgb);
            using(var g=Graphics.FromImage(result)){
                g.Clear(Color.White);g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.DrawImage(source,0,0,result.Width,result.Height);
            }
            return result;
        }
    }
}
