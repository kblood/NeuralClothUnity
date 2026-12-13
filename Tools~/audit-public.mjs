// SPDX-License-Identifier: Apache-2.0
// Audit staged public text and all commit author/committer identities before pushing.
import {execFileSync} from 'node:child_process';
const git=(...args)=>execFileSync('git',args,{windowsHide:true,maxBuffer:32*1024*1024});
const expected='kblood <8323452+kblood@users.noreply.github.com>';
const identities=git('log','--format=%an <%ae>|%cn <%ce>').toString().trim().split('\n');
let failures=0,files=0;
for(const row of identities)for(const identity of row.trim().split('|'))if(identity!==expected){console.error('Unexpected commit identity');failures++;}
const patterns=[
  /(?:^|[\s"'=])(?:[A-Za-z]:[\\/]|\\\\[A-Za-z0-9.-]+\\)/m,
  /\/(?:Users|home)\/[^\s/]+/,
  /(?:github_pat_|ghp_)[A-Za-z0-9_]{20,}|-----BEGIN [A-Z ]*PRIVATE KEY-----/,
  /\b(?:10\.\d{1,3}\.\d{1,3}\.\d{1,3}|192\.168\.\d{1,3}\.\d{1,3}|172\.(?:1[6-9]|2\d|3[01])\.\d{1,3}\.\d{1,3})\b/,
  /\b(?:DESKTOP|LAPTOP)-[A-Z0-9]{5,}\b/i,
];
for(const path of git('ls-files','-z').toString().split('\0').filter(Boolean)){
  const bytes=git('show',':'+path);if(bytes.includes(0))continue;
  const text=bytes.toString();files++;
  if(patterns.some(p=>p.test(text))){console.error('Private-path/token pattern in '+path);failures++;}
  const emails=text.match(/[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}/g)??[];
  if(emails.some(e=>e!=='8323452+kblood@users.noreply.github.com')){console.error('Unapproved address in '+path);failures++;}
}
console.log(`Audited ${files} staged text files and ${identities.length} commit identities: ${failures} findings`);
process.exitCode=failures?1:0;
