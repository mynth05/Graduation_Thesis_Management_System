import {api,bind,box,btn,date,dateField,empty,esc,field,line,notify,pill,readDate,state as s} from './ui.js';
const types=['Hướng dẫn','Phản biện','Bảo vệ'];
const show=value=>value===null?'—':value.toLocaleString('vi-VN',{minimumFractionDigits:1,maximumFractionDigits:1});
// UC15: quản trị xem bảng điểm, công bố, mở lại hạn khi thiếu điểm và hiệu chỉnh sau công bố.
export async function publish(){
 if(!s.round)return {html:box('',empty('Chưa có đợt đồ án.'))};
 const root=s.base+'/results',list=await api(root);
 if(!list.length)return {html:box('',empty('Chưa có đồ án nào được xếp hội đồng trong đợt này.'))};
 const deadline=s.round.scoreEntryReopenedUntil||s.round.milestones[9].at;
 const over=Date.parse(deadline)<=Date.now(),archived=!!s.round.archivedAt;
 const ready=list.filter(x=>!x.published&&!x.missing.length),missing=list.filter(x=>!x.published&&x.missing.length);
 const state=x=>x.published?pill('Đã công bố','good'):x.missing.length?pill('Thiếu điểm','warn'):pill('Đủ điểm');
 const table=`<div class="table-responsive"><table class="table align-middle mb-0"><thead><tr><th>Sinh viên</th>${types.map(t=>`<th>${t}</th>`).join('')}<th>Tổng hợp</th><th>Trạng thái</th></tr></thead><tbody>${
  list.map(x=>`<tr><td><b>${esc(x.studentName)}</b><br><small>${esc(x.studentCode)}</small></td>${[x.supervisor,x.reviewer,x.defense].map(v=>`<td>${show(v)}</td>`).join('')}<td><b>${show(x.total)}</b></td><td>${state(x)}</td></tr>`).join('')}</tbody></table></div>`;
 const action=archived?empty('Đợt đã lưu trữ, kết quả chỉ để xem.'):!over?empty('Công bố được sau hạn nhập điểm.'):
  ready.length?`<form id="publish"><p class="mb-3">Có ${ready.length} đồ án đủ điểm. Sinh viên sẽ nhận thông báo và điểm bị khóa.</p>${btn('Công bố kết quả')}</form>`:empty('Không có đồ án đủ điểm chờ công bố.');
 const lacking=missing.length?box('Điểm còn thiếu',missing.map(x=>line(`<b>${esc(x.studentName)}</b>`,`<span>${x.missing.map(m=>types[m.type]+': '+esc(m.examinerName)).join('<br>')}</span>`)).join('')+
  (over&&!archived?`<form id="reopen" class="item">${dateField('Hạn nhập điểm mới','until')}<label>Lý do<textarea required name="reason" maxlength="1000" class="form-control"></textarea></label>${btn('Mở lại hạn nhập điểm')}</form>`:'')):'';
 const fixes=archived||s.round.status!==1?'':list.filter(x=>x.published).map(x=>`<details class="box"><summary class="fw-bold">Hiệu chỉnh điểm · ${esc(x.studentName)}</summary><form id="fix-${x.thesisId}" class="mt-3">
  <label>Điểm cần sửa<select required name="score" class="form-select">${x.scores.map((c,i)=>`<option value="${i}">${types[c.type]} · ${esc(c.examinerName)} · ${show(c.value)}</option>`).join('')}</select></label>
  ${field('Điểm mới, thang 0–10','value','number','min="0" max="10" step="0.1"')}<label>Lý do<textarea required name="reason" class="form-control"></textarea></label>${btn('Lưu hiệu chỉnh')}</form></details>`).join('');
 return {html:`<div class="stack">${box('Bảng điểm',line('Hạn nhập điểm',`<span>${date(deadline)}</span>`)+table)}${box('Công bố',action)}${lacking}${fixes}</div>`,
 mount(){
  bind('#publish',async()=>{
   if(!confirm(`Công bố kết quả của ${ready.length} đồ án? Sau đó chỉ có thể hiệu chỉnh kèm lý do.`))return;
   await api(root+'/publish','POST',{});notify(`Đã công bố ${ready.length} kết quả.`);await s.render();
  });
  bind('#reopen',async data=>{
   const until=readDate(data.get('until'));
   if(until<=new Date())throw Error('Hạn mới phải ở tương lai.');
   try{await api(root+'/reopen','POST',{until:until.toISOString(),reason:data.get('reason')})}
   catch(err){throw err.status===403?Error('Chỉ quản trị viên quản lý toàn bộ sinh viên của đợt mới được mở lại hạn nhập điểm.'):err}
   notify('Đã mở lại hạn và báo cho giảng viên còn thiếu điểm.');await s.render();
  });
  for(const x of list)bind('#fix-'+x.thesisId,async data=>{
   const score=x.scores[data.get('score')];
   const row=await api(root+'/'+x.thesisId+'/corrections','POST',{type:score.type,examinerId:score.examinerId,value:Number(data.get('value')),reason:data.get('reason')});
   notify('Đã hiệu chỉnh, điểm tổng hợp mới là '+show(row.total)+'.');await s.render();
  });
 }};
}