import {api,bind,box,btn,date,downloads,empty,esc,icon,line,notify,pill,roundStatus,state as s} from './ui.js';
const number=value=>value.toLocaleString('vi-VN',{maximumFractionDigits:2});
const table=(heads,rows)=>`<div class="table-responsive"><table class="table align-middle mb-0"><thead><tr>${heads.map(h=>`<th>${h}</th>`).join('')}</tr></thead><tbody>${
 rows.map(row=>`<tr>${row.map(cell=>`<td>${esc(cell)}</td>`).join('')}</tr>`).join('')}</tbody></table></div>`;
// UC20: quản trị xem, xuất thống kê, kết thúc đồ án dở dang và lưu trữ đợt.
export async function statistics(){
 if(!s.round)return {html:box('',empty('Chưa có đợt đồ án.'))};
 const root=s.base,data=await api(root+'/statistics');
 const archived=!!data.archivedAt,due=s.round.milestones[10].at,finished=Date.parse(due)<=Date.now();
 const metric=(label,value)=>`<div class="box metric"><div><small>${label}</small><b>${value===null?'—':number(value)}</b></div></div>`;
 const cards=[['Sinh viên',data.students],['Đủ điều kiện tín chỉ',data.eligible],['Có giảng viên hướng dẫn',data.supervised],['Đã nộp báo cáo cuối',data.finalSubmitted],
  ['Đủ điều kiện bảo vệ',data.defenseEligible],['Không được bảo vệ (0 điểm)',data.refused],['Đã công bố kết quả',data.published],['Điểm trung bình',data.scores.some(x=>x.count)?data.averageScore:null]].map(x=>metric(...x)).join('');
 const stages=box('Tiến độ',table(['Lần','Đã nộp','Chưa nộp','Nhận xét quá hạn'],data.stages.map((x,i)=>['Lần '+(i+1),x.submitted,x.notSubmitted,x.lateComments])));
 const top=Math.max(...data.scores.map(x=>x.count));
 const chart=top?`<div class="chart" aria-hidden="true">${data.scores.map(x=>`<small>${esc(x.label)}</small><svg viewBox="0 0 100 10" preserveAspectRatio="none"><rect width="${x.count/top*100}" height="10"/></svg><b>${x.count}</b>`).join('')}</div>`:empty('Chưa có đồ án nào có điểm cuối.');
 const scores=box('Phân bố điểm',chart+table(['Khoảng điểm','Số đồ án'],data.scores.map(x=>[x.label,x.count])));
 const lecturers=box('Giảng viên hướng dẫn',data.lecturers.length?table(['Giảng viên','Số sinh viên','Hạn mức'],data.lecturers.map(x=>[x.name,x.students,x.capacity])):empty('Chưa có hạn mức hướng dẫn.'));
 const waiting=archived||!data.unsettled.length?'':box('Đồ án chưa có kết quả cuối',data.unsettled.map(x=>`<div class="item"><b>${esc(x.studentName)} · ${esc(x.studentCode)}</b>${
  !x.canClose?'<p>Đã xếp hội đồng, cần công bố kết quả.</p>':!finished?'<p>Đang thực hiện.</p>':
  `<form id="close-${x.thesisId}" class="mt-2"><label>Lý do kết thúc<textarea required name="reason" maxlength="1000" class="form-control"></textarea></label><button class="btn btn-outline-danger">Kết thúc đồ án, tính 0 điểm</button></form>`}</div>`).join(''));
 const status=line('Trạng thái',pill(archived?'Đã lưu trữ '+date(data.archivedAt):roundStatus(s.round),archived?'good':''));
 const action=archived?'<p class="muted">Hồ sơ, tin nhắn và điểm của đợt chỉ còn đọc được.</p>':!finished?`<p class="muted">Lưu trữ được sau mốc công bố kết quả, ${date(due)}.</p>`:
  data.unsettled.length?'<p class="muted">Cần xử lý hết đồ án chưa có kết quả trước khi lưu trữ.</p>':`<form id="archive"><p class="mb-3">Sau khi lưu trữ, toàn bộ dữ liệu của đợt chỉ còn đọc được.</p>${btn('Lưu trữ đợt')}</form>`;
 return {html:`<div class="stack"><div class="grid">${cards}</div><div class="grid align-items-start">${stages}${scores}${lecturers}</div>${waiting}
 <div class="grid align-items-start">${box('Xuất dữ liệu',`<button class="btn btn-light" data-download="${root}/statistics/export">${icon('download')} thong-ke.csv</button>`)}${box('Lưu trữ',status+action)}</div></div>`,
 mount(){
  downloads();
  bind('#archive',async()=>{
   if(!confirm('Lưu trữ đợt này? Thao tác không thể hoàn tác.'))return;
   await api(root+'/archive','POST');notify('Đã lưu trữ đợt.');await s.render();
  });
  for(const x of data.unsettled)bind('#close-'+x.thesisId,async form=>{
   if(!confirm('Kết thúc đồ án của '+x.studentName+'? Đồ án sẽ tính 0 điểm và không mở lại được.'))return;
   await api(root+'/theses/'+x.thesisId+'/close','POST',{reason:form.get('reason')});
   notify('Đã kết thúc đồ án và báo cho sinh viên.');await s.render();
  });
 }};
}