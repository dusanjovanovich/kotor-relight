# The native (C) side of Relight, for Microsoft's compiler. This build is a second opinion only:
# CI uses it to prove the loader's sources also compile cleanly with MSVC. Nothing built here is
# ever shipped. The real loader is built by eng/native.ps1 with clang and lld-link (pinned
# version, native/LOADER.lock), which also runs the unit tests and inspects the result.
cmake_minimum_required(VERSION 3.28)
project(relight_native C RC)

if(NOT CMAKE_SIZEOF_VOID_P EQUAL 4)
  message(FATAL_ERROR "The game is a 32-bit program: build for x86 (Win32).")
endif()

# C11, as the host tests and fuzz targets compile the portable sources (the shipped clang build
# passes no -std and uses clang's default). With MSVC, /std:c11 also switches on the conforming
# preprocessor (/Zc:preprocessor); msvc/std_probe.c stops the build if either is missing.
set(CMAKE_C_STANDARD 11)
set(CMAKE_C_STANDARD_REQUIRED ON)
set(CMAKE_C_EXTENSIONS OFF)

# For the C files only: the resource compiler (loader/version.rc) knows none of these options.
add_compile_options("$<$<COMPILE_LANGUAGE:C>:/W4;/WX;/GS-;/Zl;/arch:IA32>")
add_link_options(/NODEFAULTLIB /NXCOMPAT /Brepro)

set(PORTABLE loader/sha256.c loader/cfg.c loader/patches.c loader/imports.c loader/guard.c loader/ui.c loader/savefix.c loader/glwrap.c loader/crt.c)

set(LOADER loader/loader.c loader/log.c loader/gate.c loader/apply.c loader/interface.c loader/save.c loader/k1dc.c ${PORTABLE} loader/proxy.def loader/version.rc)

# The real thing: installed as binkw32.dll.
add_library(binkw32 SHARED ${LOADER})
target_link_options(binkw32 PRIVATE /ENTRY:DllEntry /DYNAMICBASE)
target_link_libraries(binkw32 PRIVATE kernel32)

# The two other builds of the same source that eng/native.ps1 makes, so every line compiles here
# too (finding H-B4): the diagnostic loader (native/diag/README.md) and the test loader. The test
# pin is a placeholder: eng/native.ps1 writes the stand-in fix's real fingerprint, and nothing
# built here is ever run.
add_library(binkw32_diag SHARED ${LOADER} loader/diag.c)
target_compile_definitions(binkw32_diag PRIVATE RELIGHT_DIAG)
target_link_options(binkw32_diag PRIVATE /ENTRY:DllEntry /DYNAMICBASE)
target_link_libraries(binkw32_diag PRIVATE kernel32)
file(WRITE ${CMAKE_CURRENT_BINARY_DIR}/pin/test_pin.h "static const unsigned char rl_k1dc_sha256[32] = { 0 };\n")
add_library(binkw32_test SHARED ${LOADER})
target_compile_definitions(binkw32_test PRIVATE RELIGHT_TEST_PIN)
target_include_directories(binkw32_test PRIVATE ${CMAKE_CURRENT_BINARY_DIR}/pin)
target_link_options(binkw32_test PRIVATE /ENTRY:DllEntry /DYNAMICBASE)
target_link_libraries(binkw32_test PRIVATE kernel32)
add_library(binkw32_test_nowrap SHARED ${LOADER})
target_compile_definitions(binkw32_test_nowrap PRIVATE RELIGHT_TEST_PIN RELIGHT_TEST_NO_GLWRAP)
target_include_directories(binkw32_test_nowrap PRIVATE ${CMAKE_CURRENT_BINARY_DIR}/pin)
target_link_options(binkw32_test_nowrap PRIVATE /ENTRY:DllEntry /DYNAMICBASE)
target_link_libraries(binkw32_test_nowrap PRIVATE kernel32)

# Built for its #error lines only (see the file).
add_library(std_probe OBJECT msvc/std_probe.c)

# Stand-ins for tests (see testgame/fakegame.c).
add_library(relight_bink SHARED testgame/fakebink.c testgame/fakebink.def)
target_link_options(relight_bink PRIVATE /ENTRY:DllEntry)
add_library(fakegl SHARED testgame/fakegl.c testgame/fakegl.def)
target_link_options(fakegl PRIVATE /ENTRY:DllEntry)
# MSVC's /O2 turns the byte-copy loop in fakeasi.c into a call to memcpy, and /NODEFAULTLIB leaves
# none: link the loader's own (loader/crt.c), as the loader targets do. eng/native.ps1's clang build
# does not need it and stays as it is (adding it there would change the stand-in's bytes, so its pin).
add_library(fakeasi SHARED testgame/fakeasi.c loader/crt.c)
target_link_options(fakeasi PRIVATE /ENTRY:DllEntry)
target_link_libraries(fakeasi PRIVATE kernel32)
