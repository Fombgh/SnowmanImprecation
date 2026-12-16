import os,sys,pickle,time;HERE=os.path.dirname(os.path.abspath(__file__));sys.path.insert(0,HERE);os.makedirs(HERE+'/out',exist_ok=True);os.chdir(HERE+'/out')
import numpy as np
from skimage.measure import marching_cubes
from sdf import *
import bpy,bmesh
def ev(f,p,n=400000): 
    o=[f(p[i:i+n])[0] for i in range(0,len(p),n)];return np.concatenate(o)
def grad(f,p,h=.004):
    k=np.array([[1,-1,-1],[-1,-1,1],[-1,1,-1],[1,1,1]],F);g=sum(e*ev(f,p+e*h)[:,None] for e in k);return g/(ln(g)[:,None]+1e-9)
def build(n,tg):
    f,lo,hi,vx,half,_,_,_=PARTS[n];t=time.time()
    ax=[np.arange(lo[i],hi[i]+vx,vx,F) for i in range(3)];G=np.stack(np.meshgrid(*ax,indexing='ij'),-1).reshape(-1,3)
    D=ev(f,G).reshape([len(a) for a in ax])
    v,fc,_,_=marching_cubes(D,0,spacing=(vx,)*3);v=v+np.array(lo)
    for b in range(3):
        for s,e in((lo,0),(hi,1)):
            if not(half and b==0 and e==0) and np.any(np.abs(v[:,b]-(s[b] if e==0 else ax[b][-1]))<1e-5):print('  !! clipped',n,'xyz'[b],e)
    me=bpy.data.meshes.new(n);me.from_pydata(v.tolist(),[],fc[:,::-1].tolist());ob=bpy.data.objects.new(n,me);bpy.context.scene.collection.objects.link(ob)
    bm=bmesh.new();bm.from_mesh(me);bmesh.ops.remove_doubles(bm,verts=bm.verts,dist=vx*.15)
    # drop loose floaters
    seen=set();comps=[]
    for s in bm.verts:
        if s in seen:continue
        st=[s];seen.add(s);c=[]
        while st:
            a=st.pop();c.append(a)
            for e in a.link_edges:
                o=e.other_vert(a)
                if o not in seen:seen.add(o);st.append(o)
        comps.append(c)
    comps.sort(key=len);bmesh.ops.delete(bm,geom=[a for c in comps[:-1] if len(c)<.04*len(comps[-1]) for a in c],context='VERTS');bm.to_mesh(me);bm.free()
    n0=len(me.polygons);out={}
    for q,T in tg.items():
        ob.modifiers.clear();m=ob.modifiers.new('d','DECIMATE');m.ratio=T/n0;m.use_collapse_triangulate=True
        e=ob.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh();e.calc_loop_triangles()
        vv=np.array([a.co[:] for a in e.vertices],F);tt=np.array([a.vertices[:] for a in e.loop_triangles])
        if half:
            from collections import Counter
            c=Counter(tuple(sorted(x)) for t_ in tt for x in((t_[0],t_[1]),(t_[1],t_[2]),(t_[2],t_[0])));b=list({i for k,k2 in c.items() if k2==1 for i in k});vv[b,0]=0
        nn=grad(f,vv,.012)
        for _ in range(2): vv2=vv-nn*np.clip(ev(f,vv),-.02,.02)[:,None]*.8; vv=np.where((vv[:,:1]==0)&bool(half),vv2*[0,1,1],vv2).astype(F)
        fn_=np.cross(vv[tt[:,1]]-vv[tt[:,0]],vv[tt[:,2]]-vv[tt[:,0]])
        if (fn_*nn[tt[:,0]]).sum()<0:tt=tt[:,::-1]
        out[q]=(vv,tt,nn)
    print(n,n0,{k:len(o[1]) for k,o in out.items()},round(time.time()-t,1),flush=True);return out
if __name__=='__main__':
    bpy.ops.wm.read_factory_settings(use_empty=True)
    only=sys.argv[1:] ;fn='parts.pkl'
    R={}
    if only:R=pickle.load(open(fn,'rb'))
    for n in PARTS:
        if not only or n in only:R[n]=build(n,{'pc':PARTS[n][5],'quest':PARTS[n][6]})
    pickle.dump(R,open(fn,'wb'))
