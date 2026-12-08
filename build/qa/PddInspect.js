(()=>{const clean=s=>(s||'').replace(/\s+/g,' ').trim().slice(0,140);
const relevant=t=>/M185|灰边|颜色分类|选择规格|已选|拼单价|单独购|起拼|[¥￥]\s*\d/i.test(t);
const rows=[...document.querySelectorAll('h1,h2,span,div,button')].filter(e=>e.getClientRects().length&&e.childElementCount<5&&relevant(e.innerText)&&e.innerText.trim().length<145);
const options=[...document.querySelectorAll('span,div,button')].filter(e=>e.getClientRects().length&&e.innerText.trim().length<55&&/灰边|灰色|颜色|已选|请选择|款式|规格|属性/.test(e.innerText));
return {title:clean(document.title),options:[...new Set(options.map(e=>clean(e.innerText)))].slice(0,30),rows:rows.slice(0,45).map(e=>[e.tagName,String(e.className).slice(0,70),clean(e.innerText)])};})()
