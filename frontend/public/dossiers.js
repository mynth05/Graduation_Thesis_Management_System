import {api,box,date,downloads,empty,esc,icon,line,link} from './ui.js';
import {browse} from './filter.js';
// UC22: thành viên hội đồng xem hồ sơ và đánh giá phản biện đã công bố, chỉ đọc.
export async function dossiers(){
 const list=(await api('defenses')).map(x=>({...x,id:x.thesisId}));
 if(!list.length)return {html:box('',empty('Bạn chưa thuộc hội đồng bảo vệ nào.'))};
 return browse('dossierId',list,'Đồ án của hội đồng',dossierOf);
}
async function dossierOf(item){
 const base='defenses/'+item.id;
 const file=await api(base);
 const row=(label,text)=>line(label,`<b>${esc(text)}</b>`);
 const info=box('Hồ sơ đồ án',row('Đợt',item.round)+row('Sinh viên',file.studentName+' · '+file.studentCode)+row('Đề tài',file.title)+
  row('Giảng viên hướng dẫn',file.supervisorName)+row('Giảng viên phản biện',file.reviewerName)+
  row('Lịch bảo vệ',date(item.start)+' – '+date(item.end))+
  (file.fileName?`<button class="btn btn-link px-0 text-break" data-download="${base}/final-report">${icon('download')} ${esc(file.fileName)}</button>`:''));
 const review=box('Đánh giá phản biện',[['Ưu điểm',file.strengths],['Hạn chế',file.weaknesses],['Câu hỏi cho sinh viên',file.questions]]
  .map(([label,text])=>`<div class="item"><b>${label}</b><p>${esc(text)}</p></div>`).join('')+`<small>Công bố ${date(file.reviewPublishedAt)}</small>`);
 return {html:`<div class="stack"><div class="grid align-items-start">${info}${review}</div><div>${link('grading','Nhập điểm')}</div></div>`,
 mount:downloads};
}