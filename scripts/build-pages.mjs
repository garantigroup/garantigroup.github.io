import {mkdir,cp,rm} from 'node:fs/promises';
const root=new URL('../',import.meta.url);
const out=new URL('dist/',root);
await rm(out,{recursive:true,force:true});
await mkdir(out,{recursive:true});
for(const name of ['assets','home-v2.css','home-v2.js','admin-v2.css','index.html','admin.html','upgrade.css','upgrade.js','site-config.js','firebase-client.js','firebase-validation.js','project-upload.js','chat-widget.js','chat-widget.css','ai-admin.js']){
 await cp(new URL(name,root),new URL(name,out),{recursive:true});
}
