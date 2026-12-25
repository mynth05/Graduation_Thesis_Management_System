import {chromium} from 'playwright-core';
import assert from 'node:assert/strict';
const browser=await chromium.launch({channel:'msedge',headless:true});
const errors=[];
async function login(role,width=1360){
 const page=await browser.newPage({ignoreHTTPSErrors:true,viewport:{width,height:900}});
 page.setDefaultTimeout(12000);
 page.on('pageerror',e=>{errors.push(e.message);console.log(e.message)});
 page.on('websocket',ws=>{if(new URL(ws.url()).pathname==='/hubs/chat'){page.hasSocket=true;ws.on('socketerror',()=>console.log('WebSocket lỗi',role))}});
 page.on('response',r=>{if(r.status()>=400)console.log(r.status(),new URL(r.url()).pathname)});
 await page.goto('https://localhost:7259/');
 await page.fill('[name=email]',role+'@campus.test');
 await page.fill('[name=password]',process.env.GTMS_DEMO_PASSWORD);
 await page.click('#eye');
 assert.equal(await page.locator('#eye').getAttribute('aria-label'),'Ẩn mật khẩu');
 await page.click('#eye');
 await page.click('#signin button.btn-primary');
 await page.waitForSelector('.hero');
 assert.ok(await page.locator('.hero').evaluate(el=>getComputedStyle(el).backgroundImage.includes('hust-campus.png')));
 assert(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
 console.log('Đăng nhập',role,width);
 return page;
}
try{
 const student=await login('student');
 const schema=await student.request.get('https://localhost:7259/openapi/v1.json');
 assert.equal(schema.status(),200);
 assert.ok(!Object.keys((await schema.json()).paths).some(path=>/weatherforecast/i.test(path)));
 assert.equal((await student.request.get('https://localhost:7259/api/auth/me')).status(),401);
 const lecturer=await login('lecturer');
 const admin=await login('admin',390);
 const states=await admin.evaluate(async()=>{
  const {roundStatus,scoreWindow}=await import('/ui.js');
  const future=new Date(Date.now()+86400000).toISOString();
  const ended={status:2,scoreEntryReopenedUntil:future};
  const archived={...ended,archivedAt:new Date().toISOString()};
  return [roundStatus(ended),scoreWindow(ended).includes('Đã mở lại hạn nhập điểm'),
          roundStatus(archived),scoreWindow(archived),scoreWindow({scoreEntryReopenedUntil:'2000-01-01T00:00:00Z'})];
 });
 assert.deepEqual(states,['Đã kết thúc',true,'Đã lưu trữ','','']);
 const go=async(page,name)=>{
  if(await page.locator('#menu').isVisible())await page.click('#menu');
  // Đánh dấu tiêu đề cũ để không nhầm trang đang rời với trang mới.
  await page.evaluate(to=>{if(location.hash!==to)document.querySelector('#page h1')?.setAttribute('data-old','')},'#'+name);
  await page.click('nav [href="#'+name+'"]');
  await page.waitForSelector('#page h1:not([data-old])');
 };
 const textFile={name:'notes.txt',mimeType:'text/plain',buffer:Buffer.from('Kiểm thử tiến độ')};
 await go(admin,'credits');
 await admin.fill('#credit0 input','7');
 await admin.click('#credit0 button');
 await admin.getByText('Đã lưu thay đổi.').waitFor();
 await go(admin,'rounds');
 await admin.waitForSelector('#q0');
 assert(await admin.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
 const unread=async page=>Number(await page.locator('#bell .count').textContent())||0;
 const before=await unread(lecturer);
 await go(student,'register');
 await student.selectOption('[name=lecturerId]',{index:1});
 await student.fill('[name=message]','Hướng dẫn đồ án');
 await student.click('#register button');
 await student.getByText('Chờ duyệt',{exact:true}).waitFor();
 // Chuông của giảng viên tăng khi quay lại tab, không cần tải lại trang.
 await lecturer.evaluate(()=>document.dispatchEvent(new Event('visibilitychange')));
 await lecturer.waitForFunction(n=>Number(document.querySelector('#bell .count').textContent)>n,before);
 await go(lecturer,'review');
 await lecturer.click('[value=approve]');
 await lecturer.getByText('Không có đăng ký chờ duyệt.').waitFor();
 console.log('Đã cập nhật tín chỉ, đăng ký và duyệt');
 for(const page of [lecturer,student]){
  await go(page,'chat');
  await page.getByText('Đã kết nối',{exact:true}).waitFor().catch(async e=>{console.log(await page.locator('#page').innerText());throw e});
  assert(page.hasSocket);
 }
 await student.fill('[name=body]','Trao đổi trực tiếp');
 await student.setInputFiles('#message input',textFile);
 await student.click('#message button');
 await lecturer.getByText('Trao đổi trực tiếp',{exact:false}).first().waitFor();
 await lecturer.waitForSelector('[data-download]');
 console.log('WebSocket nhận tin và tệp');
 await go(student,'progress');
 await student.fill('#submit1 textarea','Tóm tắt');
 await student.setInputFiles('#submit1 input',textFile);
 await student.click('#submit1 button');
 await student.waitForSelector('[data-download]');
 await go(lecturer,'progress');
 lecturer.on('dialog',dialog=>dialog.accept());
 await lecturer.fill('#comment1 textarea','Bản nháp');
 await lecturer.click('#comment1 [value=draft]');
 await lecturer.getByText('Bản nháp',{exact:true}).first().waitFor();
 // Lần 2 chưa có bài và còn hạn nộp nên chỉ lưu nháp được.
 assert.equal(await lecturer.locator('#comment2 [value=publish]').count(),0);
 await go(student,'home');await go(student,'progress');
 await student.fill('#submit2 textarea','Tóm tắt lần 2');
 await student.setInputFiles('#submit2 input',textFile);
 await student.click('#submit2 button');
 await student.locator('[data-download]').nth(1).waitFor();
 await go(lecturer,'home');await go(lecturer,'progress');
 for(const n of [1,2]){
  await lecturer.fill('#comment'+n+' textarea','Đánh giá lần '+n);
  await lecturer.click('#comment'+n+' [value=publish]');
  await lecturer.getByText('Đã công bố',{exact:true}).nth(n-1).waitFor();
 }
 await go(student,'results');
 await student.getByText('Đánh giá lần 2').waitFor();
 await go(student,'final');
 const blank=await browser.newPage();
 const pdf=await blank.pdf();
 await blank.close();
 await student.fill('[name=title]','Đề tài thử nghiệm');
 await student.setInputFiles('#submitfinal input[type=file]',{name:'final.pdf',mimeType:'application/pdf',buffer:pdf});
 await student.click('#submitfinal button');
 await student.waitForSelector('[data-download]');
 await student.setViewportSize({width:390,height:844});
 await student.fill('#submitfinal [name=title]','Đề tài cập nhật');
 await student.setInputFiles('#submitfinal input[type=file]',{name:'new.pdf',mimeType:'application/pdf',buffer:pdf});
 await student.click('#submitfinal button');
 await student.getByText('Phiên bản 2',{exact:true}).waitFor();
 assert.equal(await student.locator('[data-download]').count(),2);
 assert.ok(await student.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
 await student.setViewportSize({width:1360,height:900});
 await go(student,'notices');
 const left=await student.locator('[data-read]').count();
 await student.locator('#bell .count',{hasText:new RegExp(`^${left}$`)}).waitFor();
 const firstNotice=await student.locator('[data-read]').first().getAttribute('data-read');
 await student.locator('[data-read]').first().click();
 await student.locator('[data-read="'+firstNotice+'"]').waitFor({state:'detached'});
 if(left>1)await student.locator('#bell .count',{hasText:new RegExp(`^${left-1}$`)}).waitFor();
 await student.waitForSelector('#page h1');
 while(await student.locator('[data-read]').count()){
  const id=await student.locator('[data-read]').first().getAttribute('data-read');
  await student.locator('[data-read]').first().click();
  await student.locator('[data-read="'+id+'"]').waitFor({state:'detached'});
  await student.waitForSelector('#page h1');
 }
 await student.locator('#bell .count').waitFor({state:'hidden'});
 console.log('Đã kiểm tra số thông báo chưa đọc trên chuông');
 // UC11, UC12, UC14, UC22: danh sách gồm mọi đợt, mỗi hồ sơ ghi rõ tên đợt.
 const mentor=await login('mentor'),reviewer=await login('reviewer');
 // Giảng viên không hướng dẫn đợt nào vẫn thấy việc cần làm; phòng chat ghi tên đợt.
 await reviewer.locator('.hero [href="#grading"]').waitFor();
 await go(mentor,'chat');
 assert.match(await mentor.locator('#room').innerText(),/Đợt chờ công bố · 2026-2027/);
 await go(mentor,'grading');
 const chosen=page=>page.locator('#filter-round option:checked').innerText();
 assert.equal(await chosen(mentor),'Tất cả các đợt');
 for(const name of ['Đợt chờ công bố','Đợt có đồ án dở dang'])await mentor.locator('[data-thesis]').getByText(name).first().waitFor();
 for(const name of ['evaluate','dossiers','grading']){
  await go(reviewer,name);
  assert.equal(await chosen(reviewer),'Tất cả các đợt');
  await reviewer.locator('#page').getByText('Đợt chờ công bố').first().waitFor({state:'attached'});
 }
 // Hồ sơ còn hạn, chưa nhập điểm đứng đầu. Lọc theo đợt và MSSV không làm mất điểm đang gõ.
 const cards=reviewer.locator('[data-thesis]:visible');
 const total=await cards.count();
 assert.ok(total>1);
 assert.match(await cards.first().innerText(),/Vũ Đức Nam[^]*Còn hạn nhập điểm/);
 assert.match(await cards.last().innerText(),/Đã hết hạn nhập điểm/);
 await cards.first().locator('[name=value]').first().fill('7.5');
 await reviewer.selectOption('#filter-round','Đợt đang nhập điểm · 2026-2027');
 await reviewer.fill('#filter-text','20260002');
 assert.equal(await cards.count(),1);
 assert.match(await cards.innerText(),/Vũ Đức Nam/);
 await reviewer.fill('#filter-text','20260003');
 await reviewer.getByText('Không có hồ sơ phù hợp với bộ lọc.').waitFor();
 assert.equal(await cards.count(),0);
 await reviewer.click('#filter-clear');
 assert.equal(await cards.count(),total);
 assert.equal(await chosen(reviewer),'Tất cả các đợt');
 assert.equal(await cards.first().locator('[name=value]').first().inputValue(),'7.5');
 for(const name of ['evaluate','dossiers']){
  await go(reviewer,name);
  const all=await reviewer.locator('#picked option').count();
  await reviewer.fill('#filter-text','hoang thu trang');
  assert.equal(await reviewer.locator('#picked option').count(),1);
  await reviewer.locator('#detail').getByText('Hoàng Thu Trang · 20260003').waitFor();
  assert.ok(await reviewer.locator('#filter-text').evaluate(el=>el===document.activeElement));
  await reviewer.fill('#filter-text','khong co');
  await reviewer.getByText('Không có hồ sơ phù hợp với bộ lọc.').waitFor();
  assert.equal(await reviewer.locator('#detail').isVisible(),false);
  await reviewer.click('#filter-clear');
  assert.equal(await reviewer.locator('#picked option').count(),all);
  await reviewer.locator('#detail').getByText('Hoàng Thu Trang · 20260003').waitFor();
  // Tải hồ sơ lỗi khi chỉ còn một kết quả thì vẫn thử lại được.
  const detail=/\/api\/(reviews|defenses)\/[^/]+$/;
  await reviewer.route(detail,route=>route.abort());
  await reviewer.fill('#filter-text','20260002');
  await reviewer.locator('#retry').waitFor();
  await reviewer.unroute(detail);
  await reviewer.click('#retry');
  await reviewer.locator('#detail').getByText('Vũ Đức Nam · 20260002').waitFor();
  await reviewer.click('#filter-clear');
 }
 // Hồ sơ đầu tiên lỗi ngay khi vào trang: bộ lọc vẫn hiện và vẫn mở được hồ sơ khác.
 for(const name of ['evaluate','dossiers']){
  await go(reviewer,name);
  const broken=await reviewer.locator('#picked').inputValue();
  await go(reviewer,'notices');
  const target=new RegExp('/api/(reviews|defenses)/'+broken+'$');
  await reviewer.route(target,route=>route.abort());
  await go(reviewer,name);
  await reviewer.locator('#detail #retry').waitFor();
  assert.ok(await reviewer.locator('#filter-text').isVisible());
  const other=reviewer.locator(`#picked option:not([value="${broken}"])`).first();
  const student=(await other.innerText()).split(' · ').slice(0,2).join(' · ');
  await reviewer.selectOption('#picked',await other.getAttribute('value'));
  await reviewer.locator('#detail').getByText(student).waitFor();
  await reviewer.unroute(target);
 }
 // Các đợt trùng tên và năm học vẫn là lựa chọn riêng, mỗi lựa chọn chỉ trả hồ sơ của đợt đó.
 const lists=/\/api\/(grading|reviews|defenses)$/;
 await reviewer.route(lists,async route=>{
  const response=await route.fetch();
  await route.fulfill({response,json:(await response.json()).map(x=>({...x,round:'Đợt trùng tên · 2026-2027'}))});
 });
 for(const [name,path] of [['grading','grading'],['evaluate','reviews'],['dossiers','defenses']]){
  await go(reviewer,'notices');
  const loaded=reviewer.waitForResponse(r=>new URL(r.url()).pathname==='/api/'+path);
  await go(reviewer,name);
  const items=await (await loaded).json(),ids=[...new Set(items.map(x=>x.roundId))];
  assert.ok(ids.length>1&&!ids.includes(undefined));
  const labels=await reviewer.locator('#filter-round option').allInnerTexts();
  assert.equal(new Set(labels).size,ids.length+1);
  for(const id of ids){
   await reviewer.selectOption('#filter-round',id);
   const found=await reviewer.locator(name==='grading'?'[data-thesis]:visible h2':'#picked option').allInnerTexts();
   const codes=items.filter(x=>x.roundId===id).map(x=>x.studentCode);
   assert.deepEqual(found.map(text=>text.split(' · ')[1]).sort(),codes.sort());
  }
  await reviewer.click('#filter-clear');
 }
 await reviewer.unroute(lists);
 console.log('Đã kiểm tra lọc theo đợt và tìm sinh viên');
 await go(reviewer,'dossiers');
 const report=reviewer.locator('[data-download$="/final-report"]').first();
 await report.waitFor();
 const download=reviewer.waitForEvent('download');
 await report.click();
 const pdfFile=await download;
 assert.equal(await pdfFile.failure(),null);
 const {readFile}=await import('node:fs/promises');
 const bytes=await readFile(await pdfFile.path());
 assert.equal(bytes.subarray(0,5).toString(),'%PDF-');
 await go(reviewer,'notices');
 const reminder=await reviewer.locator('#page').getByText('Nhắc trước').first().innerText();
 assert.match(reminder,/hạn \d{2}:\d{2} \d{1,2}\/\d{1,2}\/\d{2}/);
 console.log('Đã kiểm tra tên đợt trên trang chấm điểm, phản biện, hội đồng');
 // UC17: phản hồi về sau khi đăng xuất không được để lộ mật khẩu cho phiên sau.
 const manager=await login('admin');
 const fill=async n=>{
  await go(manager,'accounts');
  await manager.fill('#create [name=fullName]','Tài khoản thử '+n);
  await manager.fill('#create [name=code]','T'+n);
  await manager.fill('#create [name=email]','thu'+n+'@campus.test');
  await manager.selectOption('#create [name=department]',{index:1});
 };
 const target=url=>url.pathname==='/api/accounts';
 let release;const held=new Promise(done=>release=done);
 await manager.route(target,async route=>{
  if(route.request().method()!=='POST')return route.continue();
  const response=await route.fetch();await held;await route.fulfill({response});
 });
 await fill(1);
 await manager.click('#create button');
 await manager.click('.logout');
 await manager.waitForSelector('#signin');
 const late=manager.waitForResponse(r=>target(new URL(r.url()))&&r.request().method()==='POST');
 release();await (await late).finished();
 await manager.unroute(target);
 await manager.fill('[name=email]','admin@campus.test');
 await manager.fill('[name=password]',process.env.GTMS_DEMO_PASSWORD);
 await manager.click('#signin button.btn-primary');
 await manager.waitForSelector('.hero');
 await go(manager,'accounts');
 assert.equal(await manager.locator('#page code',{hasNotText:/FullName/}).count(),0);
 await fill(2);
 await manager.click('#create button');
 await manager.getByText('Mật khẩu mới').waitFor();
 // Cùng phiên: rời trang rồi quay lại, phản hồi cũ không được hiện hay ghi đè kết quả mới.
 let releaseOld;const heldOld=new Promise(done=>releaseOld=done);
 await manager.route(target,async route=>{
  if(!route.request().postData()?.includes('thu3@campus.test'))return route.continue();
  const response=await route.fetch();await heldOld;await route.fulfill({response});
 });
 await fill(3);
 await manager.click('#create button');
 await go(manager,'catalog');
 await manager.getByRole('heading',{name:'Danh mục',level:1}).waitFor();
 await fill(4);
 await manager.click('#create button');
 await manager.locator('#once',{hasText:'thu4@campus.test'}).waitFor();
 releaseOld();
 await manager.locator('#notice',{hasText:'Trang đã thay đổi nên kết quả không hiện ở đây.'}).waitFor();
 assert.equal(await manager.locator('#once code').count(),1);
 assert.match(await manager.locator('#once').innerText(),/thu4@campus\.test/);
 await manager.unroute(target);
 console.log('Đã kiểm tra mật khẩu tạm theo phiên');
 // UC20: có biểu đồ khi đợt có điểm, có thông báo khi chưa có.
 await go(manager,'statistics');
 await manager.getByText('Chưa có đồ án nào có điểm cuối.').waitFor();
 await manager.getByText('Đủ điều kiện bảo vệ',{exact:true}).waitFor();
 assert.match(await manager.locator('.metric',{hasText:'Điểm trung bình'}).innerText(),/—/);
 await manager.selectOption('#round',{label:'Đợt chờ công bố · 2026-2027'});
 await manager.getByText('Chưa có đồ án nào có điểm cuối.').waitFor();
 await go(manager,'publish');
 manager.on('dialog',dialog=>dialog.accept());
 await manager.click('#publish button');
 await manager.getByText('Đã công bố',{exact:true}).waitFor();
 await go(manager,'statistics');
 const bars=await manager.locator('.chart rect').evaluateAll(list=>list.map(x=>Math.round(x.getBoundingClientRect().width/x.parentNode.getBoundingClientRect().width*100)));
 assert.deepEqual(bars,[0,0,0,0,100]);
 if(process.env.SHOT)await manager.locator('.box',{has:manager.locator('.chart')}).screenshot({path:process.env.SHOT});
 console.log('Đã kiểm tra biểu đồ phân bố điểm');
 // UC15: không quản lý toàn đợt thì báo rõ lý do; đủ quyền thì mở lại được.
 await manager.selectOption('#round',{label:'Đợt thiếu điểm · 2026-2027'});
 await go(manager,'publish');
 const reopen=url=>url.pathname.endsWith('/results/reopen');
 await manager.route(reopen,route=>route.fulfill({status:403,contentType:'application/json',body:'{}'}));
 await manager.fill('#reopen [name=until]',await manager.evaluate(async()=>(await import('/ui.js')).dateText(Date.now()+3*86400000)));
 await manager.fill('#reopen [name=reason]','Thiếu phiếu của thư ký');
 await manager.click('#reopen .btn-primary');
 await manager.getByText('Chỉ quản trị viên quản lý toàn bộ sinh viên').waitFor();
 await manager.unroute(reopen);
 await manager.click('#reopen .btn-primary');
 await manager.getByText('Đã mở lại hạn và báo cho giảng viên còn thiếu điểm.').waitFor();
 console.log('Đã kiểm tra mở lại hạn nhập điểm');
 // UC02: ngày hiện và gửi đúng kiểu ngày/tháng/năm, lỗi ô nhập báo bằng tiếng Việt.
 await go(manager,'rounds');
 await manager.click('summary');
 const first=manager.locator('#create [name=m0]');
 const problem=()=>first.evaluate(el=>{el.checkValidity();return el.validationMessage});
 assert.equal(await problem(),'Vui lòng điền vào ô này.');
 await first.fill('02/10/2027');
 assert.match(await problem(),/^Nhập ngày\/tháng\/năm/);
 await manager.fill('#create [name=name]','Đợt thử ngày');
 await manager.fill('#create [name=academicYear]','2026-2027');
 for(let i=0;i<12;i++)await manager.fill(`#create [name=m${i}]`,`${13+i}/02/2027 08:00`);
 let sent=null;
 const roundsApi=url=>url.pathname==='/api/rounds';
 await manager.route(roundsApi,route=>{
  if(route.request().method()!=='POST')return route.continue();
  sent=route.request().postDataJSON();
  return route.fulfill({status:200,contentType:'application/json',body:'{"id":"thu"}'});
 });
 await first.fill('31/02/2027 08:00');
 await manager.click('#create .btn-primary');
 await manager.getByText('Ngày giờ 31/02/2027 08:00 không có thật.').waitFor();
 assert.equal(sent,null);
 // Nút lịch mở đúng ngày đang gõ, chọn xong thì ô chữ nhận kiểu Việt Nam.
 await first.fill('09/02/2027 07:30');
 await manager.evaluate(()=>{HTMLInputElement.prototype.showPicker=function(){window.opened=this.value;this.value='2027-02-10T08:00';this.dispatchEvent(new Event('input',{bubbles:true}))}});
 await manager.locator('#create [data-pick]').first().click();
 assert.equal(await manager.evaluate(()=>window.opened),'2027-02-09T07:30');
 assert.equal(await first.inputValue(),'10/02/2027 08:00');
 await manager.click('#create .btn-primary');
 await manager.getByText('Đã tạo đợt nháp.').waitFor();
 assert.equal(sent.milestones[0].at,new Date(2027,1,10,8).toISOString());
 assert.equal(sent.milestones[11].at,new Date(2027,1,24,8).toISOString());
 await manager.unroute(roundsApi);
 // UC13: ô giờ bảo vệ cũng đúng kiểu và vẫn chặn ngoài khung giờ. Demo không có đồ án chờ xếp nên giả lập.
 const ready=url=>url.pathname.endsWith('/committees/ready');
 const planning=url=>/\/api\/rounds\/[^/]+\/committees$/.test(url.pathname);
 let plan=null;
 await manager.route(ready,route=>route.fulfill({status:200,contentType:'application/json',body:'[{"thesisId":"t1","studentName":"A","studentCode":"1","supervisorName":"B","reviewerName":"C"}]'}));
 await manager.route(planning,route=>{
  if(route.request().method()!=='POST')return route.continue();
  plan=route.request().postDataJSON();
  return route.fulfill({status:200,contentType:'application/json',body:JSON.stringify({...plan,id:'thu'})});
 });
 await manager.selectOption('#round',{label:'Đồ án tốt nghiệp · Học kỳ I · 2026-2027'});
 await go(manager,'committees');
 const start=manager.locator('#committee [name=start]'),earliest=await start.inputValue();
 assert.match(earliest,/^\d{2}\/\d{2}\/\d{4} \d{2}:\d{2}$/);
 await manager.check('#committee [name=thesis]');
 for(let i=0;i<3;i++)await manager.selectOption(`#committee [name=role${i}]`,{index:i+1});
 await start.fill('01/01/2020 08:00');
 await manager.click('#committee .btn-primary');
 await manager.getByText('Buổi bảo vệ phải nằm trong khoảng').waitFor();
 assert.equal(plan,null);
 await start.fill(earliest);
 await manager.click('#committee .btn-primary');
 await manager.getByText('Đã lập hội đồng cho 1 đồ án').waitFor();
 assert.equal(await manager.evaluate(async at=>(await import('/ui.js')).dateText(at),plan.start),earliest);
 await manager.unroute(ready);await manager.unroute(planning);
 console.log('Đã kiểm tra ngày giờ kiểu Việt Nam');
 await student.click('.logout');
 await student.waitForSelector('#signin');
 assert.equal(await student.title(),'Đăng nhập · Đồ án HUST');
 assert.deepEqual(errors,[]);
 console.log('Đã kiểm tra tiến độ, nháp, công bố, kết quả, PDF cuối, thông báo và đăng xuất');
}finally{await browser.close()}
