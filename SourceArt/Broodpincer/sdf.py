"""Sculpt: every body part is a signed-distance field in Blender space (x = its side, -y = front, z = up), metres."""
import numpy as np
F=np.float32
def V(*a): return np.array(a,F)
def ln(v): return np.sqrt((v*v).sum(-1))
def smin(a,b,k):
    h=np.clip(.5+.5*(b-a)/k,0,1); return b*(1-h)+a*h-k*h*(1-h)
def smax(a,b,k): return -smin(-a,-b,k)
def sst(a,b,x):
    t=np.clip((x-a)/(b-a),0,1); return t*t*(3-2*t)
def rc(p,a,b,ra,rb,flat=None):
    """round cone; flat=(axis,scale) squashes the cross-section along an axis"""
    a=V(*a);b=V(*b);d=b-a;t=np.clip(((p-a)@d)/(d@d),0,1);q=p-a-t[:,None]*d
    if flat is not None:
        ax=V(*flat[0]);ax=ax/np.linalg.norm(ax);s=flat[1];q=q+(q@ax)[:,None]*ax*(1/s-1)
        return (ln(q)-(ra+(rb-ra)*t))*min(1,s)
    return ln(q)-(ra+(rb-ra)*t)
def rot(rx=0,ry=0,rz=0):
    rx,ry,rz=np.radians([rx,ry,rz]);cx,sx,cy,sy,cz,sz=np.cos(rx),np.sin(rx),np.cos(ry),np.sin(ry),np.cos(rz),np.sin(rz)
    return (np.array([[cz,-sz,0],[sz,cz,0],[0,0,1]])@np.array([[cy,0,sy],[0,1,0],[-sy,0,cy]])@np.array([[1,0,0],[0,cx,-sx],[0,sx,cx]])).astype(F)
def el(p,c,r,R=None):
    q=p-V(*c)
    if R is not None:q=q@R
    r=V(*r);k0=ln(q/r);k1=ln(q/(r*r))+1e-6;return k0*(k0-1)/k1
def horn(p,pts,rs,k=.02):
    d=None
    for i in range(len(pts)-1):
        e=rc(p,pts[i],pts[i+1],rs[i],rs[i+1]);d=e if d is None else smin(d,e,k)
    return d
# ---- noise
def hsh(i):
    i=i.astype(np.int64);h=(i[...,0]*374761393+i[...,1]*668265263+i[...,2]*2147483647+1013904223)&0xffffffff
    h=((h^(h>>13))*1274126177)&0xffffffff;return ((h^(h>>16))&0xffff).astype(F)/65535
def noise(p):
    i=np.floor(p);f=p-i;f=f*f*(3-2*f);r=0
    for c in range(8):
        o=np.array([c&1,c>>1&1,c>>2&1]);w=np.prod(np.where(o,f,1-f),-1);r=r+w*hsh(i+o)
    return r
def fbm(p,n=3):
    a=.5;r=0;s=0
    for _ in range(n): r=r+a*noise(p);s+=a;p=p*2.03+7.1;a*=.5
    return r/s
# ---- layout shared with the rig
HUB=V(0,.12,1.95)
S,E_,W=V(.93,-.28,3.62),V(1.86,.02,2.92),V(2.0,-1.42,2.72)      # shoulder, elbow, wrist
PD=V(-.10,-.93,-.30);PD=PD/np.linalg.norm(PD)                      # pincer direction
PK=W+PD*.26                                                       # pincer hinge
LEG=np.array([[0,0],[.34,.07],[1.50,1.20],[2.46,-.92],[2.86,-1.95]],F) # hip, trochanter, knee, ankle, tip  (outwards, up)
LYAW=[28,66,107,148];LR0=[(.36,-.44),(.47,-.16),(.47,.16),(.36,.46)]
UC=V(0,-.30,2.15);US=1.22
def up(q): return UC+(np.asarray(q,F)-UC)*US      # design space -> world, for everything above the waist
def dn(p): return UC+(p-UC)/F(US)
def upper(f):
    def g(p):
        d,m=f(dn(p));return d*US,m
    return g
# ---- parts (x>=0 half for mirrored ones). each returns distance, plate mask 0..1
def torso(p):
    p=p.copy();p[:,0]=np.abs(p[:,0]);x,y,z=p.T
    hub=el(p,(0,.14,1.97),(.60,.80,.34));hub=smin(hub,el(p,(0,-.28,2.06),(.46,.44,.36)),.15)
    for (lx,ly),a in zip(LR0,LYAW):      # leg sockets
        d=V(np.sin(np.radians(a)),-np.cos(np.radians(a)),0);c=V(lx,ly+.12,1.95)
        hub=smin(hub,rc(p,c-d*.1,c+d*.10,.20,.215),.05)
    hub=smin(hub,rc(p,(0,.75,2.02),(0,1.05,2.1),.2,.15),.12)
    # trunk (bigger than the hips: design space)
    W0=p;p=dn(p);x,y,z=p.T
    b=rc(p,(0,-.30,2.15),(0,-.36,2.72),.37,.33,((0,1,0),.80))
    b=smin(b,el(p,(0,-.30,3.22),(.60,.40,.56)),.22)
    b=smin(b,el(p,(.36,-.14,3.20),(.34,.28,.52),rot(0,16,0)),.10)          # lats
    b=smin(b,rc(p,(.0,-.22,3.86),(.80,-.24,3.70),.27,.235),.14)              # traps and shoulder girdle
    b=smin(b,rc(p,(0,-.32,3.72),(0,-.62,3.98),.30,.25),.16)               # neck
    pec=smin(el(p,(.275,-.565,3.42),(.315,.175,.245),rot(6,-12,-12)),rc(p,(.42,-.50,3.52),(.80,-.33,3.62),.135,.11),.10)
    b=smin(b,pec,.022)
    b=smin(b,rc(p,(.06,-.52,3.69),(.78,-.32,3.80),.048,.06),.03)               # collarbone
    for i,zz in enumerate((3.10,2.90,2.70,2.50)):                          # abs
        w=(.150,.152,.142,.122)[i];b=smin(b,el(p,(w-.008,-.600+.012*i,zz),(w,.105,.102),rot(0,-6,-8)),.020)
    for i in range(4):                                                    # serratus fingers
        zz=3.07-.135*i;b=smin(b,rc(p,(.50-.035*i,-.32,zz+.07),(.30-.005*i,-.55,zz-.05),.07,.050),.022)
    b=smin(b,rc(p,(.33,-.33,2.72),(.21,-.50,2.28),.115,.085),.03)             # obliques
    b=smin(b,el(p,(.17,.04,3.50),(.17,.14,.33),rot(0,10,0)),.04)              # back muscle
    b=smin(b,el(p,(.46,-.02,3.50),(.24,.15,.24),rot(0,0,15)),.04)
    b=smin(b,rc(p,(.10,-.02,3.1),(.09,-.03,2.35),.12,.09),.04)
    # chitin shingles down the spine, wrapped round the ribs, and a shield over the hips
    m1=sst(.40,.34,x)*sst(-.10,-.04,y)*sst(2.28,2.34,z)*sst(3.93,3.88,z)
    fr=((z+.35*x-.03)/.235)%1.;off1=.018+.055*fr
    w2=.50-.16*np.clip((z-2.2)/1.2,0,1);m2=sst(.30,.36,y+x*.95+.0)*sst(.05,.12,x)*sst(2.62,2.68,z)*sst(3.34,3.28,z)*sst(-.46,-.40,y)
    off2=.010+.040*(((z+.45*x+.25*y)/.175)%1.)
    o=np.maximum(m1*off1,m2*off2);pl=np.maximum(m1,m2);b=(b-o)*US
    x,y,z=W0.T;r=np.sqrt((x/.56)**2+((y-.18)/.74)**2);m3=sst(1.03,.97,r)*sst(1.98,2.03,z)*sst(-.02,.06,y)
    hub=hub-m3*(.035+.018*np.cos(np.arctan2(x,y-.1)*8)*sst(.1,.5,r))
    d=smin(b,hub,.10);return d,np.maximum(pl*sst(2.1,2.3,z),np.maximum(m3,.0))
def head(p):
    p=p.copy();p[:,0]=np.abs(p[:,0]);x,y,z=p.T
    d=el(p,(0,-.74,4.16),(.36,.44,.27),rot(10,0,0))
    d=smin(d,el(p,(0,-.92,4.18),(.27,.28,.20),rot(16,0,0)),.06)
    d=smin(d,rc(p,(0,-.62,4.02),(0,-.50,3.88),.24,.22),.08)
    d=smin(d,rc(p,(.15,-.86,4.00),(.22,-.70,3.96),.13,.12),.06)            # jaw root
    d=smin(d,rc(p,(.05,-1.10,4.335),(.30,-.98,4.30),.050,.040),.025)           # brow
    d=smin(d,rc(p,(.30,-.98,4.30),(.40,-.62,4.26),.040,.030),.03)
    for c,r in EYES: d=smax(d,-(ln(p-V(*c))-r*1.12),.018)              # sockets
    for c,r in EYES: d=smin(d,np.abs(ln(p-V(*c))-r*1.13)-.010+np.maximum(0,((p-V(*c))@V(*EYEN(c))-r*.35)),.014)
    g=sst(-.35,-.55,0*y)
    o=.022*(1-np.abs(np.clip((x-.03)/.05,0,1)*2-1))*0
    fr=((y+.55*x*x/.1*.1+1.2)/.16)%1.;m=sst(4.24,4.29,z)*sst(-.92,-.86,y);d=d-m*(.006+.032*(1-fr))
    h=None
    for pts,rs in HORNS:
        e=horn(p,pts,rs);h=e if h is None else np.minimum(h,e)
    pl=np.maximum(m,sst(.01,-.01,h-d));return smin(d,h,.03),np.maximum(pl,.55*sst(4.05,4.15,z))
EYES=[((.108,-1.130,4.215),.088),((.262,-1.030,4.215),.062),((.072,-1.085,4.372),.040),((.185,-1.02,4.365),.046),]
def EYEN(c):
    v=np.array(c,float)-np.array([0,-.72,4.12]);return v/np.linalg.norm(v)
HORNS=[([(.20,-.60,4.34),(.33,-.40,4.52),(.40,-.12,4.60)],[.065,.042,.011]),([(.32,-.60,4.20),(.50,-.42,4.28),(.60,-.18,4.26)],[.058,.036,.011]),
       ([(.0,-.52,4.40),(.0,-.32,4.52),(.0,-.12,4.55)],[.055,.035,.011])]
# mandible (chelicera) and its fang, and the feeler (pedipalp)
CH=[V(.125,-1.00,4.02),V(.150,-1.185,3.72)];FG=[V(.152,-1.20,3.70),V(.205,-1.30,3.53),V(.175,-1.28,3.34),V(.085,-1.16,3.18)]
def cheli(p):
    d=rc(p,CH[0],CH[1],.118,.098);d=smin(d,el(p,(.15,-1.13,3.86),(.115,.115,.17),rot(28,0,0)),.04)
    for i in range(3):
        a=V(.085+.03*i,-1.245+.01*i,3.66);d=smin(d,rc(p,a,a+V(-.01,-.015,-.075),.022,.011),.012)
    return d,np.ones(len(p),F)
def fang(p): return horn(p,FG,[.066,.058,.038,.011],.03),np.ones(len(p),F)
PP=[V(.27,-.90,3.96),V(.44,-1.16,4.02),V(.46,-1.42,3.80),V(.38,-1.50,3.50)]
def palp(p):
    d=rc(p,PP[0],PP[1],.070,.058);d=smin(d,rc(p,PP[1],PP[2],.060,.048),.012);d=smin(d,rc(p,PP[2],PP[3],.056,.012),.012)
    return d,np.ones(len(p),F)*.7
def abdomen(p):
    p=p.copy();p[:,0]=np.abs(p[:,0]);x,y,z=p.T
    d=el(p,(0,1.98,2.46),(.74,1.02,.68),rot(-14,0,0));d=smin(d,rc(p,(0,1.02,2.08),(0,1.4,2.25),.13,.34),.16)
    d=smin(d,rc(p,(0,2.75,2.42),(0,3.02,2.34),.22,.10),.12)
    d=smin(d,rc(p,(.07,2.95,2.34),(.085,3.16,2.30),.05,.028),.02);d=smin(d,rc(p,(.06,2.96,2.26),(.075,3.10,2.17),.04,.02),.02)
    t=((y-.28*z)+.5);g=np.cos(t*2*np.pi/.30);d=d-.016*g*sst(2.3,2.6,z)-.0
    for yy in (1.5,1.85,2.2,2.5): d=smin(d,np.maximum(0,ln((p-V(.24-.03*(yy-1.5),yy,3.10-.3*(yy-1.85)**2))*V(1,1,.35))-.055)*.9+.02,.05)*1.
    return d,np.zeros(len(p),F)
def fr(a,b,up):
    d=b-a;L=np.linalg.norm(d);d=d/L;s=np.cross(d,up);s/=np.linalg.norm(s);u=np.cross(s,d);return np.stack([d,s,u],1).astype(F),L
def seg(p,a,b,ra,rb,bul=0.,at=.35,up=V(0,0,1),ridge=.10,n=3,flat=1.,plate=True):
    """one arthropod segment: swelling tube with lengthwise keels and a raised plate edge at the far end"""
    R,L=fr(a,b,up);q=(p-a)@R;t=q[:,0]/L;tc=np.clip(t,0,1);th=np.arctan2(q[:,1],q[:,2])
    r=ra+(rb-ra)*tc+bul*np.exp(-((tc-at)/.22)**2);r=r*(1+ridge*(np.abs(np.cos(th*n/2))**3-.35)*sst(0,.1,tc)*sst(1,.9,tc))
    if plate: r=r*(1+.16*sst(.80,.93,tc)*sst(1.0,.985,tc)+.10*sst(.10,.04,tc)*sst(0,.01,tc))
    dx=np.maximum(np.maximum(-q[:,0],q[:,0]-L),0)
    return np.sqrt(dx*dx+q[:,1]**2+(q[:,2]/flat)**2)-r,th,tc
def leg(p):      # canonical leg: x outwards, y sideways, z up
    P=[V(a,0,b) for a,b in LEG];U=V(0,0,1)
    d,_,_=seg(p,P[0],P[1],.185,.20,.02,ridge=.05)
    f,th,t=seg(p,P[1],P[2],.165,.14,.095,.42,V(-.7,0,.7),.22,4)
    sh=((t-.04)/.235)%1.;f=f-.034*sh*sst(1.9,1.3,np.abs(th))*sst(.02,.06,t)*sst(.97,.93,t);d=smin(d,f,.02)
    for s_,k in ((.275,.11),(.51,.15),(.745,.13)):
        c=P[1]+(P[2]-P[1])*s_+V(-.7,0,.7)*.22;d=smin(d,rc(p,c-V(-.05,0,.05),c+V(-.5,0,1.)*k,.050,.011),.025)
    kn=el(p,P[2]+V(.02,0,.02),(.185,.165,.17));d=smin(d,kn,.015)
    d=smin(d,horn(p,[P[2]+V(-.02,0,.10),P[2]+V(.02,0,.30),P[2]+V(.12,0,.43)],[.075,.045,.011]),.03)    # knee spike
    b,th2,t2=seg(p,P[2],P[3],.135,.088,.05,.25,V(1,0,.4),.24,4)
    b=b-.022*(((t2-.05)/.30)%1.)*sst(1.7,1.2,np.abs(th2))*sst(.02,.06,t2)*sst(.97,.93,t2);d=smin(d,b,.02)
    d=smin(d,ln(p-P[3])-.098,.015);ta,_,_=seg(p,P[3],P[4]+V(-.03,0,.10),.074,.032,.018,.2,V(1,0,.4),.10,3);d=smin(d,ta,.015)
    d=smin(d,horn(p,[P[4]+V(-.04,0,.16),P[4]+V(-.01,0,.07),P[4]],[.040,.028,.011]),.01)
    for s,k in ((.30,.13),(.50,.11),(.70,.09)):       # thorns inside the shin
        c=P[2]+(P[3]-P[2])*s;d=smin(d,rc(p,c+V(-.06,0,-.03),c+V(-.06-k*1.6,0,-.03-k*1.1),.034,.011),.02)
    return d,np.ones(len(p),F)
def arm(p):
    U=V(0,0,1);R,L=fr(S,E_,U);x,y,z=p.T
    # boulder of a shoulder, then a long thin arm
    RR=np.stack([R[:,0],R[:,1],R[:,2]],1);A=R[:,0];B=R[:,1]
    d=el(p,S+A*.10+V(.0,0,-.02),(.33,.225,.235),RR)
    d=smin(d,el(p,S+A*.12-B*.0+V(-.02,-.145,-.03),(.32,.115,.185),RR),.016);d=smin(d,el(p,S+A*.12+V(-.02,.145,-.03),(.32,.115,.185),RR),.016)
    k=np.minimum(((p-S)@R)[:,0],9.)
    th=np.arctan2(((p-S)@R)[:,1],((p-S)@R)[:,2]);lay=((k+.22)/.17)%1.
    capd=el(p,S+A*.02+V(.0,0,.035),(.335,.285,.27),RR)-.030*lay;cap=smax(smax(capd,-((p-S)@V(.12,0,.99)-.03),.012),k-.29+.05*np.cos(th*3),.012)
    for q,l in ((.02,.20),(.18,.15)):
        c=S+A*q+V(0,0,.285-.06*q);cap=smin(cap,rc(p,c-V(0,0,.05),c+V(.05,.06,l),.052,.009),.03)
    u,_,_=seg(p,S+R[:,0]*.16,E_,.105,.088,0,ridge=.05);d=smin(d,u,.07)
    d=smin(d,el(p,S+R[:,0]*.52+R[:,2]*-.055,(.27,.085,.095),RR),.03)   # biceps, triceps
    d=smin(d,el(p,S+R[:,0]*.55+R[:,2]*.065,(.30,.08,.085),RR),.03)
    el_=el(p,E_,(.135,.145,.14));d=smin(d,el_,.015)
    d=smin(d,horn(p,[E_+V(.03,.06,.02),E_+V(.10,.26,.06),E_+V(.12,.46,.02)],[.075,.045,.011]),.03)
    f,tf,t=seg(p,E_,W,.100,.076,.05,.24,U,.22,4);f=f-.020*(((t-.05)/.22)%1.)*sst(1.8,1.2,np.abs(tf))*sst(.02,.06,t)*sst(.97,.93,t);d=smin(d,f,.02)
    for s in (.35,.52,.69):
        c=E_+(W-E_)*s;d=smin(d,rc(p,c+V(.05,0,.0),c+V(.17,.09,-.02),.03,.011),.02)
    d=smin(d,ln(p-W)-.105,.015)
    o=np.minimum(d,cap);palm,sp=claw_fixed(p);return np.minimum(o,palm),np.where(k>.60,1.,sst(.012,-.012,cap-d))
CR,_=fr(W,PK,V(0,0,1))        # claw frame: forward, side, up
def cl(a,b,c): return PK+CR@V(a,b,c)
def claw_fixed(p):
    d=el(p,cl(-.06,0,-.02),(.25,.115,.175),CR);d=smin(d,rc(p,cl(-.26,0,0),cl(-.1,0,0),.08,.1),.05)
    d=smin(d,horn(p,[cl(.02,0,-.10),cl(.30,0,-.205),cl(.56,0,-.16),cl(.80,0,-.015)],[.115,.080,.054,.011],.05),.05)
    for i in range(5):
        t=i/4;c=cl(.20+.46*t,0,-.135+.02*t+.08*t*t);d=smin(d,rc(p,c,c+CR@V(.015,0,.062-.02*t),.034,.011),.012)
    return d,1
def claw_thumb(p):
    d=horn(p,[cl(-.02,0,.075),cl(.26,0,.20),cl(.53,0,.185),cl(.765,0,.035)],[.092,.066,.046,.011],.05)
    for i in range(5):
        t=i/4;c=cl(.16+.46*t,0,.135+.035*t-.085*t*t);d=smin(d,rc(p,c,c+CR@V(.015,0,-.058+.018*t),.030,.011),.012)
    return d,np.ones(len(p),F)
# name: (function, bounds lo, hi, voxel, mirrored half?, triangles PC, Quest, texel weight)
PARTS=dict(
 torso=(torso,(0,-1.15,1.5),(1.3,1.25,4.75),.020,1,1500,760,1.15),
 head=(upper(head),(0,-1.35,3.6),(.72,.02,4.72),.0115,1,820,400,1.9),
 cheli=(upper(cheli),(-.04,-1.36,3.52),(.34,-.82,4.2),.0095,0,170,80,1.7),
 fang=(upper(fang),(0,-1.42,3.12),(.32,-1.08,3.80),.0085,0,90,50,1.7),
 palp=(upper(palp),(.15,-1.6,3.44),(.56,-.78,4.15),.0095,0,190,90,1.2),
 abdomen=(abdomen,(0,.82,1.6),(.92,3.28,3.35),.022,1,430,230,.8),
 leg=(leg,(-.25,-.3,-2.0),(2.95,.3,1.72),.0155,0,640,320,1.0),
 arm=(upper(arm),(.5,-2.6,2.1),(2.3,.6,4.25),.0135,0,1050,520,1.25),
 thumb=(upper(claw_thumb),(1.65,-2.55,2.2),(2.15,-1.5,3.0),.0095,0,170,90,1.25),
)

for k in('head','cheli','fang','palp','arm','thumb'):
    a=list(PARTS[k]);lo,hi=up(V(*a[1])),up(V(*a[2]));a[1]=tuple(float(x) for x in lo-.02);a[2]=tuple(float(x) for x in hi+.02);a[3]*=1.12
    if a[4]:a[1]=(0,)+a[1][1:]
    PARTS[k]=tuple(a)
EY=[(up(V(*c)),r*US) for c,r in EYES]
