(function (open, onlyOffers) {
  const tidy = value => String(value || '').replace(/[\u200b-\u200d\ue000-\uf8ff\ufeff]/g,'').replace(/\s+/g,' ').trim();
  const pddList=/^https:\/\/mobile\.(?:yangkeduo|pinduoduo)\.com\/search_result\.html(?:[?#]|$)/.test(location.href);
  const keywords=pddList?(new URL(location.href).searchParams.get('search_key')||'').toLowerCase().split(/\s+/).filter(Boolean):[];
  const relevance=t=>keywords.filter(k=>t.toLowerCase().includes(k)).length;
  const rows=[], targets=[], seen=new Set();
  const aliSearch=location.hostname==='s.1688.com';
  const imageList=location.protocol==='https:' && /[?&]imageId=[^&]+/i.test(location.search) &&
    ((location.hostname==='air.1688.com'&&/^\/kapp\/1688-search\/pc-image-search\/?$/.test(location.pathname))||
    (aliSearch&&location.pathname==='/youyuan/index.htm'));
  // Display names on search cards are hints, never the source for a company lookup.
  const supplierOf=(card,title)=>{
    const lines=(card.innerText||'').split(/[\r\n]+/).map(tidy).filter(s=>s&&s!==title);
    const enterprise=/^[\u3400-\u9fffA-Za-z0-9（）()·]{2,48}(?:有限公司|有限责任公司|制品厂|加工厂|制造厂|文具厂|工艺厂|电子厂|五金厂|服装厂|器材厂|塑料厂|机械厂|电器厂|工厂)(?:[（(]个体工商户[)）])?$/;
    const badge=/^(?:深度验厂|实地验厂|验厂通过|已验厂|工厂已验厂|生产厂家|生产型企业|超级工厂|源头工厂|实力工厂)$/;
    const names=[...new Set(lines.filter(t=>enterprise.test(t)&&!badge.test(t)))];
    const mark=lines.find(t=>badge.test(t))||'';
    const name=names.length===1?names[0]:'';
    const clue=mark||(/厂(?:[（(]个体工商户[)）])?$/.test(name)?'厂名线索':'');
    if(!name&&!clue)return null;
    return {ShopName:name,ShopKind:clue};
  };
  // The list can show a new-user price, a minimum or a range. Keep it
  // separate from amount, which may become a selected product's quotation.
  const listPrice=card=>{
    const s=tidy(card.innerText).replace(/(\d)\s*\.\s*(\d)/g,'$1.$2');
    if(/面议|已售罄|无货|售完|已下架|定金|运费\s*[¥￥]|[¥￥]\s*\d+,|USD|HKD|美元|港币/.test(s))return null;
    const all=[...s.matchAll(/[¥￥]\s*(\d{1,8}(?:\.\d{1,2})?)(?![\d.])(?:\s*[-~～至]\s*[¥￥]?\s*(\d{1,8}(?:\.\d{1,2})?)(?![\d.]))?/g)];
    if(all.length!==1||+all[0][1]<=0||all[0][2]&&+all[0][2]<+all[0][1])return null;
    const m=all[0], moq=s.match(/(\d{1,7}\s*(?:件|个|套|只|支|盒|瓶|包|台|双|米|斤|千克|公斤|箱|本|把|条|对|pcs)?)\s*(?:起批|起订)/i);
    const kind=/新人价|新人专享|新客价|新客专享/.test(s)?'新人价':/券后|会员价|首单|优惠后|到手价/.test(s)?'活动价':
      /^(\s*元)?\s*起(?!批|订)/.test(s.slice(m.index+m[0].length))?'列表起价':'列表价';
    return {low:m[1],high:m[2]||'',kind,minimum:moq?moq[1].replace(/\s/g,''):''};
  };
  if(imageList){
    // 1688 image results use div cards. Their first hyperlink may be a chat
    // button, not the offer. Only an explicit offer ID or detail link is usable.
    const detail=/^https?:\/\/detail\.1688\.com\/offer\/(\d+)\.html(?:[?#]|$)/i;
    const groups=document.querySelectorAll('#offer-list [class*="searchOfferWrapper" i],#offer-list a[href*="detail.1688.com/offer/"]');
    for(const card of groups){
      if(card.matches('a')&&card.parentElement.closest('[class*="searchOfferWrapper" i]'))continue;
      const im=card.querySelector('img[class*="mainImg" i]')||[...card.querySelectorAll('img')].find(i=>i.getBoundingClientRect().width>=80);
      if(!im||!im.getBoundingClientRect().width)continue;
      const image=[im.currentSrc,im.getAttribute('data-src'),im.getAttribute('data-lazy-src'),im.src]
        .map(s=>(s||'').replace(/^\/\//,'https://')).find(s=>/^https:\/\/[^/]*\b(?:alicdn\.com|1688\.com|tbcdn\.cn|taobaocdn\.com)\//i.test(s)&&!/placeholder|avatar|loading\.gif/i.test(s));
      if(!image)continue;
      const lines=(card.innerText||'').split(/[\r\n]+/).map(tidy);
      const valid=s=>s.length>=6&&s.length<=180&&!/^[¥￥]|综合服务|验厂报告|回头率|采购咨询|^(?:首单|满\d|每\d|比同款|已售|复购)|有限公司$/.test(s);
      const title=[...card.querySelectorAll('[class*="offerTitle" i],[class*="titleText" i]')]
        .map(e=>tidy(e.innerText)).concat(tidy(im.alt),lines).find(valid);
      if(!title)continue;
      const ids=new Set();
      for(const a of [card,...card.querySelectorAll('a[href]')]){
        const id=detail.exec(a.href||'');if(id)ids.add(id[1]);
      }
      // Only take attributes on this product's main image or its own
      // wrappers. Related-product tiles can carry another valid offer ID.
      for(let node=im;node&&card.contains(node);node=node.parentElement){
        for(const name of ['data-offer-id','data-offerid','offer-id']){
          const value=node.getAttribute(name);if(/^\d{6,18}$/.test(value||''))ids.add(value);
        }
        for(const name of ['data-href','data-url']){
          const value=(node.getAttribute(name)||'').replace(/^\/\//,'https://');
          const hit=detail.exec(value);if(hit)ids.add(hit[1]);
        }
      }
      if(ids.size>1)continue;
      const url=ids.size?'https://detail.1688.com/offer/'+[...ids][0]+'.html':'';
      const seller=supplierOf(card,title);
      const key=url||title+'\n'+image+'\n'+(seller?.ShopName||'');
      if(open&&open.title===title&&(!open.shop||open.shop===seller?.ShopName)){
        // A lazily loaded source may gain a size suffix. Only accept the
        // same CDN asset and an unchanged title and shop, with a unique hit.
        const asset=s=>String(s||'').split('?')[0].replace(/(\.(?:jpg|png|jpeg|webp))_(?:\d+x\d+)?\.(?:jpg|png|webp)(?:_\.webp)?$/i,'$1');
        if(open.image===image||open.shop&&asset(open.image)===asset(image)){
          if(url)targets.push({url});
          else if(!im.closest('a,button,input,form,[role="button"]')&&!/购买|下单|支付|领券|加购|咨询|联系商家/.test(im.alt||''))targets.push({im});
        }
      }
      if(seen.has(key))continue;
      rows.push({title,image,url,amount:'',hint:listPrice(card),pageType:'imageOffer',seller});seen.add(key);
      if(rows.length>=40&&!open)break;
    }
    if(!open)return rows;
    if(targets.length!==1||!open.imageOffer)return false;
    if(targets[0].url)return targets[0].url;
    targets[0].im.click();
    return true;
  }
  const aliTitle=a=>(a.innerText||'').split(/\r?\n/).map(tidy).find(t=>t.length>=6&&t.length<=160&&!/^[¥￥]|综合服务|验厂报告|回头率|采购咨询|^(?:首单|满\d|每\d)|有限公司$/.test(t));
  if(!open&&aliSearch){
    // The visible title is above the price. A nested hover panel also has a "title" for store ratings.
    for(const a of document.querySelectorAll('a[href*="detail.1688.com/offer/"]')){
      if(!/^https?:\/\/detail\.1688\.com\/offer\/\d+\.html/.test(a.href)||seen.has(a.pathname))continue;
      const title=aliTitle(a);
      const im=[...a.querySelectorAll('img')].find(i=>i.getBoundingClientRect().width>=65);
      const image=im&&[im.currentSrc,im.getAttribute('data-src'),im.src].map(s=>(s||'').replace(/^\/\//,'https://')).find(s=>/^https:\/\//.test(s));
      if(!title||!image||!/[¥￥]/.test(a.innerText))continue;
      rows.push({title,image,url:a.href.replace(/^http:/,'https:'),amount:'',hint:listPrice(a),seller:supplierOf(a,title)});seen.add(a.pathname);
      if(rows.length>=40)break;
    }
    if(rows.length||onlyOffers)return rows;
  }
  for (const image of document.images) {
    const rect=image.getBoundingClientRect();
    if (rect.width<60 || rect.height<=0 || (!pddList&&(!image.complete||image.naturalWidth<100||rect.height<60||rect.bottom<0||rect.top>innerHeight*2))) continue;
    const src=[image.currentSrc,image.getAttribute('data-src'),image.src].find(v=>/^https:\/\//.test(v||'')&&!/qrcode|qr-code|sprite|avatar|placeholder/i.test(v))||'';
    if ((!pddList&&!src) || (src&&!open&&seen.has(src))) continue;
    let fallback;
    for(let node=image.parentElement,depth=0;node && depth<6;node=node.parentElement,depth++){
      const all=[...node.querySelectorAll('img')].filter(im=>(pddList||im.naturalWidth>=100) && im.getBoundingClientRect().width>=60);
      if(all.length!==1)break;
      const body=tidy(node.innerText);if(body.length>400)break;
      const texts=[...node.querySelectorAll('span,div,h2,h3,p')].map(el=>tidy(el.innerText))
        .filter(t=>t.length>=5 && t.length<=150 && !/[¥￥]|本店已拼|已包邮/.test(t) && !/^(?:已拼|已售|总售|全店已售|销量|满\d|登录|扫码)/.test(t));
      const named=tidy(node.querySelector('[class*="title" i]')?.innerText||image.alt);
      if(pddList){
        for(const value of [image.title,image.getAttribute('aria-label'),node.title,node.getAttribute('aria-label')])
          if(value&&value.length>=5&&value.length<=150&&!/[¥￥]/.test(value))texts.push(tidy(value));
      }
      if(named.length>=5)texts.unshift(named);
      const title=pddList?(texts.sort((a,b)=>relevance(b)-relevance(a)||b.length-a.length)[0]||''):
        (named.length>=5?named:texts.sort((a,b)=>b.length-a.length)[0]||'');
      const hasPrice=/[¥￥]\s*\d/.test(body)||[...node.querySelectorAll('span,div')].some(el=>el.childElementCount===0 && /^\d+\.\d{1,2}$/.test(tidy(el.innerText)));
      if(title.length<5)continue;
      const anchor=image.closest('a[href]')||node.closest('a[href]')||node.querySelector('a[href]');
      let url=anchor?.href||'';
      if(!url && /^(mobile\.yangkeduo\.com|mobile\.pinduoduo\.com)$/.test(location.hostname)){
        const host=image.closest('[data-goods-id],[data-gid]')||node.querySelector('[data-goods-id],[data-gid]');
        const goods=host&&(host.getAttribute('data-goods-id')||host.getAttribute('data-gid'));
        if(/^\d+$/.test(goods||''))url=new URL('/goods.html?goods_id='+goods,location.origin).href;
      }
      if(!hasPrice&&!(pddList&&(url||src)&&relevance(title)>0))continue;
      const prices=[...new Set([...body.replace(/(\d)\s+\.\s*(\d)/g,'$1.$2').matchAll(/[¥￥]\s*(\d+(?:\.\d{1,2})?)(?![\d.])/g)].map(m=>m[1]))];
      const conditional=/运费|邮费|限\d+件|起批|起订|券后|会员价|拼单价|划线价|定金|预估|原价|到手|港币|HKD|USD|日元|[¥￥]\s*\d+(?:\.\d+)?\s*(?:起|[-~～至])/i.test(body);
      const amount=prices.length===1&&!conditional?prices[0]:'';
      const action=image.closest('button,[role=button]');
      const actual=aliSearch&&anchor?aliTitle(anchor):title;
      if(aliSearch&&(!actual||!/^https?:\/\/detail\.1688\.com\/offer\/\d+/.test(url)))continue;
      const row={title:actual,image:src,url,amount};
      if(pddList&&keywords.length&&relevance(title)===0){if(!fallback)fallback=row;continue;}
      if(open && open.title===title && open.image===src && !url && !image.closest('input,form,a[href]') &&
         !(action&&(action.disabled||/购买|领券|加购|下单|支付|参团|开团/.test(tidy(action.innerText)+' '+(action.getAttribute('aria-label')||'')))) &&
         !/购买|领券|加购|下单/.test(image.alt||''))targets.push(image);
      rows.push(row);seen.add(src);fallback=null;break;
    }
    if(fallback){rows.push(fallback);seen.add(src);}
    if(!open&&rows.length>=(pddList?60:20))break;
  }
  if(open){
    if(!pddList||targets.length!==1)return false;
    if(open.capture){
      if(window.__twinShopManualInput||!window.navigation)return false;
      // Let the site navigate normally. Only this click's destination may be read as a query.
      const result=window.__twinShopCardTarget={ticket:open.capture,url:''};
      const detail=value=>{
        try{const u=new URL(value,location.href);return u.protocol==='https:'&&
          /^mobile\.(yangkeduo|pinduoduo)\.com$/.test(u.host)&&/^\/goods(?:\d*)\.html$/.test(u.pathname)&&
          /^\d+$/.test(u.searchParams.get('goods_id'))?u.href:'';}catch{return '';}
      };
      const capture=e=>{
        const url=detail(e.destination.url);
        if(!url||e.navigationType==='traverse'||window.__twinShopManualInput||window.__twinShopCardTarget!==result)return;
        try{sessionStorage.setItem('twinShop.cardTransit',JSON.stringify({ticket:open.capture,url}));}catch{}
        navigation.removeEventListener('navigate',capture);
      };
      navigation.addEventListener('navigate',capture);
      setTimeout(()=>navigation.removeEventListener('navigate',capture),3500);
      const originalOpen=window.open;
      window.open=function(url){
        const destination=detail(url);
        if(destination){result.url=destination;return null;}
        return originalOpen.apply(this,arguments);
      };
      try{targets[0].click();}finally{
        window.open=originalOpen;
        if(result.url)navigation.removeEventListener('navigate',capture);
      }
      return result.url;
    }
    targets[0].click();return true;
  }
  return rows;
})
