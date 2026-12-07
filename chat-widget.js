(()=>{
const endpoint='https://garanti-api.sulikoananidze999.workers.dev/api/chat';
const $=id=>document.getElementById(id);
const toggle=$('gg-chat-toggle'),panel=$('gg-chat-panel'),messages=$('gg-chat-messages'),form=$('gg-chat-form'),input=$('gg-chat-input'),send=$('gg-chat-send'),teaser=$('gg-chat-teaser');
let busy=false;const history=[];let conversationId=crypto.randomUUID();
function openChat(open){panel.classList.toggle('gg-open',open);panel.setAttribute('aria-hidden',String(!open));toggle.setAttribute('aria-expanded',String(open));if(open){teaser.hidden=true;input.focus()}else toggle.focus()}
toggle.addEventListener('click',()=>openChat(!panel.classList.contains('gg-open')));
panel.querySelector('.gg-chat-close').addEventListener('click',()=>openChat(false));
$('gg-teaser-close').addEventListener('click',()=>{teaser.hidden=true});
document.addEventListener('keydown',e=>{if(e.key==='Escape'&&panel.classList.contains('gg-open'))openChat(false)});
function bubble(text,who){const el=document.createElement('div');el.className='gg-bubble '+(who==='user'?'gg-user':'gg-bot');el.textContent=text;messages.append(el);messages.scrollTop=messages.scrollHeight;return el}
async function readReply(res,pending){
 const type=res.headers.get('content-type')||'';
 if(!res.ok||!type.includes('text/event-stream')){
  const data=await res.json();
  if(!res.ok)throw Error(data.reply||data.error||'კავშირი ვერ დამყარდა.');
  return data;
 }
 const reader=res.body.getReader(),decoder=new TextDecoder();
 let buffer='',reply='',done=false;
 function event(block){
  const payload=block.split(/\r?\n/).filter(l=>l.startsWith('data:')).map(l=>l.slice(5).trimStart()).join('\n');
  if(!payload)return;
  if(payload.trim()==='[DONE]'){done=true;return;}
  const d=JSON.parse(payload);
  if(d.error)throw Error('AI პასუხი შეწყდა.');
  const part=d.choices?.[0]?.delta?.content??d.response??'';
  if(typeof part==='string'&&part){reply+=part;pending.textContent=reply;messages.scrollTop=messages.scrollHeight;}
 }
 try{
  while(!done){
   const next=await reader.read();
   buffer+=decoder.decode(next.value,{stream:!next.done});
   const blocks=buffer.split(/\r?\n\r?\n/);buffer=blocks.pop();
   for(const block of blocks)event(block);
   if(next.done){if(buffer.trim())event(buffer);break;}
  }
 }finally{await reader.cancel().catch(()=>{});}
 return {reply};
}
async function ask(value){
 const question=value.trim();if(!question||busy)return;
 if(!endpoint){bubble('AI ასისტენტი დროებით მიუწვდომელია. გთხოვთ გამოიყენოთ შეკვეთის ფორმა.','bot');return;}
 if(history.length>=40){bubble('ახალი საუბრისთვის დააჭირეთ „თავიდან დაწყებას“.','bot');return}
 input.value='';bubble(question,'user');busy=true;send.disabled=true;
 const pending=bubble('პასუხს ვამზადებ…','bot');
 try{
  const res=await fetch(endpoint,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({message:question,history,conversationId,stream:true}),signal:AbortSignal.timeout(90000)});
  const data=await readReply(res,pending);
  if(typeof data.reply!=='string'||!data.reply.trim())throw Error('პასუხი ვერ მივიღეთ. სცადეთ ხელახლა.');
  pending.textContent=data.reply;history.push({role:'user',content:question},{role:'assistant',content:data.reply});
  if(data.inquiry?.state==='saved')$('gg-inquiry-status').textContent='მოთხოვნა №'+data.inquiry.number+' გადაეცა ადმინისტრატორს.';
 }catch(e){pending.textContent=e.name==='TimeoutError'?'პასუხი დაგვიანდა. იგივე შეტყობინება ხელახლა გაგზავნეთ.':e.message;input.value=question}
 finally{busy=false;send.disabled=false;if(panel.classList.contains('gg-open'))input.focus()}
}
form.addEventListener('submit',e=>{e.preventDefault();ask(input.value)});
panel.querySelectorAll('[data-question]').forEach(btn=>btn.addEventListener('click',()=>ask(btn.dataset.question)));
$('gg-chat-reset').addEventListener('click',()=>{if(busy)return;history.length=0;conversationId=crypto.randomUUID();messages.replaceChildren();bubble('გამარჯობა! რით შეგვიძლია დაგეხმაროთ?','bot');$('gg-inquiry-status').textContent='';input.value='';input.focus()});
})();
