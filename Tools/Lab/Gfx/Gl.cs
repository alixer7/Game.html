using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Overcrest.Lab
{
    /// <summary>Just enough EGL and OpenGL ES 3.2 to render off screen on a machine without a display.</summary>
    public static unsafe class Gl
    {
        const string E = "libEGL.so.1", G = "libGLESv2.so.2";
        [DllImport(E)] static extern IntPtr eglGetProcAddress(string n);
        [DllImport(E)] static extern IntPtr eglGetDisplay(IntPtr d);
        [DllImport(E)] static extern int eglInitialize(IntPtr d, out int a, out int b);
        [DllImport(E)] static extern int eglChooseConfig(IntPtr d, int[] at, IntPtr[] cfg, int n, out int got);
        [DllImport(E)] static extern int eglBindAPI(int api);
        [DllImport(E)] static extern IntPtr eglCreateContext(IntPtr d, IntPtr c, IntPtr s, int[] at);
        [DllImport(E)] static extern int eglMakeCurrent(IntPtr d, IntPtr a, IntPtr b, IntPtr c);
        [DllImport(E)] static extern int eglGetError();
        delegate IntPtr GetPlatformDisplay(int platform, IntPtr native, int[] at);

        static bool _ready;
        public static void Init()
        {
            if (_ready) return;
            var p = eglGetProcAddress("eglGetPlatformDisplayEXT");
            IntPtr d = Marshal.GetDelegateForFunctionPointer<GetPlatformDisplay>(p)(0x31DD, IntPtr.Zero, null);
            if (eglInitialize(d, out _, out _) == 0) throw new Exception("eglInitialize " + eglGetError().ToString("x"));
            eglBindAPI(0x30A0);
            var cfg = new IntPtr[1]; eglChooseConfig(d, new[] { 0x3033, 0x0001, 0x3040, 0x40, 0x3038 }, cfg, 1, out int n);
            IntPtr c = eglCreateContext(d, n > 0 ? cfg[0] : IntPtr.Zero, IntPtr.Zero, new[] { 0x3098, 3, 0x30FB, 2, 0x3038 });
            if (c == IntPtr.Zero) throw new Exception("eglCreateContext " + eglGetError().ToString("x"));
            if (eglMakeCurrent(d, IntPtr.Zero, IntPtr.Zero, c) == 0) throw new Exception("eglMakeCurrent " + eglGetError().ToString("x"));
            _ready = true;
        }

        [DllImport(G)] public static extern int glGetError();
        [DllImport(G)] public static extern void glViewport(int x, int y, int w, int h);
        [DllImport(G)] public static extern void glClearColor(float r, float g, float b, float a);
        [DllImport(G)] public static extern void glClearDepthf(float d);
        [DllImport(G)] public static extern void glClear(int m);
        [DllImport(G)] public static extern void glEnable(int c);
        [DllImport(G)] public static extern void glDisable(int c);
        [DllImport(G)] public static extern void glDepthFunc(int f);
        [DllImport(G)] public static extern void glDepthMask(byte b);
        [DllImport(G)] public static extern void glColorMask(byte r, byte g, byte b, byte a);
        [DllImport(G)] public static extern void glCullFace(int m);
        [DllImport(G)] public static extern void glFrontFace(int m);
        [DllImport(G)] public static extern void glBlendFuncSeparate(int a, int b, int c, int d);
        [DllImport(G)] public static extern void glPolygonOffset(float a, float b);
        [DllImport(G)] public static extern void glGenBuffers(int n, out int b);
        [DllImport(G)] public static extern void glDeleteBuffers(int n, ref int b);
        [DllImport(G)] public static extern void glBindBuffer(int t, int b);
        [DllImport(G)] public static extern void glBufferData(int t, IntPtr size, void* data, int usage);
        [DllImport(G)] public static extern void glBindBufferBase(int t, int i, int b);
        [DllImport(G)] public static extern void glGenVertexArrays(int n, out int a);
        [DllImport(G)] public static extern void glDeleteVertexArrays(int n, ref int a);
        [DllImport(G)] public static extern void glBindVertexArray(int a);
        [DllImport(G)] public static extern void glEnableVertexAttribArray(int i);
        [DllImport(G)] public static extern void glDisableVertexAttribArray(int i);
        [DllImport(G)] public static extern void glVertexAttribPointer(int i, int size, int type, byte norm, int stride, IntPtr off);
        [DllImport(G)] public static extern void glVertexAttrib4f(int i, float x, float y, float z, float w);
        [DllImport(G)] public static extern void glDrawElements(int mode, int count, int type, IntPtr off);
        [DllImport(G)] public static extern void glDrawArrays(int mode, int first, int count);
        [DllImport(G)] public static extern int glCreateShader(int t);
        [DllImport(G)] public static extern void glShaderSource(int s, int n, string[] src, int[] len);
        [DllImport(G)] public static extern void glCompileShader(int s);
        [DllImport(G)] public static extern void glGetShaderiv(int s, int p, out int v);
        [DllImport(G)] public static extern void glGetShaderInfoLog(int s, int max, out int len, byte[] log);
        [DllImport(G)] public static extern int glCreateProgram();
        [DllImport(G)] public static extern void glAttachShader(int p, int s);
        [DllImport(G)] public static extern void glLinkProgram(int p);
        [DllImport(G)] public static extern void glUseProgram(int p);
        [DllImport(G)] public static extern void glGetProgramiv(int p, int n, out int v);
        [DllImport(G)] public static extern void glGetProgramInfoLog(int p, int max, out int len, byte[] log);
        [DllImport(G)] public static extern void glGetActiveUniform(int p, int i, int max, out int len, out int size, out int type, byte[] name);
        [DllImport(G)] public static extern void glGetActiveUniformsiv(int p, int n, int[] idx, int pname, int[] v);
        [DllImport(G)] public static extern void glGetActiveUniformBlockiv(int p, int i, int pname, out int v);
        [DllImport(G)] public static extern void glUniformBlockBinding(int p, int i, int b);
        [DllImport(G)] public static extern int glGetUniformLocation(int p, string n);
        [DllImport(G)] public static extern int glGetAttribLocation(int p, string n);
        [DllImport(G)] public static extern void glUniform1i(int l, int v);
        [DllImport(G)] public static extern void glUniform1f(int l, float v);
        [DllImport(G)] public static extern void glUniform2f(int l, float a, float b);
        [DllImport(G)] public static extern void glUniform4f(int l, float a, float b, float c, float d);
        [DllImport(G)] public static extern void glGenTextures(int n, out int t);
        [DllImport(G)] public static extern void glDeleteTextures(int n, ref int t);
        [DllImport(G)] public static extern void glBindTexture(int t, int i);
        [DllImport(G)] public static extern void glActiveTexture(int t);
        [DllImport(G)] public static extern void glTexImage2D(int t, int l, int ifmt, int w, int h, int b, int f, int ty, void* p);
        [DllImport(G)] public static extern void glTexParameteri(int t, int p, int v);
        [DllImport(G)] public static extern void glTexParameterf(int t, int p, float v);
        [DllImport(G)] public static extern void glGenerateMipmap(int t);
        [DllImport(G)] public static extern void glPixelStorei(int p, int v);
        [DllImport(G)] public static extern void glGenFramebuffers(int n, out int f);
        [DllImport(G)] public static extern void glDeleteFramebuffers(int n, ref int f);
        [DllImport(G)] public static extern void glBindFramebuffer(int t, int f);
        [DllImport(G)] public static extern void glFramebufferTexture2D(int t, int a, int tt, int tex, int l);
        [DllImport(G)] public static extern void glGenRenderbuffers(int n, out int r);
        [DllImport(G)] public static extern void glDeleteRenderbuffers(int n, ref int r);
        [DllImport(G)] public static extern void glBindRenderbuffer(int t, int r);
        [DllImport(G)] public static extern void glRenderbufferStorageMultisample(int t, int s, int f, int w, int h);
        [DllImport(G)] public static extern void glFramebufferRenderbuffer(int t, int a, int rt, int r);
        [DllImport(G)] public static extern int glCheckFramebufferStatus(int t);
        [DllImport(G)] public static extern void glBlitFramebuffer(int a, int b, int c, int d, int e, int f, int g, int h, int mask, int filter);
        [DllImport(G)] public static extern void glDrawBuffers(int n, int[] b);
        [DllImport(G)] public static extern void glReadPixels(int x, int y, int w, int h, int f, int t, void* p);
        [DllImport(G)] public static extern void glFinish();

        public const int TRIANGLES = 4, DEPTH_TEST = 0xB71, CULL_FACE = 0xB44, BLEND = 0xBE2, POLYGON_OFFSET_FILL = 0x8037;
        public const int TEX2D = 0xDE1, CUBE = 0x8513, CUBE_PX = 0x8515, TEX0 = 0x84C0;
        public const int ARRAY_BUFFER = 0x8892, ELEMENT_BUFFER = 0x8893, UNIFORM_BUFFER = 0x8A11, STATIC = 0x88E4, DYNAMIC = 0x88E8;
        public const int FLOAT = 0x1406, HALF = 0x140B, UBYTE = 0x1401, USHORT = 0x1403, UINT = 0x1405, SHORT = 0x1402, BYTE = 0x1400;
        public const int FB = 0x8D40, READ_FB = 0x8CA8, DRAW_FB = 0x8CA9, RB = 0x8D41, COLOR0 = 0x8CE0, DEPTH_ATT = 0x8D00;
        public const int COLOR_BIT = 0x4000, DEPTH_BIT = 0x100;

        public static void Check(string where) { int e = glGetError(); if (e != 0) throw new Exception($"GL error 0x{e:x} at {where}"); }

        public static int Compile(int type, string src, string what)
        {
            int s = glCreateShader(type); glShaderSource(s, 1, new[] { src }, null); glCompileShader(s);
            glGetShaderiv(s, 0x8B81, out int ok);
            if (ok == 0) { var log = new byte[8192]; glGetShaderInfoLog(s, log.Length, out int n, log); throw new Exception(what + "\n" + Encoding.UTF8.GetString(log, 0, n) + "\n" + src); }
            return s;
        }

        public static int Link(int vs, int fs, string what)
        {
            int p = glCreateProgram(); glAttachShader(p, vs); glAttachShader(p, fs); glLinkProgram(p);
            glGetProgramiv(p, 0x8B82, out int ok);
            if (ok == 0) { var log = new byte[8192]; glGetProgramInfoLog(p, log.Length, out int n, log); throw new Exception(what + "\n" + Encoding.UTF8.GetString(log, 0, n)); }
            return p;
        }
    }
}
