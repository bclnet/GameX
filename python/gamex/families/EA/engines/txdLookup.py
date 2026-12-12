import importlib
_rw = importlib.import_module("gamex.families.EA.formats.criterion+renderware.binary")
Binary_Ide = _rw.Binary_Ide
Binary_Txd = _rw.Binary_Txd
import os

# Names the texture dictionary for a model. IDE column 2 is the dictionary. A missing row uses the model name.
# The dictionary is opened from the img, then models, then generic, then txd. A miss stays empty.

_sections = ('objs', 'tobj', 'anim', 'cars', 'weap', 'hier', 'peds')

def _isModel(name: str) -> bool:
    if not name: return False
    key = name.lower()
    return key in _sections

async def models(source):
    table = {}
    files = getattr(source, 'files', None) or []
    for file in files:
        path = getattr(file, 'path', None) or ''
        if not path.lower().endswith('.ide'): continue
        try:
            if hasattr(source, 'contains') and not source.contains(path): continue
            ide = await source.getAsset(Binary_Ide, path, throwOnError=False)
            if not isinstance(ide, Binary_Ide) or not ide.sections: continue
            for section in ide.sections:
                if section is None or not _isModel(section.name): continue
                for row in section.rows or []:
                    if row is None or len(row) < 3: continue
                    model, txd = row[1], row[2]
                    if not model or not txd: continue
                    key = model.lower()
                    if key not in table: table[key] = txd
        except Exception:
            pass
    return table

async def open(source, name: str):
    if source is None or not name: return None
    paths = (
        'models/gta3.img:' + name + '.txd',
        'models/' + name + '.txd',
        'models/generic/' + name + '.txd',
        'txd/' + name + '.txd',
    )
    for path in paths:
        try:
            if hasattr(source, 'contains') and not source.contains(path): continue
            obj = await source.getAsset(Binary_Txd, path, throwOnError=False)
            if isinstance(obj, Binary_Txd): return obj
        except Exception:
            pass
    return None

def forModel(table, name: str) -> str:
    if not name: return ''
    if table:
        txd = table.get(name.lower())
        if txd: return txd
    return name

def stem(path: str) -> str:
    if not path: return ''
    name = path.replace('\\', '/')
    colon = name.rfind(':')
    if colon >= 0: name = name[colon + 1:]
    return os.path.splitext(os.path.basename(name))[0]

def stamp(mesh, txd: str) -> None:
    if mesh is None or not txd: return
    for sub in mesh.submeshes or []:
        if sub is not None and not sub.txd: sub.txd = txd
