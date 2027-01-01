# utf-8, no BOM. Appends one LF paragraph to .grok/rules/context.md.
from pathlib import Path

path = Path(__file__).resolve().parents[2] / ".grok" / "rules" / "context.md"
text = path.read_text(encoding="utf-8")
if not text.endswith("\n"):
    text += "\n"
para = (
    "Update 2027-01-01, continued. Not a new evaluation of the tree. "
    "UOCellQuery CellPack stays 8 for the first Explorer 3D test: eight by eight land chunks, 64 by 64 tiles, CellLengthValue 64. "
    "That packing is GameX streaming, not a ClassicUO match. ClassicUO Chunk is one 8 by 8 tile block. "
    "The owner said packing is optional and to try the packed cells first. "
    "Do not unpack to CellPack 1 until asked after that test. "
    "CreateCellBuilder still returns UltimaCellBuilder. GameX.EA was not rebuilt. "
    "Do not commit the Origin define. Do not touch Network.cs, Encryption.cs, Binary_UO.OpenMap, CreateLand, or core Binary.cs. "
    "Do not uncomment GetZoneFile. Do not dial 75.2.70.184.\n"
)
if para not in text:
    path.write_text(text + para, encoding="utf-8", newline="\n")
print("ok", path)
