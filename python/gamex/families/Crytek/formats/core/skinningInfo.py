# SkinningInfo
class SkinningInfo:
    def __init__(self):
        self.HasSkinningInfo = False
        self.HasBoneMapDatastream = False
        self.HasIntToExtMapping = False
        self.BoneEntities = None
        self.CompiledBones = None
        self.LookDirectionBlends = None
        self.PhysicalBoneMeshes = None
        self.MorphTargets = None
        self.IntFaces = None
        self.IntVertices = None
        self.Ext2IntMap = None
        self.Collisions = None
        self.BoneMapping = None

    def getJointIDByName(self, jointName: str) -> int:
        for i in range(len(self.CompiledBones)):
            if self.CompiledBones[i].boneName == jointName: return i
        return -1

    def getJointNameByID(self, jointID: int) -> str:
        return self.CompiledBones[jointID].boneName if jointID >= 0 and jointID < len(self.CompiledBones) else ''
