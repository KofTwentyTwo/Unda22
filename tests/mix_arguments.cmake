# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT

# A missing output or a failed launch must never count as rate validation.
function(expect_rejection message_text)
   execute_process(COMMAND "${PROBE}" ${ARGN} RESULT_VARIABLE code ERROR_VARIABLE reason ERROR_STRIP_TRAILING_WHITESPACE)
   if(NOT code STREQUAL "1" OR NOT reason STREQUAL message_text)
      message(FATAL_ERROR "Expected '${message_text}' for ${ARGN}, received ${code} ${reason}")
   endif()
endfunction()

expect_rejection("Pass a Windows mix rate and a synthesis rate" 96000)
expect_rejection("Invalid mix rate" 88200 48000)
expect_rejection("Invalid source rate" 44100 44100)
expect_rejection("Invalid source rate" 96000 0)
expect_rejection("Invalid source rate" 48000 96000junk)
