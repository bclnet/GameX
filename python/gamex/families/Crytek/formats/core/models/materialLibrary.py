# MaterialLibrary
class MaterialLibrary:
    class Item:
        def __init__(self):
            self.Guid = None
            self.MaterialFileSource = None
            self.Material = None

    def __init__(self):
        self.GameName = None
        self.BaseDirectory = None
        self.MaterialLibraryItems = []
