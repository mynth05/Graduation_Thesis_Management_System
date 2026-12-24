import {$,api,bind,box,btn,empty,esc,field,line,link,milestones,roundStatus,scoreWindow,notify,pill,state as s,date} from './ui.js';
const local=at=>{const d=new Date(at);return new Date(+d-d.getTimezoneOffset()*60000).toISOString().slice(0,16)};
const save=async(path,method,data)=>{await api(path,method,data);notify('Đã lưu thay đổi.');await s.render()};
export async function rounds(){
 const r=s.round;
 const create=`<details ${r?'':'open'} class="box"><summary class="fw-bold">Tạo đợt mới</summary><form id="create" class="mt-3"><div class="grid">
 ${field('Tên đợt','name','text','maxlength="255"')}${field('Năm học','academicYear','text','placeholder="2026-2027" maxlength="32"')}</div>
 <p class="muted mb-3">Chọn đủ 12 mốc theo thứ tự tăng dần, giờ địa phương.</p>
 <div class="grid">${milestones.map((m,i)=>field(m,'m'+i,'datetime-local')).join('')}</div>${btn('Tạo đợt')}</form></details>`;
 const editable=r&&r.status!==2;
 const info=r?scoreWindow(r)+box(r.name,line(pill(roundStatus(r)),link('credits','Quản lý tín chỉ'))+
 (r.status===0?`<form id="open">${btn('Mở đợt')}</form>`:'')):'';
 const schedule=r?box('Lịch đợt',r.milestones.map(m=>editable&&Date.parse(m.at)>Date.now()?
 `<form id="m${m.type}" class="item">${field(milestones[m.type],'at','datetime-local',`value="${local(m.at)}"`)}${btn('Cập nhật mốc',true)}</form>`:
 line(esc(milestones[m.type]),date(m.at))).join('')):'';
 const quotas=r?box('Hạn mức hướng dẫn',r.quotas.map((q,i)=>`<form class="item" id="q${i}">${field(esc(q.lecturerName)+' · Đã nhận '+q.accepted,'capacity','number',`min="${q.accepted}" value="${q.capacity}" ${editable?'':'disabled'}`)}${editable?btn('Lưu hạn mức',true):''}</form>`).join('')):'';
 return {html:`<div class="stack">${create}${info}<div class="split">${schedule}${quotas}</div></div>`,mount(){
 bind('#create',async data=>{
 const marks=milestones.map((_,type)=>({type,at:new Date(data.get('m'+type)).toISOString()}));
 if(marks.some((m,i)=>i&&marks[i-1].at>=m.at))throw Error('Các mốc cần tăng dần.');
 const created=await api('rounds','POST',{name:data.get('name'),academicYear:data.get('academicYear'),milestones:marks});
 s.roundId=created.id;notify('Đã tạo đợt nháp.');await s.render();
 });
 if(!r)return;
 bind('#open',()=>save(s.base+'/open','POST'));
 r.milestones.forEach(m=>bind('#m'+m.type,data=>save(s.base+'/milestones','PUT',{type:m.type,at:new Date(data.get('at')).toISOString()})));
 r.quotas.forEach((q,i)=>bind('#q'+i,data=>save(s.base+'/quotas/'+q.lecturerId,'PUT',{capacity:Number(data.get('capacity'))})));
 }};
}
export async function credits(){
 if(!s.round)return {html:empty('Vui lòng tạo đợt trước.')};
 const list=await api(s.base+'/eligibility');
 const editable=s.round.status!==2;
 const upload=editable?box('Nhập tín chỉ từ CSV',`<form id="csv"><p class="muted mb-3">Dòng đầu tiên gồm StudentCode,RemainingCredits. Mỗi sinh viên một dòng.</p>
 ${field('Tệp CSV','file','file','accept=".csv"')}${btn('Nhập danh sách')}</form>`):'';
 const rows=list.map((x,i)=>`<form class="item" id="credit${i}">${line(`<b>${esc(x.studentCode)}</b>`,pill(x.needsCreditData?'Thiếu dữ liệu':x.isEligible?'Đủ điều kiện':'Chưa đủ điều kiện',x.isEligible?'good':'warn'))}
 ${field('Tín chỉ còn lại','count','number',`min="0" value="${x.remainingCredits??''}" ${editable?'':'disabled'}`)}${editable?btn('Lưu tín chỉ',true):''}</form>`).join('');
 return {html:`<div class="split">${box('Ngưỡng đăng ký · '+s.round.creditLimit+' tín chỉ',rows||empty('Chưa có sinh viên.'))}${upload}</div>`,mount(){
 bind('#csv',data=>save(s.base+'/credits','POST',data));
 list.forEach((x,i)=>bind('#credit'+i,data=>save(s.base+'/credits/'+x.studentId,'PUT',{remainingCredits:Number(data.get('count'))})));
 }};
}
