from openx.core import log

# PublicParams
class PublicParams:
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

# Material
class Material:
    def __init__(self):
        self.PublicParams = None
        self.Name = None
        self.MtlFlags = None
        self.Shader = None
        self.GenMask = None
        self.StringGenMask = None
        self.SurfaceType = None
        self.MatTemplate = None
        self.Diffuse = None
        self.Specular = None
        self.Emissive = None
        self.Shininess = None
        self.Opacity = None
        self.Textures = None
        self.AlphaTest = None

    @staticmethod
    def fromFile(materialfile):
        if not materialfile.exists(): return None
        try:
            with materialfile.open('rb'):
                raise NotImplementedError()
        except Exception as e: log.error(f'{materialfile} failed deserialize - {e}')
        return None

# Texture
class Texture:
    def __init__(self):
        self.Map = None
        self.File = None

# Textures
class Textures:
    def __init__(self):
        self.Texture = None

# SubMaterials
class SubMaterials:
    def __init__(self):
        self.Material = None

# Xml
class Xml:
    def __init__(self):
        self.Material = None
