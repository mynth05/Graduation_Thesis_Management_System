import {$,api,bind,box,btn,empty,esc,field,line,notify,pill,state as s} from './ui.js';
const kinds={Student:'Sinh viên',Lecturer:'Giảng viên'};
const departmentPicker=(list,name,key,current)=>`<label>Bộ môn<select required name="${name}" class="form-select"><option value="">Chọn bộ môn</option>${
 list.filter(d=>!d.isRetired||d.id===current).map(d=>`<option value="${esc(key(d))}" ${d.id===current?'selected':''}>${esc(d.name)}</option>`).join('')}</select></label>`;
// UC17: quản trị tạo, nhập từ tệp, sửa, khóa, mở khóa tài khoản và cấp lại mật khẩu.
export async function accounts(){
 const [list,departments]=await Promise.all([api('accounts'),api('catalog/Department')]);
 // Mật khẩu chỉ hiện ở lần vẽ này; lưu trong state để đăng xuất là mất.
 const passwords=s.passwords||[],errors=s.importErrors||[];
 delete s.passwords;delete s.importErrors;
 const year=field('Năm học','academicYear','text',`maxlength="32" value="${esc(s.round?.academicYear)}"`);
 const once=passwords.length?box('Mật khẩu mới',`<p class="muted">Chỉ hiện một lần. Hãy gửi cho người dùng trước khi rời trang.</p>${passwords.map(x=>line(`<span>${esc(x.name)}<br><small>${esc(x.email)}</small></span>`,`<code>${esc(x.password)}</code>`)).join('')}`):'';
 const failed=errors.length?box('Dòng không nhập được',errors.map(e=>line('Dòng '+e.line,`<span>${esc(e.message)}</span>`)).join('')):'';
 const rows=list.map(x=>`<tr data-text="${esc([x.fullName,x.code,x.email].join(' ').toLowerCase())}"><td><b>${esc(x.fullName)}</b><br><small>${esc(x.code)} · ${esc(x.email)}</small></td><td>${kinds[x.role]||esc(x.role)}</td><td>${esc(x.department||'Chưa có')}</td>
  <td>${x.status==='Active'?pill('Hoạt động','good'):pill('Đã khóa','warn')}</td><td><button class="btn btn-light" data-edit="${x.id}">Sửa</button></td></tr>`).join('');
 const table=list.length?`<label>Tìm theo tên, mã hoặc email<input id="search" type="search" class="form-control"></label><div class="table-responsive"><table class="table align-middle mb-0"><thead><tr><th>Tài khoản</th><th>Loại</th><th>Bộ môn</th><th>Trạng thái</th><th></th></tr></thead><tbody>${rows}</tbody></table></div>`:empty('Chưa có tài khoản nào.');
 const create=`<form id="create">${field('Họ tên','fullName','text','maxlength="255"')}${field('Mã sinh viên hoặc mã giảng viên','code','text','maxlength="64"')}${field('Email trường','email','email','maxlength="254"')}
  <label>Loại<select name="kind" class="form-select">${Object.entries(kinds).map(([k,label])=>`<option value="${k}">${label}</option>`).join('')}</select></label>
  ${departmentPicker(departments,'department',d=>d.code||d.name)}${year}${btn('Tạo tài khoản')}</form>`;
 const load=`<form id="import"><p class="muted">Tệp CSV mã hóa UTF-8, dòng đầu là <code>FullName,Code,Email,Type,Department</code>. Type là Student hoặc Lecturer; Department là mã hoặc tên bộ môn.</p>
  ${field('Tệp CSV','file','file','accept=".csv"')}${year}${btn('Nhập từ tệp')}</form>`;
 const editor=x=>box('Sửa tài khoản · '+x.code,`<form id="edit">${field('Họ tên','fullName','text',`maxlength="255" value="${esc(x.fullName)}"`)}${field('Email trường','email','email',`maxlength="254" value="${esc(x.email)}"`)}
  ${departmentPicker(departments,'departmentId',d=>d.id,x.departmentId)}<div class="d-flex flex-wrap gap-2">${btn('Lưu thay đổi')}
  <button class="btn btn-light" formnovalidate value="password">Cấp lại mật khẩu</button>
  <button class="btn btn-outline-danger" formnovalidate value="${x.status==='Active'?'lock':'unlock'}">${x.status==='Active'?'Khóa tài khoản':'Mở khóa'}</button></div></form>`);
 function edit(x){
  $('#editor').innerHTML=editor(x);$('#editor').scrollIntoView({block:'center'});
  bind('#edit',async(data,button)=>{
   const root='accounts/'+x.id,action=button?.value;
   if(action==='password'){
    if(!confirm('Cấp lại mật khẩu cho '+x.fullName+'? Mật khẩu cũ sẽ không dùng được nữa.'))return;
    const made=await api(root+'/password','POST');
    s.passwords=[{name:x.fullName,email:x.email,password:made.password}];notify('Đã cấp lại mật khẩu.');
   }else if(action){
    if(action==='lock'&&!confirm('Khóa tài khoản '+x.fullName+'? Người này sẽ bị đăng xuất, dữ liệu đồ án giữ nguyên.'))return;
    await api(root+'/'+action,'POST');notify(action==='lock'?'Đã khóa tài khoản.':'Đã mở khóa tài khoản.');
   }else{
    await api(root,'PUT',Object.fromEntries(data));notify('Đã lưu thay đổi.');
   }
   await s.render();
  });
 }
 const reveal=made=>made.map(x=>({name:x.account.fullName,email:x.account.email,password:x.initialPassword}));
 const target=data=>'?academicYear='+encodeURIComponent(data.get('academicYear'));
 return {html:`<div class="stack">${once}${failed}<div id="editor"></div>${box('Danh sách tài khoản',table)}<div class="grid align-items-start">${box('Tạo tài khoản',create)}${box('Nhập từ tệp',load)}</div></div>`,
 mount(){
  if($('#search'))$('#search').oninput=e=>document.querySelectorAll('[data-text]').forEach(row=>row.hidden=!row.dataset.text.includes(e.target.value.trim().toLowerCase()));
  document.querySelectorAll('[data-edit]').forEach(b=>b.onclick=()=>edit(list.find(x=>x.id===b.dataset.edit)));
  bind('#create',async data=>{
   const {academicYear,...account}=Object.fromEntries(data);
   s.passwords=reveal([await api('accounts'+target(data),'POST',account)]);notify('Đã tạo tài khoản.');await s.render();
  });
  bind('#import',async data=>{
   const file=new FormData();file.append('file',data.get('file'));
   const result=await api('accounts/import'+target(data),'POST',file);
   s.passwords=reveal(result.created);s.importErrors=result.errors;
   notify(`Đã tạo ${result.created.length} tài khoản, ${result.errors.length} dòng lỗi.`,result.errors.length>0);await s.render();
  });
 }};
}