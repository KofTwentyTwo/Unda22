# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT

# Check both the exit status and the JSON. A crash or a missing test executable must fail.
foreach(mode IN ITEMS valid render reset replay partial nonfinite changed silent left_only right_only)
   set(ENV{UNDA22_TEST_FAULT} "${mode}")
   execute_process(COMMAND "${PROBE}" --smoke RESULT_VARIABLE code OUTPUT_VARIABLE report)
   string(JSON passed GET "${report}" passed)
   if(mode STREQUAL "valid")
      if(NOT code STREQUAL "0" OR NOT passed)
         message(FATAL_ERROR "The successful control did not pass: ${report}")
      endif()
   elseif(NOT code STREQUAL "1" OR passed)
      message(FATAL_ERROR "Expected a failed smoke report for ${mode}: ${code} ${report}")
   endif()
endforeach()

# NUL is a Windows character device. Exercise the real console guard without sending
# packed binary audio to a terminal, even if that guard regresses.
execute_process(COMMAND "${PLAYER}" --pcm 22 1 OUTPUT_FILE "NUL" RESULT_VARIABLE code)
if(NOT code STREQUAL "1")
   message(FATAL_ERROR "PCM accepted a character device or failed to launch: ${code}")
endif()
