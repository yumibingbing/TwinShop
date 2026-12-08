(function (a) {
  const hosts = [
    ['passport.jd.com','plogin.m.jd.com','passport.m.jd.com'],
    ['login.taobao.com','login.m.taobao.com','passport.taobao.com','login.tmall.com'],
    ['mobile.yangkeduo.com','mobile.pinduoduo.com'],
    ['login.1688.com','login.taobao.com','passport.1688.com','login.m.taobao.com','passport.alibaba.com']
  ];
  if (location.protocol !== 'https:' || !hosts[a.store].includes(location.hostname)) return 'unavailable';
  if (a.store === 2 && !/login|signin/i.test(location.pathname)) return 'unavailable';
  if (a.probe) return 'trusted';
  const visible = el => el.getClientRects().length && getComputedStyle(el).visibility !== 'hidden';
  const enabled = el => !el.disabled && el.getAttribute('aria-disabled') !== 'true';
  const caption = el => (el.innerText || el.value || el.getAttribute('aria-label') || '').replace(/\s+/g,'');
  const sendSelectors = ['#send-sms-code-btn','a.send-btn-link','#code-button','a.send-btn-link'];
  const body = document.body?.innerText || '';
  if (a.inspect) {
    if (/请(?:按住|拖动)|滑动(?:滑块|验证)|请完成(?:安全|拼图|验证)|请依次点击/.test(body)) return 'challenge';
    const timer = document.querySelector(sendSelectors[a.store]);
    if (/短信验证码已发送|验证码已发送|短信已发送|\d{1,3}\s*(?:秒|[sS])\s*(?:后|重新|重发)|(?:重新获取|重新发送|重发)[^\n]{0,6}\d{1,3}\s*[sS秒]/.test(body) ||
        (timer && visible(timer) && /^\(?[1-9]\d{0,2}(?:s|秒)\)?$/i.test(caption(timer)))) return 'countdown';
    if (/请(?:先)?(?:阅读并|勾选|同意).{0,15}(?:协议|条款)/.test(body)) return 'agreement';
    if (/发送(?:短信|验证码)?(?:失败|过于频繁)|获取(?:短信|验证码)?过于频繁|操作过于频繁/.test(body))return 'limited';
    return 'none';
  }
  const name = el => [el.placeholder,el.name,el.id,el.autocomplete,el.getAttribute('aria-label')].filter(Boolean).join(' ');
  const inputs = [...document.querySelectorAll('input')].filter(el => visible(el) && enabled(el) && !el.readOnly && !/password|hidden|checkbox/.test(el.type));
  const known = document.querySelector(['#mobile-number','#fm-sms-login-id','#user-mobile','#fm-sms-login-id'][a.store]);
  const phone = known && inputs.includes(known) ? known : inputs.find(el => /手机|mobile|phone|tel-national/i.test(name(el)) && !/账号名|用户名|验证码|校验码|otp|code|password|邮箱/i.test(name(el))) ||
    inputs.find(el => el.type==='tel' && !/账号名|用户名|邮箱|验证码|校验码|otp|code/i.test(name(el)));
  if (!phone) {
    if (a.switchMode) {
      const toggle = [...document.querySelectorAll('button,a,[role=tab],[role=button],span,div')]
        .filter(el => visible(el) && enabled(el) && el.getAttribute('aria-selected')!=='true' &&
          /^(短信登录|短信验证码登录|验证码登录|手机验证码登录|手机号登录|使用手机号登录|手机登录|其他登录方式|其他方式登录)(?:\/注册)?$/.test(caption(el)))
        .sort((x,y) => x.contains(y) ? 1 : y.contains(x) ? -1 : 0)[0];
      if (toggle) { toggle.click(); return 'modeChanged'; }
    }
    return 'noPhone';
  }
  const set = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set;
  const samePhone = () => phone.value.replace(/[\s-]/g,'') === a.phone;
  if (a.code !== undefined) {
    if (!/^\d{4,8}$/.test(a.code) || !samePhone()) return 'wrongPhone';
    const form=phone.closest('form');
    const codes=inputs.filter(el=>el!==phone&&(!form||form.contains(el))&&
      /验证码|校验码|one-time-code|sms.?code|mobile.?code|vcode/i.test(name(el))&&
      !/图形|图片|支付|交易|captcha|picture|image/i.test(name(el)));
    if(codes.length!==1)return 'noCodeField';
    const field=codes[0];
    if(field.maxLength>0&&a.code.length>field.maxLength)return 'badLength';
    set.call(field,a.code);field.dispatchEvent(new Event('input',{bubbles:true}));
    field.dispatchEvent(new Event('change',{bubbles:true}));
    if(field.value!==a.code)return 'noCodeField';
    let container=phone.parentElement;
    const submit='button,input[type=submit],a,[role=button]';
    while(container){
      if(container.contains(field)){
        const btns=[...container.querySelectorAll(submit)].filter(el=>visible(el)&&enabled(el)&&
          /^(登\s*录|立即登录|确认登录)$/.test((el.innerText||el.value||'').trim()));
        if(btns.length===1){btns[0].click();return 'submitted';}
        if(btns.length>1)break;
      }
      if(container===form||container===document.body)break;
      container=container.parentElement;
    }
    return 'codeFilled';
  }
  if (!samePhone() && !a.send) {
    set.call(phone,a.phone);
    phone.dispatchEvent(new Event('input',{bubbles:true}));
    phone.dispatchEvent(new Event('change',{bubbles:true}));
  }
  if (!samePhone()) return 'noPhone';
  if (!a.send) return 'filled';
  const buttons = [...document.querySelectorAll('button,a,[role=button],input[type=button],span,div')];
  const ok = /^(获取|发送|免费获取|点击获取|重新获取|重新发送)(短信|手机)?验证码$/;
  const scope = phone.closest('form') || document;
  const knownButton = scope.querySelector(sendSelectors[a.store]);
  const target = knownButton && visible(knownButton) && enabled(knownButton) && ok.test(caption(knownButton)) ? knownButton : buttons.filter(el => scope.contains(el) && visible(el) && enabled(el))
    .filter(el => ok.test(caption(el)))
    .sort((x,y) => x.contains(y) ? 1 : y.contains(x) ? -1 : 0)[0];
  if (!target) return 'noButton';
  target.click(); return 'clicked';
})
