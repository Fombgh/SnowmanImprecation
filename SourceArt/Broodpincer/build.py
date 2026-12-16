import os,sys;HERE=os.path.dirname(os.path.abspath(__file__));sys.path.insert(0,HERE);os.makedirs(HERE+'/out',exist_ok=True);os.chdir(HERE+'/out')
from mesh import *
import anim as A,cv2
from mathutils import Matrix,Vector
Q=sys.argv[1];low=pickle.load(open(f'low_{Q}.pkl','rb'));rng=np.random.default_rng(7)
bpy.ops.wm.read_factory_settings(use_empty=True);sc=bpy.context.scene;sc.render.fps=30
NM='Broodpincer';col=sc.collection
# ---- armature
ad=bpy.data.armatures.new(NM+'_Rig');ar=bpy.data.objects.new(NM+'_Rig',ad);col.objects.link(ar);bpy.context.view_layer.objects.active=ar;bpy.ops.object.mode_set(mode='EDIT')
for n,(p,h,t) in A.B.items():
    b=ad.edit_bones.new(n);b.head=h;b.tail=t
    if p:b.parent=ad.edit_bones[p]
bpy.ops.object.mode_set(mode='OBJECT');REST={b.name:np.array(b.matrix_local.to_3x3()) for b in ad.bones}
# ---- weights: list of (bone, weight array) for points in the part's own space
def chain(p,js,names,w):
    """js: joints between consecutive bones with the two bone directions"""
    W_=np.zeros((len(p),len(names)));W_[:,0]=1
    for i,(c,d0,d1) in enumerate(js):
        d=d0/np.linalg.norm(d0)+d1/np.linalg.norm(d1);d/=np.linalg.norm(d);s=sst(-w[i],w[i],(p-c)@d);W_[:,i+1]=W_[:,i]*s;W_[:,i]*=1-s
    return list(zip(names,W_.T))
def weights(n,p,k):
    if n=='torso':
        z=p[:,2]-.25*sst(.2,.5,p[:,1]);a=sst(2.15,2.55,z)*sst(.75,.35,p[:,1]);b=sst(2.70,3.15,p[:,2]);return[('Hips',1-a),('Spine',a*(1-b)),('Chest',a*b)]
    if n=='head':
        s=sst(up((0,0,3.86))[2],up((0,0,4.02))[2],p[:,2]);return[('Chest',(1-s)*.6),('Head',1-(1-s)*.6)]
    o=np.ones(len(p))
    if n=='cheli':return[('Jaw_'+k,o)]
    if n=='fang':return[('Fang_'+k,o)]
    if n=='thumb':return[('PincerThumb_'+k,o)]
    if n=='abdomen':s=sst(.95,1.35,p[:,1]);return[('Hips',1-s),('Abdomen',s)]
    if n=='palp':q=dn(p);return chain(q,[(PP[1],PP[1]-PP[0],PP[2]-PP[1])],['Palp1_'+k,'Palp2_'+k],[.03])
    if n=='arm':q=dn(p);return chain(q,[(E_,E_-S,W-E_),(W,W-E_,PD)],['UpperArm_'+k,'Forearm_'+k,'Pincer_'+k],[.09,.05])
    P=[V(a,0,b) for a,b in LEG];i=k;return chain(p,[(P[1],P[1]-P[0],P[2]-P[1]),(P[2],P[2]-P[1],P[3]-P[2]),(P[3],P[3]-P[2],P[4]-P[3])],[f'{b}{i}' for b in('Coxa','Femur','Tibia','Tarsus')],[.05,.07,.035])
def places(n):
    """(bone suffix, 3x3, offset, flipped?) for every copy of a part"""
    I=np.eye(3)
    if n=='leg':
        o=[]
        for i in range(4):
            R=A.Rz(np.radians(LYAW[i]-90));t=np.array([LR0[i][0],LR0[i][1]+.12,1.95]);o+=[(f'{i+1}_L',R,t,0),(f'{i+1}_R',A.MX@R,A.MX@t,1)]
        return o
    return[('L',I,np.zeros(3),0),('R',A.MX,np.zeros(3),1)]
class Acc:
    def __init__(s):s.v=[];s.n=[];s.f=[];s.uv=[];s.c=[];s.w={};s.N=0
    def add(s,v,f,n,w,uv=None,c=None,flip=0):
        s.v.append(v);s.n.append(n);s.f.append((f[:,::-1] if flip else f)+s.N)
        if uv is not None:s.uv.append(uv)
        if c is not None:s.c.append(c)
        for b,x in w:s.w.setdefault(b,[]).append((np.arange(len(v))+s.N,x))
        s.N+=len(v)
    def make(s,name,mt):
        v=np.concatenate(s.v);f=np.concatenate(s.f);n=np.concatenate(s.n);n=n/np.linalg.norm(n,axis=1)[:,None]
        me=bpy.data.meshes.new(name);me.from_pydata(v.tolist(),[],f.tolist());me.materials.append(mt)
        if s.uv:
            U=np.concatenate(s.uv).copy();U[:,1]=1-U[:,1];me.uv_layers.new(name='UVMap').data.foreach_set('uv',U[f.ravel()].astype(F).ravel())
        if s.c:
            c=np.concatenate(s.c);a=me.color_attributes.new('Color','FLOAT_COLOR','POINT');a.data.foreach_set('color',np.c_[c,np.ones(len(c))].astype(F).ravel())
        me.polygons.foreach_set('use_smooth',[True]*len(f));me.normals_split_custom_set_from_vertices(n.tolist())
        o=bpy.data.objects.new(name,me);col.objects.link(o);o.parent=ar
        tot=np.zeros(len(v))
        for b,l in s.w.items():
            g=o.vertex_groups.new(name=b)
            for i,x in l:
                for a,y in zip(i.tolist(),np.asarray(x).tolist()):
                    if y>.004:g.add([a],y,'REPLACE')
        o.modifiers.new('Armature','ARMATURE').object=ar;return o
# ---- materials
def img(k,cs):
    i=bpy.data.images.load(os.path.abspath(f'tex_{Q}_{k}.jpg'));i.colorspace_settings.name=cs;i.name=f'{NM}_{k}';i.pack();return i
m=bpy.data.materials.new(NM+'_Body');m.use_nodes=True;nt=m.node_tree;bs=nt.nodes['Principled BSDF'];m.use_backface_culling=True
def tx(k,cs,x,y):n=nt.nodes.new('ShaderNodeTexImage');n.image=img(k,cs);n.location=(x,y);return n
nt.links.new(tx('color','sRGB',-700,400).outputs[0],bs.inputs['Base Color']);o_=tx('orm','Non-Color',-900,100);sp=nt.nodes.new('ShaderNodeSeparateColor');sp.location=(-500,100);nt.links.new(o_.outputs[0],sp.inputs[0]);nt.links.new(sp.outputs[1],bs.inputs['Roughness'])
bs.inputs['Metallic'].default_value=0
nm=nt.nodes.new('ShaderNodeNormalMap');nm.location=(-400,-200);nt.links.new(tx('normal','Non-Color',-700,-200).outputs[0],nm.inputs['Color']);nt.links.new(nm.outputs[0],bs.inputs['Normal'])
nt.links.new(tx('emit','sRGB',-700,-500).outputs[0],bs.inputs['Emission Color']);bs.inputs['Emission Strength'].default_value=1.1
gr=bpy.data.node_groups.new('glTF Material Output','ShaderNodeTree');gr.interface.new_socket('Occlusion',in_out='INPUT',socket_type='NodeSocketFloat');g=nt.nodes.new('ShaderNodeGroup');g.node_tree=gr;g.location=(0,-400);nt.links.new(sp.outputs[0],g.inputs[0])
mb=bpy.data.materials.new(NM+'_Bristles');mb.use_nodes=True;vc=mb.node_tree.nodes.new('ShaderNodeVertexColor');vc.layer_name='Color';b2=mb.node_tree.nodes['Principled BSDF'];mb.node_tree.links.new(vc.outputs[0],b2.inputs['Base Color']);b2.inputs['Roughness'].default_value=.55;mb.use_backface_culling=True
me_=bpy.data.materials.new(NM+'_Eyes');me_.use_nodes=True;b3=me_.node_tree.nodes['Principled BSDF'];b3.inputs['Base Color'].default_value=(.25,.03,.005,1);b3.inputs['Roughness'].default_value=.06;b3.inputs['Emission Strength'].default_value=.95;me_.use_backface_culling=True
yy,xx=np.mgrid[0:128,0:128]/127.*2-1;rr=np.hypot(xx,yy);c=np.array([.05,.004,.0])+np.array([.95,.15,.004])*(sst(.95,.25,rr)**1.3)[...,None]+np.array([.0,.50,.10])*(sst(.42,.0,rr))[...,None]+np.array([.5,.06,0])*np.exp(-((rr-.86)/.05)**2)[...,None]
c*=1-.96*(sst(.075,.045,np.abs(xx))*sst(.62,.50,np.abs(yy)))[...,None]
cv2.imwrite('tex_eye.png',(np.clip(c,0,1)**(1/2.2)*255).astype(np.uint8)[:,:,::-1]);ei=me_.node_tree.nodes.new('ShaderNodeTexImage');ei.image=bpy.data.images.load(os.path.abspath('tex_eye.png'));ei.image.name=NM+'_eye';ei.image.pack();me_.node_tree.links.new(ei.outputs[0],b3.inputs['Emission Color'])
# ---- body
body=Acc()
for n in PARTS:
    v,f,uv,nn=low[n]
    for k,R,t,fl in places(n):body.add(v@R.T+t,f,nn@R.T,weights(n,v,k),uv,flip=fl)
OB=[body.make('Body',m)]
# ---- bristles
hair=Acc();qn=1. if Q=='pc' else .45
def bristles(n,cnt,keep,ln_,dirf,r=.011):
    v,f,_,_=low[n];a,b,c=v[f[:,0]],v[f[:,1]],v[f[:,2]];ar_=np.linalg.norm(np.cross(b-a,c-a),axis=1);cnt=int(cnt*qn)
    ids=rng.choice(len(f),cnt*14,p=ar_/ar_.sum());u=rng.random((len(ids),2));fl=u.sum(1)>1;u[fl]=1-u[fl];p=(a[ids]+(b-a)[ids]*u[:,:1]+(c-a)[ids]*u[:,1:]).astype(F)
    ok=keep(p);p=p[ok>rng.random(len(p))][:cnt];g=grad(PARTS[n][0],p,.01);p=p-g*ev(PARTS[n][0],p)[:,None]
    d=dirf(p,g);d=d+rng.normal(0,.16,d.shape);d/=np.linalg.norm(d,axis=1)[:,None];L=(ln_*(.6+.8*rng.random(len(p))))[:,None]
    s=np.cross(d,g+.01);s/=np.linalg.norm(s,axis=1)[:,None]+1e-9;t=np.cross(d,s);w=r*(1 if Q=='pc' else 1.45)*(.7+.6*rng.random((len(p),1)))
    o=p-g*.01;rg=[o+(s*np.cos(q)+t*np.sin(q))*w for q in(0,2.094,4.189)];tip=p+d*L
    vv=np.stack(rg+[tip],1).reshape(-1,3);nr=np.stack([g*.5+(x-o)/w*.6 for x in rg]+[g*.6+d*.4],1).reshape(-1,3)
    ff=(np.array([[0,1,3],[1,2,3],[2,0,3]])[None]+np.arange(len(p))[:,None,None]*4).reshape(-1,3)
    z=rng.random((len(p),1));tipc=np.where(z<.55,[[.62,.15,.02]],[[.16,.075,.05]]);rc_=np.full((len(p),3),.022)
    cc=np.stack([rc_,rc_,rc_,tipc],1).reshape(-1,3)
    # orient outward
    e1=vv[ff[0,1]]-vv[ff[0,0]];e2=vv[ff[0,2]]-vv[ff[0,0]]
    if np.cross(e1,e2)@(vv[ff[0,0]]+vv[ff[0,1]]-2*o[0])<0:ff=ff[:,::-1]
    for k,R,t_,fl in places(n):hair.add(vv@R.T+t_,ff,nr@R.T,weights(n,np.repeat(p,4,0),k),c=cc,flip=fl)
PL=[V(a,0,b) for a,b in LEG]
def legd(p,g):
    fm=sst(-.1,.1,(PL[2][0]-p[:,0])) ;a=(PL[2]-PL[1]);a/=np.linalg.norm(a);b=(PL[3]-PL[2]);b/=np.linalg.norm(b);return g*.75+np.where((p[:,0]<PL[2][0])[:,None],a,b)*.8
bristles('leg',40,lambda p:.15+.85*sst(.5,.2,np.abs(p[:,0]-PL[2][0]))+.4*(p[:,0]>1.5),.17,legd,.0095)
bristles('abdomen',110,lambda p:sst(1.15,1.5,p[:,1])*sst(1.75,2.1,p[:,2])*sst(.0,.42,p[:,0]+.4*sst(2.6,2.3,p[:,2])),.20,lambda p,g:g*.65+V(0,.95,-.15),.010)
bristles('torso',95,lambda p:np.maximum(sst(3.95,4.15,p[:,2])*sst(-.95,-.6,p[:,1]),.0)*sst(1.1,.9,p[:,0]),.26,lambda p,g:g*.8+V(.15,.75,.1),.012)
bristles('head',34,lambda p:sst(4.45,4.6,p[:,2])*sst(-1.02,-.9,p[:,1]),.15,lambda p,g:g*.7+V(0,.8,.2),.009)
bristles('cheli',14,lambda p:sst(4.4,4.2,p[:,2])*(p[:,1]<-1.2),.10,lambda p,g:g*.6+V(0,-.2,-.8),.007)
bristles('palp',12,lambda p:.8*np.ones(len(p)),.10,lambda p,g:g*.7+V(0,-.2,-.6),.007)
bristles('arm',34,lambda p:sst(.95,1.15,((dn(p)-S)@(E_-S))/((E_-S)@(E_-S)))*(dn(p)[:,1]>W[1]+.1),.13,lambda p,g:g*.8+(W-E_)*.5,.009)
OB.append(hair.make('Bristles',mb))
# ---- eyes: front caps only
eye=Acc()
for j,(c,r) in enumerate(EY):
    big=r>.07*1.2;S1,S2=((12,6) if big else(8,4)) if Q=='pc' else((8,4) if big else(6,2));d=EYEN(EYES[j][0]);F_=A.frame(d,[0,0,1]);vs=[d*r];uv=[(.5,.5)];
    for a in range(1,S2+1):
        th=a/S2*1.85
        for b in range(S1):ph=b/S1*2*np.pi;vs.append(F_@np.array([np.cos(th),np.sin(th)*np.cos(ph),np.sin(th)*np.sin(ph)])*r);q=min(1,th/1.5)*.5;uv.append((.5+q*np.cos(ph),.5-q*np.sin(ph)))
    vs=np.array(vs);fs=[(0,1+b,1+(b+1)%S1) for b in range(S1)]
    for a in range(S2-1):
        for b in range(S1):p0=1+a*S1+b;p1=1+a*S1+(b+1)%S1;fs+=[(p0,p0+S1,p1+S1),(p0,p1+S1,p1)]
    fs=np.array(fs);o1=np.ones(len(vs))
    for fl,R in((0,np.eye(3)),(1,A.MX)):eye.add((vs+np.array(c,float))@R.T,fs,(vs/r)@R.T,[('Head',o1)],np.array(uv),flip=fl)
OB.append(eye.make('Eyes',me_))
for o in OB:
    me=o.data;me.calc_loop_triangles();print(o.name,len(me.polygons))
print('TOTAL',sum(len(o.data.polygons) for o in OB),'bones',len(ad.bones))
hs=np.concatenate([np.concatenate(a.v) for a in(body,)]);print('size',hs.min(0).round(2),hs.max(0).round(2))
# ---- actions
from mathutils import Matrix
ar.animation_data_create();ORD=list(A.B)
for nme,(fn,T) in A.CLIPS.items():
    N=max(2,round(T*30));fr=[fn(i*T/N) for i in range(N+1)];act=bpy.data.actions.new(nme);act.use_fake_user=True
    sl=act.slots.new('OBJECT',ar.name);ly=act.layers.new('L');st=ly.strips.new(type='KEYFRAME');cb=st.channelbag(sl,ensure=True)
    for n in ORD:
        Bm=REST[n];qs=[]
        for P in fr:
            q=Matrix((Bm.T@P.R.get(n,np.eye(3))@Bm).tolist()).to_quaternion()
            if qs and q.dot(qs[-1])<0:q.negate()
            qs.append(q)
        qs=np.array(qs)
        data=[('rotation_quaternion',4,qs)]
        if n in('Hips',):data.append(('location',3,np.array([Bm.T@np.asarray(P.t.get(n,np.zeros(3)),float) for P in fr])))
        for path,c,d in data:
            if np.ptp(d,0).max()<1e-6 and nme!='RestPose':d=d[:1]
            for i in range(c):
                fc=cb.fcurves.new(f'pose.bones["{n}"].{path}',index=i,group_name=n);fc.keyframe_points.add(len(d));fc.keyframe_points.foreach_set('co',np.stack([np.arange(len(d)),d[:,i]],1).astype(F).ravel());fc.keyframe_points.foreach_set('interpolation',[1]*len(d));fc.update()
    tr=ar.animation_data.nla_tracks.new();tr.name=nme;s=tr.strips.new(nme,0,act);s.action_slot=sl;tr.mute=False
bpy.ops.object.select_all(action='SELECT')
out=os.getcwd()+'/';f=out+f'{NM}_{"PCVR" if Q=="pc" else "Quest"}'
bpy.ops.export_scene.gltf(filepath=f+'.glb',export_format='GLB',export_tangents=True,export_animation_mode='NLA_TRACKS',export_yup=True,export_force_sampling=True,export_optimize_animation_size=True,export_optimize_animation_keep_anim_armature=True,export_image_format='AUTO',export_def_bones=False,export_all_influences=False)
import struct,json      # swap the re-encoded PNG roughness map back to the JPEG
b=open(f+'.glb','rb').read();n=struct.unpack('<I',b[12:16])[0];J=json.loads(b[20:20+n]);bn=b[28+n:];bl=b'';vs=J['bufferViews']
new={i['bufferView']:open(f'tex_{Q}_orm.jpg','rb').read() for i in J['images'] if i['mimeType']=='image/png' and 'eye' not in i.get('name','')}
for i in J['images']:
    if i['bufferView'] in new:i['mimeType']='image/jpeg'
for i,v in enumerate(vs):
    d=new.get(i,bn[v.get('byteOffset',0):v.get('byteOffset',0)+v['byteLength']]);v['byteOffset']=len(bl);v['byteLength']=len(d);bl+=d+b'\0'*(-len(d)%4)
J['buffers'][0]['byteLength']=len(bl);js=json.dumps(J,separators=(',',':')).encode();js+=b' '*(-len(js)%4)
open(f+'.glb','wb').write(struct.pack('<4sII',b'glTF',2,28+len(js)+len(bl))+struct.pack('<II',len(js),0x4E4F534A)+js+struct.pack('<II',len(bl),0x4E4942)+bl)
print([a['name'] for a in J['animations']])
if len(sys.argv)>2:
    for t in ar.animation_data.nla_tracks:t.mute=True
    a=bpy.data.actions['Idle'];ar.animation_data.action=a;ar.animation_data.action_slot=a.slots[0];sc.frame_end=120
    bpy.ops.wm.save_as_mainfile(filepath=f.replace('_PCVR','')+'.blend',compress=True)
