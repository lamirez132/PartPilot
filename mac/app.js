import {SectionView} from './section-view.js';
import {channelPlan} from './channel-plan.js';
import {describe,existingDescription} from './free.js';
import {generate} from './geometry.js';
import * as T from 'three';
import {STLLoader} from 'three/examples/jsm/loaders/STLLoader.js';
import {OrbitControls} from 'three/examples/jsm/controls/OrbitControls.js';
import {GLTFExporter} from 'three/examples/jsm/exporters/GLTFExporter.js';
import {zipSync,strToU8} from 'fflate';
import {defaults,labels,validate} from './contract.js';
const $=id=>document.getElementById(id),bridge=(cmd,args={})=>window.webkit.messageHandlers.app.postMessage({cmd,...args});
const uid=()=>crypto.randomUUID(),status=(s,err=false)=>{ $('status').textContent=s;$('status').className=err?'err':''};
const safe=fn=>async(...args)=>{try{await fn(...args)}catch(e){status(e.message||String(e),true)}};
const bytes64=bytes=>{let str='';for(let i=0;i<bytes.length;i+=16384)str+=String.fromCharCode(...bytes.subarray(i,i+16384));return btoa(str)};
let worker;
const scene=new T.Scene(),cam=new T.PerspectiveCamera(36,1,.01,100000),renderer=new T.WebGLRenderer({antialias:true,stencil:true});
renderer.setClearColor(0xe3ece7);renderer.setPixelRatio(Math.min(devicePixelRatio,2));$('canvas').append(renderer.domElement);
cam.up.set(0,0,1);const controls=new OrbitControls(cam,renderer.domElement);controls.addEventListener('change',()=>renderer.render(scene,cam));
scene.add(new T.HemisphereLight(0xffffff,0x8c9b9b,2.1));let light=new T.DirectionalLight(0xffffff,2.4);light.position.set(2,-3,5);scene.add(light);
function fit(){if(!model)return;let box=new T.Box3().setFromObject(model),c=box.getCenter(new T.Vector3()),size=box.getSize(new T.Vector3()).length();let dir=({'前':[0,-1,0],'后':[0,1,0],'左':[-1,0,0],'右':[1,0,0],'上':[0,-.0001,1],'下':[0,-.0001,-1]})[$('orientation').value]||[1,-1,.8];cam.near=size*.0001;cam.far=size*100;cam.updateProjectionMatrix();cam.position.copy(c).addScaledVector(new T.Vector3(...dir).normalize(),1.7*size/Math.min(1,cam.aspect));controls.target.copy(c);controls.update();renderer.render(scene,cam)}
new ResizeObserver(()=>{let {clientWidth:w,clientHeight:h}=$('canvas');renderer.setSize(w,h);cam.aspect=w/h;cam.updateProjectionMatrix();fit()}).observe($('canvas'));
$('fit').onclick=fit;$('orientation').onchange=fit;
let project=uid(),versions=[],revision=null,answers=[],images=[],view=null,model,freePlan=null;
let busy=false,generation=0;
function current(){return versions.find(v=>v.id===revision)}
let picked=null,highlight=null,press=null;
const section=new SectionView(scene,renderer);
function refreshSection(){
 const depth=section.update(model,$('cutAxis').value,Number($('cutDepth').value),$('cutFlip').checked);
 $('cutDepth').hidden=$('cutFlipLabel').hidden=depth==null;$('cutValue').textContent=depth==null?'':depth.toFixed(2)+' mm';
 if(highlight)highlight.material.clippingPlanes=model.material.clippingPlanes;
 renderer.render(scene,cam);
}
for(const id of ['cutAxis','cutDepth','cutFlip'])$(id).oninput=refreshSection;
function unselect(){
 picked=null;
 if(highlight){scene.remove(highlight);highlight.geometry.dispose();highlight.material.dispose();highlight=null}
 $('pickFace').disabled=true;
}

function controlsState(){
 $('pickFace').disabled=busy||!highlight;
 for(const id of ['analyze','renameProject','project','historyBtn','sample','history','apply','add','report','files'])$(id).disabled=busy;
 $('undo').disabled=busy||!current()?.parent;
 $('export').disabled=$('step').disabled=busy||!view;
 $('prompt').disabled=busy;
}
function locking(fn){return safe(async(...args)=>{
 if(busy)return;
 busy=true;controlsState();
 try{await fn(...args)}finally{busy=false;$('cancel').hidden=true;controlsState();$('prompt').focus()}
})}
const partName=p=>p.kind==='free'?p.name:p.kind==='plate'?'矩形安装板':'同轴轴套';
function renderChat(){
 const chat=$('chat');chat.replaceChildren();
 for(const turn of answers){
  for(const [who,body,cls] of [['你',turn.prompt,'user'],['助手',turn.reply?.note,'assistant']]){
   if(!body)continue;const line=document.createElement('div'),label=document.createElement('small');line.className='turn '+cls;label.textContent=who;line.append(label,document.createTextNode(body));chat.append(line)
  }
 }
 chat.scrollTop=chat.scrollHeight;
}
function form(p){
 $('design').hidden=!p;freePlan=p?.kind==='free'?p:null;
 $('fields').replaceChildren();$('kind').value=p?.kind||'';$('apply').hidden=!p||!!freePlan;
 if(!p)return;
 if(freePlan){
  p.features.forEach((f,i)=>{let title=document.createElement('div'),detail=document.createElement('p');
   title.className='stepTitle';title.textContent=(i+1)+'. '+f.label;detail.textContent=describe(f);$('fields').append(title,detail)});
 }else{
  for(const k of Object.keys(defaults[p.kind]).filter(k=>k!=='kind')){
   const label=document.createElement('label'),input=document.createElement('input');
   label.textContent=labels[k];input.type='number';input.step='any';input.id='p_'+k;input.value=p[k];label.append(input);$('fields').append(label);
  }
 }
}
function updateHistory(){
 const el=$('history');el.replaceChildren(new Option('选择版本…',''));
 versions.forEach((v,i)=>el.add(new Option('第 '+(i+1)+' 版 · '+partName(v.plan),v.id)));el.value=revision||'';controlsState();
}
function showImages(){const el=$('images');el.replaceChildren();images.forEach((src,i)=>{
 const b=document.createElement('button'),img=document.createElement('img');img.src=src;b.title='移除图片';b.append(img);b.onclick=()=>{if(!busy){images.splice(i,1);showImages()}};el.append(b)
})}
async function persist(next=versions,selected=revision,thread=answers,attachments=images,cmd='persist'){
 const suggestion=next.length?partName(next.find(v=>v.id===selected)?.plan||next.at(-1).plan):thread[0]?.prompt?.trim().slice(0,24)||'未命名项目';
 const name=await bridge(cmd,{suggestion,project,data:JSON.stringify({project,versions:next,selected,thread,attachments})});
 if(name)$('projectLabel').textContent=name;
}
$('pickFace').onclick=()=>{unselect();renderer.render(scene,cam);status('已清除选面')};
renderer.domElement.addEventListener('pointerdown',e=>{press=e.button===0?[e.clientX,e.clientY]:null});
renderer.domElement.addEventListener('pointermove',e=>{if(press&&Math.hypot(e.clientX-press[0],e.clientY-press[1])>4)press=null});
renderer.domElement.addEventListener('pointercancel',()=>{press=null});
renderer.domElement.addEventListener('click',e=>{
 if(!press||!model||busy||Math.hypot(e.clientX-press[0],e.clientY-press[1])>4)return;
 press=null;const box=renderer.domElement.getBoundingClientRect(),ray=new T.Raycaster();
 ray.setFromCamera(new T.Vector2(2*(e.clientX-box.left)/box.width-1,1-2*(e.clientY-box.top)/box.height),cam);
 const hits=ray.intersectObject(model,false);
 const hit=hits.find(h=>!section.group.visible||section.plane.distanceToPoint(h.point)>=-1e-7);
 if(section.group.visible&&section.plane.distanceToPoint(ray.ray.origin)<0){
  const cross=ray.ray.intersectPlane(section.plane,new T.Vector3());
  if(cross){
   model.material.side=T.DoubleSide;
   let crossings;try{crossings=ray.intersectObject(model,false)}finally{model.material.side=T.FrontSide}
   const distance=cross.distanceTo(ray.ray.origin);
   const last=crossings.filter(h=>h.distance<distance-1e-7).at(-1);
   if(last&&last.face.normal.dot(ray.ray.direction)<0){unselect();renderer.render(scene,cam);status('这里是剖切截面。请点选实际零件表面继续建模。');return}
  }
 }
 if(!hit)return;
 const group=view.r.mesh.faceGroups.find(g=>hit.faceIndex*3>=g.start&&hit.faceIndex*3<g.start+g.count);if(!group)return;
 unselect();const geom=new T.BufferGeometry(),source=model.geometry;
 geom.setAttribute('position',source.getAttribute('position'));geom.setIndex(source.index);geom.setDrawRange(group.start,group.count);
 highlight=new T.Mesh(geom,new T.MeshBasicMaterial({color:0x267bfa,polygonOffset:true,polygonOffsetFactor:-2,polygonOffsetUnits:-2,clippingPlanes:model.material.clippingPlanes}));
 scene.add(highlight);$('pickFace').disabled=false;renderer.render(scene,cam);
 const axis=hit.face.normal.toArray().findIndex(n=>Math.abs(n)>.999999);
 if(!group.planar||axis<0){status('已高亮该面。当前可继续建模的面须为平行 XY、YZ 或 ZX 的平面。');return}
 const point=hit.point.toArray().map(n=>+n.toFixed(5));picked={point,plane:['YZ','ZX','XY'][axis],start:point[axis]};
 status('已选择 '+picked.plane+' 平面，可直接描述在此面添加的特征。')
});
function clearModel(){
 unselect();section.clear();
 if(model){scene.remove(model);model.geometry.dispose();model.material.dispose();model=null}
 view=null;renderer.render(scene,cam);$('measure').textContent='';$('title').textContent='三维预览';form(null)
}
function reset(){$('cutAxis').value='off';$('cutDepth').hidden=$('cutFlipLabel').hidden=true;$('cutValue').textContent='';$('projectLabel').textContent='新项目';clearModel();project=uid();versions=[];revision=null;answers=[];images=[];showImages();renderChat();$('usage').textContent='';$('prompt').value='';updateHistory();status('从第一步开始，尺寸齐全时会自动显示预览。');$('prompt').focus()}
async function calculate(p){
 validate(p);status('正在计算本步实体…');
 try{return await compute(p)}catch(e){return await generate(p,Uint8Array.from(atob(window.wasm64),c=>c.charCodeAt(0)))}
}
function display(p,r){
 const g=new T.BufferGeometry();g.setAttribute('position',new T.Float32BufferAttribute(r.mesh.vertices,3));g.setAttribute('normal',new T.Float32BufferAttribute(r.mesh.normals,3));g.setIndex(r.mesh.triangles);
 const direction=model?cam.position.clone().sub(controls.target).normalize():null;
 clearModel();model=new T.Mesh(g,new T.MeshStandardMaterial({color:0x478078,roughness:.48,metalness:.20}));scene.add(model);fit();
 if(direction){const distance=cam.position.distanceTo(controls.target);cam.position.copy(controls.target).addScaledVector(direction,distance);controls.update();renderer.render(scene,cam)}
 view={p,r};section.attach(model);refreshSection();form(p);$('title').textContent=partName(p);$('measure').textContent='当前预览 · 第 '+(versions.findIndex(v=>v.id===revision)+1)+' 版　｜　'+r.volume.toFixed(3)+' mm³';updateHistory();
}
async function savePreview(p,r,prompt,thread){
 const v={id:uid(),parent:revision,plan:p,prompt,images:[...images],answers:thread,note:thread.at(-1)?.reply?.note||''};
 const next=[...versions,v];await persist(next,v.id,thread,[]);
 versions=next;revision=v.id;answers=thread;images=[];showImages();renderChat();display(p,r);status('本步已保存。继续描述下一步，或导出当前预览。')
}
async function showVersion(v){
 const r=await calculate(v.plan),thread=[...(v.answers||[])];await persist(versions,v.id,thread,[]);
 revision=v.id;answers=thread;images=[];$('prompt').value='';showImages();renderChat();display(v.plan,r);status('已回到选中的预览，可从这里继续建模。')
}
async function restore(data){
 if(!Array.isArray(data?.versions)||!data.project)throw Error('项目文件无效');
 const v=data.versions.find(x=>x.id===data.selected)||data.versions.at(-1);
 const r=v?await calculate(v.plan):null;
 clearModel();project=data.project;versions=data.versions;revision=v?.id||null;answers=data.thread||v?.answers||[];images=data.attachments||[];$('prompt').value='';
 showImages();renderChat();if(v)display(v.plan,r);updateHistory();status('项目已打开，可继续对话。')
}
$('renameProject').onclick=locking(async()=>{await persist(versions,revision,answers,images,'renameProject')});
$('project').onclick=reset;$('historyBtn').onclick=locking(async()=>{const s=await bridge('open');if(s){const data=JSON.parse(s);await restore(data);$('projectLabel').textContent=data.openedName||'已打开项目'}});
$('history').onchange=locking(async()=>{const v=versions.find(v=>v.id===$('history').value);try{if(v)await showVersion(v)}finally{updateHistory()}});
$('undo').onclick=locking(async()=>{const parent=versions.find(v=>v.id===current()?.parent);if(parent)await showVersion(parent)});
$('settings').onclick=safe(()=>bridge('settings'));
$('sample').onchange=locking(async()=>{const k=$('sample').value;if(k){const p=defaults[k],r=await calculate(p);reset();$('sample').value='';await savePreview(p,r,'离线样件',[])}});
async function addFiles(files){if(busy)return;for(const f of files){if(!['image/png','image/jpeg'].includes(f.type)||f.size>5*1024*1024||images.length>=3)throw Error('最多 3 张 PNG/JPEG，每张不超过 5 MB');images.push(await new Promise((ok,no)=>{let r=new FileReader();r.onload=()=>ok(r.result);r.onerror=no;r.readAsDataURL(f)}));showImages()}}
$('add').onclick=()=>$('files').click();$('files').onchange=safe(async e=>{await addFiles(e.target.files);e.target.value=''});
document.onpaste=safe(e=>addFiles(e.clipboardData.files));document.ondragover=e=>e.preventDefault();document.ondrop=safe(e=>{e.preventDefault();return addFiles(e.dataTransfer.files)});
function selectedBase(p){
 if(!picked||!p||p.kind==='free')return p;
 const circle=(op,label,x,y,diameter,depth)=>({op,label,plane:'XY',start:0,profile:'circle',points:[[x,y]],diameter,depth,facePoint:null});
 const features=[];
 if(p.kind==='plate'){
  features.push({op:'add',label:'底板',plane:'XY',start:0,profile:'polygon',points:[[0,0],[p.length,0],[p.length,p.width],[0,p.width]],diameter:null,depth:p.thickness,facePoint:null});
  if(p.holes)for(const x of [p.marginX,p.length-p.marginX])for(const y of [p.marginY,p.width-p.marginY])features.push(circle('cut','安装孔',x,y,p.diameter,p.thickness));
 }else{
  features.push(circle('add','轴套外形',0,0,p.outer,p.length),circle('cut','轴套内孔',0,0,p.inner,p.length));
 }
 return {kind:'free',name:partName(p),features};
}
$('analyze').onclick=locking(async()=>{
 const prompt=$('prompt').value.trim();if(!prompt&&!images.length)throw Error('请输入本步需求或添加参考图');
 const ticket=++generation,base=selectedBase(current()?.plan||null),previous=answers;
 const turn={prompt:prompt||'（参考图）',reply:{status:'waiting',note:'正在理解本步需求…'}};
 answers=[...previous,turn];renderChat();$('cancel').hidden=false;status(base?'当前预览已保留，正在理解下一步…':'正在理解第一步…');
 try{
  const conversation=previous.slice(-16).map(t=>({user:t.prompt,status:t.reply?.status,assistant:t.reply?.note}));
  let a=!base&&!images.length&&!picked?channelPlan(prompt):null;
  if(a){$('usage').textContent='本机识别钣金尺寸'}else{
   const request=async repair=>{
    const raw=await bridge('ai',{project,prompt,images,context:JSON.stringify({currentPlan:base,selectedFace:picked,conversation,...(repair?{repair}: {})})});
    const response=JSON.parse(raw);$('usage').textContent=(response.provider||'模型')+' · 项目联网 '+response.calls+' / '+response.limit+' 次';return JSON.parse(response.text)
   };
   a=await request();if(ticket!==generation)return;
   if(a.status==='ready'&&['fillet','chamfer'].includes(a.features?.[0]?.op)&&(!base||a.mode==='replace')){
    status('方案在建立实体前选了边，正在重新整理建模顺序…');
    a=await request('上一方案在建立实体前选边。依据完整需求返回正确计划；钣金折弯半径用 bentSheet.innerRadius，保留用户的所有尺寸和操作。缺尺寸时追问。');
    if(ticket!==generation)return;
   }
  }
  turn.reply={status:a.status,note:a.note};renderChat();
  if(a.status!=='ready'){await persist();$('prompt').value='';status(base?'仍显示上一步的预览。请在对话中补充。':'请在对话中补充这一步所需的信息。');return}
  if(picked){
   if(a.mode!=='append'||!a.features?.length||!['add','cut','revolve','revolveCut','holeWizard','shell'].includes(a.features[0].op)||a.features[0].plane!==picked.plane||Math.abs(a.features[0].start-picked.start)>.001)throw Error('方案没有从所选面开始，请说明在该面上要添加的特征');
   a.features[0].facePoint=picked.point
  }
  const features=a.mode==='append'&&base?.kind==='free'?[...base.features,...a.features]:a.features;
  const p={kind:'free',name:a.name,features};const r=await calculate(p);
  if(ticket!==generation)return;
  $('cancel').hidden=true;await savePreview(p,r,prompt,answers);$('prompt').value=''
 }catch(e){
  if(ticket!==generation)return;
  turn.reply={status:'error',note:'本步未生成。'+(e.message||String(e))};renderChat();await persist();status(base?'仍显示上一步，可修改描述后重试。':'可修改描述后重试。',true)
 }
});
$('prompt').onkeydown=e=>{if((e.metaKey||e.ctrlKey)&&e.key==='Enter'){e.preventDefault();$('analyze').click()}};
$('cancel').onclick=safe(async()=>{++generation;const t=answers.at(-1);if(t)t.reply={status:'cancelled',note:'已取消本步。'};renderChat();$('cancel').hidden=true;await bridge('cancel');await persist();status('已取消，已保存的预览仍可使用。')});
$('apply').onclick=locking(async()=>{
 const p={kind:$('kind').value};for(const k of Object.keys(defaults[p.kind]).filter(k=>k!=='kind'))p[k]=Number($('p_'+k).value);
 const r=await calculate(p);await savePreview(p,r,'调整样件参数',answers)
});
function compute(plan){if(worker)worker.terminate();const url=URL.createObjectURL(new Blob([window.workerSource],{type:'text/javascript'}));const w=new Worker(url);worker=w;return new Promise((resolve,reject)=>{let timer=setTimeout(()=>{w.terminate();reject(Error('建模超时'))},45000);w.onerror=e=>{clearTimeout(timer);URL.revokeObjectURL(url);w.terminate();reject(Error(e.message||'本地建模引擎加载失败'))};w.onmessage=e=>{clearTimeout(timer);URL.revokeObjectURL(url);w.terminate();e.data.error?reject(Error(e.data.error)):resolve(e.data)};w.postMessage({wasm:Uint8Array.from(atob(window.wasm64),c=>c.charCodeAt(0)),plan})})}
async function digest(bytes){let h=await crypto.subtle.digest('SHA-256',bytes);return Array.from(new Uint8Array(h),v=>v.toString(16).padStart(2,'0')).join('')}
async function pack(){let {p,r}=view,rev=revision,proj=project,obj=model;const json=x=>strToU8(JSON.stringify(x,null,2));const schemaVersion=p.kind==='free'?(p.features.some(f=>f.op==='bentSheet')?7:p.features.some(f=>['loft','shell','circularPattern','gridPattern','sweep','sheetBase'].includes(f.op)||f.angle!=null||p.features[f.seed-1]?.op==='holeWizard')?6:p.features.some(f=>f.op==='holeWizard')?5:p.features.some(f=>f.depth<0||f.facePoint||['linearPattern','mirror'].includes(f.op))?4:p.features.some(f=>!['add','cut'].includes(f.op))?3:2):1;const plan={schemaVersion,units:'mm',project:proj,revision:rev,parameters:p,expectedVolume:r.volume,...(p.kind==='free'?{measurements:r.measurements}:{})};
 const preview=obj.clone();preview.scale.setScalar(.001);preview.rotation.x=-Math.PI/2;preview.updateMatrixWorld(true);
 const glb=await new GLTFExporter().parseAsync(preview,{binary:true});const files={'plan.json':json(plan),'geometry/model.step':r.step,'preview/model.glb':new Uint8Array(glb),'reports/mac-check.json':json({valid:true,solids:1,volumeMM3:r.volume}),'requirements.md':strToU8((current()?.answers||[]).map(t=>t.prompt+'\n'+(t.reply?.note||'')).join('\n')+'\n'+(p.kind==='free'?p.features.map(describe):Object.entries(p).map(([k,v])=>(labels[k]||k)+' = '+v)).join('\n'))};
 let hashes={};for(let [name,b] of Object.entries(files))hashes[name]=await digest(b);files['manifest.json']=json({schemaVersion,project:proj,revision:rev,hashes});return zipSync(files,{level:3})}
$('export').onclick=safe(async()=>{let v=revision;let data=await pack();if(v!==revision||!view)throw Error('版本已变化，请重新导出');await bridge('save',{name:'零件-'+v.slice(0,8)+'.partjob',data:bytes64(data)})});
$('step').onclick=safe(()=>bridge('save',{name:'零件-'+revision.slice(0,8)+'.step',data:bytes64(view.r.step)}));
$('report').onclick=safe(async()=>{let s=await bridge('report');if(!s)return;let r=JSON.parse(s);if(r.revision!==revision||r.project!==project)throw Error('报告与当前项目版本不符');let current=versions.find(v=>v.id===revision);if(!current||!view)throw Error('请先打开并生成对应版本');current.report=r;await persist();status(r.verified?'Windows 已验证 · '+r.output:r.error||'Windows 待验证')});
reset();bridge('ready').catch(()=>{});

let releasePreview=()=>{};
$('editDialog').addEventListener('close',()=>releasePreview());
$('partStl').onchange=safe(async()=>{
 const file=$('partStl').files[0],session=editProject;if(!file)return;
 try{
  if(!/\.stl$/i.test(file.name)||file.size>64*1024*1024)throw Error('请选择 64 MB 以内的 STL');
  const bytes=await file.arrayBuffer();if(session!==editProject||!$('editDialog').open)return;
  const g=new STLLoader().parse(bytes);g.computeBoundingSphere();
  if(!(g.boundingSphere.radius>0&&Number.isFinite(g.boundingSphere.radius))){g.dispose();throw Error('STL 没有有效三角面')}
  releasePreview();const el=$('partMesh');el.hidden=false;$('partImage').hidden=true;
  const r=new T.WebGLRenderer({antialias:true}),sc=new T.Scene(),c=new T.PerspectiveCamera(38,el.clientWidth/220,.01,100);
  r.setSize(el.clientWidth,220);r.setClearColor(0xe3ece7);el.replaceChildren(r.domElement);
  const material=new T.MeshNormalMaterial(),mesh=new T.Mesh(g,material);g.center();mesh.scale.setScalar(1/g.boundingSphere.radius);sc.add(mesh);
  c.position.set(2,2,2);const orbit=new OrbitControls(c,r.domElement);const draw=()=>r.render(sc,c);orbit.addEventListener('change',draw);orbit.update();draw();
  $('partPreviewState').textContent='原件参考模型 · '+file.name+' · 拖动旋转，滚轮缩放';
  releasePreview=()=>{orbit.dispose();material.dispose();g.dispose();r.dispose();r.forceContextLoss();el.replaceChildren();el.hidden=true;releasePreview=()=>{}};
 }catch(e){$('partPreviewState').textContent='预览失败：'+e.message}
});
let imported,indexData,change,editThread,editProject;
$('existing').onclick=locking(async()=>{
 const raw=await bridge('importPart');if(!raw)return;
 imported=JSON.parse(raw);editProject=uid();indexData=change=null;editThread=[];
 $('partStl').value='';$('partMesh').hidden=true;$('partImage').hidden=!imported.preview;
 if(imported.preview)$('partImage').src=imported.preview;else $('partImage').removeAttribute('src');
 $('partPreviewState').textContent=imported.preview?'原零件静态预览':'macOS 未提供此零件的缩略图。可从 SolidWorks 另存 STL，在这里查看原件。';
 $('editState').textContent='';
 $('editTitle').textContent=imported.name;$('editLog').textContent='已导入，可以直接描述要修改的特征和目标尺寸。';$('editPrompt').value='';
 $('editSend').disabled=false;$('editExport').disabled=true;$('editDialog').showModal();
});
$('editClose').onclick=()=>$('editDialog').close();
const editAction=fn=>async()=>{
 const ids=['editClose','editSend','editExport','loadIndex'];ids.forEach(id=>$(id).disabled=true);
 $('editDialog').oncancel=e=>e.preventDefault();
 try{await fn()}catch(e){$('editState').textContent='操作失败：'+(e.message||String(e));$('editLog').scrollTop=$('editLog').scrollHeight}
 finally{$('editPrompt').disabled=false;$('editDialog').oncancel=null;$('editClose').disabled=$('loadIndex').disabled=false;$('editSend').disabled=false;$('editExport').disabled=!change}
};
$('loadIndex').onclick=editAction(async()=>{
 const raw=await bridge('index');if(!raw)return;
 const data=JSON.parse(raw);if(data.hash!==imported.hash||!Array.isArray(data.items)||!data.items.length)throw Error('尺寸清单与此零件不匹配或为空。');
 indexData=data;editThread=[];change=null;
 $('editLog').textContent=data.configuration+' · '+data.items.map(d=>d.Owner+'  '+d.Key+'  '+d.Value+' '+d.Unit).join('\n');
});
$('editSend').onclick=editAction(async()=>{
 const prompt=$('editPrompt').value.trim();if(!prompt){$('editState').textContent='请先输入要修改的特征和目标尺寸。';return}change=null;
 $('editState').textContent='正在整理修改要求…';$('editPrompt').disabled=true;
 $('editLog').textContent+='\n你：'+prompt;$('editLog').scrollTop=$('editLog').scrollHeight;
 if(!indexData && /^把[^。！？\n]{1,80}从\s*\d+(?:\.\d+)?\s*(?:毫米|mm|度|°)?\s*改(?:为|成)\s*\d+(?:\.\d+)?\s*(?:毫米|mm|度|°)[。.]?$/i.test(prompt)){
  change={hash:imported.hash,request:prompt};const note='已按原文整理，可以导出交给 Windows 核对尺寸。';editThread.push({prompt,note});
  $('editLog').textContent+='\n助手：'+note;$('editState').textContent='修改任务已就绪';$('editPrompt').value='';return;
 }
 const raw=await bridge('ai',{existing:true,direct:!indexData,project:editProject,prompt,context:JSON.stringify({dimensions:indexData?.items,conversation:editThread.slice(-12)}),images:[]});
 const a=JSON.parse(JSON.parse(raw).text),d=indexData?.items.find(x=>x.Key===a.key);
 let note=a.note;if(!indexData&&a.feature){
  const native=['draft','offsetSurface','subtractBodies','combineAdd','combineIntersect','sketchSweep','sketchLoft','reorder','thicken','profileExtrude','rib','weldMember'].includes(a.feature.op);
  if(!native&&!['chamfer','fillet','shell','holeWizard'].includes(a.feature.op))throw Error('已有零件不支持此加工命令');
  if(!native)validate({kind:'free',name:'追加加工',features:[{op:'add',label:'输入校验',profile:'circle',plane:'XY',start:0,depth:1,diameter:1,points:[[0,0]]},a.feature]});
  change={hash:imported.hash,feature:a.feature};note+='\n待 SolidWorks 定位：'+existingDescription(a.feature);
 }else if(!indexData&&a.request){change={hash:imported.hash,request:a.request};note+='\n待 SolidWorks 定位：'+a.request;}else if(indexData&&a.key){if(!d||!Number.isFinite(a.value))throw Error('回复中的尺寸未在零件中找到。');
 change={hash:imported.hash,configuration:indexData.configuration,key:d.Key,old:d.Value,value:a.value};
 note+='\n'+d.Owner+' · '+d.Key+' · '+d.Value+' → '+a.value+' '+d.Unit;}
 editThread.push({prompt,note});$('editState').textContent=change?'修改任务已就绪':'请补充描述';$('editLog').textContent+='\n助手：'+note;$('editLog').scrollTop=$('editLog').scrollHeight;$('editPrompt').value='';
});
$('editExport').onclick=editAction(async()=>{await bridge('save',{name:imported.name+'.partedit',data:bytes64(strToU8(JSON.stringify(change)))});});
