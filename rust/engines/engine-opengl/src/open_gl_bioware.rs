// PORT-SOURCE: Engines/GameX.Engine.OpenGL/OpenGL_Bioware.cs
// PORT-SHA: 5e7d6642201ec3e2
// PORT-STATUS: partial
//
// A WED. Each page is one submesh. Texture names are made in `buildObject`,
// because the Rust control calls `start` after `setGL`. C# waits for `DrawGl`,
// which is the first call that has a context on WPF. A missing page stays the
// gray a BSP uses. `drawPositions` is unchanged. Cargo was not run.

pub mod open_gl_wed_object_builder {
    use std::collections::HashMap;
    use std::io::{Error, ErrorKind};
    use std::sync::{Arc, Mutex, OnceLock};

    use glow::HasContext;
    use openx_engine_opengl::egin::gl_render::tex;
    use openx_engine_opengl::engine_open_gl::OpenGLMaterialManager;
    use openx_engine_opengl::gfx::open_gl::GL;
    use openx_gfx::gfx::{AnyArc, MaterialStd2Prop};
    use openx_poly::core::{BoxFuture, ISource, SourcePath, SourceRef};

    use gamex::binary::{getResult, MultiArchive};
    use gamex::meta::Tag;
    use gamex_bioware::engines::wed_object_builder::{self, WedMesh};
    use gamex_bioware::formats::wed::binary::Binary_Wed;

    /// C# `OpenGLWedObject`. `Textures` are GL names, one per submesh. 0 stays gray.
    #[derive(Clone)]
    pub struct OpenGLWedObject {
        pub Name: String,
        pub IsStatic: bool,
        pub Data: WedMesh,
        pub Materials: Vec<MaterialStd2Prop>,
        pub Textures: Vec<i32>,
    }

    impl OpenGLWedObject {
        /// C# `DrawGl`. The mesh is cached by this object's address.
        pub fn drawGl(&self) {
            let key = self as *const Self as usize;
            drawWed(key, &self.Data, &self.Textures);
        }
    }

    /// C# `OpenGLWedObjectBuilder.BuildObject`.
    pub fn buildObject<'a>(source: &'a SourceRef, path: &'a (dyn std::any::Any + Send + Sync), isStatic: bool, materialManager: &'a mut OpenGLMaterialManager) -> BoxFuture<'a, Result<AnyArc, Error>> {
        Box::pin(async move {
            let wed = path.downcast_ref::<Binary_Wed>().ok_or_else(|| Error::new(ErrorKind::InvalidInput, "InvalidCastException: Binary_Wed"))?;
            for texturePath in wed_object_builder::getTexturePaths(wed) {
                materialManager.textureManager.preload(source, &SourcePath::from(texturePath));
            }
            let data = wed_object_builder::toGeometry(wed);
            let mut materials = Vec::with_capacity(data.Submeshes.len());
            for sub in &data.Submeshes {
                materials.push(wed_object_builder::toMaterialProp(&sub.Texture));
            }
            // The pages are named above. The GL names are made here, while the context from `setGL` is current.
            let mut textures = Vec::with_capacity(data.Submeshes.len());
            for sub in &data.Submeshes {
                let mut id = 0;
                if !sub.Texture.is_empty() {
                    let src = archiveFor(source, &sub.Texture);
                    match getResult(materialManager.textureManager.create(&src, &SourcePath::from(sub.Texture.as_str()), None)) {
                        Ok((tex, _)) => id = tex,
                        Err(e) => eprintln!("wed texture {}: {e}", sub.Texture),
                    }
                }
                textures.push(id);
            }
            let built = OpenGLWedObject { Name: "wed".to_string(), IsStatic: isStatic, Data: data, Materials: materials, Textures: textures };
            Ok(Arc::new(built) as AnyArc)
        })
    }

    /// C# `ArchiveFor`. The explorer source is the game. A page path is a file inside one pak, usually the key.
    fn archiveFor(source: &SourceRef, path: &str) -> SourceRef {
        let Some(multi) = source.asAny().downcast_ref::<MultiArchive>() else { return source.clone(); };
        let tag = Tag::Str(path.to_string());
        for arc in &multi.archives {
            if arc.contains(&tag).unwrap_or(false) {
                return SourceRef(arc.clone() as Arc<dyn ISource>);
            }
        }
        source.clone()
    }

    struct WedGpu {
        program: glow::Program,
        hasTex: Option<glow::UniformLocation>,
        tex: Option<glow::UniformLocation>,
    }

    struct WedSlot {
        vao: glow::VertexArray,
        ranges: Vec<(i32, i32)>,
    }

    fn drawWed(key: usize, data: &WedMesh, textures: &[i32]) {
        if data.Vertices.is_empty() || data.Submeshes.is_empty() || data.UVs.len() != data.Vertices.len() { return; }
        let mut ranges = Vec::with_capacity(data.Submeshes.len());
        let mut indices = Vec::new();
        for sub in &data.Submeshes {
            ranges.push((indices.len() as i32, sub.Triangles.len() as i32));
            for i in &sub.Triangles { indices.push(*i as u32); }
        }
        if indices.is_empty() { return; }
        let gl = GL();
        let gpu = wedProgram(gl);
        let slot = wedSlot(gl, key, data, &indices, ranges);
        let ranges = slot.ranges.clone();
        unsafe {
            gl.use_program(Some(gpu.program));
            gl.uniform_1_i32(gpu.tex.as_ref(), 0);
            gl.bind_vertex_array(Some(slot.vao));
            gl.active_texture(glow::TEXTURE0);
            for (i, (first, count)) in ranges.iter().enumerate() {
                if *count <= 0 { continue; }
                let id = textures.get(i).copied().unwrap_or(0);
                if id != 0 {
                    gl.bind_texture(glow::TEXTURE_2D, tex(id));
                    gl.tex_parameter_i32(glow::TEXTURE_2D, glow::TEXTURE_MIN_FILTER, glow::LINEAR as i32);
                    gl.tex_parameter_i32(glow::TEXTURE_2D, glow::TEXTURE_MAG_FILTER, glow::LINEAR as i32);
                    gl.tex_parameter_i32(glow::TEXTURE_2D, glow::TEXTURE_WRAP_S, glow::CLAMP_TO_EDGE as i32);
                    gl.tex_parameter_i32(glow::TEXTURE_2D, glow::TEXTURE_WRAP_T, glow::CLAMP_TO_EDGE as i32);
                    gl.uniform_1_i32(gpu.hasTex.as_ref(), 1);
                }
                else {
                    gl.bind_texture(glow::TEXTURE_2D, None);
                    gl.uniform_1_i32(gpu.hasTex.as_ref(), 0);
                }
                gl.draw_elements(glow::TRIANGLES, *count, glow::UNSIGNED_INT, first * 4);
            }
            gl.bind_vertex_array(None);
            gl.bind_texture(glow::TEXTURE_2D, None);
            gl.use_program(None);
        }
    }

    fn wedProgram(gl: &glow::Context) -> &'static WedGpu {
        static PROGRAM: OnceLock<WedGpu> = OnceLock::new();
        PROGRAM.get_or_init(|| unsafe {
            let vs = gl.create_shader(glow::VERTEX_SHADER).expect("vertex shader");
            gl.shader_source(vs, "#version 330 core\nlayout(location=0) in vec3 a;\nlayout(location=1) in vec2 u;\nout vec2 v;\nvoid main(){ gl_Position = vec4(a, 1.0); v = u; }\n");
            gl.compile_shader(vs);
            let fs = gl.create_shader(glow::FRAGMENT_SHADER).expect("fragment shader");
            gl.shader_source(fs, "#version 330 core\nin vec2 v;\nuniform sampler2D tex;\nuniform int hasTex;\nout vec4 c;\nvoid main(){ c = hasTex == 1 ? texture(tex, v) : vec4(0.75, 0.78, 0.82, 1.0); }\n");
            gl.compile_shader(fs);
            let program = gl.create_program().expect("program");
            gl.attach_shader(program, vs);
            gl.attach_shader(program, fs);
            gl.link_program(program);
            if !gl.get_shader_compile_status(vs) { eprintln!("{}", gl.get_shader_info_log(vs)); }
            if !gl.get_shader_compile_status(fs) { eprintln!("{}", gl.get_shader_info_log(fs)); }
            gl.delete_shader(vs);
            gl.delete_shader(fs);
            if !gl.get_program_link_status(program) { eprintln!("{}", gl.get_program_info_log(program)); }
            WedGpu { program, hasTex: gl.get_uniform_location(program, "hasTex"), tex: gl.get_uniform_location(program, "tex") }
        })
    }

    fn wedSlot(gl: &glow::Context, key: usize, data: &WedMesh, indices: &[u32], ranges: Vec<(i32, i32)>) -> WedSlot {
        static CACHE: OnceLock<Mutex<HashMap<usize, WedSlot>>> = OnceLock::new();
        let cache = CACHE.get_or_init(|| Mutex::new(HashMap::new()));
        if let Some(slot) = cache.lock().unwrap().get(&key) {
            return WedSlot { vao: slot.vao, ranges: slot.ranges.clone() };
        }
        let positions: Vec<[f32; 3]> = data.Vertices.iter().map(|v| [v.x, v.y, v.z]).collect();
        let mut min = positions[0];
        let mut max = positions[0];
        for p in &positions {
            for c in 0..3 {
                min[c] = min[c].min(p[c]);
                max[c] = max[c].max(p[c]);
            }
        }
        let center = [(min[0] + max[0]) * 0.5, (min[1] + max[1]) * 0.5, (min[2] + max[2]) * 0.5];
        let mut scale = 1e-6f32;
        for c in 0..3 { scale = scale.max((max[c] - center[c]).abs()); }
        scale = 0.8 / scale;
        let mut packed = Vec::with_capacity(positions.len() * 5);
        for (i, p) in positions.iter().enumerate() {
            let x = (p[0] - center[0]) * scale;
            let y = (p[1] - center[1]) * scale;
            let z = (p[2] - center[2]) * scale;
            let uv = data.UVs[i];
            packed.push(x * 0.9 + z * 0.35);
            packed.push(y * 0.9 - z * 0.2);
            packed.push(0.0);
            packed.push(uv.x);
            packed.push(1.0 - uv.y);
        }
        let vao = unsafe {
            let vao = gl.create_vertex_array().expect("vao");
            gl.bind_vertex_array(Some(vao));
            let vbo = gl.create_buffer().expect("vbo");
            gl.bind_buffer(glow::ARRAY_BUFFER, Some(vbo));
            gl.buffer_data_u8_slice(glow::ARRAY_BUFFER, std::slice::from_raw_parts(packed.as_ptr() as *const u8, packed.len() * 4), glow::STATIC_DRAW);
            gl.enable_vertex_attrib_array(0);
            gl.vertex_attrib_pointer_f32(0, 3, glow::FLOAT, false, 20, 0);
            gl.enable_vertex_attrib_array(1);
            gl.vertex_attrib_pointer_f32(1, 2, glow::FLOAT, false, 20, 12);
            let ibo = gl.create_buffer().expect("ibo");
            gl.bind_buffer(glow::ELEMENT_ARRAY_BUFFER, Some(ibo));
            gl.buffer_data_u8_slice(glow::ELEMENT_ARRAY_BUFFER, std::slice::from_raw_parts(indices.as_ptr() as *const u8, indices.len() * 4), glow::STATIC_DRAW);
            gl.bind_vertex_array(None);
            vao
        };
        let slot = WedSlot { vao, ranges };
        let out = WedSlot { vao: slot.vao, ranges: slot.ranges.clone() };
        cache.lock().unwrap().insert(key, slot);
        out
    }
}
