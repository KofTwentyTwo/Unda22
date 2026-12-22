# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT

cmake_minimum_required(VERSION 4.2.3)
if(NOT CMAKE_VERSION VERSION_EQUAL "4.2.3")
   message(FATAL_ERROR "Use the pinned CMake 4.2.3 distribution documented in README.md.")
endif()
project(Unda22 LANGUAGES C CXX)

# Keep the Windows binaries runnable on a host without a developer runtime.
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")
set(CMAKE_C_STANDARD 17)
set(CMAKE_C_STANDARD_REQUIRED ON)
set(CMAKE_C_EXTENSIONS OFF)
set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)
# These targets use headers only. Avoid scanning every source for C++ modules.
set(CMAKE_CXX_SCAN_FOR_MODULES OFF)
if(MSVC)
   add_compile_options(/W4 /WX /utf-8 $<$<COMPILE_LANGUAGE:CXX>:/permissive->)
   add_link_options($<$<CONFIG:Debug>:/PROFILE> $<$<CONFIG:Debug>:/INCREMENTAL:NO>)
endif()

add_library(unda22_engine SHARED src/engine/engine.cpp)
target_compile_definitions(unda22_engine PRIVATE UNDA22_BUILD_DLL)
target_include_directories(unda22_engine PUBLIC include)
set_target_properties(unda22_engine PROPERTIES CXX_VISIBILITY_PRESET hidden)

# Compile the CLI as C so the public header and the actual DLL boundary are exercised.
add_executable(unda22 src/cli/main.c)
target_link_libraries(unda22 PRIVATE unda22_engine)

if(WIN32)
   add_library(unda22_player SHARED src/windows/player.cpp)
   target_include_directories(unda22_player PUBLIC include)
   target_compile_definitions(unda22_player PRIVATE UNDA22_BUILD_PLAYER WIN32_LEAN_AND_MEAN NOMINMAX)
   target_link_libraries(unda22_player PRIVATE unda22_engine ole32 avrt)
endif()

include(CTest)
if(BUILD_TESTING)
   # Exercise the actual Apple ABI against the same engine DLL as the desktop player.
   add_executable(apple_tests tests/apple_tests.cpp apple/Bridge/Bridge.cpp)
   target_include_directories(apple_tests PRIVATE apple/Bridge/include)
   target_link_libraries(apple_tests PRIVATE unda22_engine)
   add_test(NAME apple.bridge COMMAND apple_tests)
   set_tests_properties(apple.bridge PROPERTIES LABELS fast TIMEOUT 15)
   add_executable(apple_player_tests mobile/Tests.cpp apple/Bridge/Bridge.cpp)
   target_include_directories(apple_player_tests PRIVATE apple/Bridge/include)
   target_compile_definitions(apple_player_tests PRIVATE MOBILE_SHARED_BRIDGE)
   target_link_libraries(apple_player_tests PRIVATE unda22_engine)
   add_test(NAME apple.player COMMAND apple_player_tests)
   set_tests_properties(apple.player PROPERTIES LABELS fast TIMEOUT 30)

   add_executable(engine_tests tests/engine_tests.cpp)
   target_link_libraries(engine_tests PRIVATE unda22_engine)
   add_test(NAME engine.contract COMMAND engine_tests)
   add_executable(transport_tests tests/transport_tests.cpp)
   target_include_directories(transport_tests PRIVATE include src/engine)
   add_test(NAME engine.transport COMMAND transport_tests)
   set_tests_properties(engine.transport PROPERTIES LABELS fast TIMEOUT 15)
   add_executable(music_tests tests/music_tests.cpp)
   target_include_directories(music_tests PRIVATE include src/engine)
   add_test(NAME engine.music COMMAND music_tests)
   add_executable(playback_tests tests/playback_tests.cpp)
   target_include_directories(playback_tests PRIVATE include src/windows)
   target_link_libraries(playback_tests PRIVATE unda22_engine)
   add_test(NAME playback.packets COMMAND playback_tests)
   set_tests_properties(playback.packets PROPERTIES LABELS fast TIMEOUT 60)
   if(WIN32)
      add_executable(device_tests tests/device_tests.cpp)
      target_include_directories(device_tests PRIVATE src/windows)
      target_compile_definitions(device_tests PRIVATE WIN32_LEAN_AND_MEAN NOMINMAX)
      target_link_libraries(device_tests PRIVATE unda22_player ole32)
      add_test(NAME playback.lifecycle COMMAND device_tests)
      add_executable(mix_tests tests/mix_tests.cpp)
      target_include_directories(mix_tests PRIVATE src/windows)
      target_compile_definitions(mix_tests PRIVATE WIN32_LEAN_AND_MEAN NOMINMAX)
      target_link_libraries(mix_tests PRIVATE unda22_engine ole32)
      add_test(NAME playback.mix_arguments COMMAND "${CMAKE_COMMAND}" "-DPROBE=$<TARGET_FILE:mix_tests>"
         -P "${PROJECT_SOURCE_DIR}/tests/mix_arguments.cmake")
      set_tests_properties(playback.mix_arguments PROPERTIES LABELS fast TIMEOUT 15)
      foreach(mix IN ITEMS 44100 48000 96000)
         foreach(source IN ITEMS 48000 96000)
            add_test(NAME mix.${mix}.${source} COMMAND mix_tests ${mix} ${source})
            set_tests_properties(mix.${mix}.${source} PROPERTIES LABELS mix TIMEOUT 20 RUN_SERIAL TRUE)
         endforeach()
      endforeach()
      add_executable(continuity_tests tests/continuity_tests.cpp)
      target_compile_definitions(continuity_tests PRIVATE WIN32_LEAN_AND_MEAN NOMINMAX)
      target_link_libraries(continuity_tests PRIVATE unda22_player psapi)
      foreach(duration IN ITEMS 65 28800 86400)
         add_test(NAME continuity.${duration} COMMAND continuity_tests "${duration}")
         math(EXPR deadline "${duration} + 90")
         set_tests_properties(continuity.${duration} PROPERTIES LABELS "continuity" TIMEOUT "${deadline}" RUN_SERIAL TRUE)
      endforeach()
      add_test(NAME quality.source COMMAND pwsh -NoLogo -NoProfile -NonInteractive
         -File "${PROJECT_SOURCE_DIR}/tools/Test-SourceQuality.ps1")
      set_tests_properties(quality.source PROPERTIES LABELS fast TIMEOUT 45)
      add_test(NAME study.lossless COMMAND pwsh -NoLogo -NoProfile -NonInteractive -Command
         "$ErrorActionPreference = 'Stop'; Import-Module Pester -RequiredVersion 5.7.1; $r = Invoke-Pester -Path ./tests -PassThru; if($r.Result -ne 'Passed' -or $r.PassedCount -lt 491 -or $r.TotalCount -ne $r.PassedCount) { exit 1 }"
         WORKING_DIRECTORY "${PROJECT_SOURCE_DIR}")
      set_tests_properties(study.lossless PROPERTIES LABELS study TIMEOUT 360)
      add_test(NAME candidate.audio COMMAND pwsh -NoLogo -NoProfile -NonInteractive
         -File "${PROJECT_SOURCE_DIR}/tools/Test-BlueHour.ps1" -Full)
      set_tests_properties(candidate.audio PROPERTIES LABELS candidate TIMEOUT 1200 RUN_SERIAL TRUE)
      add_test(NAME hardware.muted COMMAND device_tests --muted-endpoint)
      set_tests_properties(hardware.muted PROPERTIES LABELS hardware TIMEOUT 40 RUN_SERIAL TRUE)
      set_tests_properties(playback.lifecycle PROPERTIES LABELS fast TIMEOUT 15)
   endif()
   set_tests_properties(engine.music PROPERTIES LABELS fast TIMEOUT 60)
   add_test(NAME cli.smoke COMMAND unda22 --smoke)
   add_test(NAME cli.missing_argument COMMAND unda22)
   add_test(NAME cli.invalid_option COMMAND unda22 --unknown)
   add_test(NAME cli.extra_argument COMMAND unda22 --smoke extra)
   add_test(NAME cli.pcm COMMAND "${CMAKE_COMMAND}" "-DPLAYER=$<TARGET_FILE:unda22>" -P "${PROJECT_SOURCE_DIR}/tests/pcm.cmake")
   add_test(NAME cli.seed_range COMMAND unda22 --pcm 18446744073709551616 1)
   add_test(NAME cli.seed_sign COMMAND unda22 --pcm -1 1)
   add_test(NAME cli.duration_zero COMMAND unda22 --pcm 1 0)
   add_test(NAME cli.duration_range COMMAND unda22 --pcm 1 86401)
   add_test(NAME cli.duration_syntax COMMAND unda22 --pcm 1 3.2)
   set(invalid_pcm cli.seed_range cli.seed_sign cli.duration_zero cli.duration_range cli.duration_syntax)
   set_tests_properties(${invalid_pcm} PROPERTIES WILL_FAIL TRUE)
   set_tests_properties(cli.pcm ${invalid_pcm} PROPERTIES LABELS fast TIMEOUT 60)
   set_tests_properties(cli.missing_argument cli.invalid_option cli.extra_argument PROPERTIES WILL_FAIL TRUE)
   set_tests_properties(engine.contract cli.smoke cli.missing_argument cli.invalid_option cli.extra_argument
      PROPERTIES LABELS fast TIMEOUT 60)

   if(MSVC)
      # Compile the actual CLI against a deliberately faulty fixture, outside the player and its DLLs.
      add_executable(cli_probe src/cli/main.c tests/cli_faults.c)
      target_include_directories(cli_probe PRIVATE include)
      target_compile_definitions(cli_probe PRIVATE UNDA22_BUILD_DLL)
      add_test(NAME cli.faults COMMAND "${CMAKE_COMMAND}" "-DPROBE=$<TARGET_FILE:cli_probe>"
         "-DPLAYER=$<TARGET_FILE:unda22>" -P "${PROJECT_SOURCE_DIR}/tests/cli_faults.cmake")
      set_tests_properties(cli.faults PROPERTIES LABELS fast TIMEOUT 30)

      set(llvm_tools "${CMAKE_GENERATOR_INSTANCE}/VC/Tools/Llvm/x64/bin")
      find_program(CLANG_FORMAT clang-format HINTS "${llvm_tools}" REQUIRED)
      find_program(CLANG_TIDY clang-tidy HINTS "${llvm_tools}" REQUIRED)
      add_test(NAME native.format COMMAND "${CLANG_FORMAT}" --dry-run --Werror
         tests/apple_tests.cpp apple/Bridge/Bridge.cpp apple/Bridge/include/UndaApple.h mobile/Layout.hpp mobile/Tests.cpp
         include/unda22/engine.h src/engine/engine.cpp src/engine/transport.hpp src/engine/performance.hpp src/cli/main.c tests/cli_faults.c
         src/engine/voices.hpp src/engine/score.hpp src/engine/arrangement.hpp src/engine/groove.hpp
         src/engine/master.hpp src/engine/ensemble.hpp src/engine/rhythm.hpp
         tests/engine_tests.cpp tests/transport_tests.cpp tests/music_tests.cpp
         src/windows/playback.hpp src/windows/directions.hpp src/windows/route.hpp include/unda22/player.h tests/playback_tests.cpp src/windows/player.cpp tests/device_tests.cpp tests/continuity_tests.cpp tests/mix_tests.cpp src/Unda22.Graphics/BlueHour.hlsl
         WORKING_DIRECTORY "${PROJECT_SOURCE_DIR}")
      add_test(NAME native.lint.apple COMMAND "${CLANG_TIDY}" --quiet tests/apple_tests.cpp apple/Bridge/Bridge.cpp
         -- -Iinclude -Iapple/Bridge/include -std=c++20 WORKING_DIRECTORY "${PROJECT_SOURCE_DIR}")
      add_test(NAME native.lint.cpp COMMAND "${CLANG_TIDY}" --quiet src/engine/engine.cpp
         -- -Iinclude -DUNDA22_BUILD_DLL -std=c++20 WORKING_DIRECTORY "${PROJECT_SOURCE_DIR}")
      add_test(NAME native.lint.tests COMMAND "${CLANG_TIDY}" --quiet tests/engine_tests.cpp tests/transport_tests.cpp tests/music_tests.cpp
         -- -Iinclude -Isrc/engine -std=c++20 WORKING_DIRECTORY "${PROJECT_SOURCE_DIR}")
      add_test(NAME native.lint.c COMMAND "${CLANG_TIDY}" --quiet src/cli/main.c
         -- -Iinclude -std=c17 WORKING_DIRECTORY "${PROJECT_SOURCE_DIR}")
      add_test(NAME native.lint.probe COMMAND "${CLANG_TIDY}" --quiet tests/cli_faults.c
         -- -Iinclude -DUNDA22_BUILD_DLL -std=c17 WORKING_DIRECTORY "${PROJECT_SOURCE_DIR}")
      add_test(NAME native.lint.playback COMMAND "${CLANG_TIDY}" --quiet tests/playback_tests.cpp tests/device_tests.cpp tests/continuity_tests.cpp tests/mix_tests.cpp
         -- -Iinclude -Isrc/windows -DWIN32_LEAN_AND_MEAN -DNOMINMAX -std=c++20 WORKING_DIRECTORY "${PROJECT_SOURCE_DIR}")
      add_test(NAME native.lint.windows COMMAND "${CLANG_TIDY}" --quiet src/windows/player.cpp
         -- -Iinclude -DUNDA22_BUILD_PLAYER -DWIN32_LEAN_AND_MEAN -DNOMINMAX -std=c++20 WORKING_DIRECTORY "${PROJECT_SOURCE_DIR}")
   endif()
endif()
