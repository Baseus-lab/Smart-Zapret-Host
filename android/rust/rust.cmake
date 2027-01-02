set(RUST_arm64-v8a aarch64-linux-android)
set(RUST_armeabi-v7a armv7-linux-androideabi)
set(RUST_x86 i686-linux-android)
set(RUST_x86_64 x86_64-linux-android)
set(TRIPLE "${RUST_${ANDROID_ABI}}")
if(NOT TRIPLE)
  message(FATAL_ERROR "Unsupported ABI: ${ANDROID_ABI}")
endif()
find_program(RUSTC rustc REQUIRED)
set(ARCHIVE "${CMAKE_CURRENT_BINARY_DIR}/libsmart_tls.a")
set(SOURCE_RS "${CMAKE_CURRENT_SOURCE_DIR}/rust/lib.rs")
add_custom_command(OUTPUT "${ARCHIVE}"
  COMMAND "${RUSTC}" --edition=2021 --crate-name smart_tls --crate-type staticlib
  --target "${TRIPLE}" -C panic=abort -C opt-level=s -C relocation-model=pic
  "${SOURCE_RS}" -o "${ARCHIVE}"
  DEPENDS "${SOURCE_RS}" VERBATIM)
add_custom_target(smart_tls_build DEPENDS "${ARCHIVE}")
add_dependencies(byedpi smart_tls_build)
target_link_libraries(byedpi PRIVATE "${ARCHIVE}")
