const $=(s,r=document)=>r.querySelector(s);
const $$=(s,r=document)=>[...r.querySelectorAll(s)];

$$('.nav button').forEach(b=>b.addEventListener('click',()=>{
  $$('.nav button').forEach(x=>x.removeAttribute('aria-current'));
  b.setAttribute('aria-current','true');
  $$('.view').forEach(v=>v.classList.toggle('on',v.id===b.dataset.view));
}));

$$('.switch').forEach(s=>s.addEventListener('click',()=>{
  s.setAttribute('aria-checked',String(s.getAttribute('aria-checked')!=='true'));
}));

const conn=$('#conn');
conn.addEventListener('click',()=>{
  const cloud=!conn.classList.contains('cloud');
  conn.classList.toggle('cloud',cloud);
  conn.textContent=cloud?'Away: via cloud':'Home: direct';
});

let minutes=165,limit=270;
const left=$('#left'),bar=$('#bar'),note=$('#note');
function draw(){
  const rest=Math.max(limit-minutes,0);
  left.innerHTML=Math.floor(rest/60)+'<span>h </span>'+String(rest%60).padStart(2,'0')+'<span>m left</span>';
  bar.style.width=Math.min(minutes/limit*100,100)+'%';
  note.textContent=Math.floor(minutes/60)+'h '+(minutes%60)+'m used of '+Math.floor(limit/60)+'h '+(limit%60)+'m today';
}
draw();

$('#more').addEventListener('click',()=>{limit+=30;draw();toast('+30 min sent to Mia\'s PC')});

const lockBtn=$('#lock'),pcLock=$('#pclock');
lockBtn.addEventListener('click',()=>{
  const locked=lockBtn.classList.toggle('locked');
  lockBtn.textContent=locked?'Unlock PC':'Lock PC now';
  pcLock.classList.toggle('hidden',!locked);
  toast(locked?'PC locked. Mia sees your message.':'PC unlocked');
});

$('#shot').addEventListener('click',()=>{
  toast('Screenshot requested. Mia sees a notice on her PC.');
  $('#pcnotice').classList.remove('hidden');
  setTimeout(()=>$('#pcnotice').classList.add('hidden'),4000);
});

function toast(t){
  let el=$('#toast');
  if(!el){el=document.createElement('div');el.id='toast';el.setAttribute('role','status');
    el.style.cssText='position:fixed;bottom:28px;left:50%;transform:translateX(-50%);background:var(--deep);color:var(--paper);padding:12px 18px;border-radius:12px;font-size:14px;z-index:9';
    document.body.appendChild(el)}
  el.textContent=t;el.hidden=false;clearTimeout(el._t);el._t=setTimeout(()=>el.hidden=true,2600);
}
