import {chromium} from 'playwright-core';
import assert from 'node:assert/strict';
const browser=await chromium.launch({channel:'msedge',headless:true});
const errors=[];
async function login(role,width=1360){
 const page=await browser.newPage({ignoreHTTPSErrors:true,viewport:{width,height:900}});
 page.setDefaultTimeout(12000);
 page.on('pageerror',e=>errors.push(e.message));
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
 assert.deepEqual(errors,[]);
}finally{await browser.close()}
