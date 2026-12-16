using System.IO;

namespace GameX.Epic.Formats.Core;

partial class FPackageFileSummary {
    // Engine-specific serializers
    // Legacy -7, after the version word already read: UE3 version, FileVersionUE4, licensee,
    // custom-version count then guid+int pairs, header size, folder name, flags, names,
    // gatherable text when the file version has it, exports, imports.
    // A stored FileVersionUE4 of 0 is an unversioned 4.26 package: later checks use X26.
    void Serialize4(BinaryReader r) {
        r.ReadInt32();
        var fileVersionUE4 = r.ReadInt32();
        LicenseeVersion = (ushort)r.ReadInt32();
        var customCount = r.ReadInt32();
        for (var i = 0; i < customCount; i++) r.Skip(20);
        HeadersSize = r.ReadInt32();
        PackageGroup = r.ReadFString(Ar);
        PackageFlags = r.ReadInt32();
        NameCount = r.ReadUInt32();
        NameOffset = r.ReadUInt32();
        IsUnversioned = fileVersionUE4 == 0;
        var ver = IsUnversioned ? (int)VERUE4.X26 : fileVersionUE4;
        FileVersion = (ushort)ver;
        Ar.ArVer = ver;
        Ar.ArLicenseeVer = LicenseeVersion;
        if (ver >= (int)VERUE4.SERIALIZE_TEXT_IN_PACKAGES) { r.ReadInt32(); r.ReadInt32(); }
        ExportCount = r.ReadUInt32();
        ExportOffset = r.ReadUInt32();
        ImportCount = r.ReadUInt32();
        ImportOffset = r.ReadUInt32();
    }
}

partial class FObjectExport {
    // UE4 FObjectExport at the working file version. Package bools are 4 bytes.
    // ReadExportHeader4 reads a body that is inside this reader.
    void Serialize4(BinaryReader r, UPackage ar) {
        ClassIndex = r.ReadInt32();
        r.ReadInt32(); // SuperIndex
        if (ar.ArVer >= (int)VERUE4.TemplateIndex_IN_COOKED_EXPORTS) r.ReadInt32();
        PackageIndex = r.ReadInt32();
        ObjectName = new FName(r, ar);
        if (ar.ArVer < (int)VERUE4.REMOVE_ARCHETYPE_INDEX_FROM_LINKER_TABLES) r.ReadInt32();
        r.ReadUInt32(); // ObjectFlags
        if (ar.ArVer < (int)VERUE4.X64BIT_EXPORTMAP_SERIALSIZES) {
            SerialSize = r.ReadInt32();
            SerialOffset = r.ReadInt32();
        }
        else {
            SerialSize = r.ReadInt64();
            SerialOffset = r.ReadInt64();
        }
        var forced = r.ReadInt32() != 0; // bForcedExport
        r.ReadInt32(); // bNotForClient
        r.ReadInt32(); // bNotForServer
        ExportFlags = forced ? 1u : 0u;
        if (ar.ArVer < (int)VERUE4.REMOVE_NET_INDEX) r.ReadArray(ar, z => z.ReadInt32());
        r.ReadGuid();
        r.ReadInt32(); // PackageFlags
        if (ar.ArVer >= (int)VERUE4.LOAD_FOR_EDITOR_GAME) r.ReadInt32(); // bNotAlwaysLoadedForEditorGame
        if (ar.ArVer >= (int)VERUE4.COOKED_ASSETS_IN_EDITOR_SUPPORT) r.ReadInt32(); // bIsAsset
        if (ar.ArVer >= (int)VERUE4.PRELOAD_DEPENDENCIES_IN_COOKED_EXPORTS) {
            r.ReadInt32();
            r.ReadInt32();
            r.ReadInt32();
            r.ReadInt32();
            r.ReadInt32();
        }
    }
}

partial class UPackage {
    unsafe void LoadNames4(BinaryReader r, UPackage ar) {
        for (var i = 0; i < Summary.NameCount; i++) {
            var nameStr = r.ReadFString(ar);
            VerifyName(ref nameStr, i);
            Names[i] = nameStr;
            if (ar.ArVer >= (int)VERUE4.NAME_HASHES_SERIALIZED) r.Skip(4);
        }
    }

    // Tagged properties through None. A cursor already at the serial end closes with no flag.
    // One, two, or three bytes left fail. Otherwise an int32 object-guid flag (1 is 16 bytes).
    // Each tag size is the payload count. Payloads are not decoded. Names come from the name table.
    // True when that header ends at end.
    bool ReadExportHeader4(BinaryReader r, long end) {
        while (true) {
            if (!ReadHeaderName4(r, end, out var name)) return false;
            if (name == "None") break;
            if (!ReadHeaderName4(r, end, out var typeName)) return false;
            if (r.Tell() + 8 > end) return false;
            var size = r.ReadInt32();
            r.ReadInt32(); // ArrayIndex
            if (size < 0) return false;
            var ver = ArVer;
            if (typeName == "StructProperty") {
                if (!ReadHeaderName4(r, end, out _)) return false;
                if (ver >= (int)VERUE4.STRUCT_GUID_IN_PROPERTY_TAG) {
                    if (r.Tell() + 16 > end) return false;
                    r.ReadGuid();
                }
            }
            else if (typeName == "BoolProperty") {
                if (r.Tell() + 1 > end) return false;
                r.ReadByte();
            }
            else if (typeName == "ByteProperty" || typeName == "EnumProperty") {
                if (!ReadHeaderName4(r, end, out _)) return false;
            }
            else if (typeName == "ArrayProperty" && ver >= (int)VERUE4.ARRAY_PROPERTY_INNER_TAGS) {
                if (!ReadHeaderName4(r, end, out _)) return false;
            }
            else if (ver >= (int)VERUE4.PROPERTY_TAG_SET_MAP_SUPPORT && typeName == "SetProperty") {
                if (!ReadHeaderName4(r, end, out _)) return false;
            }
            else if (ver >= (int)VERUE4.PROPERTY_TAG_SET_MAP_SUPPORT && typeName == "MapProperty") {
                if (!ReadHeaderName4(r, end, out _) || !ReadHeaderName4(r, end, out _)) return false;
            }
            if (ver >= (int)VERUE4.PROPERTY_GUID_IN_PROPERTY_TAG) {
                if (r.Tell() + 1 > end) return false;
                if (r.ReadByte() != 0) {
                    if (r.Tell() + 16 > end) return false;
                    r.ReadGuid();
                }
            }
            if ((ulong)size > (ulong)(end - r.Tell())) return false;
            r.Skip(size);
        }
        if (r.Tell() == end) return true;
        if (r.Tell() + 4 > end) return false;
        var flag = r.ReadInt32();
        if (flag < 0 || flag > 1) return false;
        if (flag == 1) {
            if (r.Tell() + 16 > end) return false;
            r.ReadGuid();
        }
        return r.Tell() == end;
    }

    bool ReadHeaderName4(BinaryReader r, long end, out string name) {
        name = null;
        if (r.Tell() + 8 > end) return false;
        var index = r.ReadInt32();
        var extra = r.ReadInt32();
        if (index < 0 || extra < 0 || Names == null || index >= Names.Length) return false;
        name = extra == 0 ? Names[index] : $"{Names[index]}_{extra - 1}";
        return true;
    }

    void ReadExportBodies4(BinaryReader r) {
        if (Names == null || Exports == null || (Summary.PackageFlags & 0x2000) != 0) return;
        var fileEnd = r.BaseStream.Length;
        var back = r.Tell();
        foreach (var exp in Exports) {
            if (exp.SerialSize <= 0 || exp.SerialOffset < 0) continue;
            var spanEnd = exp.SerialOffset + exp.SerialSize;
            if (exp.SerialOffset > fileEnd || spanEnd > fileEnd) continue;
            r.Seek(exp.SerialOffset);
            ReadExportHeader4(r, spanEnd);
        }
        r.Seek(back);
    }
}
