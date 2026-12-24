export const $=s=>document.querySelector(s);
export const esc=value=>String(value??'').replace(/[&<>"']/g,c=>'&#'+c.charCodeAt(0)+';');
export const icon=name=>`<i class="bi bi-${name}" aria-hidden="true"></i>`;
export const date=value=>new Date(value).toLocaleString('vi-VN',{dateStyle:'short',timeStyle:'short'});
export const pill=(text,type='')=>`<span class="pill ${type}">${esc(text)}</span>`;
export const box=(title,body)=>`<section class="box">${title?`<h2>${esc(title)}</h2>`:''}${body}</section>`;
export const empty=msg=>`<p class="empty">${esc(msg)}</p>`;
export const line=(left,right='')=>`<div class="line item">${left}${right}</div>`;
export const btn=(text,light=false)=>`<button class="btn btn-${light?'light':'primary'}">${text}</button>`;
export const link=(path,text)=>`<a class="btn btn-light" href="#${path}">${text} ${icon('arrow-right')}</a>`;
export const field=(label,name,type='text',attrs='')=>`<label>${label}<input class="form-control" name="${name}" type="${type}" required ${attrs}></label>`;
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
 if(res.status===401&&state.token){state.logout();throw Error('Phiên đã hết hạn. Vui lòng đăng nhập lại.')}
 const rows=Array.isArray(result?.errors)?result.errors.map(e=>`Dòng ${e.line} – ${e.message}`).join(' '):null;
 if(res.status>=500)throw Error('Máy chủ gặp lỗi. Vui lòng thử lại sau.');
 if(res.status===400&&result?.errors&&!rows)throw Error('Dữ liệu chưa hợp lệ. Vui lòng kiểm tra các trường đã nhập.');
 throw Object.assign(Error(rows||({401:'Email hoặc mật khẩu không hợp lệ, hoặc tài khoản đang bị khóa.',403:'Bạn không có quyền truy cập.',413:'Tệp vượt dung lượng cho phép.'})[res.status]||result?.title||'Không thể thực hiện yêu cầu.'),{status:res.status});
}
export function bind(selector,action){
 const form=$(selector);if(!form)return;
 form.onsubmit=async e=>{
  e.preventDefault();if(form.dataset.busy)return;
  form.dataset.busy='1';const button=e.submitter||form.querySelector('button');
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
