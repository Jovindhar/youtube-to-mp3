/*
 * A stand-in for icuuc.dll, the text encoding library that Windows has included since version 10.
 *
 * Wine and CrossOver don't include it, and Picard can't start without it because its Qt library links
 * to these functions. Picard never calls them, so here they only answer that nothing is available.
 *
 * icuuc.dll is built from this file with zig 0.17.1 (pip install ziglang==0.17.1):
 *
 *     python -m ziglang cc -target x86_64-windows-gnu -Os -s -shared -nostdlib -o icuuc.dll icuuc.c
 */

#define EXPORT __declspec(dllexport)

typedef struct Converter Converter;
typedef void Callback(void);
typedef enum { FileAccessError = 4 } ErrorCode;

static void *fail(ErrorCode *error)
{
    *error = FileAccessError;
    return 0;
}

int DllMainCRTStartup(void *module, unsigned reason, void *reserved) { return 1; }

EXPORT Converter *ucnv_open(const char *name, ErrorCode *error) { return fail(error); }
EXPORT void ucnv_close(Converter *converter) {}
EXPORT void ucnv_reset(Converter *converter) {}

EXPORT int ucnv_countAvailable(void) { return 0; }
EXPORT const char *ucnv_getAvailableName(int index) { return 0; }
EXPORT const char *ucnv_getStandardName(const char *name, const char *standard, ErrorCode *error) { return fail(error); }
EXPORT const char *ucnv_getName(const Converter *converter, ErrorCode *error) { return fail(error); }
EXPORT signed char ucnv_getMaxCharSize(const Converter *converter) { return 1; }

EXPORT void ucnv_toUnicode(Converter *converter, void **target, const void *targetEnd, const char **source,
    const char *sourceEnd, int *offsets, signed char flush, ErrorCode *error) { fail(error); }
EXPORT void ucnv_fromUnicode(Converter *converter, char **target, const char *targetEnd, const void **source,
    const void *sourceEnd, int *offsets, signed char flush, ErrorCode *error) { fail(error); }
EXPORT int ucnv_toUCountPending(const Converter *converter, ErrorCode *error) { fail(error); return 0; }
EXPORT int ucnv_fromUCountPending(const Converter *converter, ErrorCode *error) { fail(error); return 0; }

EXPORT void UCNV_TO_U_CALLBACK_SUBSTITUTE(void) {}
EXPORT void UCNV_FROM_U_CALLBACK_SUBSTITUTE(void) {}
EXPORT void ucnv_getToUCallBack(const Converter *converter, Callback **action, const void **context) { *action = 0; *context = 0; }
EXPORT void ucnv_getFromUCallBack(const Converter *converter, Callback **action, const void **context) { *action = 0; *context = 0; }
EXPORT void ucnv_setToUCallBack(Converter *converter, Callback *action, const void *context, Callback **oldAction,
    const void **oldContext, ErrorCode *error) { fail(error); }
EXPORT void ucnv_setFromUCallBack(Converter *converter, Callback *action, const void *context, Callback **oldAction,
    const void **oldContext, ErrorCode *error) { fail(error); }
EXPORT void ucnv_cbToUWriteUChars(void *args, const void *source, int length, int offsetIndex, ErrorCode *error) { fail(error); }
EXPORT void ucnv_cbFromUWriteUChars(void *args, const void **source, const void *sourceEnd, int offsetIndex, ErrorCode *error) { fail(error); }
