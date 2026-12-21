/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.InteropServices;
using Microsoft.UI.Xaml.Controls;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using WinRT;


namespace Unda22;

/// <summary>Read only the private test window's composed pixels, including its Direct3D content.</summary>
internal static partial class WindowFrame
{
   /// <summary>Request capture for a specific test window through WinRT interop.</summary>
   [ComImport]
   [Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356")]
   [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
   private interface IGraphicsCaptureItemInterop
   {
      /// <summary>Bind the capture item directly to the fixture handle.</summary>
      nint CreateForWindow(nint window, in Guid iid);
   }



   /// <summary>Bridge the graphics device into the Windows capture API.</summary>
   [LibraryImport("d3d11.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int CreateDirect3D11DeviceFromDXGIDevice(nint device, out nint result);



   /// <summary>Represent the client origin in screen coordinates.</summary>
   [StructLayout(LayoutKind.Sequential)]
   private struct ClientOrigin
   {
      /// <summary>Horizontal client origin.</summary>
      public int X;



      /// <summary>Vertical client origin.</summary>
      public int Y;
   }



   /// <summary>Match the compositor frame bounds returned by Windows.</summary>
   [StructLayout(LayoutKind.Sequential)]
   private struct FrameEdges
   {
      /// <summary>Left edge of the compositor frame.</summary>
      public int Left;



      /// <summary>Top edge of the compositor frame.</summary>
      public int Top;



      /// <summary>Exclusive right edge of the frame.</summary>
      public int Right;



      /// <summary>Exclusive bottom edge of the frame.</summary>
      public int Bottom;
   }



   /// <summary>Locate the client area within the captured frame.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int ClientToScreen(nint window, ref ClientOrigin origin);



   /// <summary>Read the extended frame bounds including window decoration.</summary>
   [LibraryImport("dwmapi.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int DwmGetWindowAttribute(nint window, uint attribute, out FrameEdges edges, uint size);



   /// <summary>Account for the non-client border in the capture and for fractional XAML units.</summary>
   internal static RectInt32 Bounds(MainWindow window, SwapChainPanel panel)
   {
      const uint FrameBounds = 9;
      nint handle = WinRT.Interop.WindowNative.GetWindowHandle(window);
      ClientOrigin client = default;
      if(ClientToScreen(handle, ref client) == 0)
      {
         throw new InvalidOperationException("No test window client origin.");
      }
      Marshal.ThrowExceptionForHR(DwmGetWindowAttribute(handle, FrameBounds, out FrameEdges edges, 16));
      Windows.Foundation.Point origin = panel.TransformToVisual(window.Content).TransformPoint(default);
      double scale = panel.XamlRoot.RasterizationScale;
      return new RectInt32(client.X - edges.Left + (int)Math.Round(origin.X * scale),
         client.Y - edges.Top + (int)Math.Round(origin.Y * scale),
         (int)Math.Round(panel.ActualWidth * scale), (int)Math.Round(panel.ActualHeight * scale));
   }



   /// <summary>Limit the capture target to the window under test.</summary>
   private static GraphicsCaptureItem ForWindow(MainWindow window)
   {
      using IObjectReference factory = ActivationFactory.Get("Windows.Graphics.Capture.GraphicsCaptureItem");
      IGraphicsCaptureItemInterop interop = factory.AsInterface<IGraphicsCaptureItemInterop>();
      var iid = new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");
      nint item = interop.CreateForWindow(WinRT.Interop.WindowNative.GetWindowHandle(window), in iid);
      try
      {
         return MarshalInspectable<GraphicsCaptureItem>.FromAbi(item);
      }
      finally
      {
         Marshal.Release(item);
      }
   }



   /// <summary>Create a device compatible with the capture frame pool.</summary>
   private static IDirect3DDevice OpenDevice()
   {
      FeatureLevel[] levels = [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0];
      D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, levels,
         out ID3D11Device device, out _, out ID3D11DeviceContext context).CheckError();
      using ID3D11Device owner = device;
      using ID3D11DeviceContext immediate = context;
      using IDXGIDevice dxgi = device.QueryInterface<IDXGIDevice>();
      Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi.NativePointer, out nint pointer));
      try
      {
         return MarshalInterface<IDirect3DDevice>.FromAbi(pointer);
      }
      finally
      {
         Marshal.Release(pointer);
      }
   }



   /// <summary>Wait for a frame before inspecting the panel pixels.</summary>
   internal static async Task<SoftwareBitmap> ReadAsync(MainWindow window)
   {
      GraphicsCaptureItem item = ForWindow(window);
      using IDirect3DDevice device = OpenDevice();
      using var pool = Direct3D11CaptureFramePool.CreateFreeThreaded(device, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, item.Size);
      using GraphicsCaptureSession session = pool.CreateCaptureSession(item);
      if(OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
      {
         session.IsCursorCaptureEnabled = false;
      }
      session.StartCapture();
      using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
      while(true)
      {
         await Task.Delay(20, timeout.Token);
         using Direct3D11CaptureFrame? frame = pool.TryGetNextFrame();
         if(frame is not null && frame.ContentSize.Width == item.Size.Width && frame.ContentSize.Height == item.Size.Height)
         {
            return await SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface);
         }
      }
   }
}
