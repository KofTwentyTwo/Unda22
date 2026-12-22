/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core;

/// <summary>A retry cannot repair an untrusted package in the installer's cache. Never log its path or contents.</summary>
internal sealed class UpdatePackageConflictException : IOException
{
   /// <summary>Recovery guidance when replacing a local package would be unsafe.</summary>
   internal const string Recovery = "Updates · Local package conflict. Quit when ready and use a signed installer for this channel.";
}
