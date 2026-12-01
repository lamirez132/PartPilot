import {generate} from './geometry.js';
let wasm;
onmessage=async({data})=>{
 try{if(data.wasm)wasm=data.wasm;const r=await generate(data.plan,wasm);postMessage({id:data.id,...r},[r.step.buffer])}
 catch(e){postMessage({id:data.id,error:e.message||'几何引擎无法生成此实体'})}
};
