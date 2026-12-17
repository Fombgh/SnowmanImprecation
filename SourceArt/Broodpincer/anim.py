import numpy as np
from sdf import *
f8=lambda v:np.asarray(v,float)
def M(*a):return np.diag([-1.,1,1])
MX=np.diag([-1.,1,1])
def Rx(a):return rot(np.degrees(a),0,0).astype(float)
def Ry(a):return rot(0,np.degrees(a),0).astype(float)
def Rz(a):return rot(0,0,np.degrees(a)).astype(float)
def axang(n,a):
    n=f8(n)/np.linalg.norm(n);K=np.array([[0,-n[2],n[1]],[n[2],0,-n[0]],[-n[1],n[0],0]]);return np.eye(3)+np.sin(a)*K+(1-np.cos(a))*K@K
# ---- skeleton: name -> (parent, head, tail)
B={}
def bone(n,p,h,t):B[n]=(p,f8(h),f8(t))
def mir(v):return f8(v)*[-1,1,1]
bone('Root',None,(0,0,0),(0,-.6,0));bone('Hips','Root',(0,.12,1.95),(0,-.28,2.2));bone('Spine','Hips',(0,-.28,2.30),(0,-.32,2.95));bone('Chest','Spine',(0,-.32,2.95),(0,-.42,3.95))
bone('Head','Chest',up((0,-.46,3.92)),up((0,-.95,4.2)));bone('Abdomen','Hips',(0,.92,2.06),(0,2.9,2.45))
bone('EyeCenter','Head',up((0,-1.12,4.12)),up((0,-1.30,4.12)))      # no skin: the jumpscare aims this point at the player's eyes
LEGS=[]
for s,k in((1,'L'),(-1,'R')):
    m=(lambda v:f8(v)) if s>0 else mir
    for n,par,a,b in(('Jaw','Head',CH[0],CH[1]),('Fang','Jaw_'+k,FG[0],FG[3]),('Palp1','Head',PP[0],PP[1]),('Palp2','Palp1_'+k,PP[1],PP[3]),
                     ('UpperArm','Chest',S,E_),('Forearm','UpperArm_'+k,E_,W),('Pincer','Forearm_'+k,W,cl(.8,0,0)),('PincerThumb','Pincer_'+k,PK+CR@V(-.02,0,.075),cl(.76,0,.04))):
        bone(f'{n}_{k}',par,m(up(a)),m(up(b)))
    for i in range(4):
        a=np.radians(LYAW[i]);d=m(f8((np.sin(a),-np.cos(a),0)));o=m(f8((LR0[i][0],LR0[i][1]+.12,1.95)));P=[o+d*u+f8((0,0,w)) for u,w in LEG]
        for j,n in enumerate(('Coxa','Femur','Tibia','Tarsus')):bone(f'{n}{i+1}_{k}','Hips' if j==0 else f"{('Coxa','Femur','Tibia')[j-1]}{i+1}_{k}",P[j],P[j+1])
        LEGS.append((i,k,d,o))
HAND={};ARM={}
for s,k in((1,'L'),(-1,'R')):
    m=(lambda v:f8(v)) if s>0 else mir
    ARM[k]=[m(up(x)) for x in(S,E_,W)]
def frame(d,n):
    d=f8(d)/np.linalg.norm(d);n=f8(n)-d*(f8(n)@d);n=n/np.linalg.norm(n);return np.stack([d,np.cross(n,d),n],1)
class Pose:
    def __init__(s):s.R={};s.t={}
    def rot(s,n,R):s.R[n]=s.R.get(n,np.eye(3))@R
    def G(s,n):
        if n is None:return np.eye(4)
        p,h,_=B[n];L=np.eye(4);R=s.R.get(n,np.eye(3));L[:3,:3]=R;L[:3,3]=h-R@h+s.t.get(n,0);return s.G(p)@L
    def arm(s,k,hand,pole,fwd,upv=(0,0,1),open_=.35):
        """hand, pole, fwd in the chest's rest space, written for the left (+x) side"""
        m=(lambda v:f8(v)) if k=='L' else mir
        A,E,Wr=ARM[k];hand=m(hand);l1=np.linalg.norm(E-A);l2=np.linalg.norm(Wr-E);v=hand-A;D=np.clip(np.linalg.norm(v),.3,(l1+l2)*.995);v=v/np.linalg.norm(v)
        c=(l1*l1+D*D-l2*l2)/(2*l1*D);p=m(pole)-A;p=p-v*(p@v);p/=np.linalg.norm(p);E2=A+v*l1*c+p*l1*np.sqrt(max(0,1-c*c));W2=A+v*D
        n0=np.cross(E-A,Wr-E);n1=np.cross(E2-A,W2-E2);Ru=frame(E2-A,n1)@frame(E-A,n0).T;Rf=frame(W2-E2,n1)@frame(Wr-E,n0).T
        c0=CR if k=='L' else MX@CR@np.diag([1.,-1,1]);Rh=frame(m(fwd),m(upv))@frame(c0[:,0],c0[:,2]).T
        s.R['UpperArm_'+k]=Ru;s.R['Forearm_'+k]=Ru.T@Rf;s.R['Pincer_'+k]=Rf.T@Rh
        ax=c0[:,1]*(1 if k=='L' else -1);s.R['PincerThumb_'+k]=axang(ax,(-open_ if k=='L' else open_))
    def legs(s,foot,lean={},up_={}):
        Gi=np.linalg.inv(s.G('Hips'))
        for i,k,d,o in LEGS:
            f=(Gi@np.append(foot[(i,k)],1))[:3]-o;n=np.cross(d,[0,0,1.]);lat=np.cross([0,0,1.],d)
            phi=np.arctan2(f@lat,f@d);u,w=np.hypot(f[0],f[1]),f[2]
            P=LEG.astype(float);a3=np.arctan2(*(P[4]-P[3])[::-1]);l3=np.linalg.norm(P[4]-P[3]);l1=np.linalg.norm(P[2]-P[1]);l2=np.linalg.norm(P[3]-P[2])
            L=lean.get((i,k),0);want=a3+L+np.clip((u-2.86)*.35,-.5,.6)
            for _ in range(40):
                an=np.array([u,w])-l3*np.array([np.cos(want),np.sin(want)]);v=an-P[1];D=np.linalg.norm(v)
                if D<(l1+l2)*.985:break
                want+=.05 if np.arctan2(w,u)>want else -.05
            D=np.clip(D,abs(l1-l2)+.05,(l1+l2)*.995);b=np.arctan2(v[1],v[0]);c=np.arccos(np.clip((l1*l1+D*D-l2*l2)/(2*l1*D),-1,1));t1=b+c
            kn=P[1]+l1*np.array([np.cos(t1),np.sin(t1)]);an2=P[1]+D*np.array([np.cos(b),np.sin(b)]);t2=np.arctan2(*(an2-kn)[::-1]);t3=np.arctan2(*(np.array([u,w])-an2)[::-1])
            r1=np.arctan2(*(P[2]-P[1])[::-1]);r2=np.arctan2(*(P[3]-P[2])[::-1]);w_=lambda a:(a+np.pi)%(2*np.pi)-np.pi
            a1,a2,a3_=w_(t1-r1),w_(t2-r2),w_(t3-a3);q=f'{i+1}_{k}'
            if (i,k) in up_:
                a_,yw,u1,u2,u3=up_[(i,k)];sd=1 if k=='L' else -1;phi=phi*(1-a_)+sd*yw*a_;a1=a1*(1-a_)+w_(u1-r1)*a_;a2=a2*(1-a_)+w_(u2-r2)*a_;a3_=a3_*(1-a_)+w_(u3-a3)*a_
            s.R['Coxa'+q]=Rz(phi);s.R['Femur'+q]=axang(n,a1);s.R['Tibia'+q]=axang(n,a2-a1);s.R['Tarsus'+q]=axang(n,a3_-a2)
REST={(i,k):o+d*2.86+f8((0,0,-1.95)) for i,k,d,o in LEGS}
sm=lambda a,b,x:float(sst(a,b,x))
def key(t,ks):
    """smooth interpolation through (time, value) keys"""
    for (a,x),(b,y) in zip(ks,ks[1:]):
        if t<=b:
            u=np.clip((t-a)/(b-a),0,1);u=u*u*(3-2*u);return f8(x)*(1-u)+f8(y)*u
    return f8(ks[-1][1])
PI2=2*np.pi
HANDS=dict(L=((1.75,-1.95,3.05),(2.6,.5,2.7),(-.28,-.9,-.10)),R=((1.70,-1.75,3.25),(2.6,.5,2.9),(-.22,-.95,-.05)))
def arms(P,dl=(0,0,0),dr=(0,0,0),ol=.35,or_=.35):
    for k,d,o in(('L',dl,ol),('R',dr,or_)):
        h,p,f=HANDS[k];P.arm(k,f8(h)+d,p,f,open_=o)
def face(P,t,per,jaw=0.,n=1):
    for k,s in(('L',1),('R',-1)):
        w=np.sin(PI2*t/per*3*n+s*.8);P.rot('Palp1_'+k,Rx(.10*w+jaw*.5)@Rz(s*(.08*np.sin(PI2*t/per*2*n)+jaw*.3)));P.rot('Palp2_'+k,Rx(.16*np.sin(PI2*t/per*4*n+s)))
        P.rot('Jaw_'+k,Rz(s*jaw*.38)@Rx(-jaw*.55+.03*np.sin(PI2*t/per*n+s)));P.rot('Fang_'+k,Rx(-jaw*.95+.05*np.sin(PI2*t/per*2*n)))
def feet(d=None):
    f={k:v.copy() for k,v in REST.items()}
    return f
def snap(t,ts,o=.45):  # pincer clicks
    v=o
    for a in ts:v=min(v,o*(1-np.exp(-((t-a)/.05)**2)*1.15) if t<a else o*(1-np.exp(-((t-a)/.14)**2)*1.15))
    return v
def idle(t):
    T=4.;P=Pose();b=np.sin(PI2*t/T);c=np.cos(PI2*t/T);P.t['Hips']=f8((.05*c,.03*b,.045*b-.03));P.R['Hips']=Rx(.018*b)@Ry(.015*c)
    P.R['Spine']=Rx(.02*b);P.R['Chest']=Rx(-.035*b+.03)@Rz(.04*c);tw=key(t,[(0,0),(1.0,0),(1.12,.28),(1.9,.28),(2.02,-.22),(2.9,-.22),(3.02,0),(4,0)])
    P.R['Head']=Rx(.05*c+.05)@Rz(tw)@Ry(tw*.35);P.R['Abdomen']=Rx(.06*np.sin(PI2*t/T-.8))
    arms(P,(.03*c,.05*b,.07*b),(.03*b,.04*c,.08*c),snap(t,(.7,.95)),snap(t,(2.4,2.65)));face(P,t,T)
    f=feet();l=sm(2.5,2.65,t)*sm(3.3,3.1,t)*(.6+.4*np.cos((t-2.65)*22));f[(0,'R')]+=f8((0,-.15*sm(2.5,2.65,t)*sm(3.35,3.1,t),.28*l));P.legs(f);return P
def gait(t,T,stride,lift,duty,low,bob,sway,lean=.0):
    P=Pose();ph=t/T;P.t['Hips']=f8((sway*np.sin(PI2*ph),0,low+bob*np.cos(2*PI2*ph)));P.R['Hips']=Rx(lean)@Rz(.04*np.sin(PI2*ph))@Ry(sway*.35*np.cos(PI2*ph))
    P.R['Spine']=Rz(-.05*np.sin(PI2*ph))@Rx(lean*.8);P.R['Chest']=Rz(-.05*np.sin(PI2*ph))@Rx(.03*np.cos(2*PI2*ph));P.R['Head']=Rx(-lean*1.5-.03*np.cos(2*PI2*ph))@Rz(.06*np.sin(PI2*ph));P.R['Abdomen']=Rx(-lean+.05*np.cos(2*PI2*ph+.7))@Rz(.08*np.sin(PI2*ph-.6))
    f=feet()
    for i,k in f:
        g=(i+(k=='L'))%2;q=(ph+.5*g+.045*i)%1.;y=(q/duty-.5) if q<duty else .5-sm(duty,1,q);z=0 if q<duty else np.sin(np.pi*(q-duty)/(1-duty))**.8*lift
        f[(i,k)]+=f8((0,y*stride,z))
    P.legs(f);return P,ph
def walk(t):
    P,ph=gait(t,1.5,1.45,.50,.60,-.05,.035,.06);s,c=np.sin(PI2*ph),np.cos(PI2*ph);arms(P,(0,.12*s,.06*c),(0,-.12*s,-.06*c),.35+.12*c,.35-.12*c);face(P,t,1.5);return P
def skitter(t):
    P,ph=gait(t,.6,1.9,.42,.5,-.32,.04,.05,.10);s,c=np.sin(PI2*ph),np.cos(PI2*ph);arms(P,(-.15,-.35+.07*s,-.05+.05*c),(-.15,-.45-.07*s,-.05-.05*c),.75,.75);face(P,t,.6,.35);return P
def strike(t):
    P=Pose();wind=key(t,[(0,0),(.35,1),(.50,-1.1),(.72,-1.),(1.0,.8),(1.14,-1.2),(1.36,-1.1),(1.9,0)]);side=key(t,[(0,0),(.35,1),(.72,1),(1.0,-1),(1.36,-1),(1.9,0)])
    P.t['Hips']=f8((0,.22*wind,-.10-.05*abs(wind)));P.R['Hips']=Rx(-.05*wind);P.R['Spine']=Rz(.16*side*wind)@Rx(-.16*wind);P.R['Chest']=Rz(.22*side*wind)@Rx(-.14*wind);P.R['Head']=Rx(.15*wind)@Rz(-.25*side*wind);P.R['Abdomen']=Rx(.12*wind)
    O=f8((0,0,0))
    L=key(t,[(0,O),(.35,(.25,1.0,.75)),(.50,(-1.15,-1.15,-.10)),(.72,(-1.1,-1.05,-.1)),(1.0,(.1,.3,.2)),(1.36,(.1,.3,.2)),(1.9,O)]);R_=key(t,[(0,O),(.5,(.1,.3,.15)),(.72,(.1,.35,.2)),(1.0,(.25,.85,.65)),(1.14,(-1.1,-1.25,-.30)),(1.36,(-1.05,-1.15,-.3)),(1.9,O)])
    ol=key(t,[(0,.35),(.3,1.05),(.48,1.05),(.54,-.08),(.75,-.08),(1.,.35),(1.9,.35)]);o2=key(t,[(0,.35),(.7,.5),(1.0,1.05),(1.12,1.05),(1.18,-.08),(1.4,-.08),(1.7,.35),(1.9,.35)])
    arms(P,L,R_,float(ol),float(o2));face(P,t,1.9,float(key(t,[(0,0),(.35,.7),(1.36,.6),(1.9,0)])));P.legs(feet());return P
def rear(t):
    P=Pose();u=float(key(t,[(0,0),(.2,-.18),(.75,1.04),(.9,1),(2.05,1),(2.2,1.07),(2.42,-.20),(2.6,-.12),(3.1,0)]));hold=sm(.8,1.,t)*sm(2.1,2.,t);sh=hold*np.sin(t*46)*.012
    P.t['Hips']=f8((0,.50*max(u,0),.55*max(u,0)+.75*min(u,0)));P.R['Hips']=Rx(-.48*u+sh);P.R['Spine']=Rx(-.10*u+sh);P.R['Chest']=Rx(-.06*u);P.R['Head']=Rx(.38*u+sh*2)@Rz(hold*.14*np.sin(t*7));P.R['Abdomen']=Rx(.30*u)
    w=sm(.15,.9,u);arms(P,(.75*w,.55*w-.15*min(u,0),1.35*w+hold*.08*np.sin(t*9)),(.75*w,.45*w,1.25*w+hold*.08*np.sin(t*9+1)),.35+.75*w*(.7+.3*np.sin(t*18)),.35+.75*w*(.7+.3*np.sin(t*18+2)));face(P,t,3.1,max(0,u))
    f=feet();ln_={};
    for s,k in((1,'L'),(-1,'R')):
        a=sm(.05,.8,u);w1=hold*.07*np.sin(t*8+s);w2=hold*.06*np.sin(t*8+s+1.5)
        ln_[(0,k)]=(a,.16,1.28+w1,.62+w1*1.5,.22+w1*2);ln_[(1,k)]=(a*.97,-.10,1.02+w2,.02+w2*1.5,-.38+w2*2)
    P.legs(f,{},ln_);return P
def pounce(t):
    P=Pose();air=np.clip((t-.62)/.62,0,1);z=4*air*(1-air)*1.55;cr=float(key(t,[(0,0),(.45,1),(.64,-.35),(1.18,-.3),(1.34,1.1),(1.6,.5),(2.1,0)]));A=sm(.62,.75,t)*sm(1.24,1.08,t);pt=float(key(t,[(0,0),(.45,.08),(.66,-.30),(.95,0),(1.2,.26),(1.36,.10),(2.1,0)]))
    P.t['Hips']=f8((0,.25*max(cr,0)*(t<.64)-.0,-.62*cr+z));P.R['Hips']=Rx(pt);P.R['Spine']=Rx(.12*cr);P.R['Chest']=Rx(.08*cr);P.R['Head']=Rx(-.22*cr-pt*.6);P.R['Abdomen']=Rx(-.25*pt-.2*cr)
    arms(P,f8((.45,.55,.95))*A+f8((.1,-.1,-.1))*max(cr,0),f8((.45,.5,.95))*A+f8((.1,-.1,-.1))*max(cr,0),.35+.7*A,.35+.7*A);face(P,t,2.1,.85*max(A,cr*.4))
    f=feet();ln_={}
    for i,k in f:
        s=1 if k=='L' else -1;o=f8((0,[-.75,-.35,.35,.75][i]*A,z*1.0+A*[.95,.45,.25,.35][i]));f[(i,k)]+=o-f8((f[(i,k)][0]*.10*A,0,0))+f8((s*.14*max(cr,0),0,0));ln_[(i,k)]=.30*A
    P.legs(f,ln_);return P
def spit(t):
    u=float(key(t,[(0,0),(.55,1),(.70,-1),(1.25,-.85),(2.0,0)]));P=Pose();P.t['Hips']=f8((0,.22*u,-.1*abs(u)));P.R['Hips']=Rx(-.07*u);P.R['Spine']=Rx(-.16*u);P.R['Chest']=Rx(-.15*u);P.R['Head']=Rx(-.30*u+.06*np.sin(t*50)*(.7<t<1.25));P.R['Abdomen']=Rx(.22*u+.1*np.sin(t*30)*(.55<t<1.25))
    w=max(u,0);v=max(-u,0);arms(P,(.25*w+.35*v,.4*w+.55*v,.35*w+.1*v),(.25*w+.35*v,.4*w+.5*v,.3*w+.1*v),.35+.5*abs(u),.35+.5*abs(u));face(P,t,2.,float(key(t,[(0,0),(.5,.25),(.68,1.15),(1.25,1.1),(1.7,0),(2,0)])));P.legs(feet());return P
def scare(t):
    """Jumpscare: the head stays where it starts (the game flies the whole model at the camera), everything round it explodes open"""
    P=Pose();u=sm(.03,.20,t);sh=u*(1-.45*sm(1.0,1.4,t));f_=t*30;bite=max(0,np.sin(t*21))*sh
    P.t['Hips']=f8((0,-.10,-.22));P.R['Hips']=Rx(.06);P.R['Spine']=Rx(.16);P.R['Chest']=Rx(.14)@Ry(.03*np.sin(f_*1.1)*sh)
    P.R['Head']=Rx(-.06+.10*np.sin(f_*1.3)*sh)@Ry(.10*u+.24*np.sin(f_*2.1)*sh)@Rz(.13*np.sin(f_*1.7+1)*sh);P.R['Abdomen']=Rx(-.35*u)
    for k,s_,q in(('L',1,0.),('R',-1,1.1)):
        w=sh*np.array([np.sin(f_*.9+q),np.sin(f_*1.2+q),np.sin(f_*1.05+q)])*(.12,.10,.12)
        hand=f8((.95,-1.25,3.35))*(1-u)+f8((1.06,-.80,3.78))*u+w
        P.arm(k,hand,(3.2,.6,4.6),f8((-.25,-.95,.0))*(1-u)+f8((-.34,-.38,.86))*u,f8((0,0,1.))*(1-u)+f8((-1.,.1,-.2))*u,open_=.1+1.0*u*(.62+.38*np.sin(t*26+q*2)))
        P.rot('Jaw_'+k,Rz(s_*(.04+.20*u))@Rx(-.10-.32*u+.25*bite));P.rot('Fang_'+k,Rx(-.10-.85*u+.95*bite))
        P.rot('Palp1_'+k,Rx(-.35*u+.22*np.sin(f_*1.4+q)*sh)@Rz(s_*.75*u));P.rot('Palp2_'+k,Rx(-.5*u+.3*np.sin(f_*1.9+q)*sh))
    L={}
    for k,q in(('L',0.),('R',1.3)):
        a=u;w1=.07*np.sin(t*24+q)*sh;L[(0,k)]=(a,.10,1.42+w1,1.22+w1*1.5,.95+w1*2);L[(1,k)]=(a*.95,.05,1.22+w1,.85+w1*1.5,.50+w1*2)
    P.legs(feet(),{},L);return P
def restp(t):return Pose()
CLIPS=dict(Idle=(idle,4.),Walk=(walk,1.5),Skitter=(skitter,.6),PincerStrike=(strike,1.9),RearUp=(rear,3.1),Pounce=(pounce,2.1),WebSpit=(spit,2.0),Jumpscare=(scare,1.4),RestPose=(restp,.1))
