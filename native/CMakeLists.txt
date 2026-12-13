# The native (C) side of Relight, for Microsoft's compiler. This build is a second opinion only:
# CI uses it to prove the loader's sources also compile cleanly with MSVC. Nothing built here is
# ever shipped. The real loader is built by eng/native.ps1 with clang and lld-link (pinned
# version, native/LOADER.lock), which also runs the unit tests and inspects the result.
cmake_minimum_required(VERSION 3.28)
project(relight_native C)

if(NOT CMAKE_SIZEOF_VOID_P EQUAL 4)
  message(FATAL_ERROR "The game is a 32-bit program: build for x86 (Win32).")
endif()

add_compile_options(/W4 /WX /GS- /Zl /arch:IA32)
add_link_options(/NODEFAULTLIB /NXCOMPAT /Brepro)

set(PORTABLE loader/sha256.c loader/cfg.c loader/patches.c loader/imports.c loader/guard.c loader/ui.c loader/savefix.c loader/crt.c)

# The real thing: installed as binkw32.dll.
add_library(binkw32 SHARED loader/loader.c loader/log.c loader/gate.c loader/apply.c loader/interface.c loader/save.c ${PORTABLE} loader/proxy.def)
target_link_options(binkw32 PRIVATE /ENTRY:DllEntry /DYNAMICBASE)
target_link_libraries(binkw32 PRIVATE kernel32)

# Stand-ins for tests (see testgame/fakegame.c).
add_library(relight_bink SHARED testgame/fakebink.c testgame/fakebink.def)
target_link_options(relight_bink PRIVATE /ENTRY:DllEntry)
add_library(fakeasi SHARED testgame/fakeasi.c)
target_link_options(fakeasi PRIVATE /ENTRY:DllEntry)
target_link_libraries(fakeasi PRIVATE kernel32)
