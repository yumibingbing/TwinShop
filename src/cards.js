(function (open) {
  const tidy = value => String(value || '').replace(/[\u200b-\u200d\ue000-\uf8ff\ufeff]/g,'').replace(/\s+/g,' ').trim();
  const pddList=/^https:\/\/mobile\.(?:yangkeduo|pinduoduo)\.com\/search_result\.html(?:[?#]|$)/.test(location.href);
  const keywords=pddList?(new URL(location.href).searchParams.get('search_key')||'').toLowerCase().split(/\s+/).filter(Boolean):[];
  const relevance=t=>keywords.filter(k=>t.toLowerCase().includes(k)).length;
  const rows=[], targets=[], seen=new Set();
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
      const row={title,image:src,url,amount};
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
