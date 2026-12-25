// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Clients.UO;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO StaticFilters. Load writes cave.txt, vegetation.txt, and tree.txt under Data/Client.
/// IsVegetation, IsTree, IsWallOfStone, and the field tests are the ClassicUO graphic ranges. MultiMovable is the raw 64-bit tiledata flag.
/// </summary>
static class StaticFilters {
    [Flags]
    enum StaticTilesFilterFlags : byte {
        StffCave = 0x01,
        StffStump = 0x02,
        StffStumpHatched = 0x04,
        StffVegetation = 0x08,
        StffWater = 0x10
    }

    // ClassicUO ArtLoader.MAX_STATIC_DATA_INDEX_COUNT.
    const int MaxStaticDataIndexCount = 0x14000;
    const ulong MultiMovable = 0x10000000000;
    static readonly StaticTilesFilterFlags[] FilteredTiles = new StaticTilesFilterFlags[MaxStaticDataIndexCount];
    public static readonly List<ushort> CaveTiles = new List<ushort>();
    public static readonly List<ushort> TreeTiles = new List<ushort>();
    static ulong[] _rawFlags;
    static bool _rawOld;
    static bool _loaded;

    public static void Load() {
        if (_loaded) return;
        _loaded = true;
        ReadTileFlags();
        // ClassicUO: Data/Client next to the executable. ContainerManager uses the same folder.
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "Client");
        if (!Directory.Exists(path)) Directory.CreateDirectory(path);
        var cave = Path.Combine(path, "cave.txt");
        var vegetation = Path.Combine(path, "vegetation.txt");
        var trees = Path.Combine(path, "tree.txt");

        if (!File.Exists(cave)) {
            using (var writer = new StreamWriter(cave)) {
                for (var i = 0x053B; i < 0x0553 + 1; i++) {
                    if (i != 0x0550) writer.WriteLine(i);
                }
            }
        }

        if (!File.Exists(vegetation)) {
            using (var writer = new StreamWriter(vegetation)) {
                ushort[] vegetationTiles = {
                    0x0D45, 0x0D46, 0x0D47, 0x0D48, 0x0D49, 0x0D4A, 0x0D4B, 0x0D4C, 0x0D4D, 0x0D4E, 0x0D4F,
                    0x0D50, 0x0D51, 0x0D52, 0x0D53, 0x0D54, 0x0D5C, 0x0D5D, 0x0D5E, 0x0D5F, 0x0D60, 0x0D61,
                    0x0D62, 0x0D63, 0x0D64, 0x0D65, 0x0D66, 0x0D67, 0x0D68, 0x0D69, 0x0D6D, 0x0D73, 0x0D74,
                    0x0D75, 0x0D76, 0x0D77, 0x0D78, 0x0D79, 0x0D7A, 0x0D7B, 0x0D7C, 0x0D7D, 0x0D7E, 0x0D7F,
                    0x0D80, 0x0D83, 0x0D87, 0x0D88, 0x0D89, 0x0D8A, 0x0D8B, 0x0D8C, 0x0D8D, 0x0D8E, 0x0D8F,
                    0x0D90, 0x0D91, 0x0D93, 0x12B6, 0x12B7, 0x12BC, 0x12BD, 0x12BE, 0x12BF, 0x12C0, 0x12C1,
                    0x12C2, 0x12C3, 0x12C4, 0x12C5, 0x12C6, 0x12C7, 0x0CB9, 0x0CBC, 0x0CBD, 0x0CBE, 0x0CBF,
                    0x0CC0, 0x0CC1, 0x0CC3, 0x0CC5, 0x0CC6, 0x0CC7, 0x0CF3, 0x0CF4, 0x0CF5, 0x0CF6, 0x0CF7,
                    0x0D04, 0x0D06, 0x0D07, 0x0D08, 0x0D09, 0x0D0A, 0x0D0B, 0x0D0C, 0x0D0D, 0x0D0E, 0x0D0F,
                    0x0D10, 0x0D11, 0x0D12, 0x0D13, 0x0D14, 0x0D15, 0x0D16, 0x0D17, 0x0D18, 0x0D19, 0x0D28,
                    0x0D29, 0x0D2A, 0x0D2B, 0x0D2D, 0x0D34, 0x0D36, 0x0DAE, 0x0DAF, 0x0DBA, 0x0DBB, 0x0DBC,
                    0x0DBD, 0x0DBE, 0x0DC1, 0x0DC2, 0x0DC3, 0x0C83, 0x0C84, 0x0C85, 0x0C86, 0x0C87, 0x0C88,
                    0x0C89, 0x0C8A, 0x0C8B, 0x0C8C, 0x0C8D, 0x0C8E, 0x0C93, 0x0C94, 0x0C98, 0x0C9F, 0x0CA0,
                    0x0CA1, 0x0CA2, 0x0CA3, 0x0CA4, 0x0CA7, 0x0CAC, 0x0CAD, 0x0CAE, 0x0CAF, 0x0CB0, 0x0CB1,
                    0x0CB2, 0x0CB3, 0x0CB4, 0x0CB5, 0x0CB6, 0x0C45, 0x0C46, 0x0C49, 0x0C47, 0x0C48, 0x0C4A,
                    0x0C4B, 0x0C4C, 0x0C4D, 0x0C4E, 0x0C37, 0x0C38, 0x0CBA, 0x0D2F, 0x0D32, 0x0D33, 0x0D3F,
                    0x0D40, 0x0CE9
                };
                for (var i = 0; i < vegetationTiles.Length; i++) {
                    var g = vegetationTiles[i];
                    // WorldGump tiledata IsImpassable. ClassicUO skips an impassable vegetation id.
                    if (IsImpassable(g)) continue;
                    writer.WriteLine(g);
                }
            }
        }

        if (!File.Exists(trees)) {
            using (var writer = new StreamWriter(trees))
            using (var writerveg = new StreamWriter(vegetation, true)) {
                ushort[] treeTiles = {
                    0x0C95, 0x0C96, 0x0C99, 0x0C9B, 0x0C9C, 0x0C9D, 0x0C9E, 0x0CA6, 0x0CA8, 0x0CAA, 0x0CAB,
                    0x0CC9, 0x0CCA, 0x0CCB, 0x0CCC, 0x0CCD, 0x0CD0, 0x0CD3, 0x0CD6, 0x0CD8, 0x0CDA, 0x0CDD,
                    0x0CE0, 0x0CE3, 0x0CE6, 0x0CF8, 0x0CFB, 0x0CFE, 0x0D01, 0x0D37, 0x0D38, 0x0D41, 0x0D42,
                    0x0D43, 0x0D44, 0x0D57, 0x0D58, 0x0D59, 0x0D5A, 0x0D5B, 0x0D6E, 0x0D6F, 0x0D70, 0x0D71,
                    0x0D72, 0x0D84, 0x0D85, 0x0D86, 0x0D94, 0x0D98, 0x0D9C, 0x0DA0, 0x0DA4, 0x0DA8, 0x12B6,
                    0x12B7, 0x12B8, 0x12B9, 0x12BA, 0x12BB, 0x12BC, 0x12BD
                };
                for (var i = 0; i < treeTiles.Length; i++) {
                    var graphic = treeTiles[i];
                    byte flag = 1;
                    switch (graphic) {
                        case 0x0C9E:
                        case 0x0CA8:
                        case 0x0CAA:
                        case 0x0CAB:
                        case 0x0CC9:
                        case 0x0CF8:
                        case 0x0CFB:
                        case 0x0CFE:
                        case 0x0D01:
                        case 0x12B6:
                        case 0x12B7:
                        case 0x12B8:
                        case 0x12B9:
                        case 0x12BA:
                        case 0x12BB:
                            flag = 0;
                            break;
                    }
                    if (!IsImpassable(graphic)) writerveg.WriteLine(graphic);
                    else writer.WriteLine($"{graphic}={flag}");
                }
            }
        }

        var caveParser = new FilterFileParser(File.ReadAllText(cave), new[] { ' ', '\t', ',' }, new[] { '#', ';' }, new[] { '"', '"' });
        while (!caveParser.IsEOF()) {
            var ss = caveParser.ReadTokens();
            if (ss != null && ss.Count != 0) {
                if (ushort.TryParse(ss[0], out var graphic) && graphic < FilteredTiles.Length) {
                    FilteredTiles[graphic] |= StaticTilesFilterFlags.StffCave;
                    CaveTiles.Add(graphic);
                }
            }
        }

        var stumpsParser = new FilterFileParser(File.ReadAllText(trees), new[] { ' ', '\t', ',', '=' }, new[] { '#', ';' }, new[] { '"', '"' });
        while (!stumpsParser.IsEOF()) {
            var ss = stumpsParser.ReadTokens();
            if (ss != null && ss.Count >= 2) {
                var flag = StaticTilesFilterFlags.StffStump;
                if (byte.TryParse(ss[1], out var f) && f != 0) flag |= StaticTilesFilterFlags.StffStumpHatched;
                if (ushort.TryParse(ss[0], out var graphic) && graphic < FilteredTiles.Length) {
                    FilteredTiles[graphic] |= flag;
                    TreeTiles.Add(graphic);
                }
            }
        }

        var vegetationParser = new FilterFileParser(File.ReadAllText(vegetation), new[] { ' ', '\t', ',' }, new[] { '#', ';' }, new[] { '"', '"' });
        while (!vegetationParser.IsEOF()) {
            var ss = vegetationParser.ReadTokens();
            if (ss != null && ss.Count != 0) {
                if (ushort.TryParse(ss[0], out var graphic) && graphic < FilteredTiles.Length)
                    FilteredTiles[graphic] |= StaticTilesFilterFlags.StffVegetation;
            }
        }
    }

    public static bool IsTree(ushort g, out int index) {
        if (g >= FilteredTiles.Length) {
            index = 0;
            return false;
        }
        var flag = FilteredTiles[g];
        if ((flag & StaticTilesFilterFlags.StffStump) != 0) {
            if ((flag & StaticTilesFilterFlags.StffStumpHatched) != 0) index = 0;
            else index = 1;
            return true;
        }
        index = 0;
        return false;
    }

    public static bool IsVegetation(ushort g) {
        return g < FilteredTiles.Length && (FilteredTiles[g] & StaticTilesFilterFlags.StffVegetation) != 0;
    }

    public static bool IsFireField(ushort g) {
        return g >= 0x398C && g <= 0x399F;
    }

    public static bool IsParalyzeField(ushort g) {
        return g >= 0x3967 && g <= 0x397A;
    }

    public static bool IsEnergyField(ushort g) {
        return g >= 0x3946 && g <= 0x3964;
    }

    public static bool IsPoisonField(ushort g) {
        return g >= 0x3914 && g <= 0x3929;
    }

    public static bool IsWallOfStone(ushort g) {
        return g == 0x82;
    }

    /// <summary>ClassicUO StaticTiles.IsMultiMovable. Old tiledata lengths store 32-bit flags, so the bit is false.</summary>
    public static bool IsMultiMovable(ushort g) {
        if (_rawFlags == null) ReadTileFlags();
        if (_rawOld || _rawFlags == null || g >= _rawFlags.Length) return false;
        return (_rawFlags[g] & MultiMovable) != 0;
    }

    // WorldGump ItemData.IsImpassable is TileFlag.Impassable 0x40. The same tiledata.mul is read here.
    static bool IsImpassable(ushort g) {
        if (_rawFlags == null) ReadTileFlags();
        return _rawFlags != null && g < _rawFlags.Length && (_rawFlags[g] & 0x40) != 0;
    }

    static void ReadTileFlags() {
        var root = UltimaOnline.Current?.ClientPath;
        if (string.IsNullOrEmpty(root)) return;
        try {
            var path = Path.Combine(root, "tiledata.mul");
            if (!File.Exists(path)) return;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var r = new BinaryReader(fs);
            var length = r.BaseStream.Length;
            // Binary_TileData: 0x30A800 is the 7.0.9.0 file with 64-bit flags. Other lengths store 32-bit flags.
            _rawOld = length != 0x30A800;
            if (length == 0x30A800) {
                for (var i = 0; i < 0x4000; ++i) {
                    if (i == 1 || (i > 0 && (i & 0x1F) == 0)) r.ReadInt32();
                    r.ReadInt64();
                    r.ReadInt16();
                    r.ReadBytes(20);
                }
                _rawFlags = new ulong[0x10000];
                for (var i = 0; i < 0x10000; ++i) {
                    if ((i & 0x1F) == 0) r.ReadInt32();
                    _rawFlags[i] = (ulong)r.ReadInt64();
                    r.ReadBytes(1 + 1 + 1 + 1 + 1 + 1);
                    r.ReadInt16();
                    r.ReadBytes(2 + 1 + 1 + 1 + 20);
                }
            }
            else {
                for (var i = 0; i < 0x4000; ++i) {
                    if ((i & 0x1F) == 0) r.ReadInt32();
                    r.ReadInt32();
                    r.ReadInt16();
                    r.ReadBytes(20);
                }
                var count = length == 0x191800 ? 0x8000 : 0x4000;
                _rawFlags = new ulong[count];
                for (var i = 0; i < count; ++i) {
                    if ((i & 0x1F) == 0) r.ReadInt32();
                    _rawFlags[i] = (uint)r.ReadInt32();
                    r.ReadBytes(1 + 1 + 1 + 1 + 1 + 1);
                    r.ReadInt16();
                    r.ReadBytes(2 + 1 + 1 + 1 + 20);
                }
            }
        }
        catch { _rawFlags = null; _rawOld = true; }
    }

    /// <summary>ClassicUO TextFileParser. Space, tab, and comma split tokens. # and ; comment. Quotes are ".</summary>
    sealed class FilterFileParser {
        readonly char[] _delimiters, _comments, _quotes;
        readonly StringBuilder _sb = new StringBuilder();
        readonly string _text;
        int _eol;
        int _pos;

        public FilterFileParser(string text, char[] delimiters, char[] comments, char[] quotes) {
            _delimiters = delimiters;
            _comments = comments;
            _quotes = quotes;
            _text = text ?? "";
        }

        public bool IsEOF() => _pos >= _text.Length;

        public List<string> ReadTokens() {
            var result = new List<string>();
            if (_pos >= _text.Length) return result;
            _eol = _text.Length;
            for (var i = _pos; i < _text.Length; i++) {
                if (_text[i] == '\n') {
                    _eol = i;
                    break;
                }
            }
            SkipToData();
            while (_pos < _eol) {
                if (IsComment()) break;
                if (TryGetQuotePair(out var start, out var end)) ObtainQuotedData(end, start == end);
                else ObtainUnquotedData();
                if (_sb.Length > 0) {
                    var token = _sb.ToString().Trim();
                    if (token.Length > 0) result.Add(token);
                    _sb.Clear();
                }
                SkipToData();
            }
            _pos = _eol + 1;
            return result;
        }

        void SkipToData() {
            while (_pos < _eol && IsDelimiter(_text[_pos])) _pos++;
        }

        bool IsDelimiter(char c) {
            foreach (var d in _delimiters)
                if (c == d) return true;
            return false;
        }

        bool IsComment() {
            foreach (var c in _comments)
                if (_text[_pos] == c) return true;
            return false;
        }

        bool TryGetQuotePair(out char startQuote, out char endQuote) {
            for (var i = 0; i + 1 < _quotes.Length; i += 2) {
                if (_text[_pos] == _quotes[i]) {
                    startQuote = _quotes[i];
                    endQuote = _quotes[i + 1];
                    return true;
                }
            }
            startQuote = endQuote = '\0';
            return false;
        }

        void ObtainQuotedData(char endQuote, bool areTheSame) {
            _pos++;
            while (_pos < _eol) {
                if (_text[_pos] == endQuote) {
                    if (!areTheSame) _pos++;
                    return;
                }
                _sb.Append(_text[_pos]);
                _pos++;
            }
        }

        void ObtainUnquotedData() {
            while (_pos < _eol) {
                if (IsDelimiter(_text[_pos]) || IsComment() || TryGetQuotePair(out _, out _)) return;
                _sb.Append(_text[_pos]);
                _pos++;
            }
        }
    }
}
