(function (args) {
  const result = (function () {
  const clean = value => String(value || '').replace(/[\u200b-\u200d\ufeff]/g, '').replace(/\s+/g, ' ').trim();
  const folded = value => clean(value).toLowerCase().replace(/[\s·_-]/g, '');
  const visible = el => el && el.getClientRects().length && getComputedStyle(el).visibility !== 'hidden';
  const text = el => clean(el && el.innerText);
  const numeric = raw => /^(?:0|[1-9]\d{0,8})(?:\.\d{1,2})?$/.test(raw) && Number(raw) > 0;
  function singlePrice(raw) {
    raw = clean(raw).replace(/(\d),(?=\d{3}(?:\D|$))/g, '$1').replace(/(\d)\s+\.\s*(\d)/g,'$1.$2');
    if(/运费|邮费|优惠券|券后|新人价|会员价|预估|起订|(?:美元|港币|日元|USD|HKD|JPY)/i.test(raw)) return '';
    if (/起批|[¥￥]?\d[\d.]*\s*[-~～至]\s*[¥￥]?\s*\d|划线价|原价|定金|每期|满\s*\d+\s*减/.test(raw)) return '';
    const amounts = [...raw.matchAll(/[¥￥]\s*(\d+(?:\.\d{1,2})?)(?![\d.])/g)].map(match => match[1]);
    if (new Set(amounts).size === 1 && numeric(amounts[0])) return amounts[0];
    return numeric(raw) ? raw : '';
  }
  const body = text(document.body);
  const fail = (why) => ({status:why});
  if(args.store===2&&location.pathname==='/psnl_verification.html')return fail('需平台验证');
  if (location.protocol === 'chrome-error:' || location.hostname === 'chromewebdata' ||
      /ERR_(?:CONNECTION|PROXY|TUNNEL|NAME|TIMED_OUT|CERT_)/.test(body)) return fail('平台连接失败');
  if (location.hostname === 'pass.1688.com' || /\/(?:punish|risk_handler|_____tmd_____)(?:[\/._-]|$)/i.test(location.pathname)) return fail('需平台验证');
  if (/\/login(?:[./?]|$)|\/signin(?:[./?]|$)/i.test(location.href) || /^(login|passport|plogin)\./.test(location.hostname)) return fail('待登录');
  if (/访问验证|安全验证|滑动验证|验证码拦截/.test(document.title)) return fail('需平台验证');
  // The sold-out page may still contain fully priced cards for other goods.
  if(args.store===2&&args.detail&&/^[\s\uE000-\uF8FF]*商品已售罄\s*[,，]\s*推荐以下相似商品(?:\s|$)/.test(body))
    return fail('商品已售罄');
  if(args.store===2&&args.detail&&/(?:前往\s*APP\s*查看价格|打开\s*APP\s*看价格)/i.test(body)){
    const mainPrices=[...document.querySelectorAll('.SkePSPI2,[data-product-price],[data-sku-price],[itemprop="price"]')];
    if(!mainPrices.some(e=>visible(e)&&!e.closest('aside,a[href],nav,[data-recommendations],[class*="recommend" i]')&&/[¥￥]\s*\d/.test(text(e))))
      return fail('网页提示到 App 查看价格');
  }
  const titleJunk = /计算器|最小单价|切换企业版|网站导航|购物车|我的订单|京东商品详情|网页版商品详情|1688搜索|批发货源|源头工厂|厂家直销|点我反馈|请拖动|安全验证/;
  const titleOk = raw => {
    const x = clean(raw);
    if (!x || x.length < 4 || titleJunk.test(x)) return '';
    if (/有限公司|专营店|旗舰店|商行/.test(x) && !/订书机|订书器|鼠标|键盘|笔记本|文具|装订/.test(x)) return '';
    return x;
  };
  const jsonLdName = () => {
    for (const s of document.querySelectorAll('script[type="application/ld+json"]')) {
      try {
        const data = JSON.parse(s.textContent || 'null');
        const list = Array.isArray(data) ? data : [data];
        for (const row of list) {
          const n = titleOk(row && (row.name || (row['@type'] === 'Product' && row.alternateName)));
          if (n) return n;
          if (row && Array.isArray(row['@graph'])) {
            for (const g of row['@graph']) { const n2 = titleOk(g && g.name); if (n2) return n2; }
          }
        }
      } catch (_) {}
    }
    return '';
  };
  const jdProduct=args.store===0&&args.detail?document.querySelector('.product-intro .itemInfo-wrap,#itemInfo,.itemInfo-wrap'):null;
  const skuName=jdProduct?.querySelector('.sku-name-seo,.sku-name') || (args.store===0&&args.detail?document.querySelector('.sku-name-seo,.sku-name'):null);
  const jdTitle=skuName&&titleOk(skuName.innerText.split(/\n/).map(clean).filter(t=>t&&t!=='收藏').join(' '));
  const shopTitle=args.detail&&(args.store===2?[...document.querySelectorAll('h1,[itemprop="name"],.Vrv3bF_E .enable-select')].find(visible):
    args.store===3?document.querySelector('.module-od-title .title-content h1,.module-od-title .title-content,.title-text,.mod-detail-title h1'):
    args.store===1?document.querySelector('[class*="mainTitle--"]'):null);
  const title = titleOk(jdTitle) || titleOk(shopTitle?.innerText) || jsonLdName() ||
    titleOk(document.querySelector('[itemprop="name"]')?.getAttribute('content') || document.querySelector('[itemprop="name"]')?.innerText) ||
    titleOk(document.querySelector('meta[property="og:title"]')?.content) ||
    titleOk(document.querySelector('h1')?.innerText) ||
    titleOk(document.title) || '';
  function photo(raw) {
    if (Array.isArray(raw)) raw = raw[0];
    if (raw && typeof raw === 'object') raw = raw.url || raw.contentUrl;
    if (!raw || typeof raw !== 'string' || /(?:qrcode|qr-code|sprite|avatar|placeholder|\/logo[_.-])/i.test(raw)) return '';
    try { const u = new URL(raw,location.href); return u.protocol === 'https:' ? u.href : ''; } catch (_) { return ''; }
  }
  const imgUrl = el => photo(el && (el.currentSrc || el.getAttribute('data-src') || el.src));
  const offer1688=args.store===3&&/^(?:detail|m)\.1688\.com$/i.test(location.hostname)&&/^\/offer\/\d+\.html$/i.test(location.pathname);
  const nonShopLabel=/^(?:(?:查看|公示|店铺|商家|企业|公司|工商|经营|卖家)(?:的)?){0,3}(?:资质(?:信息|公示)?|营业执照(?:信息|公示)?|商家信息|店铺信息|主体信息|工商(?:注册)?信息|企业(?:档案|信息|简介)|证照(?:信息|公示)|经营资质|商家档案|企业信用信息)$/;
  const businessLabel='(?:企业名称|公司名称|营业执照名称|营业执照登记名称|经营主体名称|经营主体|登记名称|注册名称|市场主体名称|商家主体名称|经营者名称|商户名称)';
  const sellerExcluded='aside,nav,footer,[hidden],[aria-hidden="true"],[data-recommendations],[class*="recommend" i],[data-product-card],[data-goods-card],[class*="goods-card" i],[class*="item-card" i],[class*="product-card" i]';
  const sellerShown=e=>visible(e)&&!e.closest(sellerExcluded)&&getComputedStyle(e).opacity!=='0';
  const controlLabel=e=>(text(e)||clean(e.getAttribute('aria-label')||e.title||(e.childElementCount===1?e.firstElementChild.alt:''))).replace(/[›»＞>\s]+$/,'');
  const shopLabel=/^(?:进店(?:铺)?(?:逛逛)?|(?:进入|查看|访问)店铺(?:首页)?|店铺首页|进入商家|进店看看)$/;
  const detailGate=()=>/访问异常提示|系统检测到当前访问存在异常|请完成安全验证|请拖动滑块/.test(body)?'被拦截':'';
  const shopNameOk=(s,max)=>s.length>=2&&s.length<=max&&!/[¥￥！？!?，。；;：:<>|…]/.test(s)&&
    !/^(?:店铺|进店|查看店铺|进入店铺|点击进入店铺|联系客服|查看资质|未取到|关注|收藏|客服|查看|联系商家)$/.test(s)&&
    !/企业会员|会员专享|新人专享|\d\s*元|领取优惠|满减|限时抢|更多优惠|一站式采购|好评率|本店已拼/.test(s)&&!shopLabel.test(s)&&!nonShopLabel.test(s);
  const platformDomain=[/(?:^|\.)(?:jd\.(?:com|hk|cn)|3\.cn|jingxi\.com)$/i,/(?:^|\.)(?:taobao\.(?:com|cn)|tmall\.(?:com|hk)|tb\.cn)$/i,
    /(?:^|\.)(?:yangkeduo\.com|pinduoduo\.(?:com|net))$/i,/(?:^|\.)1688\.(?:com|cn)$/i][args.store];
  const linked='a[href],button[data-href],[role="link"][data-href],[role="button"][data-href]';
  const within=(scope,sel)=>[...(scope.matches?.(sel)?[scope]:[]),...scope.querySelectorAll(sel)];
  const actionable=e=>sellerShown(e)&&!e.disabled&&(!e.form||e.type==='button');
  const tbGate=()=>{
    if(detailGate()||/系统检测到.{0,20}访问异常|当前访问异常|请(?:按住|向右)拖动滑块|滑动验证|验证后继续访问/.test(body))return '被拦截';
    const dialogs=[...document.querySelectorAll('dialog,[role="dialog"],[aria-modal="true"],iframe')].filter(sellerShown);
    const notice=dialogs.map(e=>text(e)+' '+(e.getAttribute('title')||'')+' '+(e.getAttribute('src')||'')).join(' ');
    if(/安全验证|滑动验证|访问验证|验证码|captcha|_____tmd_____/.test(notice))return '被拦截';
    if(/请先登录|登录后(?:查看|才能|方可)|扫码登录|密码登录/.test(body.slice(0,300)+' '+notice)||/请(?:先)?登录/.test(notice)||
      dialogs.some(e=>e.matches('iframe')&&/^(?:https:)?\/\/(?:login|passport)\./i.test(e.getAttribute('src')||'')))return '需登录';
    return '';
  };
  const one=list=>list.length===1?list[0]:'';
  function pageLink(e){
    if(!e||!e.matches(linked))return '';
    const raw=e.getAttribute('href')||e.getAttribute('data-href');
    if(!raw)return '';
    try{
      const u=new URL(raw,location.href);
      return u.protocol==='https:'&&!u.username&&!u.password&&!u.port&&platformDomain.test(u.hostname)&&u.href.split('#')[0]!==location.href.split('#')[0]?u.href:'';
    }catch(_){return '';}
  }
  function shopPageLink(e){
    const link=pageLink(e);if(!link)return '';
    const u=new URL(link);
    return /^(?:shop|mall)(?:[.-]|\d)/i.test(u.hostname)||(args.store===3&&/\.1688\.(?:com|cn)$/i.test(u.hostname)&&/^\/(?:page\/)?(?:index|company_profile)(?:[.\/]|$)/i.test(u.pathname))||
      /\/(?:mall(?:_page|_info)?|shop(?:_home|_index)?|shopPage|store|vender)(?:[.\/]|$)/i.test(u.pathname)?link:'';
  }
  function registeredName(scope) {
    const candidates=new Set();
    const add=s=>{s=clean(s);if(s.length>=2&&s.length<=100&&!/[<>|*…:：]|^(?:未取到|未公示|暂无|查看|请登录|点击查看|--|统一社会信用代码|经营范围|法定代表人|登记机关)$/.test(s))candidates.add(s);};
    const label=new RegExp('^'+businessLabel+'\\s*[:：]\\s*([^\\r\\n]+)$');
    const bare=new RegExp('^'+businessLabel+'\\s*[:：]?$');
    for(const e of scope.querySelectorAll('dt,th,td,label,span,div,p,li,[data-registered-company],[data-license-company-name]')){
      if(!sellerShown(e))continue;
      if(e.matches('[data-registered-company],[data-license-company-name]'))add(text(e).replace(new RegExp('^'+businessLabel+'\\s*[:：]\\s*'),''));
      else {
        if(!e.querySelector(sellerExcluded)){
          const m=(e.innerText||'').trim().match(label);if(m)add(m[1]);
        }
        if(bare.test(text(e))&&sellerShown(e.nextElementSibling))add(text(e.nextElementSibling));
      }
    }
    return candidates.size===1?[...candidates][0]:'';
  }
  function detailSeller() {
    const [containers,names] = [
      ['.shop-plugin,#shopInfo,.seller-infor,.J-hove-wrap,.pop-shop,.shopinfo,.shop-header,.shop-detail,[class*="shopInfo" i],[class*="shop-header" i]', '.shop-plugin .top-name,.shopName,.shop-name,.mt .name a,.seller-name,[class*="shop-name" i]'],
      ['#shop-info,.tb-shop-info,.shop-header,[class*="shopHeader" i],[class*="shopInfo" i],[class*="sellerInfo" i],[class*="shopCard" i],[class*="shopEntrance" i]', '.tb-shop-name,.shop-name,[class*="shopName" i],[class*="sellerName" i],[class*="shopTitle" i]'],
      ['.goods-container-v2 .IJa5396j,[data-mall-info],[data-mall-card],[data-store-info],.mall-info,.goods-mall,.mall-header,[class*="mallInfo" i],[class*="mallHeader" i],[class*="mallEntrance" i],[class*="mall-card" i],[class*="mall-section" i]', '.IJa5396j .VpqUiHdC,[data-mall-name],[data-store-name],.mall-name,.shop-name,[class*="mallName" i],[class*="shopName" i],[class*="mall-title" i]'],
      ['.od-shop-navigation,.module-od-seller,.mod-detail-supplier,.od-company-info,.supplier-info,.shop-header,.company-header,.company-info,[class*="sellerInfo" i],[class*="supplierInfo" i],[class*="companyHeader" i]', '.shop-company-name,.shop-name,.supplier-name,.company-name a[href],.companyName a[href],[class*="shopName" i]']
    ][args.store];
    const precise=['.shop-plugin .top-name','[class^="shopName--"],[class*=" shopName--"]','.IJa5396j .VpqUiHdC','.od-shop-navigation .shop-company-name'][args.store];
    const values=(scope,sel,prefix,max=100)=>[...new Set(within(scope,sel).filter(sellerShown)
      .map(e=>text(e).replace(prefix,'')).filter(v=>v&&v.length<=max&&!/^(?:店铺|进店|查看店铺|进入店铺|点击进入店铺|联系客服|查看资质|未取到)$/.test(v)))];
    const roots=[...document.querySelectorAll('[data-product-seller],[data-shop-header],[data-seller-header],'+containers)].filter(sellerShown);
    // A visible named shop link can anchor a mobile layout without a known wrapper.
    for(const a of document.querySelectorAll(linked)){
      if(!sellerShown(a)||roots.some(root=>root.contains(a))||!shopPageLink(a)||!shopNameOk(controlLabel(a),48))continue;
      const section=a.closest('header,[data-shop-header],[data-seller-header]')||a.parentElement;
      if(section&&sellerShown(section)&&!section.matches('html,body,main,article')&&!section.querySelector('h1,[itemprop="price"]'))roots.push(section);
    }
    const sellers=new Map(), preferred=new Set();
    for(const scope of [...new Set(roots)].filter(e=>!roots.some(other=>other!==e&&other.contains(e)))){
      const specific=values(scope,precise,/^$/).filter(v=>shopNameOk(v,80));
      const named=specific.length?specific:values(scope,'[data-shop-name],'+names,/^店铺名(?:称)?\s*[:：]\s*/).filter(v=>shopNameOk(v,80));
      const links=within(scope,linked).filter(e=>actionable(e)&&!nonShopLabel.test(controlLabel(e))&&
        (shopLabel.test(controlLabel(e))||e.matches('.od-shop-navigation .shop-company-name')?pageLink(e):shopPageLink(e)));
      const aliases=[...new Set(links.map(controlLabel).filter(v=>shopNameOk(v,48)))];
      const shopName=one(named.length?named:aliases);
      const entered=links.filter(e=>shopLabel.test(controlLabel(e)));
      const shopLinks=[...new Set((entered.length?entered:links.filter(e=>controlLabel(e)===shopName)).map(pageLink))];
      if(args.store===0&&!shopLinks.length&&shopName){
        const ids=attr=>[...new Set(within(scope,'['+attr+']').map(e=>e.getAttribute(attr)).filter(v=>/^[1-9]\d{0,19}$/.test(v)))];
        const shopIds=ids('data-shop-id').concat(ids('data-shopid'));
        const vendorIds=ids('data-vender-id').concat(ids('data-venderid'));
        const id=one([...new Set(shopIds.length?shopIds:vendorIds)]);
        if(id)shopLinks.push('https://mall.jd.com/index-'+id+'.html');
      }
      const registered=offer1688?registeredName(scope):'';
      const factoryName=/^[\u3400-\u9fffA-Za-z0-9（）()·]{3,48}(?:制品厂|加工厂|制造厂|文具厂|工艺厂|电子厂|五金厂|服装厂|器材厂|塑料厂|机械厂|电器厂)(?:[（(]个体工商户[)）])?$/.test(shopName);
      const supplierCaption=offer1688&&(/(?:有限责任公司|股份有限公司|集团有限公司|有限公司)$/.test(shopName)||factoryName)?shopName:'';
      const seller={
        ShopName:shopName,
        ShopLink:one(shopLinks),
        ShopKind:one(values(scope,'[data-shop-kind],.shop-type,.shop-kind,[class*="shopType--"]',/^店铺类型\s*[:：]\s*/,30)),
        ShopBadges:values(scope,'[data-shop-badge],.shop-badge,.seller-badge,[class*="shopBadge--"]',/^认证标识\s*[:：]\s*/,30).filter(v=>!v.includes('|')).slice(0,8).join('|'),
        SourceHint:one(values(scope,'[data-source-hint],.source-hint,.business-model',/^$/,70))
      };
      if(named.length>1||!named.length&&aliases.length>1||!seller.ShopName&&!seller.ShopLink&&!registered&&!supplierCaption)continue;
      seller.DetailGate=args.store===1?tbGate():detailGate();
      if(registered||supplierCaption){
        seller.PlatformCompany=registered||supplierCaption;
        const codes=new Set();
        for(const el of scope.querySelectorAll('dt,th,td,label,span,p,li,div')){
          if(!sellerShown(el)||el.querySelector(sellerExcluded))continue;
          const field=text(el);
          const m=/^统一社会信用代码\s*[:：]?\s*([A-Z0-9]{18})$/.exec(field);
          if(m)codes.add(m[1]);
          if(/^统一社会信用代码\s*[:：]?$/.test(field)&&el.nextElementSibling&&sellerShown(el.nextElementSibling)){
            const code=text(el.nextElementSibling);if(/^[A-Z0-9]{18}$/.test(code))codes.add(code);
          }
        }
        if(codes.size===1)seller.PlatformCreditCode=[...codes][0];
        seller.ResolveBasis=registered?'1688商品详情店铺处可见登记主体字段':'1688商品详情可见供应商全称（未单独核验执照）';
      }
      const key=JSON.stringify(seller);
      sellers.set(key,seller);
      if(specific.length===1)preferred.add(key);
    }
    // Never merge data from distinct seller blocks or infer attributes from a product title or shop name.
    const selected=preferred.size?[...preferred]:[...sellers.keys()];
    return sellers.get(one(selected))||null;
  }
  if(args.sellerOnly){
    const seller=detailSeller();
    let status=args.store===1?tbGate():detailGate();
    if(args.store===2&&!seller&&!status){
      if(/(?:请先登录|登录后查看(?:店铺|商品))/.test(body.slice(0,300)))status='待登录';
      else if(/(?:前往|打开|下载)\s*(?:拼多多\s*)?APP\s*(?:查看|进入|逛)(?:商家|店铺|商品)|(?:前往|打开)\s*(?:拼多多\s*)?APP\s*(?:查看|看)价格/i.test(body))status='平台不提供';
      else if(/(?:店铺名称|店铺名|商家名称)\s*[：:]\s*\S/.test(body))status='选择器未命中';
    }
    return {seller,status};
  }
  const tbStatus=args.store===1?tbGate():'';
  if(tbStatus)return {status:tbStatus==='需登录'?'待登录':'需平台验证',url:location.href,seller:args.detail?detailSeller():null};
  if(detailGate())return {status:'需平台验证',url:location.href,seller:args.detail?detailSeller():null};
  if (args.detail) {
    const hero = document.querySelector('[itemprop="image"],#spec-img,[class*="mainPic"] img,[class*="mainImage"] img');
    // The 1688 SKU price branch returns before JSON-LD parsing. Read the
    // current offer's gallery here, excluding shop logos and recommendation cards.
    const gallery=offer1688?document.querySelectorAll('.module-od-picture-gallery .od-gallery-preview .od-gallery-list'):[];
    const cover=gallery.length===1?imgUrl(gallery[0].querySelector('li img.preview-img')):'';
    let selected = {title,url:location.href,image:cover || photo(document.querySelector('meta[property="og:image"]')?.content) || imgUrl(hero),seller:detailSeller()};
    if(offer1688&&args.shortlist&&/商品已售罄|该商品已下架|商品已失效|该商品不存在|商品已删除|此商品已下架/.test(body.slice(0,900)))
      return {...selected,status:'商品不可售'};
    if(args.store===1){
      const options=[...document.querySelectorAll('[class*="valueItem--"]')].filter(visible);
      const groups=new Set(options.map(o=>o.parentElement));
      const choices=options.filter(o=>/isSelected--/.test(o.className)||o.getAttribute('aria-selected')==='true');
      if(groups.size && (choices.length!==groups.size||new Set(choices.map(o=>o.parentElement)).size!==groups.size))
        return {...selected,status:'已选商品 · 详情规格待核'};
      selected.variant=choices.map(text).join(' ');
    }
    if(args.store===3&&document.querySelector('.od-price-container')){
      const box=document.querySelector('.od-price-container');
      const minima=[...text(box).matchAll(/(\d+)\s*(?:个|件|套|只|支|盒|瓶)?\s*(?:起批|起订)/g)].map(m=>Number(m[1]));
      const rows=[...document.querySelectorAll('.expand-view-list .expand-view-item')].filter(r=>visible(r)&&
        (!args.shortlist||!r.closest('aside,footer,[class*="recommend" i],[class*="related-offer" i]')));
      // A comparison of suppliers may show visible SKU price ranges before
      // a specification has been chosen. Never promote such a range to amount.
      if(args.shortlist&&(!offer1688||!visible(box)||box.closest('aside,footer,[class*="recommend" i]')))
        return {...selected,status:'请核对规格价'};
      if(args.shortlist&&offer1688){
        const s=text(box).replace(/(\d)\s*\.\s*(\d)/g,'$1.$2');
        const moq=s.match(/(\d{1,7}\s*(?:件|个|套|只|支|盒|瓶|包|台|双|米|斤|千克|公斤|箱|本|把|条|对|pcs)?)\s*(?:起批|起订)/i);
        const minimum=moq?moq[1].replace(/\s/g,''):'';
        const values=[], active=rows.filter(r=>!/已售罄|缺货|无货|库存\s*0(?!\d)/.test(text(r)));
        if(rows.length&&!active.length)return {...selected,status:'商品不可售'};
        for(const row of active){
          const fields=[...row.querySelectorAll('.item-price-stock')].filter(e=>visible(e)&&/^[¥￥]/.test(text(e)));
          const amount=fields.length===1&&singlePrice(text(fields[0]));
          if(amount)values.push(Number(amount));
        }
        if(values.length&&values.length===active.length&&!/阶梯价|混批价|预售价|定金/.test(s)){
          selected.hint={low:String(Math.min(...values)),high:String(Math.max(...values)),kind:'可见规格',minimum};
        }else if(!rows.length&&!/运费|定金|预付|划线价|原价|满\s*\d+\s*减/.test(s)){
          const m=[...s.matchAll(/[¥￥]\s*(\d+(?:\.\d{1,2})?)(?![\d.,])(?:\s*[-~～至]\s*[¥￥]?\s*(\d+(?:\.\d{1,2})?)(?![\d.,]))?/g)];
          if(m.length===1&&numeric(m[0][1])&&(!m[0][2]||numeric(m[0][2])&&+m[0][2]>=+m[0][1])){
            const kind=/新人|新客/.test(s)?'详情新人价':/券后|会员|活动|首单|到手/.test(s)?'详情活动价':/元?\s*起(?!批|订)/.test(s)?'详情起价':'详情标价';
            selected.hint={low:m[0][1],high:m[0][2]||'',kind,minimum};
          }
          return {...selected,status:'请核对规格价'};
        }
      }
      const wanted=folded(args.terms+' '+(args.spec||''));
      const matches=rows.filter(row=>{const label=folded(text(row.firstElementChild));return label&&wanted.includes(label);});
      if(rows.length){
        if(minima.length!==1||minima[0]>(args.quantity||1)||matches.length!==1||/阶梯价|混批价/.test(text(box)))return {...selected,status:'请核对规格价'};
        const row=matches[0], field=[...row.querySelectorAll('.item-price-stock')].filter(e=>(!args.shortlist||visible(e))&&/^[¥￥]/.test(text(e)));
        if(args.shortlist&&/已售罄|缺货|无货|预售价|定金/.test(text(row)+' '+text(box)))return {...selected,status:'请核对规格价'};
        const stock=text(row).match(/库存\s*(\d+)/);
        const price=field.length===1&&singlePrice(text(field[0]));
        if(price&&(!stock||Number(stock[1])>=(args.quantity||1)))return {...selected,status:'详情参考',amount:price,variant:text(row.firstElementChild)};
        return {...selected,status:'请核对规格价'};
      }
    }
    // Never borrow a recommended offer or an aggregate schema price for the supplier table.
    if(args.shortlist&&args.store===3)return {...selected,status:'请核对规格价'};
    const tags = [...document.querySelectorAll('script[type="application/ld+json"]')];
    const products=[];
    for (const tag of tags) {
      try {
        const raw = JSON.parse(tag.textContent);
        const objects = Array.isArray(raw) ? raw : raw['@graph'] || [raw];
        for (const item of objects) {
          if (![].concat(item['@type'] || []).includes('Product')) continue;
          products.push(item);
        }
      } catch (_) { /* Retailers can include unrelated or invalid JSON-LD. */ }
    }
    const identity = raw => { try { const u=new URL(raw,location.href); return [u.hostname,u.pathname,...['id','goods_id','skuId','sku_id','specId','spec_id'].map(k=>u.searchParams.get(k)||'')].join('|'); } catch (_) {return '';} };
    const here=identity(location.href);
    const using=products.filter(item=>[item.url,item['@id'],item.offers?.url].some(url=>typeof url==='string' && !url.includes('#') && identity(url)===here));
    const heading=clean(document.querySelector('h1')?.innerText || document.querySelector('meta[property="og:title"]')?.content);
    const unnamed=products.length===1 && !products[0].url && !products[0]['@id'] && !products[0].offers?.url;
    const item=using.length===1?using[0]:unnamed && heading && folded(products[0].name)===folded(heading)?products[0]:null;
    const skuOptionSel='[role="option"],[role="radio"],[data-sku-option],[data-sku-id],button[aria-pressed],[role="button"][aria-pressed],button[aria-selected],input[type="radio"]';
    const groupSelector='[data-sku-options],[data-sku-group],[role="listbox"],[role="radiogroup"],[class*="sku-list" i],[class*="specRow" i]';
    const groups=new Map();
    if(args.store===2)for(const option of document.querySelectorAll(skuOptionSel)){
      const parent=option.parentElement;
      const group=parent?.closest(groupSelector)||parent?.closest('[class*="sku" i]');
      if(!group||!visible(option))continue;
      if(!groups.has(group))groups.set(group,[]);
      groups.get(group).push(option);
    }
    const pddOptions=[...groups.values()];
    const picked=e=>e.matches('[aria-selected="true"],[aria-checked="true"],[data-selected="true"],[aria-pressed="true"],:checked');
    const markerName=e=>clean(text(e)||e?.getAttribute('aria-label')).replace(/^已选(?:择)?\s*[:：]?\s*/,'');
    const marker=args.store===2&&[...document.querySelectorAll('[data-selected-sku],.sku-selected,[class*="selectedSku"]')].find(e=>visible(e)&&markerName(e));
    const chooser='button,[role="button"],[data-sku-selector]';
    const triggers=args.store!==2||pddOptions.length?[]:[...new Set([...document.querySelectorAll(chooser+',span,div')]
      .filter(e=>(e.childElementCount===0||e.matches(chooser))&&!e.disabled&&!e.closest('a[href],form')&&
        /^(?:请?选择(?:商品)?(?:规格|款式|颜色分类|颜色))$/.test(clean(e.getAttribute('aria-label')||e.textContent))&&visible(e))
      .map(e=>e.closest(chooser)||e))];
    const colorKey=v=>folded(v).replace(/([黑白红蓝绿粉银金灰紫])色?([黑白红蓝绿粉银金灰紫])色?边/g,'$1色$2边');
    const want=colorKey(args.color);
    const colours=raw=>(colorKey(raw).match(/[黑白红蓝绿粉银金灰紫]色[黑白红蓝绿粉银金灰紫]边|[黑白红蓝绿粉银金灰紫]色?边|[黑白红蓝绿粉银金灰紫]色/g)||[]).map(k=>k.replace(/色边$/,'边'));
    const colourHit=raw=>{
      const keys=colours(raw);
      return keys.length>0&&keys.every(k=>k===want||(want.endsWith('边')&&k===want.slice(-2)))&&!/随机|多色可选/.test(raw);
    };
    function mainImageColour(){
      if(!shopTitle)return '';
      const region=shopTitle.closest('[itemtype$="/Product"],[data-goods-detail],article,main,[role="main"]')||shopTitle.parentElement;
      if(!region)return '';
      const unrelated='aside,nav,footer,a[href],[data-recommendations],[class*="recommend" i],[aria-hidden="true"]';
      const productScope='[itemtype$="/Product"],[data-goods-detail],article';
      const owner=shopTitle.closest(productScope);
      const owned=e=>visible(e)&&!e.closest(unrelated)&&e.closest(productScope)===owner;
      const marked=[...region.querySelectorAll('img[itemprop="image"],img#spec-img,[class*="mainPic"] img,[class*="mainImage"] img')].filter(owned);
      let images=marked.length?marked:[shopTitle.previousElementSibling,shopTitle.nextElementSibling].filter(e=>e?.matches('img')&&owned(e));
      if(!images.length)images=[...region.querySelectorAll('[data-product-gallery] img,[itemprop="image"] img,[class*="productGallery" i] img')].filter(owned);
      return images.map(e=>clean(e.alt||e.getAttribute('aria-label'))).join(' ');
    }
    if(item) {
      selected.title=clean(item.name||title); selected.image=cover||photo(item.image)||selected.image;
      const field = v => typeof v === 'string' || typeof v === 'number' ? clean(v) : clean(v?.name);
      const codes=[item.gtin,item.gtin8,item.gtin12,item.gtin13,item.gtin14].filter(x=>typeof x==='string'&&/^\d{8,14}$/.test(x));
      const unique=new Set(codes.map(x=>x.padStart(14,'0')));
      selected.identity={gtin:unique.size===1?codes[0]:'',brand:field(item.brand),model:field(item.mpn)||field(item.model),
        color:field(item.color),size:field(item.size)};
      const offer=item.offers;
      if(offer && !Array.isArray(offer) && offer.priceCurrency && offer.priceCurrency!=='CNY')return {...selected,status:'非人民币报价'};
      if(offer && !Array.isArray(offer) && Number(offer.eligibleQuantity?.minValue||offer.priceSpecification?.eligibleQuantity?.minValue)>1)
        return {...selected,status:'有最低采购量，待核应付'};
      const variantId=new URL(location.href).searchParams.get('sku_id')||new URL(location.href).searchParams.get('skuId');
      const pddSingle=args.store!==2||(!pddOptions.length&&!triggers.length&&!marker&&!item.hasVariant&&offer?.priceCurrency==='CNY'&&
        (!variantId||String(offer?.sku||item.sku||'')===variantId)&&(!item.isVariantOf||!!variantId));
      if(pddSingle&&offer && !Array.isArray(offer) && offer['@type']!=='AggregateOffer' && (!offer.priceCurrency||offer.priceCurrency==='CNY')) {
        const value=singlePrice(String(offer.price||''));
        if(value){
          if(args.store===2&&args.probeSku&&args.color&&!selected.identity.color&&
             !/[黑白红蓝绿粉银金灰紫]色|[黑白红蓝绿粉银金灰紫]边/.test(selected.title+' '+title)){
            const hint=mainImageColour();
            if(colourHit(hint))return {...selected,variant:args.color,status:'详情参考',amount:value,skuProof:'title:'+want};
            if(colours(hint).length)return {...selected,status:'详情未能确认同款规格或读到单价'};
            return {...selected,status:'详情单价（配色待核）',amount:value,skuProof:'title:single'};
          }
          return {...selected,status:'详情参考',amount:value,skuProof:args.store===2?'offer:'+String(offer.sku||item.sku||selected.identity.gtin||'single'):''};
        }
      }
    }
    if(args.store===2){
      if(args.probeSku&&args.color){
        const once=(e)=>{if(e.dataset.twinSpecChecked)return false;e.dataset.twinSpecChecked='1';e.click();return true;};
        if(triggers.length===1&&!/购买|下单|支付|参团|开团/.test(text(triggers[0]))&&once(triggers[0]))return {...selected,status:'正在读取商品规格'};
        for(const group of pddOptions){
          const options=group.filter(e=>!e.disabled&&e.getAttribute('aria-disabled')!=='true'&&!e.closest('a[href],form')&&
            colourHit(text(e)||e.getAttribute('aria-label')||''));
          if(options.length===1&&!picked(options[0])&&once(options[0]))
            return {...selected,status:'正在读取商品规格'};
        }
      }
      const selectedOptions=pddOptions.map(group=>group.filter(e=>picked(e)&&!e.disabled&&e.getAttribute('aria-disabled')!=='true'));
      const anySelected=selectedOptions.some(options=>options.length>0);
      const colourChip=e=>colours(text(e)||e.getAttribute('aria-label')||'').length>0;
      const colourChips=pddOptions.flatMap(group=>group.filter(colourChip));
      const matchingChips=colourChips.filter(e=>colourHit(text(e)||e.getAttribute('aria-label')||''));
      const matchingEnabled=matchingChips.filter(e=>!e.disabled&&e.getAttribute('aria-disabled')!=='true'&&!e.closest('a[href],form'));
      if(args.probeSku&&want&&matchingChips.length&&!matchingEnabled.length&&!anySelected)
        return {...selected,status:'详情未能确认同款规格或读到单价'};
      // Unselected chips: do not treat empty selection as "multiple specs".
      if(anySelected&&selectedOptions.some(options=>options.length!==1))return {...selected,status:'详情未能确认同款规格或读到单价'};
      const choices=anySelected?selectedOptions.map(options=>options[0]):[];
      const optionName=e=>text(e)||clean(e.getAttribute('aria-label'));
      selected.variant=clean(choices.map(optionName).join(' ')||markerName(marker));
      if(selected.variant){
        const boxes=[...new Set(choices.concat(marker||[]).concat([...document.querySelectorAll('[data-sku-price]')]))]
          .filter(visible);
        const amounts=new Set();
        for(const box of boxes){
          const content=text(box);if(!/[¥￥]/.test(content))continue;
          if(/(?:券后|新人|限时|拼单|拼团|起售|预估|[¥￥]\s*[\d.]+\s*起)/.test(content))return {...selected,status:'规格价格有活动条件'};
          const v=singlePrice(content);if(!v)return {...selected,status:'请核对规格价'};amounts.add(v);
        }
        const key=choices.map(e=>e.getAttribute('data-sku-id')||optionName(e)).sort().join('|')||selected.variant;
        if(amounts.size===1)return {...selected,status:'详情参考',amount:[...amounts][0],skuProof:'option:'+folded(key)};
      }
      const titleBlob=[text(shopTitle),title,heading,clean(document.title),clean(document.querySelector('meta[property="og:title"]')?.content)].filter(Boolean).join(' ');
      const offerObj=item&&item.offers&&!Array.isArray(item.offers)?item.offers:null;
      // Colour chips that are present but not the wanted trim must not be overridden by the page title.
      const noColourChoice=!anySelected&&!colourChips.length&&!triggers.length&&!marker;
      const titleHasColor=!!want&&colourHit(titleBlob);
      const imageHint=args.probeSku&&want&&noColourChoice?mainImageColour():'';
      if(colours(imageHint).length&&!colourHit(imageHint))return {...selected,status:'详情未能确认同款规格或读到单价'};
      if(args.probeSku&&want&&titleHasColor&&noColourChoice&&
         offerObj&&offerObj['@type']!=='AggregateOffer'&&(!offerObj.priceCurrency||offerObj.priceCurrency==='CNY')&&!item?.hasVariant&&!item?.isVariantOf&&
         !new URL(location.href).searchParams.has('sku_id')&&!new URL(location.href).searchParams.has('skuId')){
        const value=singlePrice(String(offerObj.price||''));
        if(value)return {...selected,variant:args.color,status:'详情参考',amount:value,skuProof:'title:'+want};
      }
      const noRequestedColour=!want&&!!shopTitle&&!pddOptions.length;
      if(args.probeSku&&(want||noRequestedColour)&&noColourChoice&&
         !(offerObj&&offerObj['@type']==='AggregateOffer')&&!item?.hasVariant&&!item?.isVariantOf&&
         (!want||titleHasColor||!colours(titleBlob).length)&& !/随机|多色可选|多款可选/.test(titleBlob)){
        const anchor=shopTitle||document.querySelector('h1,[itemprop="name"]')||document.body;
        const region=anchor.closest('[itemtype$="/Product"],[data-goods-detail],article,main,[role="main"]')||anchor.parentElement||document.body;
        const markers='[data-sku-price],[data-product-price],[itemprop="price"],.SkePSPI2';
        const unrelated='a[href],aside,nav,del,s,[data-recommendations],[class*="recommend" i],[class*="coupon" i]';
        let prices=[...region.querySelectorAll(markers)].filter(e=>visible(e)&&!e.closest(unrelated)&&/[¥￥]/.test(text(e)));
        if(!prices.length&&anchor.matches('.Vrv3bF_E .enable-select')&&!anchor.closest(unrelated)){
          // PDD renders the main price banner and the name in separate sibling panels.
          const product=anchor.closest('[itemtype$="/Product"],[data-goods-detail],article,main,[role="main"]')||document;
          const headings=[...product.querySelectorAll('.Vrv3bF_E .enable-select')].filter(e=>visible(e)&&!e.closest(unrelated));
          if(headings.length===1)prices=[...product.querySelectorAll('.SkePSPI2')].filter(e=>visible(e)&&!e.closest(unrelated)&&/[¥￥]/.test(text(e)));
        }
        if(!prices.length && shopTitle){
          for(const e of [shopTitle.previousElementSibling,shopTitle.nextElementSibling]){
            if(visible(e)&&e.matches('b,strong,em,span,div,p')&&!e.closest(unrelated)&&!e.querySelector(unrelated)&&
               /^[¥￥]\s*\d+(?:\.\d{1,2})?$/.test(text(e)))prices.push(e);
          }
        }
        // Without the colour in the title, only accept exactly one clear marked price in the product region.
        if(!titleHasColor&&prices.length!==1){
          return {...selected,status:'详情未能确认同款规格或读到单价'};
        }
        const amounts=new Set();
        for(const field of prices){
          const context=text(field.parentElement);
          const amount=singlePrice(text(field));
          if(!amount||!/[¥￥]/.test(text(field))||!singlePrice(context)||
             /券|新人|会员|限时|拼单|拼团|起售|到手|补贴|[¥￥]\s*[\d.]+\s*起/.test(context))
            return {...selected,status:'详情未能确认同款规格或读到单价'};
          amounts.add(amount);
        }
        if(amounts.size===1){
          if(titleHasColor||colourHit(imageHint))return {...selected,variant:args.color,status:'详情参考',amount:[...amounts][0],skuProof:'title:'+want};
          return {...selected,status:want?'详情单价（配色待核）':'详情单价',amount:[...amounts][0],skuProof:'title:single'};
        }
      }
      return {...selected,status:'详情未能确认同款规格或读到单价'};
    }
    const selectors = ['[itemprop="price"]','.summary-price .price','.tb-rmb-num','[class*="priceText"]','[class*="PriceText"]','[class*="salePrice"]','[class*="finalPrice"]'];
    const values = new Set();
    if(args.store===1&&shopTitle&&selected.variant){
      for(const unit of document.querySelectorAll('[class*="block2--"] [class*="unit--"]')){
        if(!visible(unit)||!/^￥|¥$/.test(text(unit)))continue;
        const box=unit.closest('[class*="block2--"]'), price=singlePrice(text(box));
        if(price)values.add(price);
      }
    }
    if(jdProduct){
      for(const box of jdProduct.querySelectorAll('.price-seo .price-box')){
        if(!visible(box))continue;
        const value=singlePrice(text(box));if(value)values.add(value);
      }
    }
    for (const el of document.querySelectorAll(selectors.join(','))) {
      if (!visible(el) || el.closest('del,s,aside,[class*="recommend"],[class*="original"],[class*="freight" i],[class*="shipping" i]')) continue;
      const value = singlePrice(text(el));
      if (value) values.add(value);
    }
    if (values.size === 1) return {...selected,status:'详情参考',amount:[...values][0]};
    return {...selected,status:'请核对规格价'};
  }
  const patterns = [
    /^https?:\/\/(?:item\.jd\.com\/(?:\d+|product\/[a-z0-9_-]+)\.html|item\.m\.jd\.com\/product\/\d+\.html)/i,
    /^https?:\/\/(?:item\.taobao\.com|detail\.tmall\.com)\/item\.htm/i,
    /^https?:\/\/mobile\.(?:yangkeduo|pinduoduo)\.com\/goods[^/]*[?]/i,
    /^https?:\/\/detail\.1688\.com\/offer\/\d+/i
  ];
  const candidates=[], found=new Set();
  for (const anchor of document.querySelectorAll('a[href]')) {
    if(found.has(anchor.href))continue;
    if (!patterns[args.store].test(anchor.href) || !visible(anchor)) continue;
    let box = anchor;
    for (let depth=0; box && depth<5; box=box.parentElement, depth++) {
      const links = [...box.querySelectorAll('a[href]')].filter(el => patterns[args.store].test(el.href));
      if (new Set(links.map(el => el.href.split('#')[0])).size > 1) break;
      const content = text(box);
      if (content.length > 600) break;
      if (/港币|港元|HK\$|HKD|US\$|USD|JPY|日元/i.test(content)) continue;
      const offerLabel=args.store===3&&(anchor.innerText||'').split(/\r?\n/).map(clean).find(t=>t.length>=6&&t.length<=160&&!/^[¥￥]|综合服务|验厂报告|回头率|采购咨询|^(?:首单|满\d|每\d)|有限公司$/.test(t));
      const label = clean(offerLabel || anchor.title || anchor.querySelector('[class*="title" i]')?.innerText ||
        anchor.querySelector('img')?.alt || (text(anchor)||content).split(/[¥￥]/)[0]);
      if(label.length<2)continue;
      // A card may list a delivery fee as a second price, or split the fractional digits into a span.
      const cardText=content.replace(/(\d)\s+\.\s*(\d)/g,'$1.$2');
      const goodsText=cardText.replace(/(?:运费|邮费)\s*[:：]?\s*[¥￥]?\s*\d+(?:\.\d+)?\s*元?/g,'');
      const conditional=/优惠后|券后|新人价|会员价|拼单价|预估|定金|[¥￥]\s*\d+(?:\.\d+)?\s*起|起批/.test(cardText);
      const price=conditional?'':singlePrice(goodsText);
      const ownImg=anchor.querySelector('img') || links.filter(l=>l.href===anchor.href).map(l=>l.querySelector('img')).find(Boolean);
      if (/[¥￥]/.test(content) || price || depth>=2) {
        const attr = names => {
          const vals=new Set([...box.querySelectorAll(names.split(' ').map(n=>'[itemprop="'+n+'"]').join(','))].map(el=>clean(el.content||el.innerText)).filter(Boolean));
          return vals.size===1?[...vals][0]:'';
        };
        const id={gtin:attr('gtin gtin8 gtin12 gtin13 gtin14'),brand:attr('brand'),model:attr('mpn')||attr('model'),size:attr('size'),color:attr('color')};
        const minimum=Number(cardText.match(/(\d+)\s*(?:件|个|只|盒|套|瓶)?\s*(?:起批|起订)/)?.[1]||cardText.match(/(?:起批量|起订量)\s*[:：]?\s*(\d+)/)?.[1]||0);
        candidates.push({status:'搜索参考',amount:price,minimum,title:label.slice(0,220),url:anchor.href,image:imgUrl(ownImg),identity:id});
        found.add(anchor.href);break;
      }
    }
    if(candidates.length>=70)break;
  }
  if(candidates.length)return {status:'搜索参考',candidates};
  if (!body || /加载中/.test(body) && body.length < 350) return fail('等待页面加载');
  return fail('待选择同款');
  })();
  if(!result)return result;
  const state=result.status;
  if(!args.sellerOnly&&!args.detail&&state!=='待登录'&&state!=='需平台验证')return result;
  const pageType=state==='待登录'||state==='需登录'?'登录':state==='需平台验证'||state==='被拦截'?'验证':'详情';
  const gateHeading=[...document.querySelectorAll('h1,h2,[role="heading"]')].map(e=>e.innerText)
    .find(t=>/^(?:访问异常提示|访问受限|系统检测到当前访问存在异常|安全验证|请完成安全验证|请拖动滑块|请先登录|登录后查看)/.test((t||'').trim()));
  const evidence=pageType==='登录'||pageType==='验证'?(gateHeading||document.title):
    (document.querySelector('main,[role="main"]')||document.body)?.innerText;
  return {...result,pageType,excerpt:String(evidence||'').replace(/\s+/g,' ').trim().slice(0,300)};
})
