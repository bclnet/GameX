import math, re
from panda3d.core import AmbientLight, DirectionalLight, Geom, GeomNode, GeomTriangles, GeomVertexData, GeomVertexFormat, GeomVertexWriter
from gamex.families.ZeniMax.engines.bspObjectBuilder import toGeometry

# An H1 BSP kept as a Panda mesh. The shared mesh is Y-up, and Panda is Z-up.

class Panda3dBspObjectBuilder:
    @staticmethod
    async def buildObject(source, path, isStatic, materialManager):
        mesh = toGeometry(path)
        if not mesh.vertices: return None
        fmt = GeomVertexFormat.getV3n3()
        vdata = GeomVertexData('bsp', fmt, Geom.UHStatic)
        vdata.setNumRows(len(mesh.vertices))
        vertex = GeomVertexWriter(vdata, 'vertex')
        normal = GeomVertexWriter(vdata, 'normal')
        for v, n in zip(mesh.vertices, mesh.normals):
            vertex.addData3(v[0], v[2], v[1])
            normal.addData3(n[0], n[2], n[1])
        del vertex, normal
        node = GeomNode('bsp')
        for sub in mesh.submeshes:
            tris = sub.triangles
            if len(tris) < 3: continue
            prim = GeomTriangles(Geom.UHStatic)
            for i in range(0, len(tris) - 2, 3): prim.addVertices(int(tris[i]), int(tris[i + 1]), int(tris[i + 2]))
            prim.closePrimitive()
            geom = Geom(vdata)
            geom.addPrimitive(prim)
            node.addGeom(geom)
        np = base.render.attachNewNode(node)
        np.node().markBoundsStale()
        np.setTwoSided(True)
        np.setColor(0.75, 0.72, 0.64, 1)
        _light()
        _frame(mesh, getattr(path.h1, 'entities', '') if path.h1 is not None else '')
        return np

def _light():
    if getattr(base, '_gamexBspLight', False): return
    base._gamexBspLight = True
    ambient = AmbientLight('bsp-ambient')
    ambient.setColor((0.45, 0.45, 0.45, 1))
    base.render.setLight(base.render.attachNewNode(ambient))
    sun = DirectionalLight('bsp-sun')
    sun.setColor((0.95, 0.9, 0.8, 1))
    sunNp = base.render.attachNewNode(sun)
    sunNp.setHpr(35, -50, 0)
    base.render.setLight(sunNp)

def _playerEye(entities):
    for block in (entities or '').split('}'):
        if '"info_player_start"' not in block: continue
        origin = re.search(r'"origin"\s+"([^"]+)"', block)
        if not origin: continue
        nums = origin.group(1).split()
        if len(nums) < 3: continue
        angle = re.search(r'"angle"\s+"([^"]+)"', block)
        angles = re.search(r'"angles"\s+"([^"]+)"', block)
        ang = 0.0
        if angle: ang = float(angle.group(1).split()[0])
        elif angles and len(angles.group(1).split()) >= 2: ang = float(angles.group(1).split()[1])
        return float(nums[0]), float(nums[1]), float(nums[2]), ang
    return None

def _frame(mesh, entities):
    xs = [v[0] for v in mesh.vertices]
    ys = [v[2] for v in mesh.vertices]
    zs = [v[1] for v in mesh.vertices]
    dx = max(xs) - min(xs)
    dy = max(ys) - min(ys)
    dz = max(zs) - min(zs)
    radius = max(dx, dy, dz, 1.0) * 0.5
    base.camLens.setNear(0.05)
    base.camLens.setFar(max(radius * 40, 100))
    base.disableMouse()
    eye = _playerEye(entities)
    if eye:
        # Quake yaw 0 looks along +X. The stored mesh is Y-up; Panda is Z-up.
        x, y, z, ang = eye
        s = 1 / 32
        ex, ey, ez = x * s, y * s, (z + 56) * s
        rad = math.radians(ang)
        base.camera.setPos(ex, ey, ez)
        base.camera.lookAt(ex + math.cos(rad), ey + math.sin(rad), ez)
    else:
        cx = (min(xs) + max(xs)) * 0.5
        cy = (min(ys) + max(ys)) * 0.5
        cz = (min(zs) + max(zs)) * 0.5
        base.camera.setPos(cx + radius, cy - radius * 1.6, cz + radius * 0.75)
        base.camera.lookAt(cx, cy, cz)
    base.setBackgroundColor(0.2, 0.3, 0.3, 1)
