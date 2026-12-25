import {$,box,empty,esc,icon,notify,select,state as s} from './ui.js';
// Bỏ dấu để gõ "vu duc nam" vẫn tìm thấy "Vũ Đức Nam".
const plain=text=>String(text??'').normalize('NFD').replace(/[\u0300-\u036f]/g,'').replace(/đ/gi,'d').toLowerCase().trim();
// Lọc theo đợt và tên hoặc MSSV trên danh sách đã được phân quyền, không gọi thêm API.
// Bộ lọc nhớ riêng cho từng trang trong phiên, nên lưu điểm xong vẫn giữ nguyên.
export function filterBar(list){
 const saved=(s.filters??={})[s.path]??={round:'',text:''};
 // Lọc theo Id đợt. Hai đợt trùng tên và năm học thì ghi thêm mã để phân biệt ở mọi chỗ hiện tên đợt.
 const names=new Map(list.map(x=>[x.roundId,x.round])),all=[...names.values()];
 for(const x of list)if(all.filter(name=>name===names.get(x.roundId)).length>1)x.round+=' · mã '+x.roundId.slice(-6);
 const rounds=[...new Map(list.map(x=>[x.roundId,{id:x.roundId,name:x.round}])).values()];
 if(!names.has(saved.round))saved.round='';
 const matches=()=>{
  const text=plain(saved.text);
  return list.filter(x=>(!saved.round||x.roundId===saved.round)&&(plain(x.studentName).includes(text)||plain(x.studentCode).includes(text)));
 };
 const html=box('',`<div class="filters"><label>Đợt đồ án${select('filter-round',[{id:'',name:'Tất cả các đợt'},...rounds],x=>x.name,'Lọc theo đợt',saved.round)}</label>
 <label>Tìm sinh viên<input id="filter-text" type="search" class="form-control" placeholder="Tên hoặc MSSV" autocomplete="off" value="${esc(saved.text)}"></label></div>
 <div class="line"><small id="filter-count" role="status"></small><button type="button" id="filter-clear" class="btn btn-light">${icon('x-lg')} Xóa bộ lọc</button></div>
 <div id="filter-none" hidden>${empty('Không có hồ sơ phù hợp với bộ lọc.')}</div>`);
 return {html,matches,mount(show){
  const round=$('#filter-round'),text=$('#filter-text');
  const apply=()=>{
   const found=matches();
   $('#filter-count').textContent=`Hiện ${found.length}/${list.length} hồ sơ`;
   $('#filter-none').hidden=found.length>0;
   $('#filter-clear').hidden=!saved.round&&!saved.text;
   show(found);
  };
  round.onchange=()=>{saved.round=round.value;apply()};
  text.oninput=()=>{saved.text=text.value;apply()};
  $('#filter-clear').onclick=()=>{saved.round=round.value='';saved.text=text.value='';apply();text.focus()};
  apply();
 }};
}
// Trang xem từng hồ sơ: bộ lọc thu gọn ô chọn, chỉ phần chi tiết được tải lại nên không mất chỗ đang gõ.
export function browse(key,list,label,detail){
 const bar=filterBar(list);
 let shown,turn=0,dirty=false;
 return {html:`<div class="stack">${bar.html}${select('picked',[],()=>'',label)}<div id="detail"></div></div>`,mount(){
  const pick=$('#picked'),area=$('#detail');
  const open=async item=>{
   const id=++turn;shown=item;s[key]=item.id;dirty=false;
   area.innerHTML=empty('Đang tải…');
   try{
    const next=await detail(item);
    if(id!==turn||!area.isConnected)return;
    area.innerHTML=next.html;next.mount();
   }catch(err){
    if(id!==turn||!area.isConnected)return;
    area.innerHTML=empty('Không tải được hồ sơ.')+'<button type="button" id="retry" class="btn btn-light">Thử lại</button>';
    $('#retry').onclick=()=>open(item);notify(err.message,true);
   }
  };
  area.oninput=()=>{dirty=true};
  const show=found=>{
   // Đang nhập dở thì chỉ ẩn hồ sơ, xóa bộ lọc là thấy lại nội dung.
   if(found.length&&!found.includes(shown)&&!dirty)open(found[0]);
   const inside=found.includes(shown);
   pick.innerHTML=(inside?'':'<option value="">Chọn đồ án</option>')+found.map(x=>`<option value="${esc(x.id)}">${esc(x.studentName+' · '+x.studentCode+' · '+x.round)}</option>`).join('');
   pick.value=inside?shown.id:'';pick.hidden=!found.length;area.hidden=!inside;
  };
  pick.onchange=()=>{
   const item=list.find(x=>x.id===pick.value);
   if(item&&(!dirty||confirm('Nội dung chưa lưu sẽ mất. Vẫn chuyển sang đồ án khác?')))open(item);
   show(bar.matches());
  };
  // Bộ lọc có sẵn trước khi tải hồ sơ, nên lần tải đầu lỗi vẫn chọn được hồ sơ khác.
  const first=bar.matches(),start=first.find(x=>x.id===s[key])||first[0];
  if(start)open(start);
  bar.mount(show);
 }};
}
