import {api,bind,box,btn,date,empty,esc,line,notify,state as s} from './ui.js';
// UC10: quản trị phân công giảng viên phản biện cho đồ án đủ điều kiện bảo vệ.
export async function reviewers(){
 if(!s.round)return {html:box('',empty('Chưa có đợt đồ án.'))};
 const [list,lecturers]=await Promise.all([api(s.base+'/reviews/waiting'),api(s.base+'/reviewers')]);
 const due=s.round.milestones[7].at;
 const card=x=>{
  const options=lecturers.filter(l=>l.lecturerId!==x.supervisorId);
  const form=Date.parse(due)<=Date.now()?empty('Đã hết hạn phản biện.'):!options.length?empty('Chưa có giảng viên phù hợp.'):
   `<form id="assign-${x.thesisId}" class="item"><label>Giảng viên phản biện<select required name="reviewerId" class="form-select"><option value="">Chọn giảng viên</option>${options.map(l=>`<option value="${l.lecturerId}">${esc(l.fullName)} · ${esc(l.department)}</option>`).join('')}</select></label>${btn('Phân công')}</form>`;
  return box(x.studentName+' · '+x.studentCode,line('Đề tài',`<b>${esc(x.title)}</b>`)+line('Giảng viên hướng dẫn',`<span>${esc(x.supervisorName)}</span>`)+
   line('Đủ điều kiện từ',`<span>${date(x.eligibleAt)}</span>`)+form);
 };
 return {html:`<div class="stack">${box('',line('Hạn phản biện',`<b>${date(due)}</b>`))}${list.map(card).join('')||box('',empty('Không có đồ án chờ phân công phản biện.'))}</div>`,
 mount(){
  for(const x of list)bind('#assign-'+x.thesisId,async data=>{
   const result=await api('theses/'+x.thesisId+'/reviewer','POST',Object.fromEntries(data));
   notify('Đã phân công '+result.reviewerName+' và mở phòng trao đổi với sinh viên.');await s.render();
  });
 }};
}