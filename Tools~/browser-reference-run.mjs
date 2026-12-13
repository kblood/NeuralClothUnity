// SPDX-License-Identifier: Apache-2.0
import fs from 'node:fs';
import puppeteer from 'puppeteer-core';
if(process.env.OPENCITY_LOCK_HELD!=='1')throw new Error('Use the GPU broker');
const args=Object.fromEntries(process.argv.slice(2).map(s=>s.replace(/^--/,'').split('=')));
if(!/^http:\/\/127\.0\.0\.1:\d+$/.test(args.server??''))throw new Error('Missing prepared loopback server');
const executablePath=[process.env.CHROME,'C:/Program Files/Google/Chrome/Application/chrome.exe'].find(p=>p&&fs.existsSync(p));
let browser;
try{
  browser=await puppeteer.launch({executablePath,headless:true,timeout:180000,protocolTimeout:600000,args:['--enable-unsafe-webgpu','--disable-renderer-backgrounding']});
  console.log(`Reference Chrome pid=${browser.process().pid}`);
  const page=await browser.newPage();await page.goto(args.server+'/Tools~/browser-reference.html',{timeout:180000,waitUntil:'domcontentloaded'});
  await page.waitForFunction(()=>window.ready,{timeout:180000});
  const result=await page.evaluate(()=>window.runReference());
  fs.mkdirSync(new URL('../test-results/',import.meta.url),{recursive:true});
  fs.writeFileSync(new URL('../test-results/browser-fp32.json',import.meta.url),JSON.stringify(result,null,2));
  console.log(`Saved ${result.samples.length} browser FP32 reference snapshots`);
}finally{await browser?.close();}
