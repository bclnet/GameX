from __future__ import annotations
import importlib
from gamex import FileSource

_pkg = 'gamex.families.Activision.formats.blizzard+casc.'
CascConfig = importlib.import_module(_pkg + 'cascConfig').CascConfig
LoadFlags = importlib.import_module(_pkg + 'cascConfig').LoadFlags
_handler = importlib.import_module(_pkg + 'cascHandler')
CascHandler = _handler.CascHandler
BackgroundWorkerEx = _handler.BackgroundWorkerEx
LocaleFlags = _handler.LocaleFlags
CascFile = _handler.CascFile
Logger = importlib.import_module(_pkg + 'logger').Logger
Jenkins96 = importlib.import_module(_pkg + 'jenkins96').Jenkins96
WDC1Reader = importlib.import_module(_pkg + 'wdc1Reader').WDC1Reader

# CascContext
class CascContext:
    def __init__(self):
        self.worker = BackgroundWorkerEx()
        self.config = None
        self.handle = None
        self.root = None

    def read(self, filePath: str, product: str, files: list) -> None:
        localeFlags = LocaleFlags.enUS
        CascConfig.LoadFlags |= LoadFlags.Install
        self.config = CascConfig.LoadOnlineStorageConfig(product, 'us') if False else CascConfig.LoadLocalStorageConfig(filePath, product)
        self.handle = CascHandler.OpenStorage(self.config, self.worker)
        self.handle.Root.SetFlags(localeFlags, False, False)
        CascContext.CascLoadFileDataComplete(self.handle)
        self.handle.Root.LoadListFile('listfile.csv', self.worker)
        self.root = self.handle.Root.SetFlags(localeFlags, False)
        self.handle.Root.MergeInstall(self.handle.Install)
        CascContext.CascLoadFiles(self.handle, self.root, files)

    @staticmethod
    def CascLoadFiles(handle: CascHandler, folder, files: list) -> None:
        for f in folder.Files.values():
            files.append(FileSource(
                path = f.FullName,
                hash = f.Hash,
                #FileSize = f.GetFileSize(f.Hash),
            ))
        for f in folder.Folders.values():
            CascContext.CascLoadFiles(handle, f, files)

    @staticmethod
    def CascLoadFileDataComplete(casc: CascHandler) -> None:
        if not casc.FileExists('DBFilesClient\\FileDataComplete.db2'):
            return
        Logger.WriteLine('WowRootHandler: loading file names from FileDataComplete.db2...')
        s = casc.OpenFile('DBFilesClient\\FileDataComplete.db2')
        try:
            fd = WDC1Reader(s)
            hasher = Jenkins96()
            for row in fd:
                path = row.GetField(0)
                name = row.GetField(1)
                fullname = path + name
                fileHash = hasher.ComputeHash(fullname)
                # skip invalid names
                if not casc.FileExists(fileHash):
                    #Logger.WriteLine('Invalid file name: {0}', fullname)
                    continue
                CascFile.Files[fileHash] = CascFile(fileHash, fullname)
        finally:
            s.close()

    def readData(self, file: FileSource):
        return self.handle.OpenFile(file.hash)
