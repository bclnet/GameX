import importlib
import os, copy
from io import BytesIO
from numpy import linalg, ndarray, array, zeros
from quaternion import quaternion
from openx.core import log, IWriteToStream, BinaryReader, unsafe
from gamex import FileSource, ArcBinaryT, MetaInfo, MetaContent, IHaveMetaInfo, DesSer
_eerie = importlib.import_module("gamex.families.ZeniMax.formats.arkane+danae.eerieTypes")
POLY, TLVERTEX, E_VERTEX, E_TEXTURE, E_POLY, E_FACE, PROGRESSIVE_DATA, E_SPRINGS, CLOTHESVERTEX, CLOTHES_DATA, COLLISION_SPHERE, E_GROUPLIST, E_ACTIONLIST, E_SELECTIONS, E_3DOBJ, E_FRAME, E_GROUP, E_ANIM, E_SAVE_PORTALS, E_PORTALS, EP_DATA, E_ROOM_DATA, E_SAVE_ROOM_DATA, E_PORTAL_DATA = (_eerie.POLY, _eerie.TLVERTEX, _eerie.E_VERTEX, _eerie.E_TEXTURE, _eerie.E_POLY, _eerie.E_FACE, _eerie.PROGRESSIVE_DATA, _eerie.E_SPRINGS, _eerie.CLOTHESVERTEX, _eerie.CLOTHES_DATA, _eerie.COLLISION_SPHERE, _eerie.E_GROUPLIST, _eerie.E_ACTIONLIST, _eerie.E_SELECTIONS, _eerie.E_3DOBJ, _eerie.E_FRAME, _eerie.E_GROUP, _eerie.E_ANIM, _eerie.E_SAVE_PORTALS, _eerie.E_PORTALS, _eerie.EP_DATA, _eerie.E_ROOM_DATA, _eerie.E_SAVE_ROOM_DATA, _eerie.E_PORTAL_DATA)
from gamex.families.Uncore.formats.compression import decompressBlast

# typedefs
class BinaryArchive: pass
class Archive: pass
class MetaManager: pass

# types
type Vector3 = ndarray

#region Binary_Ftl

# Binary_Ftl
class Binary_Ftl(IHaveMetaInfo, IWriteToStream):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        ftl = Binary_Ftl(r)
        from gamex.families.ZeniMax.engines.ftlObjectBuilder import fixTexturePaths
        fixTexturePaths(s, ftl.obj)
        return ftl

    #region Headers

    _FTL_MAGIC = 0x004c5446
    _FTL_VERSION = 0.83257

    class FTL_HEADER:
        _struct = ('<6i', 24)
        def __init__(self, t):
            (self.offset3Ddata,           # -1 = no
            self.offsetCylinder,          # -1 = no
            self.offsetProgressiveData,   # -1 = no
            self.offsetClothesData,       # -1 = no
            self.offsetCollisionSpheres,  # -1 = no
            self.offsetPhysicsBox) = t    # -1 = no

    class FTL_3DHEADER:
        _struct = ('<7i256s', 28 + 256)
        def __init__(self, t):
            (self.numVertex,
            self.numFaces,
            self.numMaps,
            self.numGroups,
            self.numAction,
            self.numSelections,
            self.origin,
            self.name) = t
            self.name = unsafe.fixedAStringScan(self.name, 256)

    class FTL_VERTEX:
        _struct = (f'{TLVERTEX._struct[0]}6f', 32 + 24)
        def __init__(self, t):
            self.vert = TLVERTEX(t[:8])
            v = self.v = array([None]*3)
            norm = self.norm = array([None]*3)
            (v[0], v[1], v[2],
            norm[0], norm[1], norm[2]) = t[8:]
        @staticmethod
        def to(s) -> E_VERTEX:
            s.vert.color = 0xFF000000
            return E_VERTEX(
                vert = s.vert,
                v = s.v,
                norm = s.norm,
                vworld = None)

    class FTL_TEXTURE:
        _struct = ('<256s', 256)
        def __init__(self, t):
            (self.name) = t
            self.name = unsafe.fixedAStringScan(self.name, 256)
        @staticmethod
        def to(s) -> E_TEXTURE:
            name = s.name
            poly = POLY.NONE_
            if name:
                if 'NPC_' in name: poly |= POLY.LATE_MIP
                if 'nocol' in name: poly |= POLY.NOCOL
                if 'climb' in name: poly |= POLY.CLIMB # change string depending on GFX guys
                if 'fall' in name: poly |= POLY.FALL
                if 'lava' in name: poly |= POLY.LAVA
                if 'water' in name: poly |= POLY.WATER | POLY.TRANS
                elif 'spider_web' in name: poly |= POLY.WATER | POLY.TRANS
                elif '[metal]' in name: poly |= POLY.METAL
            return E_TEXTURE(
                id = 0,
                path = name,
                poly = poly)

    class FTL_FACE:
        _struct = ('<4i3Hh6f6h14f', 116)
        def __init__(self, t):
            rgb = self.rgb = array([None]*3)
            vid = self.vid = array([None]*3)
            u = self.u = array([None]*3)
            v = self.v = array([None]*3)
            ou = self.ou = array([None]*3)
            ov = self.ov = array([None]*3)
            norm = self.norm = array([None]*3)
            nrmls0 = self.nrmls0 = array([None]*3)
            nrmls1 = self.nrmls1 = array([None]*3)
            nrmls2 = self.nrmls2 = array([None]*3)
            (self.faceType, # 0 = flat, 1 = text, 2 = Double-Side
            rgb[0], rgb[1], rgb[2],
            vid[0], vid[1], vid[2],
            self.texId,
            u[0], u[1], u[2],
            v[0], v[1], v[2],
            ou[0], ou[1], ou[2],
            ov[0], ov[1], ov[2],
            self.transVal,
            norm[0], norm[1], norm[2],
            nrmls0[0], nrmls0[1], nrmls0[2], nrmls1[0], nrmls1[1], nrmls1[2], nrmls2[0], nrmls2[1], nrmls2[2],
            self.temp) = t
        @staticmethod
        def to(s) -> E_FACE:
            return E_FACE(
                faceType = s.faceType,
                texId = s.texId,
                u = s.u,
                v = s.v,
                ou = s.ou,
                ov = s.ov,
                transVal = s.transVal,
                norm = s.norm,
                nrmls = [s.nrmls0, s.nrmls1, s.nrmls2],
                temp = s.temp,
                vid = s.vid,
                color = None)

    class FTL_GROUPLIST:
        _struct = ('<256s3if', 256 + 16)
        def __init__(self, t):
            (self.name,
            self.origin,
            self.numIndex,
            self.trash, #indexes
            self.size) = t
            self.name = unsafe.fixedAStringScan(self.name, 256)
        @staticmethod
        def to(s, indexes: list[int]) -> E_GROUPLIST:
            return E_GROUPLIST(
                name = s.name,
                origin = s.origin,
                numIndex = s.numIndex,
                indexes = indexes,
                size = s.size)

    class FTL_ACTIONLIST:
        _struct = ('<256s3i', 256 + 12)
        def __init__(self, t):
            (self.name,
            self.idx, #index vertex
            self.act, #action
            self.sfx) = t #sfx
            self.name = unsafe.fixedAStringScan(self.name, 256)
        @staticmethod
        def to(s) -> E_ACTIONLIST:
            return E_ACTIONLIST(
                name = s.name,
                idx = s.idx,
                act = s.act,
                sfx = s.sfx)

    class FTL_SELECTIONS:
        _struct = ('<64s2i', 64 + 8)
        def __init__(self, t):
            (self.name,
            self.numSelected,
            self.trash) = t #selected
            self.name = unsafe.fixedAStringScan(self.name, 64)
        @staticmethod
        def to(s, selected: list[int]) -> E_SELECTIONS:
            return E_SELECTIONS(
                name = s.name,
                numSelected = s.numSelected,
                selected = selected)

    #endregion

    obj: E_3DOBJ

    def __init__(self, r: BinaryReader):
        obj = self.obj = E_3DOBJ()
        magic = r.readUInt32()
        if magic != Binary_Ftl._FTL_MAGIC: raise Exception(f"Invalid FTL magic: '{magic}'.")
        version = r.readSingle()
        if version != Binary_Ftl._FTL_VERSION: raise Exception(f"Invalid FLT version: '{version}'.")
        r.skip(512) # skip checksum
        header = r.readS(Binary_Ftl.FTL_HEADER)

        # Check For & Load 3D Data
        if header.offset3Ddata != -1:
            r.seek(header.offset3Ddata)
            s = r.readS(Binary_Ftl.FTL_3DHEADER)
            obj.numVertex = s.numVertex
            obj.numFaces = s.numFaces
            obj.numMaps = s.numMaps
            obj.numGroups = s.numGroups
            obj.numAction = s.numAction
            obj.numSelections = s.numSelections
            obj.origin = s.origin
            obj.file = s.name
            obj.vertexs = [Binary_Ftl.FTL_VERTEX.to(z) for z in r.readSArray(Binary_Ftl.FTL_VERTEX, s.numVertex)] if s.numVertex > 0 else None; obj.point0 = obj.vertexs[obj.origin].v if s.numVertex > 0 else None
            obj.faces = [Binary_Ftl.FTL_FACE.to(z) for z in r.readSArray(Binary_Ftl.FTL_FACE, s.numFaces)] if s.numFaces > 0 else None
            obj.textures = [Binary_Ftl.FTL_TEXTURE.to(z) for z in r.readSEach(Binary_Ftl.FTL_TEXTURE, s.numMaps)] if s.numMaps > 0 else None
            obj.groups = [Binary_Ftl.FTL_GROUPLIST.to(z, r.readPArray(None, 'i', z.numIndex) if z.numIndex > 0 else None) for z in r.readSEach(Binary_Ftl.FTL_GROUPLIST, s.numGroups)] if s.numGroups > 0 else None
            obj.actions = [Binary_Ftl.FTL_ACTIONLIST.to(z) for z in r.readSEach(Binary_Ftl.FTL_ACTIONLIST, s.numAction)] if s.numAction > 0 else None
            obj.selections = [Binary_Ftl.FTL_SELECTIONS.to(z, r.readPArray(None, 'i', z.numSelected)) for z in r.readSEach(Binary_Ftl.FTL_SELECTIONS, s.numSelections)] if s.numSelections > 0 else None

        # collision spheres
        if header.offsetCollisionSpheres != -1:
            r.seek(header.offsetCollisionSpheres)
            obj.spheres = r.readL32SArray(COLLISION_SPHERE)

        # progressive data
        if header.offsetProgressiveData != -1:
            r.seek(header.offsetProgressiveData)
            numVertex = r.readInt32()
            r.skip(PROGRESSIVE_DATA.SIZEOF * numVertex)

        # clothes data
        if header.offsetClothesData != -1:
            r.seek(header.offsetClothesData)
            numCvert = r.readInt32(); numSprings = r.readInt32()
            obj.cdata = CLOTHES_DATA(
                cvert = r.readSArray(CLOTHESVERTEX, numCvert),
                springs = r.readSArray(E_SPRINGS, numSprings))
        
        # process
        obj._centerObjectCoordinates()
        obj._createCedricData()
        obj._precomputeFastAccess()

    def writeToStream(self, stream: object): return DesSer.serialize(self, stream)
    def __repr__(self): return DesSer.serialize(self)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
        MetaInfo('FTL', items = [
            MetaInfo(f'Obj: {self.obj}')
            ])
        ]

#endregion

#region Binary_Fts

# Binary_Fts

_MAX_BKGX = 160; _MAX_BKGZ = 160; _BKG_SIZX = 100; _BKG_SIZZ = 100

class Binary_Fts(IHaveMetaInfo, IWriteToStream):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Fts(r)

    #region Headers

    class ANCHOR_DATA:
        pos: Vector3
        numLinked: int
        flags: int
        linked: list[int]
        radius: float
        height: float

    class E_BKG_INFO:
        treat: int
        nothing: bool
        numPoly: int
        numIAnchors: int
        numPolyin: int
        frustrumMinY: float
        frustrumMaxY: float
        polydata: list[E_POLY]
        # polyin: list[list[E_POLY]]
        ianchors: list[int] # index on anchors list
        flags: int
        tileMinY: float
        tileMaxY: float

    class E_SMINMAX:
        min: int
        max: int

    class F_BKG_DATA:
        treat: int
        nothing: int
        numPoly: int
        numIAnchors: int
        numPolyin: int
        flags: int
        frustrumMinY: float
        frustrumMaxY: float
        polydata: list[E_POLY]
        polyin: list[list[E_POLY]]
        ianchors: list[int] # index on anchors list

    class E_BACKGROUND:
        fastdata: 'F_BKG_DATA'
        exist: int = 1
        xsize: int
        zsize: int
        xdiv: int
        zdiv: int
        xmul: float
        zmul: float
        backg: list['E_BKG_INFO']
        ambient: Vector3
        ambient255: Vector3
        minMax: list['E_SMINMAX']
        numAnchors: int
        anchors: list['ANCHOR_DATA']
        name: str
        def __init__(self, sx: int=_MAX_BKGX, sz: int=_MAX_BKGZ, xdiv: int=_BKG_SIZX, zdiv: int=_BKG_SIZZ):
            self.fastdata = zeros((_MAX_BKGX, _MAX_BKGZ))
            self.xsize = sx
            self.zsize = sz
            if xdiv < 0: xdiv = 1
            if zdiv < 0: zdiv = 1
            self.xdiv = xdiv
            self.zdiv = zdiv
            self.xmul = 1. / xdiv
            self.zmul = 1. / zdiv
            self.backg = [Binary_Fts.E_BKG_INFO() for _ in range(sx * sz)]
            for i in range(len(self.backg)): self.backg[i].nothing = True
            self.minMax = [Binary_Fts.E_SMINMAX() for _ in range(sz)]
            for i in range(len(self.minMax)): self.minMax[i].min = 9999; self.minMax[i].max = -1

    _FTS_VERSION = 0.141

    class FTS_HEADER:
        _struct = ('<256sifi3i', 256 + 24)
        def __init__(self, t):
            pad = self.pad = [0]*3
            (self.path,
            self.count,
            self.version,
            self.compressedsize,
            pad[0], pad[1], pad[2]) = t
            self.path = unsafe.fixedAStringScan(self.path, 256)
            self.version = round(self.version, 7)

    class FTS_HEADER2:
        _struct = ('<256s', 256)
        def __init__(self, t):
            (self.path) = t
            self.path = unsafe.fixedAStringScan(self.path, 256)

    class F_VERTEX:
        def __init__(self):
            self.sy = 0
            self.ssx = 0
            self.ssz = 0
            self.stu = 0
            self.stv = 0

    class F_POLY:
        _struct = ('<20fi20fi2h', 172)
        def __init__(self, t):
            v0 = self.v0 = Binary_Fts.F_VERTEX(); v1 = self.v1 = Binary_Fts.F_VERTEX(); v2 = self.v2 = Binary_Fts.F_VERTEX(); v3 = self.v3 = Binary_Fts.F_VERTEX()
            norm = self.norm = array([None]*3); norm2 = self.norm2 = array([None]*3)
            nrml0 = self.nrml0 = array([None]*3); nrml1 = self.nrml1 = array([None]*3); nrml2 = self.nrml2 = array([None]*3); nrml3 = self.nrml3 = array([None]*3)
            (v0.sy, v0.ssx, v0.ssz, v0.stu, v0.stv, v1.sy, v1.ssx, v1.ssz, v1.stu, v1.stv, v2.sy, v2.ssx, v2.ssz, v2.stu, v2.stv, v3.sy, v3.ssx, v3.ssz, v3.stu, v3.stv,
            self.texPtr,
            norm[0], norm[1], norm[2], norm2[0], norm2[1], norm2[2],
            nrml0[0], nrml0[1], nrml0[2], nrml1[0], nrml1[1], nrml1[2], nrml2[0], nrml2[1], nrml2[2], nrml3[0], nrml3[1], nrml3[2],
            self.transVal,
            self.area,
            self.type,
            self.room,
            self.paddy) = t
            self.type = POLY(self.type)
        @staticmethod
        def to(s, textures: list[E_TEXTURE], bkg: 'E_BACKGROUND') -> E_POLY:
            @staticmethod
            def declareEGInfo(bkg: Binary_Fts.E_BACKGROUND, x: float, y: float, z: float) -> None:
                posx = int(x * bkg.xmul)
                if posx < 0: return
                elif posx >= bkg.xsize: return
                posz = int(z * bkg.zmul)
                if posz < 0: return
                elif posz >= bkg.zsize: return
                eg = bkg.backg[posx + posz * bkg.xsize]
                eg.nothing = False

            texPtr = s.texPtr
            t = E_POLY(
                room = s.room,
                area = s.area,
                norm = s.norm, norm2 = s.norm2,
                nrml = [s.nrml0, s.nrml1, s.nrml2, s.nrml3],
                tex = next((x for x in textures if x.id == texPtr), None) if texPtr != 0 else None,
                transVal = s.transVal,
                type = s.type,
                v = [
                    TLVERTEX(color = 0xFFFFFFFF, rhw = 1., specular = 1, s = array([s.v0.ssx, s.v0.sy, s.v0.ssz]), t = array([s.v0.stu, s.v0.stv])),
                    TLVERTEX(color = 0xFFFFFFFF, rhw = 1., specular = 1, s = array([s.v1.ssx, s.v1.sy, s.v1.ssz]), t = array([s.v1.stu, s.v1.stv])),
                    TLVERTEX(color = 0xFFFFFFFF, rhw = 1., specular = 1, s = array([s.v2.ssx, s.v2.sy, s.v2.ssz]), t = array([s.v2.stu, s.v2.stv])),
                    TLVERTEX(color = 0xFFFFFFFF, rhw = 1., specular = 1, s = array([s.v3.ssx, s.v3.sy, s.v3.ssz]), t = array([s.v3.stu, s.v3.stv]))],
                tv = None,
                center = None,
                min = None, max = None
            )

            # clone v
            t.tv = copy.deepcopy(t.v)
            for kk in range(4): t.tv[kk].color = 0xFF000000

            # re-center
            if (s.type & POLY.QUAD) != 0: to = 4; div = 0.25
            else: to = 3; div = 0.333333333333
            t.center = array([0., 0., 0.])
            for h in range(to):
                t.center += t.v[h].s
                if h != 0:
                    t.max[0] = max(t.max[0], t.v[h].s[0]); t.min[0] = min(t.min[0], t.v[h].s[0])
                    t.max[1] = max(t.max[1], t.v[h].s[1]); t.min[1] = min(t.min[1], t.v[h].s[1])
                    t.max[2] = max(t.max[2], t.v[h].s[2]); t.min[2] = min(t.min[2], t.v[h].s[2])
                else: t.min = t.max = t.v[0].s
            t.center *= div

            # distance
            dist = 0.
            for h in range(to): dist = max(dist, linalg.norm(t.v[h].s - t.center))
            t.v[0].rhw = dist

            # declare
            declareEGInfo(bkg, t.center[0], t.center[1], t.center[2])
            declareEGInfo(bkg, t.v[0].s[0], t.v[0].s[1], t.v[0].s[2])
            declareEGInfo(bkg, t.v[1].s[0], t.v[1].s[1], t.v[1].s[2])
            declareEGInfo(bkg, t.v[2].s[0], t.v[2].s[1], t.v[2].s[2])
            if (s.type & POLY.QUAD) != 0: declareEGInfo(bkg, t.v[3].s[0], t.v[3].s[1], t.v[3].s[2])
            return t

    class F_SCENE_HEADER:
        _struct = ('<f5i6f2i', 56)
        def __init__(self, t):
            playerPos = self.playerPos = array([None]*3)
            mscenePos = self.mscenePos = array([None]*3)
            (self.version,
            self.sizeX,
            self.sizeZ,
            self.numTextures,
            self.numPolys,
            self.numAnchors,
            playerPos[0], playerPos[1], playerPos[2],
            mscenePos[0], mscenePos[1], mscenePos[2],
            self.numPortals,
            self.numRooms) = t
            self.version = round(self.version, 7)

    class F_TEXTURE_CONTAINER:
        _struct = ('<2i256s', 8 + 256)
        def __init__(self, t):
            (self.tcPtr,
            self.tempPtr,
            self.fic) = t
            self.fic = unsafe.fixedAStringScan(self.fic, 256)
        @staticmethod
        def to(s) -> E_TEXTURE:
            return E_TEXTURE(
                id = s.tcPtr,
                path = s.fic)

    class F_ANCHOR_DATA:
        _struct = ('<5f2h', 24)
        def __init__(self, t):
            pos = self.pos = array([None]*3)
            (pos[0], pos[1], pos[2],
            self.radius,
            self.height,
            self.numLinked,
            self.flags) = t

    class F_SCENE_INFO:
        _struct = ('<2I', 8)
        def __init__(self, t):
            (self.numPoly,
            self.numIAnchors) = t

    class ROOM_DIST_DATA:
        _struct = ('<7f', 28)
        def __init__(self, t):
            startPos = self.startPos = array([None]*3)
            endPos = self.endPos = array([None]*3)
            (self.distance,
            startPos[0], startPos[1], startPos[2],
            endPos[0], endPos[1], endPos[2]) = t

    class F_LEVEL:
        playerPos: Vector3 
        mscenePos: Vector3
        textures: list[E_TEXTURE]
        backg: list['E_BKG_INFO']
        portals: E_PORTAL_DATA
        numRoomDistance: int
        roomDistance: list['ROOM_DIST_DATA']

    #endregion

    level: F_LEVEL
    bkg: E_BACKGROUND

    def __init__(self, r: BinaryReader):
        @staticmethod
        def setRoomDistance(level: Binary_Fts.F_LEVEL, i: int, j: int, rd: Binary_Fts.ROOM_DIST_DATA) -> None:
            if i < 0 or j < 0 or i >= level.numRoomDistance or j >= level.numRoomDistance or level.roomDistance == None: return
            level.roomDistance[i + j * level.numRoomDistance] = rd

        header = r.readS(Binary_Fts.FTS_HEADER)
        if header.version != Binary_Fts._FTS_VERSION: raise Exception('BAD MAGIC')
        if header.count > 0:
            count = 0
            while count < header.count:
                r.readS(Binary_Fts.FTS_HEADER2)
                r.skip(512) # skip check
                count += 1
                if count > 60: raise Exception('BAD HEADER')
        self.level = Binary_Fts.F_LEVEL()
        self.bkg = Binary_Fts.E_BACKGROUND()
        s = BytesIO(decompressBlast(r, r.length - r.tell(), header.compressedsize))
        with BinaryReader(s) as r2:
            # read
            fsh = r2.readS(Binary_Fts.F_SCENE_HEADER)
            if fsh.version != Binary_Fts._FTS_VERSION: raise Exception('BAD MAGIC')
            if fsh.sizeX != self.bkg.xsize: raise Exception('BAD HEADER')
            if fsh.sizeZ != self.bkg.zsize: raise Exception('BAD HEADER')
            self.level.playerPos = fsh.playerPos
            self.level.mscenePos = fsh.mscenePos
            # log.info(f'Header2: {r2.tell()}, 24')
            
            # textures
            textures = self.level.textures = [Binary_Fts.F_TEXTURE_CONTAINER.to(z) for z in r2.readSArray(Binary_Fts.F_TEXTURE_CONTAINER, fsh.numTextures)]
            # log.info(f'Texture: {r2.tell()}')

            # backg
            backg = self.bkg.backg
            for j in range(fsh.sizeZ):
                for i in range(fsh.sizeX):
                    bi = backg[(i + j * fsh.sizeX)]
                    fsi = r2.readS(Binary_Fts.F_SCENE_INFO)
                    #if fsi.numPoly > 0: log.info(f"F[{j},{i}]: {r2.tell()}, {fsi.numPoly}, {fsi.numIAnchors}')
                    bi.numIAnchors = fsi.numIAnchors
                    bi.numPoly = fsi.numPoly
                    bi.polydata = [Binary_Fts.F_POLY.to(z, textures, self.bkg) for z in r2.readSArray(Binary_Fts.F_POLY, fsi.numPoly)] if fsi.numPoly > 0 else None
                    bi.treat = 0
                    bi.nothing = fsi.numPoly == 0
                    bi.frustrumMaxY = -99999999.
                    bi.frustrumMinY = 99999999.
                    bi.ianchors = None if fsi.numIAnchors <= 0 else r2.readPArray(None, 'i', fsi.numIAnchors)
            #log.info(f'Background: {r2.Tell():x}')

            # anchors
            self.bkg.numAnchors = fsh.numAnchors
            anchors = self.bkg.anchors = [Binary_Fts.ANCHOR_DATA() for _ in range(fsh.numAnchors)] if fsh.numAnchors > 0 else None
            for i in range(fsh.numAnchors):
                a = anchors[i]
                fad = r2.readS(Binary_Fts.F_ANCHOR_DATA)
                a.flags = fad.flags
                a.pos = fad.pos
                a.numLinked = fad.numLinked
                a.height = fad.height
                a.radius = fad.radius
                a.linked = r2.readPArray(None, 'i', fad.numLinked) if fad.numLinked > 0 else None
            #log.info(f'Anchors: {r2.tell()}')

            # rooms
            portals: E_PORTAL_DATA = None
            if fsh.numRooms > 0:
                portals = self.level.portals = E_PORTAL_DATA(
                    numRooms = fsh.numRooms,
                    room = [None]*(fsh.numRooms + 1),
                    numTotal = fsh.numPortals,
                    portals = [E_SAVE_PORTALS.to(z) for z in r2.readSArray(E_SAVE_PORTALS, fsh.numPortals)])
                for i in range(portals.numRooms + 1):
                    x = r2.readS(E_SAVE_ROOM_DATA)
                    portals.room[i] = E_ROOM_DATA(
                        numPortals = x.numPortals,
                        numPolys = x.numPolys,
                        portals = r2.readPArray(None, 'i', x.numPortals) if x.numPortals > 0 else None,
                        epData = r2.readSArray(EP_DATA, x.numPolys) if x.numPolys > 0 else None)
            #log.info(f'Portals: {r2.tell()}')

            if portals:
                numRoomDistance = self.level.numRoomDistance = portals.numRooms + 1
                self.level.roomDistance = [Binary_Fts.ROOM_DIST_DATA((0.,)*7) for _ in range(numRoomDistance * numRoomDistance)]
                for n in range(numRoomDistance):
                    for m in range(numRoomDistance):
                        setRoomDistance(self.level, m, n, r2.readS(Binary_Fts.ROOM_DIST_DATA))
            else: self.level.numRoomDistance = 0; self.level.roomDistance = None
            #log.info(f'RoomDistance: {r2.tell()}')
        self.level.backg = self.bkg.backg

    def writeToStream(self, stream: object): return DesSer.serialize(self, stream)
    def __repr__(self): return DesSer.serialize(self)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self))
        ]

#endregion

#region Binary_Tea

# https://github.com/OpenSourcedGames/Arx-Fatalis/blob/master/Sources/EERIE/EERIEobject.cpp#L264

_DIV24 = 0.0416666666666666666667

def _i16(v: int) -> int:
    v &= 0xFFFF
    return v - 0x10000 if v & 0x8000 else v

def _getTimeBetweenKeyFrames(ea: E_ANIM, f1: int, f2: int) -> float:
    if ea is None: return 0
    if f1 < 0: return 0
    if f1 > ea.nbKeyFrames - 1: return 0
    if f2 < 0: return 0
    if f2 > ea.nbKeyFrames - 1: return 0
    time = 0.
    for kk in range(f1 + 1, f2 + 1): time += ea.frames[kk].time
    return time

class Binary_Tea(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Tea(r)

    class THEA_HEADER:
        _struct = ('<20sI256s3i', 292)
        def __init__(self, t):
            (self.identity, self.version, self.animName, self.nbFrames, self.nbGroups, self.nbKeyFrames) = t
            self.identity = unsafe.fixedAStringScan(self.identity, 20)
            self.animName = unsafe.fixedAStringScan(self.animName, 256)

    class THEA_KEYFRAME:
        _struct = ('<8i', 32)
        def __init__(self, t):
            (self.numFrame, self.flagFrame, self.masterKeyFrame, self.keyFrame, self.keyMove, self.keyOrient, self.keyMorph, self.timeFrame) = t

    class THEA_KEYFRAME_2015:
        _struct = ('<2i256s6i', 288)
        def __init__(self, t):
            (self.numFrame, self.flagFrame, self.infoFrame, self.masterKeyFrame, self.keyFrame, self.keyMove, self.keyOrient, self.keyMorph, self.timeFrame) = t
            self.infoFrame = unsafe.fixedAStringScan(self.infoFrame, 256)

    class THEA_KEYMOVE:
        _struct = ('<3f', 12)
        def __init__(self, t):
            (self.x, self.y, self.z) = t

    # on disk w, x, y, z. quaternion() stores w first
    class ArxQuat:
        _struct = ('<4f', 16)
        def __init__(self, t):
            (self.w, self.x, self.y, self.z) = t

    class THEO_GROUPANIM:
        _struct = ('<i8s4f3f3f', 52)
        def __init__(self, t):
            (self.keyGroup, self.angle, self.quatW, self.quatX, self.quatY, self.quatZ, tx, ty, tz, zx, zy, zz) = t
            self.translate = array([tx, ty, tz])
            self.zoom = array([zx, zy, zz])

    class THEA_SAMPLE:
        _struct = ('<256si', 260)
        def __init__(self, t):
            (self.sampleName, self.sampleSize) = t
            self.sampleName = unsafe.fixedAStringScan(self.sampleName, 256)

    def __init__(self, r: BinaryReader):
        th = r.readS(Binary_Tea.THEA_HEADER)
        if th.version < 2014: raise Exception(f'Invalid TEA Version: {th.version}')
        self.name = th.animName
        self.version = th.version
        eerie = self.anim = E_ANIM()
        eerie.nbGroups = th.nbGroups
        eerie.nbKeyFrames = th.nbKeyFrames
        eerie.frames = [E_FRAME() for _ in range(th.nbKeyFrames)]
        eerie.groups = [E_GROUP() for _ in range(th.nbKeyFrames * th.nbGroups)]
        eerie.voidGroups = [0] * th.nbGroups
        for i in range(th.nbKeyFrames):
            if th.version >= 2015: tkf = r.readS(Binary_Tea.THEA_KEYFRAME_2015)
            else:
                tk = r.readS(Binary_Tea.THEA_KEYFRAME)
                tkf = Binary_Tea.THEA_KEYFRAME_2015((tk.numFrame, tk.flagFrame, bytes(256), tk.masterKeyFrame, tk.keyFrame, tk.keyMove, tk.keyOrient, tk.keyMorph, tk.timeFrame))
            fr = eerie.frames[i]
            fr.masterKeyFrame = tkf.masterKeyFrame
            fr.numFrame = tkf.numFrame
            fr.fRotate = _i16(tkf.keyOrient)
            fr.fTranslate = _i16(tkf.keyMove)
            tkf.timeFrame = tkf.numFrame * 1000 # file time_frame is discarded
            fr.time = tkf.timeFrame * _DIV24
            eerie.animTime += tkf.timeFrame
            fr.flag = tkf.flagFrame
            if tkf.keyMove == 1:
                tkm = r.readS(Binary_Tea.THEA_KEYMOVE)
                fr.translate = array([tkm.x, tkm.y, tkm.z])
            if tkf.keyOrient == 1:
                r.skip(8) # THEO_ANGLE
                quat = r.readS(Binary_Tea.ArxQuat)
                fr.quat = quaternion(quat.w, quat.x, quat.y, quat.z)
            if tkf.keyMorph == 1: r.skip(16) # THEA_MORPH
            for j in range(th.nbGroups):
                tga = r.readS(Binary_Tea.THEO_GROUPANIM)
                eg = eerie.groups[j + i * th.nbGroups]
                eg.key = tga.keyGroup
                eg.quat = quaternion(tga.quatW, tga.quatX, tga.quatY, tga.quatZ)
                eg.translate = tga.translate
                eg.zoom = tga.zoom
            numSample = r.readInt32()
            fr.sample = -1
            if numSample != -1:
                ts = r.readS(Binary_Tea.THEA_SAMPLE)
                r.skip(ts.sampleSize)
                fr.sampleName = ts.sampleName
            r.readInt32() # num_sfx, discarded
        for i in range(th.nbKeyFrames):
            if not eerie.frames[i].fTranslate:
                k = i
                while k >= 0 and not eerie.frames[k].fTranslate: k -= 1
                j = i
                while j < th.nbKeyFrames and not eerie.frames[j].fTranslate: j += 1
                if j < th.nbKeyFrames and k >= 0:
                    r1 = _getTimeBetweenKeyFrames(eerie, k, i)
                    r2 = _getTimeBetweenKeyFrames(eerie, i, j)
                    tot = float(array(1.) / (r1 + r2))
                    r1 *= tot; r2 *= tot
                    eerie.frames[i].translate = eerie.frames[j].translate * r1 + eerie.frames[k].translate * r2
            if not eerie.frames[i].fRotate:
                k = i
                while k >= 0 and not eerie.frames[k].fRotate: k -= 1
                j = i
                while j < th.nbKeyFrames and not eerie.frames[j].fRotate: j += 1
                if j < th.nbKeyFrames and k >= 0:
                    r1 = _getTimeBetweenKeyFrames(eerie, k, i)
                    r2 = _getTimeBetweenKeyFrames(eerie, i, j)
                    tot = float(array(1.) / (r1 + r2))
                    r1 *= tot; r2 *= tot
                    qj = eerie.frames[j].quat; qk = eerie.frames[k].quat
                    eerie.frames[i].quat = quaternion(qj.w * r1 + qk.w * r2, qj.x * r1 + qk.x * r2, qj.y * r1 + qk.y * r2, qj.z * r1 + qk.z * r2)
        for i in range(th.nbKeyFrames):
            eerie.frames[i].fTranslate = 1
            eerie.frames[i].fRotate = 1
        for i in range(eerie.nbGroups):
            voidd = 1
            for j in range(eerie.nbKeyFrames):
                g = eerie.groups[i + j * eerie.nbGroups]
                if (g.quat.x != 0. or g.quat.y != 0. or g.quat.z != 0. or g.quat.w != 1.
                    or g.translate[0] != 0. or g.translate[1] != 0. or g.translate[2] != 0.
                    or g.zoom[0] != 0. or g.zoom[1] != 0. or g.zoom[2] != 0.):
                    voidd = 0
                    break
            if voidd: eerie.voidGroups[i] = 1
        eerie.animTime = float(th.nbFrames) * 1000. * _DIV24
        if eerie.animTime < 1: eerie.animTime = 1

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
        MetaInfo('TEA', items = [
            MetaInfo(f'Anim: {self.anim}')
            ])
        ]

#endregion

def _readZ(r: BinaryReader) -> str:
    s = ''
    b = r.readByte()
    while b != 0: s += chr(b); b = r.readByte()
    return s

def _readFixed(r: BinaryReader, n: int) -> str:
    b = r.readBytes(n)
    z = b.find(0)
    if z < 0: z = len(b)
    return b[:z].decode('latin1')

def _readVec(r: BinaryReader) -> Vector3: return array([r.readSingle(), r.readSingle(), r.readSingle()])

# decompressBlast needs a fixed output size and raises "blast error: 1" when the buffer is short.
# C# grows a MemoryStream. Retry, then keep only the bytes blast stored.
class _BlastOut(bytearray):
    def __init__(self, n: int):
        super().__init__(n)
        self.written = 0
    def __setitem__(self, key, value):
        super().__setitem__(key, value)
        stop = key.stop if isinstance(key, slice) else None
        if stop is not None and stop > self.written: self.written = stop

def _blastRest(data: bytes) -> bytes:
    from gamex._LIB.compression.blast import Blast
    n = len(data)
    err = None
    for mul in (2, 4, 8, 16):
        try:
            out = _BlastOut(n * mul)
            Blast().decompress(data, out)
            return bytes(out[:out.written])
        except Exception as e:
            err = e
            if str(e) != 'blast error: 1': raise
    raise err

#region Binary_Cin

# https://github.com/arx/ArxLibertatis/blob/master/src/cinematic/CinematicLoad.cpp
# https://github.com/arx/ArxLibertatis/blob/ArxFatalis-1.21/Sources/DANAE/ARX_C_loadsave.cpp

class Binary_Cin(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Cin(r)

    Version175 = (1 << 16) | 75
    Version176 = (1 << 16) | 76

    class C_BITMAP:
        def __init__(self, scale: int, path: str): self.scale = scale; self.path = path

    class C_SOUND:
        def __init__(self, id: int, path: str): self.id = id; self.path = path

    class C_LIGHT:
        pos: Vector3
        color: Vector3
        fallin: float
        fallout: float
        intensity: float
        intensiternd: float

    class C_KEY:
        frame: int
        numBitmap: int
        fx: int
        typeInterp: int
        force: int
        pos: Vector3
        angZ: float
        color: int
        colorD: int
        colorF: int
        speed: float
        light: 'Binary_Cin.C_LIGHT'
        posGrille: Vector3
        angZGrille: float
        speedTrack: float
        idSound: list[int]

    @staticmethod
    def _readLight(r: BinaryReader) -> C_LIGHT:
        light = Binary_Cin.C_LIGHT()
        light.pos = _readVec(r)
        light.fallin = r.readSingle()
        light.fallout = r.readSingle()
        light.color = _readVec(r)
        light.intensity = r.readSingle()
        light.intensiternd = r.readSingle()
        r.readInt32(); r.readInt32()
        return light

    def __init__(self, r: BinaryReader):
        magic = _readZ(r)
        if magic != 'KFA': raise Exception(f'BAD MAGIC: {magic}')
        self.version = r.readInt32()
        if self.version != Binary_Cin.Version175 and self.version != Binary_Cin.Version176: raise Exception(f'Invalid CIN Version: {self.version}')
        _readZ(r)
        nbitmaps = r.readInt32()
        self.bitmaps = [None] * nbitmaps
        for i in range(nbitmaps): self.bitmaps[i] = Binary_Cin.C_BITMAP(r.readInt32(), _readZ(r))
        nsounds = r.readInt32()
        self.sounds = [None] * nsounds
        for i in range(nsounds):
            id = r.readInt16() if self.version >= Binary_Cin.Version176 else 0
            self.sounds[i] = Binary_Cin.C_SOUND(id, _readZ(r))
        self.startFrame = r.readInt32()
        self.endFrame = r.readInt32()
        self.currFrame = r.readSingle()
        self.fps = r.readSingle()
        self.nbKey = r.readInt32()
        self.pause = r.readInt32()
        self.keys = [None] * self.nbKey
        for i in range(self.nbKey):
            k = Binary_Cin.C_KEY()
            k.frame = r.readInt32()
            k.numBitmap = r.readInt32()
            k.fx = r.readInt32()
            k.typeInterp = r.readInt16()
            k.force = r.readInt16()
            k.pos = _readVec(r)
            k.angZ = r.readSingle()
            k.color = r.readInt32()
            k.colorD = r.readInt32()
            k.colorF = r.readInt32()
            if self.version <= Binary_Cin.Version175:
                k.idSound = [r.readInt32()]
                k.speed = r.readSingle()
                k.light = Binary_Cin._readLight(r)
                k.posGrille = _readVec(r)
                k.angZGrille = r.readSingle()
                k.speedTrack = r.readSingle()
            else:
                k.speed = r.readSingle()
                k.light = Binary_Cin._readLight(r)
                k.posGrille = _readVec(r)
                k.angZGrille = r.readSingle()
                k.speedTrack = r.readSingle()
                k.idSound = [r.readInt32() for _ in range(16)]
            self.keys[i] = k

    def __repr__(self): return f'KFA {self.version} bitmaps={len(self.bitmaps)} sounds={len(self.sounds)} keys={self.nbKey}'

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = 'Name', value = self)),
        MetaInfo('CIN', items = [
            MetaInfo(f'Version: {self.version}'),
            MetaInfo(f'Bitmaps: {len(self.bitmaps)}'),
            MetaInfo(f'Sounds: {len(self.sounds)}'),
            MetaInfo(f'Keys: {self.nbKey}'),
            ])
        ]

#endregion

#region Binary_Flt

# https://github.com/arx/ArxLibertatis/blob/master/src/scene/LoadLevel.cpp
# https://github.com/arx/ArxLibertatis/blob/master/src/scene/LevelFormat.h

class Binary_Flt(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Flt(r)

    class L_LIGHT:
        pos: Vector3
        rgb: Vector3
        exFlicker: Vector3
        fallstart: float
        fallend: float
        intensity: float
        i: float
        exRadius: float
        exFrequency: float
        exSize: float
        exSpeed: float
        exFlaresize: float
        extras: int

    def __init__(self, r: BinaryReader):
        raw = _blastRest(r.readBytes(r.length - r.tell()))
        with BinaryReader(BytesIO(raw)) as r2:
            self.version = r2.readSingle()
            self.ident = _readFixed(r2, 16)
            if self.ident != 'DANAE_LLH_FILE': raise Exception(f'BAD MAGIC: {self.ident}')
            self.lastUser = _readFixed(r2, 256)
            self.time = r2.readInt32()
            nbLights = r2.readInt32()
            self.nbShadow = r2.readInt32()
            self.nbIgnored = r2.readInt32()
            self.nbBkg = r2.readInt32()
            r2.skip(256 * 4 + 256 * 4 + 4096 + 256 * 4)
            self.lights = [None] * nbLights
            for i in range(nbLights):
                light = Binary_Flt.L_LIGHT()
                light.pos = _readVec(r2)
                light.rgb = _readVec(r2)
                light.fallstart = r2.readSingle()
                light.fallend = r2.readSingle()
                light.intensity = r2.readSingle()
                light.i = r2.readSingle()
                light.exFlicker = _readVec(r2)
                light.exRadius = r2.readSingle()
                light.exFrequency = r2.readSingle()
                light.exSize = r2.readSingle()
                light.exSpeed = r2.readSingle()
                light.exFlaresize = r2.readSingle()
                r2.skip(96)
                light.extras = r2.readInt32()
                r2.skip(124)
                self.lights[i] = light
            nbValues = r2.readInt32()
            self.viewMode = r2.readInt32()
            self.modeLight = r2.readInt32()
            r2.readInt32()
            remain = r2.length - r2.tell()
            self.colors = [0] * nbValues
            if remain == nbValues * 4:
                b = r2.readBytes(remain)
                self.colors = [int.from_bytes(b[i:i + 4], 'little') for i in range(0, remain, 4)]
            elif remain == nbValues * 12:
                for i in range(nbValues):
                    rr = r2.readInt32(); gg = r2.readInt32(); bb = r2.readInt32()
                    self.colors[i] = (bb & 255) | ((gg & 255) << 8) | ((rr & 255) << 16) | (255 << 24)
            else: raise Exception('BAD LIGHTING')

    def __repr__(self): return f'{self.ident} {self.version} lights={len(self.lights)} colors={len(self.colors)}'

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = 'Name', value = self)),
        MetaInfo('LLF', items = [
            MetaInfo(f'Version: {self.version}'),
            MetaInfo(f'Lights: {len(self.lights)}'),
            MetaInfo(f'Colors: {len(self.colors)}'),
            ])
        ]

#endregion

#region Binary_Teo

# https://github.com/arx/ArxLibertatis/blob/1.1.2/src/scene/Object.cpp TheoToEerie
# https://github.com/arx/ArxLibertatis/blob/1.1.2/src/scene/ObjectFormat.h

class Binary_Teo(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Teo(r)

    VersionMin = 3003
    VersionMax = 3011
    THEO_ROTCONVERT = 0.087890625

    class T_MAP:
        def __init__(self, name: str): self.name = name

    class T_VERTEX:
        def __init__(self, pos: Vector3): self.pos = pos

    class T_FACE:
        index1: int
        index2: int
        index3: int
        numMap: int
        isMap: int
        doubleSide: int
        u1: int
        v1: int
        u2: int
        v2: int
        u3: int
        v3: int
        trans: float

    class T_GROUP:
        origin: int
        indexes: list[int]
        name: str

    class T_ACTION:
        name: str
        vertIndex: int
        action: int
        numSfx: int

    class T_SELECTED:
        name: str
        indexes: list[int]

    def __init__(self, r: BinaryReader):
        self.identity = _readFixed(r, 17)
        self.version = r.readUInt32()
        self.mapsSeek = r.readInt32()
        self.objectSeek = r.readInt32()
        self.nbMaps = r.readInt32()
        self.typeWrite = r.readInt32()
        if self.identity != 'Theo Object File': raise Exception(f'BAD MAGIC: {self.identity}')
        if self.version < Binary_Teo.VersionMin or self.version > Binary_Teo.VersionMax:
            self.maps = self.vertexs = self.faces = self.groups = self.actions = self.selections = None
            self.pos = array([0., 0., 0.])
            self.angle = array([0., 0., 0.])
            self.quat = quaternion(0., 0., 0., 0.)
            self.origin = 0
            return
        self.maps = [None] * self.nbMaps
        for i in range(self.nbMaps):
            if self.typeWrite == 0:
                self.maps[i] = Binary_Teo.T_MAP(_readFixed(r, 256))
                r.skip(40)
            elif (self.typeWrite & 1) != 0 or (self.typeWrite & 2) != 0:
                self.maps[i] = Binary_Teo.T_MAP(_readFixed(r, 256))
                r.skip(24 if self.version >= 3008 else 20)
        r.seek(self.objectSeek)
        vertexSeek = r.readInt32()
        actionSeek = r.readInt32()
        r.readInt32()
        facesSeek = r.readInt32()
        extrasSeek = r.readInt32()
        groupsSeek = r.readInt32()
        nbVertex = r.readInt32()
        nbAction = r.readInt32()
        r.readInt32()
        nbFaces = r.readInt32()
        nbGroups = r.readInt32()
        r.readUInt32()
        r.seek(vertexSeek)
        self.vertexs = [None] * nbVertex
        for i in range(nbVertex):
            self.vertexs[i] = Binary_Teo.T_VERTEX(_readVec(r))
            r.skip(12)
        r.seek(facesSeek)
        self.faces = [None] * nbFaces
        for i in range(nbFaces):
            r.readUInt32()
            face = Binary_Teo.T_FACE()
            face.index1 = r.readInt32(); face.index2 = r.readInt32(); face.index3 = r.readInt32(); face.isMap = r.readInt32()
            face.u1 = _i16(r.readInt32()); face.v1 = _i16(r.readInt32())
            face.u2 = _i16(r.readInt32()); face.v2 = _i16(r.readInt32())
            face.u3 = _i16(r.readInt32()); face.v3 = _i16(r.readInt32())
            r.readInt32()
            face.numMap = r.readInt32()
            r.skip(16 + 4 + 4 + 4 + 36)
            face.doubleSide = r.readInt32()
            if self.version >= 3006: r.readInt32()
            r.readInt32()
            face.trans = r.readSingle()
            self.faces[i] = face
        r.seek(groupsSeek)
        self.groups = [None] * nbGroups
        for i in range(nbGroups):
            origin = r.readInt32()
            if self.version >= 3011: r.skip(40)
            n = r.readInt32()
            idx = [r.readInt32() for _ in range(n)]
            self.groups[i] = Binary_Teo.T_GROUP()
            self.groups[i].origin = origin
            self.groups[i].indexes = idx
            self.groups[i].name = _readFixed(r, 256)
        nbSelected = r.readInt32()
        self.selections = [None] * nbSelected
        for i in range(nbSelected):
            name = _readFixed(r, 256)
            n = r.readInt32()
            sel = Binary_Teo.T_SELECTED()
            sel.name = name
            sel.indexes = [r.readInt32() for _ in range(n)]
            self.selections[i] = sel
        r.seek(actionSeek)
        self.actions = [None] * nbAction
        for i in range(nbAction):
            act = Binary_Teo.T_ACTION()
            act.name = _readFixed(r, 256)
            act.vertIndex = r.readInt32()
            act.action = r.readInt32()
            act.numSfx = r.readInt32()
            self.actions[i] = act
        r.seek(extrasSeek + 4)
        alpha = r.readInt32(); beta = r.readInt32(); gamma = r.readInt32()
        self.angle = array([(alpha & 0xfff) * Binary_Teo.THEO_ROTCONVERT, (beta & 0xfff) * Binary_Teo.THEO_ROTCONVERT, (gamma & 0xfff) * Binary_Teo.THEO_ROTCONVERT])
        self.quat = quaternion(0., 0., 0., 0.)
        if self.version >= 3005:
            w = r.readSingle(); x = r.readSingle(); y = r.readSingle(); z = r.readSingle()
            self.quat = quaternion(w, x, y, z)
        self.pos = _readVec(r)
        self.origin = r.readInt32()

    def __repr__(self): return f'{self.identity} {self.version} maps={self.nbMaps} vertexs={0 if self.vertexs is None else len(self.vertexs)} faces={0 if self.faces is None else len(self.faces)}'

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = 'Name', value = self)),
        MetaInfo('TEO', items = [
            MetaInfo(f'Version: {self.version}'),
            MetaInfo(f'Maps: {self.nbMaps}'),
            MetaInfo(f'Vertexs: {0 if self.vertexs is None else len(self.vertexs)}'),
            MetaInfo(f'Faces: {0 if self.faces is None else len(self.faces)}'),
            ])
        ]

#endregion

# Binary_Danae
class Binary_Danae(ArcBinaryT):
    # read
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        key = source.game.key; keyLength = len(key); keyIndex = 0; fatBytes = None

        # read int32 - tag::Binary_Danae.readInt32[]
        def readInt32() -> int:
            nonlocal b, keyIndex, fatBytes
            p = b
            fatBytes[p + 0] = fatBytes[p + 0] ^ key[keyIndex]; keyIndex += 1
            if keyIndex >= keyLength: keyIndex = 0
            fatBytes[p + 1] = fatBytes[p + 1] ^ key[keyIndex]; keyIndex += 1
            if keyIndex >= keyLength: keyIndex = 0
            fatBytes[p + 2] = fatBytes[p + 2] ^ key[keyIndex]; keyIndex += 1
            if keyIndex >= keyLength: keyIndex = 0
            fatBytes[p + 3] = fatBytes[p + 3] ^ key[keyIndex]; keyIndex += 1
            if keyIndex >= keyLength: keyIndex = 0
            b += 4
            return int.from_bytes(fatBytes[p:p+4], 'little', signed=True)
        # end::Binary_Danae.readInt32[]

        # read string - tag::Binary_Danae.readString[]
        def readString() -> str:
            nonlocal b, keyIndex, fatBytes
            p = b
            while True:
                fatBytes[p] = fatBytes[p] ^ key[keyIndex]; keyIndex += 1
                if keyIndex >= keyLength: keyIndex = 0
                if fatBytes[p] == 0: break
                p += 1
            length = p - b
            r = fatBytes[b:p].decode('ascii', 'replace')
            b = p + 1
            return r
        # end::Binary_Danae.readString[]

        # tag::Binary_Danae.read[]
        source.files = files = []

        # move to fat table
        r.seek(r.readUInt32())
        fatSize = r.readUInt32()
        fatBytes = bytearray(r.readBytes(fatSize)); b = 0

        # deconstruct the fat table - while there are bytes
        while b < fatSize:
            dirPath = readString().replace('\\', '/')
            numFiles = readInt32()
            for _ in range(numFiles):
                # get file
                file = FileSource(
                    path = dirPath + readString().replace('\\', '/'),
                    offset = readInt32(),
                    compressed = readInt32(),
                    fileSize = readInt32(),
                    packedSize = readInt32())
                # special case
                if file.path[-4:].lower().endswith('.ftl'): file.compressed = 1
                elif file.compressed == 0: file.fileSize = file.packedSize
                # add file
                files.append(file)
        # end::Binary_Danae.read[]

    # readData
    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        # tag::Binary_Danae.readData[]
        r.seek(file.offset)
        return BytesIO(
            decompressBlast(r, file.packedSize, file.fileSize) if (file.compressed & 1) != 0 else \
            r.readBytes(file.packedSize))
        # end::Binary_Danae.readData[]

