/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core;

/// <summary>Keep the action beside Play in sync with the Listening guide and local activity log.</summary>
internal readonly record struct OutputRecovery(string Prompt, string Detail)
{
   /// <summary>Safe advice for a route failure without a more specific remedy.</summary>
   internal const string DefaultPrompt = "Check your audio output. Press Play.";



   /// <summary>Describe the reported failure without guessing which device Windows selected.</summary>
   internal static OutputRecovery For(int error) => unchecked((uint)error) switch
   {
      0x88890004 => new("Output lost. Reconnect. Press Play.",
         "The output changed or became unavailable. Check the selected device in Windows. Press Play to retry."),
      0x88890008 => new("Check audio format. Press Play.",
         "The output cannot use this audio format. Check the format in Windows Sound settings. Press Play to retry."),
      0x8889000A => new("Output busy. Press Play to retry.",
         "Another app is using the device. Close that app or select a different output. Press Play to retry."),
      0x88890010 => new("Check Windows Audio. Press Play.",
         "Check that the Windows Audio service is running. Press Play to retry."),
      0x80070490 => new("Set default output. Press Play.",
         "Check that Windows has a default output. Select your headphones or speakers. Press Play to retry."),
      _ => new(DefaultPrompt, DefaultPrompt),
   };
}
