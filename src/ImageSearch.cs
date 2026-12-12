using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace TwinShop
{
    internal sealed partial class ShopPane
    {
        private Func<bool> imageRequest;
        private ulong imageDocument;
        private static readonly string ImageForm=Script("image-search.js");
        private TaskCompletionSource<string> imageDetail;
        private ulong detailDocument;
        private bool TakeImageDetail(Microsoft.Web.WebView2.Core.CoreWebView2NewWindowRequestedEventArgs e){
            Uri page;
            if(imageDetail==null||Market!=Store.All[3]||DocumentId!=detailDocument||
               !Uri.TryCreate(CurrentAddress,UriKind.Absolute,out page)||!Store.IsImageResults(page))return false;
            var direct=Store.DetailAddress(Market,e.Uri);
            Uri target;
            if(String.IsNullOrEmpty(direct)&&e.IsUserInitiated)return false;
            if(String.IsNullOrEmpty(direct)&&Uri.TryCreate(e.Uri,UriKind.Absolute,out target)&&
                Market.SellerPageGate(target)!=null)MarkInlineGate();
            e.Handled=true;
            imageDetail.TrySetResult(direct);
            return true;
        }
        // Resolve just the exact result chosen manually or by the bounded shortlist.
        // Let the site generate the destination and accept a real offer URL only.
        internal async Task<string> ResolveImageOffer(Observation item,Uri page){
            if(imageDetail!=null||!Store.IsImageResults(page)||CurrentAddress!=page.AbsoluteUri||
                !DocumentReady||PhotoGate()!=null||item.pageType!="imageOffer"||Market!=Store.All[3])return null;
            detailDocument=DocumentId;
            var capture=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            imageDetail=capture;
            try{
                string selection=Json.Serialize(new{item.image,item.title,shop=item.seller==null?null:item.seller.ShopName,imageOffer=true});
                string answer=await Browser.CoreWebView2.ExecuteScriptAsync(CardsScript+"("+selection+")");
                if(answer!="true"){
                    if(answer.StartsWith("\"")&&DocumentReady&&DocumentId==detailDocument&&CurrentAddress==page.AbsoluteUri)
                        return Store.DetailAddress(Market,Json.Deserialize<string>(answer));
                    return null;
                }
                var done=await Task.WhenAny(capture.Task,Task.Delay(2500));
                return done==capture.Task&&DocumentReady&&detailDocument==DocumentId&&CurrentAddress==page.AbsoluteUri?
                    capture.Task.Result:null;
            }finally{imageDetail=null;}
        }
        internal async Task<bool> ImagePageBlocked(){
            if(PhotoGate()!=null)return true;
            ulong version=DocumentId;
            var flag=await Browser.CoreWebView2.ExecuteScriptAsync(
                @"(/安全验证|请拖动滑块|访问受限|请完成验证|滑动验证/.test(document.title+' '+(document.body?.innerText||'').slice(0,1400))||
                  Boolean(document.querySelector('#nocaptcha,#nc_1_wrapper,iframe[src*=""punish""]')))");
            if(!IsDisposed&&version==DocumentId&&flag=="true")MarkInlineGate();
            return IsDisposed||version!=DocumentId||HasInlineGate;
        }

        internal string PhotoGate(bool includeLoadFailure=true){
            Uri u;
            if(HasInlineGate)return "1688 需要平台验证";
            if(!Uri.TryCreate(CurrentAddress,UriKind.Absolute,out u))return null;
            var gate=Store.All[3].SellerPageGate(u);
            if(gate!=null)return gate==SellerLookup.Login?"1688 需要登录":"1688 需要平台验证";
            return !includeLoadFailure||NavigationFailure==null?null:"1688 页面无法加载";
        }
        // One deliberate submission on the current account. Polling only reads
        // the rendered form, never retries an upload or a blocked navigation.
        internal async Task<string> SubmitPhoto(byte[] jpeg,Func<bool> active){
            if(Market!=Store.All[3]||jpeg==null||jpeg.Length==0||jpeg.Length>1500000||imageRequest!=null)
                return "无法开始图搜，请检查图片或稍后再试";
            string ticket=Guid.NewGuid().ToString("N");
            imageRequest=active;
            imageDocument=0;
            string phase="check";
            try{
                var watch=System.Diagnostics.Stopwatch.StartNew();
                while(watch.ElapsedMilliseconds<18000){
                    if(IsDisposed||!active())return "已切换页面，图搜停止";
                    var gate=PhotoGate();
                    if(gate!=null)return gate;
                    Uri url;
                    bool known=Uri.TryCreate(CurrentAddress,UriKind.Absolute,out url);
                    if(known&&Store.IsImageResults(url)&&phase!="check")return null;
                    if(!DocumentReady){await Task.Delay(120);continue;}
                    if(!known||url.AbsoluteUri!=Market.Home)return "1688 已离开图搜页";
                    if(imageDocument==0)imageDocument=DocumentId;
                    if(imageDocument!=DocumentId)return "网页已切换，图搜停止";
                    if(phase=="started"){await Task.Delay(150);continue;}
                    string code=ImageForm+"('"+phase+"','"+ticket+"'"+
                        (phase=="send"?",'"+Convert.ToBase64String(jpeg)+"'":"")+")";
                    string result=Json.Deserialize<string>(await Browser.CoreWebView2.ExecuteScriptAsync(code));
                    if(result=="ready"&&phase=="check"){phase="send";continue;}
                    if(result=="sent"&&phase=="send")phase="search";
                    else if(result=="started"&&phase=="search")phase="started";
                    else if(result=="blocked"){MarkInlineGate();return "1688 需要平台验证";}
                    else if(result=="busy")return "1688 图搜框已有图片，请先清除";
                    else if(result=="rejected")return "1688 未接受这张图片，可换图重试";
                    else if(result!="waiting"&&!(phase=="check"&&result=="missing"))
                        return "1688 图搜页面已变化，请查看右侧网页";
                    await Task.Delay(160);
                }
                return phase=="check"?"未找到 1688 的以图搜款入口":"1688 未返回图搜结果，请查看右侧网页";
            }finally{imageRequest=null;imageDocument=0;}
        }
    }

    internal sealed partial class CompareBoard
    {
        private TableLayoutPanel photoStrip;
        private PictureBox searchSample;
        private Label imageHeadline,imageMessage;
        private Button findPhoto;
        private readonly LinkLabel[] previewPicks=new LinkLabel[2];
        private int imageEpoch,imageAccount;
        private bool resolvingOffer,fromMainPhoto;
        private string originalVariant;
        private PhotoSignature signature;
        private bool PhotoView {get{return signature!=null;}}
        private void BuildImageStrip(){
            photoStrip=new TableLayoutPanel{Name="ImageResults",ColumnCount=3,RowCount=2,Height=119,
                Padding=new Padding(13,10,13,10),Visible=false,Margin=new Padding(0,0,0,6)};
            BoardStyle.Surface(photoStrip,Color.White);
            Ui.Fixed(photoStrip,111);Ui.Flex(photoStrip);Ui.Fixed(photoStrip,102);
            photoStrip.RowStyles.Add(new RowStyle(SizeType.Absolute,39));photoStrip.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            searchSample=new PictureBox{Dock=DockStyle.Fill,Margin=new Padding(0,0,13,0),SizeMode=PictureBoxSizeMode.Zoom,AccessibleName="找厂参考图"};
            photoStrip.Controls.Add(searchSample,0,0);photoStrip.SetRowSpan(searchSample,2);
            imageHeadline=BoardStyle.Label("",BoardStyle.Green,BoardStyle.Section);
            imageMessage=BoardStyle.Label("",BoardStyle.Sub);
            photoStrip.Controls.Add(imageHeadline,1,0);photoStrip.Controls.Add(imageMessage,1,1);
            var close=BoardStyle.Button("退出图搜",92,delegate{ClosePhotoView();Notice("已退出图搜。");});
            close.Name="ReturnToOffer";close.Anchor=AnchorStyles.Right;
            photoStrip.Controls.Add(close,2,0);photoStrip.SetRowSpan(close,2);
            catalog.Controls.Add(photoStrip);
            Disposed+=delegate{if(searchSample.Image!=null)searchSample.Image.Dispose();};
        }
        private void ClosePhotoView(){
            EndSources();
            if(!PhotoView)return;
            imageEpoch++;suggestionVersion++;signature=null;resolvingOffer=false;
            fromMainPhoto=false;originalVariant=null;
            var old=searchSample.Image;searchSample.Image=null;if(old!=null)old.Dispose();
            suggestions=new ShopPane.Observation[0];sourcePane=null;sourcePage=null;firstSuggestion=0;
            photoStrip.Visible=false;photoStrip.Height=BoardStyle.Px(119);photoStrip.RowStyles[0].Height=BoardStyle.Px(39);
            activeCard.Visible=Product!=null;findPhoto.Enabled=true;
            DrawSuggestions();catalog.AutoScrollPosition=Point.Empty;
        }
        private void StopImageSearch(string message){
            if(!PhotoView||closing)return;
            sourceRequest=-1;
            ImageStatus(message);
        }
        private void ImageStatus(string message){
            if(!PhotoView||closing)return;
            imageMessage.Text=message;SetTip(imageMessage,message);Notice(message);
        }
        private Button photoStart;
        private void BuildPhotoStart(){
            var button=photoStart=new Button{Name="DropPhoto",AccessibleName="选择图片或拖入商品图查找供应商",
                Height=226,Margin=Padding.Empty,BackColor=Color.White,FlatStyle=FlatStyle.Flat,
                Cursor=Cursors.Hand,AllowDrop=true,UseVisualStyleBackColor=false};
            button.FlatAppearance.BorderSize=0;button.FlatAppearance.MouseOverBackColor=Color.FromArgb(248,253,252);
            button.FlatAppearance.MouseDownBackColor=BoardStyle.Mint;
            button.Paint+=BoardStyle.DrawPhotoStart;
            button.Click+=async delegate{await FindWithPhoto(null,false,true);};
            button.DragEnter+=delegate(object sender,DragEventArgs e){
                e.Effect=(e.AllowedEffect&DragDropEffects.Copy)!=0&&e.Data.GetDataPresent(DataFormats.FileDrop)?
                    DragDropEffects.Copy:DragDropEffects.None;
            };
            button.DragDrop+=async delegate(object sender,DragEventArgs e){
                var files=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(files==null||files.Length!=1||!System.Text.RegularExpressions.Regex.IsMatch(files[0],@"(?i)\.(?:jpe?g|png|bmp)$")){
                    Notice("请拖入一张 JPG、PNG 或 BMP 商品图。");return;
                }
                string path=files[0];
                await Task.Yield();
                if(!closing&&button.Visible)await FindWithPhoto(path);
            };
            catalog.Controls.Add(button);
        }
        private async Task FindWithPhoto(string file=null,bool paste=false,bool pick=false){
            int account=Math.Max(0,browseAccount.SelectedIndex);
            byte[] jpeg;
            var original=Product;
            using(var dialog=new ImageSearchDialog(root,activeRoutes,Product,picture,account){InitialFile=file,InitialPaste=paste,InitialPicker=pick}){
                if(dialog.ShowDialog(this)!=DialogResult.OK||closing)return;
                if(original!=Product||account!=browseAccount.SelectedIndex){Notice("商品或账号已切换，请重新选图。");return;}
                ClosePhotoView();supplierList=false;scrollToSuppliers=false;int version=++imageEpoch;
                imageAccount=account;fromMainPhoto=dialog.MainPhoto;
                originalVariant=spec.Text.Trim();
                RequestSources(account,fromMainPhoto&&Product!=null?ProductTitle():"",true);
                searchSample.Image=dialog.CopyPhoto();signature=new PhotoSignature(searchSample.Image);
                jpeg=dialog.Jpeg();
                suggestionVersion++;firstSuggestion=0;sourcePage=null;sourcePane=null;scrollToSuppliers=false;
                suggestions=new ShopPane.Observation[0];
                activeCard.Visible=empty.Visible=photoStart.Visible=false;photoStrip.Visible=true;supplierFilter.SelectedIndex=0;
                imageHeadline.Text="1688 以图找厂   ·   账号 "+(account==0?"A":"B");
                DrawSuggestions();catalog.AutoScrollPosition=Point.Empty;
                findPhoto.Enabled=false;
                int lookup=lookupVersion;
                try{
                    var existing=Work==null?null:Work.Panes[3,account];
                    if(existing!=null&&existing.PhotoGate(false)!=null){
                        await ViewSite(3,account,null);
                        if(version==imageEpoch)StopImageSearch((existing.PhotoGate()??"网页已切换")+"，未发图。");
                        return;
                    }
                    ImageStatus("正在打开 1688 官方以图搜款…");
                    await ViewSite(3,account,Store.All[3].Home);
                    if(closing||version!=imageEpoch||Work==null)return;
                    var pane=Work.Panes[3,account];
                    Func<bool> active=()=>!closing&&version==imageEpoch&&lookup==lookupVersion&&IsBrowsed(pane);
                    if(pane==null||!active()){StopImageSearch("平台网页已切换，未发图。");return;}
                    ImageStatus("正在使用这张图搜索 1688 商品…");
                    string issue=await pane.SubmitPhoto(jpeg,active);
                    if(!active())return;
                    if(issue!=null){StopImageSearch(issue+"，已停止自动请求。");return;}
                    if(sourcePane==null){
                        ImageStatus("已提交图片，正在读取 1688 返回的商品…");
                        CheckPhotoWait(pane,version);
                    }
                }catch(Exception){if(version==imageEpoch)StopImageSearch("图搜中断，请查看右侧 1688 网页。");}
                finally{if(!closing&&version==imageEpoch)findPhoto.Enabled=true;}
            }
        }
        private async void CheckPhotoWait(ShopPane pane,int version){
            await Task.Delay(16000);
            if(closing||version!=imageEpoch||!IsBrowsed(pane)||sourcePane!=null||pane.IsDisposed||pane.DocumentReady)return;
            StopImageSearch(pane.PhotoGate()??"1688 图搜页面加载超时，请检查右侧网页。");
        }
        private async Task SelectImageResult(ShopPane pane,ShopPane.Observation item,Uri page,bool supplierOnly){
            if(resolvingOffer)return;
            EndSources();
            int version=imageEpoch;ulong document=pane.DocumentId;
            try{
                resolvingOffer=true;
                if(await pane.ImagePageBlocked()){StopImageSearch("1688 需要平台验证，已停止自动请求。");return;}
                if(closing||imageEpoch!=version||!IsBrowsed(pane)||document!=pane.DocumentId||pane.CurrentAddress!=page.AbsoluteUri)return;
                if(String.IsNullOrEmpty(item.url)){
                    ImageStatus("正在核对这张商品卡对应的 1688 详情…");
                    var link=await pane.ResolveImageOffer(item,page);
                    if(closing||imageEpoch!=version||!IsBrowsed(pane))return;
                    if(link==null){ImageStatus("未能核对商品链接，可在右侧打开详情后选为比价商品。");return;}
                    item.url=link;
                }
                if(Store.DetailAddress(Store.All[3],item.url)==null||document!=pane.DocumentId||!pane.DocumentReady||pane.CurrentAddress!=page.AbsoluteUri){
                    ImageStatus("商品卡已变化，请重新选择。");return;
                }
                bool same=fromMainPhoto&&Product!=null&&Product.ImageStore==3&&Store.SameDetail(Store.All[3],Product.ImagePage,item.url);
                string variant=same||spec.Text.Trim()!=originalVariant?spec.Text.Trim():"";
                ClosePhotoView();
                PickCard(pane,item,page,supplierOnly,variant);
            }catch(Exception){if(version==imageEpoch)ImageStatus("暂未能打开这件商品，请在右侧核对。");}
            finally{if(version==imageEpoch)resolvingOffer=false;}
        }
        private async void CompareVisiblePhoto(int slot,ShopPane.Observation item,int version){
            try{
                for(int n=0;n<24;n++){
                    await Task.Delay(180);
                    if(closing||version!=imageEpoch||!PhotoView||previewItems[slot]!=item)return;
                    using(var photo=await previewPhotos[slot].SearchPhoto(3,imageAccount,item.image)){
                        if(photo==null)continue;
                        if(closing||version!=imageEpoch||previewItems[slot]!=item)return;
                        string tag=PhotoSignature.Description(signature.Distance(new PhotoSignature(photo)));
                        previewFacts[slot].Text=tag+"    ·    规格和生产方待核对";return;
                    }
                }
            }catch(Exception){/* The platform result stays selectable even if its thumbnail fails. */}
        }
    }
}
