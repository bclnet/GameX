from numpy import array, eye
from gamex.families.Crytek.formats.binaryTypes import PhysicsGeometry

def convertToTransformMatrix(m):
    return array([
        [m[0, 0], m[0, 1], m[0, 2], m[0, 3]],
        [m[1, 0], m[1, 1], m[1, 2], m[1, 3]],
        [m[2, 0], m[2, 1], m[2, 2], m[2, 3]],
        [0.0, 0.0, 0.0, 1.0],
    ])

def toMatrix4x4(m): return convertToTransformMatrix(m)

def createFromQuaternion(q):
    x, y, z, w = float(q.x), float(q.y), float(q.z), float(q.w)
    xx, yy, zz = x * x, y * y, z * z
    xy, xz, yz = x * y, x * z, y * z
    wx, wy, wz = w * x, w * y, w * z
    return array([
        [1 - 2 * (yy + zz), 2 * (xy - wz), 2 * (xz + wy), 0.0],
        [2 * (xy + wz), 1 - 2 * (xx + zz), 2 * (yz - wx), 0.0],
        [2 * (xz - wy), 2 * (yz + wx), 1 - 2 * (xx + yy), 0.0],
    ])

def createFromParts(quaternion, translation):
    result = createFromQuaternion(quaternion)
    result[0, 3] = translation[0]
    result[1, 3] = translation[1]
    result[2, 3] = translation[2]
    return result

# CompiledBone
class CompiledBone:
    def __init__(self):
        self.ControllerID = 0
        self.physicsGeometry = None
        self.mass = 0.0
        self.WorldToBone = None
        self.BoneToWorld = None
        self.boneName = None
        self.limbID = 0
        self.offsetParent = 0
        self.offsetChild = 0
        self.numChildren = 0
        self.BindPoseMatrix = None
        self.offset = 0
        self.parentID = 0
        self.childIDs = []
        self.ParentBone = None

    @property
    def localTransform(self):
        return toMatrix4x4(self.BoneToWorld) if self.ParentBone is None else toMatrix4x4(self.ParentBone.BoneToWorld) * toMatrix4x4(self.BoneToWorld)

    def readCompiledBone_800(self, r) -> None:
        self.ControllerID = r.readUInt32()
        self.physicsGeometry = [PhysicsGeometry(), PhysicsGeometry()]
        self.physicsGeometry[0].readPhysicsGeometry(r)
        self.physicsGeometry[1].readPhysicsGeometry(r)
        self.mass = r.readSingle()
        self.WorldToBone = r.readMatrix3x4()
        self.BindPoseMatrix = convertToTransformMatrix(self.WorldToBone)
        self.BoneToWorld = r.readMatrix3x4()
        self.boneName = readFWString(r, 256)
        self.limbID = r.readInt32()
        self.offsetParent = r.readInt32()
        self.numChildren = r.readUInt32()
        self.offsetChild = r.readInt32()

    def readCompiledBone_801(self, r) -> None:
        self.ControllerID = r.readUInt32()
        self.limbID = r.readInt32()
        r.skip(208)
        self.boneName = readFWString(r, 48)
        self.offsetParent = r.readInt32()
        self.numChildren = r.readUInt32()
        self.offsetChild = r.readInt32()
        self.WorldToBone = r.readMatrix3x4()
        self.BindPoseMatrix = convertToTransformMatrix(self.WorldToBone)
        self.BoneToWorld = array([[1, 0, 0, 0], [0, 1, 0, 0], [0, 0, 1, 0]], dtype=float)

    def readCompiledBone_900(self, r) -> None:
        self.ControllerID = r.readUInt32()
        self.limbID = r.readInt32()
        self.offsetParent = r.readInt32()
        relativeQuat = r.readQuaternion()
        z = r.readSingle(); y = r.readSingle(); x = -r.readSingle()
        relativeTranslation = array([x, y, z])
        worldQuat = r.readQuaternion()
        z = r.readSingle(); y = r.readSingle(); x = -r.readSingle()
        worldTranslation = array([x, y, z])
        self.BindPoseMatrix = eye(4)
        rot = createFromQuaternion(relativeQuat)
        self.BindPoseMatrix[0, 0:3] = rot[0, 0:3]
        self.BindPoseMatrix[1, 0:3] = rot[1, 0:3]
        self.BindPoseMatrix[2, 0:3] = rot[2, 0:3]
        self.BindPoseMatrix[0, 3] = relativeTranslation[0]
        self.BindPoseMatrix[1, 3] = relativeTranslation[1]
        self.BindPoseMatrix[2, 3] = relativeTranslation[2]
        self.BindPoseMatrix[3, 0] = 0
        self.BindPoseMatrix[3, 1] = 0
        self.BindPoseMatrix[3, 2] = 0
        self.BindPoseMatrix[3, 3] = 1.0
        self.BoneToWorld = createFromParts(worldQuat, worldTranslation)

def readFWString(r, length: int):
    if length == 0: return None
    return ''.join(r.readChars(length)).rstrip('\0')
