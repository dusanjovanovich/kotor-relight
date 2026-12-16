/* Built only by native/CMakeLists.txt (Microsoft's compiler, in CI's msvc-compiles job): it stops
   that build unless MSVC compiles C11 with its conforming preprocessor, which /std:c11 switches on.
   eng/native.ps1 (clang, the shipped loader) never compiles this file. */
#if defined(_MSC_VER) && !defined(__clang__)   /* as rl.h: Microsoft's cl only, not clang-cl */
#if !defined(__STDC_VERSION__) || __STDC_VERSION__ < 201112L
#error "MSVC is not compiling C11: native/CMakeLists.txt must set CMAKE_C_STANDARD 11"
#endif
#if !defined(_MSVC_TRADITIONAL) || _MSVC_TRADITIONAL
#error "MSVC uses its traditional preprocessor: /std:c11 should have switched on /Zc:preprocessor"
#endif
#endif

typedef int rl_std_probe; /* ISO C wants at least one declaration in a file */
