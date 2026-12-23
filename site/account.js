(()=>{
 const el=id=>document.getElementById(id);
 const modal=el('account'),form=el('credentials'),pass=el('password'),msg=el('feedback');
 let create=false,busy=false;
 async function request(route,body){
   if(location.protocol==='file:')throw Error('Для входа открой сайт через ярлык «RUSTTOOL — сайт» на рабочем столе.');
   let r;
   try{r=await fetch('/api/'+route,body?{method:'POST',headers:{'X-Rusttool':'1','Content-Type':'application/json'},body:JSON.stringify(body)}:{cache:'no-store'})}
   catch{throw Error('Нет соединения с сервером.')}
   if(r.status===401)return null;
   if(r.status===429)throw Error('Много попыток. Подожди минуту.');
   if(r.status===400)throw Error(create?'Проверь данные. Если аккаунт уже есть, войди.':'Проверь почту и пароль.');
   if(!r.ok)throw Error('Сервис временно недоступен. Попробуй позже.');
   return r.headers.get('content-type')?.includes('json')?r.json():true
 }
 function mode(reg){
   create=reg;pass.value='';msg.textContent='';
   el('accountTitle').textContent=reg?'Регистрация':'Вход';
   el('switchLogin').textContent=reg?'Уже есть аккаунт? Войти':'Создать аккаунт';
   el('submitLogin').textContent=reg?'Создать аккаунт':'Войти';
   el('rememberLabel').hidden=reg;pass.autocomplete=reg?'new-password':'current-password';
   form.hidden=false;el('member').hidden=true
 }
 function show(user){
   el('sign').textContent=user?'Кабинет':'Войти';
   if(!user){mode(false);return}
   form.hidden=true;el('member').hidden=false;
   el('accountTitle').textContent='Личный кабинет';el('identity').textContent=user.email;
   el('accessState').textContent=user.active?'Подписка активна. В лаунчере используй тот же аккаунт.':user.billing?'Для скачивания нужна активная подписка.':'Подписка не активна. Оплата пока не настроена.';
   el('download').hidden=!user.active;
   el('checkout').hidden=!user.billing;el('checkout').textContent=user.active?'Управлять подпиской':'Оформить за $5 в месяц';
 }
 async function run(action){
   if(busy)return;
   busy=true;msg.textContent='Подождите…';form.querySelectorAll('button').forEach(b=>b.disabled=true);
   try{await action();if(msg.textContent==='Подождите…')msg.textContent=''}
   catch(e){msg.textContent=e.message}
   finally{busy=false;form.querySelectorAll('button').forEach(b=>b.disabled=false)}
 }
 async function refresh(){show(await request('account'))}
 function open(){
   if(!modal.open)modal.showModal();
   el('download').hidden=true;
   run(refresh)
 }
 document.querySelectorAll('[data-access]').forEach(b=>b.onclick=e=>{e.preventDefault();open()});
 modal.querySelector('.dismiss').onclick=()=>modal.close();
 modal.onclose=()=>{pass.value='';msg.textContent=''};
 el('switchLogin').onclick=()=>mode(!create);
 form.onsubmit=e=>{
   e.preventDefault();
   run(async()=>{
     const email=el('mail').value.trim(),password=pass.value;
     await request(create?'register':'login',{email,password,remember:el('remember').checked});
     pass.value='';
     if(create){mode(false);msg.textContent='Аккаунт создан. Введи пароль для входа.';pass.focus()}
     else await refresh()
   })
 };
 el('refreshAccount').onclick=()=>run(refresh);
 el('checkout').onclick=()=>run(async()=>{
   const r=await request('checkout',{});if(!r)return show(null);
   const url=new URL(r.url);
   if(url.protocol!=='https:'||!['checkout.stripe.com','billing.stripe.com'].includes(url.hostname))throw Error('Проверь настройки Stripe.');
   location.assign(url.href)
 });
 el('logout').onclick=()=>run(async()=>{await request('logout',{});form.reset();show(null)});
 if(new URLSearchParams(location.search).has('checkout')||location.search==='?account=1'){
   history.replaceState(null,'','/');open()
 }else if(location.protocol!=='file:')request('account').then(u=>{if(u)el('sign').textContent='Кабинет'}).catch(()=>{});
})();
