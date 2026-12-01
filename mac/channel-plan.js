// Parse a completely dimensioned rectangular channel without confusing a bend
// radius with a fillet on an existing edge. Other descriptions use the planner.
export function channelPlan(prompt){
 const number='(\\d+(?:\\.\\d+)?)',mm='(?:mm|毫米)';
 const pattern='^(?:做|制作|建立)(?:一个)?u形钣金槽[,，、。]?板厚'+number+mm+'[,，、。]内(?:弯|折弯)半径r?'+number+'(?:'+mm+')?[。；;,，]槽底外宽'+number+mm+'[,，、。]沿折弯线方向长'+number+mm+'[。；;,，]左右两侧都向上折90(?:°|度)[,，、。]从底部外表面量[,，、。]左边高'+number+mm+'[,，、。]右边高'+number+mm+'[。.]?$';
 const match=new RegExp(pattern,'i').exec(prompt.replace(/\s/g,''));
 if(!match)return null;
 const [thickness,innerRadius,bottom,width,left,right]=match.slice(1).map(Number);
 return {name:'U 形钣金槽',mode:'replace',status:'ready',note:'按成形外尺寸建立两道 90° 折弯，内弯半径 R'+innerRadius+' mm。',features:[{op:'bentSheet',label:'U 形折弯基体',plane:'XY',start:0,points:[[0,left],[0,0],[bottom,0],[bottom,right]],thickness,innerRadius,width}]};
}
