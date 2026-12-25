export const $=s=>document.querySelector(s);
export const esc=value=>String(value??'').replace(/[&<>"']/g,c=>'&#'+c.charCodeAt(0)+';');
export const icon=name=>`<i class="bi bi-${name}" aria-hidden="true"></i>`;
export const date=value=>new Date(value).toLocaleString('vi-VN',{dateStyle:'short',timeStyle:'short'});
export const pill=(text,type='')=>`<span class="pill ${type}">${esc(text)}</span>`;
export const box=(title,body)=>`<section class="box">${title?`<h2>${esc(title)}</h2>`:''}${body}</section>`;
export const empty=msg=>`<p class="empty">${esc(msg)}</p>`;
// Chữ trần ở hai vế sẽ dính vào nhau trong flex, nên bọc vế phải lại.
export const line=(left,right='')=>`<div class="line item">${left}${right&&!right.startsWith('<')?`<span>${right}</span>`:right}</div>`;
export const btn=(text,light=false)=>`<button class="btn btn-${light?'light':'primary'}">${text}</button>`;
export const link=(path,text)=>`<a class="btn btn-light" href="#${path}">${text} ${icon('arrow-right')}</a>`;
export const field=(label,name,type='text',attrs='')=>`<label>${label}<input class="form-control" name="${name}" type="${type}" required ${attrs}></label>`;
// Ô ngày giờ dạng chữ để máy nào cũng hiện ngày/tháng/năm, không theo ngôn ngữ trình duyệt.
const two=n=>String(n).padStart(2,'0');
export const dateText=value=>{const d=new Date(value);return `${two(d.getDate())}/${two(d.getMonth()+1)}/${d.getFullYear()} ${two(d.getHours())}:${two(d.getMinutes())}`};
export const dateField=(label,name,value)=>`<label>${label}<span class="date-field"><input class="form-control" name="${name}" type="text" required data-date pattern="\\d{1,2}/\\d{1,2}/\\d{4} \\d{1,2}:\\d{2}" maxlength="16" autocomplete="off" placeholder="ngày/tháng/năm giờ:phút" value="${value===undefined?'':dateText(value)}">
 <button type="button" class="btn btn-light" data-pick aria-label="Mở lịch chọn ngày giờ">${icon('calendar3')}</button><input type="datetime-local" tabindex="-1" aria-hidden="true"></span></label>`;
export function readDate(text){
 const [day,month,year,hour,min]=text.split(/[/ :]/).map(Number),d=new Date(year,month-1,day,hour,min);
 if(d.getFullYear()!==year||d.getMonth()!==month-1||d.getDate()!==day||d.getHours()!==hour||d.getMinutes()!==min)throw Error(`Ngày giờ ${text} không có thật. Hãy nhập như 10/02/2027 08:00.`);
 return d;
}
// Nút lịch mở bảng chọn của trình duyệt qua một ô ẩn, chọn xong thì điền vào ô chữ.
document.addEventListener('click',e=>{
 const button=e.target.closest('[data-pick]');if(!button)return;
 const text=button.previousElementSibling,native=button.nextElementSibling;
 native.value='';
 try{if(text.value&&!text.validity.patternMismatch){const d=readDate(text.value);native.valueAsNumber=+d-d.getTimezoneOffset()*60000}}catch{/* ngày sai thì mở lịch trống */}
 if(typeof native.showPicker!=='function'){
  text.focus();notify('Hãy nhập ngày/tháng/năm giờ:phút trực tiếp vào ô.');
  return;
 }
 native.showPicker();
});
document.addEventListener('input',e=>{
 if(!e.target.matches('.date-field [type=datetime-local]')||!e.target.value)return;
 const text=e.target.parentElement.querySelector('[data-date]');
 text.value=dateText(e.target.value);text.setCustomValidity('');
});
// Trình duyệt báo lỗi ô nhập theo ngôn ngữ của nó, nên thay bằng câu tiếng Việt.
function problem(el){
 const v=el.validity;
 if(v.valueMissing)return el.type==='file'?'Vui lòng chọn tệp.':el.tagName==='SELECT'?'Vui lòng chọn một mục.':'Vui lòng điền vào ô này.';
 if(v.patternMismatch&&'date' in el.dataset)return 'Nhập ngày/tháng/năm giờ:phút, ví dụ 10/02/2027 08:00.';
 if(v.typeMismatch&&el.type==='email')return 'Vui lòng nhập đúng địa chỉ email.';
 if(v.badInput)return 'Vui lòng nhập một số.';
 if(v.rangeUnderflow)return `Giá trị phải từ ${el.min} trở lên.`;
 if(v.rangeOverflow)return `Giá trị không được quá ${el.max}.`;
 if(v.stepMismatch)return `Giá trị phải là bội số của ${el.step||1}.`;
 return v.valid?'':'Giá trị chưa hợp lệ.';
}
document.addEventListener('invalid',e=>{e.target.setCustomValidity('');e.target.setCustomValidity(problem(e.target))},true);
document.addEventListener('input',e=>e.target.setCustomValidity?.(''),true);
export const select=(id,list,key,label,selected)=>`<select class="form-select" id="${id}" aria-label="${label}">${list.map(x=>`<option value="${esc(x.id)}" ${x.id===selected?'selected':''}>${esc(key(x))}</option>`).join('')}</select>`;
export function roundStatus(round){
 if(round.archivedAt)return 'Đã lưu trữ';
 return ['Bản nháp','Đang mở','Đã kết thúc'][round.status];
}
export function scoreWindow(round){
 if(!round?.scoreEntryReopenedUntil||round.archivedAt)return '';
 const until=round.scoreEntryReopenedUntil;
 return Date.parse(until)>Date.now()
  ?`<div class="alert alert-info" role="status"><b>Đã mở lại hạn nhập điểm</b><br>Giảng viên có thể nhập điểm đến ${date(until)}. Các mốc khác giữ nguyên.</div>`
  :'';
}
export const milestones=['Bắt đầu đăng ký','Kết thúc đăng ký','Nộp tiến độ lần 1','Nhận xét lần 1','Nộp tiến độ lần 2','Nhận xét lần 2','Nộp báo cáo cuối','Phản biện','Bảo vệ','Nhập điểm','Công bố kết quả','Kết thúc đợt'];
export const state={};
let timer;
export function notify(msg,error=false){
 const el=$('#notice');el.hidden=false;el.className=error?'error':'';el.textContent=msg;
 clearTimeout(timer);timer=setTimeout(()=>el.hidden=true,5500);
}
export async function api(path,method='GET',data,download=false){
 const headers={};if(state.token)headers.Authorization='Bearer '+state.token;
 const form=data instanceof FormData;
 if(data&&!form)headers['Content-Type']='application/json';
 const res=await fetch('/api/'+path,{method,headers,body:form?data:JSON.stringify(data),cache:'no-store'}).catch(()=>{throw Error('Không kết nối được máy chủ. Vui lòng thử lại.')});
 if(res.ok&&download)return res.blob();
 const result=await res.json().catch(()=>null);
 if(res.ok)return result;
 if(res.status===401&&state.token&&headers.Authorization==='Bearer '+state.token){state.logout();throw Error('Phiên đã hết hạn. Vui lòng đăng nhập lại.')}
 const rows=Array.isArray(result?.errors)?result.errors.map(e=>`Dòng ${e.line} – ${e.message}`).join(' '):null;
 if(res.status>=500)throw Error('Máy chủ gặp lỗi. Vui lòng thử lại sau.');
 if(res.status===400&&result?.errors&&!rows)throw Error('Dữ liệu chưa hợp lệ. Vui lòng kiểm tra các trường đã nhập.');
 throw Object.assign(Error(rows||({401:'Email hoặc mật khẩu không hợp lệ, hoặc tài khoản đang bị khóa.',403:'Bạn không có quyền truy cập.',413:'Tệp vượt dung lượng cho phép.'})[res.status]||result?.title||'Không thể thực hiện yêu cầu.'),{status:res.status});
}
export function bind(selector,action){
 const form=$(selector);if(!form)return;
 form.onsubmit=async e=>{
  e.preventDefault();if(form.dataset.busy)return;
  form.dataset.busy='1';const button=e.submitter||form.querySelector('button:not([type=button])');
  const previous=button.innerHTML;button.disabled=true;button.textContent='Đang xử lý…';
  try{await action(new FormData(form),e.submitter)}catch(err){notify(err.message,true)}
  finally{delete form.dataset.busy;button.disabled=false;button.innerHTML=previous}
 };
}
export function downloads(){
 document.querySelectorAll('[data-download]').forEach(b=>b.onclick=async()=>{
  try{
   const url=URL.createObjectURL(await api(b.dataset.download,'GET',undefined,true));
   const a=document.createElement('a');a.href=url;a.download=b.textContent.trim();a.click();
   setTimeout(()=>URL.revokeObjectURL(url),30000);
  }catch(err){notify(err.message,true)}
 });
}
