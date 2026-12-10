from openx.gfx.gfx import MaterialStd2Prop
from gamex.families.Embracer.formats.binary_crystal import Binary_Srm

# Shared mesh for a Soul Reaver model. Positions stay as stored.

class SrmSubmesh:
    def __init__(self, matId: int, triangles: list[int]):
        self.matId = matId
        self.triangles = triangles

class SrmMesh:
    def __init__(self):
        self.vertices = []
        self.normals = []
        self.uvs = []
        self.submeshes = []

def getTexturePaths(srm: Binary_Srm):
    if srm is None or not srm.textures: return
    for path in srm.textures:
        if path: yield path

def toMaterialProp(srm: Binary_Srm, matId: int) -> MaterialStd2Prop:
    mp = MaterialStd2Prop()
    mp.textures = {}
    if srm is not None and srm.textures is not None and 0 <= matId < len(srm.textures) and srm.textures[matId]:
        mp.textures['Main'] = srm.textures[matId]
    return mp

def _sub(a, b): return (a[0] - b[0], a[1] - b[1], a[2] - b[2])
def _cross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
def _add(a, b): return (a[0] + b[0], a[1] + b[1], a[2] + b[2])
def _length(v): return (v[0] * v[0] + v[1] * v[1] + v[2] * v[2]) ** 0.5

def toGeometry(srm: Binary_Srm) -> SrmMesh:
    verts = list(srm.positions) if srm is not None and srm.positions else []
    uvs = list(srm.uvs) if srm is not None and srm.uvs else []
    indices = list(srm.indices) if srm is not None and srm.indices else []
    normals = [(0.0, 0.0, 0.0) for _ in verts]
    ranges = list(srm.ranges) if srm is not None and srm.ranges else []
    if not ranges and indices: ranges = [(0, len(indices))]
    mesh = SrmMesh()
    matCount = len(srm.materials) if srm is not None and srm.materials else 0
    for m, (start, count) in enumerate(ranges):
        if count <= 0 or start < 0 or start + count > len(indices): continue
        tris = [int(x) for x in indices[start:start + count]]
        i = 0
        while i + 2 < count:
            a = tris[i]; b = tris[i + 1]; c = tris[i + 2]
            i += 3
            if a < 0 or b < 0 or c < 0 or a >= len(verts) or b >= len(verts) or c >= len(verts): continue
            n = _cross(_sub(verts[b], verts[a]), _sub(verts[c], verts[a]))
            normals[a] = _add(normals[a], n)
            normals[b] = _add(normals[b], n)
            normals[c] = _add(normals[c], n)
        mesh.submeshes.append(SrmSubmesh(m if m < matCount else 0, tris))
    out = []
    for n in normals:
        length = _length(n)
        out.append((n[0] / length, n[1] / length, n[2] / length) if length > 1e-8 else n)
    mesh.vertices = verts
    mesh.normals = out
    mesh.uvs = uvs
    return mesh
