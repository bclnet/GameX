using GameX.Gamebase.Formats;
using GameX.Gamebase.Formats.Gamebryo;
using OpenX;
using OpenX.Gfx;
using OpenX.Gfx.OpenGL;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Threading.Tasks;
using static GameX.Gamebase.Engines.NifObjectBuilder;
using Object = object;

namespace GameX.Engines.OpenGL;

public static class OpenGLNifObjectBuilder {
    public static async Task<Object> BuildObject(ISource source, object path, bool isStatic, MaterialManager<GLRenderMaterial, int> materialManager) {
        var o = (Binary_Nif)path; var name = o.Name;
        Debug.Assert(name != null && o.Roots.Length > 0);

        // preload textures
        var textureManager = materialManager.TextureManager;
        foreach (var texturePath in o.GetTexturePaths()) textureManager.Preload(source, texturePath);

        // NIF files can have any number of root NiObjects.
        // If there is only one root, instantiate that directly.
        // If there are multiple roots, create a container Object and parent it to the roots.
        if (o.Roots.Length == 1) {
            var rootNiObject = o.Roots[0].Value;
            var gobj = await InstantiateRootNiObject(name, source, isStatic, materialManager, rootNiObject);
            // If the file doesn't contain any NiObjects we are looking for, return an empty Object.
            if (gobj == null) {
                Log.Info($"{name} resulted in a null B_Object when instantiated.");
                gobj = new Object(); // name);
            }
            // If gobj != null and the root NiObject is an NiNode, discard any transformations (Morrowind apparently does).
            else if (rootNiObject is NiNode) {
                //gobj.transform.position = Vector3.zero;
                //gobj.transform.rotation = Quaternion.identity;
                //gobj.transform.localScale = Vector3.one;
            }
            return gobj;
        }
        else {
            Log.Info($"{name} has multiple roots.");
            var parts = new List<IGlDrawable>();
            foreach (var rootRef in o.Roots)
                Collect(await InstantiateRootNiObject(name, source, isStatic, materialManager, rootRef.Value), parts);
            return new OpenGLNifObject(parts);
        }
    }

    static void ApplyNiAVObject(Object obj, NiAVObject s) {
        //obj.transform.position = s.Translation.ToUnity() / MeterInUnits;
        //obj.transform.rotation = s.Rotation.ToUnityQuaternionAsRotation();
        //obj.transform.localScale = s.Scale * Vector3.one;
    }

    static async Task<Object> InstantiateRootNiObject(string name, ISource source, bool isStatic, MaterialManager<GLRenderMaterial, int> materialManager, NiObject s) {
        var gobj = await InstantiateNiObject(source, isStatic, materialManager, s);
        var (shouldAddMissingColliders, isMarker) = ProcessExtraData(s);
        if (name != null && IsMarkerFileName(name)) { shouldAddMissingColliders = false; isMarker = true; }
        // Add colliders to the object if it doesn't already contain one.
        //if (shouldAddMissingColliders && gobj.GetComponentInChildren<Collider>() == null && isStatic) gobj.AddMissingMeshCollidersRecursively();
        //if (isMarker) gobj.SetLayerRecursively(MarkerLayer);
        return gobj;
    }

    static (bool shouldAddMissingColliders, bool isMarker) ProcessExtraData(NiObject s) {
        bool shouldAddMissingColliders = true, isMarker = false;
        if (s is NiObjectNET objNET && objNET.ExtraData != null) {
            var extraData = objNET.ExtraData.Value;
            while (extraData != null) {
                if (extraData is NiStringExtraData z) {
                    if (z.StringData == "NCO" || z.StringData == "NCC") shouldAddMissingColliders = false;
                    else if (z.StringData == "MRK") { shouldAddMissingColliders = false; isMarker = true; }
                }
                extraData = extraData.NextExtraData?.Value;
            }
        }
        return (shouldAddMissingColliders, isMarker);
    }

    /// <summary>
    /// Creates a Object representation of an NiObject.
    /// </summary>
    /// <returns>Returns the created Object, or null if the NiObject does not need its own Object.</returns>
    static Task<Object> InstantiateNiObject(ISource source, bool isStatic, MaterialManager<GLRenderMaterial, int> materialManager, NiObject s)
        => s switch {
            NiTriShape z => InstantiateNiTriShape(source, isStatic, materialManager, z, true, false),
            RootCollisionNode z => InstantiateRcnNode(source, isStatic, materialManager, z),
            //NiBSAnimationNode z => InstantiateNiNode(source, isStatic, materialManager, z),
            NiNode z => InstantiateNiNode(source, isStatic, materialManager, z),
            NiTextureEffect _ => default,
            //NiBSParticleNode _ => default,
            NiRotatingParticles _ => default,
            NiAutoNormalParticles _ => default,
            //NiBillboardNode _ => default,
            _ => throw new NotImplementedException($"Tried to instantiate an unsupported NiObject ({s.GetType().Name}).")
        };

    static async Task<Object> InstantiateNiNode(ISource source, bool isStatic, MaterialManager<GLRenderMaterial, int> materialManager, NiNode s) {
        var parts = new List<IGlDrawable>();
        foreach (var t in s.Children)
            if (t != null) Collect(await InstantiateNiObject(source, isStatic, materialManager, t.Value), parts);
        var obj = new OpenGLNifObject(parts);
        ApplyNiAVObject(obj, s);
        return obj;
    }

    static async Task<Object> InstantiateRcnNode(ISource source, bool isStatic, MaterialManager<GLRenderMaterial, int> materialManager, RootCollisionNode s) {
        var obj = new Object(); // $"Root Collision Node{s.Name}");
        foreach (var t in s.Children)
            if (t != null)
                switch (t.Value) {
                    case NiTriShape z: await InstantiateNiTriShape(source, isStatic, materialManager, z, false, true); break; //.transform.SetParent(obj.transform, false); break;
                    case AvoidNode: break;
                    default: Log.Info($"Unsupported collider NiObject: {t.Value.GetType().Name}"); break;
                }
        ApplyNiAVObject(obj, s);
        return obj;
    }

    //void AddMeshRenderer(Object obj, Mesh mesh, Material material, bool enabled) {
    //    obj.AddComponent<MeshFilter>().mesh = mesh;
    //    var meshRenderer = obj.AddComponent<MeshRenderer>();
    //    meshRenderer.sharedMaterial = material;
    //    meshRenderer.enabled = enabled;
    //    obj.isStatic = IsStatic;
    //}

    //void AddSkinnedMeshRenderer(Object obj, Mesh mesh, Material material, bool enabled) {
    //    var skin = obj.AddComponent<SkinnedMeshRenderer>();
    //    skin.sharedMesh = mesh;
    //    skin.bones = null;
    //    skin.rootBone = null;
    //    skin.sharedMaterial = material;
    //    skin.enabled = enabled;
    //    obj.isStatic = IsStatic;
    //}

    static async Task<Object> InstantiateNiTriShape(ISource source, bool isStatic, MaterialManager<GLRenderMaterial, int> materialManager, NiTriShape s, bool visual, bool collidable) {
        var (vertices, triangles) = ToGeometry((NiTriShapeData)s.Data.Value);
        var obj = visual && vertices != null && vertices.Length > 0 && triangles != null && triangles.Length > 0
            ? (object)new GlMeshDraw(vertices, triangles)
            : new Object();
        //if (visual) {
        //    obj.AddComponent<MeshFilter>().mesh = mesh;
        //    var materialProps = NiAVObjectToMaterialProp(s);
        //    var meshRenderer = obj.AddComponent<MeshRenderer>();
        //    meshRenderer.material = materialManager.CreateMaterial(materialProps).mat;
        //    if (materialProps.Textures == null || s.Flags.HasFlag(Flags.Hidden)) meshRenderer.enabled = false;
        //    obj.isStatic = isStatic;
        //}
        //else if (collidable) {
        //    if (!isStatic) {
        //        obj.AddComponent<BoxCollider>();
        //        obj.AddComponent<Rigidbody>().isKinematic = KinematicRigidbody;
        //    }
        //    else obj.AddComponent<MeshCollider>().sharedMesh = mesh;
        //}
        ApplyNiAVObject(obj, s);
        return obj;
    }

    static void Collect(object obj, List<IGlDrawable> parts) {
        if (obj is IGlDrawable draw) parts.Add(draw);
    }

    static (Vector3[] vertices, int[] triangles) ToGeometry(NiTriShapeData s) {
        var length = s.Vertices.Length;
        // vertex positions
        var vertices = new Vector3[length];
        for (var i = 0; i < vertices.Length; i++) vertices[i] = s.Vertices[i] / MeterInUnits;
        // vertex normals
        Vector3[] normals = null;
        if (s.Normals != null) {
            normals = new Vector3[length];
            for (var i = 0; i < normals.Length; i++) normals[i] = s.Normals[i];
        }
        // vertex UV coordinates
        Vector2[] UVs = null;
        if (s.UVSets != null && s.UVSets.Length > 0) {
            var vals = s.UVSets[0];
            UVs = new Vector2[length];
            for (var i = 0; i < UVs.Length; i++) { ref var z = ref vals[i]; UVs[i] = new Vector2(z.u, z.v); }
        }
        // triangle vertex indices
        var triangles = new int[s.NumTrianglePoints];
        for (var i = 0; i < s.Triangles.Length; i++) {
            var baseI = 3 * i;
            // Reverse triangle winding order.
            triangles[baseI] = s.Triangles[i].v1;
            triangles[baseI + 1] = s.Triangles[i].v3;
            triangles[baseI + 2] = s.Triangles[i].v2;
        }
        return (vertices, triangles);
        //var mesh = new Mesh { vertices = vertices, normals = normals, uv = UVs, triangles = triangles };
        //if (s.Normals == null) mesh.RecalculateNormals();
        //mesh.RecalculateBounds();
        //return mesh;
    }
}

/// <summary>NiTriShape parts collected from one NIF. Each part draws itself.</summary>
public sealed class OpenGLNifObject : IGlDrawable {
    readonly List<IGlDrawable> _parts;
    public OpenGLNifObject(List<IGlDrawable> parts) => _parts = parts ?? [];
    public void DrawGl() {
        foreach (var part in _parts) part.DrawGl();
    }
}
