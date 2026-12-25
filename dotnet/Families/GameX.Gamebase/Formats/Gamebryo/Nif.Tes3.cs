using OpenX;
using System;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
#pragma warning disable CS9113, CS0108

namespace GameX.Gamebase.Formats.Gamebryo.Tes3;

#region Enums

public enum ApplyMode : uint {
    APPLY_REPLACE = 0,
    APPLY_DECAL = 1,
    APPLY_MODULATE = 2,
    APPLY_HILIGHT = 3,
    APPLY_HILIGHT2 = 4
}
public enum TexClampMode : uint {
    CLAMP_S_CLAMP_T = 0,
    CLAMP_S_WRAP_T = 1,
    WRAP_S_CLAMP_T = 2,
    WRAP_S_WRAP_T = 3
}
public enum TexFilterMode : uint {
    FILTER_NEAREST = 0,
    FILTER_BILERP = 1,
    FILTER_TRILERP = 2,
    FILTER_NEAREST_MIPNEAREST = 3,
    FILTER_NEAREST_MIPLERP = 4,
    FILTER_BILERP_MIPNEAREST = 5
}
public enum PixelLayout : uint {
    PIX_LAY_PALETTISED = 0,
    PIX_LAY_HIGH_COLOR_16 = 1,
    PIX_LAY_TRUE_COLOR_32 = 2,
    PIX_LAY_COMPRESSED = 3,
    PIX_LAY_BUMPMAP = 4,
    PIX_LAY_PALETTISED_4 = 5,
    PIX_LAY_DEFAULT = 6
}
public enum MipMapFormat : uint {
    MIP_FMT_NO = 0,
    MIP_FMT_YES = 1,
    MIP_FMT_DEFAULT = 2
}
public enum AlphaFormat : uint {
    ALPHA_NONE = 0,
    ALPHA_BINARY = 1,
    ALPHA_SMOOTH = 2,
    ALPHA_DEFAULT = 3
}
public enum VertMode : uint {
    VERT_MODE_SRC_IGNORE = 0,
    VERT_MODE_SRC_EMISSIVE = 1,
    VERT_MODE_SRC_AMB_DIF = 2
}
public enum LightMode : uint {
    LIGHT_MODE_EMISSIVE = 0,
    LIGHT_MODE_EMI_AMB_DIF = 1
}
public enum KeyType : uint {
    LINEAR_KEY = 1,
    QUADRATIC_KEY = 2,
    TBC_KEY = 3,
    XYZ_ROTATION_KEY = 4,
    CONST_KEY = 5
}
public enum TextureType : uint {
    TEX_PROJECTED_LIGHT = 0,
    TEX_PROJECTED_SHADOW = 1,
    TEX_ENVIRONMENT_MAP = 2,
    TEX_FOG_MAP = 3
}
public enum CoordGenType : uint {
    CG_WORLD_PARALLEL = 0,
    CG_WORLD_PERSPECTIVE = 1,
    CG_SPHERE_MAP = 2,
    CG_SPECULAR_CUBE_MAP = 3,
    CG_DIFFUSE_CUBE_MAP = 4
}
public enum FieldType : uint {
    FIELD_WIND = 0,
    FIELD_POINT = 1
}
public enum DecayType : uint {
    DECAY_NONE = 0,
    DECAY_LINEAR = 1,
    DECAY_EXPONENTIAL = 2
}

#endregion

public class Ref<T>(NiReader r, int v) where T : NiObject { public int v = v; T val; public T Value => val ??= (T)r.Blocks[v]; }

static class X<T> where T : NiObject {
    public static Ref<T> Ptr(BinaryReader r) { int v; return (v = r.ReadInt32()) < 0 ? null : new Ref<T>((NiReader)r, v); }
    public static Ref<T> Ref(BinaryReader r) { int v; return (v = r.ReadInt32()) < 0 ? null : new Ref<T>((NiReader)r, v); }
}

static class Z {
    public static T Read<T>(NiReader r) {
        if (typeof(T) == typeof(float)) return (T)(object)r.ReadSingle();
        else if (typeof(T) == typeof(byte)) return (T)(object)r.ReadByte();
        else if (typeof(T) == typeof(string)) return (T)(object)r.ReadL32AString();
        else if (typeof(T) == typeof(Vector3)) return (T)(object)r.ReadVector3();
        else if (typeof(T) == typeof(Quaternion)) return (T)(object)r.ReadQuaternionWFirst();
        else if (typeof(T) == typeof(Color4)) return (T)(object)new Color4(r);
        else throw new NotImplementedException($"Tried to read an unsupported type: {typeof(T)}");
    }
    public static bool ReadBool(NiReader r) => r.ReadUInt32() != 0;
}

public enum Flags : ushort {
    Hidden = 0x1
}

/// <summary>
/// TES3Unity BoundingBox. The first word is the volume type GameX stores on BoundingVolume.
/// </summary>
public class BoxBV(NiReader r) {
    public uint UnknownInt = r.ReadUInt32();
    public Vector3 Translation = r.ReadVector3();
    public Matrix4x4 Rotation = r.ReadMatrix3x3As4x4();
    public Vector3 Radius = r.ReadVector3();
}

public class MatchGroup(NiReader r) {
    public ushort[] VertexIndices = r.ReadL16PArray<ushort>("H");
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct TBC(NiReader r) {
    public static (string, int) Struct = ("<3f", 12);
    public float t = r.ReadSingle();
    public float b = r.ReadSingle();
    public float c = r.ReadSingle();
}

public class Key<T> {
    public float Time;
    public T Value;
    public T Forward;
    public T Backward;
    public TBC TBC;

    public Key(NiReader r, KeyType keyType) {
        Time = r.ReadSingle();
        Value = Z.Read<T>(r);
        if (keyType == KeyType.QUADRATIC_KEY) {
            Forward = Z.Read<T>(r);
            Backward = Z.Read<T>(r);
        }
        else if (keyType == KeyType.TBC_KEY) TBC = r.ReadS<TBC>();
    }
}

public class KeyGroup<T> {
    public uint NumKeys;
    public KeyType Interpolation;
    public Key<T>[] Keys;

    public KeyGroup(NiReader r) {
        NumKeys = r.ReadUInt32();
        if (NumKeys != 0) Interpolation = (KeyType)r.ReadUInt32();
        Keys = r.ReadFArray(z => new Key<T>(r, Interpolation), NumKeys);
    }
}

public class QuatKey<T> {
    public float Time;
    public T Value;
    public TBC TBC;

    public QuatKey(NiReader r, KeyType keyType) {
        Time = r.ReadSingle();
        if (keyType != KeyType.XYZ_ROTATION_KEY) Value = Z.Read<T>(r);
        if (keyType == KeyType.TBC_KEY) TBC = r.ReadS<TBC>();
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct TexCoord {
    public static (string, int) Struct = ("<2f", 8);
    public float u;
    public float v;

    public TexCoord(NiReader r) {
        u = r.ReadSingle();
        v = r.ReadSingle();
    }
}

public class TexDesc {
    public Ref<NiSourceTexture> Source;
    public TexClampMode ClampMode;
    public TexFilterMode FilterMode;
    public uint UVSet;
    public short PS2L;
    public short PS2K;
    public ushort Unknown1;

    public TexDesc(NiReader r) {
        Source = X<NiSourceTexture>.Ref(r);
        ClampMode = (TexClampMode)r.ReadUInt32();
        FilterMode = (TexFilterMode)r.ReadUInt32();
        UVSet = r.ReadUInt32();
        PS2L = r.ReadInt16();
        PS2K = r.ReadInt16();
        Unknown1 = r.ReadUInt16();
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Triangle(NiReader r) {
    public static (string, int) Struct = ("<3H", 6);
    public ushort v1 = r.ReadUInt16();
    public ushort v2 = r.ReadUInt16();
    public ushort v3 = r.ReadUInt16();
}

public class NiTransform(NiReader r) {
    public Matrix4x4 Rotation = r.ReadMatrix3x3As4x4();
    public Vector3 Translation = r.ReadVector3();
    public float Scale = r.ReadSingle();
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct BoneVertData(NiReader r) {
    public static (string, int) Struct = ("<Hf", 6);
    public ushort Index = r.ReadUInt16();
    public float Weight = r.ReadSingle();
}

public class BoneData {
    public NiTransform SkinTransform;
    public Vector3 BoundingSphereOffset;
    public float BoundingSphereRadius;
    public BoneVertData[] VertexWeights;

    public BoneData(NiReader r) {
        SkinTransform = new NiTransform(r);
        BoundingSphereOffset = r.ReadVector3();
        BoundingSphereRadius = r.ReadSingle();
        VertexWeights = r.ReadL16SArray<BoneVertData>();
    }
}

public class Morph {
    public uint NumKeys;
    public KeyType Interpolation;
    public Key<float>[] Keys;
    public Vector3[] Vectors;

    public Morph(NiReader r, uint numVertices) {
        NumKeys = r.ReadUInt32();
        Interpolation = (KeyType)r.ReadUInt32();
        Keys = r.ReadFArray(z => new Key<float>(r, Interpolation), NumKeys);
        Vectors = r.ReadPArray<Vector3>("3f", numVertices);
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Particle(NiReader r) {
    public static (string, int) Struct = ("<9f2H", 40);
    public Vector3 Velocity = r.ReadVector3();
    public Vector3 UnknownVector = r.ReadVector3();
    public float Lifetime = r.ReadSingle();
    public float Lifespan = r.ReadSingle();
    public float Timestamp = r.ReadSingle();
    public ushort UnknownShort = r.ReadUInt16();
    public ushort VertexID = r.ReadUInt16();
}

/// <summary>
/// The NIF file footer.
/// </summary>
public class Footer(NiReader r) {
    public Ref<NiObject>[] Roots = r.ReadL32FArray(X<NiObject>.Ref);
}

/// <summary>
/// Morrowind NIF reader. Header is the TES3Unity 40-byte string, then version and block count.
/// </summary>
public class NiReader : BinaryReader {
    public string HeaderString;
    public uint V;
    public uint NumBlocks;
    public NiObject[] Blocks;
    public Ref<NiObject>[] Roots;

    public NiReader(BinaryReader b) : base(b.BaseStream) {
        HeaderString = Encoding.ASCII.GetString(ReadBytes(40)).TrimEnd('\0', '\n', '\r');
        V = ReadUInt32();
        NumBlocks = ReadUInt32();
        Blocks = new NiObject[NumBlocks];
        for (var i = 0; i < NumBlocks; i++) Blocks[i] = NiObject.Read(this, this.ReadL32AString());
        Roots = new Footer(this).Roots;
    }
}

#region NIF Objects

public abstract class NiObject(NiReader r) {
    public static NiObject Read(NiReader r, string nodeType) {
        switch (nodeType) {
            case "NiNode": return new NiNode(r);
            case "NiTriShape": return new NiTriShape(r);
            case "NiTexturingProperty": return new NiTexturingProperty(r);
            case "NiSourceTexture": return new NiSourceTexture(r);
            case "NiMaterialProperty": return new NiMaterialProperty(r);
            case "NiMaterialColorController": return new NiMaterialColorController(r);
            case "NiTriShapeData": return new NiTriShapeData(r);
            case "RootCollisionNode": return new RootCollisionNode(r);
            case "NiStringExtraData": return new NiStringExtraData(r);
            case "NiSkinInstance": return new NiSkinInstance(r);
            case "NiSkinData": return new NiSkinData(r);
            case "NiAlphaProperty": return new NiAlphaProperty(r);
            case "NiZBufferProperty": return new NiZBufferProperty(r);
            case "NiVertexColorProperty": return new NiVertexColorProperty(r);
            case "NiBSAnimationNode": return new NiBSAnimationNode(r);
            case "NiBSParticleNode": return new NiBSParticleNode(r);
            case "NiParticles": return new NiParticles(r);
            case "NiParticlesData": return new NiParticlesData(r);
            case "NiRotatingParticles": return new NiRotatingParticles(r);
            case "NiRotatingParticlesData": return new NiRotatingParticlesData(r);
            case "NiAutoNormalParticles": return new NiAutoNormalParticles(r);
            case "NiAutoNormalParticlesData": return new NiAutoNormalParticlesData(r);
            case "NiUVController": return new NiUVController(r);
            case "NiUVData": return new NiUVData(r);
            case "NiTextureEffect": return new NiTextureEffect(r);
            case "NiTextKeyExtraData": return new NiTextKeyExtraData(r);
            case "NiVertWeightsExtraData": return new NiVertWeightsExtraData(r);
            case "NiParticleSystemController": return new NiParticleSystemController(r);
            case "NiBSPArrayController": return new NiBSPArrayController(r);
            case "NiGravity": return new NiGravity(r);
            case "NiParticleBomb": return new NiParticleBomb(r);
            case "NiParticleColorModifier": return new NiParticleColorModifier(r);
            case "NiParticleGrowFade": return new NiParticleGrowFade(r);
            case "NiParticleMeshModifier": return new NiParticleMeshModifier(r);
            case "NiParticleRotation": return new NiParticleRotation(r);
            case "NiKeyframeController": return new NiKeyframeController(r);
            case "NiKeyframeData": return new NiKeyframeData(r);
            case "NiColorData": return new NiColorData(r);
            case "NiGeomMorpherController": return new NiGeomMorpherController(r);
            case "NiMorphData": return new NiMorphData(r);
            case "AvoidNode": return new AvoidNode(r);
            case "NiVisController": return new NiVisController(r);
            case "NiVisData": return new NiVisData(r);
            case "NiAlphaController": return new NiAlphaController(r);
            case "NiFloatData": return new NiFloatData(r);
            case "NiPosData": return new NiPosData(r);
            case "NiBillboardNode": return new NiBillboardNode(r);
            case "NiShadeProperty": return new NiShadeProperty(r);
            case "NiWireframeProperty": return new NiWireframeProperty(r);
            case "NiCamera": return new NiCamera(r);
            default: throw new Exception($"Tried to read an unsupported NiObject type ({nodeType}).");
        }
    }
}

public abstract class NiObjectNET : NiObject {
    public string Name;
    public Ref<NiExtraData> ExtraData;
    public Ref<NiTimeController> Controller;

    public NiObjectNET(NiReader r) : base(r) {
        Name = r.ReadL32AString();
        ExtraData = X<NiExtraData>.Ref(r);
        Controller = X<NiTimeController>.Ref(r);
    }
}

public abstract class NiAVObject : NiObjectNET {
    public Flags Flags;
    public Vector3 Translation;
    public Matrix4x4 Rotation;
    public float Scale;
    public Vector3 Velocity;
    public Ref<NiProperty>[] Properties;
    public bool HasBoundingBox;
    public BoxBV BoundingBox;

    public NiAVObject(NiReader r) : base(r) {
        Flags = (Flags)r.ReadUInt16();
        Translation = r.ReadVector3();
        Rotation = r.ReadMatrix3x3As4x4();
        Scale = r.ReadSingle();
        Velocity = r.ReadVector3();
        Properties = r.ReadL32FArray(X<NiProperty>.Ref);
        HasBoundingBox = Z.ReadBool(r);
        if (HasBoundingBox) BoundingBox = new BoxBV(r);
    }
}

public class NiNode : NiAVObject {
    public Ref<NiAVObject>[] Children;
    public Ref<NiDynamicEffect>[] Effects;

    public NiNode(NiReader r) : base(r) {
        Children = r.ReadL32FArray(X<NiAVObject>.Ref);
        Effects = r.ReadL32FArray(X<NiDynamicEffect>.Ref);
    }
}
public class RootCollisionNode(NiReader r) : NiNode(r) { }
public class NiBSAnimationNode(NiReader r) : NiNode(r) { }
public class NiBSParticleNode(NiReader r) : NiNode(r) { }
public class NiBillboardNode(NiReader r) : NiNode(r) { }
public class AvoidNode(NiReader r) : NiNode(r) { }

public abstract class NiGeometry : NiAVObject {
    public Ref<NiGeometryData> Data;
    public Ref<NiSkinInstance> SkinInstance;

    public NiGeometry(NiReader r) : base(r) {
        Data = X<NiGeometryData>.Ref(r);
        SkinInstance = X<NiSkinInstance>.Ref(r);
    }
}

public abstract class NiGeometryData : NiObject {
    public ushort NumVertices;
    public bool HasVertices;
    public Vector3[] Vertices;
    public bool HasNormals;
    public Vector3[] Normals;
    public Vector3 Center;
    public float Radius;
    public bool HasVertexColors;
    public Color4[] VertexColors;
    public ushort NumUVSets;
    public bool HasUV;
    public TexCoord[][] UVSets;

    public NiGeometryData(NiReader r) : base(r) {
        NumVertices = r.ReadUInt16();
        HasVertices = Z.ReadBool(r);
        if (HasVertices) Vertices = r.ReadPArray<Vector3>("3f", NumVertices);
        HasNormals = Z.ReadBool(r);
        if (HasNormals) Normals = r.ReadPArray<Vector3>("3f", NumVertices);
        Center = r.ReadVector3();
        Radius = r.ReadSingle();
        HasVertexColors = Z.ReadBool(r);
        if (HasVertexColors) VertexColors = r.ReadFArray(z => new Color4(r), NumVertices);
        NumUVSets = r.ReadUInt16();
        HasUV = Z.ReadBool(r);
        if (HasUV) UVSets = r.ReadFArray(k => r.ReadFArray(z => new TexCoord(r), NumVertices), NumUVSets);
    }
}

public abstract class NiTriBasedGeom(NiReader r) : NiGeometry(r) { }

public abstract class NiTriBasedGeomData : NiGeometryData {
    public ushort NumTriangles;

    public NiTriBasedGeomData(NiReader r) : base(r) {
        NumTriangles = r.ReadUInt16();
    }
}

public class NiTriShape(NiReader r) : NiTriBasedGeom(r) { }

public class NiTriShapeData : NiTriBasedGeomData {
    public uint NumTrianglePoints;
    public Triangle[] Triangles;
    public MatchGroup[] MatchGroups;

    public NiTriShapeData(NiReader r) : base(r) {
        NumTrianglePoints = r.ReadUInt32();
        Triangles = r.ReadSArray<Triangle>(NumTriangles);
        MatchGroups = r.ReadL16FArray(z => new MatchGroup(r));
    }
}

public abstract class NiProperty(NiReader r) : NiObjectNET(r) { }

public class NiTexturingProperty : NiProperty {
    public Flags Flags;
    public ApplyMode ApplyMode;
    public uint TextureCount;
    public bool HasBaseTexture;
    public TexDesc BaseTexture;
    public bool HasDarkTexture;
    public TexDesc DarkTexture;
    public bool HasDetailTexture;
    public TexDesc DetailTexture;
    public bool HasGlossTexture;
    public TexDesc GlossTexture;
    public bool HasGlowTexture;
    public TexDesc GlowTexture;
    public bool HasBumpMapTexture;
    public TexDesc BumpMapTexture;
    public bool HasDecal0Texture;
    public TexDesc Decal0Texture;

    public NiTexturingProperty(NiReader r) : base(r) {
        Flags = (Flags)r.ReadUInt16();
        ApplyMode = (ApplyMode)r.ReadUInt32();
        TextureCount = r.ReadUInt32();
        HasBaseTexture = Z.ReadBool(r);
        if (HasBaseTexture) BaseTexture = new TexDesc(r);
        HasDarkTexture = Z.ReadBool(r);
        if (HasDarkTexture) DarkTexture = new TexDesc(r);
        HasDetailTexture = Z.ReadBool(r);
        if (HasDetailTexture) DetailTexture = new TexDesc(r);
        HasGlossTexture = Z.ReadBool(r);
        if (HasGlossTexture) GlossTexture = new TexDesc(r);
        HasGlowTexture = Z.ReadBool(r);
        if (HasGlowTexture) GlowTexture = new TexDesc(r);
        HasBumpMapTexture = Z.ReadBool(r);
        if (HasBumpMapTexture) BumpMapTexture = new TexDesc(r);
        HasDecal0Texture = Z.ReadBool(r);
        if (HasDecal0Texture) Decal0Texture = new TexDesc(r);
    }
}

public class NiAlphaProperty : NiProperty {
    public Flags Flags;
    public byte Threshold;

    public NiAlphaProperty(NiReader r) : base(r) {
        Flags = (Flags)r.ReadUInt16();
        Threshold = r.ReadByte();
    }
}

public class NiZBufferProperty : NiProperty {
    public Flags Flags;

    public NiZBufferProperty(NiReader r) : base(r) {
        Flags = (Flags)r.ReadUInt16();
    }
}

public class NiVertexColorProperty : NiProperty {
    public Flags Flags;
    public VertMode VertexMode;
    public LightMode LightingMode;

    public NiVertexColorProperty(NiReader r) : base(r) {
        Flags = (Flags)r.ReadUInt16();
        VertexMode = (VertMode)r.ReadUInt32();
        LightingMode = (LightMode)r.ReadUInt32();
    }
}

public class NiShadeProperty : NiProperty {
    public Flags Flags;

    public NiShadeProperty(NiReader r) : base(r) {
        Flags = (Flags)r.ReadUInt16();
    }
}

public class NiWireframeProperty : NiProperty {
    public Flags Flags;

    public NiWireframeProperty(NiReader r) : base(r) {
        Flags = (Flags)r.ReadUInt16();
    }
}

/// <summary>
/// TES3Unity NiCameraProperty. The block name on disk is NiCamera. Only NiAVObject is read.
/// </summary>
public class NiCamera(NiReader r) : NiAVObject(r) { }

public class NiUVData : NiObject {
    public KeyGroup<float>[] UVGroups;

    public NiUVData(NiReader r) : base(r) {
        UVGroups = r.ReadFArray(z => new KeyGroup<float>(r), 4);
    }
}

public class NiKeyframeData : NiObject {
    public uint NumRotationKeys;
    public KeyType RotationType;
    public QuatKey<Quaternion>[] QuaternionKeys;
    public float UnknownFloat;
    public KeyGroup<float>[] XYZRotations;
    public KeyGroup<Vector3> Translations;
    public KeyGroup<float> Scales;

    public NiKeyframeData(NiReader r) : base(r) {
        NumRotationKeys = r.ReadUInt32();
        if (NumRotationKeys != 0) {
            RotationType = (KeyType)r.ReadUInt32();
            if (RotationType != KeyType.XYZ_ROTATION_KEY) QuaternionKeys = r.ReadFArray(z => new QuatKey<Quaternion>(r, RotationType), NumRotationKeys);
            else {
                UnknownFloat = r.ReadSingle();
                XYZRotations = r.ReadFArray(z => new KeyGroup<float>(r), 3);
            }
        }
        Translations = new KeyGroup<Vector3>(r);
        Scales = new KeyGroup<float>(r);
    }
}

public class NiColorData : NiObject {
    public KeyGroup<Color4> Data;

    public NiColorData(NiReader r) : base(r) {
        Data = new KeyGroup<Color4>(r);
    }
}

public class NiMorphData : NiObject {
    public uint NumMorphs;
    public uint NumVertices;
    public byte RelativeTargets;
    public Morph[] Morphs;

    public NiMorphData(NiReader r) : base(r) {
        NumMorphs = r.ReadUInt32();
        NumVertices = r.ReadUInt32();
        RelativeTargets = r.ReadByte();
        Morphs = r.ReadFArray(z => new Morph(r, NumVertices), NumMorphs);
    }
}

public class NiVisData : NiObject {
    public uint NumKeys;
    public Key<byte>[] Keys;

    public NiVisData(NiReader r) : base(r) {
        NumKeys = r.ReadUInt32();
        Keys = r.ReadFArray(z => new Key<byte>(r, KeyType.LINEAR_KEY), NumKeys);
    }
}

public class NiFloatData : NiObject {
    public KeyGroup<float> Data;

    public NiFloatData(NiReader r) : base(r) {
        Data = new KeyGroup<float>(r);
    }
}

public class NiPosData : NiObject {
    public KeyGroup<Vector3> Data;

    public NiPosData(NiReader r) : base(r) {
        Data = new KeyGroup<Vector3>(r);
    }
}

public class NiExtraData : NiObject {
    public Ref<NiExtraData> NextExtraData;

    public NiExtraData(NiReader r) : base(r) {
        NextExtraData = X<NiExtraData>.Ref(r);
    }
}

public class NiStringExtraData : NiExtraData {
    public uint BytesRemaining;
    public string StringData;

    public NiStringExtraData(NiReader r) : base(r) {
        BytesRemaining = r.ReadUInt32();
        StringData = r.ReadL32AString();
    }
}

public class NiTextKeyExtraData : NiExtraData {
    public uint UnknownInt1;
    public uint NumTextKeys;
    public Key<string>[] TextKeys;

    public NiTextKeyExtraData(NiReader r) : base(r) {
        UnknownInt1 = r.ReadUInt32();
        NumTextKeys = r.ReadUInt32();
        TextKeys = r.ReadFArray(z => new Key<string>(r, KeyType.LINEAR_KEY), NumTextKeys);
    }
}

public class NiVertWeightsExtraData : NiExtraData {
    public uint NumBytes;
    public ushort NumVertices;
    public float[] Weight;

    public NiVertWeightsExtraData(NiReader r) : base(r) {
        NumBytes = r.ReadUInt32();
        NumVertices = r.ReadUInt16();
        Weight = r.ReadPArray<float>("f", NumVertices);
    }
}

public class NiParticles(NiReader r) : NiGeometry(r) { }

public class NiParticlesData : NiGeometryData {
    public ushort NumParticles;
    public float ParticleRadius;
    public ushort NumActive;
    public bool HasSizes;
    public float[] Sizes;

    public NiParticlesData(NiReader r) : base(r) {
        NumParticles = r.ReadUInt16();
        ParticleRadius = r.ReadSingle();
        NumActive = r.ReadUInt16();
        HasSizes = Z.ReadBool(r);
        if (HasSizes) Sizes = r.ReadPArray<float>("f", NumVertices);
    }
}

public class NiRotatingParticles(NiReader r) : NiParticles(r) { }

public class NiRotatingParticlesData : NiParticlesData {
    public bool HasRotations;
    public Quaternion[] Rotations;

    public NiRotatingParticlesData(NiReader r) : base(r) {
        HasRotations = Z.ReadBool(r);
        if (HasRotations) Rotations = r.ReadFArray(z => r.ReadQuaternionWFirst(), NumVertices);
    }
}

public class NiAutoNormalParticles(NiReader r) : NiParticles(r) { }
public class NiAutoNormalParticlesData(NiReader r) : NiParticlesData(r) { }

public class NiParticleSystemController : NiTimeController {
    public float Speed;
    public float SpeedRandom;
    public float VerticalDirection;
    public float VerticalAngle;
    public float HorizontalDirection;
    public float HorizontalAngle;
    public Vector3 UnknownNormal;
    public Color4 UnknownColor;
    public float Size;
    public float EmitStartTime;
    public float EmitStopTime;
    public byte UnknownByte;
    public float EmitRate;
    public float Lifetime;
    public float LifetimeRandom;
    public ushort EmitFlags;
    public Vector3 StartRandom;
    public Ref<NiObject> Emitter;
    public ushort UnknownShort2;
    public float UnknownFloat13;
    public uint UnknownInt1;
    public uint UnknownInt2;
    public ushort UnknownShort3;
    public ushort NumParticles;
    public ushort NumValid;
    public Particle[] Particles;
    public Ref<NiObject> UnknownLink;
    public Ref<NiParticleModifier> ParticleExtra;
    public Ref<NiObject> UnknownLink2;
    public byte Trailer;

    public NiParticleSystemController(NiReader r) : base(r) {
        Speed = r.ReadSingle();
        SpeedRandom = r.ReadSingle();
        VerticalDirection = r.ReadSingle();
        VerticalAngle = r.ReadSingle();
        HorizontalDirection = r.ReadSingle();
        HorizontalAngle = r.ReadSingle();
        UnknownNormal = r.ReadVector3();
        UnknownColor = new Color4(r);
        Size = r.ReadSingle();
        EmitStartTime = r.ReadSingle();
        EmitStopTime = r.ReadSingle();
        UnknownByte = r.ReadByte();
        EmitRate = r.ReadSingle();
        Lifetime = r.ReadSingle();
        LifetimeRandom = r.ReadSingle();
        EmitFlags = r.ReadUInt16();
        StartRandom = r.ReadVector3();
        Emitter = X<NiObject>.Ptr(r);
        UnknownShort2 = r.ReadUInt16();
        UnknownFloat13 = r.ReadSingle();
        UnknownInt1 = r.ReadUInt32();
        UnknownInt2 = r.ReadUInt32();
        UnknownShort3 = r.ReadUInt16();
        NumParticles = r.ReadUInt16();
        NumValid = r.ReadUInt16();
        Particles = r.ReadSArray<Particle>(NumParticles);
        UnknownLink = X<NiObject>.Ref(r);
        ParticleExtra = X<NiParticleModifier>.Ref(r);
        UnknownLink2 = X<NiObject>.Ref(r);
        Trailer = r.ReadByte();
    }
}

public class NiBSPArrayController(NiReader r) : NiParticleSystemController(r) { }

public abstract class NiParticleModifier : NiObject {
    public Ref<NiParticleModifier> NextModifier;
    public Ref<NiParticleSystemController> Controller;

    public NiParticleModifier(NiReader r) : base(r) {
        NextModifier = X<NiParticleModifier>.Ref(r);
        Controller = X<NiParticleSystemController>.Ptr(r);
    }
}

public class NiGravity : NiParticleModifier {
    public float UnknownFloat1;
    public float Force;
    public FieldType Type;
    public Vector3 Position;
    public Vector3 Direction;

    public NiGravity(NiReader r) : base(r) {
        UnknownFloat1 = r.ReadSingle();
        Force = r.ReadSingle();
        Type = (FieldType)r.ReadUInt32();
        Position = r.ReadVector3();
        Direction = r.ReadVector3();
    }
}

public class NiParticleBomb : NiParticleModifier {
    public float Decay;
    public float Duration;
    public float DeltaV;
    public float Start;
    public DecayType DecayType;
    public Vector3 Position;
    public Vector3 Direction;

    public NiParticleBomb(NiReader r) : base(r) {
        Decay = r.ReadSingle();
        Duration = r.ReadSingle();
        DeltaV = r.ReadSingle();
        Start = r.ReadSingle();
        DecayType = (DecayType)r.ReadUInt32();
        Position = r.ReadVector3();
        Direction = r.ReadVector3();
    }
}

public class NiParticleColorModifier : NiParticleModifier {
    public Ref<NiColorData> ColorData;

    public NiParticleColorModifier(NiReader r) : base(r) {
        ColorData = X<NiColorData>.Ref(r);
    }
}

public class NiParticleGrowFade : NiParticleModifier {
    public float Grow;
    public float Fade;

    public NiParticleGrowFade(NiReader r) : base(r) {
        Grow = r.ReadSingle();
        Fade = r.ReadSingle();
    }
}

public class NiParticleMeshModifier : NiParticleModifier {
    public uint NumParticleMeshes;
    public Ref<NiAVObject>[] ParticleMeshes;

    public NiParticleMeshModifier(NiReader r) : base(r) {
        NumParticleMeshes = r.ReadUInt32();
        ParticleMeshes = r.ReadFArray(z => X<NiAVObject>.Ref(r), NumParticleMeshes);
    }
}

public class NiParticleRotation : NiParticleModifier {
    public byte RandomInitialAxis;
    public Vector3 InitialAxis;
    public float RotationSpeed;

    public NiParticleRotation(NiReader r) : base(r) {
        RandomInitialAxis = r.ReadByte();
        InitialAxis = r.ReadVector3();
        RotationSpeed = r.ReadSingle();
    }
}

public abstract class NiTimeController : NiObject {
    public Ref<NiTimeController> NextController;
    public Flags Flags;
    public float Frequency;
    public float Phase;
    public float StartTime;
    public float StopTime;
    public Ref<NiObjectNET> Target;

    public NiTimeController(NiReader r) : base(r) {
        NextController = X<NiTimeController>.Ref(r);
        Flags = (Flags)r.ReadUInt16();
        Frequency = r.ReadSingle();
        Phase = r.ReadSingle();
        StartTime = r.ReadSingle();
        StopTime = r.ReadSingle();
        Target = X<NiObjectNET>.Ptr(r);
    }
}

public class NiUVController : NiTimeController {
    public ushort UnknownShort;
    public Ref<NiUVData> Data;

    public NiUVController(NiReader r) : base(r) {
        UnknownShort = r.ReadUInt16();
        Data = X<NiUVData>.Ref(r);
    }
}

public abstract class NiInterpController(NiReader r) : NiTimeController(r) { }
public abstract class NiSingleInterpController(NiReader r) : NiInterpController(r) { }

public class NiKeyframeController : NiSingleInterpController {
    public Ref<NiKeyframeData> Data;

    public NiKeyframeController(NiReader r) : base(r) {
        Data = X<NiKeyframeData>.Ref(r);
    }
}

public class NiGeomMorpherController : NiInterpController {
    public Ref<NiMorphData> Data;
    public byte AlwaysUpdate;

    public NiGeomMorpherController(NiReader r) : base(r) {
        Data = X<NiMorphData>.Ref(r);
        AlwaysUpdate = r.ReadByte();
    }
}

public abstract class NiBoolInterpController(NiReader r) : NiSingleInterpController(r) { }

public class NiVisController : NiBoolInterpController {
    public Ref<NiVisData> Data;

    public NiVisController(NiReader r) : base(r) {
        Data = X<NiVisData>.Ref(r);
    }
}

public abstract class NiFloatInterpController(NiReader r) : NiSingleInterpController(r) { }

public class NiAlphaController : NiFloatInterpController {
    public Ref<NiFloatData> Data;

    public NiAlphaController(NiReader r) : base(r) {
        Data = X<NiFloatData>.Ref(r);
    }
}

public class NiSkinInstance : NiObject {
    public Ref<NiSkinData> Data;
    public Ref<NiNode> SkeletonRoot;
    public uint NumBones;
    public Ref<NiNode>[] Bones;

    public NiSkinInstance(NiReader r) : base(r) {
        Data = X<NiSkinData>.Ref(r);
        SkeletonRoot = X<NiNode>.Ptr(r);
        NumBones = r.ReadUInt32();
        Bones = r.ReadFArray(z => X<NiNode>.Ptr(r), NumBones);
    }
}

public class NiSkinData : NiObject {
    public NiTransform SkinTransform;
    public uint NumBones;
    public Ref<NiSkinPartition> SkinPartition;
    public BoneData[] BoneList;

    public NiSkinData(NiReader r) : base(r) {
        SkinTransform = new NiTransform(r);
        NumBones = r.ReadUInt32();
        SkinPartition = X<NiSkinPartition>.Ref(r);
        BoneList = r.ReadFArray(z => new BoneData(r), NumBones);
    }
}

public class NiSkinPartition(NiReader r) : NiObject(r) { }

public abstract class NiTexture(NiReader r) : NiObjectNET(r) { }

public class NiSourceTexture : NiTexture {
    public byte UseExternal;
    public string FileName;
    public PixelLayout PixelLayout;
    public MipMapFormat UseMipMaps;
    public AlphaFormat AlphaFormat;
    public byte IsStatic;

    public NiSourceTexture(NiReader r) : base(r) {
        UseExternal = r.ReadByte();
        FileName = r.ReadL32AString();
        PixelLayout = (PixelLayout)r.ReadUInt32();
        UseMipMaps = (MipMapFormat)r.ReadUInt32();
        AlphaFormat = (AlphaFormat)r.ReadUInt32();
        IsStatic = r.ReadByte();
    }
}

public abstract class NiPoint3InterpController : NiSingleInterpController {
    public Ref<NiPosData> Data;

    public NiPoint3InterpController(NiReader r) : base(r) {
        Data = X<NiPosData>.Ref(r);
    }
}

public class NiMaterialProperty : NiProperty {
    public Flags Flags;
    public Color3 AmbientColor;
    public Color3 DiffuseColor;
    public Color3 SpecularColor;
    public Color3 EmissiveColor;
    public float Glossiness;
    public float Alpha;

    public NiMaterialProperty(NiReader r) : base(r) {
        Flags = (Flags)r.ReadUInt16();
        AmbientColor = new Color3(r);
        DiffuseColor = new Color3(r);
        SpecularColor = new Color3(r);
        EmissiveColor = new Color3(r);
        Glossiness = r.ReadSingle();
        Alpha = r.ReadSingle();
    }
}

public class NiMaterialColorController(NiReader r) : NiPoint3InterpController(r) { }

public abstract class NiDynamicEffect : NiAVObject {
    public uint NumAffectedNodeListPointers;
    public uint[] AffectedNodeListPointers;

    public NiDynamicEffect(NiReader r) : base(r) {
        NumAffectedNodeListPointers = r.ReadUInt32();
        AffectedNodeListPointers = r.ReadPArray<uint>("I", NumAffectedNodeListPointers);
    }
}

public class NiTextureEffect : NiDynamicEffect {
    public Matrix4x4 ModelProjectionMatrix;
    public Vector3 ModelProjectionTransform;
    public TexFilterMode TextureFiltering;
    public TexClampMode TextureClamping;
    public TextureType TextureType;
    public CoordGenType CoordinateGenerationType;
    public Ref<NiSourceTexture> SourceTexture;
    public byte ClippingPlane;
    public Vector3 UnknownVector;
    public float UnknownFloat;
    public short PS2L;
    public short PS2K;
    public ushort UnknownShort;

    public NiTextureEffect(NiReader r) : base(r) {
        ModelProjectionMatrix = r.ReadMatrix3x3As4x4();
        ModelProjectionTransform = r.ReadVector3();
        TextureFiltering = (TexFilterMode)r.ReadUInt32();
        TextureClamping = (TexClampMode)r.ReadUInt32();
        TextureType = (TextureType)r.ReadUInt32();
        CoordinateGenerationType = (CoordGenType)r.ReadUInt32();
        SourceTexture = X<NiSourceTexture>.Ref(r);
        ClippingPlane = r.ReadByte();
        UnknownVector = r.ReadVector3();
        UnknownFloat = r.ReadSingle();
        PS2L = r.ReadInt16();
        PS2K = r.ReadInt16();
        UnknownShort = r.ReadUInt16();
    }
}

#endregion
