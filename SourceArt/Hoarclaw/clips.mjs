import * as T from 'three';
const V=(a)=>new T.Vector3(...a),Q=(a)=>new T.Quaternion().setFromEuler(new T.Euler(a[0],a[1],a[2],'YXZ'));
const ss=(a,b,x)=>{x=Math.min(1,Math.max(0,(x-a)/(b-a)));return x*x*(3-2*x)};
// pose: root offset, root rot, spine rot, head rot, wrist targets, elbow poles, hand rot, curl, finger spread, armour, spin(turns)
export const BASE={o:[0,0,0],r:[.04,0,0],s:[.1,0,0],h:[.0,0,0],t:[.05,0,0],L:[1.0,1.2,.42],R:[-.9,1.36,.56],pL:[.8,-.1,-.75],pR:[-.8,-.1,-.75],hL:[-.1,0,.05],hR:[-.35,0,-.05],cL:.18,cR:.3,f:.1,g:0,cl:0,kL:0,kR:0};
const mix=(a,b,t)=>{const o={};for(const k in BASE){const x=a[k]??BASE[k],y=b[k]??BASE[k];o[k]=Array.isArray(x)?x.map((v,i)=>v+(y[i]-v)*t):x+(y-x)*t}return o};
const keys=K=>t=>{let i=0;while(i<K.length-2&&t>=K[i+1][0])i++;const[a,A]=K[i],[b,B2,e='s']=K[i+1];let u=Math.min(1,Math.max(0,(t-a)/(b-a)));u=e=='in'?u*u*u:e=='q'?u*u:e=='out'?1-(1-u)**3:e=='back'?1+2.2*(u-1)**3+1.2*(u-1)**2:u*u*(3-2*u);return mix(A,B2,u)};
const tau=Math.PI*2;
const LOOPS=['Idle','ArmWalk','ArmRun','Leap'];
// ground speed (m/s) so planted hands never slide; the viewer scrolls the floor with the same numbers
export const GAIT={ArmWalk:{T:1.3,st:.6,z0:.98,z1:-.08},ArmRun:{T:.82,st:.44,z0:1.12,z1:-.12}};
export const speedAt=(n,t)=>{const g=GAIT[n];if(g)return(g.z0-g.z1)/(g.st*g.T);if(n!='Leap')return 0;t%=1.8;return t<.3?.12:t<.6?.12+4*((t-.3)/.3)**2:t<1.3?3.9-.9*(t-.6)/.7:t<1.55?.12+2.9*(1-(t-1.3)/.25)**2:.12};
export function makeClips(rest,{PN,D,fing}){
 const P=n=>rest[n].p;const names=Object.keys(rest);
 const frame=(d,n)=>new T.Matrix4().makeBasis(d,n,d.clone().cross(n));
 const flat=s=>{const sg=s=='L'?1:-1,d=D.clone(),n=PN.clone();if(sg<0){d.x*=-1;n.x*=-1}const d2=V([.2*sg,0,1]).normalize(),n2=V([0,-1,0]);return new T.Quaternion().setFromRotationMatrix(frame(d2,n2).multiply(frame(d,n).invert()))};const PLT=flat('L'),PRT=flat('R');
 const solve=p=>{const W={},L={};const set=(n,q)=>{W[n]=q};const pos={};
  const par=n=>rest[n].par;const place=n=>{const q=par(n);pos[n]=pos[q].clone().add(P(n).clone().sub(P(q)).applyQuaternion(W[q]))};
  pos.root=V([0,0,0]);W.root=new T.Quaternion();
  pos.pelvis=P('pelvis').clone().add(V(p.o));W.pelvis=Q(p.r);
  place('tail');W.tail=W.pelvis.clone().multiply(Q(p.t));place('spine');W.spine=W.pelvis.clone().multiply(Q(p.s.map(v=>v*.5)));place('chest');W.chest=W.spine.clone().multiply(Q(p.s.map(v=>v*.5)));
  place('neck');W.neck=W.chest.clone().multiply(Q(p.h.map(v=>v*.35)));place('head');W.head=W.neck.clone().multiply(Q(p.h.map(v=>v*.65)));
W.iceFloat=W.head.clone();W.headSpin=W.head.clone().multiply(new T.Quaternion().setFromEuler(new T.Euler(p.spin*tau,p.spin*tau,.25,'YXZ')));const up=V([0,1,0]).applyQuaternion(W.head).lerp(V([0,1,0]),.35).normalize();const ball=pos.head.clone().addScaledVector(up,.365);
  for(const s of['L','R']){const sg=s=='L'?1:-1;place('clav'+s);const tg=V(p[s]);const rs=tg.clone().sub(pos['clav'+s]);const up=Math.atan2(rs.y,Math.abs(rs.x)+.6);W['clav'+s]=W.chest.clone().multiply(Q([0,0,sg*(p.cl+Math.max(-.12,Math.min(.5,(up+.5)*.45)))]));
   place('upper'+s);const A=pos['upper'+s],u0=P('fore'+s).clone().sub(P('upper'+s)),f0=P('hand'+s).clone().sub(P('fore'+s)),a=u0.length(),b=f0.length();const n0=u0.clone().cross(f0).normalize();
   const d=tg.clone().sub(A);let l=d.length();const m=(a+b)*.992;l=Math.max(.35,Math.min(m,l));d.normalize();const pole=V(p['p'+s]);pole.addScaledVector(d,-pole.dot(d)).normalize();const ca=(a*a+l*l-b*b)/(2*a*l),sa=Math.sqrt(Math.max(0,1-ca*ca));const du=d.clone().multiplyScalar(ca).addScaledVector(pole,sa).normalize();const el=A.clone().addScaledVector(du,a),wr=A.clone().addScaledVector(d,l),df=wr.clone().sub(el).normalize();let n=du.clone().cross(df);n.normalize();
   const mk=(dir,r0)=>new T.Quaternion().setFromRotationMatrix(frame(dir,n).multiply(frame(r0.clone().normalize(),n0).invert()));
   W['upper'+s]=mk(du,u0);W['fore'+s]=mk(df,f0);place('fore'+s);place('hand'+s);W['hand'+s]=W['fore'+s].clone();
   const dd=D.clone(),pn=PN.clone();if(s=='R'){dd.x*=-1;pn.x*=-1}const cx=dd.clone().cross(pn).normalize();// rotates dd toward palm
   W['hand'+s].slerp(s=='L'?PLT:PRT,p['k'+s]);const he=p['h'+s];W['hand'+s].multiply(new T.Quaternion().setFromAxisAngle(cx,he[0]).multiply(new T.Quaternion().setFromAxisAngle(dd,he[1]*sg)).multiply(new T.Quaternion().setFromAxisAngle(pn,he[2]*sg)));
   const c=p['c'+s];fing.forEach((f,i)=>{const th=i==0;const lag=1+.12*(i-2);const sp=new T.Quaternion().setFromAxisAngle(pn,(s=='L'?1:-1)*(i-2)*p.f*(th?.7:1)*-1);W[f+'1'+s]=W['hand'+s].clone().multiply(sp).multiply(new T.Quaternion().setFromAxisAngle(cx,c*(th?.5:1.0)*lag));W[f+'2'+s]=W[f+'1'+s].clone().multiply(new T.Quaternion().setFromAxisAngle(cx,c*(th?.5:1.15)*lag));W['tip_'+f+s]=W[f+'2'+s].clone();place(f+'1'+s);place(f+'2'+s);place('tip_'+f+s)})}
  for(const n of names){const q=par(n);L[n]=q?W[q].clone().invert().multiply(W[n]):W[n].clone()}
  return{L,pel:pos.pelvis.clone(),ball,pos}};
 const bake=(name,dur,fn)=>{const N=Math.round(dur*30),bs=[],bp=[],ts=[],qs=Object.fromEntries(names.map(n=>[n,[]])),pp=[],g=[];let last={};for(let i=0;i<=N;i++){const t=i/N*dur;ts.push(t);const p=mix(BASE,fn(t),1);const full=fn(t);p.spin=full.spin??0;const r=solve(p);for(const n of names){const q=r.L[n];if(last[n]&&last[n].dot(q)<0)q.set(-q.x,-q.y,-q.z,-q.w);last[n]=q.clone();qs[n].push(q.x,q.y,q.z,q.w)}pp.push(r.pel.x,r.pel.y,r.pel.z);g.push(p.g);bs.push(r.ball)}
  {const b=bs[0].clone(),k=1-Math.exp(-11/30);const loop=LOOPS.includes(name);for(let q=loop?0:1;q<2;q++){if(q)bp.length=0;bs.forEach((t,i)=>{if(i||!q&&0)b.lerp(t,k);b.y=Math.max(b.y,t.y-.03);bp.push(b.x,b.y+.035*Math.sin(i/N*tau*Math.max(1,Math.round(dur/2)))*(loop?1:0),b.z)})}if(loop){bp.splice(0,3,...bp.slice(-3))}}

  const tr=[new T.VectorKeyframeTrack('pelvis.position',ts,pp),new T.VectorKeyframeTrack('iceFloat.position',ts,bp),new T.NumberKeyframeTrack('IceArmor.morphTargetInfluences[Grow]',ts,g)];for(const n of names)if(n!='root'&&!n.startsWith('tip_'))tr.push(new T.QuaternionKeyframeTrack(n+'.quaternion',ts,qs[n]));return new T.AnimationClip(name,dur,tr)};
 const add=(p,f)=>{const o={...mix(BASE,p,1),spin:p.spin};f(o);return o};
 const breathe=(p,t,w=tau/3,k=1)=>add(p,o=>{const b=Math.sin(t*w)*k,c=Math.cos(t*w)*k;o.o[1]+=.045*b;o.s[0]+=-.035*c;o.cl+=.04*-c;o.L[1]+=.03*b;o.R[1]+=.03*b;o.t[0]+=.1*Math.sin(t*w-1)*k;o.t[2]+=.07*Math.sin(t*w*.5)*k;o.cL+=.1*Math.sin(t*w+1)*k;o.cR+=.1*Math.sin(t*w+2.2)*k});
 const C=[];
 C.push(bake('RestPose',1,()=>({o:[0,0,0],r:[0,0,0],s:[0,0,0],t:[0,0,0],L:P('handL').toArray(),R:P('handR').toArray(),pL:[.4,0,-1],pR:[-.4,0,-1],hL:[0,0,0],hR:[0,0,0],cL:0,cR:0,f:0,spin:0})));
 const gy=(()=>{const r=solve({...BASE,spin:0,L:[.8,.5,.6],kL:1,hL:[0,0,0],cL:.04,o:[0,-.5,0]});return .5-Math.min(...fing.map(f=>r.pos['tip_'+f+'L'].y))+(r.pos.handL.y-.5)-.015})();console.log('planted wrist height',gy.toFixed(3));
 // standing on his arms, body slung between them
 const ST={o:[0,-.5,-.12],r:[.24,0,0],s:[.1,0,0],h:[-.22,0,0],t:[.35,0,0],L:[.83,gy,.46],R:[-.83,gy,.5],pL:[.95,.15,-.65],pR:[-.95,.15,-.65],hL:[0,0,0],hR:[0,0,0],cL:.04,cR:.04,f:.12,kL:1,kR:1,g:0};
 const idle0=ST;
 const sp=(a)=>t=>{let i=0;while(i<a.length-2&&t>=a[i+1][0])i++;const u=Math.min(1,(t-a[i][0])/(a[i+1][0]-a[i][0]));return a[i][1]+(a[i+1][1]-a[i][1])*u};
 const one=(name,d,K,S,ex)=>{const k=keys(K),s=sp(S);C.push(bake(name,d,t=>{const p={...k(t),spin:s(t)};ex?.(p,t);return p}))};
 C.push(bake('Idle',6,t=>{const w=tau/6,b=Math.sin(t*w*2),u=Math.max(0,Math.min(1,(t-3)/1.3)),li=Math.sin(u*Math.PI)**1.3;return{...ST,o:[.07*Math.sin(t*w)+.07*li,-.5+.035*b,-.12+.02*Math.cos(t*w*2)],r:[.24-.02*b,.07*Math.sin(t*w),-.04*Math.sin(t*w)-.05*li],s:[.1-.05*b,0,0],cl:.04*b,h:[-.22+.05*Math.sin(t*w*2+1),.26*Math.sin(t*w+.5),.09*Math.sin(t*w)],t:[.35+.1*Math.sin(t*w*2-1),0,.1*Math.sin(t*w-1)],R:[-.83+.1*li,gy+.34*li,.5+.16*li],kR:1-.55*li,cR:.04+.75*li*(.6+.4*Math.sin(t*9)),cL:.04+.03*b,spin:2*t/6}}));
 const gait=(n,o)=>{const G=GAIT[n];C.push(bake(n,G.T,t=>{const w=tau/G.T,hand=(ph,sg)=>{const u=((t/G.T+ph)%1+1)%1;if(u<G.st)return{p:[sg*o.x,gy,G.z0+(G.z1-G.z0)*u/G.st],k:1,c:.04,h:0};const k=(u-G.st)/(1-G.st),e=k*k*(3-2*k),up=Math.sin(k*Math.PI);return{p:[sg*(o.x+.16*up),gy+o.lift*up,G.z1+(G.z0-G.z1)*e-.12*up*(1-k)],k:1-up*.85,c:.04+.6*up,h:-.25*Math.sin(k*tau)*up}};const l=hand(0,1),r=hand(.5,-1),s=Math.sin(w*t+.45),c=Math.cos(w*2*t-o.ph);
  return{o:[o.sway*Math.sin(w*t-.35),o.y+o.bob*c,o.z||0],r:[o.pitch+.05*Math.sin(w*2*t),-o.yaw*Math.cos(w*t-.5),o.roll*Math.sin(w*t-.35)],s:[.1-.04*c,-o.yaw*Math.cos(w*t-.5),0],h:[-o.pitch*.9-.05*c,o.yaw*1.5*Math.cos(w*t-.5),-o.roll*.6*s],t:[.45+.2*Math.sin(w*2*t-1),0,.28*Math.sin(w*t-1.2)],L:l.p,R:r.p,pL:[.95,.2,-.6],pR:[-.95,.2,-.6],hL:[l.h,0,0],hR:[r.h,0,0],cL:l.c,cR:r.c,kL:l.k,kR:r.k,f:.14,spin:t/G.T}}))};
 gait('ArmWalk',{x:.72,lift:.34,y:-.52,bob:.045,pitch:.46,yaw:.17,roll:.07,sway:.09,ph:2.2,z:-.05});
 gait('ArmRun',{x:.64,lift:.55,y:-.44,bob:.12,pitch:.62,yaw:.27,roll:.1,sway:.07,ph:2.9,z:0});
 // both hands slam down, haul the body through, then he flies
 const trav=(a,b)=>{let s=0;const n=60;for(let i=0;i<n;i++)s+=speedAt('Leap',a+(b-a)*(i+.5)/n)*(b-a)/n;return s};const zL=1.06,zT=zL-trav(1.3,1.8)-trav(0,.6);
 const body=keys([[-.5,{o:[0,-.5,.0],r:[.42,0,0],h:[-.4,0,0],t:[.1,0,0]}],[.18,{o:[0,-.68,-.02],r:[.5,0,0],s:[.2,0,0],h:[-.6,0,0],t:[.7,0,0]}],[.6,{o:[0,-.28,.28],r:[.72,0,0],s:[-.05,0,0],h:[-.7,0,0],t:[.2,0,0]},'in'],[.95,{o:[0,.42,.12],r:[.38,0,0],s:[-.15,0,0],h:[-.35,0,0],t:[-.45,0,0]},'out'],[1.28,{o:[0,-.45,.06],r:[.46,0,0],s:[.05,0,0],h:[-.42,0,0],t:[.1,0,0]},'q'],[1.48,{o:[0,-.6,.02],r:[.5,0,0],s:[.15,0,0],h:[-.52,0,0],t:[.5,0,0]},'out'],[1.98,{o:[0,-.68,-.02],r:[.5,0,0],s:[.2,0,0],h:[-.6,0,0],t:[.7,0,0]}]]);
 C.push(bake('Leap',1.8,t=>{const p=body(t<.18?t+1.8:t);let y=gy,z,k=1,c=.04,x=.68,h=0;if(t<.6)z=zL-trav(1.3,1.8)-trav(0,t);else if(t>=1.3)z=zL-trav(1.3,t);else{const u=(t-.6)/.7,e=ss(.08,.95,u),up=Math.sin(u*Math.PI);z=zT+(zL-zT)*e-.5*Math.sin(Math.min(1,u*2.2)*Math.PI)*(1-e);y=gy+1.25*Math.pow(up,.8);x=.68+.42*up;k=1-ss(0,.2,u)*(1-ss(.6,1,u));c=.04+.35*up;h=-.3*up}return{...p,L:[x,y,z],R:[-x,y,z],pL:[.95,.2,-.6],pR:[-.95,.2,-.6],hL:[h,0,0],hR:[h,0,0],cL:c,cR:c,kL:k,kR:k,f:.14+.1*(1-k),spin:t/1.8}}));
 const pl={L:ST.L,kL:1,hL:[0,0,0],cL:.04},pr={R:ST.R,kR:1,hR:[0,0,0],cR:.04},cx={pL:ST.pL,pR:ST.pR,g:0};
 one('ClawSwipe',2,[[0,idle0],
  [.36,{...cx,...pl,o:[.16,-.46,-.1],r:[.06,-.45,-.1],s:[-.05,-.4,0],h:[-.1,.6,0],t:[.3,0,.2],R:[-1.15,1.85,-.25],pR:[-1,-.2,-.4],hR:[-.5,0,0],cR:.35,kR:0,f:.22}],
  [.47,{...cx,...pl,o:[.17,-.44,-.12],r:[.03,-.5,-.1],s:[-.08,-.45,0],h:[-.1,.65,0],t:[.35,0,.2],R:[-1.12,1.95,-.32],pR:[-1,-.2,-.4],hR:[-.55,0,0],cR:.28,kR:0,f:.26}],
  [.64,{...cx,...pl,o:[.1,-.52,.1],r:[.36,.5,.06],s:[.2,.4,0],h:[-.25,-.6,0],t:[.2,0,-.3],R:[.3,.95,1.2],pR:[-1,.1,-.2],hR:[.35,0,0],cR:.3,kR:0,f:.22},'in'],
  [.8,{...cx,...pl,o:[.0,-.52,.06],r:[.34,.4,.04],s:[.16,.36,0],h:[-.25,-.5,0],t:[.2,0,-.2],R:[.1,.75,1.1],pR:[-1,.1,-.2],hR:[.35,0,0],cR:.3,kR:.2,f:.2},'out'],
  [1.0,{...cx,...pr,o:[-.16,-.44,-.04],r:[.06,.5,.1],s:[-.05,.42,0],h:[-.1,-.6,0],t:[.3,0,-.2],L:[1.12,1.95,-.28],pL:[1,-.2,-.4],hL:[-.55,0,0],cL:.28,kL:0,f:.26}],
  [1.18,{...cx,...pr,o:[-.1,-.54,.16],r:[.38,-.5,-.06],s:[.2,-.4,0],h:[-.25,.6,0],t:[.2,0,.3],L:[-.3,.92,1.24],pL:[1,.1,-.2],hL:[.35,0,0],cL:.3,kL:0,f:.22},'in'],
  [1.38,{...cx,...pr,o:[-.06,-.53,.1],r:[.34,-.42,-.05],s:[.16,-.36,0],h:[-.25,.5,0],t:[.25,0,.2],L:[-.15,.75,1.1],pL:[1,.1,-.2],hL:[.35,0,0],cL:.35,kL:.2,f:.18},'out'],[2,idle0]],[[0,0],[.5,.3],[1.2,1.4],[2,2]]);
 const P2=(x,z)=>({L:[x,gy,z],R:[-x,gy,z],kL:1,kR:1,hL:[0,0,0],hR:[0,0,0],cL:.04,cR:.04,f:.16});
 one('GlacierSlam',2.9,[[0,idle0],[.5,{...ST,o:[0,-.7,-.1],r:[.42,0,0],s:[.2,0,0],h:[-.4,0,0],t:[.6,0,0]}],
  [.92,{o:[0,.3,-.1],r:[-.2,0,0],s:[-.32,0,0],h:[.15,0,0],t:[.5,0,0],L:[1.02,2.85,-.05],R:[-1.02,2.85,-.05],pL:[1,.1,.25],pR:[-1,.1,.25],hL:[-.3,0,0],hR:[-.3,0,0],cL:.25,cR:.25,f:.2},'out'],
  [1.16,{o:[0,.36,-.1],r:[-.25,0,0],s:[-.38,0,0],h:[.2,0,0],t:[.55,0,0],L:[1.04,2.9,-.12],R:[-1.04,2.9,-.12],pL:[1,.1,.25],pR:[-1,.1,.25],hL:[-.4,0,0],hR:[-.4,0,0],cL:.2,cR:.2,f:.24}],
  [1.34,{...cx,...P2(.6,1.05),o:[0,-.6,.12],r:[.6,0,0],s:[.32,0,0],h:[-.75,0,0],t:[-.3,0,0]},'in'],[1.95,{...cx,...P2(.6,1.05),o:[0,-.57,.1],r:[.55,0,0],s:[.3,0,0],h:[-.75,0,0],t:[0,0,0]},'out'],[2.9,idle0]],[[0,0],[1,.5],[1.4,1.2],[2.9,2]]);
 const bl={...cx,...P2(.92,.42),o:[0,-.54,.06],r:[.34,0,0],s:[.14,0,0],h:[-.3,0,0],t:[.5,0,0]},inh={...cx,...P2(.92,.42),o:[0,-.42,-.3],r:[.02,0,0],s:[-.28,0,0],h:[-.35,0,0],t:[.2,0,0],cl:.15};
 one('BlizzardBreath',4.4,[[0,idle0],[.75,inh],[.95,{...inh,o:[0,-.4,-.33],h:[-.42,0,0],cl:.18}],[1.12,bl,'in'],[3.4,bl],[4.4,idle0]],[[0,0],[.9,1],[1.1,1.6],[3.4,9],[4.4,10]],(p,t)=>{const k=ss(1.1,1.3,t)*(1-ss(3.2,3.5,t));p.h=[p.h[0]+.02*Math.sin(t*50)*k,p.h[1]+.5*Math.sin((t-1.1)*2.73)*k,p.h[2]+.03*Math.sin(t*37)*k];p.r=[p.r[0]+.006*Math.sin(t*61)*k,p.r[1]+.12*Math.sin((t-1.1)*2.73)*k,p.r[2]]});
 const cu={o:[0,-.6,0],r:[.16,0,0],s:[.5,0,0],h:[.3,0,0],t:[-.3,0,0],L:[-.12,1.2,.62],R:[.12,1.03,.64],pL:[1,.0,.1],pR:[-1,.0,.1],cL:.7,cR:.7,f:.05,g:0};
 const fl={...cx,...P2(1.0,.35),o:[0,-.42,-.06],r:[.04,0,0],s:[-.24,0,0],h:[-.2,0,0],t:[.3,0,0],cl:.08,g:1};
 one('DeepFreeze',6,[[0,idle0],[.6,cu],[1.7,{...cu,g:.72}],[2.0,{...cu,g:.78}],[2.25,fl,'in'],[4.1,{...fl,o:[0,-.46,-.04]}],[4.45,{...fl,o:[0,-.66,.0],r:[.4,0,0],s:[.2,0,0],h:[-.3,0,0]}],[4.68,{...fl,g:0,o:[0,-.36,-.12],r:[-.06,0,0],s:[-.32,0,0],h:[-.3,0,0]},'out'],[6,idle0]],[[0,0],[2,1],[2.4,2],[4.4,3],[6,4]],(p,t)=>{const k=ss(.8,1.8,t)*(1-ss(2,2.1,t))+ss(4.2,4.45,t)*(1-ss(4.5,4.6,t));p.r=[p.r[0]+.018*Math.sin(t*70)*k,p.r[1]+.02*Math.sin(t*57)*k,p.r[2]];if(t>4.5)p.g=Math.max(0,1-(t-4.5)/.06)});
 return C}
