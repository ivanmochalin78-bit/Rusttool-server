'use strict';
const $=q=>document.querySelector(q), all=q=>[...document.querySelectorAll(q)];
const config=window.RUSTTOOL, burger=$('.burger');
function menu(on){
  burger.setAttribute('aria-expanded',on);
  $('#menu').classList.toggle('open',on);
}
burger.onclick=()=>menu(!$('#menu').classList.contains('open'));
document.addEventListener('click',e=>{if(!burger.contains(e.target))menu(false)});
document.addEventListener('keydown',e=>{if(e.key==='Escape'&&$('#menu').classList.contains('open')){menu(false);burger.focus()}});
const audio=$('#audio'), play=$('#play'), deck=$('.deck');
const songs=[['Северный импульс','pulse'],['Тихая орбита','orbit']];
let track=0;
audio.volume=.22;
[7,14,9,20,12,25,15,8,19,23,10,14,24,11,18,8,13,6].forEach((h,i)=>{
  const line=document.createElement('i');line.style.height=h+'px';line.style.animationDelay=-i*.29+'s';$('.wave').append(line)
});
function state(on){
  deck.classList.toggle('playing',on);play.setAttribute('aria-label',on?'Пауза':'Включить музыку');
  $('#play path').setAttribute('d',on?'M5 4h5v16H5zM14 4h5v16h-5z':'M7 4v16l13-8z');
}
audio.onplaying=()=>state(true);audio.onpause=()=>state(false);
async function start(){
  try{await audio.play();$('#track').textContent=songs[track][0]}
  catch(e){if(e.name!=='AbortError'){$('#track').textContent='Аудио недоступно';state(false)}}
}
play.onclick=()=>audio.paused?start():audio.pause();
function next(){
  track=1-track; audio.src='assets/'+songs[track][1]+'.mp3';
  $('#play img').src='assets/cover'+track+'.png'; $('#track').textContent=songs[track][0];start()
}
audio.onended=next;$('#next').onclick=next;
function group(id,handler){
  const buttons=all(id+' button');
  buttons.forEach((b,i)=>b.onclick=()=>{buttons.forEach(x=>x.setAttribute('aria-pressed',x===b));handler(i,b)})
}
const slider=$('#slider'),scene=$('#scene'),before=$('#before'),after=$('#after');
slider.oninput=()=>{scene.dataset.position=slider.value;scene.style.setProperty('--x',slider.value+'%');slider.setAttribute('aria-valuetext',slider.value+'% до')};
slider.oninput();
const filters=['saturate(1.25) contrast(1.06)','brightness(1.12) saturate(.88) contrast(.93) sepia(.1)','hue-rotate(14deg) brightness(1.05) contrast(1.12)'];
let look=0;
const originalNote=$('#demoNote').textContent;
let urls=[null,null];
const filenames=['#firstName','#secondName'];
function compare(){
  const local=urls.some(Boolean), pair=local?!!urls[1]:!!(config.before&&config.after);
  before.src=urls[0]||config.before||'assets/rust.png';
  after.src=pair?(urls[1]||config.after):before.src;
  scene.classList.toggle('real',pair||!!urls[0]||!!config.before);
  after.style.filter=pair?'none':filters[look];
  $('#looks').style.display=pair?'none':'flex';
  $('#demoNote').textContent=local?(pair?(urls[0]?'Два выбранных снимка без дополнительных фильтров.':'Слева — кадр с маяком. Справа — выбранный снимок без фильтра.'):'Переключай профили, чтобы примерить эффект на своём снимке.'):(pair?config.caption:originalNote);
}
group('#looks',index=>{look=index;compare()});compare();
$('#choose').onclick=()=>{$('#uploads').hidden=!$('#uploads').hidden;$('#choose').setAttribute('aria-expanded',!$('#uploads').hidden)};
['#first','#second'].forEach((id,i)=>$(id).onchange=async e=>{
  const file=e.target.files[0];if(!file)return;
  const url=URL.createObjectURL(file), image=new Image();image.src=url;
  try{
    if(!['image/jpeg','image/webp','image/png'].includes(file.type)||file.size>25e6)throw Error();
    await image.decode();
    if(e.target.files[0]!==file){URL.revokeObjectURL(url);return}
    if(urls[i])URL.revokeObjectURL(urls[i]);urls[i]=url;$(filenames[i]).textContent=file.name;$('#msg').textContent='';compare()
  }catch{URL.revokeObjectURL(url);e.target.value='';$('#msg').textContent='Выбери PNG, JPG или WebP до 25 МБ.'}
});
$('#reset').onclick=()=>{
  filenames.forEach(id=>$(id).textContent='Файл не выбран');
  urls.filter(Boolean).forEach(url=>URL.revokeObjectURL(url));urls=[null,null];
  $('#first').value=$('#second').value=$('#msg').textContent='';slider.value=48;slider.oninput();$('#looks button').click()
};
const tools=[
 ['Профили графики','Выбери PvP, строительство, большие серверы или максимум FPS. Проверь предлагаемые изменения до записи в client.cfg.','profiles'],
 ['Мониторинг и фризы','Сравни FPS, 1% Low и пики времени кадра. На снимке показан пример разбора тестовой записи.','stalls'],
 ['Windows и сеть','Проверь нагрузку на процессор, видеокарту и память. Отдельные разделы помогают управлять фоновыми приложениями, очищать временные файлы и измерять пинг.','preview'],
 ['Карта и события','Загрузи снимок карты сервера и расставь метки. Открывай справочник РТ по номеру на карте.','map'],
 ['Калькуляторы','Сравни стоимость рейда и рассчитай расход дерева для разных печей.','calculator'],
 ['Темы и музыка','Меняй палитру интерфейса и фоновую музыку. Цвета всего экрана настраиваются отдельно во вкладке «Цвет экрана».','music']
];
tools.forEach(([title,desc])=>{
  const b=document.createElement('button'),small=document.createElement('small');b.className='option';b.textContent=title;small.textContent=desc;b.append(small);$('#choices').append(b)
});
group('#choices',i=>{$('#screen').src='assets/'+tools[i][2]+'.png';$('#screen').alt=tools[i][0]});$('#choices button').click();
const zoom=$('#zoom');
all('.shot').forEach(button=>button.onclick=()=>{const img=button.querySelector('img');$('#zoom img').src=img.src;$('#zoom img').alt=img.alt;zoom.showModal()});
zoom.onclick=()=>zoom.close();
group('#targets',(_,b)=>{
  const fps=Number(b.textContent);$('#goal').textContent=fps+' FPS';
  $('#budget').firstChild.nodeValue=(1000/fps).toFixed(2).replace('.',',')+' ';
  $('.meter').style.setProperty('--w',6000/fps+'%')
});
document.getElementById('monthly').textContent = '$' + config.monthlyUSD;

