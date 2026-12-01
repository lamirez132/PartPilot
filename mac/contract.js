import {checkFree} from './free.js';
export const defaults = {
 plate:{kind:'plate',length:100,width:60,thickness:10,holes:4,diameter:6,marginX:10,marginY:10},
 sleeve:{kind:'sleeve',outer:30,inner:20,length:40}
};
export const labels={length:'长度',width:'宽度',thickness:'板厚',holes:'通孔数量',diameter:'孔径',marginX:'孔心距左右边',marginY:'孔心距前后边',outer:'外径',inner:'内径'};
export function validate(p){
 if(p?.kind==="free") return checkFree(p);
 const spec=defaults[p?.kind]; if(!spec || !Object.hasOwn(defaults,p.kind))throw Error('请选择已支持的零件类型');
 for(const k of Object.keys(p))if(!Object.hasOwn(spec,k))throw Error('建模步骤超出本版范围');
 for(const k of Object.keys(spec).filter(k=>k!=='kind')){
  if(k==='holes'){if(![0,4].includes(p[k]))throw Error('板件支持无孔或四角通孔');continue}
  if(!Number.isFinite(p[k])||p[k]<0.01||p[k]>10000)throw Error(labels[k]+'应在 0.01 至 10000 mm 之间');
 }
 if(p.kind==='sleeve'&&p.outer<=p.inner)throw Error('外径必须大于内径');
 if(p.kind==='plate'&&p.holes){
  for(const [size,margin] of [[p.length,p.marginX],[p.width,p.marginY]])
   if(margin<=p.diameter/2||size-2*margin<=p.diameter)throw Error('孔与边界或相邻孔相交，请检查孔径与边距');
 }
 return p;
}
export function volume(p){return p.kind==='plate'?p.thickness*(p.length*p.width-p.holes*Math.PI*(p.diameter/2)**2):Math.PI*(p.outer**2-p.inner**2)*p.length/4}
