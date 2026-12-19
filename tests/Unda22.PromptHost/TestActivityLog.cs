/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Collections.Concurrent;
using KofTwentyTwo.AppKit.Logging;


namespace Unda22;

/// <summary>Capture the same error details a listener would see without writing to their profile.</summary>
internal sealed class TestActivityLog : IActivityLog
{
   /// <summary>Capture messages without touching the application log.</summary>
   internal ConcurrentQueue<string> Lines { get; } = new();



   /// <summary>Keep warnings separate from routine activity.</summary>
   internal ConcurrentQueue<string> Warnings { get; } = new();



   /// <summary>Expose failures for explicit assertions.</summary>
   internal ConcurrentQueue<string> Errors { get; } = new();



   /// <summary>Supply an isolated directory to log consumers.</summary>
   public string LogDirectory => "";



   /// <summary>Identify the fixture log without opening the real viewer.</summary>
   public string CurrentLogFilePath => "";



   /// <inheritdoc/>
   public void Info(string message) => Lines.Enqueue(message);



   /// <inheritdoc/>
   public void Warning(string message)
   {
      Warnings.Enqueue(message);
      Lines.Enqueue(message);
   }



   /// <inheritdoc/>
   public void Error(string message, Exception? exception = null)
   {
      string entry = exception is null ? message : message + exception;
      Errors.Enqueue(entry);
      Lines.Enqueue(entry);
   }
}
