/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.InteropServices;


namespace Unda22;

/// <summary>WinUI 3's native composition bridge from microsoft.ui.xaml.media.dxinterop.h.</summary>
[ComImport]
[Guid("63AAD0B8-7C24-40FF-85A8-640D944CC325")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ISwapChainPanelNative
{
   /// <summary>Attach the worker's DXGI surface on the UI thread. Pass zero to release it.</summary>
   void SetSwapChain(nint surface);
}
