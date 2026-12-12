import importlib
Binary_Dff = importlib.import_module("gamex.families.EA.formats.criterion+renderware.binary").Binary_Dff
from openx.gfx.gfx import MaterialStd2Prop

# Shared mesh for a RenderWare clump. A child frame is parent * child.
# v' = right * v.x + up * v.y + at * v.z + pos. Each atomic copies its geometry.

class DffSubmesh:
    def __init__(self, matId: int, triangles: list[int], texture: str, txd: str = ''):
        self.matId = matId
        self.triangles = triangles
        self.texture = texture
        self.txd = txd

class DffMesh:
    def __init__(self):
        self.vertices = []
        self.normals = []
        self.uvs = []
        self.submeshes = []

class Frame:
    def __init__(self, right=(0.0, 0.0, 0.0), up=(0.0, 0.0, 0.0), at=(0.0, 0.0, 0.0), pos=(0.0, 0.0, 0.0)):
        self.right = right
        self.up = up
        self.at = at
        self.pos = pos

def getTexturePaths(dff: Binary_Dff):
    if dff is None or not dff.geoms: return
    for geom in dff.geoms:
        if geom is None or not geom.materials: continue
        for mat in geom.materials:
            if mat is not None and mat.texture: yield mat.texture

def toMaterialProp(mesh: DffMesh, matId: int) -> MaterialStd2Prop:
    mp = MaterialStd2Prop()
    mp.textures = {}
    if mesh is not None and mesh.submeshes is not None and 0 <= matId < len(mesh.submeshes) and mesh.submeshes[matId].texture:
        mp.textures['Main'] = mesh.submeshes[matId].texture
    return mp

def _mulDir(frame: Frame, v):
    return (
        frame.right[0] * v[0] + frame.up[0] * v[1] + frame.at[0] * v[2],
        frame.right[1] * v[0] + frame.up[1] * v[1] + frame.at[1] * v[2],
        frame.right[2] * v[0] + frame.up[2] * v[1] + frame.at[2] * v[2],
    )

def _mulPoint(frame: Frame, v):
    d = _mulDir(frame, v)
    return (d[0] + frame.pos[0], d[1] + frame.pos[1], d[2] + frame.pos[2])

def _unit(v):
    length = (v[0] * v[0] + v[1] * v[1] + v[2] * v[2]) ** 0.5
    return (v[0] / length, v[1] / length, v[2] / length) if length > 1e-8 else v

def _copy(frame: Binary_Dff.Frame) -> Frame:
    return Frame(frame.right, frame.up, frame.at, frame.pos)

def _mul(parent: Frame, child: Binary_Dff.Frame) -> Frame:
    return Frame(_mulDir(parent, child.right), _mulDir(parent, child.up), _mulDir(parent, child.at), _mulPoint(parent, child.pos))

def _worldAt(frames, i, world, depth):
    if world[i] is not None: return world[i]
    local = frames[i] if frames[i] is not None else Binary_Dff.Frame()
    if frames[i] is None:
        local.right = (1.0, 0.0, 0.0)
        local.up = (0.0, 1.0, 0.0)
        local.at = (0.0, 0.0, 1.0)
    p = local.parent
    if p < 0 or p >= len(frames) or p == i or depth > len(frames): w = _copy(local)
    else: w = _mul(_worldAt(frames, p, world, depth + 1), local)
    world[i] = w
    return w

def worlds(frames) -> list[Frame]:
    frames = frames or []
    world = [None] * len(frames)
    for i in range(len(frames)): _worldAt(frames, i, world, 0)
    return world

def toGeometry(dff: Binary_Dff) -> DffMesh:
    world = worlds(dff.frames if dff is not None else None)
    mesh = DffMesh()
    if dff is None or not dff.atomics or dff.geoms is None: return mesh
    for atomic in dff.atomics:
        if atomic is None or (atomic.flags & 4) == 0: continue
        if atomic.geom < 0 or atomic.geom >= len(dff.geoms) or atomic.frame < 0 or atomic.frame >= len(world): continue
        geom = dff.geoms[atomic.geom]
        if geom is None or not geom.positions: continue
        frame = world[atomic.frame]
        base = len(mesh.vertices)
        for i, pos in enumerate(geom.positions):
            mesh.vertices.append(_mulPoint(frame, pos))
            n = geom.normals[i] if geom.normals is not None and i < len(geom.normals) else (0.0, 0.0, 0.0)
            mesh.normals.append(_unit(_mulDir(frame, n)))
            mesh.uvs.append(geom.uvs[i] if geom.uvs is not None and i < len(geom.uvs) else (0.0, 0.0))
        nTri = 0 if not geom.indices else len(geom.indices) // 3
        buckets = {}
        order = []
        for t in range(nTri):
            mat = geom.matIds[t] if geom.matIds is not None and t < len(geom.matIds) else 0
            if mat not in buckets:
                buckets[mat] = []
                order.append(mat)
            buckets[mat].extend((base + geom.indices[t * 3], base + geom.indices[t * 3 + 1], base + geom.indices[t * 3 + 2]))
        for mat in order:
            tex = geom.materials[mat].texture if geom.materials is not None and 0 <= mat < len(geom.materials) and geom.materials[mat].texture else ''
            mesh.submeshes.append(DffSubmesh(len(mesh.submeshes), buckets[mat], tex or ''))
    return mesh
