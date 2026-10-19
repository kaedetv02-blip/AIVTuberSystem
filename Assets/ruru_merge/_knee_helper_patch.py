
import json, struct, numpy as np

def read_glb(path):
    data=open(path,'rb').read()
    magic,ver,length=struct.unpack_from('<4sII',data,0); off=12; ch=[]
    while off<length:
        cl,ct=struct.unpack_from('<II',data,off); ch.append((ct,data[off+8:off+8+cl])); off+=8+cl
    j=json.loads([c for t,c in ch if t==0x4E4F534A][0].decode('utf-8').rstrip(' \x00'))
    b=bytearray([c for t,c in ch if t==0x004E4942][0])
    return j,b

def write_glb(j,b,path):
    js=json.dumps(j,separators=(',',':'),ensure_ascii=False).encode('utf-8'); js+=b' '*((4-len(js)%4)%4)
    b=bytes(b)+b'\x00'*((4-len(b)%4)%4)
    with open(path,'wb') as f:
        f.write(struct.pack('<4sII',b'glTF',2,12+8+len(js)+8+len(b)))
        f.write(struct.pack('<II',len(js),0x4E4F534A)); f.write(js)
        f.write(struct.pack('<II',len(b),0x004E4942)); f.write(b)

NC={'SCALAR':1,'VEC2':2,'VEC3':3,'VEC4':4,'MAT4':16}
DT={5126:np.float32,5121:np.uint8,5123:np.uint16,5125:np.uint32}
def acc_layout(j,i):
    a=j['accessors'][i]; bv=j['bufferViews'][a['bufferView']]
    nc=NC[a['type']]; dt=DT[a['componentType']]; isz=np.dtype(dt).itemsize*nc
    st=bv.get('byteStride',0) or isz; off=bv.get('byteOffset',0)+a.get('byteOffset',0)
    return a,nc,dt,isz,st,off
def acc_read(j,b,i):
    a,nc,dt,isz,st,off=acc_layout(j,i)
    if st==isz: return np.frombuffer(bytes(b[off:off+a['count']*isz]),dt).reshape(a['count'],nc).copy()
    return np.array([np.frombuffer(bytes(b[off+k*st:off+k*st+isz]),dt) for k in range(a['count'])])
def acc_write(j,b,i,arr):
    a,nc,dt,isz,st,off=acc_layout(j,i)
    arr=np.ascontiguousarray(arr.astype(dt))
    if st==isz: b[off:off+a['count']*isz]=arr.tobytes()
    else:
        for k in range(a['count']): b[off+k*st:off+k*st+isz]=arr[k].tobytes()

def q2m(q):
    x,y,z,w=q
    return np.array([[1-2*(y*y+z*z),2*(x*y-z*w),2*(x*z+y*w)],[2*(x*y+z*w),1-2*(x*x+z*z),2*(y*z-x*w)],[2*(x*z-y*w),2*(y*z+x*w),1-2*(x*x+y*y)]])
def local_mat(n):
    if 'matrix' in n: return np.array(n['matrix']).reshape(4,4).T
    M=np.eye(4)
    R=q2m(n.get('rotation',[0,0,0,1])); S=np.diag(n.get('scale',[1,1,1]))
    M[:3,:3]=R@S; M[:3,3]=n.get('translation',[0,0,0]); return M
def world_mats(j):
    parent={}
    for i,n in enumerate(j['nodes']):
        for c in n.get('children',[]): parent[c]=i
    W={}
    def w(i):
        if i in W: return W[i]
        M=local_mat(j['nodes'][i])
        if i in parent: M=w(parent[i])@M
        W[i]=M; return M
    for i in range(len(j['nodes'])): w(i)
    return W

def ss(t):
    t=np.clip(t,0,1); return t*t*(3-2*t)

def patch(src, dst, half_width=0.06, outer=0.20, weight=0.5, tag="KneeHelper", peak=1.0, fix_cross=False):
    j,b=read_glb(src)
    hb=j['extensions']['VRMC_vrm']['humanoid']['humanBones']
    W=world_mats(j)
    skin_i=[k for k,s in enumerate(j['skins']) if hb['leftUpperLeg']['node'] in s['joints']][0]
    skin=j['skins'][skin_i]
    N0=len(skin['joints'])
    rep={"joints_before":N0}
    helpers={}
    for side,pre in (("L","left"),("R","right")):
        up=hb[pre+'UpperLeg']['node']; lo=hb[pre+'LowerLeg']['node']; ft=hb[pre+'Foot']['node']
        lon=j['nodes'][lo]
        node={"name":f"{lon.get('name','lowerLeg')}_{tag}"}
        for k in ('translation','rotation','scale'):
            if k in lon: node[k]=list(lon[k])
        node["extensions"]={"VRMC_node_constraint":{"specVersion":"1.0","constraint":{"rotation":{"source":lo,"weight":weight}}}}
        j['nodes'].append(node); ni=len(j['nodes'])-1
        j['nodes'][up].setdefault('children',[]).append(ni)
        helpers[side]=dict(up=up,lo=lo,ft=ft,node=ni,joint=None,
                           hip=W[up][:3,3],knee=W[lo][:3,3],ankle=W[ft][:3,3])
    W=world_mats(j)
    ibm_old=acc_read(j,b,skin['inverseBindMatrices']).reshape(-1,4,4).transpose(0,2,1)  # column-major -> row
    new_ibm=[ibm_old[k] for k in range(N0)]
    for side in ("L","R"):
        h=helpers[side]
        skin['joints'].append(h['node']); h['joint']=len(skin['joints'])-1
        new_ibm.append(np.linalg.inv(W[h['node']]))
    arr=np.array(new_ibm).transpose(0,2,1).astype(np.float32).reshape(-1)
    # append IBM to BIN
    while len(b)%16: b.append(0)
    off=len(b); b.extend(arr.tobytes())
    j['bufferViews'].append({"buffer":0,"byteOffset":off,"byteLength":len(arr)*4})
    j['accessors'].append({"bufferView":len(j['bufferViews'])-1,"componentType":5126,"count":len(new_ibm),"type":"MAT4"})
    skin['inverseBindMatrices']=len(j['accessors'])-1
    j['buffers'][0]['byteLength']=len(b)
    jidx={n:k for k,n in enumerate(skin['joints'])}
    # weights
    done=set(); stats={"L":0,"R":0,"slot_drop":0,"max_dropped":0.0}
    for ni,n in enumerate(j['nodes']):
        if n.get('skin')!=skin_i or 'mesh' not in n: continue
        for pr in j['meshes'][n['mesh']]['primitives']:
            at=pr['attributes']
            if 'JOINTS_0' not in at: continue
            key=(at['JOINTS_0'],at['WEIGHTS_0'])
            if key in done: continue
            done.add(key)
            ja=j['accessors'][at['JOINTS_0']]
            P=acc_read(j,b,at['POSITION']).astype(np.float64)
            J=acc_read(j,b,at['JOINTS_0']).astype(np.int64)
            Wt=acc_read(j,b,at['WEIGHTS_0']).astype(np.float64)
            # rest world position via dominant joint
            dom=J[np.arange(len(J)),Wt.argmax(1)]
            M=np.array([W[skin['joints'][d]]@ibm_old[d] if d<N0 else np.eye(4) for d in range(N0)])
            Pw=np.einsum('nij,nj->ni',M[dom],np.c_[P,np.ones(len(P))])[:,:3]
            changed=False
            if fix_cross:
                pairs=[]
                for nm in ('UpperLeg','LowerLeg','Foot','Toes'):
                    if 'left'+nm in hb and 'right'+nm in hb:
                        pairs.append((jidx[hb['left'+nm]['node']],jidx[hb['right'+nm]['node']]))
                lx=np.sign(helpers['L']['knee'][0])
                L2R={a:b2 for a,b2 in pairs}; R2L={b2:a for a,b2 in pairs}
                for v in range(len(J)):
                    x=Pw[v,0]
                    if abs(x)<0.02: continue
                    mp = R2L if np.sign(x)==lx else L2R
                    hit=False
                    for k in range(4):
                        if Wt[v,k]>0 and int(J[v,k]) in mp:
                            J[v,k]=mp[int(J[v,k])]; hit=True
                    if hit:
                        d={}
                        for k in range(4):
                            if Wt[v,k]>0: d[int(J[v,k])]=d.get(int(J[v,k]),0)+Wt[v,k]
                        items=sorted(d.items(),key=lambda q:-q[1]); J[v]=0; Wt[v]=0
                        for k,(jj,ww) in enumerate(items): J[v,k]=jj; Wt[v,k]=ww
                        stats['cross']=stats.get('cross',0)+1; changed=True
            for side in ("L","R"):
                h=helpers[side]
                ju=jidx[h['up']]; jl=jidx[h['lo']]; jh=h['joint']
                if jh>255 and ja['componentType']==5121: continue
                axis=h['ankle']-h['hip']; axis/=np.linalg.norm(axis)
                t=(Pw-h['knee'])@axis
                wu=(Wt*(J==ju)).sum(1); wl=(Wt*(J==jl)).sum(1); WL=wu+wl
                sel=np.where((WL>1e-4)&(np.abs(t)<=outer))[0]
                for v in sel:
                    s=t[v]/half_width
                    if s<=-1: fu,fh,fl=1,0,0
                    elif s>=1: fu,fh,fl=0,0,1
                    else:
                        fh=peak*(1-float(ss(abs(s))))
                        bb=float(ss((s+1)/2))
                        fu=(1-fh)*(1-bb); fl=(1-fh)*bb
                    d={}
                    for k in range(4):
                        if Wt[v,k]>0 and J[v,k] not in (ju,jl): d[int(J[v,k])]=d.get(int(J[v,k]),0)+Wt[v,k]
                    for jj,ww in ((ju,WL[v]*fu),(jh,WL[v]*fh),(jl,WL[v]*fl)):
                        if ww>1e-6: d[jj]=d.get(jj,0)+ww
                    items=sorted(d.items(),key=lambda x:-x[1])
                    if len(items)>4:
                        stats['slot_drop']+=1; stats['max_dropped']=max(stats['max_dropped'],sum(x[1] for x in items[4:]))
                        items=items[:4]
                    tot=sum(x[1] for x in items)
                    J[v]=0; Wt[v]=0
                    for k,(jj,ww) in enumerate(items): J[v,k]=jj; Wt[v,k]=ww/tot
                    stats[side]+=1; changed=True
            if changed:
                acc_write(j,b,at['JOINTS_0'],J); acc_write(j,b,at['WEIGHTS_0'],Wt.astype(np.float32))
    eu=j.setdefault('extensionsUsed',[])
    if 'VRMC_node_constraint' not in eu: eu.append('VRMC_node_constraint')
    write_glb(j,b,dst)
    rep.update(stats); rep["joints_after"]=len(skin['joints']); rep["helper_nodes"]={s:helpers[s]['node'] for s in helpers}
    rep["helper_joints"]={s:helpers[s]['joint'] for s in helpers}; rep["knee"]={s:[round(float(x),4) for x in helpers[s]['knee']] for s in helpers}
    rep["helper_names"]={s:j['nodes'][helpers[s]['node']]['name'] for s in helpers}
    return rep
