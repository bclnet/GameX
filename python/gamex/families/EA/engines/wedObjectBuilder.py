from openx.gfx.gfx import MaterialStd2Prop
import importlib
_wed = importlib.import_module("gamex.families.EA.formats.bioware+wed.binary")
PAGE_SIZE = _wed.PAGE_SIZE
TILE = _wed.TILE
Binary_Wed = _wed.Binary_Wed
pageFile = _wed.pageFile

# Shared mesh for an Infinity WED. Cells sit on the XY plane, one quad per cell, one submesh per PVRZ page.
# UVs address the 1024 page. Page -1 is left out. Quake's Y/Z swap is not used.

class WedSubmesh:
    def __init__(self, page: int, texture: str, triangles: list[int]):
        self.page = page
        self.texture = texture
        self.triangles = triangles

class WedMesh:
    def __init__(self):
        self.vertices = []
        self.normals = []
        self.uvs = []
        self.submeshes = []

def getTexturePaths(wed: Binary_Wed):
    if wed is None or not wed.pages: return
    for path in wed.pages:
        if path: yield path

def toMaterialProp(texture: str) -> MaterialStd2Prop:
    mp = MaterialStd2Prop()
    mp.textures = {}
    mp.alphaBlended = False
    mp.alpha = 0
    if texture: mp.textures['Main'] = texture
    return mp

def toGeometry(wed: Binary_Wed) -> WedMesh:
    mesh = WedMesh()
    if wed is None or not wed.tiles or wed.width <= 0 or wed.height <= 0: return mesh
    tris: dict[int, list[int]] = {}
    order: list[int] = []
    for ty in range(wed.height):
        for tx in range(wed.width):
            cell = wed.tiles[ty * wed.width + tx]
            if cell.page < 0: continue
            if cell.page not in tris:
                tris[cell.page] = []
                order.append(cell.page)
            b = len(mesh.vertices)
            x0 = tx * TILE
            y0 = ty * TILE
            mesh.vertices.extend(((x0, y0, 0), (x0 + TILE, y0, 0), (x0 + TILE, y0 + TILE, 0), (x0, y0 + TILE, 0)))
            mesh.normals.extend(((0, 0, 1), (0, 0, 1), (0, 0, 1), (0, 0, 1)))
            u0 = cell.x / PAGE_SIZE
            v0 = cell.y / PAGE_SIZE
            u1 = (cell.x + TILE) / PAGE_SIZE
            v1 = (cell.y + TILE) / PAGE_SIZE
            mesh.uvs.extend(((u0, v0), (u1, v0), (u1, v1), (u0, v1)))
            tris[cell.page].extend((b, b + 1, b + 2, b, b + 2, b + 3))
    order.sort()
    for page in order:
        texture = wed.pages[page] if wed.pages and page < len(wed.pages) and wed.pages[page] else pageFile(wed.tileset, page)
        mesh.submeshes.append(WedSubmesh(page, texture, tris[page]))
    return mesh
