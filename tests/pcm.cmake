# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT

# Exercise the actual Windows console executable with a non-console sink.
string(RANDOM LENGTH 20 ALPHABET "0123456789abcdef" nonce)
set(pcm "${CMAKE_CURRENT_BINARY_DIR}/fixture-${nonce}.pcm")
foreach(seed IN ITEMS 0 0 18446744073709551615)
   execute_process(COMMAND "${PLAYER}" --pcm "${seed}" 1 OUTPUT_FILE "${pcm}" COMMAND_ERROR_IS_FATAL ANY)
   file(SIZE "${pcm}" bytes)
   file(SHA256 "${pcm}" hash)
   if(NOT bytes EQUAL 288000)
      message(FATAL_ERROR "Expected 48000 frames of packed stereo 24-bit audio.")
   endif()
   if(DEFINED first AND ((seed STREQUAL "0" AND NOT hash STREQUAL first) OR (NOT seed STREQUAL "0" AND hash STREQUAL first)))
      message(FATAL_ERROR "Unexpected PCM replay or variation.")
   endif()
   set(first "${hash}")
endforeach()
file(REMOVE "${pcm}")
