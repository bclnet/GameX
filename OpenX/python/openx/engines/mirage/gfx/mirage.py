from __future__ import annotations

class Mesh:
    def __init__(self, name, vertices=None, normals=None, uvs=None, triangles=None):
        self.name = name
        self.vertices = list(vertices or [])
        self.normals = list(normals or [])
        self.uvs = list(uvs or [])
        self.triangles = list(triangles or [])
        self.boundsMin = (0.0, 0.0, 0.0)
        self.boundsMax = (0.0, 0.0, 0.0)

    def recalculateBounds(self):
        if not self.vertices:
            self.boundsMin = self.boundsMax = (0.0, 0.0, 0.0)
            return
        xs, ys, zs = [], [], []
        for v in self.vertices:
            x, y, z = (v[0], v[1], v[2]) if not hasattr(v, 'x') else (v.x, v.y, v.z)
            xs.append(float(x)); ys.append(float(y)); zs.append(float(z))
        self.boundsMin = (min(xs), min(ys), min(zs))
        self.boundsMax = (max(xs), max(ys), max(zs))

class Material:
    def __init__(self, name, prop=None):
        self.name = name
        self.prop = prop

class MeshRenderer:
    def __init__(self, mesh, material):
        self.mesh = mesh
        self.material = material

class Node:
    def __init__(self, name='Node'):
        self.name = name
        self.isStatic = False
        self.children = []
        self.components = []

    def addChild(self, name):
        child = Node(name)
        self.children.append(child)
        return child

    def addComponent(self, component):
        self.components.append(component)
        return component

class Resources:
    def __init__(self):
        self.items = []

    def add(self, item):
        self.items.append(item)
        return item

class MirageX:
    buildersByType = {}

def levelNode(name, mesh, materials, childName, isStatic=True):
    gobj = Node(name)
    gobj.isStatic = isStatic
    subs = getattr(mesh, 'submeshes', None) or []
    for i, sub in enumerate(subs):
        made = Mesh(f'{name}#{i}', getattr(mesh, 'vertices', None), getattr(mesh, 'normals', None), getattr(mesh, 'uvs', None), getattr(sub, 'triangles', None))
        made.recalculateBounds()
        child = gobj.addChild(childName(sub, i))
        mat = materials[i] if i < len(materials) else None
        child.addComponent(MeshRenderer(made, mat))
    return gobj
