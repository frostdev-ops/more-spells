#!/bin/bash
# Builds libvfxgpu, which simulates and draws, into $KILN_OUT: from the Kiln checkout $KILN_SRC, or from the copy in kiln-patched/
# while Kiln's runner can't draw yet or run on macOS. Does nothing when what it would build is already there.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
src="${KILN_SRC:?set KILN_SRC to the Kiln checkout}"
out="${KILN_OUT:?set KILN_OUT to the folder for libvfxgpu}"
cpp="$src/native/services/vfx/shaders/gpu/vfxgpu.cpp"
grep -q vg_cmd_pass_begin "$cpp" || cpp="$here/kiln-patched/vfxgpu.cpp"
flags=(-std=c++17 -O1 -g -Wall -Wno-missing-field-initializers -fPIC)
if [ "$(uname -s)" = Darwin ]; then    # the Vulkan loader and MoltenVK from Homebrew, or a Vulkan SDK named by VULKAN_SDK
    vulkan="${VULKAN_SDK:-/opt/homebrew}"
    lib="$out/libvfxgpu.dylib"
    cxx="${CXX:-clang++}"
    flags+=(-dynamiclib -L "$vulkan/lib" -Wl,-rpath,"$vulkan/lib")
    [ -d "$vulkan/include/vulkan" ] && flags+=(-I "$vulkan/include")
else
    lib="$out/libvfxgpu.so"
    cxx="${CXX:-g++}"
    flags+=(-shared)
    headers="$src/native/third_party/imgui/vulkan-headers/include"
    [ -d "$headers" ] && flags+=(-I "$headers")
fi
mkdir -p "$out"
stamp="$out/libvfxgpu.built-from"
want="$(cksum < "$cpp")"
if [ -f "$lib" ] && [ -f "$stamp" ] && [ "$(cat "$stamp")" = "$want" ]; then exit 0; fi
"$cxx" "${flags[@]}" "$cpp" -o "$lib" -lvulkan
echo "$want" > "$stamp"
echo "built $lib from $cpp"
