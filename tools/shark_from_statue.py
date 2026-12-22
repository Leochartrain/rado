"""Turns Poly Haven's CC0 "Bronze Shark Statue" into a swimming shark mesh: drops the stand, straightens the pose,
scales it to 2.9 m, snout toward -Z. Usage: py -I shark_from_statue.py statue.gltf statue.bin out.glb"""
import json, struct, sys, math

g = json.load(open(sys.argv[1], encoding='utf-8')); b = open(sys.argv[2], 'rb').read()
prim = g['meshes'][0]['primitives'][0]
def acc(i):
    a = g['accessors'][i]; v = g['bufferViews'][a['bufferView']]
    o = v.get('byteOffset', 0) + a.get('byteOffset', 0)
    f = '<%d%s' % ({'SCALAR': 1, 'VEC2': 2, 'VEC3': 3}[a['type']], {5126: 'f', 5123: 'H', 5125: 'I'}[a['componentType']])
    return [struct.unpack_from(f, b, o + k * struct.calcsize(f)) for k in range(a['count'])]
P, N, T = (acc(prim['attributes'][k]) for k in ('POSITION', 'NORMAL', 'TEXCOORD_0'))
I = [x[0] for x in acc(prim['indices'])]
# Largest connected component = the animal.
par = {}
def find(x):
    par.setdefault(x, x)
    while par[x] != x: par[x] = par[par[x]]; x = par[x]
    return x
key = lambda v: tuple(round(c, 5) for c in P[v])
for t in range(0, len(I), 3):
    a, c, d = map(key, I[t:t + 3]); par[find(a)] = find(c); par[find(c)] = find(d)
count = {}
for v in range(len(P)): count[find(key(v))] = count.get(find(key(v)), 0) + 1
body = max(count, key=count.get)
keep = [v for v in range(len(P)) if find(key(v)) == body]; new = {v: i for i, v in enumerate(keep)}
tri = [new[v] for t in range(0, len(I), 3) if all(v in new for v in I[t:t + 3]) for v in I[t:t + 3]]
# Spine of the statue pose, measured slice by slice: z, x, y.
S = [(-.42, -.160, .318), (-.33, -.155, .312), (-.27, -.145, .303), (-.20, -.115, .300), (-.13, -.060, .293), (-.05, -.018, .284),
     (.02, -.004, .279), (.10, .010, .270), (.18, .006, .261), (.25, -.003, .248), (.35, -.010, .238)]
def spine(z):
    if z <= S[0][0]: return S[0][1:]
    for (z0, x0, y0), (z1, x1, y1) in zip(S, S[1:]):
        if z <= z1:
            k = (z - z0) / (z1 - z0); return x0 + (x1 - x0) * k, y0 + (y1 - y0) * k
    return S[-1][1:]
def smooth(z):  # averaged, so the straightened skin has no creases
    q = [spine(z + d * .012) for d in range(-3, 4)]; return sum(p[0] for p in q) / 7, sum(p[1] for p in q) / 7
K = 2.9 / .76
pos, nor, uv = [], [], []
for v in keep:
    x, y, z = P[v]; cx, cy = smooth(z)
    sx, sy = ((q - p) / .02 for p, q in zip(smooth(z - .01), smooth(z + .01)))
    n = (N[v][0], N[v][1], N[v][2] + sx * N[v][0] + sy * N[v][1]); l = math.sqrt(sum(c * c for c in n)) or 1
    pos.append((-(x - cx) * K, (y - cy) * K, -(z + .03) * K)); nor.append((-n[0] / l, n[1] / l, -n[2] / l)); uv.append(T[v])
blob = b''.join(struct.pack('<3f', *p) for p in pos) + b''.join(struct.pack('<3f', *p) for p in nor) + b''.join(struct.pack('<2f', *p) for p in uv) + b''.join(struct.pack('<H', i) for i in tri)
blob += b'\0' * (-len(blob) % 4); n = len(pos)
bv, off = [], 0
for size, target in ((12 * n, 34962), (12 * n, 34962), (8 * n, 34962), (2 * len(tri), 34963)): bv.append(dict(buffer=0, byteOffset=off, byteLength=size, target=target)); off += size
j = dict(asset=dict(version='2.0', generator='rado shark_from_statue.py'), scene=0, scenes=[dict(nodes=[0])], nodes=[dict(name='Shark', mesh=0)],
    meshes=[dict(name='Shark', primitives=[dict(attributes=dict(POSITION=0, NORMAL=1, TEXCOORD_0=2), indices=3)])], buffers=[dict(byteLength=len(blob))], bufferViews=bv,
    accessors=[dict(bufferView=0, componentType=5126, count=n, type='VEC3', min=[min(p[i] for p in pos) for i in range(3)], max=[max(p[i] for p in pos) for i in range(3)]),
        dict(bufferView=1, componentType=5126, count=n, type='VEC3'), dict(bufferView=2, componentType=5126, count=n, type='VEC2'), dict(bufferView=3, componentType=5123, count=len(tri), type='SCALAR')])
js = json.dumps(j).encode(); js += b' ' * (-len(js) % 4)
open(sys.argv[3], 'wb').write(struct.pack('<4sII', b'glTF', 2, 28 + len(js) + len(blob)) + struct.pack('<I4s', len(js), b'JSON') + js + struct.pack('<I4s', len(blob), b'BIN\0') + blob)
print(n, 'vertices', len(tri) // 3, 'triangles', j['accessors'][0]['min'], j['accessors'][0]['max'])
