import * as T from 'three';import fs from 'fs';
import {ConvexGeometry} from 'three/examples/jsm/geometries/ConvexGeometry.js';
import {GLTFExporter} from 'three/examples/jsm/exporters/GLTFExporter.js';
import {MeshoptSimplifier as MS} from 'meshoptimizer';await MS.ready;
import {makeClips} from './clips.mjs';
globalThis.FileReader=class{readAsArrayBuffer(b){b.arrayBuffer().then(r=>{this.result=r;this.onloadend?.()})}readAsDataURL(b){b.arrayBuffer().then(r=>{this.result='data:application/octet-stream;base64,'+Buffer.from(r).toString('base64');this.onloadend?.()})}};
const V=(x,y,z)=>new T.Vector3(x,y,z);
let seed=7;const R=()=>{seed=(seed*1664525+1013904223)>>>0;return seed/4294967296};const rr=(a,b)=>a+(b-a)*R();
const h3=(x,y,z)=>{let n=Math.imul(x,374761393)^Math.imul(y,668265263)^Math.imul(z,1274126177);n=Math.imul(n^(n>>>13),1274126177);return((n^(n>>>16))>>>0)/4294967296};
const noise=(x,y,z)=>{const X=Math.floor(x),Y=Math.floor(y),Z=Math.floor(z);x-=X;y-=Y;z-=Z;x=x*x*(3-2*x);y=y*y*(3-2*y);z=z*z*(3-2*z);const l=(a,b,t)=>a+(b-a)*t;
 return l(l(l(h3(X,Y,Z),h3(X+1,Y,Z),x),l(h3(X,Y+1,Z),h3(X+1,Y+1,Z),x),y),l(l(h3(X,Y,Z+1),h3(X+1,Y,Z+1),x),l(h3(X,Y+1,Z+1),h3(X+1,Y+1,Z+1),x),y),z)};
const fbm=(x,y,z)=>noise(x,y,z)*.55+noise(x*2.1+5,y*2.1,z*2.1)*.28+noise(x*4.3,y*4.3+9,z*4.3)*.17;
const ss=(a,b,x)=>{x=Math.min(1,Math.max(0,(x-a)/(b-a)));return x*x*(3-2*x)};
// ---------- skeleton (rest pose, identity rotations)
const S=V(.5,2.18,-.03),E=V(.99,1.64,-.12),W=V(1.2,1.04,.1);
const D=W.clone().sub(E).normalize();
const PN=V(-.45,0,-1);PN.addScaledVector(D,-PN.dot(D)).normalize();
const LAT=D.clone().cross(PN).normalize();if(LAT.x<0)LAT.negate(); // points outward
const FN=['thumb','index','middle','ring','pinky'];
const fing=FN.map((n,i)=>{const th=i==0,u=[-.13,-.115,-.038,.04,.115][i];
 const b=W.clone().addScaledVector(D,th?.07:.235-Math.abs(i-2.3)*.016).addScaledVector(LAT,u).addScaledVector(PN,th?.03:0);
 const dir=D.clone().addScaledVector(LAT,th?-.95:[0,-.2,-.05,.1,.27][i]).addScaledVector(PN,th?.25:.06).normalize();
 const l1=[.12,.15,.165,.155,.13][i],l2=[.09,.11,.12,.11,.095][i],r=[.05,.047,.05,.047,.042][i];
 const m=b.clone().addScaledVector(dir,l1),d2=dir.clone().addScaledVector(PN,.28).normalize(),e=m.clone().addScaledVector(d2,l2);
 const cl=[.26,.36,.41,.38,.31][i];return{n,b,m,e,dir,d2,r,cl,tip:e.clone().addScaledVector(d2,cl*.9).addScaledVector(PN,cl*.28)}});
const mir=v=>V(-v.x,v.y,v.z);
const BD=[['root',null,V(0,0,0)],['pelvis','root',V(0,1.3,0)],['tail','pelvis',V(0,1.14,0)],['spine','pelvis',V(0,1.58,0)],['chest','spine',V(0,1.92,0)],['neck','chest',V(0,2.42,0)],['head','neck',V(0,2.76,.08)],['iceFloat','root',V(0,3.16,.08)],['headSpin','iceFloat',V(0,3.16,.08)]];
for(const[s,f]of[['L',v=>v.clone()],['R',mir]]){BD.push(['clav'+s,'chest',f(V(.16,2.26,-.02))],['upper'+s,'clav'+s,f(S)],['fore'+s,'upper'+s,f(E)],['hand'+s,'fore'+s,f(W)]);
 for(const g of fing)BD.push([g.n+'1'+s,'hand'+s,f(g.b)],[g.n+'2'+s,g.n+'1'+s,f(g.m)],['tip_'+g.n+s,g.n+'2'+s,f(g.tip)])}
const bi=Object.fromEntries(BD.map((b,i)=>[b[0],i]));
// weight segments: [bone,a,b,radius]
const SEG=[['tail',V(0,1.1,0),V(0,.9,0),.2],['pelvis',V(0,1.38,0),V(0,1.2,0),.32],['spine',V(0,1.78,0),V(0,1.5,0),.38],['chest',V(0,2.2,-.02),V(0,1.95,0),.42],['chest',V(-.22,2.1,0),V(.22,2.1,0),.34],['neck',V(0,2.45,0),V(0,2.6,.03),.16]];
for(const[s,f]of[['L',v=>v.clone()],['R',mir]]){SEG.push(['clav'+s,f(V(.2,2.3,-.02)),f(V(.42,2.24,-.02)),.2],['upper'+s,f(S.clone().lerp(E,.08)),f(S.clone().lerp(E,.95)),.19],['fore'+s,f(E.clone().lerp(W,.05)),f(E.clone().lerp(W,.93)),.16],['hand'+s,f(W),f(W.clone().addScaledVector(D,.2)),.13]);
 for(const g of fing)SEG.push([g.n+'1'+s,f(g.b),f(g.m),g.r],[g.n+'2'+s,f(g.m),f(g.e),g.r])}
const segd=(px,py,pz,a,b)=>{const bx=b.x-a.x,by=b.y-a.y,bz=b.z-a.z,qx=px-a.x,qy=py-a.y,qz=pz-a.z;let t=(qx*bx+qy*by+qz*bz)/(bx*bx+by*by+bz*bz);t=t<0?0:t>1?1:t;return Math.hypot(qx-bx*t,qy-by*t,qz-bz*t)};
function weights(p){const m=new Map();let mn=1e9;for(const[s,a,b,r]of SEG){const d=segd(p.x,p.y,p.z,a,b)-r;mn=Math.min(mn,d);if(!m.has(s)||m.get(s)>d)m.set(s,d)}
 const fine=/\d/.test([...m].reduce((a,b)=>b[1]<a[1]?b:a)[0]);const bl=fine?.035:.13;
 let l=[...m].map(([s,d])=>[bi[s],Math.pow(Math.max(0,1-(d-mn)/bl),2)]).filter(x=>x[1]>.01).sort((a,b)=>b[1]-a[1]).slice(0,4);const t=l.reduce((a,x)=>a+x[1],0);while(l.length<4)l.push([0,0]);return l.map(x=>[x[0],x[1]/t])}
// ---------- SDF
const el=(x,y,z,cx,cy,cz,rx,ry,rz)=>{x-=cx;y-=cy;z-=cz;const k0=Math.hypot(x/rx,y/ry,z/rz),k1=Math.hypot(x/rx/rx,y/ry/ry,z/rz/rz);return k1<1e-6?-Math.min(rx,ry,rz):k0*(k0-1)/k1};
const cap=(x,y,z,a,b,ra,rb)=>{const bx=b.x-a.x,by=b.y-a.y,bz=b.z-a.z,qx=x-a.x,qy=y-a.y,qz=z-a.z;let t=(qx*bx+qy*by+qz*bz)/(bx*bx+by*by+bz*bz);t=t<0?0:t>1?1:t;return Math.hypot(qx-bx*t,qy-by*t,qz-bz*t)-(ra+(rb-ra)*t)};
const su=(a,b,k)=>{const h=Math.max(k-Math.abs(a-b),0)/k;return Math.min(a,b)-h*h*k*.25};const sm=(a,b,k)=>-su(-a,-b,k);
const tA=V(0,2.4,-.1),tB=V(.44,2.26,-.06),nA=V(0,2.3,-.03),nB=V(0,2.5,.04),hA=V(0,1.25,0),hB=V(0,.93,-.03),S2=S.clone().lerp(E,.35).add(V(.02,.02,.06)),S3=S.clone().lerp(E,.72).add(V(0,0,.05)),Tr=S.clone().lerp(E,.3).add(V(0,0,-.07)),Tr2=S.clone().lerp(E,.75).add(V(.01,0,-.05)),F1=E.clone().lerp(W,.12).add(V(.03,0,.02)),F2=E.clone().lerp(W,.5).add(V(.02,0,.02));
const palm=[-.075,0,.075].map(u=>[W.clone().addScaledVector(D,.03).addScaledVector(LAT,u*.6),W.clone().addScaledVector(D,.2).addScaledVector(LAT,u*1.05)]);
const WOUND=[[-.13,1.98,.4,.115,.19,.12],[.17,2.1,.41,.085,.13,.11],[.07,1.62,.43,.08,.15,.1]];
function bodyS(X,y,z){const x=Math.abs(X);let d=el(x,y,z,0,2.02,-.02,.47,.42,.33);d=su(d,el(x,y,z,0,1.54,.03,.42,.46,.34),.16);d=su(d,cap(x,y,z,hA,hB,.29,.12),.16);
 d=su(d,el(x,y,z,0,2.14,-.2,.42,.32,.22),.12);d=su(d,el(x,y,z,.19,2.07,.21,.225,.17,.135),.045);d=su(d,el(x,y,z,0,1.5,.17,.27,.33,.2),.07);
 d=su(d,cap(x,y,z,tA,tB,.15,.12),.12);d=su(d,cap(x,y,z,nA,nB,.2,.17),.1);
 let a=el(x,y,z,.57,2.19,-.02,.235,.23,.22);a=su(a,cap(x,y,z,S,E,.165,.125),.08);a=su(a,cap(x,y,z,S2,S3,.115,.1),.04);a=su(a,cap(x,y,z,Tr,Tr2,.11,.09),.04);a=su(a,cap(x,y,z,E,W,.125,.1),.05);a=su(a,cap(x,y,z,F1,F2,.14,.115),.06);
 d=su(d,a,.11);
 if(y<1.35&&x>.7){let h=1;for(const[p,q]of palm)h=su(h,cap(x,y,z,p,q,.082,.07),.04);let f=1;for(const g of fing){let k=su(cap(x,y,z,g.b,g.m,g.r*1.05,g.r),cap(x,y,z,g.m,g.e,g.r*1.08,g.r*.82),.02);f=Math.min(f,k)}h=su(h,f,.035);d=su(d,h,.06)}
 for(const w of WOUND)d=sm(d,-el(X,y,z,...w),.035);
 const rb=ss(1.55,1.7,y)*ss(2.0,1.88,y)*ss(.1,.26,x)*ss(.5,.4,x);d+=rb*.011*Math.sin(y*46+x*16);
 const ab=ss(1.2,1.35,y)*ss(1.85,1.7,y)*ss(.25,.12,x)*ss(.1,.25,z);d+=ab*.01*(Math.pow(Math.abs(Math.sin(y*17)),8)+Math.exp(-x*x*900));
 return d}
const body=(x,y,z)=>bodyS(x,y,z)+(fbm(x*7,y*7,z*7)-.5)*.03;
const HC=BD[6][2],BC=BD[7][2],SK=1.1;
const skull=(X,y,z)=>{const x=Math.abs(X);y-=HC.y;z-=HC.z;let d=el(x,y,z,0,.05,-.02,.185,.19,.19);d=su(d,el(x,y,z,0,-.1,.05,.125,.16,.13),.07);d=su(d,el(x,y,z,.085,.095,.14,.07,.03,.045),.03);d=su(d,el(x,y,z,.11,-.035,.1,.05,.035,.06),.04);d=su(d,el(x,y,z,0,0,.17,.022,.05,.03),.02);
 d=sm(d,-el(x,y,z,.077,.035,.175,.056,.064,.075),.02);d=sm(d,-el(x,y,z,0,-.145,.17,.06,.088,.085),.02);d=sm(d,-el(x,y,z,.014,-.03,.2,.012,.02,.03),.01);return d+(noise(x*22,y*22,z*22)-.5)*.012};
function net(f,mn,mx,h){const n=[0,1,2].map(i=>Math.ceil((mx[i]-mn[i])/h)+1),[a,b,c]=n,g=new Float32Array(a*b*c);let i=0;for(let z=0;z<c;z++)for(let y=0;y<b;y++)for(let x=0;x<a;x++)g[i++]=f(mn[0]+x*h,mn[1]+y*h,mn[2]+z*h);
 const id=new Int32Array(a*b*c).fill(-1),vs=[],ix=[],st=[1,a,a*b];const cor=[];for(let k=0;k<8;k++)cor.push((k&1)+(k>>1&1)*a+(k>>2&1)*a*b);
 for(let z=0;z<c-1;z++)for(let y=0;y<b-1;y++)for(let x=0;x<a-1;x++){const o=x+y*a+z*a*b;let m=0;for(let k=0;k<8;k++)if(g[o+cor[k]]<0)m|=1<<k;if(!m||m==255)continue;let s=[0,0,0],c2=0;for(let k=0;k<8;k++)for(let ax=0;ax<3;ax++){const l=k|(1<<ax);if(l==k)continue;const A=g[o+cor[k]],B=g[o+cor[l]];if((A<0)==(B<0))continue;const t=A/(A-B),p=[k&1,k>>1&1,k>>2&1];p[ax]+=t;s[0]+=p[0];s[1]+=p[1];s[2]+=p[2];c2++}
  id[o]=vs.length;vs.push(V(mn[0]+(x+s[0]/c2)*h,mn[1]+(y+s[1]/c2)*h,mn[2]+(z+s[2]/c2)*h))}
 for(let z=1;z<c-1;z++)for(let y=1;y<b-1;y++)for(let x=1;x<a-1;x++){const o=x+y*a+z*a*b;for(let ax=0;ax<3;ax++){const A=g[o]<0,B=g[o+st[ax]]<0;if(A==B)continue;const u=st[(ax+1)%3],v=st[(ax+2)%3],q=[id[o-u-v],id[o-v],id[o],id[o-u]];if(A)ix.push(q[0],q[1],q[2],q[0],q[2],q[3]);else ix.push(q[0],q[2],q[1],q[0],q[3],q[2])}}
 return{vs,ix}}
const grad=(f,p,e)=>V(f(p.x+e,p.y,p.z)-f(p.x-e,p.y,p.z),f(p.x,p.y+e,p.z)-f(p.x,p.y-e,p.z),f(p.x,p.y,p.z+e)-f(p.x,p.y,p.z-e)).normalize();
const ao=(f,p,n)=>{let o=0,s=1;for(let i=1;i<6;i++){const h=.028*i;o+=(h-f(p.x+n.x*h,p.y+n.y*h,p.z+n.z*h))*s;s*=.75}return Math.min(1,Math.max(0,1-3.2*Math.max(0,o)))};
// ---------- frost arrival field (0 = frozen first)
const SEEDS=[[V(-.13,1.98,.3),0],[V(.17,2.1,.3),.04],[V(.07,1.62,.3),.06],[V(0,.95,0),.0],[V(.6,2.36,-.05),.06],[V(-.62,2.34,-.05),.0],[V(0,2.2,-.4),.04],[V(0,2.45,.05),.06]];
for(const f of[v=>v.clone(),mir])SEEDS.push([f(W.clone().addScaledVector(D,.35)),-.12],[f(E.clone().add(V(0,0,-.1))),.2]);
const frost=p=>{let m=9;for(const[s,o]of SEEDS)m=Math.min(m,p.distanceTo(s)+o);return Math.max(0,Math.min(1,m*1.55))};
// ---------- mesh builder
class B{constructor(){this.p=[];this.n=[];this.c=[];this.f=[];this.j=[];this.w=[];this.i=[];this.m=[]}
 v(p,n,c,f,w,base){this.p.push(p.x,p.y,p.z);this.n.push(n.x,n.y,n.z);this.c.push(...c);this.f.push(...f);for(const[a,b]of w){this.j.push(a);this.w.push(b)}if(base)this.m.push(base.x-p.x,base.y-p.y,base.z-p.z);return this.p.length/3-1}
 tri(a,b,c,col,fr,w,base){const n=b.clone().sub(a).cross(c.clone().sub(a)).normalize();for(const[q,k]of[[a,0],[b,1],[c,2]])this.i.push(this.v(q,n,col[k],fr.length==3?fr[k]:fr,w,base))}
 geo(){const g=new T.BufferGeometry(),q=(a,s)=>new Uint8Array(a.map(x=>Math.max(0,Math.min(255,Math.round(x*s)))));g.setAttribute('position',new T.BufferAttribute(new Float32Array(this.p),3));g.setAttribute('normal',new T.BufferAttribute(new Float32Array(this.n),3));g.setAttribute('color',new T.BufferAttribute(q(this.c,255),4,true));g.setAttribute('_frost',new T.BufferAttribute(q(this.f,255),4,true));
  g.setAttribute('skinIndex',new T.BufferAttribute(new Uint8Array(this.j),4));g.setAttribute('skinWeight',new T.BufferAttribute(new Float32Array(this.w),4));g.setIndex(this.i);
  if(this.m.length){g.morphAttributes.position=[new T.BufferAttribute(new Float32Array(this.m.map(x=>-x)),3)];const p=g.attributes.position.array;for(let i=0;i<p.length;i++)p[i]+=this.m[i];g.morphTargetsRelative=true}return g}}
const thin=(o,tris)=>{const[ix]=MS.simplify(new Uint32Array(o.i),new Float32Array(o.p),3,tris*3,1,[]);const mp=new Map(),q=new B();for(const i of ix){if(!mp.has(i)){mp.set(i,q.p.length/3);q.p.push(...o.p.slice(i*3,i*3+3));q.n.push(...o.n.slice(i*3,i*3+3));for(const k of['c','f','j','w'])q[k].push(...o[k].slice(i*4,i*4+4))}q.i.push(mp.get(i))}return q};
const mixc=(a,b,t)=>a.map((x,i)=>x+(b[i]-x)*t);
const LOW={s:5};
function crystal(o,base,dir,len,rad,w,{sides=6,fr=[0,0,0,0],grow=null,flat=1}={}){dir=dir.clone().normalize();const a=Math.abs(dir.y)<.9?V(0,1,0):V(1,0,0),u=a.cross(dir).normalize(),v=dir.clone().cross(u),r0=R()*6.28,tip=rr(.62,.82);const ring=(t,r,s)=>Array.from({length:sides},(_,i)=>{const k=r0+i/sides*6.283;return base.clone().addScaledVector(dir,len*t+s*len*.07*Math.sin(k*2+r0)).addScaledVector(u,Math.cos(k)*r*flat).addScaledVector(v,Math.sin(k)*r)});
 sides=Math.min(sides,LOW.s);const A=ring(-.08,rad*.95,0),Bn=ring(tip*.55,rad*1.06,0),C=ring(tip,rad*.8,1),ap=base.clone().addScaledVector(dir,len).addScaledVector(u,rad*rr(-.35,.35));const ca=[.5,.72,.92,1],cb=[.72,.88,1,1],cc=[.95,.99,1,1];
 for(let i=0;i<sides;i++){const k=(i+1)%sides;o.tri(A[i],A[k],C[k],[ca,ca,cc],fr,w,grow);o.tri(A[i],C[k],C[i],[ca,cc,cc],fr,w,grow);o.tri(C[i],C[k],ap,[cc,cc,cc],fr,w,grow)}}
function claw(o,g,f,w,sg){const ns=sg,sides=5,rings=[];for(let s=0;s<ns;s++){const t=s/ns,cur=PN.clone().multiplyScalar(g.cl*.34*t*t),c=g.e.clone().addScaledVector(g.d2,g.cl*t-g.r*.75).add(cur),r=g.r*1.06*Math.pow(1-t,.72)*(1+.1*Math.sin(s*2.3));const dir=g.d2.clone().addScaledVector(PN,.68*t).normalize(),a=LAT.clone().addScaledVector(dir,-LAT.dot(dir)).normalize(),b=dir.clone().cross(a);rings.push(Array.from({length:sides},(_,i)=>{const k=i/sides*6.283+1.57+s*.12;return f(c.clone().addScaledVector(a,Math.cos(k)*r*.8).addScaledVector(b,Math.sin(k)*r*1.25))}))}
 const ap=f(g.e.clone().addScaledVector(g.d2,g.cl-g.r*.75).addScaledVector(PN,g.cl*.34)),flip=f(V(1,0,0)).x<0;const col=s=>mixc([.55,.78,.95,1],[.97,1,1,1],s/ns),fr=[0,0,0,0];const T3=(a,b,c,x,y,z)=>flip?o.tri(a,c,b,[x,z,y],fr,w):o.tri(a,b,c,[x,y,z],fr,w);
 for(let s=0;s<ns;s++)for(let i=0;i<sides;i++){const k=(i+1)%sides;if(s==ns-1)T3(rings[s][i],rings[s][k],ap,col(s),col(s),col(ns));else{T3(rings[s][i],rings[s][k],rings[s+1][k],col(s),col(s),col(s+1));T3(rings[s][i],rings[s+1][k],rings[s+1][i],col(s),col(s+1),col(s+1))}}}
// ---------- build one LOD
function build(L){seed=11;LOW.s=L.sides;const t0=Date.now();const M={};
 // body
 const nb=net(body,[-1.75,.55,-.62],[1.75,2.75,.62],L.h);const bo=new B(),BN=[];
 const BV=nb.vs;for(const p of BV){for(let k=0;k<2;k++){const n=grad(body,p,.004);p.addScaledVector(n,-body(p.x,p.y,p.z)*.8)}const n=grad(body,p,L.h*.55),n2=grad(bodyS,p,.012);BN.push(n2);const a=ao(body,p,n2),fr=frost(p);let wd=9;for(const w of WOUND)wd=Math.min(wd,el(p.x,p.y,p.z,...w));const dk=ss(.03,-.03,wd),m=fbm(p.x*5,p.y*5,p.z*5);
  const hand=ss(.02,.2,p.clone().set(Math.abs(p.x),p.y,p.z).sub(W).dot(D));let c=mixc([.80,.85,.9],[.97,.97,.97],m*.7+.3);c=mixc(c,[.52,.68,.80],hand*.75);c=mixc(c,[.1,.2,.32],dk*.9);const A=.35+.65*a;
  bo.v(p,n2,[c[0]*A,c[1]*(A*.97+.03),c[2]*(A*.92+.08),1],[fr,0,a,0],weights(p))}
 bo.i=nb.ix;
 M.Body=thin(bo,L.body);
 // fur
 const fu=new B();{const tr=nb.ix,ar=[];let sum=0;const pa=V(),e1=V(),e2=V();for(let i=0;i<tr.length;i+=3){e1.subVectors(BV[tr[i+1]],BV[tr[i]]);e2.subVectors(BV[tr[i+2]],BV[tr[i]]);sum+=e1.cross(e2).length()/2;ar.push(sum)}
  const cell=new Map(),key=(x,y,z)=>x+','+y+','+z;let n=0,tries=0;const base=L.furGap;
  while(tries<L.fur*14&&n<L.fur){tries++;const t=R()*sum;let lo=0,hi=ar.length-1;while(lo<hi){const m=lo+hi>>1;ar[m]<t?lo=m+1:hi=m}const a=BV[tr[lo*3]],b=BV[tr[lo*3+1]],c=BV[tr[lo*3+2]];let u=R(),v=R();if(u+v>1){u=1-u;v=1-v}const p=a.clone().multiplyScalar(1-u-v).addScaledVector(b,u).addScaledVector(c,v),nr=BN[tr[lo*3]].clone();
   const x=Math.abs(p.x),q=V(x,p.y,p.z),sx=Math.sign(p.x)||1;const dw=q.clone().sub(W).dot(D);if(x>.7&&p.y<1.4&&dw>.1)continue;let wd=9;for(const w of WOUND)wd=Math.min(wd,el(p.x,p.y,p.z,...w));if(wd<.025)continue;
   const arm=q.clone().sub(S).dot(E.clone().sub(S).normalize()),onArm=x>.5&&arm>-.05;let dir,len,lift=.32;
   if(onArm){const fo=segd(q.x,q.y,q.z,E,W)<segd(q.x,q.y,q.z,S,E);dir=(fo?D.clone():E.clone().sub(S).normalize());dir.y-=.35;dir.x*=sx;const k=fo?ss(-.65,-.02,dw):0;len=fo?.14+.15*k:.13+.05*ss(.2,-.05,arm);lift=fo?.36+.28*k:.3}
   else{dir=V(p.x*.35,-1,p.z*.15);const front=ss(.15,.75,nr.z)*ss(.42,.2,x)*ss(2.36,2.2,p.y)*ss(1.02,1.2,p.y);len=.17-.02*ss(1.4,2,p.y);if(p.y<1.25)len+=.16*ss(1.25,.95,p.y);if(front>.25){if(R()<front*.86)continue;len*=1-.62*front}if(p.y>2.36){dir=V(p.x*1.6,-.6,p.z*1.6);len=.16;lift=.5}lift=.3}
   const gp=base*(len>.2?1.15:1)*(len<.1?.8:1);const G=base*1.2,cx=Math.floor(p.x/G),cy=Math.floor(p.y/G),cz=Math.floor(p.z/G);let bad=0;for(let i=-1;i<2&&!bad;i++)for(let j=-1;j<2&&!bad;j++)for(let k=-1;k<2&&!bad;k++)for(const o of cell.get(key(cx+i,cy+j,cz+k))||[])if(o.distanceToSquared(p)<gp*gp){bad=1;break}if(bad)continue;const kk=key(cx,cy,cz);cell.has(kk)?cell.get(kk).push(p):cell.set(kk,[p]);
   dir.normalize().addScaledVector(nr,-dir.dot(nr)).normalize();const cl=noise(p.x*9+50,p.y*9,p.z*9)-.5;dir.applyAxisAngle(nr,cl*1.5+rr(-.22,.22));const side=dir.clone().cross(nr).normalize();len*=rr(.7,1.4)*L.furLen;const wid=(.0065+len*.046)*rr(.7,1.3)*L.furW;
   const a0=ao(body,p,nr),w=weights(p),fr=frost(p),ns=L.furSeg,prev=[];const br=rr(.86,1);
   for(let s=0;s<=ns;s++){const t=s/ns,lf=lift*(1-t*.75),c0=p.clone().addScaledVector(nr,-.012+len*lf*L.lift*t*(1.25-t*.5)).addScaledVector(dir,len*t*(1-lf*.25)).addScaledVector(side,cl*len*.5*t*t);c0.y-=len*.14*t*t;const ww=wid*(s==ns?0:(t<.01?.75:1.1-t*.55));const sh=(.48+.52*Math.pow(t,.8))*(.5+.5*a0)*br;const col=[sh*.97,Math.min(1,sh*.985+.01),Math.min(1,sh*.94+.07),1],ff=[fr,t*t,a0,R()];
    if(s==ns){const ti=fu.v(c0,nr.clone().addScaledVector(dir,.3).normalize(),col,ff,w);fu.i.push(prev[0],prev[1],ti,prev[1],prev[2],ti)}
    else{const sb=.55;const r=[fu.v(c0.clone().addScaledVector(side,-ww),nr.clone().addScaledVector(side,-sb).normalize(),col,ff,w),fu.v(c0.clone().addScaledVector(nr,ww*.55),nr,col,ff,w),fu.v(c0.clone().addScaledVector(side,ww),nr.clone().addScaledVector(side,sb).normalize(),col,ff,w)];if(s){fu.i.push(prev[0],prev[1],r[1],prev[0],r[1],r[0],prev[1],prev[2],r[2],prev[1],r[2],r[1])}prev.splice(0,3,...r)}}
   n++}console.log('tufts',n)}M.Fur=fu;
 // ice on the body
 const ic=new B(),proj=(p,d0)=>{const d=d0.clone().normalize();const q=p.clone();for(let i=0;i<40;i++){const v=body(q.x,q.y,q.z);q.addScaledVector(d,-v*.8)}return q};
 const onSurf=p=>{const q=p.clone();for(let i=0;i<14;i++)q.addScaledVector(grad(body,q,.01),-body(q.x,q.y,q.z)*.8);return q};
 const cluster=(o,p,n,lean,len,rad,spread,grow,fr)=>{const c=onSurf(p),nr=grad(bodyS,c,.03);if(lean)nr.add(lean).normalize();for(let i=0;i<n;i++){const k=i?rr(.3,1):0,a=R()*6.28,s1=nr.clone().cross(V(.3,.9,.2)).normalize(),s2=nr.clone().cross(s1);const q=onSurf(c.clone().addScaledVector(s1,Math.cos(a)*spread*k).addScaledVector(s2,Math.sin(a)*spread*k));const d=nr.clone().addScaledVector(s1,Math.cos(a)*k*.75).addScaledVector(s2,Math.sin(a)*k*.75);const l=len*(1-k*.6)*rr(.75,1.1);crystal(o,q.clone().addScaledVector(nr,-.02),d,l,rad*(1-k*.45)*rr(.8,1.15),weights(q),{grow:grow?q.clone().addScaledVector(nr,-.06):null,fr:fr||[0,0,0,0]})}};
 const q=L.ice;
 for(const[i,g]of fing.entries())for(const[s,f]of[['L',v=>v.clone()],['R',mir]]){claw(ic,g,f,[[bi[g.n+'2'+s],1],[0,0],[0,0],[0,0]],L.cseg);for(let k=0;k<(q>.8?3:1);k++){const a=k*2.1+i;crystal(ic,f(g.e.clone().addScaledVector(g.d2,-.02).addScaledVector(LAT,Math.cos(a)*g.r*.7).addScaledVector(PN,-Math.abs(Math.sin(a))*g.r*.8)),f(g.d2.clone().addScaledVector(LAT,Math.cos(a)*.6).addScaledVector(PN,-.5)),rr(.07,.12),.018,[[bi[g.n+'2'+s],1],[0,0],[0,0],[0,0]],{sides:5})}
   if(i){const kn=g.b.clone().addScaledVector(PN,-.05);crystal(ic,f(kn),f(PN.clone().multiplyScalar(-1).addScaledVector(D,.3)),rr(.09,.14),.028,[[bi['hand'+s],1],[0,0],[0,0],[0,0]],{sides:5})}}
 const N=k=>Math.max(2,Math.round(k*q));
 cluster(ic,V(-.66,2.42,-.03),N(9),V(-.3,.7,0),.46,.062,.15);cluster(ic,V(.6,2.42,-.05),N(6),V(.3,.6,-.1),.3,.05,.12);cluster(ic,V(-.42,2.4,-.2),N(5),V(-.1,.5,-.4),.32,.05,.1);
 for(const[y,l]of[[2.4,.3],[2.2,.38],[1.97,.34],[1.72,.27],[1.48,.2]])cluster(ic,V(rr(-.04,.04),y,-.45),N(5),V(0,.55,-.2),l,.052,.09);
 for(const[s,f]of[['L',v=>v.clone()],['R',mir]]){cluster(ic,f(E.clone().add(V(.08,.0,-.16))),N(5),f(V(.2,.1,-.3)),s=='R'?.3:.24,.045,.08);cluster(ic,f(E.clone().lerp(W,.55).add(V(.15,0,.02))),N(4),f(V(.5,.1,0)),.2,.036,.09)}
 for(const w of WOUND){const c=V(w[0],w[1],w[2]-.12);for(let i=0;i<N(9);i++){const p=c.clone().add(V(rr(-1,1)*w[3]*.75,rr(-1,1)*w[4]*.8,rr(-.02,.0)));const e=(p.x-c.x)/w[3],g=(p.y-c.y)/w[4];crystal(ic,p,V(e*.5,g*.5+.12,1),rr(.16,.3)*(1.2-.6*Math.hypot(e,g)),rr(.028,.05),weights(p),{sides:6})}}
 for(let i=0;i<N(26);i++){const a=i*2.4,k=Math.sqrt(i/26),p=V(Math.cos(a)*k*.2,1.02+k*.16,Math.sin(a)*k*.17-.02);crystal(ic,p,V(Math.cos(a)*k*.35,-1,Math.sin(a)*k*.35),rr(.13,.34)*(1.1-k*.55),rr(.026,.045),weights(p),{sides:5})}
 for(let i=0;i<N(16);i++){const a=i/16*6.283,p=onSurf(V(Math.sin(a)*.3,2.44,Math.cos(a)*.26));crystal(ic,p,V(Math.sin(a),.35+rr(0,.5),Math.cos(a)*.9),rr(.12,.24),rr(.022,.036),weights(p),{sides:5})}
 M.Ice=ic;
 // deep-freeze armour, grown by a morph target
 const ia=new B();{let pts=[];for(let i=0;i<9000&&pts.length<L.arm;i++){const p=BV[Math.floor(R()*BV.length)];if(Math.abs(p.x)>.7&&p.y<1.0)continue;if(p.y>2.42)continue;if(pts.some(o=>o.distanceTo(p)<L.armGap))continue;pts.push(p)}
  for(const p of pts){const n=grad(bodyS,p,.03),up=V(p.x*.3,.35,0),big=R()<.2;const w=weights(p);crystal(ia,p.clone().addScaledVector(n,-.03),n.clone().add(up).add(V(rr(-.4,.4),rr(-.3,.3),rr(-.4,.4))),(big?rr(.34,.48):rr(.18,.3)),(big?.095:rr(.07,.11)),w,{grow:p.clone().addScaledVector(n,-.07)})}}
 M.IceArmor=ia;
 // head ball
 const hb=new B(),wh=[[bi.headSpin,1],[0,0],[0,0],[0,0]];{const ps=[];const n=L.ball;for(let i=0;i<n;i++){const y=1-2*(i+.5)/n,r=Math.sqrt(1-y*y),a=i*2.39996+rr(-.25,.25);ps.push(V(Math.cos(a)*r,y+rr(-.04,.04),Math.sin(a)*r).normalize().multiplyScalar(.345*rr(.945,1.0)).add(BC))}
  const g=new ConvexGeometry(ps),p=g.attributes.position;const c=[.86,.95,1,1];for(let i=0;i<p.count;i+=3)hb.tri(V().fromBufferAttribute(p,i),V().fromBufferAttribute(p,i+1),V().fromBufferAttribute(p,i+2),(k=>[k,k,k])(c.map((x,q)=>q<3?x*(.72+.28*h3(i,5,9)):1)),[[1,0,0,0],[0,1,0,0],[0,0,1,0]],wh)}
 M.IceHead=hb;
 {for(let i=0;i<N(34);i++){const y=1-2*(i+.5)/N(34),r=Math.sqrt(1-y*y),a=i*2.4+rr(-.4,.4);const d=V(Math.cos(a)*r,y,Math.sin(a)*r);const big=i%6==2;if(Math.abs(d.y)<.5&&R()<.45)continue;for(let k=0;k<3;k++){const e=d.clone().add(V(rr(-.16,.16),rr(-.16,.16),rr(-.16,.16))).normalize();crystal(ic,BC.clone().addScaledVector(e,.31),e.clone().add(V(rr(-.3,.3),rr(-.3,.3),rr(-.3,.3))),(big?rr(.14,.2):rr(.06,.11))*(k?.65:1),rr(.016,.028)*(big?1.4:1),wh,{sides:5})}}}
 // skull frozen inside
 const sk=new B(),ws=[[bi.iceFloat,1],[0,0],[0,0],[0,0]];{const s=net(skull,[-.26,HC.y-.36,HC.z-.28],[.26,HC.y+.32,HC.z+.28],L.sh);for(const p of s.vs){const n=grad(skull,p,.006),x=Math.abs(p.x),y=p.y-HC.y,z=p.z-HC.z;const ho=Math.min(el(x,y,z,.077,.035,.175,.056,.064,.075),el(x,y,z,0,-.145,.17,.06,.088,.085),el(x,y,z,.014,-.03,.2,.012,.02,.03));const k=ss(.016,-.008,ho),a=.5+.5*ao(skull,p,n);const c=mixc([.93*a,.96*a,1*a],[.004,.012,.02],k);sk.v(p,n,[...c,1],[1,0,a,0],ws)}sk.i=s.ix;{const t=thin(sk,L.skull);Object.assign(sk,t)}
  const tc=[.85,.95,1,1];for(const[yy,dn]of[[-.072,-1],[-.222,1]])for(let i=-2;i<3;i++){const b=V(HC.x+i*.019,HC.y+yy-dn*.006*Math.abs(i),HC.z+.165-Math.abs(i)*.008);const l=.05-.007*Math.abs(i),a=b.clone().add(V(.008,0,0)),c=b.clone().add(V(-.008,0,0)),e=b.clone().add(V(0,0,-.012)),f=b.clone().add(V(0,0,.009)),t=b.clone().add(V(0,dn*l,-.004));for(const[p,q]of[[a,f],[f,c],[c,e],[e,a]])dn>0?sk.tri(p,t,q,[tc,tc,tc],[1,0,1,0],ws):sk.tri(p,q,t,[tc,tc,tc],[1,0,1,0],ws)}}
 const big=o=>{for(let i=0;i<o.p.length;i+=3){o.p[i]=BC.x+(o.p[i]-HC.x)*SK;o.p[i+1]=BC.y+.01+(o.p[i+1]-HC.y)*SK;o.p[i+2]=BC.z+(o.p[i+2]-HC.z-.01)*SK}};big(sk);M.Skull=sk;
 const ey=new B();for(const s of[-1,1]){const g=new T.IcosahedronGeometry(.016,0),p=g.attributes.position;for(let i=0;i<p.count;i+=3)ey.tri(...[0,1,2].map(k=>V().fromBufferAttribute(p,i+k).add(V(s*.077,HC.y+.033,HC.z+.135))),[[1,1,1,1],[1,1,1,1],[1,1,1,1]],[0,0,0,0],ws)}
 big(ey);M.Eyes=ey;
 // scene
 const bones=BD.map(([n])=>{const b=new T.Bone();b.name=n;return b});BD.forEach(([n,p,v],i)=>{if(p){const k=bi[p];bones[k].add(bones[i]);bones[i].position.copy(v).sub(BD[k][2])}else bones[i].position.copy(v)});
 const sc=new T.Group();sc.name='Hoarclaw';sc.add(bones[0]);sc.updateMatrixWorld(true);const skel=new T.Skeleton(bones);
 const std=(n,o)=>{const m=new T.MeshPhysicalMaterial({vertexColors:true,...o});m.name=n;return m};
 const ice=()=>std('Hoarclaw_Ice',{color:0xbfe6ff,roughness:.1,ior:1.31,transmission:.75,thickness:.15,attenuationColor:new T.Color(0x3f9fe0),attenuationDistance:.6});const iceM=ice();const hm=ice();hm.name='Hoarclaw_IceHead';
 const mats={Body:std('Hoarclaw_Skin',{roughness:.62}),Fur:std('Hoarclaw_Fur',{roughness:.78,side:T.DoubleSide}),Ice:iceM,IceArmor:iceM,IceHead:hm,Skull:std('Hoarclaw_Skull',{roughness:.45}),Eyes:std('Hoarclaw_Eyes',{emissive:0x59d8ff,emissiveIntensity:1,color:0xffffff})};
 let tris=0,vt=0;for(const k in M){const g=M[k].geo(),m=new T.SkinnedMesh(g,mats[k]);m.name=k;if(k=='IceArmor'){m.morphTargetDictionary={Grow:0};m.morphTargetInfluences=[0]}m.bind(skel,new T.Matrix4());sc.add(m);tris+=g.index.count/3;vt+=g.attributes.position.count;console.log(k,g.index.count/3)}
 console.log(L.n,'tris',tris,'verts',vt,(Date.now()-t0)/1e3+'s');return{sc,bones,tris}}
const LOD={pc:{n:'pc',h:.02,body:5200,fur:1350,furGap:.043,furSeg:2,furLen:1.5,furW:1.9,lift:1.35,ice:.62,cseg:4,sides:5,ball:90,sh:.012,skull:1100,arm:75,armGap:.18},quest:{n:'quest',h:.02,body:2400,fur:1150,furGap:.048,furSeg:1,furLen:1.5,furW:2.2,lift:1.7,ice:.34,cseg:3,sides:4,ball:60,sh:.012,skull:500,arm:45,armGap:.24}};
const rest=Object.fromEntries(BD.map(([n,p,v])=>[n,{p:v,par:p}]));
for(const k of process.argv[2]?[process.argv[2]]:['pc','quest']){const{sc,bones}=build(LOD[k]);const clips=makeClips(rest,{PN,D,LAT,fing:FN});
 const buf=await new GLTFExporter().parseAsync(sc,{binary:true,animations:clips,onlyVisible:false});fs.mkdirSync('out',{recursive:true});fs.writeFileSync(`out/${k}.glb`,Buffer.from(buf));fs.writeFileSync(`out/model-${k}.js`,`window.MODEL_${k}="${Buffer.from(buf).toString('base64')}";`);console.log(k,(buf.byteLength/1e6).toFixed(2)+'MB',clips.map(c=>c.name+' '+c.duration.toFixed(1)).join(', '))}
