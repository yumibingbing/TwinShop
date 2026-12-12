using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace TwinShop
{
    internal sealed partial class CompareBoard
    {
        private sealed class SourceRound
        {
            internal ShopPane Pane;
            internal ulong Document;
            internal Uri Page;
            internal string Query,Variant,Summary="",Hold="",Phase="";
            internal int Account,Attempts,ReadCount;
            internal bool Running=true;
            internal SourceCandidate[] Pool,Showing=new SourceCandidate[0];
            internal CancellationTokenSource Stop=new CancellationTokenSource();
            internal RegistrySearch.Round Registry=new RegistrySearch.Round();
            internal readonly Dictionary<string,PublicCompany> Profiles=new Dictionary<string,PublicCompany>();
        }
        private SourceRound currentSources;
        private int sourceRequest=-1;
        private string sourceQuery;
        private bool sourceImage;
        private void RequestSources(int account,string query,bool byImage){
            EndSources();
            sourceRequest=account;sourceQuery=query;sourceImage=byImage;explainSources=false;
        }
        private void EndSources(){
            sourceRequest=-1;
            var run=currentSources;currentSources=null;
            if(run==null)return;
            run.Stop.Cancel();
            if(!closing&&sourcesTable!=null&&!sourcesTable.IsDisposed){
                sourcesTable.Visible=false;
                foreach(var v in sourceRows){
                    v.Row=null;v.Photo.Image=null;
                    foreach(var control in new System.Windows.Forms.Control[]{v.Name,v.Reason,v.People,v.Year,v.Price,v.PriceKind,v.Grade,v.Photo}){
                        SetTip(control,"");control.Text="";
                    }
                    v.Photo.AccessibleName=null;
                }
            }
            foreach(var c in run.Pool)c.Dispose();
            if(!run.Running)run.Stop.Dispose();
        }
        private bool SameSearch(SourceRound run){
            return !closing&&currentSources==run&&IsBrowsed(run.Pane)&&!run.Pane.IsDisposed&&run.Pane.DocumentReady&&
                run.Pane.DocumentId==run.Document&&run.Pane.CurrentAddress==run.Page.AbsoluteUri;
        }
        private static string KindOfBlock(string reason){
            return !String.IsNullOrEmpty(reason)&&Regex.IsMatch(reason,@"需要登录|等待验证|需登录|被拦截|登录或验证|访问验证|访问受限|需平台验证")?
                "企业查询需验证":"";
        }
        // Only an explicit supplier search arms this action. Shopping-page
        // changes, four-site price queries and list filters cannot launch it.
        private async void StartSources(ShopPane pane,Uri page,ulong document){
            if(sourceRequest<0||currentSources!=null||pane!=sourcePane||pane.Market!=Store.All[3]||
               sourceRequest!=(pane.Account=="A"?0:1)||sourceImage!=Store.IsImageResults(page)||
               sourceImage!=PhotoView||!sourceImage&&!supplierList||suggestions.Length==0||!IsBrowsed(pane)||
               !pane.DocumentReady||pane.DocumentId!=document||pane.CurrentAddress!=page.AbsoluteUri||pane.PhotoGate()!=null)return;
            var run=new SourceRound{Pane=pane,Page=page,Account=sourceRequest,Document=document,Query=sourceQuery??"",
                Variant=PhotoView&&fromMainPhoto&&originalVariant==spec.Text.Trim()?"":spec.Text.Trim()};
            sourceRequest=-1;
            int names=suggestions.Where(x=>x.seller!=null&&!String.IsNullOrWhiteSpace(x.seller.ShopName))
                .Select(x=>SourceCandidate.NameKey(x.seller.ShopName)).Distinct().Count();
            run.Summary=suggestions.Length+" 款 · "+names+" 个供应商名称";
            run.Pool=suggestions.Select((item,index)=>new SourceCandidate(item,index,run.Query))
                .Where(c=>(c.Link!=null||sourceImage&&c.Item.pageType=="imageOffer")&&SourceCandidate.Relevant(run.Query,run.Variant,c.Item.title))
                .OrderByDescending(c=>c.Initial).ThenBy(c=>c.Position).ToArray();
            currentSources=run;
            run.Stop.CancelAfter(TimeSpan.FromSeconds(100));
            var cancel=run.Stop.Token;
            string message=null;
            try{
                SizeCards();catalog.AutoScrollPosition=System.Drawing.Point.Empty;
                if(run.Pool.Length==0){message="没有匹配的货源，请检查型号和规格";return;}
                run.Phase=PhotoView?"比对主图":"筛选货源";
                PaintSources(run);
                if(await pane.ImagePageBlocked()){message="1688 需要验证，已停止核对";return;}
                if(!SameSearch(run))return;
                // Use the whole first page for photo matching. A strong match
                // can be the last offer or a store's second photograph. Without
                // a reference image only the leading suppliers need thumbnails.
                var photos=PhotoView?run.Pool:SourceCandidate.Distinct(run.Pool).Take(SourceCandidate.MaxDetails).ToArray();
                try{await pane.ReadSourceImages(this,photos,signature,cancel);}
                catch(Exception){cancel.ThrowIfCancellationRequested();} // Web image unavailable: preserve platform order and labels.
                if(!SameSearch(run))return;
                var ranked=SourceCandidate.Distinct(run.Pool).ToArray();
                if(ranked.Any(c=>c.Distance<26))ranked=ranked.Where(c=>!c.Distance.HasValue||c.Distance<48).ToArray();
                var pool=ranked.Take(SourceCandidate.MaxDetails).ToArray();
                foreach(var unused in run.Pool.Except(pool))unused.Dispose();
                run.Pool=pool;
                if(pool.Length==0){message="未找到可核对的同款";return;}
                run.Phase="核对 1688 详情";PaintSources(run);
                using(var reader=new ShopPane.SourceReader(pane,cancel)){
                    await reader.Initialize(this);
                    Task pending=Task.FromResult(0);
                    foreach(var row in pool){
                        if(run.Attempts>=SourceCandidate.VisibleCount){
                            await pending;
                            if(!SameSearch(run)||!String.IsNullOrEmpty(run.Hold)||pool.Count(c=>c.FactoryEvidence)>=SourceCandidate.VisibleCount)break;
                            if(row.TradeName&&row.Clue=="经销线索"&&pool.Count(c=>c.Card!=null&&c.Eligible)>=SourceCandidate.VisibleCount)break;
                        }
                        if(run.Attempts>0)await Task.Delay(650,cancel);
                        if(!SameSearch(run))return;
                        cancel.ThrowIfCancellationRequested();
                        if(resolvingOffer||pane.PhotoGate()!=null||await pane.ImagePageBlocked()){
                            message="1688 页面已变化或需要验证，已停止核对";break;
                        }
                        if(!SameSearch(run))return;
                        run.Attempts++;row.Stage="正在读取详情";
                        run.Phase="正在核对第 "+run.Attempts+" 家";PaintSources(run);
                        if(row.Link==null){
                            var url=await pane.ResolveImageOffer(row.Item,page);
                            if(!SameSearch(run))return;
                            row.Link=Store.DetailAddress(Store.All[3],url);
                            if(row.Link!=null)row.Item.url=row.Link;
                        }
                        cancel.ThrowIfCancellationRequested();
                        if(row.Link==null){
                            row.Issue="详情链接未确认";row.Checked=true;
                            if(pane.PhotoGate()!=null){message=pane.PhotoGate()+"，已停止核对";break;}
                            continue;
                        }
                        if(pool.Any(x=>x!=row&&x.Checked&&Store.SameDetail(Store.All[3],x.Link,row.Link))){
                            row.Rejected=true;row.Checked=true;continue;
                        }
                        var detail=await reader.Read(row.Link,run.Variant);
                        if(!SameSearch(run))return;
                        cancel.ThrowIfCancellationRequested();
                        row.Checked=true;
                        if(detail==null){row.Issue="详情读取超时";continue;}
                        if(IsHaltStatus(detail.status)){
                            row.Issue=detail.status;message="1688 "+detail.status+"，已停止读取详情";break;
                        }
                        if(!Store.SameDetail(Store.All[3],row.Link,detail.url)){
                            row.Issue="详情未确认";continue;
                        }
                        run.ReadCount++;
                        row.UseDetail(detail,run.Variant);
                        if(row.Rejected)continue;
                        if(!SourceCandidate.Relevant(run.Query,run.Variant,String.IsNullOrWhiteSpace(detail.title)?row.Item.title:detail.title)){
                            row.Rejected=true;continue;
                        }
                        var seller=detail.seller;
                        if(seller==null||String.IsNullOrWhiteSpace(seller.PlatformCompany)){
                            row.Issue="详情缺公司全称";continue;
                        }
                        seller.ApplyCompanyPolicy(3);
                        string key=SourceCandidate.NameKey(seller.PlatformCompany);
                        if(row.Key.Length!=0&&key!=row.Key){
                            row.Rejected=true;row.Issue="列表与详情主体不符";continue;
                        }
                        if(pool.Any(x=>x!=row&&x.Card!=null&&(SourceCandidate.NameKey(x.Name)==key||
                            !String.IsNullOrEmpty(seller.PlatformCreditCode)&&seller.PlatformCreditCode==x.Card.Seller.PlatformCreditCode))){
                            row.Rejected=true;continue;
                        }
                        // Read the next detail while the previous public lookup
                        // completes. Only one request chain per site at a time.
                        row.Stage="等待查企业";PaintSources(run);
                        await pending;
                        if(!SameSearch(run))return;
                        cancel.ThrowIfCancellationRequested();
                        pending=CheckSourceCompany(run,row,cancel);
                    }
                    if(SameSearch(run)&&!pending.IsCompleted){run.Phase="核对股东与参保";PaintSources(run);}
                    await pending;
                }
            }catch(OperationCanceledException){message="核对已停止";}
            catch(Exception ex){message="本轮核对中断，保留已读结果";System.Diagnostics.Trace.WriteLine("货源核对 "+ex.GetType().Name);}
            finally{
                run.Running=false;
                run.Stop.Cancel();run.Registry.Dispose();
                if(currentSources!=run)run.Stop.Dispose();
                else if(!SameSearch(run))EndSources();
                else{
                    foreach(var c in run.Pool.Where(x=>x.Pending||!x.Checked||x.Stage=="等待查企业")){
                        c.Pending=false;c.Stage="仅见列表";
                        if(c.Card!=null)RefreshSourceCard(c);
                    }
                    run.Phase=message??(!String.IsNullOrEmpty(run.Hold)?run.Hold:"查到 "+run.ReadCount+" 条详情");
                    PaintSources(run);
                }
            }
        }
        private async Task CheckSourceCompany(SourceRound run,SourceCandidate row,CancellationToken cancel){
            var seller=row.Detail.seller;
            row.Pending=true;row.Stage="正在查企业";RefreshSourceCard(row);PaintSources(run);
            try{
                if(!companyLookupReady){row.Issue="未查询企业";return;}
                if(run.Hold!=""){row.Issue=run.Hold;return;}
                PublicCompany profile;
                if(!run.Profiles.TryGetValue(row.Card.Company,out profile)){
                    using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
                        deadline.CancelAfter(TimeSpan.FromSeconds(24));
                        profile=await companies.ResolveProfile(row.Card.Company,deadline.Token,run.Registry);
                        deadline.Token.ThrowIfCancellationRequested();
                    }
                    if(!SameSearch(run))return;
                    run.Profiles[row.Card.Company]=profile;
                }
                if(profile==null||profile.Name!=row.Card.Company){row.Issue="主体待核实";return;}
                seller.CompanyPublicInfo=profile;
                if(profile.Factory==null){
                    run.Hold=KindOfBlock(profile.SocialInsurance.Reason);
                    row.Issue=run.Hold.Length>0?run.Hold:"公开资料未取到";
                }
            }catch(OperationCanceledException){row.Issue=cancel.IsCancellationRequested?"核对已停止":"企业查询超时";}
            catch(Exception){row.Issue="企业资料未取到";}
            finally{
                if(run.Running&&SameSearch(run)){
                    row.Pending=false;RefreshSourceCard(row);PaintSources(run);
                }
            }
        }
        private static SourceCandidate[] HeldSources(SourceRound run){
            return run.Pool.Where(c=>!c.Rejected&&c.Card!=null&&c.Card.Profile==null&&c.Issue=="企业查询需验证").ToArray();
        }
        private async void ResumeSources(){
            var run=currentSources;
            if(run==null||run.Running||!SameSearch(run)||run.Hold=="")return;
            var missing=HeldSources(run);
            if(missing.Length==0)return;
            var first=missing[0];
            var opened=DateTime.Now;
            // Keep the verified InPrivate session alive for this run only.
            using(var dialog=new RegistryDialog(root,first.Card.Company,true)){
                if(dialog.ShowDialog(this)!=System.Windows.Forms.DialogResult.OK||!SameSearch(run))return;
                if(!companies.ResumeVerifiedLookup(dialog.Result,first.Card.Seller,opened)){
                    Notice("本次读取未确认同名企业的登记信息，已保留原结果。");return;
                }
                first.Card.Seller.SelectedFactory=dialog.Result;first.Issue=null;RefreshSourceCard(first);
                run.Stop.Dispose();run.Stop=new CancellationTokenSource(TimeSpan.FromSeconds(75));
                run.Registry=new RegistrySearch.Round();run.Running=true;run.Hold="";run.Phase="正在补查企业";
                PaintSources(run);
                try{
                    foreach(var c in missing.Skip(1)){
                        if(!SameSearch(run)||run.Stop.IsCancellationRequested||run.Hold!="")break;
                        run.Profiles.Remove(c.Card.Company);c.Issue=null;
                        await CheckSourceCompany(run,c,run.Stop.Token);
                    }
                }finally{
                    bool stopped=run.Stop.IsCancellationRequested;
                    run.Running=false;run.Stop.Cancel();run.Registry.Dispose();
                    if(currentSources!=run)run.Stop.Dispose();
                    else if(!SameSearch(run))EndSources();
                    else{
                        run.Phase=stopped?"补查已停止":run.Hold!=""?run.Hold:"补查完成";
                        PaintSources(run);
                    }
                }
            }
        }
        private static void RefreshSourceCard(SourceCandidate row){
            var s=row.Detail.seller;
            var data=s.CompanyPublicInfo;
            string details=row.Item.title+"\n"+row.Link+"\n"+row.Price+"  "+row.PriceHelp+"\n"+s.ResolveBasis;
            if(data!=null)details+="\n"+data.Name+"\n"+data.SocialInsurance.Display();
            row.Card=new FactoryCard(null,row.Link,s,details,row.Pending);
        }
    }
}
