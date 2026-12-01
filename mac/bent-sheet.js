// Cross-section of an open base flange. Coordinates describe the sharp
// reference side; material lies to its left in the local (u,v) plane.
export function bentOutline(f){
 const {points,thickness:t,innerRadius:r}=f;
 const plus=(p,v,k)=>[p[0]+v[0]*k,p[1]+v[1]*k];
 const left=v=>[-v[1],v[0]];
 const legs=points.slice(1).map((p,i)=>{
  const dx=p[0]-points[i][0],dy=p[1]-points[i][1],len=Math.hypot(dx,dy);
  if(len<.01)throw Error('折弯截面有重复点');
  return {dir:[dx/len,dy/len],len};
 });
 const bends=points.slice(1,-1).map((point,i)=>{
  const a=legs[i].dir,b=legs[i+1].dir;
  const angle=Math.atan2(a[0]*b[1]-a[1]*b[0],a[0]*b[0]+a[1]*b[1]);
  if(Math.abs(angle)<1e-5||Math.PI-Math.abs(angle)<1e-5)throw Error('相邻折边必须形成有效折弯角');
  const sign=Math.sign(angle),radius=r+(sign>0?t:0),trim=radius*Math.tan(Math.abs(angle)/2);
  const center=plus(plus(point,a,-trim),left(a),sign*radius);
  return {center,radius,angle,sign,trim,a};
 });
 for(const [i,leg] of legs.entries())if(leg.len-(bends[i-1]?.trim??0)-(bends[i]?.trim??0)<.001)throw Error('翻边太短：内弯半径和板厚占用了相邻直段');
 const side=d=>{
  const segments=[];let last=plus(points[0],left(legs[0].dir),d);
  for(const {center,radius,angle,sign,a} of bends){
   const v=left(a),rad=-sign*(radius-sign*d);
   const at=k=>{const c=Math.cos(k*angle),s=Math.sin(k*angle);return [center[0]+rad*(c*v[0]-s*v[1]),center[1]+rad*(s*v[0]+c*v[1])]};
   segments.push([last,at(0)],[at(0),at(.5),at(1)]);last=at(1);
  }
  segments.push([last,plus(points.at(-1),left(legs.at(-1).dir),d)]);return segments;
 };
 const front=side(0),back=side(t).reverse().map(edge=>edge.reverse());
 return [...front,[front.at(-1).at(-1),back[0][0]],...back,[back.at(-1).at(-1),front[0][0]]];
}
