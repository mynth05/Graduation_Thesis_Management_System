import {api,bind,box,btn,date,empty,esc,field,line,notify,pill,state as s} from './ui.js';
const types=[['Supervisor','Điểm hướng dẫn'],['Reviewer','Điểm phản biện'],['Defense','Điểm bảo vệ']];
const show=value=>value.toLocaleString('vi-VN',{minimumFractionDigits:1,maximumFractionDigits:1});
// UC14: giảng viên nhập và sửa điểm theo đúng vai trò của mình trên từng đồ án.
export async function grading(){
 const [list,panels]=await Promise.all([api('grading'),api('defenses')]);
 const card=x=>{
  const ends=panels.find(p=>p.thesisId===x.thesisId)?.end;
  const closed=x.published||Date.parse(x.deadline)<=Date.now();
  const part=score=>{
   const [type,label]=types[score.type],saved=score.value!==null;
   const status=line(`<b>${label}</b>`,saved?pill(show(score.value),'good'):pill('Chưa nhập','warn'));
   if(closed)return status;
   if(type==='Defense'&&ends&&Date.parse(ends)>Date.now())return status+`<small>Nhập được sau buổi bảo vệ, từ ${date(ends)}.</small>`;
   const comment=type==='Defense'?`<label>Nhận xét${saved?' (nhập lại khi sửa điểm)':''}<textarea required name="comment" maxlength="2000" class="form-control"></textarea></label>`:'';
   return status+`<form id="score-${type}-${x.thesisId}">${field('Điểm, thang 0–10','value','number',`min="0" max="10" step="0.1" value="${score.value??''}"`)}${comment}${btn(saved?'Sửa điểm':'Lưu điểm',saved)}</form>`;
  };
  return box(x.studentName+' · '+x.studentCode,line('Đợt',`<b>${esc(x.round)}</b>`)+line('Đề tài',`<b>${esc(x.title??'Chưa có')}</b>`)+line('Hạn nhập điểm',`<span>${date(x.deadline)}</span>`)+
   (closed?line('Trạng thái',pill(x.published?'Đã công bố kết quả':'Đã hết hạn nhập điểm','warn')):'')+x.scores.map(part).join(''));
 };
 return {html:`<div class="grid align-items-start">${list.map(card).join('')||box('',empty('Bạn chưa có đồ án nào cần nhập điểm.'))}</div>`,
 mount(){
  for(const x of list)for(const score of x.scores){
   const [type]=types[score.type];
   bind(`#score-${type}-${x.thesisId}`,async data=>{
    const saved=await api('grading/'+x.thesisId+'/'+type,'PUT',{value:Number(data.get('value')),comment:data.get('comment')});
    notify('Đã lưu điểm '+show(saved.value)+'.'+(type==='Defense'?` Hội đồng đã có ${saved.defenseSheets}/3 phiếu.`:''));await s.render();
   });
  }
 }};
}