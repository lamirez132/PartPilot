import * as T from 'three';

// Count crossings of the closed shell in the stencil buffer. The section
// plane is coloured only inside material, preserving bores and cavities.
export class SectionView {
 constructor(scene,renderer){
  this.scene=scene;renderer.localClippingEnabled=true;
  this.plane=new T.Plane();
  this.cap=new T.Mesh(new T.PlaneGeometry(1,1),new T.MeshBasicMaterial({
   color:0xeaa85d,side:T.DoubleSide,stencilWrite:true,stencilRef:0,stencilFunc:T.NotEqualStencilFunc,
   stencilFail:T.ReplaceStencilOp,stencilZFail:T.ReplaceStencilOp,stencilZPass:T.ReplaceStencilOp
  }));
  this.group=new T.Group();this.group.visible=false;this.group.add(this.cap);scene.add(this.group);
  this.cap.renderOrder=-1;
 }
 attach(mesh){
  this.box=new T.Box3().setFromObject(mesh);
  for(const [side,op] of [[T.BackSide,T.IncrementWrapStencilOp],[T.FrontSide,T.DecrementWrapStencilOp]]){
   const mat=new T.MeshBasicMaterial({side,depthWrite:false,depthTest:false,colorWrite:false,
    clippingPlanes:[this.plane],stencilWrite:true,stencilFunc:T.AlwaysStencilFunc,
    stencilFail:op,stencilZFail:op,stencilZPass:op});
   const stencil=new T.Mesh(mesh.geometry,mat);stencil.renderOrder=-2;this.group.add(stencil);
  }
 }
 clear(){
  this.group.visible=false;this.box=null;
  for(const mesh of this.group.children.slice())if(mesh!==this.cap){this.group.remove(mesh);mesh.material.dispose()}
 }
 update(mesh,axis,percent,reverse){
  this.group.visible=!!mesh&&axis!=='off';
  if(!mesh)return null;
  mesh.material.clippingPlanes=this.group.visible?[this.plane]:[];
  if(!this.group.visible)return null;
  const n=new T.Vector3();n[axis]=reverse?1:-1;
  const from=reverse?this.box.min[axis]:this.box.max[axis],to=reverse?this.box.max[axis]:this.box.min[axis];
  const depth=Math.abs(to-from)*percent/100,position=this.box.getCenter(new T.Vector3());
  position[axis]=from+(to-from)*percent/100;this.plane.setFromNormalAndCoplanarPoint(n,position);
  this.cap.position.copy(position);this.cap.quaternion.setFromUnitVectors(new T.Vector3(0,0,1),n);
  this.cap.scale.setScalar(this.box.getSize(new T.Vector3()).length()*1.1);
  return depth;
 }
}
