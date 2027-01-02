import os, platform, json, psutil
system = platform.system()
if system == 'Windows': import winreg

@staticmethod
def getPathByKey(key: str, family: str, elem: dict[str, object]):
    # store_abandon.init()
    # store_archive.init()
    # store_blizzard.init()
    # store_direct.init()
    # store_epic.init()
    # store_gog.init()
    # store_local.init() 
    # store_steam.init()
    # store_ubisoft.init()
    # store_rockstar.init()
    # store_winreg.init()
    k,v = key.split(':', 1)
    match k:
        case 'Steam': store_steam.init(); return store_steam.paths[v] if v in store_steam.paths else None
        case 'Gog': store_gog.init(); return store_gog.paths[v] if v in store_gog.paths else None
        case 'Blizzard': store_blizzard.init(); return store_blizzard.paths[v] if v in store_blizzard.paths else None
        case 'Epic': store_epic.init(); return store_epic.paths[v] if v in store_epic.paths else None
        case 'Ubisoft': store_ubisoft.init(); return store_ubisoft.paths[v] if v in store_ubisoft.paths else None
        case 'Rockstar': store_rockstar.init(); return store_rockstar.paths[v] if v in store_rockstar.paths else None
        case 'Abandon': store_abandon.init(); return store_abandon.paths[v] if (v := f'{family}/{v}') in store_abandon.paths else None
        case 'Archive': store_archive.init(); return store_archive.paths[v] if (v := f'{family}/{v}') in store_archive.paths else None
        case 'WinReg': store_winreg.init(); return store_winreg.getPathByKey(v, elem)
        case 'Local': store_local.init(); return store_local.paths[v] if v in store_local.paths else None
        case 'Direct': store_direct.init(); return store_direct.getPathByKey(v)
        case 'Droid': return None
        case 'Play' | 'Xbox': return None
        case 'x' | 'Unknown': return None
        case _: raise Exception(f'Unknown key: {key}')

def refreshLocal():
    store_local.refresh()

#region store_abandon

class store_abandon:
    @staticmethod
    def getPath(): return 'E:\\AbandonLibrary'

    @classmethod
    def init(cls):
        cls.init = lambda *args: None
        paths = cls.paths = {}
        root = cls.getPath()
        if not root or not os.path.exists(root): return
        # query games
        for s in [s for s in os.listdir(root) if os.path.isdir(os.path.join(root, s))]:
            for t in [os.path.join(s, t) for t in os.listdir(os.path.join(root, s))]:
                paths[t.replace('\\', '/')] = os.path.join(root, t)
        # print(f'Abandon:{paths}')

#endregion

#region store_archive

class store_archive:
    @staticmethod
    def getPath(): return 'E:\\ArchiveLibrary'

    @classmethod
    def init(cls):
        cls.init = lambda *args: None
        paths = cls.paths = {}
        root = cls.getPath()
        if not root or not os.path.exists(root): return
        # query games
        for s in [s for s in os.listdir(root) if os.path.isdir(os.path.join(root, s))]:
            for t in [os.path.join(s, t) for t in os.listdir(os.path.join(root, s))]:
                paths[t.replace('\\', '/')] = os.path.join(root, t)
        # print(f'Archive:{paths}')

#endregion

#region store_blizzard

class store_blizzard:
    @staticmethod
    def getPath():
        match system:
            case 'Windows': root = os.getenv('ALLUSERSPROFILE'); paths = [os.path.join(root, 'Battle.net/Agent')]
            case 'Linux': root = os.path.expanduser('~'); paths = [os.path.join(root, 'Battle.net/Agent/data')]
            case 'Darwin': roots = [os.path.expanduser('~'), '/Users/Shared']; paths = [os.path.join(root, 'Battle.net/Agent/data') for root in roots]
            case _: raise Exception(f'Unknown platform: {system}')
        return next(iter(s for s in paths if os.path.isdir(s)), None)

    @classmethod
    def init(cls):
        cls.init = lambda *args: None
        paths = cls.paths = {}
        root = cls.getPath()
        if not root or not os.path.exists(dbPath := os.path.join(root, 'product.db')): return
        # query games
        from .Blizzard_pb2 import Database
        productDb = Database()
        with open(dbPath, 'rb') as f:
            productDb.ParseFromString(f.read())
            #try: database.ParseFromString(bytes)
            #except InvalidProtocolBufferException: return None
            for app in productDb.ProductInstall:
                # add appPath if exists
                appPath = app.Settings.InstallPath
                if os.path.isdir(appPath): paths[app.Uid] = appPath
        # print(f'Blizzard:{paths}')

#endregion

#region store_direct

class store_direct:
    @classmethod
    def init(cls):
        cls.init = lambda *args: None
        # print(f'Direct:{cls.getPathByKey("%AppPath%")}')

    @staticmethod
    def getPathByKey(key: str) -> str: return key
    
#endregion

#region store_epic

class store_epic:
    @staticmethod
    def getPath():
        match system:
            case 'Windows': root = os.getenv('ALLUSERSPROFILE'); paths = [os.path.join(root, 'Epic/EpicGamesLauncher/Data')]
            case 'Linux': root = os.path.expanduser('~'); paths = [os.path.join(root, 'Epic/EpicGamesLauncher/Data')]
            case 'Darwin': roots = [os.path.expanduser('~'), '/Users/Shared']; paths = [os.path.join(root, 'Epic/EpicGamesLauncher/Data') for root in roots]
            case _: raise Exception(f'Unknown platform: {system}')
        return next(iter(s for s in paths if os.path.isdir(s)), None)
        
    @classmethod
    def init(cls):
        cls.init = lambda *args: None
        paths = cls.epicPaths = {}
        root = cls.getPath()
        if not root or not os.path.exists(dbPath := os.path.join(root, 'Manifests')): return
        # query games
        for s in [s for s in os.listdir(dbPath) if s.endswith('.item')]:
            with open(os.path.join(dbPath, s), 'r') as f:
                # add appPath if exists
                appPath = json.loads(f.read())['InstallLocation']
                if os.path.isdir(appPath): paths[s[:-5]] = appPath
        # print(f'Epic:{paths}')

#endregion

#region store_gog

class store_gog:
    @staticmethod
    def getPath():
        match system:
            case 'Windows': root = os.getenv('ALLUSERSPROFILE'); paths = [os.path.join(root, 'GOG.com/Galaxy/storage')]
            case 'Linux': root = os.path.expanduser('~'); paths = [os.path.join(root, 'GOG.com/Galaxy/Storage')]
            case 'Darwin': roots = [os.path.expanduser('~'), '/Users/Shared']; paths = [os.path.join(root, 'GOG.com/Galaxy/Storage') for root in roots]
            case _: raise Exception(f'Unknown platform: {system}')
        return next(iter(s for s in paths if os.path.isdir(s)), None)
        
    @classmethod
    def init(cls):
        cls.init = lambda *args: None
        paths = cls.paths = {}
        root = cls.getPath()
        if not root or not os.path.exists(dbPath := os.path.join(root, 'galaxy-2.0.db')): return
        # query games
        import sqlite3
        from contextlib import closing
        with closing(sqlite3.connect(dbPath)) as conn:
            with closing(conn.cursor()) as cursor:
                for s in cursor.execute('SELECT productId, installationPath FROM InstalledBaseProducts').fetchall():
                    # add appPath if exists
                    appPath = s[1]
                    if os.path.isdir(appPath): paths[s[0]] = appPath
        # print(f'Gog:{paths}')

#endregion

#region store_local

class store_local:
    GAMESPATH = 'Games'

    @classmethod
    def scan(cls):
        gameRoots = [os.path.join(x.mountpoint, cls.GAMESPATH) for x in psutil.disk_partitions()]
        gameRoots.append(os.path.join(os.path.expanduser('~'), cls.GAMESPATH))
        gameRoots.append(os.path.join('/Users/Shared', cls.GAMESPATH))
        gameRoots.append(os.path.join('/sdcard', cls.GAMESPATH))
        gameRoots.append(os.path.join('/storage/emulated/0', cls.GAMESPATH))
        paths = {}
        seen = set()
        for r in gameRoots:
            try:
                if not os.path.isdir(r): continue
                full = os.path.realpath(r)
                if full in seen: continue
                seen.add(full)
                for x in os.listdir(r):
                    p = os.path.join(r, x)
                    if os.path.isdir(p) and x not in paths: paths[x] = p
            except OSError: pass
        cls.paths = paths

    @classmethod
    def init(cls):
        cls.scan()
        cls.init = lambda *args: None

    @classmethod
    def refresh(cls):
        cls.scan()

#endregion

#region store_steam

class store_steam:
    class AcfStruct:
        def read(path):
            if not os.path.exists(path): return None
            with open(path, 'r') as f: return store_steam.AcfStruct(f.read())

        def __init__(self, region):
            def nextEndOf(str, open, close, startIndex):
                if open == close: raise Exception('"Open" and "Close" char are equivalent!')
                openItem = 0; closeItem = 0
                for i in range(startIndex, len(str)):
                    if str[i] == open: openItem += 1
                    if str[i] == close:
                        closeItem += 1
                        if closeItem > openItem: return i
                raise Exception('Not enough closing characters!')
            self.get = {}
            self.value = {}
            lengthOfRegion = len(region); index = 0
            while (lengthOfRegion > index):
                firstStart = region.find('"', index)
                if firstStart == -1: break
                firstEnd = region.find('"', firstStart + 1)
                index = firstEnd + 1
                first = region[firstStart + 1:firstEnd]
                secondStart = region.find('"', index)
                secondOpen = region.find('{', index)
                if secondStart == -1 and secondOpen == -1:
                    self.get[first] = None
                elif secondOpen == -1 or (secondStart != -1 and secondStart < secondOpen):
                    secondEnd = region.find('"', secondStart + 1)
                    index = secondEnd + 1
                    second = region[secondStart + 1:secondEnd]
                    self.value[first] = second.replace('\\\\', '\\')
                else:
                    secondClose = nextEndOf(region, '{', '}', secondOpen + 1)
                    acfs = store_steam.AcfStruct(region[secondOpen + 1:secondClose])
                    index = secondClose + 1
                    self.get[first] = acfs

        def repr(self, depth):
            b = []
            for (k,v) in self.value.items():
                b.append(f'{"  "*depth}"{k}": "{v}"\n')
            for (k,v) in self.get.items():
                b.append(f'{"  "*depth}"{k}" {{\n{"  "*depth}')
                if not v is None: b.append(v.repr(depth + 1))
                b.append(f'}}\n')
            return ''.join(b)
        def __repr__(self): return self.repr(0)

    @staticmethod
    def getPath():
        match system:
            case 'Windows':
                try: key = winreg.OpenKey(winreg.HKEY_CURRENT_USER, 'SOFTWARE\\Valve\\Steam', 0, winreg.KEY_READ)
                except FileNotFoundError:
                    try: key = winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, 'SOFTWARE\\Valve\\Steam', 0, winreg.KEY_READ | winreg.KEY_WOW64_32KEY)
                    except FileNotFoundError: return None
                return winreg.QueryValueEx(key, 'SteamPath')[0]
            case 'Linux': root = os.path.expanduser('~'); paths = [os.path.join(root, s, 'appcache') for s in ['.steam', '.steam/steam', '.steam/root', '.local/share/Steam']]
            case 'Darwin': roots = [os.path.expanduser('~'), '/Users/Shared']; paths = [os.path.join(root, 'Library/Application Support/Steam') for root in roots]
            case _: raise Exception(f'Unknown platform: {system}')
        return next(iter(s for s in paths if os.path.isdir(s)), None)
        
    @classmethod
    def init(cls):
        cls.init = lambda *args: None
        paths = cls.paths = {}
        root = cls.getPath()
        if not root: return
        # query games
        libraryFolders = cls.AcfStruct.read(os.path.join(root, 'steamapps/libraryfolders.vdf'))
        for folder in libraryFolders.get['libraryfolders'].get.values():
            path = folder.value['path']
            if not os.path.isdir(path): continue
            for appId in folder.get['apps'].value.keys():
                appManifest = cls.AcfStruct.read(os.path.join(path, f'steamapps/appmanifest_{appId}.acf'))
                if appManifest is None: continue
                # add appPath if exists
                appPath = os.path.join(path, 'steamapps', 'common', appManifest.get['AppState'].value['installdir'])
                if os.path.isdir(appPath): paths[appId] = appPath
        # print(f'Steam:{paths}')

#endregion

#region store_rockstar

class store_rockstar:
    @classmethod
    def init(cls):
        cls.init = lambda *args: None
        paths = cls.paths = {}
        if system != 'Windows': return
        names = ('InstallFolder', 'InstallFolderSteam', 'InstallFolderEpic')
        for access in (winreg.KEY_READ | winreg.KEY_WOW64_32KEY, winreg.KEY_READ | winreg.KEY_WOW64_64KEY):
            try: games = winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, r'SOFTWARE\Rockstar Games', 0, access)
            except FileNotFoundError: continue
            i = 0
            while True:
                try: name = winreg.EnumKey(games, i)
                except OSError: break
                i += 1
                if name in paths: continue
                try: key = winreg.OpenKey(games, name, 0, access)
                except FileNotFoundError: continue
                appPath = None
                for valueName in names:
                    try:
                        val = winreg.QueryValueEx(key, valueName)[0]
                        if isinstance(val, str) and os.path.isdir(val):
                            appPath = val
                            break
                    except FileNotFoundError: continue
                if appPath is None:
                    j = 0
                    while True:
                        try: valueName = winreg.EnumValue(key, j)[0]
                        except OSError: break
                        j += 1
                        if not valueName.startswith('InstallFolder') or valueName in names: continue
                        try:
                            val = winreg.QueryValueEx(key, valueName)[0]
                            if isinstance(val, str) and os.path.isdir(val):
                                appPath = val
                                break
                        except FileNotFoundError: continue
                if appPath: paths[name] = appPath
        # print(f'Rockstar:{paths}')

#endregion

#region store_ubisoft

class store_ubisoft:
    @staticmethod
    def getPath():
        match system:
            case 'Windows': root = os.getenv('LOCALAPPDATA'); paths = [os.path.join(root, 'Ubisoft Game Launcher')]
            case 'Linux':
                home = [os.path.expanduser('~'), '/Users/Shared']; search = ['??']
                paths = [os.path.join(h, s) for h in home for s in search]
            case 'Darwin':
                home = '/Users/Shared'; search = ['??']
                paths = [os.path.join(home, s) for s in search]
            case _: raise Exception(f'Unknown platform: {system}')
        return next(iter(s for s in paths if os.path.isdir(s)), None)
        
    @classmethod
    def init(cls):
        cls.init = lambda *args: None
        paths = cls.paths = {}
        root = cls.getPath()
        if not root or not os.path.exists(dbPath := os.path.join(root, 'settings.yaml')): return
        # query games
        with open(dbPath, 'r') as f: body = f.read()
        gamePath = body[body.index('game_installation_path:') + 23:body.index('installer_cache_path')].strip()
        for s in [s for s in os.listdir(gamePath)]:
            paths[s] = os.path.join(gamePath, s)
        # print(f'Ubisoft:{paths}')

#endregion

#region store_winreg

class store_winreg:
    @classmethod
    def init(cls):
        cls.init = lambda *args: None
        # print(f'WinReg:{cls.getPathByKey("GOG.com/Games/1207658680", None)}')

    @staticmethod
    def getPathByKey(key: str, elem: dict[str, object]) -> str:
        return store_winreg.getPathByRegistryKey(key, elem[key] if elem and key in elem else None) if platform.system() == 'Windows' else None

    @staticmethod
    def findRegistryPath(paths: list[str]) -> str:
        for p in paths:
            keyPath = p[1:].replace('/', '\\') if p.startswith('@') else f'SOFTWARE\\{p.replace('/', '\\')}'
            try: key = winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, keyPath, 0, winreg.KEY_READ)
            except FileNotFoundError:
                try: key = winreg.OpenKey(winreg.HKEY_CURRENT_USER, keyPath, 0, winreg.KEY_READ)
                except FileNotFoundError:
                    try: key = winreg.OpenKey(winreg.HKEY_CLASSES_ROOT, f'VirtualStore\\MACHINE\\{keyPath}', 0, winreg.KEY_READ)
                    except FileNotFoundError: key = None
            if key is None: continue
            # search directories
            path = None
            for search in ['Path', 'Install Dir', 'InstallDir', 'InstallLocation', '']:
                try:
                    val = winreg.QueryValueEx(key, search)[0]
                    if os.path.isdir(val): path = val; break
                except FileNotFoundError: continue
            # search files
            if path is None:
                for search in ['Installed Path', 'ExePath', 'Exe']:
                    try:
                        val = winreg.QueryValueEx(key, search)[0]
                        if os.path.exists(val): path = val; break
                    except FileNotFoundError: continue
                if path is not None: path = os.path.dirname(path)
            if path is not None and os.path.isdir(path): return path
        return None

    @staticmethod
    def getPathByRegistryKey(key: str, elem: dict[str, object]) -> str:
        path = store_winreg.findRegistryPath([f'Wow6432Node\\{key}', key])
        if not elem: return path
        elif 'path' in elem: return os.path.abspath(decodePath(elem['path'], path))
        elif 'xml' in elem and 'xmlPath' in elem:
            return store_winreg.getSingleFileValue(decodePath(elem['xml'], path), 'xml', elem['xmlPath'])
        return None

    @staticmethod
    def getSingleFileValue(path: str, ext: str, select: str) -> str:
        if not os.path.isfile(path): return None
        with open(path, 'r') as f: content = f.read()
        match ext:
            case 'xml': from xml.etree import ElementTree; value = getattr(ElementTree.fromstring(content).find(f'.{select}' if select.startswith('/') else select), 'text', None)
            case _: raise Exception(f'Unknown {ext}')
        return os.path.dirname(value) if value else None

#endregion
