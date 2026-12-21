import {mkdirSync, copyFileSync, cpSync} from 'node:fs';
import {fileURLToPath} from 'node:url';
process.chdir(fileURLToPath(new URL('.',import.meta.url)));
const out='public/vendor/';
mkdirSync(out,{recursive:true});
for(const file of ['bootstrap/dist/css/bootstrap.min.css','bootstrap-icons/font/bootstrap-icons.min.css',
    '@microsoft/signalr/dist/browser/signalr.min.js', ...[400,500,600,700].map(w=>'@fontsource/be-vietnam-pro/'+w+'.css')])
    copyFileSync('node_modules/'+file,out+file.split('/').pop());
cpSync('node_modules/bootstrap-icons/font/fonts',out+'fonts',{recursive:true});
cpSync('node_modules/@fontsource/be-vietnam-pro/files',out+'files',{recursive:true});
