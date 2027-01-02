// The native side of Platform.Maui.Impeller's browser host, compiled into the app's dotnet.native.wasm with libimpeller.a.
//
// Impeller's OpenGL ES backend asks for its GL functions through a callback; on the web they are Emscripten's WebGL2
// bindings (linked with -sGL_ENABLE_GET_PROC_ADDRESS), which emscripten_webgl_get_proc_address hands out. Managed code
// can't produce that C function pointer, so the context is created here.

#include <emscripten/html5_webgl.h>
#include <stdint.h>

typedef struct ImpellerContext_* ImpellerContext;
typedef void* (*ImpellerProcAddressCallback)(const char* proc_name, void* user_data);

ImpellerContext ImpellerContextCreateOpenGLESNew(uint32_t version,
                                                 ImpellerProcAddressCallback gl_proc_address_callback,
                                                 void* gl_proc_address_callback_user_data);

static void* impeller_web_gl_proc(const char* proc_name, void* user_data) {
  (void)user_data;
  return emscripten_webgl_get_proc_address(proc_name);
}

ImpellerContext impeller_web_create_gl_context(uint32_t version) {
  return ImpellerContextCreateOpenGLESNew(version, impeller_web_gl_proc, 0);
}
