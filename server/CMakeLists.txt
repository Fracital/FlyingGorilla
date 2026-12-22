cmake_minimum_required(VERSION 3.20)
project(flyinggorilla VERSION 3.10.0 LANGUAGES C)

option(FG_WERROR "Treat compiler warnings as errors" ON)
option(FG_SANITIZE "Build with AddressSanitizer + UndefinedBehaviorSanitizer" OFF)
option(FG_BUILD_TESTS "Build C11 unit and integration tests" ON)
option(FG_USE_LIBPQ "Link system libpq for standalone Postgres connection pooling" ON)
set(HOLYWISP_DIR "${CMAKE_CURRENT_SOURCE_DIR}/../../holyWisp" CACHE PATH "Path to holyWisp repository for holywisp/app.h")

set(CMAKE_C_STANDARD 11)
set(CMAKE_C_STANDARD_REQUIRED ON)
set(CMAKE_C_EXTENSIONS OFF)
set(CMAKE_EXPORT_COMPILE_COMMANDS ON)
set(CMAKE_POSITION_INDEPENDENT_CODE ON)

if(NOT CMAKE_BUILD_TYPE)
  set(CMAKE_BUILD_TYPE Release CACHE STRING "Build type" FORCE)
endif()

find_package(Threads REQUIRED)

add_library(fg_flags INTERFACE)
target_compile_definitions(fg_flags INTERFACE _GNU_SOURCE)
target_compile_options(fg_flags INTERFACE
  -Wall -Wextra -Wpedantic
  -Wshadow -Wvla -Wstrict-prototypes -Wmissing-prototypes
  -Wpointer-arith -Wwrite-strings -Wundef
  -Wno-unused-parameter
  -fno-common
)
if(FG_WERROR)
  target_compile_options(fg_flags INTERFACE -Werror)
endif()
if(FG_SANITIZE)
  target_compile_options(fg_flags INTERFACE -fsanitize=address,undefined -fno-omit-frame-pointer)
  target_link_options(fg_flags INTERFACE -fsanitize=address,undefined)
endif()
if(CMAKE_BUILD_TYPE STREQUAL "Release")
  target_compile_options(fg_flags INTERFACE -O3)
endif()

set(FG_PG_LIBS "")
set(FG_PG_INCS "")
if(FG_USE_LIBPQ)
  find_package(PostgreSQL QUIET)
  if(PostgreSQL_FOUND)
    set(FG_PG_LIBS ${PostgreSQL_LIBRARIES})
    set(FG_PG_INCS ${PostgreSQL_INCLUDE_DIRS})
    target_compile_definitions(fg_flags INTERFACE FG_HAVE_LIBPQ=1)
    message(STATUS "flyinggorilla: libpq enabled (${PostgreSQL_LIBRARIES})")
  else()
    message(STATUS "flyinggorilla: libpq not found; building without standalone libpq backend")
  endif()
endif()

set(FG_CRYPTO_LIBS "")
find_package(OpenSSL QUIET)
if(OpenSSL_FOUND)
  set(FG_CRYPTO_LIBS OpenSSL::Crypto)
  target_compile_definitions(fg_flags INTERFACE FG_HAVE_OPENSSL=1)
  message(STATUS "flyinggorilla: OpenSSL libcrypto enabled (${OPENSSL_VERSION})")
else()
  message(STATUS "flyinggorilla: OpenSSL not found; Argon2id/WebAuthn verification disabled")
endif()

set(FG_CORE_SOURCES
  src/c/crypto.c
  src/c/fgrand.c
  src/c/pg_pool.c
  src/c/redis_client.c
  src/c/rate_limit.c
  src/c/sim.c
  src/c/gorillaeye.c
  src/c/loot.c
  src/c/auth.c
  src/c/fg_accounts.c
  src/c/fg_economy.c
  src/c/fg_api.c
  src/c/fg_ws.c
)

set(FG_HAS_HW_APP FALSE)
if(NOT EXISTS "${HOLYWISP_DIR}/include/holywisp/app.h" AND EXISTS "/home/dev/src/holyWisp/include/holywisp/app.h")
  set(HOLYWISP_DIR "/home/dev/src/holyWisp")
endif()
if(EXISTS "${HOLYWISP_DIR}/include/holywisp/app.h")
  set(FG_HAS_HW_APP TRUE)
  list(APPEND FG_CORE_SOURCES src/c/hw_module.c)
  message(STATUS "flyinggorilla: holyWisp App ABI enabled (${HOLYWISP_DIR}/include/holywisp/app.h)")
endif()

# Compile core C11 sources once (PIC) and reuse object files for both libflyinggorilla.a and libhw_flyinggorilla.so.
add_library(fg_core_obj OBJECT ${FG_CORE_SOURCES})
target_include_directories(fg_core_obj
  PUBLIC  ${CMAKE_CURRENT_SOURCE_DIR}/include
  PRIVATE ${CMAKE_CURRENT_SOURCE_DIR}/src/c ${FG_PG_INCS}
)
if(FG_HAS_HW_APP)
  target_include_directories(fg_core_obj PUBLIC "${HOLYWISP_DIR}/include")
endif()
target_link_libraries(fg_core_obj PUBLIC fg_flags ${FG_CRYPTO_LIBS})

add_library(flyinggorilla STATIC $<TARGET_OBJECTS:fg_core_obj>)
set_target_properties(flyinggorilla PROPERTIES OUTPUT_NAME flyinggorilla)
target_include_directories(flyinggorilla
  PUBLIC ${CMAKE_CURRENT_SOURCE_DIR}/include
)
if(FG_HAS_HW_APP)
  target_include_directories(flyinggorilla PUBLIC "${HOLYWISP_DIR}/include")
endif()
target_link_libraries(flyinggorilla PUBLIC fg_flags Threads::Threads m ${FG_PG_LIBS} ${FG_CRYPTO_LIBS} ${CMAKE_DL_LIBS})

# Dynamic module target (`libhw_flyinggorilla.so`) loaded by holyWisp's `use flyinggorilla;` via dlopen().
if(FG_HAS_HW_APP)
  add_library(hw_flyinggorilla SHARED $<TARGET_OBJECTS:fg_core_obj>)
  set_target_properties(hw_flyinggorilla PROPERTIES OUTPUT_NAME hw_flyinggorilla)
  target_include_directories(hw_flyinggorilla
    PUBLIC ${CMAKE_CURRENT_SOURCE_DIR}/include "${HOLYWISP_DIR}/include"
  )
  target_link_libraries(hw_flyinggorilla PRIVATE fg_flags Threads::Threads m ${FG_PG_LIBS} ${FG_CRYPTO_LIBS} ${CMAKE_DL_LIBS})
endif()

add_executable(fg-standalone src/c/main.c)
target_link_libraries(fg-standalone PRIVATE flyinggorilla)

if(FG_BUILD_TESTS)
  enable_testing()

  set(FG_TESTS
    test_fgrand_sim
    test_auth_loot_rate
    test_fg_parity
  )

  foreach(t ${FG_TESTS})
    add_executable(${t} tests/c/${t}.c)
    target_include_directories(${t} PRIVATE
      ${CMAKE_CURRENT_SOURCE_DIR}/tests/c
      ${CMAKE_CURRENT_SOURCE_DIR}/src/c
    )
    target_compile_definitions(${t} PRIVATE
      FG_SOURCE_DIR="${CMAKE_CURRENT_SOURCE_DIR}"
    )
    target_link_libraries(${t} PRIVATE flyinggorilla)
    add_test(NAME ${t} COMMAND ${t})
  endforeach()

  if(FG_HAS_HW_APP AND EXISTS "${HOLYWISP_DIR}/src/server/app_registry.c")
    add_executable(test_hw_app_module
      tests/c/test_hw_app_module.c
      "${HOLYWISP_DIR}/src/server/app_registry.c"
    )
    target_include_directories(test_hw_app_module PRIVATE
      ${CMAKE_CURRENT_SOURCE_DIR}/tests/c
      ${CMAKE_CURRENT_SOURCE_DIR}/src/c
      "${HOLYWISP_DIR}/include"
    )
    target_compile_definitions(test_hw_app_module PRIVATE
      FG_BUILD_DIR="${CMAKE_CURRENT_BINARY_DIR}"
      FG_SOURCE_DIR="${CMAKE_CURRENT_SOURCE_DIR}"
    )
    target_link_libraries(test_hw_app_module PRIVATE flyinggorilla ${CMAKE_DL_LIBS})
    add_dependencies(test_hw_app_module hw_flyinggorilla)
    add_test(NAME test_hw_app_module COMMAND test_hw_app_module)
  endif()
endif()
