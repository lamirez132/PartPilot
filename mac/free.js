const coordinate = n => Number.isFinite(n) && Math.abs(n) <= 10000;
export function checkFree(p) {
  if (typeof p.name !== 'string' || !p.name.trim() || p.name.length > 100 ||
      !Array.isArray(p.features) || !p.features.length || p.features.length > 40)
    throw Error('建模计划需要名称和 1 至 40 步特征');
  p.features.forEach((f,i) => {
    const invalid = reason => { throw Error('第 '+(i+1)+' 步：'+reason) };
    if(typeof f.label!=='string'||!f.label.trim()||f.label.length>80)invalid('特征名称无效');
    const point=(v,n)=>Array.isArray(v)&&v.length===n&&v.every(coordinate);
    if(f.facePoint!=null && (!i||!point(f.facePoint,3)||Math.abs(f.facePoint[{XY:2,YZ:0,ZX:1}[f.plane]]-f.start)>.001))invalid('所指平面和草图位置不符');
    if(f.op==='holeWizard'){
      const validLength=n=>coordinate(n)&&n>=.01;
      if(!i||!['XY','YZ','ZX'].includes(f.plane)||!coordinate(f.start)||!point(f.facePoint,3)||!point(f.center,2))invalid('孔向导需要已有实体面和孔心坐标');
      if(!['bottomTap','countersink','counterbore'].includes(f.holeType)||typeof f.size!=='string'||!/^M[0-9]+(?:[.][0-9]+)?(?: *[xX×] *[0-9]+(?:[.][0-9]+)?)?$/.test(f.size)||f.size.length>32)invalid('GB 孔型或公制规格无效');
      if(typeof f.through!=='boolean'||!validLength(f.diameter)||(f.through?f.depth!==null:!validLength(f.depth)))invalid('底孔直径或终止条件无效');
      if(f.holeType==='bottomTap'){
        if(f.through||!validLength(f.threadDepth)||f.threadDepth>f.depth||[f.headDiameter,f.headDepth,f.headAngle].some(v=>v!==null))invalid('底部螺纹孔需要有效螺纹深度和钻孔深度');
      }else{
        if(f.threadDepth!==null||!validLength(f.headDiameter)||f.headDiameter<=f.diameter)invalid('沉头大径必须大于底孔直径');
        if(f.holeType==='counterbore'?(f.headAngle!==null||!validLength(f.headDepth)):(f.headDepth!==null||!(f.headAngle>0&&f.headAngle<180)))invalid('请检查沉孔深度或锥角');
        if(!f.through&&headHeight(f)>=f.depth)invalid('沉头段必须短于底孔');
      }
      return;
    }
    if(f.op==='bentSheet'){
      if(i!==0||!['XY','YZ','ZX'].includes(f.plane)||!coordinate(f.start)||![f.width,f.thickness,f.innerRadius].every(n=>coordinate(n)&&n>=.01)||!coordinate(f.start+f.width)||!Array.isArray(f.points)||f.points.length<3||f.points.length>24||!f.points.every(p=>point(p,2)))invalid('折弯基体需要有效宽度、厚度、内半径和 3 至 24 个截面点');
      return;
    }
    if(f.op==='sweep'||f.op==='sheetBase'){
      const sheet=f.op==='sheetBase',size=sheet?f.depth:f.diameter;
      if((sheet&&i!==0)||!['XY','YZ','ZX'].includes(f.plane)||!coordinate(f.start)||!coordinate(size)||size<.01||!Array.isArray(f.points)||f.points.length<(sheet?3:2)||f.points.length>64||!f.points.every(p=>point(p,2))||f.points.some((p,k)=>k&&Math.hypot(p[0]-f.points[k-1][0],p[1]-f.points[k-1][1])<.01))invalid('路径、轮廓或尺寸无效');return;
    }
    if(f.op==='shell'){
      if(!i||!['XY','YZ','ZX'].includes(f.plane)||!coordinate(f.start)||!point(f.facePoint,3)||!coordinate(f.thickness)||f.thickness<.01)invalid('抽壳需要开口面的内部点和正壁厚');return;
    }
    if(f.op==='loft'){
      if(!['XY','YZ','ZX'].includes(f.plane)||![f.start,f.end,f.diameter,f.topDiameter].every(coordinate)||Math.abs(f.end-f.start)<.01||Math.min(f.diameter,f.topDiameter)<.01||![f.center,f.topCenter].every(c=>point(c,2)))invalid('圆截面放样参数无效');return;
    }
    if(['linearPattern','gridPattern','circularPattern','mirror'].includes(f.op)){
      if(!Number.isInteger(f.seed)||f.seed<2||f.seed>i||!['add','cut','holeWizard'].includes(p.features[f.seed-1]?.op))invalid('请选择先前的拉伸凸台或切除作为种子');
      if(f.op==='circularPattern'&&(!point(f.axisPoint,3)||!['X','Y','Z'].includes(f.direction)||!Number.isInteger(f.count)||f.count<2||f.count>50))invalid('圆周阵列轴线或数量无效');
      if(['linearPattern','gridPattern'].includes(f.op)&&(!['X','Y','Z'].includes(f.direction)||!Number.isInteger(f.count)||f.count<2||f.count>50||!coordinate(f.pitch)||Math.abs(f.pitch)<.01))invalid('线性阵列参数无效');
      if(f.op==='gridPattern'&&(!['X','Y','Z'].includes(f.direction2)||f.direction===f.direction2||!Number.isInteger(f.count2)||f.count2<2||f.count2*f.count>100||!coordinate(f.pitch2)||Math.abs(f.pitch2)<.01))invalid('第二阵列方向或数量无效');
      if(f.op==='mirror'&&(!['XY','YZ','ZX'].includes(f.plane)||!coordinate(f.start)))invalid('镜像平面无效');
      return;
    }
    if(['chamfer','fillet'].includes(f.op)){
      if(!i)invalid('需要先建立实体才能倒角或圆角；钣金内弯半径应在折弯基体中设置');
      if(!coordinate(f.size)||f.size<.01)invalid('倒角或圆角尺寸必须至少为 0.01 mm');
      if(!Array.isArray(f.anchors)||!f.anchors.length||f.anchors.length>64||!f.anchors.every(a=>point(a,3)))invalid('每条待加工边需要一个位于边内部的三维选点');
      return;
    }
    if(['revolve','revolveCut'].includes(f.op)){
      if((!i&&f.op==='revolveCut')||!['XY','YZ','ZX'].includes(f.plane)||!coordinate(f.start)||!Array.isArray(f.axis)||f.axis.length!==2||!f.axis.every(a=>point(a,2))||!Array.isArray(f.points)||f.points.length<3||f.points.length>64||!f.points.every(a=>point(a,2)))invalid('旋转轮廓或轴无效');
      if(f.angle!=null&&(!Number.isFinite(f.angle)||f.angle<=0||f.angle>360))invalid("旋转角度无效");
      const [a,b]=f.axis,dx=b[0]-a[0],dy=b[1]-a[1],len=Math.hypot(dx,dy);
      if(len<.01)invalid('旋转轴过短');
      const sides=f.points.map(p=>((p[1]-a[1])*dx-(p[0]-a[0])*dy)/len);
      if(Math.min(...sides)<-1e-7&&Math.max(...sides)>1e-7)invalid('轮廓跨越旋转轴');
      return;
    }
    if (!['add','cut'].includes(f.op) || (!i && f.op !== 'add') ||
        !['XY','YZ','ZX'].includes(f.plane) || !coordinate(f.start) ||
        !coordinate(f.depth) || Math.abs(f.depth) < .01 || !coordinate(f.start + f.depth) ||
        typeof f.label !== 'string' || !f.label.trim() || f.label.length > 80)
      invalid('操作、基准面或拉伸范围无效');
    if (!Array.isArray(f.points) || f.points.length > 64 ||
        !f.points.every(pt => Array.isArray(pt) && pt.length === 2 && pt.every(coordinate))) invalid('轮廓坐标无效');
    if (f.profile === 'circle') {
      if (f.points.length !== 1 || !coordinate(f.diameter) || f.diameter < .01) invalid('请检查圆心和直径');
    } else if (f.profile !== 'polygon' || f.points.length < 3 || f.diameter !== null) invalid('需要至少三个轮廓顶点');
  });
  return p;
}
export function world(plane,u,v,n){
  if(plane==='YZ')return [n,u,v];
  if(plane==='ZX')return [v,n,u];
  return [u,v,n];
}
export function headHeight(f){
 return f.holeType==='counterbore'?f.headDepth:(f.headDiameter-f.diameter)/(2*Math.tan(f.headAngle*Math.PI/360));
}
export function existingDescription(f){
 switch(f.op){
  case 'draft':return '拔模 '+f.angle+'° · 中性面 '+f.neutralPoint.join(', ')+' · 目标面 '+f.targetPoint.join(', ');
  case 'offsetSurface':return '曲面偏移 '+f.offset+' mm · 选面点 '+f.targetPoint.join(', ');
  case 'subtractBodies':case 'combineAdd':case 'combineIntersect':return f.mainBody+' '+({subtractBodies:'减去',combineAdd:'合并',combineIntersect:'求交'}[f.op])+' '+f.toolBody;
  case 'thicken':return f.surface+' · 加厚 '+f.thickness+' mm · '+(f.reverse?'反向':'正向');
  case 'profileExtrude':return f.sketch+' · '+(f.cut?'切除':'凸台')+' '+f.depth+' mm'+(f.symmetric?' · 中面':'');
  case 'rib':return f.sketch+' · 加强筋厚 '+f.thickness+' mm';
  case 'weldMember':return f.sketch+' · 焊件型材 '+f.profile;
  case 'sketchSweep':return '扫描 · 截面 '+f.first+' · 路径 '+f.second;
  case 'sketchLoft':return '放样 · '+f.first+' → '+f.second;
  case 'reorder':return '移动 '+f.moving+' 到 '+f.target+(f.before?' 之前':' 之后');
  default:return describe(f);
 }
}
export function describe(f){
 if(f.op==='holeWizard')return 'GB '+({bottomTap:'底部螺纹孔',countersink:'锥形沉头孔',counterbore:'柱形沉孔'}[f.holeType])+' · '+f.size+' · 孔心 ('+f.center.join(', ')+') · Ø'+f.diameter+' · '+(f.through?'贯穿':'钻深 '+f.depth+' mm')+(f.threadDepth?' · 螺纹深 '+f.threadDepth+' mm':'')+(f.headDiameter?' · 沉头 Ø'+f.headDiameter+(f.headAngle?' × '+f.headAngle+'°':' 深 '+f.headDepth+' mm'):'');
 if(f.op==='gridPattern')return '双向阵列 · '+f.count+' × '+f.count2+' 个';
 if(f.op==='linearPattern')return '线性阵列 · 种子 F'+f.seed+' · '+f.direction+' 间距 '+f.pitch+' mm · 共 '+f.count+' 个';
 if(f.op==='mirror')return '镜像特征 · 种子 F'+f.seed+' · '+f.plane+' 面偏移 '+f.start+' mm';
 if(f.op==='chamfer'||f.op==='fillet')return (f.op==='chamfer'?'等距倒角 C':'圆角 R')+f.size+' mm · '+f.anchors.length+' 条边';
 if(f.op==='sweep')return '圆截面扫描 · Ø'+f.diameter+' mm · '+f.points.length+' 个路径点';
 if(f.op==='bentSheet')return '钣金折弯 · '+(f.points.length-2)+' 道 · 折弯线长 '+f.width+' mm · 板厚 '+f.thickness+' mm · 内 R'+f.innerRadius+' mm';
 if(f.op==='sheetBase')return '钣金基体法兰 · 板厚 '+f.depth+' mm';
 if(f.op==='shell')return '向内抽壳 · 壁厚 '+f.thickness+' mm';
 if(f.op==='loft')return '圆截面放样 · Ø'+f.diameter+' → Ø'+f.topDiameter+' mm';
 if(f.op==='circularPattern')return '整周阵列 · F'+f.seed+' · '+f.count+' 个';
 if(f.axis)return (f.op==='revolve'?'旋转凸台':'旋转切除')+' · '+(f.angle??360)+'° · '+f.plane+' 面 · 轴 '+f.axis.map(p=>'('+p.join(', ')+')').join(' → ');
 const profile=f.profile==='circle'?'圆心 ('+f.points[0].join(', ')+')，Ø'+f.diameter:'轮廓 '+f.points.map(pt=>'('+pt.join(', ')+')').join(' → ');
 return (f.op==='add'?'拉伸':'切除')+' · '+f.plane+' 面 · '+profile+' · 从 '+f.start+' 到 '+(f.start+f.depth)+' mm';
}
