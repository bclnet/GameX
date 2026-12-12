import importlib
Binary_Dff = importlib.import_module("gamex.families.EA.formats.criterion+renderware.binary").Binary_Dff
from gamex.families.EA.engines.dffObjectBuilder import DffMesh, DffSubmesh, Frame, _mulDir, _mulPoint, _unit, toGeometry
from gamex.families.EA.engines.txdLookup import forModel, models as ideModels, stamp

# Places model meshes at IPL instances. Scale is applied on the model axes, then the quaternion, then the position.
# v' = right * v.x + up * v.y + at * v.z + pos. Normals use the same rotation without the scale.
# A missing model, or a model with no vertices, is skipped. The model name match ignores case.

def instanceFrame(q, scale, pos) -> Frame:
    x, y, z, w = q
    x2, y2, z2 = x + x, y + y, z + z
    xx, xy, xz = x * x2, x * y2, x * z2
    yy, yz, zz = y * y2, y * z2, z * z2
    wx, wy, wz = w * x2, w * y2, w * z2
    return Frame(
        ((1.0 - (yy + zz)) * scale[0], (xy + wz) * scale[0], (xz - wy) * scale[0]),
        ((xy - wz) * scale[1], (1.0 - (xx + zz)) * scale[1], (yz + wx) * scale[1]),
        ((xz + wy) * scale[2], (yz - wx) * scale[2], (1.0 - (xx + yy)) * scale[2]),
        pos,
    )

def place(ipl, model) -> DffMesh:
    return placeAll([] if ipl is None else [ipl], model)

async def load(source, ipl) -> DffMesh:
    if source is None or ipl is None or not ipl.instances: return DffMesh()
    names = []
    seen = set()
    for inst in ipl.instances:
        if inst is None or not inst.model: continue
        key = inst.model.lower()
        if key in seen: continue
        seen.add(key)
        names.append(inst.model)
    loaded = {}
    table = await ideModels(source)
    for name in names: loaded[name.lower()] = await model(source, name, table)
    return place(ipl, lambda n: loaded.get(n.lower()))

async def model(source, name, table=None):
    path = 'models/gta3.img:' + name + '.dff'
    try:
        if not hasattr(source, 'contains') or not source.contains(path): return None
        obj = await source.getAsset(Binary_Dff, path, throwOnError=False)
        if not isinstance(obj, Binary_Dff): return None
        mesh = toGeometry(obj)
        stamp(mesh, forModel(table, name))
        return mesh
    except Exception:
        return None

def placeAll(ipls, model) -> DffMesh:
    mesh = DffMesh()
    if ipls is None or model is None: return mesh
    cache = {}
    for ipl in ipls:
        if ipl is None or not ipl.instances: continue
        for inst in ipl.instances:
            if inst is None or not inst.model: continue
            key = inst.model.lower()
            if key not in cache: cache[key] = model(inst.model)
            src = cache[key]
            if src is None or not src.vertices: continue
            placed = instanceFrame(inst.rotation, inst.scale, inst.position)
            spin = instanceFrame(inst.rotation, (1.0, 1.0, 1.0), (0.0, 0.0, 0.0))
            base = len(mesh.vertices)
            for i, v in enumerate(src.vertices):
                mesh.vertices.append(_mulPoint(placed, v))
                n = src.normals[i] if src.normals is not None and i < len(src.normals) else (0.0, 0.0, 0.0)
                mesh.normals.append(_unit(_mulDir(spin, n)))
                mesh.uvs.append(src.uvs[i] if src.uvs is not None and i < len(src.uvs) else (0.0, 0.0))
            for sub in src.submeshes or []:
                if sub is None or sub.triangles is None: continue
                mesh.submeshes.append(DffSubmesh(len(mesh.submeshes), [t + base for t in sub.triangles], sub.texture or '', sub.txd or ''))
    return mesh
