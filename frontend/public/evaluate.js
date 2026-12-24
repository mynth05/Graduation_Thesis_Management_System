import {$,api,bind,box,date,downloads,empty,esc,icon,line,notify,pill,select,state as s} from './ui.js';
const parts=[['strengths','Ưu điểm'],['weaknesses','Hạn chế'],['questions','Câu hỏi cho sinh viên']];
// UC11, UC12: giảng viên phản biện xem hồ sơ chỉ đọc, lưu nháp và công bố đánh giá.
export async function evaluate(){
 const list=(await api('reviews')).map(x=>({...x,id:x.thesisId}));
 if(!list.length)return {html:box('',empty('Bạn chưa được phân công phản biện đồ án nào.'))};
 const id=s.reviewId=list.find(x=>x.id===s.reviewId)?.id||list[0].id;
 const base='reviews/'+id;
 const [file,mine]=await Promise.all([api(base),api(base+'/evaluation')]);
 const report=file.finalReport;
 const dossier=box('Hồ sơ đồ án',line('Đợt',`<b>${esc(list.find(x=>x.id===id).round)}</b>`)+line('Sinh viên',`<b>${esc(file.studentName)} · ${esc(file.studentCode)}</b>`)+
  line('Giảng viên hướng dẫn',`<span>${esc(file.supervisorName)}</span>`)+line('Đề tài',`<b>${esc(report?.title)}</b>`)+
  (report?`<button class="btn btn-link px-0 text-break" data-download="${base}/final-report">${icon('download')} ${esc(report.fileName)}</button>`:''))+
  box('Nhận xét của giảng viên hướng dẫn',file.comments.map(c=>`<div class="item"><b>Lần ${c.stage}</b> ${c.missingSubmission?pill('Không nộp bài','warn'):''}<p>${esc(c.content)}</p></div>`).join('')||empty('Chưa có nhận xét.'));
 const locked=mine.publishedAt||Date.parse(mine.deadline)<=Date.now();
 const status=mine.publishedAt?pill('Đã công bố '+date(mine.publishedAt),'good'):locked?pill('Đã hết hạn phản biện','warn'):mine.savedAt?pill('Bản nháp '+date(mine.savedAt),'warn'):pill('Chưa đánh giá');
 const body=locked?parts.map(([key,label])=>`<div class="item"><b>${label}</b><p>${esc(mine[key]||'Chưa nhập')}</p></div>`).join(''):
  `<form id="evaluation" class="item">${parts.map(([key,label])=>`<label>${label}<textarea name="${key}" maxlength="4000" class="form-control">${esc(mine[key])}</textarea></label>`).join('')}
  <button class="btn btn-light" value="draft">Lưu nháp</button> <button class="btn btn-primary" value="publish">Công bố</button></form>`;
 return {html:`<div class="stack">${select('assigned',list,x=>x.studentName+' · '+x.studentCode+' · '+x.round,'Đồ án phản biện',id)}
 <div class="split">${box('Đánh giá phản biện',line('Hạn phản biện',`<span>${date(mine.deadline)}</span>`)+line('Trạng thái',status)+body)}<div class="stack">${dossier}</div></div></div>`,
 mount(){
  $('#assigned').onchange=e=>{s.reviewId=e.target.value;s.render()};downloads();
  bind('#evaluation',async(data,b)=>{
   const input=Object.fromEntries(data),publish=b.value==='publish',filled=parts.filter(([key])=>input[key].trim());
   if(!filled.length)throw Error('Vui lòng nhập ít nhất một phần đánh giá.');
   if(publish&&filled.length<parts.length)throw Error('Cần nhập đủ ưu điểm, hạn chế và câu hỏi trước khi công bố.');
   if(publish&&!confirm('Sau khi công bố, bạn không thể sửa đánh giá. Tiếp tục?'))return;
   await api(base+'/evaluation'+(publish?'/publish':''),publish?'POST':'PUT',input);
   notify(publish?'Đã công bố đánh giá phản biện.':'Đã lưu nháp.');await s.render();
  });
 }};
}