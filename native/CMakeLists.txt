# The native (C/C++) side of Relight: 32-bit Windows DLLs that run inside the game.
# In milestone M1 this only proves the toolchain with two tiny files. Used by CI with Microsoft's
# compiler; on macOS eng/native.ps1 builds the same sources with clang and lld-link.
cmake_minimum_required(VERSION 3.28)
project(relight_native C)

if(NOT CMAKE_SIZEOF_VOID_P EQUAL 4)
  message(FATAL_ERROR "The game is a 32-bit program: build for x86 (Win32).")
endif()

add_compile_options(/W4 /WX /GS- /Zl)
add_link_options(/NODEFAULTLIB /DYNAMICBASE /NXCOMPAT /Brepro)

add_library(hello-proxy SHARED proof/hello_proxy.c proof/hello_proxy.def)
target_link_options(hello-proxy PRIVATE /ENTRY:DllEntry)
target_link_libraries(hello-proxy PRIVATE kernel32)

add_executable(fakegame proof/fakegame.c)
target_link_options(fakegame PRIVATE /ENTRY:Entry /SUBSYSTEM:CONSOLE)
target_link_libraries(fakegame PRIVATE hello-proxy kernel32)
