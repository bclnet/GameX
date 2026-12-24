from gamex.families.Crytek.formats.binaryTypes import PhysicsPrimitiveType

# PhysicsData
class PhysicsData:
    def __init__(self):
        self.Unknown4 = 0
        self.Unknown5 = 0
        self.Unknown6 = None
        self.Rot = None
        self.Center = None
        self.Unknown10 = 0.0
        self.Unknown11 = 0
        self.Unknown12 = 0
        self.Unknown13 = 0.0
        self.Unknown14 = 0.0
        self.PrimitiveType = PhysicsPrimitiveType.CUBE
        self.Cube = None
        self.PolyHedron = None
        self.Cylinder = None
        self.UnknownShape6 = None
