import {progress} from './progress.js';
import {chat,connect} from './chat.js';
import {rounds,credits} from './rounds.js';
import {register,review} from './registration.js';
import {defense} from './defense.js';
import {reviewers} from './reviewers.js';
import {evaluate} from './evaluate.js';
import {committees} from './committees.js';
import {dossiers} from './dossiers.js';
import {grading} from './grading.js';
import {publish} from './publish.js';
import {statistics} from './statistics.js';
import {catalog} from './catalog.js';
import {accounts} from './accounts.js';
import {$,api,bind,box,date,empty,esc,icon,line,link,milestones,roundStatus,scoreWindow,notify,pill,select,state as s} from './ui.js';
const roles={Admin:'Quản trị viên',Student:'Sinh viên',Lecturer:'Giảng viên'};
const routes={
 home:['Tổng quan','grid-1x2',dashboard],
 register:['Đăng ký hướng dẫn','person-plus',register,['Student']],
 review:['Duyệt đăng ký','inbox',review,['Lecturer']],
 rounds:['Quản lý đợt','calendar3',rounds,['Admin']],
 credits:['Điều kiện tín chỉ','journal-check',credits,['Admin']],
 reviewers:['Phân công phản biện','person-badge',reviewers,['Admin']],
 committees:['Hội đồng bảo vệ','people',committees,['Admin']],
 publish:['Công bố kết quả','megaphone',publish,['Admin']],
 statistics:['Thống kê & lưu trữ','bar-chart',statistics,['Admin']],
 accounts:['Tài khoản','person-gear',accounts,['Admin']],
 catalog:['Danh mục','building',catalog,['Admin']],
 progress:['Tiến độ','clipboard-data',progress,['Student','Lecturer']],
 final:['Báo cáo cuối','file-pdf',progress,['Student','Lecturer']],
 defense:['Xác nhận bảo vệ','shield-check',defense,['Lecturer']],
 evaluate:['Phản biện','pencil-square',evaluate,['Lecturer']],
 dossiers:['Hồ sơ hội đồng','folder2-open',dossiers,['Lecturer']],
 grading:['Nhập điểm','pencil',grading,['Lecturer']],
 results:['Nhận xét & kết quả','award',progress,['Student']],
 chat:['Trao đổi','chat-dots',chat,['Student','Lecturer']],
 notices:['Thông báo','bell',notices]
};
let expiry,revision=0;
function logout(){
 document.title='Đăng nhập · Đồ án HUST';
 clearTimeout(expiry);revision++;s.hub?.stop();Object.keys(s).forEach(k=>delete s[k]);
 sessionStorage.removeItem('access');document.body.className='';history.replaceState(null,'',location.pathname);
 $('#app').replaceChildren($('#login').content.cloneNode(true));
 $('#eye').onclick=()=>{
  const input=$('[name=password]');input.type=input.type==='text'?'password':'text';
  $('#eye').setAttribute('aria-label',input.type==='password'?'Hiện mật khẩu':'Ẩn mật khẩu');
  $('#eye').innerHTML=icon(input.type==='password'?'eye':'eye-slash');
 };
 bind('#signin',async data=>{
  const login=await api('auth/login','POST',Object.fromEntries(data));
  sessionStorage.setItem('access',JSON.stringify({token:login.accessToken,expires:login.expiresAt}));
  await boot();
 });
}
async function boot(){
 const saved=JSON.parse(sessionStorage.getItem('access')||'null');
 if(!saved||Date.parse(saved.expires)<=Date.now())return logout();
 Object.assign(s,{logout,token:saved.token,render,badge});
 try{
  s.user=await api('auth/me');s.role=s.user.role;
  expiry=setTimeout(()=>{logout();notify('Phiên đã hết hạn.',true)},Date.parse(saved.expires)-Date.now());
  const initials=s.user.fullName.split(' ').slice(-2).map(n=>n[0]).join('').toUpperCase();
  $('#app').innerHTML=`<div id="shade"></div><aside><div class="brand">${icon('mortarboard-fill')} Đồ án <strong>HUST</strong></div>
  <small class="px-3 mb-2">KHÔNG GIAN LÀM VIỆC</small>
  <nav>${Object.entries(routes).filter(([,r])=>!r[3]||r[3].includes(s.role)).map(([key,r])=>`<a href="#${key}">${icon(r[1])}${r[0]}</a>`).join('')}</nav>
  <button class="logout">${icon('box-arrow-left')} Đăng xuất</button></aside>
  <div class="workspace"><header><button class="btn" id="menu" aria-label="Mở menu">${icon('list')}</button><div id="rounds"></div>
  <div class="user"><a href="#notices" id="bell" aria-label="Thông báo">${icon('bell')}<span class="count" hidden></span></a><span class="avatar">${esc(initials)}</span>
  <div><b>${esc(s.user.fullName)}</b><small>${roles[s.role]}</small></div></div></header><main id="page"></main></div>`;
  $('.logout').onclick=logout;$('#menu').onclick=()=>document.body.classList.add('open');
  $('#shade').onclick=$('nav').onclick=()=>document.body.classList.remove('open');
  if(s.role!=='Admin')connect();
  await render();
 }catch(err){logout();notify(err.message,true)}
}
// Số trên chuông là số thông báo chưa đọc, chỉ giảm khi người dùng đánh dấu đã đọc.
let counting=0;
async function badge(){
 const id=++counting,session=s.token;
 const items=await api('notifications').catch(()=>null);
 if(!items||id!==counting||s.token!==session||!$('#bell'))return;
 const unread=items.filter(n=>!n.readAt).length,count=$('#bell .count');
 count.hidden=!unread;count.textContent=unread>99?'99+':unread;
 $('#bell').setAttribute('aria-label',unread?`Thông báo, ${unread} chưa đọc`:'Thông báo');
}
async function render(){
 if(!s.user)return;
 badge();
 const id=++revision;
 const path=location.hash.slice(1)||'home';
 const route=Object.hasOwn(routes,path)?routes[path]:null;
 const target=$('#page');
 target.innerHTML='<div class="empty" role="status"><div class="spinner-border text-primary"></div><p>Đang tải…</p></div>';
 try{
  if(!route||route[3]&&!route[3].includes(s.role))throw Error('Không có quyền xem trang này.');
  document.title=route[0]+' · Đồ án HUST';
  document.querySelectorAll('nav a').forEach(a=>a.classList.toggle('active',a.hash==='#'+path));
  const rounds=await api('rounds');if(id!==revision)return;
  s.roundId=rounds.find(x=>x.id===s.roundId)?.id||rounds[0]?.id;
  $('#rounds').innerHTML=['evaluate','dossiers','grading'].includes(path)?'':['chat','notices'].includes(path)?'Tất cả các đợt':rounds.length?select('round',rounds,x=>x.name+' · '+x.academicYear,'Đợt đồ án',s.roundId):s.role==='Lecturer'?'Chưa có đợt hướng dẫn':'Chưa có đợt đồ án';
  if($('#round'))$('#round').onchange=e=>{s.roundId=e.target.value;s.thesisId=null;render()};
  s.base='rounds/'+s.roundId;
  const round=s.roundId?await api(s.base):null;if(id!==revision)return;
  s.round=round;s.path=path;
  const view=await route[2]();if(id!==revision)return;
  target.innerHTML=(path==='home'?'':`<h1 class="mb-4">${route[0]}</h1>`)+view.html;
  view.mount?.();window.scrollTo(0,0);
  return true;
 }catch(err){
  if(id!==revision)return;
  target.innerHTML=box('Không tải được trang',`<p class="mb-3">${esc(err.message)}</p><button class="btn btn-primary" id="retry">Thử lại</button>`);
  $('#retry').onclick=render;
 }
}
const noticeList=(items,manage=false)=>items.map(n=>{
 const text=n.body.replace(/\(?[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}\)?/gi,'').replace(/\s+\.$/,'.')
  .replace(/\d{4}-\d\d-\d\dT[\d:.]+(?:Z|[+-]\d\d:\d\d)/g,at=>date(at));
 const tag=n.readAt?'':pill('Chưa đọc');
 const button=manage&&!n.readAt?`<button class="btn btn-light" data-read="${n.id}">Đánh dấu đã đọc</button>`:'';
 return line(`<div>${tag}<p>${esc(text)}</p><small>${date(n.at)}</small></div>`,button);
}).join('')||empty('Chưa có thông báo.');
async function notices(){
 const items=await api('notifications');
 return {html:box('Tất cả thông báo',noticeList(items,true)),mount(){
  document.querySelectorAll('[data-read]').forEach(button=>button.onclick=async()=>{
   try{await api('notifications/'+button.dataset.read+'/read','PUT');await s.render()}
   catch(err){notify(err.message,true)}
  });
 }};
}
async function dashboard(){
 const r=s.round;
 const alerts=(await api('notifications')).filter(n=>!n.readAt);
 const upcoming=(r?.archivedAt?[]:r?.milestones||[]).filter(m=>Date.parse(m.at)>Date.now());
 const metric=(path,i,label,value,tone='')=>`<a class="box metric" href="#${path}"><span class="tile ${tone}">${icon(i)}</span><div><small>${label}</small><b>${esc(value)}</b></div></a>`;
 let cards='',action='',duties,title=r?.name||'Chưa có đợt đồ án.';
 if(s.role==='Admin'){
  const list=r?await api(s.base+'/eligibility'):[];
  cards=metric('rounds','calendar3','Trạng thái đợt',r?roundStatus(r):'Chưa tạo')+
   metric('credits','people','Sinh viên',list.length,'good')+metric('credits','exclamation-circle','Thiếu dữ liệu tín chỉ',list.filter(x=>x.needsCreditData).length,'warn');
  action=link('rounds','Quản lý đợt');
 }else if(s.role==='Student'){
  const entry=r?await api(s.base+'/eligibility/me'):null;
  const history=r?await api(s.base+'/supervision/mine'):[];
  const request=history.at(-1);
  cards=metric('register','journal-check','Tín chỉ còn lại',entry?.remainingCredits??'Chưa có')+
   metric('register','person-check','Đăng ký',request?['Chờ duyệt','Đã duyệt','Từ chối'][request.status]:'Chưa gửi','good')+
   metric('progress','calendar-event','Mốc sắp tới',upcoming.length?new Date(upcoming[0].at).toLocaleDateString('vi-VN'):'—','warn');
  action=request?.status===1?link('progress','Xem tiến độ'):link('register','Xem đăng ký');
 }else if(!r&&(duties=await Promise.all([api('grading'),api('reviews'),api('defenses')])).some(x=>x.length)){
  // Không hướng dẫn đợt nào nhưng vẫn có việc phản biện hoặc hội đồng.
  const [scores,reviews,defenses]=duties;
  const open=scores.filter(x=>!x.published&&Date.parse(x.deadline)>Date.now()&&x.scores.some(y=>y.value===null)).length;
  title='Bạn có đồ án phản biện hoặc hội đồng.';
  cards=metric('grading','pencil','Đồ án chờ nhập điểm',open,'warn')+metric('evaluate','pencil-square','Đồ án phản biện',reviews.length)+
   metric('dossiers','folder2-open','Hồ sơ hội đồng',defenses.length,'good');
  action=open?link('grading','Nhập điểm'):reviews.length?link('evaluate','Xem phản biện'):link('dossiers','Xem hồ sơ hội đồng');
 }else{
  const q=r?.quotas.find(x=>x.lecturerId===s.user.id);
  const pending=r?await api(s.base+'/supervision/pending'):[];
  cards=metric('review','inbox','Chờ duyệt',pending.length)+metric('progress','people','Đang hướng dẫn',q?.accepted??0,'good')+
   metric('review','person-plus','Còn nhận',q?q.capacity-q.accepted:0,'warn');
  action=link('review','Duyệt đăng ký');
 }
 const timeline=upcoming.slice(0,5).map(m=>{const d=new Date(m.at);return line(`<div class="d-flex align-items-center gap-3"><div class="datebox"><b>${d.getDate()}</b><small>Tháng ${d.getMonth()+1}</small></div><div><b>${milestones[m.type]}</b><br><small>${date(m.at)}</small></div></div>`)}).join('');
 return {html:`<div class="hero"><div><p class="eyebrow">TỔNG QUAN · ${roles[s.role].toUpperCase()}</p><h1>Xin chào, ${esc(s.user.fullName)}!</h1>
 <p class="mb-3">${esc(title)}</p>${action}</div></div>
 ${s.role==='Student'?'':scoreWindow(r)}<div class="grid mb-4">${cards}</div><div class="split">${box('Các mốc sắp tới',timeline||empty('Chưa có mốc sắp tới.'))}
 ${box('Thông báo chưa đọc',noticeList(alerts.slice(0,4))+link('notices','Xem tất cả'))}</div>`};
}
window.addEventListener('hashchange',render);
// Không phải thông báo nào cũng có tín hiệu trực tiếp, nên kiểm tra lại định kỳ và khi quay lại tab.
const recount=()=>{if(s.user&&!document.hidden)badge()};
setInterval(recount,30000);
document.addEventListener('visibilitychange',recount);
boot();
