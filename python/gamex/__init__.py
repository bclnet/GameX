import fast_zip_decryption  # C ZipCrypto. ZipFile still reads ZIP64.
from ._config import __title__, __version__, option, familyIds
from .core.desser import *
from .core.family import *
from .core.meta import *
from .core.binary import *

init()
