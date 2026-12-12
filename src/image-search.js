(function (phase, ticket, jpeg) {
  'use strict';
  // The home page also has a feedback attachment field. Never fall back to
  // the first file input, a generic form or an iframe.
  if (location.origin !== 'https://www.1688.com' || location.pathname !== '/' || self !== top) return 'wrong-page';
  if (/安全验证|请拖动滑块|访问受限|访问异常提示|请完成验证|滑动验证/.test(document.title+' '+(document.body?.innerText||'').slice(0,1600)) ||
      document.querySelector('#nocaptcha,#nc_1_wrapper,iframe[src*="punish"]')) return 'blocked';
  const wrapper = document.querySelector('[class*="imageSearchWrap" i]');
  const panel = wrapper?.querySelector('[class*="imageSearchPopover" i]');
  if (phase === 'search') {
    if (!wrapper || !ticket || wrapper.dataset.twinPhoto !== ticket) return 'wrong-page';
    if (!panel || !panel.getBoundingClientRect().width) return 'waiting';
    if (/上传失败|上传出错|仅支持|请重新上传|图片过大|不支持该/.test(panel.innerText)) return 'rejected';
    const previews = panel.querySelectorAll('[class*="previewList" i] img');
    if (previews.length > 1) return 'busy';
    if (previews.length !== 1 || !/已上传\s*1\s*张图/.test(panel.innerText)) return 'waiting';
    const buttons = [...panel.querySelectorAll('button')].filter(el => el.innerText.trim()==='搜索' &&
      !el.disabled && el.getBoundingClientRect().width>0 && !el.closest('a,form'));
    if (buttons.length !== 1) return 'waiting';
    delete wrapper.dataset.twinPhoto;
    buttons[0].click();
    return 'started';
  }
  if (!wrapper) return 'missing';
  const fields = [...wrapper.querySelectorAll('input[type="file"]')].filter(el =>
    !el.disabled && el.matches('[aria-label="以图搜款"],[aria-label="以图搜索"],[aria-label="图片搜索"]') &&
    el.closest('[class*="imageSearch" i],[class*="image-search" i]') && /jpg|jpeg|image\//i.test(el.accept));
  if (fields.length !== 1) return 'missing';
  const input = fields[0];
  if (input.files.length || panel?.querySelector('[class*="previewList" i] img')) return 'busy';
  if (phase !== 'send' || !ticket || !jpeg) return 'ready';
  const data = Uint8Array.from(atob(jpeg), c => c.charCodeAt(0));
  const transfer = new DataTransfer();
  transfer.items.add(new File([data], 'product.jpg', {type:'image/jpeg'}));
  wrapper.dataset.twinPhoto = ticket;
  input.files = transfer.files;
  input.dispatchEvent(new Event('change', {bubbles:true}));
  return 'sent';
})
