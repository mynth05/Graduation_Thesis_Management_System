import {$,api,bind,box,btn,date,downloads,empty,esc,field,icon,line,link,notify,pill,select,state as s} from './ui.js';
const show=c=>c?`<div class="item">${pill(c.published?'Đã công bố':'Bản nháp',c.published?'good':'warn')}
 ${c.missingSubmission?pill('Không nộp bài','warn'):''}<p class="mt-2">${esc(c.content)}</p></div>`:empty('Chưa có nhận xét công bố.');
export async function progress(){
 const student=s.role==='Student';
 const list=(await api('theses')).filter(x=>x.roundId===s.roundId);
 if(!list.length)return {html:box('',empty('Chưa có đồ án trong đợt này.')+link(student?'register':'review','Xem đăng ký'))};
 const id=s.thesisId=list.find(x=>x.id===s.thesisId)?.id||list[0].id;
 const base='theses/'+id;
 const picker=select('thesis',list,x=>x.student+' · '+x.round,'Đồ án',id);
 let html='',limit=0;
 if(s.path==='results'){
  const data=await api(base+'/published');
  const scores=data.outcome?.scores;
  html=`<div class="grid">${box('Tiến độ lần 1',show(data.first))}${box('Tiến độ lần 2',show(data.second))}</div>`+
   box('Đánh giá phản biện',data.outcome?.review?`<div class="text-break" style="white-space:pre-wrap">${esc(data.outcome.review)}</div>`:empty('Chưa có đánh giá công bố.'))+
   box('Kết quả',scores?['Hướng dẫn','Phản biện','Hội đồng','Tổng hợp'].map((name,i)=>line(name,`<b>${[scores.supervisor,scores.reviewer,scores.defense,scores.total][i].toLocaleString('vi-VN',{minimumFractionDigits:1,maximumFractionDigits:1})}</b>`)).join(''):empty('Chưa có điểm được công bố.'));
 }else{
  const data=await api(base);
  limit=data.maxPdfBytes;
  const size=(limit/1048576).toLocaleString('vi-VN',{maximumFractionDigits:3});
  const versions=items=>items.length?items.toReversed().map((x,i)=>`<div class="item">
  ${line(`<b>Phiên bản ${x.version}</b>`,i?'':pill('Chính thức','good'))}
  <p>${esc(x.summary??x.title)}</p><small>${date(x.at)} · ${Math.ceil(x.bytes/1024)} KB</small><br>
  <button class="btn btn-link px-0 text-break" data-download="${base}/submissions/${x.id}/file">${icon('download')} ${esc(x.fileName)}</button></div>`).join(''):empty('Chưa có bài nộp.');
  const form=(n,again)=>`<form id="submit${n}" class="item">
   ${n==='final'?field('Tên đề tài chính thức','title'):'<label>Tóm tắt công việc<textarea required name="summary" class="form-control"></textarea></label>'}
   ${field(n==='final'?`Báo cáo PDF · tối đa ${size} MB`:'Tệp báo cáo · PDF hoặc TXT','file','file',n==='final'?'accept=".pdf"':'accept=".pdf,.txt"')}
   ${btn(again?'Nộp phiên bản mới':'Nộp báo cáo')}</form>`;
  if(s.path==='final'){
   const due=s.round.milestones[6].at;
   const ready=data.stages.every(stage=>stage.comment?.published);
   html=box('Báo cáo cuối cùng',line('Hạn nộp',date(due))+versions(data.finalReports)+
    (student?(Date.parse(due)<=Date.now()?pill('Đã hết hạn','warn'):ready?(data.canSubmitFinal?form('final',data.finalReports.length):pill('Đã khóa nộp báo cáo cuối','warn')):empty('Cần nhận xét đã công bố của cả hai đợt tiến độ.')):''));
  }else{
   html=`<div class="grid align-items-start">${data.stages.map(stage=>{
    const n=stage.number,c=stage.comment;
    let actions='';
    if(!c?.published){
     if(student)actions=Date.now()<Date.parse(stage.due)?form(n,stage.versions.length):pill('Đã khóa nộp','warn');
     // Chưa có bài và còn hạn nộp thì chỉ lưu nháp, tránh khóa bài của sinh viên.
     else actions=Date.now()<Date.parse(stage.commentDue)?`<form id="comment${n}" class="item">
      <label>Nhận xét lần ${n}<textarea name="content" required class="form-control">${esc(c?.content)}</textarea></label>
      <button class="btn btn-light" value="draft">Lưu nháp</button> ${stage.versions.length||Date.parse(stage.due)<=Date.now()?'<button class="btn btn-primary" value="publish">Công bố</button>':'<p class="muted mt-2">Sinh viên chưa nộp. Công bố được sau hạn nộp hoặc khi có bài.</p>'}</form>`:pill('Đã hết hạn nhận xét','warn');
    }
    return box('Tiến độ lần '+n,line('Hạn nộp',date(stage.due))+line('Hạn nhận xét',date(stage.commentDue))+
      versions(stage.versions)+(c?show(c):'')+actions);
   }).join('')}</div>`+`<div>${link('final','Báo cáo cuối')}</div>`;
  }
 }
 return {html:`<div class="stack">${picker}${html}</div>`,mount(){
  $('#thesis').onchange=e=>{s.thesisId=e.target.value;s.render()};downloads();
  for(const n of [1,2,'final']){
   bind('#submit'+n,async data=>{
    const file=data.get('file');if(!file.size)throw Error('Tệp rỗng.');
    if(n==='final'&&file.size>limit)throw Error('Báo cáo vượt dung lượng cho phép của đợt.');
    await api(base+(n==='final'?'/final':'/stages/'+n+'/submissions'),'POST',data);
    notify('Đã lưu phiên bản mới.');await s.render();
   });
   bind('#comment'+n,async(data,b)=>{
    if(b.value==='publish'&&!confirm('Sau khi công bố, bạn không thể sửa nhận xét và sinh viên không thể nộp lại. Tiếp tục?'))return;
    await api(base+'/stages/'+n+'/'+b.value,b.value==='draft'?'PUT':'POST',Object.fromEntries(data));
    notify(b.value==='draft'?'Đã lưu nháp.':'Đã công bố.');await s.render();
   });
  }
 }};
}
