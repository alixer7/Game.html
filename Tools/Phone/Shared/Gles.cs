using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Overcrest.Phone
{
    /// <summary>The part of OpenGL ES 3.1 that the player uses.</summary>
    internal static unsafe class Gles
    {
#if ANDROID
        private const string G = "libGLESv3.so", E = "libEGL.so";
#else
        private const string G = "libGLESv2.so.2", E = "libEGL.so.1";
#endif
        [DllImport(E)] public static extern IntPtr eglGetProcAddress([MarshalAs(UnmanagedType.LPStr)] string name);

        [DllImport(G)] public static extern int glGetError();
        [DllImport(G)] public static extern IntPtr glGetString(int name);
        [DllImport(G)] public static extern void glGetIntegerv(int name, int* value);
        [DllImport(G)] public static extern void glViewport(int x, int y, int w, int h);
        [DllImport(G)] public static extern void glScissor(int x, int y, int w, int h);
        [DllImport(G)] public static extern void glClearColor(float r, float g, float b, float a);
        [DllImport(G)] public static extern void glClear(int mask);
        [DllImport(G)] public static extern void glEnable(int cap);
        [DllImport(G)] public static extern void glDisable(int cap);
        [DllImport(G)] public static extern void glDepthFunc(int f);
        [DllImport(G)] public static extern void glDepthMask(byte on);
        [DllImport(G)] public static extern void glColorMask(byte r, byte g, byte b, byte a);
        [DllImport(G)] public static extern void glCullFace(int mode);
        [DllImport(G)] public static extern void glFrontFace(int mode);
        [DllImport(G)] public static extern void glBlendFuncSeparate(int src, int dst, int srcA, int dstA);
        [DllImport(G)] public static extern void glPolygonOffset(float factor, float units);
        [DllImport(G)] public static extern void glPixelStorei(int name, int value);

        [DllImport(G)] public static extern void glGenBuffers(int n, int* ids);
        [DllImport(G)] public static extern void glDeleteBuffers(int n, int* ids);
        [DllImport(G)] public static extern void glBindBuffer(int target, int id);
        [DllImport(G)] public static extern void glBufferData(int target, IntPtr size, void* data, int usage);
        [DllImport(G)] public static extern void glBufferSubData(int target, IntPtr offset, IntPtr size, void* data);
        [DllImport(G)] public static extern void glBindBufferBase(int target, int index, int id);
        [DllImport(G)] public static extern void glGenVertexArrays(int n, int* ids);
        [DllImport(G)] public static extern void glDeleteVertexArrays(int n, int* ids);
        [DllImport(G)] public static extern void glBindVertexArray(int id);
        [DllImport(G)] public static extern void glEnableVertexAttribArray(int index);
        [DllImport(G)] public static extern void glVertexAttribPointer(int index, int size, int type, byte normalised, int stride, IntPtr offset);
        [DllImport(G)] public static extern void glVertexAttrib4f(int index, float x, float y, float z, float w);
        [DllImport(G)] public static extern void glDrawElements(int mode, int count, int type, IntPtr offset);
        [DllImport(G)] public static extern void glDrawArrays(int mode, int first, int count);

        [DllImport(G)] public static extern int glCreateShader(int type);
        [DllImport(G)] public static extern void glDeleteShader(int id);
        [DllImport(G)] public static extern void glShaderSource(int id, int n, byte** text, int* length);
        [DllImport(G)] public static extern void glCompileShader(int id);
        [DllImport(G)] public static extern void glGetShaderiv(int id, int name, int* value);
        [DllImport(G)] public static extern void glGetShaderInfoLog(int id, int max, int* length, byte* log);
        [DllImport(G)] public static extern int glCreateProgram();
        [DllImport(G)] public static extern void glDeleteProgram(int id);
        [DllImport(G)] public static extern void glAttachShader(int program, int shader);
        [DllImport(G)] public static extern void glLinkProgram(int id);
        [DllImport(G)] public static extern void glUseProgram(int id);
        [DllImport(G)] public static extern void glGetProgramiv(int id, int name, int* value);
        [DllImport(G)] public static extern void glGetProgramInfoLog(int id, int max, int* length, byte* log);
        [DllImport(G)] public static extern void glProgramParameteri(int id, int name, int value);
        [DllImport(G)] public static extern void glGetProgramBinary(int id, int max, int* length, int* format, void* data);
        [DllImport(G)] public static extern void glProgramBinary(int id, int format, void* data, int length);
        [DllImport(G)] public static extern void glGetActiveUniform(int id, int index, int max, int* length, int* size, int* type, byte* name);
        [DllImport(G)] public static extern void glGetActiveUniformsiv(int id, int n, int* indices, int name, int* values);
        [DllImport(G)] public static extern void glGetActiveUniformBlockiv(int id, int index, int name, int* value);
        [DllImport(G)] public static extern void glGetActiveUniformBlockName(int id, int index, int max, int* length, byte* name);
        [DllImport(G)] public static extern void glUniformBlockBinding(int id, int index, int binding);
        [DllImport(G)] public static extern int glGetUniformLocation(int id, [MarshalAs(UnmanagedType.LPStr)] string name);
        [DllImport(G)] public static extern void glUniform1i(int location, int v);
        [DllImport(G)] public static extern void glUniform4f(int location, float x, float y, float z, float w);

        [DllImport(G)] public static extern void glGenTextures(int n, int* ids);
        [DllImport(G)] public static extern void glDeleteTextures(int n, int* ids);
        [DllImport(G)] public static extern void glBindTexture(int target, int id);
        [DllImport(G)] public static extern void glActiveTexture(int unit);
        [DllImport(G)] public static extern void glTexImage2D(int target, int level, int internalFormat, int w, int h, int border, int format, int type, void* data);
        [DllImport(G)] public static extern void glCompressedTexImage2D(int target, int level, int internalFormat, int w, int h, int border, int size, void* data);
        [DllImport(G)] public static extern void glTexParameteri(int target, int name, int value);
        [DllImport(G)] public static extern void glTexParameterf(int target, int name, float value);

        [DllImport(G)] public static extern void glGenFramebuffers(int n, int* ids);
        [DllImport(G)] public static extern void glDeleteFramebuffers(int n, int* ids);
        [DllImport(G)] public static extern void glBindFramebuffer(int target, int id);
        [DllImport(G)] public static extern void glFramebufferTexture2D(int target, int attachment, int textarget, int texture, int level);
        [DllImport(G)] public static extern void glGenRenderbuffers(int n, int* ids);
        [DllImport(G)] public static extern void glDeleteRenderbuffers(int n, int* ids);
        [DllImport(G)] public static extern void glBindRenderbuffer(int target, int id);
        [DllImport(G)] public static extern void glRenderbufferStorageMultisample(int target, int samples, int format, int w, int h);
        [DllImport(G)] public static extern void glFramebufferRenderbuffer(int target, int attachment, int rbTarget, int id);
        [DllImport(G)] public static extern int glCheckFramebufferStatus(int target);
        [DllImport(G)] public static extern void glBlitFramebuffer(int x0, int y0, int x1, int y1, int dx0, int dy0, int dx1, int dy1, int mask, int filter);
        [DllImport(G)] public static extern void glInvalidateFramebuffer(int target, int n, int* attachments);
        [DllImport(G)] public static extern void glDrawBuffers(int n, int* buffers);
        [DllImport(G)] public static extern void glReadPixels(int x, int y, int w, int h, int format, int type, void* data);
        [DllImport(G)] public static extern void glFinish();
        [DllImport(G)] public static extern void glFlush();

        public const int Texture2D = 0xDE1, CubeMap = 0x8513, CubeFace = 0x8515, Unit0 = 0x84C0;
        public const int ArrayBuffer = 0x8892, IndexBuffer = 0x8893, UniformBuffer = 0x8A11, Static = 0x88E4, Stream = 0x88E0, Dynamic = 0x88E8;
        public const int Float = 0x1406, HalfFloat = 0x140B, UByte = 0x1401, SignedByte = 0x1400, UShort = 0x1403, Short = 0x1402, UInt = 0x1405, Packed111110 = 0x8C3B;
        public const int Framebuffer = 0x8D40, ReadFramebuffer = 0x8CA8, DrawFramebuffer = 0x8CA9, Renderbuffer = 0x8D41, Colour0 = 0x8CE0, DepthAttachment = 0x8D00;
        public const int DepthTest = 0xB71, CullFace = 0xB44, Blend = 0xBE2, PolygonOffset = 0x8037, AlphaToCoverage = 0x809E;
        public const int ColourBit = 0x4000, DepthBit = 0x100, Triangles = 4;
        public const int Rgba = 0x1908, Rgb = 0x1907, Red = 0x1903, DepthComponent = 0x1902;
        public const int Rgba8 = 0x8058, Srgb8Alpha8 = 0x8C43, R8 = 0x8229, Rgba16F = 0x881A, R11G11B10F = 0x8C3A, Depth24 = 0x81A6;

        public static int Buffer() { int id; glGenBuffers(1, &id); return id; }
        public static int Texture() { int id; glGenTextures(1, &id); return id; }
        public static int Frame() { int id; glGenFramebuffers(1, &id); return id; }
        public static int Render() { int id; glGenRenderbuffers(1, &id); return id; }
        public static int VertexArray() { int id; glGenVertexArrays(1, &id); return id; }
        public static void DeleteBuffer(int id) { if (id != 0) glDeleteBuffers(1, &id); }
        public static void DeleteTexture(int id) { if (id != 0) glDeleteTextures(1, &id); }
        public static void DeleteFrame(int id) { if (id != 0) glDeleteFramebuffers(1, &id); }
        public static void DeleteRender(int id) { if (id != 0) glDeleteRenderbuffers(1, &id); }
        public static void DeleteVertexArray(int id) { if (id != 0) glDeleteVertexArrays(1, &id); }
        public static int Integer(int name) { int v = 0; glGetIntegerv(name, &v); return v; }
        public static string Text(int name) { return Marshal.PtrToStringAnsi(glGetString(name)) ?? ""; }

        public static void Upload(int target, int id, void* data, int bytes, int usage)
        {
            glBindBuffer(target, id);
            glBufferData(target, (IntPtr)bytes, data, usage);
        }

        /// <summary>Throws if anything has gone wrong since the last call. For setup code only, it stalls the driver.</summary>
        public static void Check(string where)
        {
            int e = glGetError();
            if (e != 0) throw new Exception("OpenGL error 0x" + e.ToString("x") + " at " + where);
        }

        public static int Compile(int type, byte[] source, string what)
        {
            int id = glCreateShader(type);
            fixed (byte* p = source) { byte* text = p; int n = source.Length; glShaderSource(id, 1, &text, &n); }
            glCompileShader(id);
            int ok; glGetShaderiv(id, 0x8B81, &ok);
            if (ok != 0) return id;
            var log = new byte[4096]; int length;
            fixed (byte* p = log) glGetShaderInfoLog(id, log.Length, &length, p);
            throw new Exception(what + ": " + Encoding.UTF8.GetString(log, 0, Math.Max(0, length)));
        }

        public static void Link(int program, int vertex, int fragment, string what)
        {
            glAttachShader(program, vertex);
            glAttachShader(program, fragment);
            glLinkProgram(program);
            int ok; glGetProgramiv(program, 0x8B82, &ok);
            if (ok != 0) return;
            var log = new byte[4096]; int length;
            fixed (byte* p = log) glGetProgramInfoLog(program, log.Length, &length, p);
            throw new Exception(what + ": " + Encoding.UTF8.GetString(log, 0, Math.Max(0, length)));
        }
    }
}
