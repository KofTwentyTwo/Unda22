/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core;

/// <summary>Byte identities from one published release. A Windows signature check is still required before use.</summary>
public sealed record UpdateOffer(long Id, string Version, string Revision, string ManifestHash, string InventoryHash,
   Guid SetupId, long SetupSize, string SetupHash, long PackageSize, string PackageHash);
