/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Diagnostics;
using System.Runtime.InteropServices;
using Unda22.Core;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using MapFlags = Vortice.Direct3D11.MapFlags;


namespace Unda22.Graphics;

/// <summary>Build a single procedural full-screen pass. All resources belong to one graphics worker.</summary>
public static class BlueHour
{
   /// <summary>Count presentations across active surfaces.</summary>
   private static long s_presentations;



   /// <summary>Compiled vertex shader shared by scene instances.</summary>
   private static readonly Lazy<byte[]> s_vertex = new(() => Load("vs"));



   /// <summary>Compiled pixel shader shared by scene instances.</summary>
   private static readonly Lazy<byte[]> s_pixel = new(() => Load("ps"));



   /// <summary>Successful swap-chain submissions across all surfaces, including late frames after closing.</summary>
   public static long Presentations => Interlocked.Read(ref s_presentations);



   /// <summary>Load immutable build outputs without invoking a compiler on the listener's machine.</summary>
   private static byte[] Load(string stage)
   {
      using Stream source = typeof(BlueHour).Assembly.GetManifestResourceStream($"Unda22.Graphics.BlueHour.{stage}.cso")
         ?? throw new InvalidOperationException("The Blue Hour shader is missing.");
      byte[] bytecode = new byte[checked((int)source.Length)];
      source.ReadExactly(bytecode);
      return bytecode;
   }



   /// <summary>Require a real adapter for playback. Captures can use the Windows software renderer.</summary>
   private static ID3D11Device OpenDevice(DriverType driver)
   {
      FeatureLevel[] levels = [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0];
      D3D11.D3D11CreateDevice(null, driver, DeviceCreationFlags.BgraSupport, levels, out ID3D11Device device, out _, out ID3D11DeviceContext context).CheckError();
      context.Dispose();
      return device;
   }



   /// <summary>Bind the immutable shaders once and keep all drawing local to the current thread.</summary>
   private static void WithSurface(ID3D11Device device, ID3D11DeviceContext context, ID3D11Texture2D image, Action<Action<SceneFrame>> present)
   {
      using ID3D11RenderTargetView target = device.CreateRenderTargetView(image);
      using ID3D11Buffer constants = device.CreateBuffer(new BufferDescription((uint)Marshal.SizeOf<SceneFrame>(), BindFlags.ConstantBuffer, ResourceUsage.Default));
      using ID3D11VertexShader vertex = device.CreateVertexShader(s_vertex.Value);
      using ID3D11PixelShader pixel = device.CreatePixelShader(s_pixel.Value);
      context.VSSetShader(vertex);
      context.PSSetShader(pixel);
      context.PSSetConstantBuffer(0, constants);
      context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
      context.RSSetViewport(new Viewport(0, 0, image.Description.Width, image.Description.Height, 0, 1));
      present(frame =>
      {
         context.OMSetRenderTargets(target);
         context.UpdateSubresource(in frame, constants);
         context.Draw(3, 0);
      });
      context.ClearState();
   }



   /// <summary>Own the swap chain and device on a background worker. Binding belongs to the XAML thread.</summary>
   public static void Run(SceneFeed feed, int width, int height, bool reduced, Action<nint> bind, CancellationToken cancellationToken) =>
      Run(feed, width, height, reduced, bind, DriverType.Hardware, cancellationToken);



   /// <summary>Run the scene on the render owner for the lifetime of its surface.</summary>
   internal static void Run(SceneFeed feed, int width, int height, bool reduced, Action<nint> bind, DriverType driver, CancellationToken cancellationToken)
   {
      ArgumentNullException.ThrowIfNull(feed);
      ArgumentNullException.ThrowIfNull(bind);
      ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
      ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
      cancellationToken.ThrowIfCancellationRequested();
      using ID3D11Device device = OpenDevice(driver);
      using ID3D11DeviceContext context = device.ImmediateContext;
      using IDXGIDevice dxgi = device.QueryInterface<IDXGIDevice>();
      using IDXGIAdapter adapter = dxgi.GetAdapter();
      using IDXGIFactory2 factory = adapter.GetParent<IDXGIFactory2>();
      var description = new SwapChainDescription1
      {
         Width = (uint)width,
         Height = (uint)height,
         Format = Format.B8G8R8A8_UNorm,
         BufferCount = 2,
         BufferUsage = Usage.RenderTargetOutput,
         SampleDescription = new SampleDescription(1, 0),
         SwapEffect = SwapEffect.FlipSequential,
         Scaling = Scaling.Stretch,
         AlphaMode = AlphaMode.Ignore,
      };
      using IDXGISwapChain1 chain = factory.CreateSwapChainForComposition(device, description);
      using IDXGISwapChain2 composition = chain.QueryInterface<IDXGISwapChain2>();
      SceneFeed.PanelSize? applied = null;
      Fit();
      using ID3D11Texture2D image = chain.GetBuffer<ID3D11Texture2D>(0);
      WithSurface(device, context, image, draw =>
      {
         cancellationToken.ThrowIfCancellationRequested();
         bind(chain.NativePointer);
         Present(feed, chain, frame =>
         {
            Fit();
            draw(frame);
         }, reduced, cancellationToken);
      });

      // DXGI otherwise treats each physical pixel as a XAML unit, applying display scaling twice.
      ////////////////////////////////////////////////////////////////
      // Apply the latest panel size before drawing the next frame. //
      ////////////////////////////////////////////////////////////////
      void Fit()
      {
         if(feed.Panel is { } panel && panel != applied)
         {
            composition.MatrixTransform = panel.Transform(width, height);
            applied = panel;
         }
      }
   }



   /// <summary>Never catch up on old frames. Slow GPUs render less often while audio proceeds independently.</summary>
   private static void Present(SceneFeed feed, IDXGISwapChain1 chain, Action<SceneFrame> draw, bool reduced, CancellationToken token)
   {
      int width = (int)chain.Description1.Width;
      int height = (int)chain.Description1.Height;
      var pass = new ScenePass(feed, width, height, reduced);
      Action<SceneFrame> submit = frame =>
      {
         draw(frame);
         chain.Present(1, PresentFlags.None).CheckError();
         Interlocked.Increment(ref s_presentations);
      };
      var budget = new SceneBudget(reduced);
      feed.TargetRate = budget.Rate;
      using var clock = new FrameClock(token);
      while(!token.IsCancellationRequested)
      {
         long start = Stopwatch.GetTimestamp();
         if(pass.TryPresent(submit))
         {
            budget.Observe(Stopwatch.GetElapsedTime(start), pass.LateRenders);
            feed.TargetRate = budget.Rate;
         }
         clock.WaitForNext(feed.Covered ? 10 : feed.TargetRate);
      }
   }



   /// <summary>Capture the actual fragment shader for regression checks. No CPU scene generation.</summary>
   internal static byte[] Capture(SceneFrame frame, DriverType driver = DriverType.Warp)
   {
      using ID3D11Device device = OpenDevice(driver);
      var description = new Texture2DDescription
      {
         ArraySize = 1,
         Width = (uint)frame.Width,
         Height = (uint)frame.Height,
         Format = Format.B8G8R8A8_UNorm,
         BindFlags = BindFlags.RenderTarget,
         SampleDescription = new SampleDescription(1, 0),
         MipLevels = 1,
      };
      using ID3D11Texture2D image = device.CreateTexture2D(description);
      using ID3D11DeviceContext context = device.ImmediateContext;
      WithSurface(device, context, image, draw => draw(frame));
      description.BindFlags = BindFlags.None;
      description.Usage = ResourceUsage.Staging;
      description.CPUAccessFlags = CpuAccessFlags.Read;
      using ID3D11Texture2D staging = device.CreateTexture2D(description);
      context.CopyResource(staging, image);
      return ReadPixels(context, staging);
   }



   /// <summary>Respect row padding on both software and hardware adapters.</summary>
   private static byte[] ReadPixels(ID3D11DeviceContext context, ID3D11Texture2D image)
   {
      int stride = checked((int)image.Description.Width * 4);
      int height = checked((int)image.Description.Height);
      byte[] pixels = new byte[checked(stride * height)];
      MappedSubresource mapped = context.Map(image, 0, MapMode.Read, MapFlags.None);
      try
      {
         for(int y = 0; y < height; ++y)
         {
            Marshal.Copy(mapped.DataPointer + (y * (int)mapped.RowPitch), pixels, y * stride, stride);
         }
      }
      finally
      {
         context.Unmap(image, 0);
      }
      return pixels;
   }
}
