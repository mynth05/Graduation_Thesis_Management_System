import {api,bind,box,btn,date,empty,esc,field,line,notify,state as s} from './ui.js';
const roles=['Chủ tịch','Thư ký','Ủy viên'];
const minute=60000;
const local=ms=>new Date(ms-new Date(ms).getTimezoneOffset()*minute).toISOString().slice(0,16);
// UC13: quản trị lập hội đồng ba người và xếp lịch cho các đồ án đã có đánh giá phản biện.
export async function committees(){
 if(!s.round)return {html:box('',empty('Chưa có đợt đồ án.'))};
 const [list,lecturers]=await Promise.all([api(s.base+'/committees/ready'),api(s.base+'/reviewers')]);
 const from=s.round.milestones[7].at,to=s.round.milestones[9].at;
 // Ô nhập chỉ chính xác đến phút nên làm tròn lên để không sớm hơn hạn phản biện.
 const min=Math.ceil(Math.max(Date.parse(from),Date.now()+minute)/minute)*minute,max=Date.parse(to);
 const range=`min="${local(min)}" max="${local(max)}"`;
 const people=roles.map((role,i)=>`<label>${role}<select required name="role${i}" class="form-select"><option value="">Chọn giảng viên</option>${lecturers.map(l=>`<option value="${l.lecturerId}">${esc(l.fullName)} · ${esc(l.department)}</option>`).join('')}</select></label>`).join('');
 const theses=list.map(x=>`<label class="item d-flex gap-3"><input type="checkbox" name="thesis" value="${x.thesisId}" class="form-check-input"><span><b>${esc(x.studentName)} · ${esc(x.studentCode)}</b><br><small>Hướng dẫn: ${esc(x.supervisorName)} · Phản biện: ${esc(x.reviewerName)}</small></span></label>`).join('');
 const form=!list.length?empty('Không có đồ án chờ xếp hội đồng.'):min>=max?empty('Đã hết thời gian xếp lịch bảo vệ.'):
  `<form id="committee"><div class="split"><div><h3>Đồ án bảo vệ</h3>${theses}</div><div><h3>Thời gian và thành viên</h3>
  ${field('Bắt đầu','start','datetime-local',`${range} value="${local(min)}"`)}${field('Kết thúc','end','datetime-local',`${range} value="${local(Math.min(min+120*minute,max))}"`)}
  ${people}${btn('Lập hội đồng')}</div></div></form>`;
 return {html:`<div class="stack">${box('',line('Khung giờ được xếp',`<b>${date(from)} – ${date(to)}</b>`))}${box('Lập hội đồng mới',form)}</div>`,
 mount(){
  bind('#committee',async data=>{
   const thesisIds=data.getAll('thesis');
   const members=roles.map((_,role)=>({lecturerId:data.get('role'+role),role}));
   const start=new Date(data.get('start')),end=new Date(data.get('end'));
   if(!thesisIds.length)throw Error('Vui lòng chọn ít nhất một đồ án.');
   if(new Set(members.map(m=>m.lecturerId)).size<roles.length)throw Error('Ba thành viên hội đồng phải là ba giảng viên khác nhau.');
   if(end<=start)throw Error('Giờ kết thúc phải sau giờ bắt đầu.');
   const made=await api(s.base+'/committees','POST',{start:start.toISOString(),end:end.toISOString(),members,thesisIds});
   notify('Đã lập hội đồng cho '+made.thesisIds.length+' đồ án, bắt đầu '+date(made.start)+'.');await s.render();
  });
 }};
}