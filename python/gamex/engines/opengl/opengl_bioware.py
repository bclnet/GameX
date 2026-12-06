from gamex.families.EA.Bioware.engines.wedObjectBuilder import getTexturePaths, toGeometry, toMaterialProp


class OpenGLObject:
    def __init__(self, name, isStatic, data, materials, source=None, manager=None):
        self.name = name
        self.isStatic = isStatic
        self.data = data
        self.materials = materials
        self.source = source
        self.manager = manager
        self.textures = None

    def drawGl(self):
        if self.textures is None: self.textures = _loadTextures(self.source, self.manager, self.data)
        drawWed(self.data, self.textures)


class OpenGLWedObjectBuilder:
    @staticmethod
    async def buildObject(source, path, isStatic, materialManager):
        # The pages are named here. The GL names are made on the first draw, when a context exists.
        data = toGeometry(path)
        materials = [toMaterialProp(sub.texture) for sub in data.submeshes]
        manager = getattr(materialManager, '_textureManager', None) if materialManager is not None else None
        for texturePath in getTexturePaths(path):
            if manager is not None: manager.preload(source, texturePath)
        return OpenGLObject('wed', isStatic, data, materials, source, manager)


def _archiveFor(source, path):
    # The explorer source is the game. A page path is a file inside one pak, usually the key.
    archives = getattr(source, 'archives', None)
    if not archives: return source
    for arc in archives:
        try:
            if arc.contains(path): return arc
        except Exception:
            continue
    return source


def _loadTextures(source, manager, data):
    textures = []
    subs = getattr(data, 'submeshes', None) or []
    if manager is None or source is None: return [0] * len(subs)
    import asyncio
    for sub in subs:
        tex = 0
        path = getattr(sub, 'texture', None)
        if path:
            try:
                made = asyncio.run(manager.create(_archiveFor(source, path), path))
                tex = made[0] if isinstance(made, tuple) else made
            except Exception as e:
                print(f'wed texture {path}: {e}')
        textures.append(int(tex) if tex else 0)
    return textures


def _xyz(v):
    if v is None: return 0.0, 0.0, 0.0
    if hasattr(v, 'x'): return float(v.x), float(v.y), float(v.z)
    return float(v[0]), float(v[1]), float(v[2])


def _uv(v):
    if v is None: return 0.0, 0.0
    if hasattr(v, 'x'): return float(v.x), float(v.y)
    return float(v[0]), float(v[1])


def drawWed(data, textures) -> None:
    vertices = getattr(data, 'vertices', None) if data is not None else None
    uvs = getattr(data, 'uvs', None) if data is not None else None
    subs = getattr(data, 'submeshes', None) if data is not None else None
    if not vertices or not subs or not uvs or len(uvs) != len(vertices): return
    ranges = []
    indices = []
    for sub in subs:
        tris = getattr(sub, 'triangles', None) or []
        ranges.append((len(indices), len(tris)))
        indices.extend(tris)
    if not indices: return
    from OpenGL.GL import GL_ARRAY_BUFFER, GL_CLAMP_TO_EDGE, GL_COMPILE_STATUS, GL_ELEMENT_ARRAY_BUFFER, GL_FLOAT, GL_FRAGMENT_SHADER, GL_LINEAR, GL_LINK_STATUS, GL_STATIC_DRAW, GL_TEXTURE0, GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_TEXTURE_MIN_FILTER, GL_TEXTURE_WRAP_S, GL_TEXTURE_WRAP_T, GL_TRIANGLES, GL_UNSIGNED_INT, GL_VERTEX_SHADER, glActiveTexture, glAttachShader, glBindBuffer, glBindTexture, glBindVertexArray, glBufferData, glCompileShader, glCreateProgram, glCreateShader, glDeleteShader, glDrawElements, glEnableVertexAttribArray, glGenBuffers, glGenVertexArrays, glGetProgramInfoLog, glGetProgramiv, glGetShaderInfoLog, glGetShaderiv, glGetUniformLocation, glLinkProgram, glShaderSource, glUniform1i, glTexParameteri, glUseProgram, glVertexAttribPointer
    import ctypes
    xs, ys, zs = [], [], []
    for v in vertices:
        x, y, z = _xyz(v)
        xs.append(x); ys.append(y); zs.append(z)
    cx = (min(xs) + max(xs)) * 0.5
    cy = (min(ys) + max(ys)) * 0.5
    cz = (min(zs) + max(zs)) * 0.5
    scale = max(max(xs) - cx, cx - min(xs), max(ys) - cy, cy - min(ys), max(zs) - cz, cz - min(zs), 1e-6)
    scale = 0.8 / scale
    packed = []
    for i, (x, y, z) in enumerate(zip(xs, ys, zs)):
        x = (x - cx) * scale; y = (y - cy) * scale; z = (z - cz) * scale
        u, v = _uv(uvs[i])
        # Infinity v is the top of the page. GL v is the bottom of the texture.
        packed.extend((x * 0.9 + z * 0.35, y * 0.9 - z * 0.2, 0.0, u, 1.0 - v))
    if not hasattr(drawWed, 'program'):
        vs = glCreateShader(GL_VERTEX_SHADER)
        glShaderSource(vs, '#version 330 core\nlayout(location=0) in vec3 a;\nlayout(location=1) in vec2 u;\nout vec2 v;\nvoid main(){ gl_Position = vec4(a, 1.0); v = u; }\n')
        glCompileShader(vs)
        fs = glCreateShader(GL_FRAGMENT_SHADER)
        glShaderSource(fs, '#version 330 core\nin vec2 v;\nuniform sampler2D tex;\nuniform int hasTex;\nout vec4 c;\nvoid main(){ c = hasTex == 1 ? texture(tex, v) : vec4(0.75, 0.78, 0.82, 1.0); }\n')
        glCompileShader(fs)
        program = glCreateProgram()
        glAttachShader(program, vs); glAttachShader(program, fs); glLinkProgram(program)
        if glGetShaderiv(vs, GL_COMPILE_STATUS) != 1: print(glGetShaderInfoLog(vs))
        if glGetShaderiv(fs, GL_COMPILE_STATUS) != 1: print(glGetShaderInfoLog(fs))
        glDeleteShader(vs); glDeleteShader(fs)
        if glGetProgramiv(program, GL_LINK_STATUS) != 1: print(glGetProgramInfoLog(program))
        drawWed.program = program
        drawWed.hasTex = glGetUniformLocation(program, 'hasTex')
        drawWed.tex = glGetUniformLocation(program, 'tex')
        drawWed.cache = {}
    key = id(data)
    slot = drawWed.cache.get(key)
    if slot is None:
        vao = glGenVertexArrays(1)
        glBindVertexArray(vao)
        vbo = glGenBuffers(1)
        glBindBuffer(GL_ARRAY_BUFFER, vbo)
        arr = (ctypes.c_float * len(packed))(*packed)
        glBufferData(GL_ARRAY_BUFFER, ctypes.sizeof(arr), arr, GL_STATIC_DRAW)
        glEnableVertexAttribArray(0)
        glVertexAttribPointer(0, 3, GL_FLOAT, False, 20, ctypes.c_void_p(0))
        glEnableVertexAttribArray(1)
        glVertexAttribPointer(1, 2, GL_FLOAT, False, 20, ctypes.c_void_p(12))
        ibo = glGenBuffers(1)
        glBindBuffer(GL_ELEMENT_ARRAY_BUFFER, ibo)
        idx = (ctypes.c_uint * len(indices))(*indices)
        glBufferData(GL_ELEMENT_ARRAY_BUFFER, ctypes.sizeof(idx), idx, GL_STATIC_DRAW)
        slot = (vao, ranges)
        drawWed.cache[key] = slot
    glUseProgram(drawWed.program)
    glUniform1i(drawWed.tex, 0)
    glBindVertexArray(slot[0])
    glActiveTexture(GL_TEXTURE0)
    for i, (first, count) in enumerate(slot[1]):
        if count <= 0: continue
        tex = textures[i] if textures and i < len(textures) else 0
        if tex:
            glBindTexture(GL_TEXTURE_2D, tex)
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR)
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR)
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE)
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE)
            glUniform1i(drawWed.hasTex, 1)
        else:
            glBindTexture(GL_TEXTURE_2D, 0)
            glUniform1i(drawWed.hasTex, 0)
        glDrawElements(GL_TRIANGLES, count, GL_UNSIGNED_INT, ctypes.c_void_p(first * 4))
    glBindVertexArray(0)
    glBindTexture(GL_TEXTURE_2D, 0)
    glUseProgram(0)
