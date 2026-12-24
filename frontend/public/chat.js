import {$,api,bind,btn,date,downloads,empty,esc,icon,notify,select,state as s} from './ui.js';
let active=null;
async function refresh(id){
 const messages=await api('chats/'+id+'/messages');
 if(s.path!=='chat'||active!==id||!$('#messages'))return;
 $('#messages').innerHTML=messages.map(m=>`<div class="bubble ${m.senderId===s.user.id?'mine':''}">${esc(m.body)}${m.attachment?`<br><button class="btn btn-link p-0 text-break" data-download="chats/${id}/messages/${m.id}/file">${icon('paperclip')} ${esc(m.attachment)}</button>`:''}<br><small>${date(m.sentAt)}</small></div>`).join('')||empty('Chưa có tin nhắn. Hãy bắt đầu trao đổi.');
 downloads();$('#messages').scrollTop=$('#messages').scrollHeight;
}
async function join(){
 const room=s.room;
 if(!room||s.path!=='chat')return;
 await s.hub.invoke('Join',room);
 active=room;await refresh(room);
 if($('#live'))$('#live').textContent='Đã kết nối';
}
export function connect(){
 active=null;
 const hub=s.hub=new signalR.HubConnectionBuilder().withUrl('/hubs/chat',{accessTokenFactory:()=>s.token,
  transport:signalR.HttpTransportType.WebSockets,skipNegotiation:true})
  .configureLogging(signalR.LogLevel.None).withAutomaticReconnect().build();
 hub.on('ChatChanged',id=>{if(id===active&&s.path==='chat')refresh(id).catch(e=>notify(e.message,true))});
 hub.on('NotificationsChanged',()=>{if(s.path==='notices')s.render();else{s.badge();notify('Bạn có thông báo mới.')}});
 hub.onreconnected(()=>{s.badge();join().catch(e=>notify(e.message,true))});
 hub.onreconnecting(()=>{if($('#live'))$('#live').textContent='Đang kết nối lại…'});
 hub.onclose(()=>{if($('#live'))$('#live').textContent='Đã ngắt kết nối'});
 s.ready=hub.start().then(()=>true).catch(()=>false);
}
export async function chat(){
 const rooms=await api('chats');
 if(!rooms.length)return {html:empty('Bạn chưa có phòng trao đổi.')};
 const room=rooms.find(x=>x.id===s.room)??rooms[0];
 const id=room.id;
 s.room=id;
 return {html:`<div class="box stack">
 <div class="line"><b>Phòng trò chuyện</b><span id="live" class="pill">Đang kết nối…</span></div>
 ${select('room',rooms,x=>x.partner+' · '+x.thesisId.slice(0,8)+(x.readOnly?' · Chỉ đọc':''),'Phòng trao đổi',id)}
 <div id="messages" class="messages" aria-live="polite">Đang tải lịch sử…</div>
 ${room.readOnly?empty('Đợt đã kết thúc. Bạn chỉ có thể đọc tin nhắn.'):
 `<form id="message"><label>Tin nhắn<textarea name="body" class="form-control" placeholder="Nhập nội dung trao đổi…" required maxlength="4000"></textarea></label>
 <div class="line"><input aria-label="Tệp đính kèm" type="file" name="file" accept=".txt,.pdf" class="form-control w-auto">
 ${btn(icon('send')+' Gửi tin')}</div></form>`}</div>`,
 async mount(){
 $('#room').onchange=e=>{s.room=e.target.value;s.render()};
 bind('#message',async data=>{
  const file=data.get('file'),body=data.get('body').trim();
  if(!body)throw Error('Nhập nội dung tin nhắn.');
  const hub=s.hub;
  try{
   if(hub.state!=='Connected'){
    if(!file.name)data.delete('file');
    await api('chats/'+id+'/messages','POST',data);
   }else if(file.name){
    if(!file.size)throw Error();
    const subject=new signalR.Subject();
    const done=hub.invoke('SendFile',id,body,file.name,file.type,subject);
    const pump=async()=>{
     for(let offset=0;offset<file.size;offset+=16384){
      const part=new Uint8Array(await file.slice(offset,offset+16384).arrayBuffer());
      subject.next(btoa(String.fromCharCode(...part)));
     }
     subject.complete();
    };
    await Promise.all([done,pump()]);
   }else await hub.invoke('Send',id,body);
  }catch{throw Error('Không gửi được. Kiểm tra kết nối, quyền và tệp PDF hoặc TXT.')}
  if(s.room===id)$('#message')?.reset();
  await refresh(id);
 });
 try{
  if(await s.ready&&s.hub.state==='Connected'){
   if(active&&active!==id)await s.hub.invoke('Leave',active);
   await join();
  }else{active=id;await refresh(id);if($('#live'))$('#live').textContent='Chế độ HTTP · tải lại để cập nhật'}
 }catch{notify('Không thể truy cập phòng trao đổi.',true)}
 }};
}
