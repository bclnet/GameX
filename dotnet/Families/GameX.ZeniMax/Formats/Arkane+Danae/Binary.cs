using GameX.ZeniMax.Engines;
using GameX.EA;
using GameX.Uncore.Formats;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
#pragma warning disable CS0649, CS8500

namespace GameX.ZeniMax.Formats.Danae;

#region Binary_Ftl
// https://github.com/OpenSourcedGames/Arx-Fatalis/blob/master/Sources/DANAE/ARX_FTL.cpp#L575

public class Binary_Ftl : IHaveMetaInfo, IWriteToStream {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var ftl = new Binary_Ftl(r);
        FtlObjectBuilder.FixTexturePaths(s, ftl.Obj);
        return Task.FromResult((object)ftl);
    }

    #region Headers

    const int FTL_MAGIC = 0x004c5446;
    const float FTL_VERSION = 0.83257f;

    [StructLayout(LayoutKind.Sequential)]
    struct FTL_HEADER {
        public static (string, int) Struct = ("<6i", 24);
        public int Offset3Ddata;                // -1 = no
        public int OffsetCylinder;              // -1 = no
        public int OffsetProgressiveData;       // -1 = no
        public int OffsetClothesData;           // -1 = no
        public int OffsetCollisionSpheres;      // -1 = no
        public int OffsetPhysicsBox;            // -1 = no
    }

    [StructLayout(LayoutKind.Sequential)]
    struct FTL_3DHEADER {
        public static (string, int) Struct = ("<7i256s", 28 + 256);
        public int NumVertex;
        public int NumFaces;
        public int NumMaps;
        public int NumGroups;
        public int NumAction;
        public int NumSelections;
        public int Origin;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Name;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct FTL_VERTEX {
        public static (string, int) Struct = ($"{TLVERTEX.Struct.Item1}6f", 32 + 24);
        public TLVERTEX Vert;
        public Vector3 V;
        public Vector3 Norm;
        public static E_VERTEX To(FTL_VERTEX s) {
            s.Vert.Color = 0xFF000000;
            return new E_VERTEX {
                Vert = s.Vert,
                V = s.V,
                Norm = s.Norm,
                VWorld = default,
            };
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct FTL_TEXTURE {
        public static (string, int) Struct = ("<256s", 256);
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Name;
        public static E_TEXTURE To(FTL_TEXTURE s) {
            var name = s.Name;
            POLY poly = 0;
            if (name != "") {
                if (name.Contains("NPC_")) poly |= POLY.LATE_MIP;
                if (name.Contains("nocol")) poly |= POLY.NOCOL;
                if (name.Contains("climb")) poly |= POLY.CLIMB; // change string depending on GFX guys
                if (name.Contains("fall")) poly |= POLY.FALL;
                if (name.Contains("lava")) poly |= POLY.LAVA;
                if (name.Contains("water")) poly |= POLY.WATER | POLY.TRANS;
                else if (name.Contains("spider_web")) poly |= POLY.WATER | POLY.TRANS;
                else if (name.Contains("[metal]")) poly |= POLY.METAL;
            }
            return new E_TEXTURE {
                Path = name,
                Poly = poly,
            };
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct FTL_FACE {
        public static (string, int) Struct = ("<4i3Hh6f6h14f", 116);
        public int FaceType;  // 0 = flat, 1 = text, 2 = Double-Side
        public Vector3<int> Rgb;
        public Vector3<ushort> Vid;
        public short TexId;
        public Vector3 U;
        public Vector3 V;
        public Vector3<short> Ou;
        public Vector3<short> Ov;
        public float TransVal;
        public Vector3 Norm;
        public Vector3 Nrmls0; public Vector3 Nrmls1; public Vector3 Nrmls2;
        public float Temp;
        public static E_FACE To(FTL_FACE s) => new() {
            FaceType = s.FaceType,
            TexId = s.TexId,
            Vid = s.Vid,
            U = s.U,
            V = s.V,
            Ou = s.Ou,
            Ov = s.Ov,
            TransVal = s.TransVal,
            Norm = s.Norm,
            Nrmls = [s.Nrmls0, s.Nrmls1, s.Nrmls2],
            Temp = s.Temp,
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    struct FTL_GROUPLIST {
        public static (string, int) Struct = ("<256s3if", 256 + 16);
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Name;
        public int Origin;
        public int NumIndex;
        public int Trash; // Indexes;
        public float Size;
        public static E_GROUPLIST To(FTL_GROUPLIST s, int[] indexes) => new() {
            Name = s.Name,
            Origin = s.Origin,
            NumIndex = s.NumIndex,
            Indexes = indexes,
            Size = s.Size,
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    struct FTL_ACTIONLIST {
        public static (string, int) Struct = ("<256s3i", 256 + 12);
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Name;
        public int Idx; //index vertex;
        public int Act; //action
        public int Sfx; //sfx
        public static E_ACTIONLIST To(FTL_ACTIONLIST s) => new() {
            Name = s.Name,
            Idx = s.Idx,
            Act = s.Act,
            Sfx = s.Sfx,
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    struct FTL_SELECTIONS {
        public static (string, int) Struct = ("<64s2i", 64 + 8);
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] string Name;
        public int NumSelected;
        public int Trash; //Selected;
        public static E_SELECTIONS To(FTL_SELECTIONS s, int[] selected) => new() {
            Name = s.Name,
            NumSelected = s.NumSelected,
            Selected = selected,
        };
    }

    #endregion

    public readonly E_3DOBJ Obj;

    public Binary_Ftl(BinaryReader r) {
        var obj = Obj = new E_3DOBJ();
        var magic = r.ReadUInt32();
        if (magic != FTL_MAGIC) throw new FormatException($"Invalid FTL magic: \"{magic}\".");
        var version = r.ReadSingle();
        if (version != FTL_VERSION) throw new FormatException($"Invalid FLT version: \"{version}\".");
        r.Skip(512); // skip checksum
        var header = r.ReadS<FTL_HEADER>();

        // Check For & Load 3D Data
        if (header.Offset3Ddata != -1) {
            r.Seek(header.Offset3Ddata);
            var s = r.ReadS<FTL_3DHEADER>();
            obj.NumVertex = s.NumVertex;
            obj.NumFaces = s.NumFaces;
            obj.NumMaps = s.NumMaps;
            obj.NumGroups = s.NumGroups;
            obj.NumAction = s.NumAction;
            obj.NumSelections = s.NumSelections;
            obj.Origin = s.Origin;
            obj.File = s.Name;
            obj.Vertexs = s.NumVertex > 0 ? [.. r.ReadSArray<FTL_VERTEX>(s.NumVertex).Select(FTL_VERTEX.To)] : null; obj.Point0 = s.NumVertex > 0 ? obj.Vertexs[obj.Origin].V : default;
            obj.Faces = s.NumFaces > 0 ? [.. r.ReadSArray<FTL_FACE>(s.NumFaces).Select(FTL_FACE.To)] : null;
            obj.Textures = s.NumMaps > 0 ? [.. r.ReadSEach<FTL_TEXTURE>(s.NumMaps).Select(FTL_TEXTURE.To)] : null;
            obj.Groups = s.NumGroups > 0 ? [.. r.ReadSEach<FTL_GROUPLIST>(s.NumGroups).Select(s => FTL_GROUPLIST.To(s, s.NumIndex > 0 ? r.ReadPArray<int>("i", s.NumIndex) : null))] : null;
            obj.Actions = s.NumAction > 0 ? [.. r.ReadSEach<FTL_ACTIONLIST>(s.NumAction).Select(FTL_ACTIONLIST.To)] : null;
            obj.Selections = s.NumSelections > 0 ? [.. r.ReadSEach<FTL_SELECTIONS>(s.NumSelections).Select(s => FTL_SELECTIONS.To(s, r.ReadPArray<int>("i", s.NumSelected)))] : null;
        }

        // collision spheres
        if (header.OffsetCollisionSpheres != -1) {
            r.Seek(header.OffsetCollisionSpheres);
            obj.Spheres = r.ReadL32SArray<COLLISION_SPHERE>();
        }

        // progressive data
        if (header.OffsetProgressiveData != -1) {
            r.Seek(header.OffsetProgressiveData);
            var numVertex = r.ReadInt32();
            r.Skip(PROGRESSIVE_DATA.SIZEOF * numVertex);
        }

        // clothes data
        if (header.OffsetClothesData != -1) {
            r.Seek(header.OffsetClothesData);
            int numCvert = r.ReadInt32(), numSprings = r.ReadInt32();
            obj.Cdata = new CLOTHES_DATA {
                Cvert = r.ReadSArray<CLOTHESVERTEX>(numCvert),
                Springs = r.ReadSArray<E_SPRINGS>(numSprings),
            };
        }

        // process
        obj.CenterObjectCoordinates();
        obj.CreateCedricData();
        obj.PrecomputeFastAccess();
    }

    public void WriteToStream(Stream stream) => this.Serialize(stream);
    public override string ToString() => this.Serialize();

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = "Name", Value = this }),
        new("FTL", items: [
            new($"Obj: {Obj}"),
        ])
    ];
}

#endregion

#region Binary_Fts
// https://github.com/OpenSourcedGames/Arx-Fatalis/blob/master/Sources/EERIE/EERIEPoly.cpp#L3755

public unsafe class Binary_Fts : IHaveMetaInfo, IWriteToStream {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Fts(r));

    #region Headers

    struct ANCHOR_DATA {
        public Vector3 Pos;
        public short NumLinked;
        public short Flags;
        public int[] Linked;
        public float Radius;
        public float Height;
    }

    public struct E_BKG_INFO {
        public byte Treat;
        public bool Nothing;
        public short NumPoly;
        public short NumIAnchors;
        public short NumPolyin;
        public float FrustrumMinY;
        public float FrustrumMaxY;
        public E_POLY[] Polydata;
        //public E_POLY[][] Polyin;
        public int[] IAnchors; // index on anchors list
        public int Flags;
        public float TileMinY;
        public float TileMaxY;
        //public static implicit operator E_BKG_INFO(F_SCENE_INFO s) => new() {
        //    FaceType = s.FaceType,
        //    TexId = s.TexId,
        //    U = s.U,
        //    V = s.V,
        //    Ou = s.Ou,
        //    Ov = s.Ov,
        //    TransVal = s.TransVal,
        //    Norm = s.Norm,
        //    Nrmls = [s.Nrmls0, s.Nrmls1, s.Nrmls2],
        //    Temp = s.Temp,
        //};
    }

    struct E_SMINMAX {
        public short Min;
        public short Max;
    }

    //const int MAX_GOSUB = 10;
    //const int MAX_SHORTCUT = 80;
    //const int MAX_SCRIPTTIMERS = 5;
    //const int FBD_TREAT = 1;
    //const int FBD_NOTHING = 2;

    struct F_BKG_DATA {
        public byte Treat;
        public byte Nothing;
        public short NumPoly;
        public short NumIAnchors;
        public short NumPolyin;
        public int Flags;
        public float FrustrumMinY;
        public float FrustrumMaxY;
        public E_POLY[] Polydata;
        public E_POLY[][] Polyin;
        public int[] IAnchors; // index on anchors list
    }

    const int MAX_BKGX = 160, MAX_BKGZ = 160, BKG_SIZX = 100, BKG_SIZZ = 100;

    class E_BACKGROUND {
        public F_BKG_DATA[,] fastdata = new F_BKG_DATA[MAX_BKGX, MAX_BKGZ];
        public int exist = 1;
        public short XSize;
        public short ZSize;
        public short Xdiv;
        public short Zdiv;
        public float Xmul;
        public float Zmul;
        public E_BKG_INFO[] Backg;
        public Vector3 Ambient;
        public Vector3 Ambient255;
        public E_SMINMAX[] MinMax;
        public int NumAnchors;
        public ANCHOR_DATA[] Anchors;
        public string Name;
        public E_BACKGROUND(short sx = MAX_BKGX, short sz = MAX_BKGZ, short xdiv = BKG_SIZX, short zdiv = BKG_SIZZ) {
            XSize = sx;
            ZSize = sz;
            if (xdiv < 0) xdiv = 1;
            if (zdiv < 0) zdiv = 1;
            Xdiv = xdiv;
            Zdiv = zdiv;
            Xmul = 1f / Xdiv;
            Zmul = 1f / Zdiv;
            Backg = new E_BKG_INFO[sx * sz];
            for (var i = 0; i < Backg.Length; i++) Backg[i].Nothing = true;
            MinMax = new E_SMINMAX[sz];
            for (var i = 0; i < MinMax.Length; i++) { MinMax[i].Min = 9999; MinMax[i].Max = -1; }
        }
    }

    //const float NON_PORTAL_VERSION = 0.136f;
    const float FTS_VERSION = 0.141f;
    //const int SIZ_WRK = 10;

    [StructLayout(LayoutKind.Sequential)]
    struct FTS_HEADER {
        public static (string, int) Struct = ("<256sifi3i", 256 + 24);
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Path;
        public int Count;
        public float Version;
        public int Compressedsize;
        public fixed int Pad[3];
    }

    [StructLayout(LayoutKind.Sequential)]
    struct FTS_HEADER2 {
        public static (string, int) Struct = ("<256s", 256);
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Path;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct F_VERTEX {
        //public static (string, int) Struct = ("<5f", 20);
        public float sy;
        public float ssx;
        public float ssz;
        public float stu;
        public float stv;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct F_POLY {
        public static (string, int) Struct = ("<20fi20fi2h", 172);
        public F_VERTEX V0; public F_VERTEX V1; public F_VERTEX V2; public F_VERTEX V3;
        public int TexPtr;
        public Vector3 Norm; public Vector3 Norm2;
        public Vector3 Nrml0; public Vector3 Nrml1; public Vector3 Nrml2; public Vector3 Nrml3;
        public float TransVal;
        public float Area;
        public POLY Type;
        public short Room;
        public short Paddy;
        public static E_POLY To(F_POLY s, E_TEXTURE[] textures, E_BACKGROUND bkg) {
            static void DeclareEGInfo(E_BACKGROUND bkg, float x, float y, float z) {
                var posx = (int)(float)(x * bkg.Xmul);
                if (posx < 0) return;
                else if (posx >= bkg.XSize) return;
                var posz = (int)(float)(z * bkg.Zmul);
                if (posz < 0) return;
                else if (posz >= bkg.ZSize) return;
                ref E_BKG_INFO eg = ref bkg.Backg[posx + posz * bkg.XSize];
                eg.Nothing = false;
            }

            var texPtr = s.TexPtr;
            var t = new E_POLY {
                Room = s.Room,
                Area = s.Area,
                Norm = s.Norm,
                Norm2 = s.Norm2,
                Nrml = [s.Nrml0, s.Nrml1, s.Nrml2, s.Nrml3],
                Tex = texPtr != 0 ? textures.FirstOrDefault(x => x.Id == texPtr) : null,
                TransVal = s.TransVal,
                Type = s.Type,
                V = [
                    new() { Color = 0xFFFFFFFF, Rhw = 1f, Specular = 1, S = new Vector3(s.V0.ssx, s.V0.sy, s.V0.ssz), T = new Vector2(s.V0.stu, s.V0.stv) },
                    new() { Color = 0xFFFFFFFF, Rhw = 1f, Specular = 1, S = new Vector3(s.V1.ssx, s.V1.sy, s.V1.ssz), T = new Vector2(s.V1.stu, s.V1.stv) },
                    new() { Color = 0xFFFFFFFF, Rhw = 1f, Specular = 1, S = new Vector3(s.V2.ssx, s.V2.sy, s.V2.ssz), T = new Vector2(s.V2.stu, s.V2.stv) },
                    new() { Color = 0xFFFFFFFF, Rhw = 1f, Specular = 1, S = new Vector3(s.V3.ssx, s.V3.sy, s.V3.ssz), T = new Vector2(s.V3.stu, s.V3.stv) },
                ]
            };

            // clone v
            t.Tv = (TLVERTEX[])t.V.Clone();
            for (var kk = 0; kk < 4; kk++) t.Tv[kk].Color = 0xFF000000;

            // re-center
            int to; float div;
            if ((s.Type & POLY.QUAD) != 0) { to = 4; div = 0.25f; }
            else { to = 3; div = 0.333333333333f; }
            t.Center = Vector3.Zero;
            for (var h = 0; h < to; h++) {
                t.Center += t.V[h].S;
                if (h != 0) {
                    t.Max.X = Math.Max(t.Max.X, t.V[h].S.X); t.Min.X = Math.Min(t.Min.X, t.V[h].S.X);
                    t.Max.Y = Math.Max(t.Max.Y, t.V[h].S.Y); t.Min.Y = Math.Min(t.Min.Y, t.V[h].S.Y);
                    t.Max.Z = Math.Max(t.Max.Z, t.V[h].S.Z); t.Min.Z = Math.Min(t.Min.Z, t.V[h].S.Z);
                }
                else t.Min = t.Max = t.V[0].S;
            }
            t.Center *= div;

            // distance
            var dist = 0f;
            for (var h = 0; h < to; h++) dist = Math.Max(dist, Vector3.Distance(t.V[h].S, t.Center));
            t.V[0].Rhw = dist;

            // declare
            DeclareEGInfo(bkg, t.Center.X, t.Center.Y, t.Center.Z);
            DeclareEGInfo(bkg, t.V[0].S.X, t.V[0].S.Y, t.V[0].S.Z);
            DeclareEGInfo(bkg, t.V[1].S.X, t.V[1].S.Y, t.V[1].S.Z);
            DeclareEGInfo(bkg, t.V[2].S.X, t.V[2].S.Y, t.V[2].S.Z);
            if ((s.Type & POLY.QUAD) != 0) DeclareEGInfo(bkg, t.V[3].S.X, t.V[3].S.Y, t.V[3].S.Z);
            return t;
        }
    }

    struct F_SCENE_HEADER {
        public static (string, int) Struct = ("<f5i6f2i", 56);
        public float Version;
        public int SizeX;
        public int SizeZ;
        public int NumTextures;
        public int NumPolys;
        public int NumAnchors;
        public Vector3 PlayerPos;
        public Vector3 MscenePos;
        public int NumPortals;
        public int NumRooms;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct F_TEXTURE_CONTAINER {
        public static (string, int) Struct = ("<2i256s", 8 + 256);
        public int TcPtr;
        public int TempPtr;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Fic;
        public static E_TEXTURE To(F_TEXTURE_CONTAINER s) => new() {
            Id = s.TcPtr,
            Path = s.Fic
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    struct F_ANCHOR_DATA {
        public static (string, int) Struct = ("<5f2h", 24);
        public Vector3 Pos;
        public float Radius;
        public float Height;
        public short NumLinked;
        public short Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct F_SCENE_INFO {
        public static (string, int) Struct = ("<2I", 8);
        public int NumPoly;
        public int NumIAnchors;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ROOM_DIST_DATA { //:includes ROOM_DIST_DATA_SAVE
        public static (string, int) Struct = ("<7f", 28);
        public float Distance; // -1 means use truedist
        public Vector3 StartPos;
        public Vector3 EndPos;
    }

    public class F_LEVEL {
        public Vector3 PlayerPos;
        public Vector3 MscenePos;
        public E_TEXTURE[] Textures;
        public E_BKG_INFO[] Backg;
        public E_PORTAL_DATA Portals;
        public int NumRoomDistance;
        public ROOM_DIST_DATA[] RoomDistance;
    }

    #endregion

    public readonly F_LEVEL Level;
    readonly E_BACKGROUND Bkg;

    public Binary_Fts(BinaryReader r) {
        static void SetRoomDistance(F_LEVEL level, long i, long j, ROOM_DIST_DATA rdd) {
            if (i < 0 || j < 0 || i >= level.NumRoomDistance || j >= level.NumRoomDistance || level.RoomDistance == null) return;
            level.RoomDistance[i + j * level.NumRoomDistance] = rdd;
        }

        var header = r.ReadS<FTS_HEADER>();
        if (header.Version != FTS_VERSION) throw new FormatException("BAD MAGIC");
        if (header.Count > 0) {
            var count = 0;
            while (count < header.Count) {
                r.ReadS<FTS_HEADER2>();
                r.Skip(512); // skip check
                count++;
                if (count > 60) throw new FormatException("BAD HEADER");
            }
        }

        int i, j;
        Level = new F_LEVEL();
        Bkg = new E_BACKGROUND();
        var s = new MemoryStream(r.DecompressBlast((int)(r.BaseStream.Length - r.BaseStream.Position), header.Compressedsize));
        using var r2 = new BinaryReader(s);
        {
            // read
            var fsh = r2.ReadS<F_SCENE_HEADER>();
            if (fsh.Version != FTS_VERSION) throw new FormatException("BAD MAGIC");
            if (fsh.SizeX != Bkg.XSize) throw new FormatException("BAD HEADER");
            if (fsh.SizeZ != Bkg.ZSize) throw new FormatException("BAD HEADER");
            Level.PlayerPos = fsh.PlayerPos;
            Level.MscenePos = fsh.MscenePos;
            //Log.Info($"Header2: {r2.Tell():x}, 56");

            // textures
            var textures = Level.Textures = [.. r2.ReadSArray<F_TEXTURE_CONTAINER>(fsh.NumTextures).Select(F_TEXTURE_CONTAINER.To)];
            //Log.Info($"Texture: {r2.Tell():x}");

            // backg
            var backg = Bkg.Backg;
            for (j = 0; j < fsh.SizeZ; j++)
                for (i = 0; i < fsh.SizeX; i++) {
                    ref E_BKG_INFO bi = ref backg[i + j * fsh.SizeX];
                    var fsi = r2.ReadS<F_SCENE_INFO>();
                    //if (fsi.NumPoly > 0) Log.Info($"F[{j},{i}]: {r2.Tell():x}, {fsi.NumPoly}, {fsi.NumIAnchors}");
                    bi.NumIAnchors = (short)fsi.NumIAnchors;
                    bi.NumPoly = (short)fsi.NumPoly;
                    bi.Polydata = fsi.NumPoly > 0 ? [.. r2.ReadSArray<F_POLY>(fsi.NumPoly).Select(s => F_POLY.To(s, textures, Bkg))] : null;
                    bi.Treat = 0;
                    bi.Nothing = fsi.NumPoly == 0;
                    bi.FrustrumMaxY = -99999999f;
                    bi.FrustrumMinY = 99999999f;
                    bi.IAnchors = fsi.NumIAnchors <= 0 ? null : r2.ReadPArray<int>("i", fsi.NumIAnchors);
                }
            //Log.Info($"Background: {r2.Tell():x}");

            // anchors
            Bkg.NumAnchors = fsh.NumAnchors;
            var anchors = Bkg.Anchors = fsh.NumAnchors > 0 ? new ANCHOR_DATA[fsh.NumAnchors] : null;
            for (i = 0; i < fsh.NumAnchors; i++) {
                ref ANCHOR_DATA a = ref anchors[i];
                var fad = r2.ReadS<F_ANCHOR_DATA>();
                a.Flags = fad.Flags;
                a.Pos = fad.Pos;
                a.NumLinked = fad.NumLinked;
                a.Height = fad.Height;
                a.Radius = fad.Radius;
                a.Linked = fad.NumLinked > 0 ? r2.ReadPArray<int>("i", fad.NumLinked) : null;
            }
            //Log.Info($"Anchors: {r2.Tell():x}");

            // rooms
            E_PORTAL_DATA portals = null;
            if (fsh.NumRooms > 0) {
                portals = Level.Portals = new E_PORTAL_DATA {
                    NumRooms = fsh.NumRooms,
                    Room = new E_ROOM_DATA[fsh.NumRooms + 1],
                    NumTotal = fsh.NumPortals,
                    Portals = [.. r2.ReadSArray<E_SAVE_PORTALS>(fsh.NumPortals).Select(E_SAVE_PORTALS.To)],
                };
                for (i = 0; i < portals.NumRooms + 1; i++) {
                    var x = r2.ReadS<E_SAVE_ROOM_DATA>();
                    portals.Room[i] = new E_ROOM_DATA {
                        NumPortals = x.NumPortals,
                        NumPolys = x.NumPolys,
                        Portals = x.NumPortals > 0 ? r2.ReadPArray<int>("i", x.NumPortals) : null,
                        EpData = x.NumPolys > 0 ? r2.ReadSArray<EP_DATA>(x.NumPolys) : null,
                    };
                }
            }
            //Log.Info($"Portals: {r2.Tell():x}");
            if (portals != null) {
                var numRoomDistance = Level.NumRoomDistance = portals.NumRooms + 1;
                Level.RoomDistance = new ROOM_DIST_DATA[numRoomDistance * numRoomDistance];
                for (var n = 0; n < numRoomDistance; n++)
                    for (var m = 0; m < numRoomDistance; m++)
                        SetRoomDistance(Level, m, n, r2.ReadS<ROOM_DIST_DATA>());
            }
            else { Level.NumRoomDistance = 0; Level.RoomDistance = null; }
            //Log.Info($"RoomDistance: {r2.Tell():x}");
        }
        ComputePolyIn();
        Level.Backg = Bkg.Backg;
        //PATHFINDER_Create();
        //PORTAL_Blend_Portals_And_Rooms();
        //ComputePortalVertexBuffer();
    }

    static void ComputePolyIn() {
    }

    public void WriteToStream(Stream stream) => this.Serialize(stream);
    public override string ToString() => this.Serialize();

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag)
        => [
            new(null, new MetaContent { Type = "Text", Name = "Name", Value = this }),
            new("FTS", items: [
                new($"Level: {Level}"),
                new($"Bkg: {Bkg}"),
            ])
        ];
}

#endregion

#region Binary_Tea
// https://github.com/OpenSourcedGames/Arx-Fatalis/blob/master/Sources/EERIE/EERIEobject.cpp#L264

public unsafe class Binary_Tea : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Tea(r));

    #region Headers

    const float DIV24 = 0.0416666666666666666667f;

    [StructLayout(LayoutKind.Sequential)]
    unsafe struct THEA_HEADER {
        public static (string, int) Struct = ("<20sI256s3i", 292);
        public fixed byte Identity[20];
        public uint Version;
        public fixed byte AnimName[256];
        public int NbFrames;
        public int NbGroups;
        public int NbKeyFrames;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct THEA_KEYFRAME {
        public static (string, int) Struct = ("<8i", 32);
        public int NumFrame;
        public int FlagFrame;
        public int MasterKeyFrame;
        public int KeyFrame;
        public int KeyMove;
        public int KeyOrient;
        public int KeyMorph;
        public int TimeFrame;
    }

    [StructLayout(LayoutKind.Sequential)]
    unsafe struct THEA_KEYFRAME_2015 {
        public static (string, int) Struct = ("<2i256s6i", 288);
        public int NumFrame;
        public int FlagFrame;
        public fixed byte InfoFrame[256];
        public int MasterKeyFrame;
        public int KeyFrame;
        public int KeyMove;
        public int KeyOrient;
        public int KeyMorph;
        public int TimeFrame;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct THEA_KEYMOVE {
        public static (string, int) Struct = ("<3f", 12);
        public float X;
        public float Y;
        public float Z;
    }

    // On disk w, x, y, z. Runtime Quaternion is x, y, z, w.
    [StructLayout(LayoutKind.Sequential)]
    struct ArxQuat {
        public static (string, int) Struct = ("<4f", 16);
        public float W;
        public float X;
        public float Y;
        public float Z;
    }

    [StructLayout(LayoutKind.Sequential)]
    unsafe struct THEO_GROUPANIM {
        public static (string, int) Struct = ("<i8s4f3f3f", 52);
        public int KeyGroup;
        public fixed byte Angle[8];
        public float QuatW;
        public float QuatX;
        public float QuatY;
        public float QuatZ;
        public Vector3 Translate;
        public Vector3 Zoom;
    }

    [StructLayout(LayoutKind.Sequential)]
    unsafe struct THEA_SAMPLE {
        public static (string, int) Struct = ("<256si", 260);
        public fixed byte SampleName[256];
        public int SampleSize;
    }

    #endregion

    public readonly string Name;
    public readonly uint Version;
    public readonly E_ANIM Anim;

    public Binary_Tea(BinaryReader r) {
        var th = r.ReadS<THEA_HEADER>();
        if (th.Version < 2014) throw new FormatException($"Invalid TEA Version: {th.Version}");
        _ = UnsafeX.FixedAStringScan(th.Identity, 20);
        Name = UnsafeX.FixedAStringScan(th.AnimName, 256);
        Version = th.Version;
        var eerie = Anim = new E_ANIM();
        eerie.NbGroups = th.NbGroups;
        eerie.NbKeyFrames = th.NbKeyFrames;
        eerie.Frames = new E_FRAME[th.NbKeyFrames];
        eerie.Groups = new E_GROUP[th.NbKeyFrames * th.NbGroups];
        eerie.VoidGroups = new byte[th.NbGroups];
        for (var i = 0; i < th.NbKeyFrames; i++) {
            THEA_KEYFRAME_2015 tkf2015;
            if (th.Version >= 2015) tkf2015 = r.ReadS<THEA_KEYFRAME_2015>();
            else {
                var tkf = r.ReadS<THEA_KEYFRAME>();
                tkf2015 = default;
                tkf2015.NumFrame = tkf.NumFrame;
                tkf2015.FlagFrame = tkf.FlagFrame;
                tkf2015.MasterKeyFrame = tkf.MasterKeyFrame;
                tkf2015.KeyFrame = tkf.KeyFrame;
                tkf2015.KeyMove = tkf.KeyMove;
                tkf2015.KeyOrient = tkf.KeyOrient;
                tkf2015.KeyMorph = tkf.KeyMorph;
                tkf2015.TimeFrame = tkf.TimeFrame;
            }
            eerie.Frames[i].MasterKeyFrame = tkf2015.MasterKeyFrame;
            eerie.Frames[i].NumFrame = tkf2015.NumFrame;
            eerie.Frames[i].FRotate = (short)tkf2015.KeyOrient;
            eerie.Frames[i].FTranslate = (short)tkf2015.KeyMove;
            tkf2015.TimeFrame = tkf2015.NumFrame * 1000; // file time_frame is discarded
            eerie.Frames[i].Time = tkf2015.TimeFrame * DIV24;
            eerie.AnimTime += tkf2015.TimeFrame;
            eerie.Frames[i].Flag = tkf2015.FlagFrame;
            if (tkf2015.KeyMove == 1) {
                var tkm = r.ReadS<THEA_KEYMOVE>();
                eerie.Frames[i].Translate = new Vector3(tkm.X, tkm.Y, tkm.Z);
            }
            if (tkf2015.KeyOrient == 1) {
                r.Skip(8); // THEO_ANGLE
                var quat = r.ReadS<ArxQuat>();
                eerie.Frames[i].Quat = new Quaternion(quat.X, quat.Y, quat.Z, quat.W);
            }
            if (tkf2015.KeyMorph == 1) r.Skip(16); // THEA_MORPH
            for (var j = 0; j < th.NbGroups; j++) {
                var tga = r.ReadS<THEO_GROUPANIM>();
                var idx = j + i * th.NbGroups;
                eerie.Groups[idx].Key = tga.KeyGroup;
                eerie.Groups[idx].Quat = new Quaternion(tga.QuatX, tga.QuatY, tga.QuatZ, tga.QuatW);
                eerie.Groups[idx].Translate = tga.Translate;
                eerie.Groups[idx].Zoom = tga.Zoom;
            }
            var numSample = r.ReadInt32();
            eerie.Frames[i].Sample = -1;
            if (numSample != -1) {
                var ts = r.ReadS<THEA_SAMPLE>();
                r.Skip(ts.SampleSize);
                eerie.Frames[i].SampleName = UnsafeX.FixedAStringScan(ts.SampleName, 256);
            }
            r.ReadInt32(); // num_sfx, discarded
        }
        for (var i = 0; i < th.NbKeyFrames; i++) {
            if (eerie.Frames[i].FTranslate == 0) {
                var k = i;
                while (k >= 0 && eerie.Frames[k].FTranslate == 0) k--;
                var j = i;
                while (j < th.NbKeyFrames && eerie.Frames[j].FTranslate == 0) j++;
                if (j < th.NbKeyFrames && k >= 0) {
                    var r1 = GetTimeBetweenKeyFrames(eerie, k, i);
                    var r2 = GetTimeBetweenKeyFrames(eerie, i, j);
                    var tot = 1f / (r1 + r2);
                    r1 *= tot;
                    r2 *= tot;
                    var a = eerie.Frames[j].Translate;
                    var b = eerie.Frames[k].Translate;
                    eerie.Frames[i].Translate = new Vector3(a.X * r1 + b.X * r2, a.Y * r1 + b.Y * r2, a.Z * r1 + b.Z * r2);
                }
            }
            if (eerie.Frames[i].FRotate == 0) {
                var k = i;
                while (k >= 0 && eerie.Frames[k].FRotate == 0) k--;
                var j = i;
                while (j < th.NbKeyFrames && eerie.Frames[j].FRotate == 0) j++;
                if (j < th.NbKeyFrames && k >= 0) {
                    var r1 = GetTimeBetweenKeyFrames(eerie, k, i);
                    var r2 = GetTimeBetweenKeyFrames(eerie, i, j);
                    var tot = 1f / (r1 + r2);
                    r1 *= tot;
                    r2 *= tot;
                    var a = eerie.Frames[j].Quat;
                    var b = eerie.Frames[k].Quat;
                    eerie.Frames[i].Quat = new Quaternion(a.X * r1 + b.X * r2, a.Y * r1 + b.Y * r2, a.Z * r1 + b.Z * r2, a.W * r1 + b.W * r2);
                }
            }
        }
        for (var i = 0; i < th.NbKeyFrames; i++) {
            eerie.Frames[i].FTranslate = 1;
            eerie.Frames[i].FRotate = 1;
        }
        for (var i = 0; i < eerie.NbGroups; i++) {
            var voidd = 1;
            for (var j = 0; j < eerie.NbKeyFrames; j++) {
                var g = eerie.Groups[i + j * eerie.NbGroups];
                if (g.Quat.X != 0f || g.Quat.Y != 0f || g.Quat.Z != 0f || g.Quat.W != 1f
                    || g.Translate.X != 0f || g.Translate.Y != 0f || g.Translate.Z != 0f
                    || g.Zoom.X != 0f || g.Zoom.Y != 0f || g.Zoom.Z != 0f) { voidd = 0; break; }
            }
            if (voidd != 0) eerie.VoidGroups[i] = 1;
        }
        eerie.AnimTime = (float)th.NbFrames * 1000f * DIV24;
        if (eerie.AnimTime < 1) eerie.AnimTime = 1;
    }

    static float GetTimeBetweenKeyFrames(E_ANIM ea, int f1, int f2) {
        if (ea == null) return 0;
        if (f1 < 0) return 0;
        if (f1 > ea.NbKeyFrames - 1) return 0;
        if (f2 < 0) return 0;
        if (f2 > ea.NbKeyFrames - 1) return 0;
        var time = 0f;
        for (var kk = f1 + 1; kk <= f2; kk++) time += ea.Frames[kk].Time;
        return time;
    }

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = "Name", Value = this }),
        new("TEA", items: [
            new($"Anim: {Anim}"),
        ])
    ];
}

#endregion

#region Binary_Cin
// https://github.com/arx/ArxLibertatis/blob/master/src/cinematic/CinematicLoad.cpp
// https://github.com/arx/ArxLibertatis/blob/ArxFatalis-1.21/Sources/DANAE/ARX_C_loadsave.cpp

public class Binary_Cin : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Cin(r));

    public const int Version175 = (1 << 16) | 75;
    public const int Version176 = (1 << 16) | 76;

    public class C_BITMAP { public int Scale; public string Path; }
    public class C_SOUND { public short Id; public string Path; }
    public class C_LIGHT { public Vector3 Pos, Color; public float Fallin, Fallout, Intensity, Intensiternd; }
    public class C_KEY {
        public int Frame, NumBitmap, Fx;
        public short TypeInterp, Force;
        public Vector3 Pos;
        public float AngZ;
        public int Color, ColorD, ColorF;
        public float Speed;
        public C_LIGHT Light;
        public Vector3 PosGrille;
        public float AngZGrille, SpeedTrack;
        public int[] IdSound;
    }

    public readonly int Version;
    public readonly C_BITMAP[] Bitmaps;
    public readonly C_SOUND[] Sounds;
    public readonly int StartFrame, EndFrame, NbKey, Pause;
    public readonly float CurrFrame, Fps;
    public readonly C_KEY[] Keys;

    static string ReadZ(BinaryReader r) {
        var s = "";
        byte b;
        while ((b = r.ReadByte()) != 0) s += (char)b;
        return s;
    }

    static Vector3 ReadVec(BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

    static C_LIGHT ReadLight(BinaryReader r) {
        var l = new C_LIGHT {
            Pos = ReadVec(r),
            Fallin = r.ReadSingle(),
            Fallout = r.ReadSingle(),
            Color = ReadVec(r),
            Intensity = r.ReadSingle(),
            Intensiternd = r.ReadSingle(),
        };
        r.ReadInt32(); r.ReadInt32();
        return l;
    }

    public Binary_Cin(BinaryReader r) {
        var magic = ReadZ(r);
        if (magic != "KFA") throw new FormatException($"BAD MAGIC: {magic}");
        Version = r.ReadInt32();
        if (Version != Version175 && Version != Version176) throw new FormatException($"Invalid CIN Version: {Version}");
        ReadZ(r);
        var nbitmaps = r.ReadInt32();
        Bitmaps = new C_BITMAP[nbitmaps];
        for (var i = 0; i < nbitmaps; i++) Bitmaps[i] = new C_BITMAP { Scale = r.ReadInt32(), Path = ReadZ(r) };
        var nsounds = r.ReadInt32();
        Sounds = new C_SOUND[nsounds];
        for (var i = 0; i < nsounds; i++) {
            short id = 0;
            if (Version >= Version176) id = r.ReadInt16();
            Sounds[i] = new C_SOUND { Id = id, Path = ReadZ(r) };
        }
        StartFrame = r.ReadInt32();
        EndFrame = r.ReadInt32();
        CurrFrame = r.ReadSingle();
        Fps = r.ReadSingle();
        NbKey = r.ReadInt32();
        Pause = r.ReadInt32();
        Keys = new C_KEY[NbKey];
        for (var i = 0; i < NbKey; i++) {
            var k = new C_KEY {
                Frame = r.ReadInt32(),
                NumBitmap = r.ReadInt32(),
                Fx = r.ReadInt32(),
                TypeInterp = r.ReadInt16(),
                Force = r.ReadInt16(),
                Pos = ReadVec(r),
                AngZ = r.ReadSingle(),
                Color = r.ReadInt32(),
                ColorD = r.ReadInt32(),
                ColorF = r.ReadInt32(),
            };
            if (Version <= Version175) {
                k.IdSound = [r.ReadInt32()];
                k.Speed = r.ReadSingle();
                k.Light = ReadLight(r);
                k.PosGrille = ReadVec(r);
                k.AngZGrille = r.ReadSingle();
                k.SpeedTrack = r.ReadSingle();
            }
            else {
                k.Speed = r.ReadSingle();
                k.Light = ReadLight(r);
                k.PosGrille = ReadVec(r);
                k.AngZGrille = r.ReadSingle();
                k.SpeedTrack = r.ReadSingle();
                k.IdSound = new int[16];
                for (var n = 0; n < 16; n++) k.IdSound[n] = r.ReadInt32();
            }
            Keys[i] = k;
        }
    }

    public override string ToString() => $"KFA {Version} bitmaps={Bitmaps.Length} sounds={Sounds.Length} keys={NbKey}";

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = "Name", Value = this }),
        new("CIN", items: [
            new($"Version: {Version}"),
            new($"Bitmaps: {Bitmaps.Length}"),
            new($"Sounds: {Sounds.Length}"),
            new($"Keys: {NbKey}"),
        ])
    ];
}

#endregion

#region Binary_Flt
// https://github.com/arx/ArxLibertatis/blob/master/src/scene/LoadLevel.cpp
// https://github.com/arx/ArxLibertatis/blob/master/src/scene/LevelFormat.h

public class Binary_Flt : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Flt(r));

    public class L_LIGHT {
        public Vector3 Pos, Rgb, ExFlicker;
        public float Fallstart, Fallend, Intensity, I, ExRadius, ExFrequency, ExSize, ExSpeed, ExFlaresize;
        public int Extras;
    }

    public readonly float Version;
    public readonly string Ident, LastUser;
    public readonly int Time, NbShadow, NbIgnored, NbBkg, ViewMode, ModeLight;
    public readonly L_LIGHT[] Lights;
    public readonly uint[] Colors;

    static string ReadFixed(BinaryReader r, int n) {
        var b = r.ReadBytes(n);
        var z = Array.IndexOf(b, (byte)0);
        if (z < 0) z = b.Length;
        var s = "";
        for (var i = 0; i < z; i++) s += (char)b[i];
        return s;
    }

    public Binary_Flt(BinaryReader r) {
        var length = (int)(r.BaseStream.Length - r.BaseStream.Position);
        var raw = r.DecompressBlast(length, length);
        using var r2 = new BinaryReader(new MemoryStream(raw));
        Version = r2.ReadSingle();
        Ident = ReadFixed(r2, 16);
        if (Ident != "DANAE_LLH_FILE") throw new FormatException($"BAD MAGIC: {Ident}");
        LastUser = ReadFixed(r2, 256);
        Time = r2.ReadInt32();
        var nbLights = r2.ReadInt32();
        NbShadow = r2.ReadInt32();
        NbIgnored = r2.ReadInt32();
        NbBkg = r2.ReadInt32();
        r2.Skip(256 * 4 + 256 * 4 + 4096 + 256 * 4);
        Lights = new L_LIGHT[nbLights];
        for (var i = 0; i < nbLights; i++) {
            var light = new L_LIGHT {
                Pos = new Vector3(r2.ReadSingle(), r2.ReadSingle(), r2.ReadSingle()),
                Rgb = new Vector3(r2.ReadSingle(), r2.ReadSingle(), r2.ReadSingle()),
                Fallstart = r2.ReadSingle(),
                Fallend = r2.ReadSingle(),
                Intensity = r2.ReadSingle(),
                I = r2.ReadSingle(),
                ExFlicker = new Vector3(r2.ReadSingle(), r2.ReadSingle(), r2.ReadSingle()),
                ExRadius = r2.ReadSingle(),
                ExFrequency = r2.ReadSingle(),
                ExSize = r2.ReadSingle(),
                ExSpeed = r2.ReadSingle(),
                ExFlaresize = r2.ReadSingle(),
            };
            r2.Skip(96);
            light.Extras = r2.ReadInt32();
            r2.Skip(124);
            Lights[i] = light;
        }
        var nbValues = r2.ReadInt32();
        ViewMode = r2.ReadInt32();
        ModeLight = r2.ReadInt32();
        r2.ReadInt32();
        var remain = (int)(r2.BaseStream.Length - r2.BaseStream.Position);
        Colors = new uint[nbValues];
        if (remain == nbValues * 4) {
            var bytes = r2.ReadBytes(remain);
            Buffer.BlockCopy(bytes, 0, Colors, 0, bytes.Length);
        }
        else if (remain == nbValues * 12) {
            for (var i = 0; i < nbValues; i++) {
                var rr = r2.ReadInt32(); var gg = r2.ReadInt32(); var bb = r2.ReadInt32();
                Colors[i] = (uint)((bb & 255) | ((gg & 255) << 8) | ((rr & 255) << 16) | (255 << 24));
            }
        }
        else throw new FormatException("BAD LIGHTING");
    }

    public override string ToString() => $"{Ident} {Version} lights={Lights.Length} colors={Colors.Length}";

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = "Name", Value = this }),
        new("LLF", items: [
            new($"Version: {Version}"),
            new($"Lights: {Lights.Length}"),
            new($"Colors: {Colors.Length}"),
        ])
    ];
}

#endregion

#region Binary_Teo
// https://github.com/arx/ArxLibertatis/blob/1.1.2/src/scene/Object.cpp TheoToEerie
// https://github.com/arx/ArxLibertatis/blob/1.1.2/src/scene/ObjectFormat.h

public class Binary_Teo : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Teo(r));

    public const uint VersionMin = 3003;
    public const uint VersionMax = 3011;
    const float THEO_ROTCONVERT = 0.087890625f;

    public class T_MAP { public string Name; }
    public class T_VERTEX { public Vector3 Pos; }
    public class T_FACE {
        public int Index1, Index2, Index3, NumMap, IsMap, DoubleSide;
        public short U1, V1, U2, V2, U3, V3;
        public float Trans;
    }
    public class T_GROUP { public int Origin; public int[] Indexes; public string Name; }
    public class T_ACTION { public string Name; public int VertIndex, Action, NumSfx; }
    public class T_SELECTED { public string Name; public int[] Indexes; }

    public readonly string Identity;
    public readonly uint Version;
    public readonly int MapsSeek, ObjectSeek, NbMaps, TypeWrite;
    public readonly T_MAP[] Maps;
    public readonly T_VERTEX[] Vertexs;
    public readonly T_FACE[] Faces;
    public readonly T_GROUP[] Groups;
    public readonly T_ACTION[] Actions;
    public readonly T_SELECTED[] Selections;
    public readonly Vector3 Pos;
    public readonly Vector3 Angle;
    public readonly Quaternion Quat;
    public readonly int Origin;

    static string ReadFixed(BinaryReader r, int n) {
        var b = r.ReadBytes(n);
        var z = Array.IndexOf(b, (byte)0);
        if (z < 0) z = b.Length;
        var s = "";
        for (var i = 0; i < z; i++) s += (char)b[i];
        return s;
    }

    public Binary_Teo(BinaryReader r) {
        Identity = ReadFixed(r, 17);
        Version = r.ReadUInt32();
        MapsSeek = r.ReadInt32();
        ObjectSeek = r.ReadInt32();
        NbMaps = r.ReadInt32();
        TypeWrite = r.ReadInt32();
        if (Identity != "Theo Object File") throw new FormatException($"BAD MAGIC: {Identity}");
        if (Version < VersionMin || Version > VersionMax) {
            Maps = null; Vertexs = null; Faces = null; Groups = null; Actions = null; Selections = null;
            Pos = default; Angle = default; Quat = default; Origin = 0;
            return;
        }
        Maps = new T_MAP[NbMaps];
        for (var i = 0; i < NbMaps; i++) {
            if (TypeWrite == 0) {
                Maps[i] = new T_MAP { Name = ReadFixed(r, 256) };
                r.Skip(40);
            }
            else if ((TypeWrite & 1) != 0 || (TypeWrite & 2) != 0) {
                Maps[i] = new T_MAP { Name = ReadFixed(r, 256) };
                r.Skip(Version >= 3008 ? 24 : 20);
            }
        }
        r.Seek(ObjectSeek);
        var vertexSeek = r.ReadInt32();
        var actionSeek = r.ReadInt32();
        r.ReadInt32();
        var facesSeek = r.ReadInt32();
        var extrasSeek = r.ReadInt32();
        var groupsSeek = r.ReadInt32();
        var nbVertex = r.ReadInt32();
        var nbAction = r.ReadInt32();
        r.ReadInt32();
        var nbFaces = r.ReadInt32();
        var nbGroups = r.ReadInt32();
        r.ReadUInt32();
        r.Seek(vertexSeek);
        Vertexs = new T_VERTEX[nbVertex];
        for (var i = 0; i < nbVertex; i++) {
            Vertexs[i] = new T_VERTEX { Pos = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()) };
            r.Skip(12);
        }
        r.Seek(facesSeek);
        Faces = new T_FACE[nbFaces];
        for (var i = 0; i < nbFaces; i++) {
            r.ReadUInt32();
            var face = new T_FACE { Index1 = r.ReadInt32(), Index2 = r.ReadInt32(), Index3 = r.ReadInt32(), IsMap = r.ReadInt32() };
            face.U1 = (short)r.ReadInt32(); face.V1 = (short)r.ReadInt32();
            face.U2 = (short)r.ReadInt32(); face.V2 = (short)r.ReadInt32();
            face.U3 = (short)r.ReadInt32(); face.V3 = (short)r.ReadInt32();
            r.ReadInt32();
            face.NumMap = r.ReadInt32();
            r.Skip(16 + 4 + 4 + 4 + 36);
            face.DoubleSide = r.ReadInt32();
            if (Version >= 3006) r.ReadInt32();
            r.ReadInt32();
            face.Trans = r.ReadSingle();
            Faces[i] = face;
        }
        r.Seek(groupsSeek);
        Groups = new T_GROUP[nbGroups];
        for (var i = 0; i < nbGroups; i++) {
            var origin = r.ReadInt32();
            if (Version >= 3011) r.Skip(40);
            var n = r.ReadInt32();
            var idx = new int[n];
            for (var j = 0; j < n; j++) idx[j] = r.ReadInt32();
            Groups[i] = new T_GROUP { Origin = origin, Indexes = idx, Name = ReadFixed(r, 256) };
        }
        var nbSelected = r.ReadInt32();
        Selections = new T_SELECTED[nbSelected];
        for (var i = 0; i < nbSelected; i++) {
            var name = ReadFixed(r, 256);
            var n = r.ReadInt32();
            var idx = new int[n];
            for (var j = 0; j < n; j++) idx[j] = r.ReadInt32();
            Selections[i] = new T_SELECTED { Name = name, Indexes = idx };
        }
        r.Seek(actionSeek);
        Actions = new T_ACTION[nbAction];
        for (var i = 0; i < nbAction; i++)
            Actions[i] = new T_ACTION { Name = ReadFixed(r, 256), VertIndex = r.ReadInt32(), Action = r.ReadInt32(), NumSfx = r.ReadInt32() };
        r.Seek(extrasSeek + 4);
        var alpha = r.ReadInt32(); var beta = r.ReadInt32(); var gamma = r.ReadInt32();
        Angle = new Vector3((alpha & 0xfff) * THEO_ROTCONVERT, (beta & 0xfff) * THEO_ROTCONVERT, (gamma & 0xfff) * THEO_ROTCONVERT);
        if (Version >= 3005) {
            var w = r.ReadSingle(); var x = r.ReadSingle(); var y = r.ReadSingle(); var z = r.ReadSingle();
            Quat = new Quaternion(x, y, z, w);
        }
        Pos = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        Origin = r.ReadInt32();
    }

    public override string ToString() => $"{Identity} {Version} maps={NbMaps} vertexs={Vertexs?.Length ?? 0} faces={Faces?.Length ?? 0}";

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = "Name", Value = this }),
        new("TEO", items: [
            new($"Version: {Version}"),
            new($"Maps: {NbMaps}"),
            new($"Vertexs: {Vertexs?.Length ?? 0}"),
            new($"Faces: {Faces?.Length ?? 0}"),
        ])
    ];
}

#endregion

#region Binary_Danae

public unsafe class Binary_Danae : ArcBinary<Binary_Danae> {
    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        #region Encryption

        var key = (byte[])source.Game.Key; int keyLength = key.Length, keyIndex = 0;
        int readInt32(ref byte* b, byte* end) {
            if (b + 4 > end) throw new FormatException("truncated FAT");
            var p = b;
            *(p + 0) = (byte)(*(p + 0) ^ key[keyIndex++]); if (keyIndex >= keyLength) keyIndex = 0;
            *(p + 1) = (byte)(*(p + 1) ^ key[keyIndex++]); if (keyIndex >= keyLength) keyIndex = 0;
            *(p + 2) = (byte)(*(p + 2) ^ key[keyIndex++]); if (keyIndex >= keyLength) keyIndex = 0;
            *(p + 3) = (byte)(*(p + 3) ^ key[keyIndex++]); if (keyIndex >= keyLength) keyIndex = 0;
            b += 4;
            return *(int*)p;
        }
        string readString(ref byte* b, byte* end) {
            var p = b;
            while (true) {
                if (p >= end) throw new FormatException("truncated FAT");
                *p = (byte)(*p ^ key[keyIndex++]); if (keyIndex >= keyLength) keyIndex = 0;
                if (*p == 0) break;
                p++;
            }
            var length = (int)(p - b);
            var r = Encoding.ASCII.GetString(new ReadOnlySpan<byte>(b, length));
            b = p + 1;
            return r;
        }

        #endregion

        var files = source.Files = [];

        // move to fat table
        r.Seek(r.ReadUInt32());
        var fatSize = (int)r.ReadUInt32();
        var fatBytes = r.ReadBytes(fatSize);

        // while there are bytes
        fixed (byte* _ = fatBytes) {
            byte* c = _, end = _ + fatBytes.Length;
            while (c < end) {
                var dirPath = readString(ref c, end).Replace('\\', '/');
                var numFiles = readInt32(ref c, end);
                for (var i = 0; i < numFiles; i++) {
                    // get file
                    var file = new FileSource {
                        Path = dirPath + readString(ref c, end).Replace('\\', '/'),
                        Offset = readInt32(ref c, end),
                        Compressed = readInt32(ref c, end),
                        FileSize = readInt32(ref c, end),
                        PackedSize = readInt32(ref c, end),
                    };
                    // special case
                    if (file.Path.EndsWith(".ftl", StringComparison.OrdinalIgnoreCase)) file.Compressed = 1;
                    else if (file.Compressed == 0) file.FileSize = file.PackedSize;
                    // add file
                    files.Add(file);
                }
            }
        }
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        r.Seek(file.Offset);
        return Task.FromResult((Stream)new MemoryStream((file.Compressed & 1) != 0
            ? r.DecompressBlast((int)file.PackedSize, (int)file.FileSize)
            : r.ReadBytes((int)file.PackedSize)));
    }
}

#endregion
