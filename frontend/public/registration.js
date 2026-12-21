import {api,bind,box,btn,empty,esc,line,pill,state as s,notify,date} from './ui.js';
export async function register(){
 if(!s.round)return {html:empty('Bạn chưa thuộc đợt đồ án nào.')};
 const root=s.base+'/supervision';
 const [check,history]=await Promise.all([api(s.base+'/eligibility/me'),api(root+'/mine')]);
 const status=history.at(-1)?.status;
 const open=s.round.status===1&&Date.parse(s.round.milestones[0].at)<=Date.now()&&Date.now()<Date.parse(s.round.milestones[1].at);
 const reason=!check.isEligible?(check.needsCreditData?'Liên hệ quản trị để bổ sung tín chỉ.':'Số tín chỉ còn lại vượt ngưỡng.'):
   status===0?'Đang chờ giảng viên duyệt.':status===1?'Bạn đã có giảng viên hướng dẫn.':!open?'Ngoài thời gian đăng ký.':'';
 const options=reason?[]:await api(root+'/lecturers');
 const entry=box('Điều kiện làm đồ án',line(`<b>${esc(check.studentCode)}</b>`,pill(check.isEligible?'Đủ điều kiện':'Chưa đủ điều kiện',check.isEligible?'good':'warn'))+
 line('Tín chỉ còn lại',`<b>${check.remainingCredits??'Chưa nhập'} / ${check.creditLimit}</b>`)+line('Hạn đăng ký',date(s.round.milestones[1].at)));
 const form=reason||!options.length?empty(reason||'Không còn giảng viên có thể nhận sinh viên.'):
 `<form id="register"><label>Giảng viên hướng dẫn<select required name="lecturerId" class="form-select"><option value="">Chọn giảng viên</option>${options.map(x=>`<option value="${x.id}">${esc(x.name)} · ${esc(x.department)} · Còn ${x.remaining} suất</option>`).join('')}</select></label>
 <label>Lời nhắn<textarea name="message" class="form-control" placeholder="Giới thiệu hướng đề tài bạn quan tâm"></textarea></label>${btn('Gửi đăng ký')}</form>`;
 const log=history.toReversed().map(x=>line(`<div><b>${esc(x.lecturerName)}</b><p>${esc(x.rejectionReason??x.message)}</p><small>${date(x.createdAt)}</small></div>`,pill(['Chờ duyệt','Đã duyệt','Từ chối'][x.status],x.status===1?'good':'warn'))).join('');
 return {html:`<div class="split"><div class="stack">${box('Đăng ký hướng dẫn',form)}${box('Lịch sử đăng ký',log||empty('Bạn chưa gửi đăng ký.'))}</div>${entry}</div>`,
 mount(){bind('#register',async data=>{await api(root+'/requests','POST',Object.fromEntries(data));notify('Đã gửi đăng ký.');await s.render()})}};
}
export async function review(){
 if(!s.round)return {html:empty('Chưa có đợt hướng dẫn.')};
 const root=s.base+'/supervision';
 const list=await api(root+'/pending');
 return {html:`<div class="stack">${list.map(x=>box(x.studentName+' · '+x.studentCode,
 `<small>${date(x.createdAt)}</small><p class="my-3">${esc(x.message||'Không có lời nhắn.')}</p>
 <form id="decision-${x.id}"><label>Lý do nếu từ chối<input name="reason" class="form-control"></label>
 <button class="btn btn-primary" value="approve">Duyệt hướng dẫn</button> <button class="btn btn-outline-danger" value="reject">Từ chối</button></form>`)).join('')||box('',empty('Không có đăng ký chờ duyệt.'))}</div>`,
 mount(){for(const x of list)bind('#decision-'+x.id,async(data,b)=>{
 const reason=data.get('reason').trim();
 if(b.value==='reject'&&!reason)throw Error('Vui lòng nhập lý do từ chối.');
 await api(root+'/requests/'+x.id+'/'+b.value,'POST',b.value==='reject'?{reason}:undefined);
 notify(b.value==='reject'?'Đã từ chối đăng ký.':'Đã duyệt và tạo đồ án cùng phòng trao đổi.');await s.render();
 })}};
}
