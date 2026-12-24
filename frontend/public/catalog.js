import {api,bind,box,btn,empty,esc,field,notify,pill,state as s} from './ui.js';
const value=text=>`maxlength="255" value="${esc(text)}"`;
// Chỉ cho chọn khoa còn dùng; khoa hiện tại vẫn giữ được dù đã ngừng sử dụng.
const facultyPicker=(faculties,current)=>`<label>Khoa<select required name="facultyId" class="form-select"><option value="">Chọn khoa</option>${
 faculties.filter(f=>!f.isRetired||f.id===current).map(f=>`<option value="${f.id}" ${f.id===current?'selected':''}>${esc(f.name)}</option>`).join('')}</select></label>`;
// UC18: quản trị thêm, sửa, ngừng sử dụng, dùng lại và xóa khoa, bộ môn.
export async function catalog(){
 const [faculties,departments]=await Promise.all([api('catalog/Faculty'),api('catalog/Department')]);
 const kinds=[{kind:'Faculty',title:'Khoa',items:faculties},{kind:'Department',title:'Bộ môn',items:departments}];
 const picker=(kind,current)=>kind==='Department'?facultyPicker(faculties,current):'';
 const editor=(kind,x)=>`<details class="item"><summary><b>${esc(x.name)}</b> · ${esc(x.code||'Chưa có mã')}${x.faculty?' · '+esc(x.faculty):''} ${x.isRetired?pill('Ngừng sử dụng','warn'):''}</summary>
  <form id="edit-${x.id}" class="mt-3">${field('Mã','code','text',`maxlength="32" value="${esc(x.code)}"`)}${field('Tên','name','text',value(x.name))}${picker(kind,x.facultyId)}
  <div class="d-flex flex-wrap gap-2">${btn('Lưu thay đổi')}
  <button class="btn btn-light" formnovalidate value="${x.isRetired?'restore':'retire'}">${x.isRetired?'Dùng lại':'Ngừng sử dụng'}</button>
  <button class="btn btn-outline-danger" formnovalidate value="delete">Xóa</button></div></form></details>`;
 const section=({kind,title,items})=>{
  const add=kind==='Department'&&!faculties.some(f=>!f.isRetired)?empty('Cần có khoa đang sử dụng trước khi thêm bộ môn.'):
   `<form id="add-${kind}">${field('Mã','code','text','maxlength="32"')}${field('Tên','name','text','maxlength="255"')}${picker(kind)}${btn('Thêm '+title.toLowerCase())}</form>`;
  return `<div class="stack">${box(title,items.map(x=>editor(kind,x)).join('')||empty('Chưa có '+title.toLowerCase()+'.'))}${box('Thêm '+title.toLowerCase(),add)}</div>`;
 };
 const input=data=>({code:data.get('code'),name:data.get('name'),facultyId:data.get('facultyId')||null});
 return {html:`<div class="grid align-items-start">${kinds.map(section).join('')}</div>`,
 mount(){
  for(const {kind,items} of kinds){
   const root='catalog/'+kind;
   bind('#add-'+kind,async data=>{await api(root,'POST',input(data));notify('Đã thêm vào danh mục.');await s.render()});
   for(const x of items)bind('#edit-'+x.id,async(data,button)=>{
    const action=button?.value;
    if(action==='delete'){
     if(!confirm('Xóa '+x.name+' khỏi danh mục?'))return;
     await api(root+'/'+x.id,'DELETE');notify('Đã xóa khỏi danh mục.');
    }else if(action){
     await api(root+'/'+x.id+'/'+action,'POST');notify(action==='retire'?'Đã ngừng sử dụng.':'Đã dùng lại.');
    }else{
     await api(root+'/'+x.id,'PUT',input(data));notify('Đã lưu thay đổi.');
    }
    await s.render();
   });
  }
 }};
}