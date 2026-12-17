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
   internal ConcurrentQueue<string> Lines { get; } = new();
   internal ConcurrentQueue<string> Warnings { get; } = new();
   internal ConcurrentQueue<string> Errors { get; } = new();
   public string LogDirectory => "";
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
