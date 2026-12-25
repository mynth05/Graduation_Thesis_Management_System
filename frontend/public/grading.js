import {filterBar} from './filter.js';
import {api,bind,box,btn,date,empty,esc,field,line,notify,pill,state as s} from './ui.js';
const types=[['Supervisor','Điểm hướng dẫn'],['Reviewer','Điểm phản biện'],['Defense','Điểm bảo vệ']];
const show=value=>value.toLocaleString('vi-VN',{minimumFractionDigits:1,maximumFractionDigits:1});
// UC14: giảng viên nhập và sửa điểm theo đúng vai trò của mình trên từng đồ án.
export async function grading(){
 const [items,panels]=await Promise.all([api('grading'),api('defenses')]);
 const isClosed=x=>x.published||Date.parse(x.deadline)<=Date.now();
 // Còn hạn mà thiếu điểm lên đầu, rồi còn hạn đã đủ điểm, cuối cùng là hết hạn. Còn hạn thì hạn gần xếp trước.
 const rank=x=>isClosed(x)?2:x.scores.some(y=>y.value===null)?0:1;
 const list=items.sort((a,b)=>rank(a)-rank(b)||(rank(a)===2?-1:1)*(Date.parse(a.deadline)-Date.parse(b.deadline)));
 if(!list.length)return {html:box('',empty('Bạn chưa có đồ án nào cần nhập điểm.'))};
 const bar=filterBar(list);
 const card=x=>{
  const ends=panels.find(p=>p.thesisId===x.thesisId)?.end;
  const closed=isClosed(x);
  const part=score=>{
   const [type,label]=types[score.type],saved=score.value!==null;
   const status=line(`<b>${label}</b>`,saved?pill(show(score.value),'good'):pill('Chưa nhập','warn'));
   if(closed)return status;
   if(type==='Defense'&&ends&&Date.parse(ends)>Date.now())return status+`<small>Nhập được sau buổi bảo vệ, từ ${date(ends)}.</small>`;
   const comment=type==='Defense'?`<label>Nhận xét${saved?' (nhập lại khi sửa điểm)':''}<textarea required name="comment" maxlength="2000" class="form-control"></textarea></label>`:'';
   return status+`<form id="score-${type}-${x.thesisId}">${field('Điểm, thang 0–10','value','number',`min="0" max="10" step="0.1" value="${score.value??''}"`)}${comment}${btn(saved?'Sửa điểm':'Lưu điểm',saved)}</form>`;
  };
  return box(x.studentName+' · '+x.studentCode,line('Đợt',`<b>${esc(x.round)}</b>`)+line('Đề tài',`<b>${esc(x.title??'Chưa có')}</b>`)+line('Hạn nhập điểm',`<span>${date(x.deadline)}</span>`)+
   line('Trạng thái',closed?pill(x.published?'Đã công bố kết quả':'Đã hết hạn nhập điểm','warn'):pill('Còn hạn nhập điểm','good'))+x.scores.map(part).join(''));
 };
 return {html:`<div class="stack">${bar.html}<div class="grid align-items-start">${list.map(x=>`<div data-thesis="${x.thesisId}">${card(x)}</div>`).join('')}</div></div>`,
 mount(){
  // Chỉ ẩn hoặc hiện thẻ nên điểm đang gõ dở không mất.
  bar.mount(found=>{for(const x of list)document.querySelector(`[data-thesis="${x.thesisId}"]`).hidden=!found.includes(x)});
  for(const x of list)for(const score of x.scores){
   const [type]=types[score.type];
   bind(`#score-${type}-${x.thesisId}`,async data=>{
    const saved=await api('grading/'+x.thesisId+'/'+type,'PUT',{value:Number(data.get('value')),comment:data.get('comment')});
    notify('Đã lưu điểm '+show(saved.value)+'.'+(type==='Defense'?` Hội đồng đã có ${saved.defenseSheets}/3 phiếu.`:''));await s.render();
   });
  }
 }};
}