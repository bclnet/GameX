from openx.gfx.gfx import MaterialStd2Prop
from gamex.families.Embracer.Beamdog.formats.binary import Binary_Mod

# Shared mesh for an MDK2 model. Positions stay as stored.

class ModSubmesh:
    def __init__(self, matId: int, triangles: list[int]):
        self.matId = matId
        self.triangles = triangles

class ModMesh:
    def __init__(self):
        self.vertices = []
        self.normals = []
        self.uvs = []
        self.submeshes = []

def getTexturePaths(mod: Binary_Mod):
    if mod is None or not mod.textures: return
    for path in mod.textures:
        if path: yield path

def toMaterialProp(mod: Binary_Mod, matId: int) -> MaterialStd2Prop:
    mp = MaterialStd2Prop()
    mp.textures = {}
    if mod is not None and mod.textures is not None and 0 <= matId < len(mod.textures) and mod.textures[matId]:
        mp.textures['Main'] = mod.textures[matId]
    return mp

def _sub(a, b): return (a[0] - b[0], a[1] - b[1], a[2] - b[2])
def _cross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
def _add(a, b): return (a[0] + b[0], a[1] + b[1], a[2] + b[2])
def _length(v): return (v[0] * v[0] + v[1] * v[1] + v[2] * v[2]) ** 0.5

def toGeometry(mod: Binary_Mod) -> ModMesh:
    verts = list(mod.positions) if mod is not None and mod.positions else []
    uvs = list(mod.uvs) if mod is not None and mod.uvs else []
    indices = list(mod.indices) if mod is not None and mod.indices else []
    normals = [(0.0, 0.0, 0.0) for _ in verts]
    ranges = list(mod.ranges) if mod is not None and mod.ranges else []
    if not ranges and indices: ranges = [(0, len(indices))]
    mesh = ModMesh()
    matCount = len(mod.materials) if mod is not None and mod.materials else 0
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
        mesh.submeshes.append(ModSubmesh(m if m < matCount else 0, tris))
    out = []
    for n in normals:
        length = _length(n)
        out.append((n[0] / length, n[1] / length, n[2] / length) if length > 1e-8 else n)
    mesh.vertices = verts
    mesh.normals = out
    mesh.uvs = uvs
    return mesh
