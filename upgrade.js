
window.ggDialog = function(message, danger=false) {
 return new Promise(resolve=>{
  const previous=document.activeElement;
  const d=document.createElement('dialog');d.className='gg-branded-dialog';
  const header=document.createElement('div');header.className='gg-dialog-brand';header.textContent='GARANTI  /  ADMIN';
  const x=document.createElement('button');x.type='button';x.className='gg-dialog-x';x.textContent='×';x.setAttribute('aria-label','დახურვა');
  const badge=document.createElement('div');badge.className='gg-dialog-symbol '+(danger?'danger':'info');
  badge.innerHTML=danger?'<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><path d="M3 6h18M9 6V3h6v3M5 6l1 15h12l1-15M10 10v7M14 10v7"/></svg>':'<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7"><circle cx="12" cy="12" r="9"/><path d="M12 11v6M12 7v1"/></svg>';
  const title=document.createElement('h2');title.id='gg-dialog-title';title.textContent=String(message);d.setAttribute('aria-labelledby',title.id);
  const desc=document.createElement('p');desc.textContent=danger?'ეს მოქმედება შეუქცევადია.':'';
  const actions=document.createElement('div');actions.className='gg-dialog-actions';
  const cancel=document.createElement('button');cancel.type='button';cancel.className='gg-dialog-cancel';cancel.textContent='გაუქმება';
  const ok=document.createElement('button');ok.type='button';ok.className=danger?'gg-dialog-delete':'gg-dialog-ok';ok.textContent=danger?'წაშლა':'გასაგებია';
  if(danger)actions.append(cancel);actions.append(ok);
  d.append(header,x,badge,title,desc,actions);document.body.append(d);
  let done=false;function finish(value){if(done)return;done=true;d.close();d.remove();if(previous?.isConnected)previous.focus();resolve(value)}
  cancel.onclick=x.onclick=()=>finish(false);ok.onclick=()=>finish(true);
  d.addEventListener('cancel',e=>{e.preventDefault();finish(false)});d.addEventListener('close',()=>finish(false));
  d.showModal();(danger?cancel:ok).focus();
 });
};
const hasFirebase=false;
const base=(window.GG_CONFIG?.apiBase||'').replace(/\/$/,'');
const $=(s,r=document)=>r.querySelector(s);let token=sessionStorage.getItem('gg-session')||'',content={texts:{},projects:[],links:{}};
const projectTypes=['ალუმინის კარ-ფანჯარა','მეტალოპლასტმასის კარ-ფანჯარა','მინის ფასადი / ვიტრაჟი','მინის ტიხარი','მინის მოაჯირი','საშხაპე კაბინა','სხვა'];
const projectLocations=['თბილისი','ბათუმი','ქუთაისი','რუსთავი','გორი','ზუგდიდი','ფოთი','თელავი','სხვა'];
const el=(tag,text,parent)=>{const n=document.createElement(tag);if(text!==undefined)n.textContent=text;if(parent)parent.append(n);return n};
async function api(path,method='GET',body){if(!base)throw Error('სერვერი ჯერ არ არის დაკავშირებული. განაცხადი არ გაგზავნილა. დაგვიკავშირდით: 598 14 38 38.');const r=await fetch(base+'/api/'+path,{method,headers:{'Content-Type':'application/json',...(token?{Authorization:'Bearer '+token}:{})},body:body?JSON.stringify(body):undefined,signal:AbortSignal.timeout(90000)});const d=await r.json();if(!r.ok){if(r.status===401&&path!=='login'){token='';sessionStorage.removeItem('gg-session')}throw Error(d.error||'კავშირის შეცდომა')}return d}
async function photos(input,max=3){if(input.files.length>max)throw Error('მაქსიმუმ '+max+' ფოტო');return Promise.all([...input.files].map(f=>new Promise((resolve,reject)=>{if(!['image/jpeg','image/png','image/webp'].includes(f.type)||f.size>1500000)return reject(Error('ფოტო: JPG, PNG ან WebP, მაქსიმუმ 1.5 MB'));const reader=new FileReader();reader.onload=()=>resolve(reader.result);reader.onerror=()=>reject(Error('ფოტო ვერ წაიკითხა'));reader.readAsDataURL(f)})))}
const imageUrl=src=>src.startsWith('/api/project-image?')?base+src:src;
function preview(parent,images){parent.replaceChildren();images.forEach(src=>{const i=el('img',undefined,parent);i.src=imageUrl(src);i.alt='ატვირთული ფოტო'})}
function bindTexts(doc){[...doc.querySelectorAll('h1,h2,h3,p,.kicker,.eyebrow,.info strong,.stat strong,.stat span,.ticks li,.brand-chip,.brand-copy,.hero-note,.topline span,.foot>span,.btn,.links a,.foot-links a')].filter(n=>!n.closest('#gw-overlay,#order,.project-empty')).forEach((n,i)=>{n.dataset.cmsKey ||= 'text-'+i});return Object.fromEntries([...doc.querySelectorAll('[data-cms-key]')].filter(n=>n.className!=='project-empty'&&!String(n.dataset.cmsKey||'').startsWith('v2-card-')).map(n=>[n.dataset.cmsKey,n.textContent]))}
function bindLinks(doc){doc.querySelectorAll('a').forEach((n,i)=>n.dataset.cmsLink ||= 'link-'+i);return Object.fromEntries([...doc.querySelectorAll('[data-cms-link]')].map(n=>[n.dataset.cmsLink,{label:n.textContent.trim().slice(0,100),href:n.getAttribute('href')}]))}
function applyTexts(){document.querySelectorAll('[data-cms-key]').forEach(n=>{const text=content.texts[n.dataset.cmsKey];if(typeof text==='string'&&text!==n.textContent){const a=n.matches('a')?n:n.querySelector('a');if(a&&a!==n)a.textContent=text;else n.textContent=text;if(a?.href.startsWith('tel:'))a.href='tel:'+text.replace(/[^+\d]/g,'');if(a?.href.startsWith('mailto:'))a.href='mailto:'+text.trim()}})}
function applyLinks(){document.querySelectorAll('[data-cms-link]').forEach(n=>{const entry=content.links?.[n.dataset.cmsLink];if(entry&&/^(https?:|tel:|mailto:|#|\.\/)/.test(entry.href))n.setAttribute('href',entry.href)})}
if(!$('#login')){
 bindTexts(document);bindLinks(document);
 const nav=$('.links');const a=el('a','შეკვეთა',nav);a.href='#order';const f=el('a','მართვა',$('.foot-links'));f.href='admin.html';
 const section=el('section');section.id='order';section.className='gg-upgrade';section.innerHTML='<div class="wrap"><div class="kicker">თქვენი პროექტი იწყება აქ</div><h2>მოითხოვეთ შეთავაზება</h2><p class="gg-note">დაამატეთ თითოეული კონსტრუქცია ცალ-ცალკე. ზომები მიუთითეთ მილიმეტრებში. საბოლოო ფასი დგინდება გაზომვისა და კომპლექტაციის შეთანხმების შემდეგ.</p><form class="gg-form" id="order-form"><div class="gg-fields"><label>სახელი *<input name="name" required minlength="2" maxlength="100" autocomplete="name"></label><label>ტელეფონი *<input name="phone" type="tel" required pattern="[+0-9 ()-]{7,25}" maxlength="25" autocomplete="tel"></label><label>ქალაქი / მისამართი<input name="address" maxlength="500" autocomplete="street-address"></label><label>დამატებითი ინფორმაცია<textarea name="notes" maxlength="2000"></textarea></label></div><div id="items"></div><button type="button" id="add-item">+ კონსტრუქციის დამატება</button><label class="gg-consent"><input type="checkbox" name="consent" required>ვეთანხმები საკონტაქტო ინფორმაციისა და ფოტოების დამუშავებას მხოლოდ შეთავაზების მოსამზადებლად. ნუ ატვირთავთ პირად დოკუმენტებს.</label><p class="gg-note" id="connection-note"></p><button type="submit">შეთავაზების მოთხოვნის გაგზავნა ↗</button><button type="button" id="download-order">განაცხადის ჩამოტვირთვა</button><p id="order-status" class="gg-status" role="status"></p></form></div>';
 $('main').insertBefore(section,$('#contact'));$('#connection-note').textContent=hasFirebase?'შეკვეთა შეინახება Firebase-ში. '+((window.GG_CONFIG.orderPhotosUrl||window.GG_CONFIG.storageEnabled)?'ფოტოები დაცულად აიტვირთება.':'ფოტოების ონლაინ ატვირთვა ჯერ გამორთულია; ტექსტური შეკვეთის გაგზავნა შეგიძლიათ.'):base?'განაცხადი გაიგზავნება კომპანიის სერვერზე.':'ონლაინ გაგზავნა ჯერ არ არის გააქტიურებული. შეავსეთ და ჩამოტვირთეთ განაცხადი, შემდეგ დაუკავშირდით კომპანიას: 598 14 38 38.';
 let serial=0;function addItem(){if($('#items').children.length>=20)return;const n=el('fieldset');n.className='gg-item';n.innerHTML='<legend>კონსტრუქცია '+(++serial)+'</legend><div class="gg-fields"><label>ტიპი<select name="type"><option>კარ-ფანჯარა</option><option>მინის მოაჯირი</option><option>საშხაპე კაბინა</option><option>მინის ფასადი</option><option>მინის ტიხარი</option><option>სხვა</option><option>ფანჯარა</option><option>კარი</option><option>ვიტრაჟი</option><option>მოაჯირი</option></select></label><label>მასალა<select name="material"><option>PVC</option><option>ალუმინი</option><option>მინა</option></select></label><label>სიგანე (მმ) *<input name="width" type="number" min="1" max="20000" step="1" required></label><label>სიმაღლე (მმ) *<input name="height" type="number" min="1" max="20000" step="1" required></label><label>რაოდენობა *<input name="quantity" type="number" min="1" max="100" value="1" required></label><label>ფოტოები (3-მდე, თითო 1.5 MB)<input name="photos" type="file" accept="image/jpeg,image/png,image/webp" multiple></label><label>ფერი / მინა / გაღების ტიპი / მონტაჟი<textarea name="notes" maxlength="1000"></textarea></label></div><div class="gg-preview"></div><button type="button">კონსტრუქციის წაშლა</button>';
 $('button',n).onclick=()=>{if($('#items').children.length>1)n.remove()};$('[name=photos]',n).onchange=async()=>{try{preview($('.gg-preview',n),await photos($('[name=photos]',n)))}catch(e){$('#order-status').textContent=e.message;$('[name=photos]',n).value='';preview($('.gg-preview',n),[])}};$('#items').append(n)}addItem();$('#add-item').onclick=addItem;
 async function collect(){const form=$('#order-form');if(!form.reportValidity())return;const d={};for(const key of ['name','phone','address','notes'])d[key]=form.elements[key].value;d.consent=form.elements.consent.checked;d.items=await Promise.all([...$('#items').children].map(async n=>{const x={};n.querySelectorAll('input:not([type=file]),select,textarea').forEach(i=>x[i.name]=['width','height','quantity'].includes(i.name)?Number(i.value):i.value);x.photos=await photos($('[name=photos]',n));return x}));return d}
 $('#order-form').onsubmit=async e=>{e.preventDefault();const b=$('[type=submit]',e.target);if(b.disabled)return;b.disabled=true;e.target.dispatchEvent(new CustomEvent('gg-order-state',{detail:'sending'}));try{const d=await collect();if(!d)return;if(d.items.reduce((s,i)=>s+i.photos.length,0)>5)throw Error('მაქსიმუმ 5 ფოტო თითო შეკვეთაზე');const receipt=await api('orders','POST',d);e.target.reset();$('#items').replaceChildren();addItem();$('#order-status').textContent='განაცხადი მიღებულია. № '+receipt.id;e.target.dispatchEvent(new CustomEvent('gg-order-state',{detail:'success'}))}catch(e){$('#order-status').textContent=e.message}finally{b.disabled=false;e.target.dispatchEvent(new CustomEvent('gg-order-state',{detail:'idle'}))}};
 $('#download-order').onclick=async()=>{try{const d=await collect();if(!d)return;const u=URL.createObjectURL(new Blob([JSON.stringify(d,null,2)],{type:'application/json'}));const a=el('a');a.href=u;a.download='garanti-order.json';a.click();setTimeout(()=>URL.revokeObjectURL(u),1000);$('#order-status').textContent='განაცხადი ჩამოტვირთულია. კომპანიაში ავტომატურად არ გაგზავნილა.'}catch(e){$('#order-status').textContent=e.message}};
 const gallery=el('div',undefined,$('#projects .wrap'));gallery.className='gg-gallery';const filters=el('div',undefined,$('#projects .wrap'));filters.className='gg-filter';gallery.before(filters);
 const dialog=el('dialog',undefined,document.body);dialog.className='gg-modal gg-project-dialog';
 dialog.addEventListener('click',e=>{if(e.target===dialog)dialog.close()});
 dialog.addEventListener('keydown',e=>{if(!dialog.open)return;if(e.key==='ArrowLeft'){const b=$('.project-carousel-prev',dialog);if(b){e.preventDefault();b.click()}}if(e.key==='ArrowRight'){const b=$('.project-carousel-next',dialog);if(b){e.preventDefault();b.click()}}});
 function openProject(p){
  dialog.replaceChildren();
  const close=el('button','×',dialog);close.type='button';close.className='project-dialog-close';close.setAttribute('aria-label','დახურვა');close.onclick=()=>dialog.close();
  const layout=el('div',undefined,dialog);layout.className='project-dialog-layout';
  const photosBox=el('div',undefined,layout);photosBox.className='project-dialog-gallery';
  const images=Array.isArray(p.photos)?p.photos:[];
  if(images.length){
   const carousel=el('div',undefined,photosBox);carousel.className='project-carousel';
   const image=el('img',undefined,carousel);image.src=imageUrl(images[0]);image.alt=(p.title||'პროექტის ფოტო')+' — ფოტო 1';image.draggable=false;
   if(images.length>1){
    let current=0;const count=el('span',`01 / ${String(images.length).padStart(2,'0')}`,carousel);count.className='project-carousel-count';
    const dots=el('div',undefined,carousel);dots.className='project-carousel-dots';
    const indicators=images.map((_,i)=>{const dot=el('button',undefined,dots);dot.type='button';dot.className='project-carousel-dot';dot.setAttribute('aria-label',`ფოტო ${i+1}`);dot.setAttribute('aria-current',i===0?'true':'false');dot.onclick=()=>show(i);return dot});
    function show(index){current=(index+images.length)%images.length;image.classList.add('is-changing');image.src=imageUrl(images[current]);image.alt=(p.title||'პროექტის ფოტო')+` — ფოტო ${current+1}`;count.textContent=`${String(current+1).padStart(2,'0')} / ${String(images.length).padStart(2,'0')}`;indicators.forEach((dot,i)=>dot.setAttribute('aria-current',i===current?'true':'false'));requestAnimationFrame(()=>image.classList.remove('is-changing'))}
    const previous=el('button','←',carousel);previous.type='button';previous.className='project-carousel-arrow project-carousel-prev';previous.setAttribute('aria-label','წინა ფოტო');previous.onclick=()=>show(current-1);
    const next=el('button','→',carousel);next.type='button';next.className='project-carousel-arrow project-carousel-next';next.setAttribute('aria-label','შემდეგი ფოტო');next.onclick=()=>show(current+1);
    let startX=null;carousel.addEventListener('pointerdown',e=>{startX=e.clientX});carousel.addEventListener('pointerup',e=>{if(startX!==null&&Math.abs(e.clientX-startX)>45)show(current+(e.clientX<startX?1:-1));startX=null});carousel.addEventListener('pointercancel',()=>startX=null);
   }
  }else{const blank=el('div','ფოტო არ არის დამატებული',photosBox);blank.className='project-dialog-no-photo'}
  const copy=el('div',undefined,layout);copy.className='project-dialog-copy';
  el('span',p.type||p.category||'პროექტი',copy).className='project-dialog-type';
  el('h2',p.title,copy);
  if(p.description)el('p',p.description,copy).className='project-dialog-description';
  const meta=el('div',undefined,copy);meta.className='project-dialog-meta';
  for(const [icon,label,value] of [['⌖','მდებარეობა',p.location||'—'],['⌂','პროექტის ტიპი',p.type||p.category||'—']]){const item=el('div',undefined,meta);el('span',icon,item).className='meta-icon';el('small',label,item);el('strong',value,item)}
  dialog.showModal();close.focus();
 }
 function renderGallery(type='ყველა'){
  gallery.replaceChildren();
  const projects=content.projects.filter(p=>type==='ყველა'||(p.type||p.category)===type);
  gallery.hidden=!projects.length;$('#projects-empty').hidden=content.projects.length>0;const allProjects=$('.v2-all-projects');if(allProjects)allProjects.hidden=!content.projects.length;
  projects.forEach(p=>{const b=el('button',undefined,gallery);b.type='button';b.setAttribute('aria-label',`${p.title}. ${p.location||''}. ${p.type||p.category||''}`);if(p.photos?.[0]){const img=el('img',undefined,b);img.src=imageUrl(p.photos[0]);img.alt=p.title;img.loading='lazy'}el('h3',p.title,b);const meta=el('p',undefined,b);meta.className='project-meta';el('span',p.type||p.category||'პროექტი',meta);if(p.location)el('span','· '+p.location,meta);b.onclick=()=>openProject(p)});
 }
 api('content').then(d=>{content={texts:{},links:{},projects:[],...d};content.projects=content.projects.map(p=>({...p,type:p.type||p.category||'',location:p.location||''}));applyTexts();applyLinks();const types=[...new Set(content.projects.map(p=>p.type||p.category).filter(Boolean))];if(types.length){const all=el('button','ყველა',filters);all.onclick=()=>renderGallery();types.forEach(t=>{const b=el('button',t,filters);b.onclick=()=>renderGallery(t)})}renderGallery()}).catch(()=>renderGallery());
}else{
 const status=$('#admin-status');function fail(e){status.textContent=e.message}if(hasFirebase)status.textContent='შედით Firebase-ში შექმნილი ადმინისტრატორის ელფოსტითა და პაროლით.';else if(!base)status.textContent='Backend არ არის დაკავშირებული. site-config.js-ში საჭიროა HTTPS სერვერის მისამართი.';
 $('#login').onsubmit=async e=>{e.preventDefault();try{token=(await api('login','POST',{email:e.target.elements.email.value.trim(),password:e.target.elements.password.value})).token;sessionStorage.setItem('gg-session',token);e.target.reset();content=await api('content');const html=await(await fetch('index.html')).text();const doc=new DOMParser().parseFromString(html,'text/html');const defaults=bindTexts(doc);content.texts={...defaults,...content.texts};content.links={...bindLinks(doc),...content.links};renderTexts();renderLinks();renderProjects();await orders();$('#login').hidden=true;$('#dashboard').hidden=false;status.textContent='ცვლილებები ყველა ვიზიტორისთვის გამოქვეყნდება შენახვის შემდეგ.'}catch(e){fail(e)}};
 if(token){api('session').then(async r=>{token=r.token;content=await api('content');const html=await(await fetch('index.html')).text();const doc=new DOMParser().parseFromString(html,'text/html');const defaults=bindTexts(doc);content.texts={...defaults,...content.texts};content.links={...bindLinks(doc),...content.links};renderTexts();renderLinks();renderProjects();await orders();$('#login').hidden=true;$('#dashboard').hidden=false;status.textContent='სესია აღდგენილია.'}).catch(()=>{token='';sessionStorage.removeItem('gg-session')});}
 function renderTexts(){$('#text-editor').replaceChildren();Object.entries(content.texts).forEach(([k,v])=>{const l=el('label',v.slice(0,70),$('#text-editor'));const input=el('textarea',undefined,l);input.value=v;input.oninput=()=>content.texts[k]=input.value})}
 function renderLinks(){const parent=$('#text-editor');el('h3','ბმულები / ტელეფონი / ელფოსტა',parent);Object.entries(content.links).forEach(([key,value])=>{const l=el('label',value.label||key,parent);const input=el('input',undefined,l);input.value=value.href;input.oninput=()=>content.links[key].href=input.value})}
 async function save(){const controls=[...$('#dashboard').querySelectorAll('button,input,textarea,select')];const disabled=controls.map(n=>n.disabled);controls.forEach(n=>n.disabled=true);status.textContent='ინახება…';try{const saved=await api('content','PUT',content);if(saved.content)content=saved.content;renderProjects();status.textContent='გამოქვეყნებულია'}catch(e){fail(e)}finally{controls.forEach((n,i)=>n.disabled=disabled[i])}}$('#save-content').onclick=save;$('#save-projects').onclick=save;
 function renderProjects(){
  const parent=$('#project-editor');parent.replaceChildren();
  if(!content.projects.length){const empty=el('p','პროექტები ჯერ არ არის დამატებული. დააჭირეთ „ახალი პროექტი“-ს, რომ რეალური ნამუშევარი დაამატოთ.',parent);empty.className='gg-admin-empty'}
  content.projects.forEach((p,index)=>{
   p.type=p.type||p.category||'';p.location=p.location||'';
   const box=el('div',undefined,parent);box.className='gg-admin-card';
   const grid=el('div',undefined,box);grid.className='gg-project-fields';
   const titleLabel=el('label','პროექტის დასახელება',grid);const title=el('input',undefined,titleLabel);title.value=p.title||'';title.placeholder='მაგალითად: საცხოვრებელი სახლის ფასადი';title.oninput=()=>p.title=title.value;
   const typeLabel=el('label','პროექტის ტიპი',grid);const type=el('select',undefined,typeLabel);type.add(new Option('აირჩიეთ ტიპი',''));[...projectTypes,...(p.type&&!projectTypes.includes(p.type)?[p.type]:[])].forEach(v=>type.add(new Option(v,v)));type.value=p.type;type.onchange=()=>{p.type=type.value;p.category=type.value};
   const locationLabel=el('label','მდებარეობა',grid);const location=el('select',undefined,locationLabel);location.add(new Option('აირჩიეთ ქალაქი',''));[...projectLocations,...(p.location&&!projectLocations.includes(p.location)?[p.location]:[])].forEach(v=>location.add(new Option(v,v)));location.value=p.location;
   const customLocationLabel=el('label','მიუთითეთ ქალაქი',grid);const customLocation=el('input',undefined,customLocationLabel);customLocation.placeholder='ქალაქი ან მუნიციპალიტეტი';customLocation.value=projectLocations.includes(p.location)?'':p.location;customLocationLabel.hidden=location.value!=='სხვა'&&!customLocation.value;
   location.onchange=()=>{customLocationLabel.hidden=location.value!=='სხვა';p.location=location.value==='სხვა'?(customLocation.value||''):location.value};customLocation.oninput=()=>{p.location=customLocation.value};
   const descLabel=el('label','პროექტის აღწერა',grid);const desc=el('textarea',undefined,descLabel);desc.value=p.description||'';desc.placeholder='მასალები, სისტემები ან პროექტის მოკლე აღწერა';desc.oninput=()=>p.description=desc.value;
   const fileLabel=el('label','პროექტის ფოტოები (მაქსიმუმ 5)',box);fileLabel.className='gg-project-photos';const file=el('input',undefined,fileLabel);file.type='file';file.multiple=true;file.accept='image/jpeg,image/png,image/webp';
   const pre=el('div',undefined,box);pre.className='gg-preview';preview(pre,p.photos||[]);file.onchange=async()=>{try{p.photos=await photos(file,5);preview(pre,p.photos)}catch(e){fail(e)}};
   const del=el('button','წაშლა',box);del.className='gg-project-delete';del.onclick=()=>{content.projects.splice(index,1);renderProjects()};
  })
 }
 $('#add-project').onclick=()=>{content.projects.push({title:'',type:'',category:'',location:'',description:'',photos:[]});renderProjects()};
 async function orders(){try{const list=await api('orders');$('#orders').replaceChildren();if(!list.length)el('p','შეკვეთები ჯერ არ არის',$('#orders'));list.forEach(o=>{const box=el('details',undefined,$('#orders'));el('summary',o.value.name+' · '+o.status+' · '+new Date(o.created).toLocaleString('ka-GE'),box);el('p',o.id+' · '+o.value.phone+' · '+o.value.address,box);el('p',o.value.notes,box);o.value.items.forEach((i,index)=>{el('p',`${index+1}. ${i.type} / ${i.material} / ${i.width} × ${i.height} მმ / ${i.quantity} ც. / ${i.notes}`,box);const pre=el('div',undefined,box);pre.className='gg-preview';for(const [photoIndex,key] of i.photos.entries()){
 const card=el('div',undefined,pre);card.className='gg-order-photo';
 const im=el('img',undefined,card);im.alt='შეკვეთის ფოტო';
 const download=el('button','↓ ფოტოს ჩამოტვირთვა',card);download.type='button';download.className='gg-photo-download';
 let photoBlob=null,inflight=null;
 async function getPhoto(){
  if(photoBlob)return photoBlob;
  if(!inflight)inflight=(async()=>{
   const url=new URL(base+key);if(url.origin!==new URL(base).origin)throw Error('ფოტოს მისამართი არასწორია.');
   const response=await fetch(url,{headers:{Authorization:'Bearer '+token},redirect:'error'});
   if(!response.ok)throw Error('ფოტოს ჩამოტვირთვა ვერ მოხერხდა.');
   const blob=await response.blob();
   if(!['image/jpeg','image/png','image/webp'].includes(blob.type.split(';')[0]))throw Error('ფოტოს ფორმატი არ არის მხარდაჭერილი.');
   photoBlob=blob;return blob;
  })().finally(()=>{inflight=null});
  return inflight;
 }
 box.addEventListener('toggle',async function load(){if(!box.open)return;try{
  const blob=await getPhoto();const reader=new FileReader();reader.onload=()=>im.src=reader.result;reader.readAsDataURL(blob);
  box.removeEventListener('toggle',load);
 }catch{im.alt='ფოტოს ჩატვირთვა ვერ მოხერხდა'}});
 download.onclick=async()=>{
  download.disabled=true;
  try{
   const blob=await getPhoto();
   const ext={'image/jpeg':'jpg','image/png':'png','image/webp':'webp'}[blob.type.split(';')[0]];
   const name='Garanti-'+String(o.id).replace(/[^a-zA-Z0-9_-]/g,'_')+'-'+(index+1)+'-'+(photoIndex+1)+'.'+ext;
   const objectUrl=URL.createObjectURL(blob);const link=document.createElement('a');link.href=objectUrl;link.download=name;document.body.append(link);link.click();link.remove();setTimeout(()=>URL.revokeObjectURL(objectUrl),60000);
  }catch(e){fail(e);await window.ggDialog(e.message)}finally{download.disabled=false}
 };
 im.addEventListener('click',()=>{}, {once:true});
}pre.querySelectorAll('img').forEach(img=>{img.style.cursor='zoom-in';img.onclick=()=>{const d=el('dialog',undefined,document.body);d.className='gg-modal';const b=el('button','დახურვა',d);b.onclick=()=>{d.close();d.remove()};const large=el('img',undefined,d);large.src=img.src;large.alt='შეკვეთის ფოტო';d.showModal()}})});const s=el('select',undefined,box);['მზადდება','ახალი','დაკავშირება','მუშავდება','დასრულებული','გაუქმებული'].forEach(x=>{const opt=el('option',x,s);opt.selected=x===o.status});s.disabled=o.status==='მზადდება';s.onchange=async()=>{try{await api('orders','PUT',{id:o.id,status:s.value});await orders()}catch(e){fail(e)}};const del=el('button','შეკვეთის წაშლა',box);del.onclick=async()=>{if(await window.ggDialog('წაიშალოს ეს შეკვეთა და მისი ფოტოები?',true))try{await api('orders?id='+encodeURIComponent(o.id),'DELETE');await orders()}catch(e){fail(e)}}})}catch(e){fail(e)}}$('#refresh-orders').onclick=orders;if($('#refresh-ai')){$('#refresh-ai').onclick=async()=>{await (await import('./ai-admin.js?v=dialog-20261207')).load(api,fail)};$('#ai-search').oninput=async()=>{(await import('./ai-admin.js?v=dialog-20261207')).filter()}};$('#logout').onclick=async()=>{try{await api('logout','POST',{})}catch{}token='';sessionStorage.removeItem('gg-session');location.reload()};
}

