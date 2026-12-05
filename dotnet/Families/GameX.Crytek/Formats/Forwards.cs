using System.IO;
using System.Threading.Tasks;

namespace GameX.Crytek.Formats;

// Old names so Arkane, Warhorse, and Cig keep compiling. The readers are in CryEngine.
public class Binary_Cry3 : CryEngine.Binary_Cry3 {
    public Binary_Cry3(byte[] key) : base(key) { }
}

public class Binary_CryXml : CryEngine.Binary_CryXml {
    public Binary_CryXml(string inFile, bool writeLog = false) : base(inFile, writeLog) { }
    public Binary_CryXml(byte[] bytes, bool writeLog = false) : base(bytes, writeLog) { }
    public Binary_CryXml(BinaryReader r, bool writeLog = false) : base(r, writeLog) { }

    public new static Task<object> Factory(BinaryReader r, FileSource m, Archive s) => Task.FromResult((object)new Binary_CryXml(r, false));
}

public class Binary_CryFile : CryEngine.Binary_CryFile {
    public Binary_CryFile(string fileName) : base(fileName) { }

    public new static Task<object> Factory(BinaryReader r, FileSource m, Archive s) {
        var file = new Binary_CryFile(m.Path);
        file.LoadFromPak(r.BaseStream, m, s);
        return Task.FromResult((object)file);
    }
}
