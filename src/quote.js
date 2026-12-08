(function (args) {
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
  if (location.hostname === 'pass.1688.com' || /\/punish|\/_____tmd_____\//.test(location.pathname)) return fail('需平台验证');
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
  const jdProduct=args.store===0&&args.detail?document.querySelector('.product-intro .itemInfo-wrap'):null;
  const skuName=jdProduct?.querySelector('.sku-name,.sku-name-seo') || (args.store===0&&args.detail?document.querySelector('.sku-name-seo'):null);
  const jdTitle=skuName&&clean(skuName.innerText.split(/\n/).map(clean).filter(t=>t&&t!=='收藏').join(' '));
  const shopTitle=args.detail&&(args.store===2?[...document.querySelectorAll('h1,[itemprop="name"],.Vrv3bF_E .enable-select')].find(visible):
    args.store===3?document.querySelector('.module-od-title .title-content h1,.module-od-title .title-content'):
    args.store===1?document.querySelector('[class*="mainTitle--"]'):null);
  const title = clean(jdTitle||shopTitle?.innerText||document.querySelector('h1')?.innerText || document.querySelector('meta[property="og:title"]')?.content || document.title);
  function photo(raw) {
    if (Array.isArray(raw)) raw = raw[0];
    if (raw && typeof raw === 'object') raw = raw.url || raw.contentUrl;
    if (!raw || typeof raw !== 'string' || /(?:qrcode|qr-code|sprite|avatar|placeholder|\/logo[_.-])/i.test(raw)) return '';
    try { const u = new URL(raw,location.href); return u.protocol === 'https:' ? u.href : ''; } catch (_) { return ''; }
  }
  const imgUrl = el => photo(el && (el.currentSrc || el.getAttribute('data-src') || el.src));
  if (args.detail) {
    const hero = document.querySelector('[itemprop="image"],#spec-img,[class*="mainPic"] img,[class*="mainImage"] img');
    let selected = {title,url:location.href,image:photo(document.querySelector('meta[property="og:image"]')?.content) || imgUrl(hero)};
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
      const rows=[...document.querySelectorAll('.expand-view-list .expand-view-item')].filter(visible);
      const wanted=folded(args.terms+' '+(args.spec||''));
      const matches=rows.filter(row=>{const label=folded(text(row.firstElementChild));return label&&wanted.includes(label);});
      if(rows.length){
        if(minima.length!==1||minima[0]>(args.quantity||1)||matches.length!==1||/阶梯价|混批价/.test(text(box)))return {...selected,status:'请核对规格价'};
        const row=matches[0], field=[...row.querySelectorAll('.item-price-stock')].filter(e=>/^[¥￥]/.test(text(e)));
        const stock=text(row).match(/库存\s*(\d+)/);
        const price=field.length===1&&singlePrice(text(field[0]));
        if(price&&(!stock||Number(stock[1])>=(args.quantity||1)))return {...selected,status:'详情参考',amount:price,variant:text(row.firstElementChild)};
        return {...selected,status:'请核对规格价'};
      }
    }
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
      selected.title=clean(item.name||title); selected.image=photo(item.image)||selected.image;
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
      const label = clean(anchor.title || anchor.querySelector('[class*="title" i]')?.innerText ||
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
})
