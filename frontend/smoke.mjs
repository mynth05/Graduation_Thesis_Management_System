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
 await page.click('#signin button.btn-primary');
 await page.waitForSelector('.hero');
 assert(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
 console.log('Đăng nhập',role,width);
 return page;
}
try{
 const student=await login('student');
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
  await page.click('nav [href="#'+name+'"]');
  await page.waitForSelector('#page h1');
 };
 const textFile={name:'notes.txt',mimeType:'text/plain',buffer:Buffer.from('Kiểm thử tiến độ')};
 await go(admin,'credits');
 await admin.fill('#credit0 input','7');
 await admin.click('#credit0 button');
 await admin.getByText('Đã lưu thay đổi.').waitFor();
 await go(admin,'rounds');
 await admin.waitForSelector('#q0');
 assert(await admin.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
 await go(student,'register');
 await student.selectOption('[name=lecturerId]',{index:1});
 await student.fill('[name=message]','Hướng dẫn đồ án');
 await student.click('#register button');
 await student.getByText('Chờ duyệt',{exact:true}).waitFor();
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
 const firstNotice=await student.locator('[data-read]').first().getAttribute('data-read');
 await student.locator('[data-read]').first().click();
 await student.locator('[data-read="'+firstNotice+'"]').waitFor({state:'detached'});
 // UC11, UC12, UC14, UC22: danh sách gồm mọi đợt, mỗi hồ sơ ghi rõ tên đợt.
 const mentor=await login('mentor'),reviewer=await login('reviewer');
 await go(mentor,'grading');
 assert.equal(await mentor.locator('#rounds').innerText(),'Tất cả các đợt');
 for(const name of ['Đợt chờ công bố','Đợt có đồ án dở dang'])await mentor.locator('#page').getByText(name).first().waitFor();
 for(const name of ['evaluate','dossiers','grading']){
  await go(reviewer,name);
  assert.equal(await reviewer.locator('#rounds').innerText(),'Tất cả các đợt');
  await reviewer.locator('#page').getByText('Đợt chờ công bố').first().waitFor({state:'attached'});
 }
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
 await manager.fill('#reopen [name=until]',new Date(Date.now()+3*86400000).toISOString().slice(0,16));
 await manager.fill('#reopen [name=reason]','Thiếu phiếu của thư ký');
 await manager.click('#reopen button');
 await manager.getByText('Chỉ quản trị viên quản lý toàn bộ sinh viên').waitFor();
 await manager.unroute(reopen);
 await manager.click('#reopen button');
 await manager.getByText('Đã mở lại hạn và báo cho giảng viên còn thiếu điểm.').waitFor();
 console.log('Đã kiểm tra mở lại hạn nhập điểm');
 await student.click('.logout');
 await student.waitForSelector('#signin');
 assert.deepEqual(errors,[]);
 console.log('Đã kiểm tra tiến độ, nháp, công bố, kết quả, PDF cuối, thông báo và đăng xuất');
}finally{await browser.close()}
