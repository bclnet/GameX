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
    // Name and import tables do not need the export record. Left empty.
    void Serialize4(BinaryReader r, UPackage ar) {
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
}
