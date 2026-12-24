from openx.core import log, BinaryReader
from gamex.families.Crytek.formats.cryengine.binary import Binary_CryXml

# Material
class Material:
    class Color:
        def __init__(self):
            self.Red = 0.0
            self.Green = 0.0
            self.Blue = 0.0
            self._hasVector3 = False
            self._vector3 = None

        @property
        def vector3(self):
            if self._hasVector3: return self._vector3
            from numpy import array
            self._vector3 = array([float(self.Red), float(self.Blue), float(self.Green)])
            self._hasVector3 = True
            return self._vector3

        @staticmethod
        def deserialize(value: str):
            if value is None or str(value).strip() == '': return None
            p = value.split(',')
            if len(p) != 3: return None
            r = Material.Color()
            try:
                r.Red = float(p[0]); r.Green = float(p[1]); r.Blue = float(p[2])
            except ValueError: return None
            return r

        @staticmethod
        def serialize(input):
            return None if input is None else f'{input.Red},{input.Green},{input.Blue}'

        def __str__(self) -> str:
            return f'R: {self.Red}, G: {self.Green}, B: {self.Blue}'

    class Texture:
        class TypeEnum:
            Default = 0
            Environment = 3
            Interface = 5
            CubeMap = 7
            NearestCubeMap = 8

        class MapTypeEnum:
            Unknown = 0
            Diffuse = 1
            Bumpmap = 2
            Specular = 3
            Environment = 4
            Decal = 5
            SubSurface = 6
            Custom = 7
            Opacity = 8
            Detail = 9
            Heightmap = 10
            BlendDetail = 11

        def __init__(self):
            self.Map = 0
            self.File = None
            self.TexType = 0
            self.Modifier = None

        @property
        def path(self): return self.File

        @property
        def maps(self):
            match self.Map:
                case 0: return 0
                case 1: return 1
                case 2: return 2
                case 3: return 4
                case 4: return 8
                case 5: return 16
                case 6: return 32
                case 8: return 64
                case 9: return 128
                case 10: return 256
                case 11: return 512
                case 7: return 1024
                case _: raise Exception(f'{self.Map}')

    class TextureModifier:
        def __init__(self):
            self.RotateType = 0
            self.GenType = 0
            self.Projected = False
            self.TileU = 0.0
            self.TileV = 0.0
            self.OffsetU = 0.0

    class PublicParameters:
        def __init__(self):
            self.FresnelPower = None
            self.GlossFromDiffuseContrast = None
            self.FresnelScale = None
            self.GlossFromDiffuseOffset = None
            self.FresnelBias = None
            self.GlossFromDiffuseAmount = None
            self.GlossFromDiffuseBrightness = None
            self.IndirectColor = None
            self.SpecMapChannelB = None
            self.SpecMapChannelR = None
            self.GlossMapChannelB = None
            self.SpecMapChannelG = None
            self.DirtTint = None
            self.DirtGlossFactor = None
            self.DirtTiling = None
            self.DirtStrength = None
            self.DirtMapAlphaInfluence = None
            self.DetailBumpTillingU = None
            self.DetailDiffuseScale = None
            self.DetailBumpScale = None
            self.DetailGlossScale = None

    def __init__(self):
        self.SourceFileName = None
        self.Name = None
        self.Flags = 0
        self.Template = None
        self.SubTemplate = None
        self.VertModifierType = 0
        self.Shader = None
        self.GenMask = None
        self.StringGenMask = None
        self.SurfaceType = None
        self.Diffuse = None
        self.Specular = None
        self.Emissive = None
        self.Opacity = 0.0
        self.Cloak = 0.0
        self.Shininess = 0.0
        self.Glossiness = 0.0
        self.GlowAmount = 0.0
        self.AlphaTest = 0.0
        self.SubMaterials = None
        self.PublicParams = None
        self.Textures = None

    @staticmethod
    def fromFile(file):
        fileName, stream = file
        if stream is None: return None
        try:
            xml = Binary_CryXml(BinaryReader(stream), False)
            fileData = Material._fromXml(xml.documentElement)
            fileData.SourceFileName = fileName.replace('.', '_')
            return fileData
        except Exception as e: log.error(f'{fileName} failed deserialize - {e}')
        return None

    @staticmethod
    def _fromXml(element):
        if element is None: return None
        m = Material()
        a = element.attrib
        if 'Name' in a: m.Name = a['Name']
        if 'MtlFlags' in a: m.Flags = int(a['MtlFlags'])
        if 'MatTemplate' in a: m.Template = a['MatTemplate']
        if 'MatSubTemplate' in a: m.SubTemplate = a['MatSubTemplate']
        if 'vertModifType' in a: m.VertModifierType = int(a['vertModifType'])
        if 'Shader' in a: m.Shader = a['Shader']
        if 'GenMask' in a: m.GenMask = a['GenMask']
        if 'StringGenMask' in a: m.StringGenMask = a['StringGenMask']
        if 'SurfaceType' in a: m.SurfaceType = a['SurfaceType']
        if 'Diffuse' in a: m.Diffuse = Material.Color.deserialize(a['Diffuse'])
        if 'Specular' in a: m.Specular = Material.Color.deserialize(a['Specular'])
        if 'Emissive' in a: m.Emissive = Material.Color.deserialize(a['Emissive'])
        if 'Opacity' in a: m.Opacity = float(a['Opacity'])
        if 'CloakAmount' in a: m.Cloak = float(a['CloakAmount'])
        if 'Shininess' in a: m.Shininess = float(a['Shininess'])
        if 'Glossiness' in a: m.Glossiness = float(a['Glossiness'])
        if 'GlowAmount' in a: m.GlowAmount = float(a['GlowAmount'])
        if 'AlphaTest' in a: m.AlphaTest = float(a['AlphaTest'])
        textures = element.find('Textures')
        if textures is not None:
            m.Textures = []
            for t in textures.findall('Texture'):
                tex = Material.Texture()
                if 'File' in t.attrib: tex.File = t.attrib['File']
                if 'Map' in t.attrib:
                    name = t.attrib['Map']
                    tex.Map = getattr(Material.Texture.MapTypeEnum, name, 0) if isinstance(getattr(Material.Texture.MapTypeEnum, name, None), int) else 0
                if 'TexType' in t.attrib:
                    try: tex.TexType = int(t.attrib['TexType'])
                    except ValueError: tex.TexType = 0
                mod = t.find('TexMod')
                if mod is not None:
                    tex.Modifier = Material.TextureModifier()
                    ma = mod.attrib
                    if 'TexMod_RotateType' in ma: tex.Modifier.RotateType = int(ma['TexMod_RotateType'])
                    if 'TexMod_TexGenType' in ma: tex.Modifier.GenType = int(ma['TexMod_TexGenType'])
                    if 'TexMod_bTexGenProjected' in ma: tex.Modifier.Projected = int(ma['TexMod_bTexGenProjected']) == 1
                    if 'TileU' in ma: tex.Modifier.TileU = float(ma['TileU'])
                    if 'TileV' in ma: tex.Modifier.TileV = float(ma['TileV'])
                    if 'OffsetU' in ma: tex.Modifier.OffsetU = float(ma['OffsetU'])
                m.Textures.append(tex)
        subs = element.find('SubMaterials')
        if subs is not None:
            m.SubMaterials = [Material._fromXml(child) for child in subs.findall('Material')]
        params = element.find('PublicParams')
        if params is not None:
            p = Material.PublicParameters()
            for name in vars(p):
                if name in params.attrib: setattr(p, name, params.attrib[name])
            m.PublicParams = p
        return m
