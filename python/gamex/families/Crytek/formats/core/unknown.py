# Unknown mappings. Material.Color.vector3 and Material.Texture.maps live on Material.
def physicalProxys(chunk):
    return [{
        'indexs': [int(i) for i in x.Indices],
        'vertexs': x.Vertices,
    } for x in chunk.PhysicalProxies]
