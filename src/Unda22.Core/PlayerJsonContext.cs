/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Text.Json.Serialization;


namespace Unda22.Core;

/// <summary>Use source-generated settings metadata for the installed application.</summary>
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(PlayerSettings))]
public sealed partial class PlayerJsonContext : JsonSerializerContext
{
}
