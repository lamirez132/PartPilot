import {bentOutline} from './bent-sheet.js';
import {world,headHeight} from './free.js';
import init from 'replicad-opencascadejs/src/replicad_single.js';
import {makeFace,makeThreePointArc,makeLine,genericSweep,Sketch,makeCircle,assembleWire,setOC,makeBox,makeCylinder,measureVolume,makeVertex,measureDistanceBetween,BoundingBox,measureShapeVolumeProperties,revolution,makePolygon,basicFaceExtrusion,Vector,iterTopo} from 'replicad';
import {validate,volume} from './contract.js';
let kernel;
export async function generate(p,bytes){
 validate(p); if(!kernel)kernel=init({wasmBinary:bytes}).then(oc=>{setOC(oc);return oc});const oc=await kernel;
 let shape;const seeds=new Map();
 function subtract(tool){try{let result=shape.cut(tool);shape.delete();shape=result}finally{tool.delete()}}
 try{
  const measurements=[];
  if(p.kind==='free'){
   for(const [i,f] of p.features.entries()){
    const pos=([u,v])=>world(f.plane,u,v,f.start);
    const axis=world(f.plane,0,0,1);
    let inward;
    if(f.facePoint){
     const vertex=makeVertex(f.facePoint),faces=shape.faces;
     try{const axisIndex={XY:2,YZ:0,ZX:1}[f.plane];
      const hits=faces.filter(face=>face.geomType==='PLANE'&&measureDistanceBetween(vertex,face)<.001&&Math.abs(face.normalAt().toTuple()[axisIndex])>.999999);
      if(hits.length!==1)throw Error(f.label+'：无法唯一定位指定的实体面，请重新指定面内点');
      if(f.op==='shell'){
       const next=shape.shell(f.thickness,query=>query.inList(hits));shape.delete();shape=next;
      }
      if(f.op==='holeWizard'){
       const center=makeVertex(pos(f.center));
       try{if(measureDistanceBetween(center,hits[0])>.0001)throw Error(f.label+'：孔心不在指定面上')}finally{center.delete()}
       inward=-Math.sign(hits[0].normalAt().toTuple()[axisIndex]);
      }
     }finally{vertex.delete();faces.forEach(face=>face.delete())}
    }
    if(f.op==='shell'){/* already built from the matched face */}
    else if(['linearPattern','gridPattern','mirror','circularPattern'].includes(f.op)){
     const seed=seeds.get(f.seed);
     for(let n=1;n<(f.op==='mirror'?2:f.count*(f.count2??1));n++){
      const tool=f.op==='circularPattern'?seed.clone().rotate(360*n/f.count,f.axisPoint,['X','Y','Z'].map(d=>Number(d===f.direction))):f.op==='mirror'?seed.clone().mirror(world(f.plane,0,0,1),world(f.plane,0,0,f.start)):seed.clone().translate(['X','Y','Z'].map(d=>d===f.direction?f.pitch*(n%f.count):d===f.direction2?f.pitch2*Math.floor(n/f.count):0));
      try{const next=['cut','holeWizard'].includes(p.features[f.seed-1].op)?shape.cut(tool):shape.fuse(tool);shape.delete();shape=next}finally{tool.delete()}
     }
    }else     if(f.op==='chamfer'||f.op==='fillet'){
     const edges=shape.edges;
     try{
      const chosen=f.anchors.map(pt=>{
       const vertex=makeVertex(pt);
       try{const hits=edges.filter(e=>measureDistanceBetween(vertex,e)<=.001);
        if(hits.length!==1)throw Error(f.label+'：选边点 '+pt.join(', ')+' 匹配到 '+hits.length+' 条边');return hits[0];
       }finally{vertex.delete()}
      });
      if(new Set(chosen).size!==chosen.length)throw Error(f.label+'：选边重复');
      const next=shape[f.op](f.size,finder=>finder.inList(chosen));shape.delete();shape=next;
     }finally{edges.forEach(e=>e.delete())}
    }else{
    let tool;
    if(f.op==='bentSheet'){
     const edges=bentOutline(f).map(e=>e.length===2?makeLine(pos(e[0]),pos(e[1])):makeThreePointArc(pos(e[0]),pos(e[1]),pos(e[2])));
     const wire=assembleWire(edges),face=makeFace(wire),direction=new Vector(axis.map(n=>n*f.width));
     try{tool=basicFaceExtrusion(face,direction)}finally{direction.delete();face.delete();wire.delete();edges.forEach(e=>e.delete())}
    }else if(f.op==='sweep'){
     const pts=f.points.map(pos),edges=pts.slice(1).map((pt,k)=>makeLine(pts[k],pt));
     const path=assembleWire(edges),circle=makeCircle(f.diameter/2,pts[0],pts[1].map((v,k)=>v-pts[0][k])),profile=assembleWire([circle]);
     try{tool=genericSweep(profile,path,{transitionMode:'right'})}finally{edges.forEach(e=>e.delete());path.delete();circle.delete();profile.delete()}
    }else if(f.op==='loft'){
     const section=(d,pt,z)=>{const edge=makeCircle(d/2,world(f.plane,...pt,z),axis);try{return new Sketch(assembleWire([edge]))}finally{edge.delete()}};
     if(f.center.every((v,k)=>v===f.topCenter[k])){
      const [u,v]=f.center,base=pos(f.center);
      const profile=makePolygon([base,pos([u+f.diameter/2,v]),world(f.plane,u+f.topDiameter/2,v,f.end),world(f.plane,u,v,f.end)]);
      try{tool=revolution(profile,base,axis,360)}finally{profile.delete()}
     }else{
     const a=section(f.diameter,f.center,f.start),b=section(f.topDiameter,f.topCenter,f.end);
     tool=a.loftWith(b)
     }
    }else if(f.op==='holeWizard'){
     const origin=pos(f.center),direction=axis.map(v=>v*inward),r=f.diameter/2;
     const box=measurements[i-1].bounds,k={XY:2,YZ:0,ZX:1}[f.plane];
     const depth=f.through?1+Math.abs(box[inward>0?1:0][k]-origin[k]):f.depth;
     const section=[[0,0]];
     if(f.holeType!=='bottomTap'){
      section.push([f.headDiameter/2,0]);
      const h=headHeight(f);
      if(f.holeType==='counterbore')section.push([f.headDiameter/2,h]);
      section.push([r,h]);
     }else section.push([r,0]);
     section.push([r,depth],[0,depth+(f.through?0:r/Math.tan(59*Math.PI/180))]);
     const radial=world(f.plane,1,0,0);
     const face=makePolygon(section.map(([radius,z])=>origin.map((v,k)=>v+radius*radial[k]+z*direction[k])));
     try{tool=revolution(face,origin,direction,360)}finally{face.delete()}
    }else if(f.op==='revolve'||f.op==='revolveCut'){
     const face=makePolygon(f.points.map(pos)),[a,b]=f.axis.map(pos);
     try{tool=revolution(face,a,b.map((x,k)=>x-a[k]),f.angle??360)}finally{face.delete()}
    }else if(f.profile==='circle'){tool=makeCylinder(f.diameter/2,Math.abs(f.depth),pos(f.points[0]),axis.map(n=>n*Math.sign(f.depth)))}
    else{
     const face=makePolygon(f.points.map(pos)),direction=new Vector(axis.map(n=>n*f.depth));
     try{tool=basicFaceExtrusion(face,direction)}finally{face.delete();direction.delete()}
    }
    if(p.features.some(next=>next.seed===i+1))seeds.set(i+1,tool.clone());
    if(!shape){shape=tool}else{
     let result;
     try{result=['add','revolve','loft','sweep','sheetBase'].includes(f.op)?shape.fuse(tool):shape.cut(tool)}finally{tool.delete()}
     shape.delete();shape=result;
    }
    }
    const solids=Array.from(iterTopo(shape.wrapped,'solid'));const count=solids.length;
    solids.forEach(s=>s.delete());
    const value=measureVolume(shape), previous=measurements.at(-1)?.volume||0;
    if(count!==1 || !Number.isFinite(value) || value<=0 || (f.op==='fillet'||f.op==='chamfer'?Math.abs(value-previous):(value-previous)*((['cut','revolveCut','holeWizard','shell'].includes(f.op)||['cut','holeWizard'].includes(p.features[f.seed-1]?.op))?-1:1))<=1e-9)
     throw Error('第 '+(i+1)+' 步「'+f.label+'」未形成有效的单实体变化，请检查轮廓和位置');
    const box=new BoundingBox(new oc.Bnd_Box_1());
    try{oc.BRepBndLib.AddOptimal(shape.wrapped,box.wrapped,false,false);const props=measureShapeVolumeProperties(shape);try{measurements.push({volume:value,bounds:box.bounds,center:props.centerOfMass})}finally{props.delete()}}finally{box.delete()}
   }
  }else if(p.kind==='plate'){
   shape=makeBox([0,0,0],[p.length,p.width,p.thickness]);
   if(p.holes)for(const x of [p.marginX,p.length-p.marginX])for(const y of [p.marginY,p.width-p.marginY])subtract(makeCylinder(p.diameter/2,p.thickness+2,[x,y,-1]));
  }else{shape=makeCylinder(p.outer/2,p.length);subtract(makeCylinder(p.inner/2,p.length+2,[0,0,-1]))}
  const check=new oc.BRepCheck_Analyzer(shape.wrapped,true,false);try{if(!check.IsValid_2())throw Error('实体检查失败')}finally{check.delete()}
  const actual=measureVolume(shape);if(!Number.isFinite(actual)||(p.kind!=="free" && Math.abs(actual-volume(p))>Math.max(.001,volume(p)*.0001)))throw Error('体积校验失败');
  const mesh=shape.mesh({tolerance:.03,angularTolerance:.15}),faces=shape.faces;
  try{const planes=new Set(faces.filter(f=>f.geomType==='PLANE').map(f=>f.hashCode));for(const group of mesh.faceGroups)group.planar=planes.has(group.faceId)}finally{faces.forEach(f=>f.delete())}
  return {volume:actual,measurements,mesh,step:new Uint8Array(await shape.blobSTEP().arrayBuffer())};
 }finally{shape?.delete();for(const tool of seeds.values())tool.delete()}
}
