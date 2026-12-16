import os,sys;HERE=os.path.dirname(os.path.abspath(__file__));sys.path.insert(0,HERE);os.makedirs(HERE+'/out',exist_ok=True);os.chdir(HERE+'/out')
from mesh import *
import xatlas,cv2,time
from scipy.ndimage import distance_transform_edt
def stripes(p,ax,f):  # noise stretched along ax: muscle fibre
    ax=np.asarray(ax,F);ax=ax/np.linalg.norm(ax);q=p+((p@ax)[:,None]*ax)*(.09-1);return noise(q*f)
J=lambda p,c:ln(p-c.astype(F))
def mat(n,p,pl,ny):
    """-> height (m), albedo (linear), roughness, emission"""
    N=len(p);pt=fbm(p*42,2);big=fbm(p*5.5,3);fine=noise(p*115)
    blk=np.stack([.030+.030*big,.021+.018*big,.026+.020*big],1);rough=.36+.22*big+.10*pt
    hC=.0022*(pt-.5)-.0012*sst(.74,.84,noise(p*60))          # chitin: shallow pits
    def band(m,c=(.62,.135,.012),c2=(.30,.035,.008)):
        nonlocal col,rough
        c=np.array(c)*(.55+.75*big[:,None])+np.array(c2)*(1-big[:,None])*.5;m=np.clip(m+(pt-.5)*.35*(m>.02)*(m<.98),0,1)[:,None];col=col*(1-m)+c*m;rough=rough*(1-m[:,0])+(.46+.1*pt)*m[:,0]
    col=blk;h=hC;em=np.zeros(N,F);ax_=np.abs(p[:,0])
    if n in('torso','arm'):
        q=dn(p);z=q[:,2]
        if n=='torso':
            fl=1-pl;fl=fl*sst(2.08,2.30,p[:,2]+.4*(ax_<.6)*(p[:,1]<-.2))
            st=np.where(q[:,2]>3.12,stripes(q*np.array([np.sign(p[0,0]) or 1,1,1]),(.9,.25,.22),75),stripes(q,(.35,.1,1),70))
            side=sst(.25,.5,np.abs(q[:,0]))*sst(3.1,2.9,z)
        else:
            A=E_-S;t=((q-S)@A)/(A@A);fl=(1-pl)*sst(.80,.66,t);st=stripes(q,A,80);side=0
        ab=sst(.30,.22,np.abs(q[:,0]))*sst(3.12,3.02,z)*(n=='torso')
        mus=np.array([.115,.018,.016])*(.40+.5*big[:,None]+.55*st[:,None])+np.array([.085,.032,.020])*ab[:,None]*(.4+.5*big[:,None])
        vein=sst(.035,.0,np.abs(noise(q*7.5+3)-.5))*sst(.45,.6,noise(q*3))
        mus=mus*(1-.35*vein[:,None])
        col=blk*(1-fl[:,None])+mus*fl[:,None];rough=rough*(1-fl)+(.40+.18*st)*fl;h=hC*(1-fl)+fl*(.0075*(st-.5)*(1-.6*ab)+.004*vein+.0012*fine)
        if n=='torso':
            # rim of each back plate glows orange like a tarantula's bands
            xx=np.abs(q[:,0]);m1=sst(.38,.33,xx)*sst(-.08,-.02,q[:,1])*sst(2.30,2.36,z)*sst(3.92,3.86,z);f=((z+.35*xx-.03)/.235)%1.;band(m1*sst(.80,.93,f)*.9)
            r=np.sqrt((ax_/.56)**2+((p[:,1]-.18)/.74)**2);band(sst(.86,.97,r)*sst(1.05,.99,r)*sst(2.02,2.06,p[:,2])*sst(0,.1,p[:,1])*.85)
            for (lx,ly),a in zip(LR0,LYAW):
                d=V(np.sin(np.radians(a)),-np.cos(np.radians(a)),0);c=V(lx,ly+.12,1.95)+d*.16;band(sst(.215,.19,ln((p-c)*V(1,1,.9)))*.0+sst(.06,.02,np.abs(((p-c)@d)-.07))*sst(.28,.25,ln(p-c-d*.05))*.9)
        else:
            band(sst(.24,.17,J(q,E_+V(.0,.03,0)))*.95);band(sst(.17,.12,J(q,W))*.95)
            Ax=S+A*.1;k=((q-S)@(A/np.linalg.norm(A)));band(pl*(t<.5)*sst(.72,.88,((k+.22)/.17)%1.)*.8)
    if n in('arm','thumb'):
        q=dn(p);u=(q-PK)@CR;m=sst(-.22,-.10,u[:,0]);g=sst(.15,.70,u[:,0]+.12*(big-.5));c=np.array([.40,.045,.012])*(.5+.8*big[:,None])*(1-g[:,None])+np.array([.022,.013,.015])*g[:,None]
        th=sst(.075,.02,np.abs(u[:,2]-.02))*sst(.12,.25,u[:,0])*sst(.66,.55,u[:,0])*(np.abs(u[:,1])<.05)
        c=c*(1-th[:,None])+np.array([.62,.46,.27])*th[:,None]
        col=col*(1-m[:,None])+c*m[:,None];rough=rough*(1-m)+(.34-.1*g+.12*pt)*m;h=h*(1-.3*m)+m*.003*sst(.55,.75,noise(q*26))
    if n=='leg':
        P=[V(a,0,b) for a,b in LEG];band(sst(.30,.21,J(p,P[2]+V(.0,0,.02)))*sst(.34,.22,p[:,2]-P[2][2]),c=(.72,.17,.014))
        for a,b,s,w in((1,2,.12,.055),(2,3,.93,.05),(2,3,.27,.03),(3,4,.35,.05)):
            A=P[b]-P[a];t=((p-P[a])@A)/(A@A);near=ln(p-P[a]-np.clip(t,0,1)[:,None]*A)<.26;band(near*sst(w*1.25,w*.75,np.abs(t-s))*.9)
        h=h+.0022*(noise(p*V(30,90,30))-.5)
    if n=='head':
        q=dn(p);d=np.min([ln(q-V(*c))-r for c,r in EYES],0);band(sst(.055,.02,d)*.75)
        band(sst(.16,.22,np.abs(q[:,0]))*sst(4.12,4.06,q[:,2])*sst(-.6,-.75,q[:,1])*.0)
        fr_=((q[:,1]+1.2)/.16)%1.;band(sst(4.27,4.31,q[:,2])*sst(-.90,-.84,q[:,1])*sst(.17,.05,fr_)*.8)
        hn=np.min([horn(q,a,b) for a,b in HORNS],0);e=sst(.03,.0,hn)*sst(4.28,4.45,q[:,2]+.28*np.abs(q[:,0]));col=col*(1-e[:,None])+np.array([.50,.34,.19])*(.5+.6*big[:,None])*e[:,None]
        h=h+.002*(noise(q*V(80,28,80))-.5)
    if n=='cheli':
        q=dn(p);t=sst(4.06,3.74,q[:,2]);band(.95*sst(.25,.75,t+.25*(big-.5))*sst(1.0,.9,t),c=(.70,.11,.02));h=h+.003*(noise(q*V(90,90,18))-.5)
    if n=='fang':
        q=dn(p);t=sst(3.68,3.20,q[:,2]);col=np.array([.06,.016,.014])*(1-t[:,None])+np.array([.62,.36,.10])*t[:,None]**2;rough=.22+.1*pt;em=.55*sst(.72,1.,t);h=.0018*(noise(q*V(80,80,9))-.5)
    if n=='palp':
        q=dn(p);band(sst(.12,.085,J(q,PP[1]))*.95);band(sst(.10,.07,J(q,PP[2]))*.95)
    if n=='abdomen':
        x,y,z=p.T;x=ax_+.05*(big-.5);fur=stripes(p,(0,.9,-.35),60)
        col=np.array([.040,.022,.020])*(.4+.6*big[:,None]+.6*fur[:,None]);rough=.62+.2*fur
        h=.007*(fur-.5)+.0015*fine;tp=sst(2.45,2.75,z-.25*(y-1.9)*0)
        # hourglass on top, chevrons running down to the spinnerets
        s=np.abs(y-1.86);hg=sst(.02,-.02,x-(.045+.62*s*(s<.34)))*sst(.36,.32,s)*tp
        ch=0
        for k in range(4):
            yy=2.42+.17*k;ch=np.maximum(ch,sst(.034,.018,np.abs(y-yy+.55*x))*sst(.30-.05*k,.26-.05*k,x)*sst(2.2,2.4,z))
        si=sst(.05,.02,np.abs(((y+.35*z)/.26)%1.-.5)*.26)*sst(.42,.52,x)*sst(2.75,2.6,z)*sst(2.0,2.2,z)
        band(np.maximum(ch,si*.8)*.95,c=(.60,.14,.012));m=hg[:,None];col=col*(1-m)+np.array([1.,.20,.01])*m;em=hg*(.55+.6*big);rough=rough*(1-hg)+.35*hg
    return h.astype(F),np.clip(col,0,1),np.clip(rough,.18,.95),em
def raster(uv,tri,R):
    I=np.full((R,R),-1,np.int32);B=np.zeros((R,R,3),F);U=uv*R-.5
    for k,t in enumerate(tri):
        a,b,c=U[t];lo=np.maximum(np.floor(np.minimum(np.minimum(a,b),c)).astype(int)-1,0);hi=np.minimum(np.ceil(np.maximum(np.maximum(a,b),c)).astype(int)+2,R)
        xs,ys=np.meshgrid(np.arange(lo[0],hi[0]),np.arange(lo[1],hi[1]));dn_=(b[1]-c[1])*(a[0]-c[0])+(c[0]-b[0])*(a[1]-c[1])
        if abs(dn_)<1e-9:continue
        u=((b[1]-c[1])*(xs-c[0])+(c[0]-b[0])*(ys-c[1]))/dn_;v=((c[1]-a[1])*(xs-c[0])+(a[0]-c[0])*(ys-c[1]))/dn_;w=1-u-v
        L=1/max(np.linalg.norm(a-b),np.linalg.norm(b-c),np.linalg.norm(c-a),1);ins=np.minimum(np.minimum(u,v),w);e=ins>-1.2*L
        s=(slice(lo[1],hi[1]),slice(lo[0],hi[0]));o=e&((I[s]<0)|(ins>=0));i=I[s];i[o]=k;B[s][o]=np.stack([u,v,w],-1)[o]
    return I,B
def run(q,R):
    t0=time.time();P=pickle.load(open('parts.pkl','rb'));names=list(PARTS)
    at=xatlas.Atlas()
    for n in names:
        v,t,nn=P[n][q];at.add_mesh((v*PARTS[n][7]).astype(np.float32),t.astype(np.uint32),nn.astype(np.float32))
    co=xatlas.ChartOptions();co.max_iterations=3;co.max_cost=3.;po=xatlas.PackOptions();po.resolution=R;po.padding=max(3,R//400);po.bilinear=True;po.bruteForce=False
    lo,hi=50.,3000.
    best=None
    for _ in range(9):      # largest texel density that still fits one sheet
        m=(lo+hi)/2;po.texels_per_unit=m
        a2=xatlas.Atlas()
        for n in names:
            v,t,nn=P[n][q];a2.add_mesh((v*PARTS[n][7]).astype(np.float32),t.astype(np.uint32),nn.astype(np.float32))
        a2.generate(co,po)
        if a2.atlas_count==1 and max(a2.width,a2.height)<=R:lo=m;best=a2
        else:hi=m
    print(q,'texels/m',round(lo),'fill',round(best.utilization,2),round(time.time()-t0,1),flush=True)
    out={};im={k:np.zeros((R,R,c),F) for k,c in dict(col=3,nor=3,orm=3,em=1).items()};cov=np.zeros((R,R),bool)
    for i,n in enumerate(names):
        vm,tri,uv=best[i];uv=uv.astype(F)
        if uv.max()>1.001:uv/=R
        uv=uv*np.array([best.width/R,best.height/R],F) if best[i][2].max()<=1.001 else uv
        v,_,nn=P[n][q];v=v[vm];nn=nn[vm];f=PARTS[n][0];tri=tri.astype(int)
        # glTF-style tangents from Blender (UV v flipped: image row 0 = v 0 in glTF)
        me=bpy.data.meshes.new(n);me.from_pydata(v.tolist(),[],tri.tolist());l=me.uv_layers.new(name='UVMap');U=uv.copy();U[:,1]=1-U[:,1]
        l.data.foreach_set('uv',U[tri.ravel()].ravel());me.polygons.foreach_set('use_smooth',[True]*len(tri));me.normals_split_custom_set_from_vertices(nn.tolist());me.calc_tangents()
        T=np.zeros(len(tri)*9,F);me.loops.foreach_get('tangent',T);T=T.reshape(-1,3,3);sg=np.zeros(len(tri)*3,F);me.loops.foreach_get('bitangent_sign',sg);sg=sg.reshape(-1,3)[:,0]
        NL=np.zeros(len(tri)*9,F);me.loops.foreach_get('normal',NL);NL=NL.reshape(-1,3,3)
        I,B=raster(uv,tri,R);ys,xs=np.nonzero(I>=0);k=I[ys,xs];b=B[ys,xs][:,:,None]
        p=(v[tri[k]]*b).sum(1);N=(NL[k]*b).sum(1);N/=ln(N)[:,None];t=(T[k]*b).sum(1);t-=N*(t*N).sum(1)[:,None];t/=ln(t)[:,None]+1e-9;bt=np.cross(N,t)*sg[k][:,None]
        o=p.copy()
        for _ in range(4):p=(p-N*np.clip(ev(f,p),-.02,.02)[:,None]*.9).astype(F)
        far=ln(p-o)>.05;p[far]=o[far]
        d,pl=zip(*[f(p[j:j+300000]) for j in range(0,len(p),300000)]);pl=np.concatenate([np.broadcast_to(a,len(c)) for a,c in zip(pl,d)])
        g=grad(f,p,.0045);bad=(g*N).sum(1)<.15;g[bad]=N[bad]
        H,col,ro,em=mat(n,p,pl,g);e=.0022;K=np.eye(3,dtype=F)*e
        dH=np.stack([(mat(n,(p+K[a]).astype(F),pl,g)[0]-H)/e for a in range(3)],1);dH-=g*(dH*g).sum(1)[:,None];n2=g-dH*1.15;n2/=ln(n2)[:,None]
        ao=np.ones(len(p),F)
        for s,w in((.03,.45),(.08,.4),(.2,.35)):ao-=w*np.clip(1-ev(f,(p+g*s).astype(F))/s,0,1)
        ao=np.clip(ao,.05,1)
        h=.013;tet=np.array([[1,1,1],[-1,-1,1],[-1,1,-1],[1,-1,-1]],F)/1.732;cv=sum(ev(f,(p+c*h).astype(F)) for c in tet)/4/h
        ed=np.clip((cv-.10)*3.2,0,1)*(.4+.8*noise(p*30));dk=np.clip(-cv*4,0,1)
        wear=ed[:,None]*(.75 if n not in('abdomen','fang') else .15);col=col*(1-wear)+(col*2.2+np.array([.085,.045,.025]))*wear
        col=col*(1-.65*dk[:,None])*(.35+.65*ao[:,None]);ro=np.clip(ro-.10*ed+.15*dk,.16,1)
        tn=np.stack([(n2*t).sum(1),(n2*bt).sum(1),(n2*N).sum(1)],1);tn[:,2]=np.maximum(tn[:,2],.08);tn/=ln(tn)[:,None]
        for kk,a in(('col',col),('nor',tn),('orm',np.stack([ao,ro,np.zeros_like(ro)],1)),('em',em[:,None])):im[kk][ys,xs]=a
        cov[ys,xs]=True;out[n]=(v,tri,uv,nn);print(' ',n,len(p),round(time.time()-t0,1),flush=True)
    _,(iy,ix)=distance_transform_edt(~cov,return_indices=True)
    for k in im:im[k]=im[k][iy,ix]
    srgb=lambda c:np.where(c<.0031308,c*12.92,1.055*np.maximum(c,1e-6)**(1/2.4)-.055)
    u8=lambda a:(np.clip(a,0,1)*255+.5).astype(np.uint8)
    J_=[cv2.IMWRITE_JPEG_QUALITY,90]
    cv2.imwrite(f'tex_{q}_color.jpg',u8(srgb(im['col']))[:,:,::-1],J_);cv2.imwrite(f'tex_{q}_normal.jpg',u8(im['nor']*.5+.5)[:,:,::-1],[cv2.IMWRITE_JPEG_QUALITY,92])
    cv2.imwrite(f'tex_{q}_orm.jpg',cv2.resize(u8(im['orm']),(R//2,R//2),interpolation=cv2.INTER_AREA)[:,:,::-1],J_)
    E=np.clip(im['em'],0,1)*np.array([1.,.23,.02]);cv2.imwrite(f'tex_{q}_emit.jpg',cv2.resize(u8(srgb(E)),(R//4,R//4),interpolation=cv2.INTER_AREA)[:,:,::-1],J_)
    pickle.dump(out,open(f'low_{q}.pkl','wb'))
bpy.ops.wm.read_factory_settings(use_empty=True)
for a in sys.argv[1:]:
    q,R=a.split(':');run(q,int(R))
